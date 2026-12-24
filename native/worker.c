// Copyright (c) 2026 SQR11211
// SPDX-License-Identifier: GPL-3.0-or-later
#include "worker.h"
#include <hidsdi.h>
#include <setupapi.h>
#include <stdlib.h>
#include <string.h>
#include <xinput.h>

static bool target_hid(HANDLE file) {
    HIDD_ATTRIBUTES attr = {.Size = sizeof attr};
    return HidD_GetAttributes(file, &attr) && attr.VendorID == 0x057e && attr.ProductID == 0x2009;
}

static HANDLE find_hid(bool *multiple, bool *writeable) {
    *multiple = *writeable = false;
    GUID guid;
    HidD_GetHidGuid(&guid);
    HDEVINFO set = SetupDiGetClassDevsW(&guid, NULL, NULL, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
    if (set == INVALID_HANDLE_VALUE)
        return INVALID_HANDLE_VALUE;
    SP_DEVICE_INTERFACE_DATA data = {.cbSize = sizeof(data)};
    wchar_t path[4096] = {0};
    for (DWORD i = 0; SetupDiEnumDeviceInterfaces(set, NULL, &guid, i, &data); i++) {
        DWORD size = 0;
        SetupDiGetDeviceInterfaceDetailW(set, &data, NULL, 0, &size, NULL);
        if (size < sizeof(SP_DEVICE_INTERFACE_DETAIL_DATA_W))
            continue;
        SP_DEVICE_INTERFACE_DETAIL_DATA_W *d = malloc(size);
        if (!d) {
            SetupDiDestroyDeviceInfoList(set);
            *multiple = false;
            return INVALID_HANDLE_VALUE;
        }
        d->cbSize = sizeof(*d);
        if (SetupDiGetDeviceInterfaceDetailW(set, &data, d, size, NULL, NULL)) {
            HANDLE f = CreateFileW(d->DevicePath, 0, 3, NULL, OPEN_EXISTING, 0, NULL);
            if (f != INVALID_HANDLE_VALUE) {
                PHIDP_PREPARSED_DATA p;
                if (target_hid(f) && HidD_GetPreparsedData(f, &p)) {
                    HIDP_CAPS c;
                    if (HidP_GetCaps(p, &c) == HIDP_STATUS_SUCCESS && c.UsagePage == 1 &&
                        c.Usage == 4 && c.InputReportByteLength == 64 &&
                        c.OutputReportByteLength == 64) {
                        if (*path || wcslen(d->DevicePath) >= 4096)
                            *multiple = true;
                        else
                            wcscpy(path, d->DevicePath);
                    }
                    HidD_FreePreparsedData(p);
                }
                CloseHandle(f);
            }
        }
        free(d);
    }
    SetupDiDestroyDeviceInfoList(set);
    if (!*path || *multiple)
        return INVALID_HANDLE_VALUE;
    HANDLE f = CreateFileW(path, GENERIC_READ | GENERIC_WRITE, 3, NULL, OPEN_EXISTING,
                           FILE_FLAG_OVERLAPPED, NULL);
    *writeable = f != INVALID_HANDLE_VALUE;
    if (!*writeable)
        f = CreateFileW(path, GENERIC_READ, 3, NULL, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, NULL);
    return f;
}

static int transfer(HANDLE file, HANDLE change, HANDLE done, bool write, uint8_t data[64]) {
    OVERLAPPED ov = {.hEvent = done};
    DWORD n = 0;
    if (WaitForSingleObject(change, 0) != WAIT_TIMEOUT)
        return -1;
    ResetEvent(done);
    BOOL ok = write ? WriteFile(file, data, 64, &n, &ov) : ReadFile(file, data, 64, &n, &ov);
    if (ok)
        return (int)n;
    if (GetLastError() != ERROR_IO_PENDING)
        return -1;
    HANDLE events[] = {change, done};
    DWORD rc = WaitForMultipleObjects(2, events, FALSE, write ? 300 : 150);
    if (rc != WAIT_OBJECT_0 + 1) {
        // The pending request owns both stack objects until completion, even on cancellation.
        CancelIoEx(file, &ov);
        GetOverlappedResult(file, &ov, &n, TRUE);
        // Only an attached controller may pause without ending the session.
        return rc == WAIT_TIMEOUT && !write && target_hid(file) ? 0 : -1;
    }
    return GetOverlappedResult(file, &ov, &n, FALSE) ? (int)n : -1;
}

typedef struct {
    HMODULE dll;
    void *client, *target;
    bool connected, added, verified;
    void *(*alloc)(void);
    void (*free)(void *);
    int (*connect)(void *);
    void (*disconnect)(void *);
    void *(*target_x360_alloc)(void);
    void (*target_free)(void *);
    int (*target_add)(void *, void *);
    int (*target_remove)(void *, void *);
    int (*target_x360_update)(void *, void *, XUSB_REPORT);
} Pad;
enum { Success = 0x20000000 };
static bool send_pad(Pad *p, XUSB_REPORT r) {
    return p->target_x360_update(p->client, p->target, r) == Success;
}
static void detach(Pad *p) {
    if (p->added) {
        send_pad(p, (XUSB_REPORT){0});
        p->target_remove(p->client, p->target);
    }
    if (p->target)
        p->target_free(p->target);
    if (p->connected)
        p->disconnect(p->client);
    if (p->client)
        p->free(p->client);
    if (p->dll)
        FreeLibrary(p->dll);
    *p = (Pad){0};
}
static int slots(void) {
    XINPUT_STATE state;
    int mask = 0;
    for (int i = 0; i < 4; i++)
        if (!XInputGetState(i, &state))
            mask |= 1 << i;
    return mask;
}
static bool attach(Pad *p) {
    p->dll = LoadLibraryExW(L"ViGEmClient.dll", NULL,
                            LOAD_LIBRARY_SEARCH_APPLICATION_DIR | LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!p->dll)
        return false;
#define BIND(name)                                                                                 \
    do {                                                                                           \
        FARPROC fn = GetProcAddress(p->dll, "vigem_" #name);                                       \
        if (!fn)                                                                                   \
            goto fail;                                                                             \
        memcpy(&p->name, &fn, sizeof fn);                                                          \
    } while (0)
    BIND(alloc);
    BIND(free);
    BIND(connect);
    BIND(disconnect);
    BIND(target_x360_alloc);
    BIND(target_free);
    BIND(target_add);
    BIND(target_remove);
    BIND(target_x360_update);
    int before = slots();
    p->client = p->alloc();
    if (!p->client || p->connect(p->client) != Success)
        goto fail;
    p->connected = true;
    p->target = p->target_x360_alloc();
    if (!p->target || p->target_add(p->client, p->target) != Success)
        goto fail;
    p->added = true;
    if (!send_pad(p, (XUSB_REPORT){0}))
        goto fail;
    // ViGEmBus can cache nonzero initial axes. Wait for xusb22 before flushing.
    for (int i = 0; i < 38 && !(slots() & ~before); i++)
        Sleep(4);
    for (int j = 0; j < 3; j++) {
        int fresh = slots() & ~before;
        for (int i = 0; i < 4; i++) {
            XINPUT_STATE state;
            if ((fresh & (1 << i)) && !XInputGetState(i, &state) &&
                !memcmp(&state.Gamepad, &(XUSB_REPORT){0}, 12)) {
                p->verified = true;
                return true;
            }
        }
        if (!send_pad(p, (XUSB_REPORT){.sThumbLX = 1}))
            goto fail;
        Sleep(2);
        if (!send_pad(p, (XUSB_REPORT){0}))
            goto fail;
        Sleep(10);
    }
    return true;
fail:
    detach(p);
    return false;
}
static int64_t timestamp(void) {
    // Only the input thread calls timestamp(), including during session setup.
    static LARGE_INTEGER f;
    LARGE_INTEGER q;
    if (!f.QuadPart)
        QueryPerformanceFrequency(&f);
    QueryPerformanceCounter(&q);
    return q.QuadPart / f.QuadPart * 1000000 + q.QuadPart % f.QuadPart * 1000000 / f.QuadPart;
}
static void publish_idle(Bridge *b, Snapshot v) {
    AcquireSRWLockExclusive(&b->lock);
    b->inSession = false;
    b->view = v;
    ReleaseSRWLockExclusive(&b->lock);
}
static void pump(Bridge *b, HANDLE f, HANDLE done, unsigned generation, Pad *output);
static void run_session(Bridge *b, HANDLE f, HANDLE done, bool writable, unsigned generation) {
    if (!HidD_SetNumInputBuffers(f, 64))
        OutputDebugStringW(L"HID using default queue size\n");
    if (writable) {
        uint8_t first[64] = {128, 1}, second[64] = {1, [9] = 3, [10] = 0x30};
        if (transfer(f, b->change, done, true, first) != 64 ||
            transfer(f, b->change, done, true, second) != 64)
            return;
    }
    Pad p = {0};
    attach(&p);
    pump(b, f, done, generation, &p);
}
// Transfer ownership of the target for the life of this session.
static void pump(Bridge *b, HANDLE f, HANDLE done, unsigned generation, Pad *output) {
    Pad p = *output;
    *output = (Pad){0};
    Stream stream = {
        .view = {.lastBit = -1, .session = generation, .awaiting = p.added && !p.verified},
        .window = timestamp()};
    Snapshot *v = &stream.view;
    for (;;) {
        uint8_t data[64] = {0};
        int n = transfer(f, b->change, done, false, data);
        if (n < 0 || n > 64)
            break;
        int64_t now = timestamp();
        AcquireSRWLockShared(&b->lock);
        MappingOptions o = b->config;
        ReleaseSRWLockShared(&b->lock);
        ReportKind kind = stream_step(&stream, &o, data, n, now);
        if (kind != Reply) {
            if (p.added && !send_pad(&p, v->output))
                detach(&p);
            if (!p.added) {
                v->output = (XUSB_REPORT){0};
                v->awaiting = false;
            } else if (n)
                v->status = Running;
            v->ms = p.added && kind == Input ? (timestamp() - now) / 1000. : 0;
        }
        AcquireSRWLockExclusive(&b->lock);
        if (n && b->record && b->count < 15000) {
            Sample *r = &b->samples[b->count++];
            r->us = now;
            r->mode = o.Mode;
            r->length = n;
            memcpy(r->bytes, data, n);
        }
        b->view = *v;
        ReleaseSRWLockExclusive(&b->lock);
        if (stream.invalid >= 8)
            break;
    }
    detach(&p);
}
DWORD WINAPI worker(void *ctx) {
    Bridge *b = ctx;
    unsigned generation = 0;
    HANDLE done = CreateEventW(NULL, TRUE, FALSE, NULL);
    if (!done)
        return 1;
    for (;;) {
        AcquireSRWLockExclusive(&b->lock);
        ResetEvent(b->change);
        bool quit = b->exit, run = b->enabled && !b->suspended;
        ReleaseSRWLockExclusive(&b->lock);
        if (quit)
            break;
        if (!run) {
            publish_idle(b, (Snapshot){0});
            WaitForSingleObject(b->change, INFINITE);
            continue;
        }
        publish_idle(b, (Snapshot){.status = Searching});
        bool multiple = false, writable = false;
        HANDLE f = find_hid(&multiple, &writable);
        enum Status next = multiple ? Multiple : Searching;
        if (f != INVALID_HANDLE_VALUE) {
            // Mark active before the handshake and ViGEm's own device notifications.
            AcquireSRWLockExclusive(&b->lock);
            b->inSession = true;
            ReleaseSRWLockExclusive(&b->lock);
            next = Lost;
            run_session(b, f, done, writable, ++generation);
            CloseHandle(f);
        }
        publish_idle(b, (Snapshot){.status = next});
        AcquireSRWLockShared(&b->lock);
        bool retry = b->config.Reconnect;
        ReleaseSRWLockShared(&b->lock);
        WaitForSingleObject(b->change, retry ? 1000 : INFINITE);
    }
    CloseHandle(done);
    return 0;
}

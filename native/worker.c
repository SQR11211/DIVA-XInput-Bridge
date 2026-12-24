// Copyright (c) 2026 SQR11211
// SPDX-License-Identifier: GPL-3.0-or-later
#include "worker.h"
#include <hidsdi.h>
#include <setupapi.h>
#include <stdlib.h>
#include <string.h>
#include <xinput.h>

static void fault(Bridge *b, const wchar_t *operation, DWORD code) {
    Fault event = {.operation = operation, .code = code};
    GetLocalTime(&event.when);
    AcquireSRWLockExclusive(&b->lock);
    b->faults[b->faultCount++ % FaultCapacity] = event;
    ReleaseSRWLockExclusive(&b->lock);
}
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
    // A single unreadable interface does not invalidate another verified match.
    DWORD failure = ERROR_SUCCESS, detailError = ERROR_SUCCESS;
    for (DWORD i = 0;; i++) {
        if (!SetupDiEnumDeviceInterfaces(set, NULL, &guid, i, &data)) {
            DWORD code = GetLastError();
            if (code != ERROR_NO_MORE_ITEMS)
                failure = code;
            break;
        }
        DWORD size = 0;
        BOOL sized = SetupDiGetDeviceInterfaceDetailW(set, &data, NULL, 0, &size, NULL);
        DWORD code = sized ? ERROR_SUCCESS : GetLastError();
        if (code != ERROR_INSUFFICIENT_BUFFER || size < sizeof(SP_DEVICE_INTERFACE_DETAIL_DATA_W)) {
            if (code == ERROR_NOT_ENOUGH_MEMORY || code == ERROR_OUTOFMEMORY) {
                failure = code;
                break;
            }
            detailError = code && code != ERROR_INSUFFICIENT_BUFFER ? code : ERROR_INVALID_DATA;
            continue;
        }
        SP_DEVICE_INTERFACE_DETAIL_DATA_W *d = malloc(size);
        if (!d) {
            failure = ERROR_NOT_ENOUGH_MEMORY;
            break;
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
                        if (wcslen(d->DevicePath) >= 4096)
                            failure = ERROR_FILENAME_EXCED_RANGE;
                        else if (*path)
                            *multiple = true;
                        else
                            wcscpy(path, d->DevicePath);
                    }
                    HidD_FreePreparsedData(p);
                }
                CloseHandle(f);
            }
        } else {
            detailError = GetLastError();
            if (detailError == ERROR_NOT_ENOUGH_MEMORY || detailError == ERROR_OUTOFMEMORY)
                failure = detailError;
        }
        free(d);
        if (failure)
            break;
    }
    SetupDiDestroyDeviceInfoList(set);
    if (failure)
        *multiple = false;
    else if (!*path)
        failure = detailError;
    if (!*path || *multiple || failure) {
        SetLastError(failure);
        return INVALID_HANDLE_VALUE;
    }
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
        if (rc == WAIT_TIMEOUT && !write && target_hid(file))
            return 0;
        SetLastError(rc != WAIT_TIMEOUT ? ERROR_OPERATION_ABORTED
                     : write            ? ERROR_TIMEOUT
                                        : ERROR_DEVICE_NOT_CONNECTED);
        return -1;
    }
    return GetOverlappedResult(file, &ov, &n, FALSE) ? (int)n : -1;
}

typedef struct {
    DWORD code;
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
    p->code = (DWORD)p->target_x360_update(p->client, p->target, r);
    return p->code == Success;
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
static bool attach(Pad *p, Bridge *b) {
    const wchar_t *operation = L"ViGEmClient.dll / LoadLibrary";
    p->dll = LoadLibraryExW(L"ViGEmClient.dll", NULL,
                            LOAD_LIBRARY_SEARCH_APPLICATION_DIR | LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!p->dll) {
        fault(b, operation, GetLastError());
        return false;
    }
    operation = L"ViGEmClient.dll / GetProcAddress";
#define BIND(name)                                                                                 \
    do {                                                                                           \
        FARPROC fn = GetProcAddress(p->dll, "vigem_" #name);                                       \
        if (!fn) {                                                                                 \
            p->code = GetLastError();                                                              \
            goto fail;                                                                             \
        }                                                                                          \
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
    operation = L"ViGEmBus / vigem_connect";
    p->code = p->client ? (DWORD)p->connect(p->client) : ERROR_NOT_ENOUGH_MEMORY;
    if (p->code != Success)
        goto fail;
    p->connected = true;
    p->target = p->target_x360_alloc();
    operation = L"ViGEmBus / vigem_target_add";
    p->code = p->target ? (DWORD)p->target_add(p->client, p->target) : ERROR_NOT_ENOUGH_MEMORY;
    if (p->code != Success)
        goto fail;
    p->added = true;
    operation = L"ViGEmBus / vigem_target_x360_update";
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
    fault(b, operation, p->code);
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
static bool pump(Bridge *b, HANDLE f, HANDLE done, unsigned generation, Pad *output);
static bool run_session(Bridge *b, HANDLE f, HANDLE done, bool writable, unsigned generation) {
    if (!HidD_SetNumInputBuffers(f, 64))
        OutputDebugStringW(L"HID using default queue size\n");
    if (writable) {
        uint8_t first[64] = {128, 1}, second[64] = {1, [9] = 3, [10] = 0x30};
        int n = transfer(f, b->change, done, true, first);
        if (n == 64)
            n = transfer(f, b->change, done, true, second);
        if (n != 64) {
            DWORD code = n < 0 ? GetLastError() : ERROR_WRITE_FAULT;
            if (WaitForSingleObject(b->change, 0) == WAIT_TIMEOUT)
                fault(b, L"HID handshake / WriteFile", code);
            return false;
        }
    }
    Pad p = {0};
    attach(&p, b);
    return pump(b, f, done, generation, &p);
}
// Transfer ownership of the target for the life of this session.
static bool pump(Bridge *b, HANDLE f, HANDLE done, unsigned generation, Pad *output) {
    Pad p = *output;
    *output = (Pad){0};
    Stream stream = {
        .view = {.lastBit = -1, .session = generation, .awaiting = p.added && !p.verified},
        .window = timestamp()};
    Snapshot *v = &stream.view;
    int64_t since = stream.window;
    bool stable = false;
    for (;;) {
        uint8_t data[64] = {0};
        int n = transfer(f, b->change, done, false, data);
        if (n < 0 || n > 64) {
            DWORD code = n < 0 ? GetLastError() : ERROR_INVALID_DATA;
            if (WaitForSingleObject(b->change, 0) == WAIT_TIMEOUT)
                fault(b, L"HID / ReadFile", code);
            break;
        }
        int64_t now = timestamp();
        AcquireSRWLockShared(&b->lock);
        MappingOptions o = b->config;
        ReleaseSRWLockShared(&b->lock);
        ReportKind kind = stream_step(&stream, &o, data, n, now);
        if (kind == Invalid)
            since = now;
        else if (kind == Input && now - since >= 10000000)
            stable = true;
        if (kind != Reply) {
            if (p.added && !send_pad(&p, v->output)) {
                fault(b, L"ViGEmBus / vigem_target_x360_update", p.code);
                detach(&p);
            }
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
        if (stream.invalid >= 8) {
            fault(b, L"HID / 8 invalid reports", ERROR_INVALID_DATA);
            break;
        }
    }
    detach(&p);
    return stable;
}
static DWORD retry_delay(unsigned failures) { return failures < 3 ? (150u << failures) : INFINITE; }
DWORD WINAPI worker(void *ctx) {
    Bridge *b = ctx;
    unsigned generation = 0, failures = 0;
    HANDLE done = CreateEventW(NULL, TRUE, FALSE, NULL);
    if (!done)
        return 1;
    for (;;) {
        AcquireSRWLockExclusive(&b->lock);
        if (WaitForSingleObject(b->change, 0) == WAIT_OBJECT_0)
            failures = 0;
        ResetEvent(b->change);
        b->arrivalDuringScan = false;
        bool quit = b->exit, run = b->enabled && !b->suspended;
        b->inSession = false;
        b->view = (Snapshot){.status = run ? Searching : Stopped};
        ReleaseSRWLockExclusive(&b->lock);
        if (quit)
            break;
        if (!run) {
            WaitForSingleObject(b->change, INFINITE);
            continue;
        }
        bool multiple = false, writable = false;
        HANDLE f = find_hid(&multiple, &writable);
        DWORD code = !f                          ? ERROR_INVALID_HANDLE
                     : f == INVALID_HANDLE_VALUE ? GetLastError()
                                                 : ERROR_SUCCESS;
        bool missing = f == INVALID_HANDLE_VALUE && !code;
        if (code)
            fault(b, L"HID / SetupDi or CreateFile", code);
        if (f && f != INVALID_HANDLE_VALUE) {
            // Mark active before the handshake and ViGEm's own device notifications.
            AcquireSRWLockExclusive(&b->lock);
            b->inSession = true;
            ReleaseSRWLockExclusive(&b->lock);
            if (run_session(b, f, done, writable, ++generation))
                failures = 0;
            CloseHandle(f);
        }
        AcquireSRWLockExclusive(&b->lock);
        b->inSession = false;
        DWORD delay = INFINITE;
        enum Status next = multiple ? Multiple : Lost;
        if (missing) {
            if (b->arrivalDuringScan && b->config.Reconnect)
                SetEvent(b->change);
        } else {
            if (b->config.Reconnect)
                delay = retry_delay(failures++);
            next = delay == INFINITE ? Failed : Recovering;
        }
        b->view = (Snapshot){.status = next};
        ReleaseSRWLockExclusive(&b->lock);
        WaitForSingleObject(b->change, delay);
    }
    CloseHandle(done);
    return 0;
}

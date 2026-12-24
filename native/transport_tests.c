// Copyright (c) 2026 SQR11211
// SPDX-License-Identifier: GPL-3.0-or-later
// White-box transport tests use the actual async reader and target cleanup.
// Default tests use no real devices. The optional live checks are never run by CTest.
#include "worker.h"
#include <hidsdi.h>
#include <setupapi.h>
#include <stdlib.h>
// Scripted SetupDi scans use NUL for matched paths. Live checks use the real APIs.
static const char *scan;
static char entry;
static HANDLE pipeHid;
static unsigned probes, online, frequencyQueries;
static USHORT vendor = 0x057e, product = 0x2009;
static BOOLEAN test_attributes(HANDLE file, PHIDD_ATTRIBUTES attr) {
    if (scan) {
        attr->VendorID = 0x057e;
        attr->ProductID = 0x2009;
        return TRUE;
    }
    if (!pipeHid || file != pipeHid)
        return HidD_GetAttributes(file, attr);
    if (attr->Size != sizeof *attr || ++probes > online)
        return FALSE;
    attr->VendorID = vendor;
    attr->ProductID = product;
    return TRUE;
}
static BOOL test_frequency(LARGE_INTEGER *value) {
    frequencyQueries++;
    return QueryPerformanceFrequency(value);
}
static bool missingClient;
static HMODULE test_load(LPCWSTR name, HANDLE file, DWORD flags) {
    if (!missingClient)
        return LoadLibraryExW(name, file, flags);
    SetLastError(ERROR_MOD_NOT_FOUND);
    return NULL;
}
static BOOL fake_enum(DWORD index) {
    entry = scan[index];
    if (entry && entry != 'E')
        return TRUE;
    SetLastError(entry == 'E' ? ERROR_GEN_FAILURE : ERROR_NO_MORE_ITEMS);
    return FALSE;
}
static unsigned destroyed;
static BOOL fake_detail(SP_DEVICE_INTERFACE_DETAIL_DATA_W *detail, DWORD *size) {
    if (size && entry != 'S' && entry != 'O') {
        *size = sizeof(*detail) + 4 * sizeof(wchar_t);
        SetLastError(ERROR_INSUFFICIENT_BUFFER);
        return FALSE;
    }
    if (detail && entry == 'M') {
        wcscpy(detail->DevicePath, L"NUL");
        return TRUE;
    }
    SetLastError(entry == 'O' || entry == 'B' ? ERROR_NOT_ENOUGH_MEMORY : ERROR_ACCESS_DENIED);
    return FALSE;
}
static NTSTATUS fake_caps(HIDP_CAPS *caps) {
    *caps = (HIDP_CAPS){
        .UsagePage = 1, .Usage = 4, .InputReportByteLength = 64, .OutputReportByteLength = 64};
    return HIDP_STATUS_SUCCESS;
}
#define SetupDiGetClassDevsW(...) (scan ? (HDEVINFO) & scan : SetupDiGetClassDevsW(__VA_ARGS__))
#define SetupDiEnumDeviceInterfaces(set, dev, guid, i, data)                                       \
    (scan ? fake_enum(i) : SetupDiEnumDeviceInterfaces(set, dev, guid, i, data))
#define SetupDiGetDeviceInterfaceDetailW(set, data, d, n, size, dev)                               \
    (scan ? fake_detail(d, size) : SetupDiGetDeviceInterfaceDetailW(set, data, d, n, size, dev))
#define SetupDiDestroyDeviceInfoList(set)                                                          \
    (scan ? (BOOL)++destroyed : SetupDiDestroyDeviceInfoList(set))
#define HidD_GetPreparsedData(f, p)                                                                \
    (scan ? (*(p) = (PHIDP_PREPARSED_DATA) & scan, TRUE) : HidD_GetPreparsedData(f, p))
#define HidP_GetCaps(p, c) (scan ? fake_caps(c) : HidP_GetCaps(p, c))
#define HidD_FreePreparsedData(p) (scan ? TRUE : HidD_FreePreparsedData(p))
#define malloc(n) (entry == 'A' ? NULL : malloc(n))
#define LoadLibraryExW test_load
#define HidD_GetAttributes test_attributes
#define QueryPerformanceFrequency test_frequency
#include "worker.c"
#undef QueryPerformanceFrequency
#undef HidD_GetAttributes
#undef LoadLibraryExW
#undef HidD_GetPreparsedData
#undef HidP_GetCaps
#undef HidD_FreePreparsedData
#undef malloc
#undef SetupDiDestroyDeviceInfoList
#undef SetupDiGetDeviceInterfaceDetailW
#undef SetupDiEnumDeviceInterfaces
#undef SetupDiGetClassDevsW
#include <stdio.h>
#define REQUIRE(x)                                                                                 \
    do {                                                                                           \
        if (!(x)) {                                                                                \
            fprintf(stderr, "line %d: %s, win32=%lu\n", __LINE__, #x, GetLastError());             \
            exit(1);                                                                               \
        }                                                                                          \
    } while (0)

static Bridge testBridge;
static unsigned sends, removals;
static bool fail;
static XUSB_REPORT last;

static int update(void *client, void *target, XUSB_REPORT r) {
    REQUIRE(!target && !client);
    last = r;
    sends++;
    return fail ? 0 : Success;
}
static int remove_pad(void *client, void *target) {
    REQUIRE(!client && !target);
    removals++;
    return Success;
}
static DWORD WINAPI cancel_later(void *event) {
    Sleep(12);
    SetEvent(event);
    return 0;
}
static void test_transport(int index) {
    wchar_t path[128];
    swprintf(path, 128, L"\\\\.\\pipe\\diva-test-%lu-%d", GetCurrentProcessId(), index);
    HANDLE reader = CreateNamedPipeW(
        path, PIPE_ACCESS_INBOUND | FILE_FLAG_OVERLAPPED | FILE_FLAG_FIRST_PIPE_INSTANCE,
        PIPE_TYPE_BYTE | PIPE_READMODE_BYTE | PIPE_REJECT_REMOTE_CLIENTS, 1, 4096, 4096, 0, NULL);
    REQUIRE(reader != INVALID_HANDLE_VALUE);
    HANDLE writer = CreateFileW(path, GENERIC_WRITE, 0, NULL, OPEN_EXISTING, 0, NULL);
    REQUIRE(writer != INVALID_HANDLE_VALUE);
    HANDLE change = CreateEventW(NULL, TRUE, FALSE, NULL),
           done = CreateEventW(NULL, TRUE, FALSE, NULL);
    REQUIRE(done && change);
    uint8_t packet[64] = {0};
    if (!index) {
        pipeHid = reader;
        online = 3;
        REQUIRE(transfer(reader, change, done, false, packet) == 0);
        vendor = 0;
        REQUIRE(transfer(reader, change, done, false, packet) == -1);
        vendor = 0x057e;
        product = 0;
        REQUIRE(transfer(reader, change, done, false, packet) == -1);
        product = 0x2009;
        REQUIRE(probes == 3);
    }
    HANDLE cancel = CreateThread(NULL, 0, cancel_later, change, 0, NULL);
    REQUIRE(cancel);
    REQUIRE(transfer(reader, change, done, false, packet) == -1);
    REQUIRE(WaitForSingleObject(cancel, 1000) == WAIT_OBJECT_0);
    CloseHandle(cancel);
    ResetEvent(change);
    // Two valid reports followed by eight invalid ones force a clean session exit.
    uint8_t data[10][64] = {{0x30, 1, 0, 2, 0, 0, 0, 8, 127, 0, 8, 127},
                            {0x30, 2, 0, 1, 0, 0, 0, 8, 127, 0, 8, 127}};
    DWORD written = 0;
    testBridge.config = defaults();
    testBridge.change = change;
    testBridge.record = true;
    testBridge.count = 14999;
    Pad p = {
        .added = true, .verified = true, .target_x360_update = update, .target_remove = remove_pad};
    if (!index) {
        // An overlay pauses after a real input. Only the next, failed probe removes the pad.
        REQUIRE(probes == 3);
        probes = 0;
        online = 1;
        REQUIRE(WriteFile(writer, data, 64, &written, NULL) && written == 64);
        Pad paused = p;
        pump(&testBridge, reader, done, 1, &paused);
        REQUIRE(probes == 2 && testBridge.view.status == Paused && testBridge.view.frames == 1);
        REQUIRE(sends == 3 && removals == 1 &&
                !memcmp(&testBridge.view.output, &(XUSB_REPORT){0}, sizeof last));
        pipeHid = NULL;
        testBridge.count = 14999;
    }
    REQUIRE(WriteFile(writer, data, sizeof data, &written, NULL) && written == sizeof data);
    sends = removals = 0;
    fail = (index % 2) != 0;
    pump(&testBridge, reader, done, 1, &p);
    if (fail) {
        Fault lastUpdate = testBridge.faults[(testBridge.faultCount - 2) % FaultCapacity];
        REQUIRE(wcsstr(lastUpdate.operation, L"vigem_target_x360_update") && lastUpdate.code == 0);
    }
    REQUIRE(testBridge.count == 15000 && testBridge.samples[14999].bytes[3] == 2);
    REQUIRE(testBridge.view.frames == 2 && testBridge.view.bad == 8);
    REQUIRE(!p.added && removals == 1 && sends == (fail ? 2u : 11u));
    REQUIRE(!memcmp(&last, &(XUSB_REPORT){0}, sizeof last));
    CloseHandle(writer);
    CloseHandle(reader);
    CloseHandle(change);
    CloseHandle(done);
}
static int wait_for_slots(int mask) {
    for (int i = 0; i < 200; i++) {
        if (slots() == mask)
            return 1;
        Sleep(10);
    }
    return 0;
}
static int check_vigem(void) {
    int baseline = slots();
    if (baseline == 15)
        return 2;
    for (int i = 0; i < 3; i++) {
        Pad pad = {0};
        if (!attach(&pad, &testBridge)) {
            fprintf(stderr, "ViGEm attach failed\n");
            return 3;
        }
        bool centered = false;
        int current = 0;
        for (int j = 0; j < 100 && !centered; j++) {
            current = slots();
            int added = current & ~baseline;
            if (added && !(added & (added - 1))) {
                int slot = 0;
                while ((added >>= 1) != 0)
                    slot++;
                XINPUT_STATE st;
                centered = XInputGetState(slot, &st) == ERROR_SUCCESS &&
                           !memcmp(&st.Gamepad, &(XUSB_REPORT){0}, 12);
            }
            if (!centered)
                Sleep(10);
        }
        detach(&pad);
        bool restored = wait_for_slots(baseline) != 0;
        printf("ViGEm %d, XInput mask %x -> %x -> %x, neutral=%d\n", i + 1, baseline, current,
               slots(), centered);
        if (!centered || !restored)
            return 4;
    }
    return 0;
}
static int check_device(void) {
    int baseline = slots();
    Bridge *b = &testBridge;
    b->config = defaults();
    b->enabled = true;
    b->change = CreateEventW(NULL, TRUE, FALSE, NULL);
    REQUIRE(b->change);
    HANDLE t = CreateThread(NULL, 0, worker, b, 0, NULL);
    REQUIRE(t);
    Snapshot result = {0};
    int mask = 0;
    for (int i = 0; i < 60; i++) {
        Sleep(100);
        AcquireSRWLockShared(&b->lock);
        result = b->view;
        ReleaseSRWLockShared(&b->lock);
        if (result.status == Running && result.hz > 0 && result.frames >= 200) {
            mask = slots();
            break;
        }
    }
    AcquireSRWLockExclusive(&b->lock);
    b->exit = true;
    SetEvent(b->change);
    ReleaseSRWLockExclusive(&b->lock);
    REQUIRE(WaitForSingleObject(t, 10000) == WAIT_OBJECT_0);
    CloseHandle(t);
    CloseHandle(b->change);
    bool restored = wait_for_slots(baseline) != 0;
    printf("HID frames=%lu rate=%.1f Hz bad=%d corrected=%d XInput %x -> %x -> %x\n", result.frames,
           result.hz, result.bad, result.corrected, baseline, mask, slots());
    return result.status == Running && !result.bad && (mask & ~baseline) && restored ? 0 : 5;
}
static void expect_status(enum Status expected) {
    for (int i = 0; i < 500; i++) {
        AcquireSRWLockShared(&testBridge.lock);
        enum Status actual = testBridge.view.status;
        ReleaseSRWLockShared(&testBridge.lock);
        if (actual == expected)
            return;
        Sleep(10);
    }
    REQUIRE(false);
}
// M = match, S/D = size/detail failure, O/B = OOM in either call,
// A = allocation failure, E = fatal enumeration error.
static void test_scan(const char *steps, bool found, bool multiple, DWORD error) {
    scan = steps;
    unsigned before = destroyed;
    bool many = false, writable = false;
    HANDLE f = find_hid(&many, &writable);
    DWORD code = GetLastError();
    REQUIRE(destroyed == before + 1 && many == multiple && writable == found);
    REQUIRE((f != INVALID_HANDLE_VALUE) == found);
    if (found)
        REQUIRE(CloseHandle(f));
    else
        REQUIRE(code == error);
    scan = NULL;
    entry = 0;
}
static void test_idle(bool missing) {
    scan = missing ? "" : "A";
    destroyed = 0;
    Bridge *b = &testBridge;
    b->exit = false;
    b->enabled = true;
    b->config = defaults();
    b->change = CreateEventW(NULL, TRUE, FALSE, NULL);
    REQUIRE(b->change);
    HANDLE t = CreateThread(NULL, 0, worker, b, 0, NULL);
    REQUIRE(t);
    expect_status(missing ? Lost : Failed);
    Sleep(1100); // A one-second poll would have enumerated again by now.
    AcquireSRWLockExclusive(&b->lock);
    b->exit = true;
    SetEvent(b->change);
    ReleaseSRWLockExclusive(&b->lock);
    REQUIRE(WaitForSingleObject(t, 2000) == WAIT_OBJECT_0);
    CloseHandle(t);
    CloseHandle(b->change);
    REQUIRE(destroyed == (missing ? 1u : 4u));
    if (!missing) {
        REQUIRE(b->faultCount == 4 && b->faults[3].code == ERROR_NOT_ENOUGH_MEMORY);
    }
    printf("%s: %u scans, idle until event\n", missing ? "absent" : "retry limit", destroyed);
}
int main(int argc, char **argv) {
    if (argc == 2) {
        bool live = !strcmp(argv[1], "--device");
        if (!live && strcmp(argv[1], "--vigem"))
            return 2;
        HANDLE lock = CreateMutexW(NULL, FALSE, L"DivaXInputBridge_SingleInstance");
        if (!lock)
            return 2;
        if (GetLastError() == ERROR_ALREADY_EXISTS) {
            CloseHandle(lock);
            fprintf(stderr, "Bridge already running\n");
            return 2;
        }
        int rc = live ? check_device() : check_vigem();
        CloseHandle(lock);
        return rc;
    }
    if (argc != 1)
        return 2;
    test_scan("SM", true, false, 0);
    test_scan("MS", true, false, 0);
    test_scan("DM", true, false, 0);
    test_scan("MD", true, false, 0);
    test_scan("S", false, false, ERROR_ACCESS_DENIED);
    test_scan("D", false, false, ERROR_ACCESS_DENIED);
    test_scan("MDM", false, true, 0);
    test_scan("ME", false, false, ERROR_GEN_FAILURE);
    test_scan("MO", false, false, ERROR_NOT_ENOUGH_MEMORY);
    test_scan("BM", false, false, ERROR_NOT_ENOUGH_MEMORY);
    test_scan("MA", false, false, ERROR_NOT_ENOUGH_MEMORY);
    puts("11 HID scan ordering and error cases passed");
    REQUIRE(retry_delay(0) == 150 && retry_delay(1) == 300 && retry_delay(2) == 600 &&
            retry_delay(3) == INFINITE);
    test_idle(true);
    test_idle(false);
    scan = NULL;
    entry = 0;
    missingClient = true;
    Pad pad = {0};
    REQUIRE(!attach(&pad, &testBridge) && !pad.dll && !pad.added);
    Fault event = testBridge.faults[(testBridge.faultCount - 1) % FaultCapacity];
    REQUIRE(event.code == ERROR_MOD_NOT_FOUND && wcsstr(event.operation, L"ViGEmClient.dll"));
    missingClient = false;
    puts("HID enumeration OOM cleanup and missing ViGEmClient diagnostics passed");
    DWORD baseline = 0, after = 0;
    for (int i = 0; i < 32; i++) {
        test_transport(i);
        REQUIRE(GetProcessHandleCount(GetCurrentProcess(), &after));
        if (!i)
            baseline = after;
    }
    REQUIRE(after <= baseline && frequencyQueries == 1);
    printf("HID pause, VID/PID mismatch and detach passed, QPC frequency queries %u\n",
           frequencyQueries);
    printf("32 cancel/reopen cycles, handles %lu -> %lu\n", baseline, after);
    return 0;
}

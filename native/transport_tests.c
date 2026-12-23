// Copyright (c) 2026 SQR11211
// SPDX-License-Identifier: GPL-3.0-or-later
// White-box transport tests use the actual async reader and target cleanup.
// Default tests use no real devices. The optional live checks are never run by CTest.
#include "worker.c"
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
    if (!index)
        REQUIRE(transfer(reader, change, done, false, packet) == 0);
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
    REQUIRE(WriteFile(writer, data, sizeof data, &written, NULL) && written == sizeof data);
    testBridge.config = defaults();
    testBridge.change = change;
    testBridge.record = true;
    testBridge.count = 14999;
    Pad p = {
        .added = true, .verified = true, .target_x360_update = update, .target_remove = remove_pad};
    sends = removals = 0;
    fail = (index % 2) != 0;
    pump(&testBridge, reader, done, 1, &p);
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
        if (!attach(&pad)) {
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
    DWORD baseline = 0, after = 0;
    for (int i = 0; i < 32; i++) {
        test_transport(i);
        REQUIRE(GetProcessHandleCount(GetCurrentProcess(), &after));
        if (!i)
            baseline = after;
    }
    REQUIRE(after <= baseline);
    printf("32 cancel/reopen cycles, handles %lu -> %lu\n", baseline, after);
    return 0;
}

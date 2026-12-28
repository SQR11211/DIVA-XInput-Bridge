// Copyright (c) 2026 SQR11211
// SPDX-License-Identifier: GPL-3.0-or-later
// Exercise the production window procedure in a separate process, with no HID,
// tray, startup registration, saved profile or visible desktop interaction.
#ifndef BRIDGE_GPU_TEST
#define BRIDGE_GPU_TEST
#endif
#include "ui.c"
#define CHECK(x)                                                                                   \
    do {                                                                                           \
        if (!(x)) {                                                                                \
            fprintf(stderr, "line %d: %s\n", __LINE__, #x);                                        \
            return 1;                                                                              \
        }                                                                                          \
    } while (0)
static void repaint(void) {
    RedrawWindow(window, NULL, NULL, RDW_INVALIDATE | RDW_UPDATENOW | RDW_ALLCHILDREN);
}
static void key(WPARAM k) {
    SendMessageW(window, WM_KEYDOWN, k, 0);
    repaint();
}
static bool notified(WPARAM change) {
    ResetEvent(bridge.change);
    SendMessageW(window, WM_DEVICECHANGE, change, 0);
    return WaitForSingleObject(bridge.change, 0) == WAIT_OBJECT_0;
}
static int test_startup_profile(void) {
    wchar_t dir[MAX_PATH], pattern[MAX_PATH + 32], copy[MAX_PATH + 32];
    DWORD len = GetTempPathW(MAX_PATH, dir);
    CHECK(len && len < MAX_PATH - 48 && GetTempFileNameW(dir, L"dva", 0, profile));
    int before = logCount;
    // GetTempFileName creates an empty file, equivalent to an interrupted write.
    read_startup_profile();
    CHECK(protectProfile && !o.Auto && o.Reconnect && logCount == before + 1);
    CHECK(wcsstr(logRows[before % 250], L"settings.ini"));
    CHECK(!load_profile(profile, &o));
    save();
    CHECK(!protectProfile && load_profile(profile, &o) && !o.Auto);
    swprintf(pattern, MAX_PATH + 32, L"%ls.*.bak", profile);
    WIN32_FIND_DATAW info;
    HANDLE search = FindFirstFileW(pattern, &info);
    CHECK(search != INVALID_HANDLE_VALUE);
    FindClose(search);
    swprintf(copy, MAX_PATH + 32, L"%ls%ls", dir, info.cFileName);
    CHECK(!info.nFileSizeLow && !info.nFileSizeHigh && DeleteFileW(copy));
    read_startup_profile();
    CHECK(!protectProfile && !o.Auto);
    CHECK(DeleteFileW(profile));
    read_startup_profile();
    CHECK(!protectProfile && o.Auto);
    puts("Invalid profile recovery, backup and fresh startup passed");
    return 0;
}
static int test_tray(void) {
    bridge.change = CreateEventW(NULL, TRUE, FALSE, NULL);
    CHECK(bridge.change);
    // The real worker stays disabled, so this never enumerates or opens a controller.
    CHECK(start_worker());
    CHECK(GetThreadPriority(thread) == THREAD_PRIORITY_ABOVE_NORMAL);
    AcquireSRWLockExclusive(&bridge.lock);
    bridge.exit = true;
    SetEvent(bridge.change);
    ReleaseSRWLockExclusive(&bridge.lock);
    CHECK(WaitForSingleObject(thread, 2000) == WAIT_OBJECT_0);
    CloseHandle(thread);
    thread = NULL;
    bridge.exit = false;
    o.Tray = o.Reconnect = 1;
    enabled = trayOk = bridge.enabled = true;
    bridge.view.status = Searching;
    CHECK(!notified(DBT_DEVICEARRIVAL) && bridge.arrivalDuringScan);
    bridge.view.status = Failed;
    CHECK(!notified(DBT_DEVICEARRIVAL));
    bridge.view.status = Recovering;
    CHECK(!notified(DBT_DEVNODES_CHANGED));
    bridge.view.status = Lost;
    CHECK(notified(DBT_DEVNODES_CHANGED) && notified(DBT_DEVICEARRIVAL));
    CHECK(!notified(DBT_DEVICEREMOVECOMPLETE));
    bridge.suspended = true;
    CHECK(!notified(DBT_DEVNODES_CHANGED));
    bridge.suspended = false;
    bridge.enabled = false;
    CHECK(!notified(DBT_DEVICEARRIVAL));
    bridge.enabled = true;
    o.Reconnect = 0;
    CHECK(!notified(DBT_DEVICEARRIVAL));
    o.Reconnect = 1;
    bridge.inSession = true;
    bridge.view.status = Running;
    CHECK(!notified(DBT_DEVICEARRIVAL));
    bridge.view.status = Paused;
    CHECK(!notified(DBT_DEVNODES_CHANGED));

    page = 2;
    repaint();
    bool accelerated = viewport != 0;
    DWORD gdi = 0, handles = 0, lastGdi = 0, lastHandles = 0;
    for (int i = 0; i < 12; i++) {
        page = (i % 2) ? 5 : 2;
        repaint();
        if (page == 2) {
            CHECK(!accelerated || viewport);
            SetWindowPos(window, NULL, 0, 0, 830, 540, SWP_NOMOVE | SWP_NOACTIVATE | SWP_NOZORDER);
            repaint();
            CHECK(!accelerated || viewport);
            SetWindowPos(window, NULL, 0, 0, 1020, 706, SWP_NOMOVE | SWP_NOACTIVATE | SWP_NOZORDER);
            repaint();
        } else
            CHECK((HFONT)SendMessageW(logView, WM_GETFONT, 0, 0) == screen.font[3]);
        if ((i / 2) % 2)
            SendMessageW(window, WM_SIZE, SIZE_MINIMIZED, 0);
        else
            SendMessageW(window, WM_CLOSE, 0, 0);
        CHECK(IsWindow(window) && !IsWindowVisible(window));
        SendMessageW(window, WM_PAINT, 0, 0);
        CHECK(!screen.dc && !spare.dc && !checks && gpu_released() && !viewport);
        CHECK((HFONT)SendMessageW(logView, WM_GETFONT, 0, 0) == GetStockObject(DEFAULT_GUI_FONT));
        CHECK(!KillTimer(window, 1));
        CHECK(bridge.inSession && WaitForSingleObject(bridge.change, 0) == WAIT_TIMEOUT);
        lastGdi = GetGuiResources(GetCurrentProcess(), GR_GDIOBJECTS);
        CHECK(GetProcessHandleCount(GetCurrentProcess(), &lastHandles));
        if (i == 3) {
            gdi = lastGdi;
            handles = lastHandles;
        }
        if (i == 1) {
            int prior = logCount;
            bridge.faults[0] =
                (Fault){.operation = L"ViGEmClient.dll / LoadLibrary", .code = ERROR_MOD_NOT_FOUND};
            bridge.faults[1] =
                (Fault){.operation = L"ViGEmBus / vigem_connect", .code = 0xe0000001};
            bridge.faultCount = 2;
            bridge.view.status = Monitor;
            CHECK(wake_window(window) && IsWindowVisible(window));
            CHECK(wcsstr(logRows[prior % 250], L"ViGEmClient.dll") &&
                  wcsstr(lastFault, L"0xE0000001"));
            CHECK(wcsstr(logRows[(prior + 1) % 250], L"vigem_connect"));
            prior = logCount;
            update();
            CHECK(logCount == prior);
            puts("Duplicate launch restore and buffered diagnostics passed");
        } else
            CHECK(show_ui(SW_SHOWNOACTIVATE));
        repaint();
        CHECK(screen.dc && screen.pixels[0] == Side && count >= 7 && !renderFailed);
        if (page == 2)
            CHECK(!accelerated || viewport);
        else
            CHECK(IsWindowVisible(logView) &&
                  (HFONT)SendMessageW(logView, WM_GETFONT, 0, 0) == screen.font[3]);
    }
    printf("12 tray cycles, GPU=%d, hidden GDI %lu -> %lu, handles %lu -> %lu\n", accelerated, gdi,
           lastGdi, handles, lastHandles);
    CHECK(lastGdi <= gdi && lastHandles <= handles);
    puts("Worker priority ABOVE_NORMAL and device wake gates passed");
    CloseHandle(bridge.change);
    bridge.change = NULL;
    return 0;
}
int main(void) {
    HINSTANCE app = GetModuleHandleW(NULL);
    WNDCLASSW wc = {
        .lpfnWndProc = proc, .hInstance = app, .lpszClassName = L"DivaNativeWindowTest"};
    CHECK(RegisterClassW(&wc));
    offline = true;
    CHECK(test_startup_profile() == 0);
    window = CreateWindowExW(WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW, wc.lpszClassName, L"",
                             WS_POPUP | WS_CLIPCHILDREN, -16000, -16000, 1020, 706, NULL, NULL, app,
                             NULL);
    CHECK(window);
    logView = CreateWindowExW(0, L"EDIT", L"",
                              WS_CHILD | WS_VSCROLL | ES_MULTILINE | ES_READONLY | ES_AUTOVSCROLL,
                              0, 0, 0, 0, window, NULL, app, NULL);
    CHECK(logView && show_ui(SW_SHOWNOACTIVATE));
    repaint();
    CHECK(screen.dc && count >= 7);
    page = 1;
    repaint();
    if (viewport && maxScroll) {
        Surface frame = {0};
        CHECK(resize_surface(&frame, screen.width, viewport, screen.scale, o.Japanese));
        for (int i = 1; i <= 2; i++) {
            page = i;
            repaint();
            CHECK(viewport && maxScroll > 0);
            RECT first = regions[7].rect;
            unsigned before = paints;
            int y = thumb.top + 4;
            SendMessageW(window, WM_LBUTTONDOWN, MK_LBUTTON, MAKELPARAM(thumb.left, y));
            SendMessageW(window, WM_MOUSEMOVE, MK_LBUTTON, MAKELPARAM(thumb.left, y + 55));
            gpu_capture = &frame;
            repaint();
            gpu_capture = NULL;
            CHECK(viewport && dragging && scroll[i] > 0 && paints == before && IsRectEmpty(&dirty));
            CHECK(regions[7].rect.top == first.top - scroll[i]);
            // Compare RGB only. Alpha is ignored by the HWND swap chain.
            viewport = 0;
            CHECK(prepare(frame.width, frame.height, frame.scale, o.Japanese));
            draw();
            GdiFlush();
            int differences = 0;
            for (int p = 0; p < frame.width * frame.height; p++)
                if ((frame.pixels[p] ^ screen.pixels[p]) & 0xffffff)
                    differences++;
            printf("GPU page %d: %d differing RGB pixels\n", i, differences);
            CHECK(!differences);
            SendMessageW(window, WM_LBUTTONUP, 0, MAKELPARAM(thumb.left, y + 55));
            CHECK(!dragging);
            key(VK_HOME);
        }
        free_surface(&frame);
    } else
        puts("GPU scroll unavailable at this size, testing software path");
    DWORD baseline = 0, total = 0;
    for (int n = 0; n < 12; n++) {
        for (int i = 0; i < 7; i++) {
            focus = i + 1;
            key(VK_RETURN);
            CHECK(page == i);
            CHECK(!!IsWindowVisible(logView) == (page == 5));
            if (i == 1) {
                focus = MapBase;
                key(VK_F4);
                CHECK(popup == MapBase);
                key(VK_END);
                CHECK(focus == Target + 17);
                key(VK_ESCAPE);
                CHECK(popup < 0 && focus == MapBase);
            }
            if (i == 2) {
                key(VK_HOME);
                SendMessageW(window, WM_MOUSEWHEEL, MAKEWPARAM(0, (WORD)-120), 0);
                CHECK(motion.moving);
                for (int k = 0; k < 15 && motion.moving; k++) {
                    motion.tick -= 40;
                    step_scroll();
                }
                repaint();
                CHECK(!motion.moving && scroll[2] > 0);
                key(VK_END);
                CHECK(maxScroll > 0 && scroll[2] == maxScroll);
                key(VK_HOME);
                CHECK(!scroll[2]);
            }
            if (i == 4) {
                CHECK(hit(d(260), d(490)) == SteamFilter);
                steamState = SteamBlocked;
                repaint();
                CHECK(cache->cells[12].state & 4);
                steamState = SteamAllowed;
                repaint();
                CHECK(!(cache->cells[12].state & 4));
            }
            if (i == 5) {
                for (int j = 0; j < 51; j++)
                    note(L"HID");
                repaint();
                CHECK(GetWindowTextLengthW(logView) > 0);
            }
        }
        SetWindowPos(window, NULL, 0, 0, 800, 500, SWP_NOMOVE | SWP_NOACTIVATE | SWP_NOZORDER);
        repaint();
        SetWindowPos(window, NULL, 0, 0, 1020, 706, SWP_NOMOVE | SWP_NOACTIVATE | SWP_NOZORDER);
        repaint();
        CHECK(!renderFailed && screen.width == 1020 && screen.height == 706);
        total = GetGuiResources(GetCurrentProcess(), GR_GDIOBJECTS);
        if (n == 1)
            baseline = total;
    }
    CHECK(total <= baseline);
    CHECK(test_tray() == 0);
    CHECK(DestroyWindow(window));
    UnregisterClassW(wc.lpszClassName, app);
    printf("84 navigations, GDI objects %lu -> %lu\n", baseline, total);
    return 0;
}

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
int main(void) {
    HINSTANCE app = GetModuleHandleW(NULL);
    WNDCLASSW wc = {
        .lpfnWndProc = proc, .hInstance = app, .lpszClassName = L"DivaNativeWindowTest"};
    CHECK(RegisterClassW(&wc));
    offline = true;
    o = defaults();
    window = CreateWindowExW(WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW, wc.lpszClassName, L"",
                             WS_POPUP | WS_CLIPCHILDREN, -16000, -16000, 1020, 706, NULL, NULL, app,
                             NULL);
    CHECK(window);
    logBrush = CreateSolidBrush(RGB(28, 36, 46));
    logView = CreateWindowExW(0, L"EDIT", L"",
                              WS_CHILD | WS_VSCROLL | ES_MULTILINE | ES_READONLY | ES_AUTOVSCROLL,
                              0, 0, 0, 0, window, NULL, app, NULL);
    CHECK(logBrush && logView);
    ShowWindow(window, SW_SHOWNOACTIVATE);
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
    CHECK(DestroyWindow(window));
    release_pages();
    if (checks)
        CloseThemeData(checks);
    DeleteObject(logBrush);
    UnregisterClassW(wc.lpszClassName, app);
    printf("84 navigations, GDI objects %lu -> %lu\n", baseline, total);
    return 0;
}

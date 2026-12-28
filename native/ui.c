// Copyright (c) 2026 SQR11211
// SPDX-License-Identifier: GPL-3.0-or-later
#include "gpu.h"
#include "steam.h"
#include "worker.h"
#include <commdlg.h>
#include <dbt.h>
#include <math.h>
#include <shellapi.h>
#include <stdio.h>
#include <windowsx.h>

enum {
    BG = 0x171d25,
    Side = 0x202731,
    Row = 0x252f3c,
    Well = 0x1c242e,
    Ink = 0xe5eaf0,
    Muted = 0xa7b5c5,
    Blue = 0x66c0f4,
    Active = 0x364c62,
    Green = 0x8bc53f,
    Gold = 0xffbc78,
    Hot = 0x456481
};
enum {
    Toggle = 10,
    Reconnect,
    Language,
    Import,
    Export,
    Login,
    ResetKeys,
    Swap,
    Record,
    ExportLog,
    Defaults,
    Quit,
    Driver,
    SteamFilter,
    Engine = 60,
    Trigger,
    Hold,
    Reverse,
    Glitches,
    Pulse,
    Strength,
    Manual,
    Deadzone,
    MapBase = 100,
    LearnBase = 200,
    Flag = 400,
    Target = 500
};
#define T(zh, en, ja) (o.Japanese ? L##ja : o.English ? L##en : L##zh)
#define APP L"DIVA XInput Bridge"
#define RUNKEY L"Software\\Microsoft\\Windows\\CurrentVersion\\Run"
#define TRAY_MSG (WM_APP + 1)
#define RESTORE_MSG (WM_APP + 2)
#define WINDOW_CLASS L"DivaBridgeC17"

static Bridge bridge;
static HANDLE thread;
static HWND window;
static NOTIFYICONDATAW tray;
#include <uxtheme.h>
#include <vsstyle.h>
static bool pending, offline;
static HTHEME checks;
static HWND logView;
static int logRevision = -1;
static bool trayOk, login, enabled, recording, protectProfile;
static enum SteamState steamState = SteamUnavailable;
static wchar_t profile[MAX_PATH], startup[MAX_PATH + 16];
static Surface screen, spare;
typedef struct {
    wchar_t text[512];
    Color fg;
    int state;
} CellImage;
typedef struct {
    bool valid;
    int page, offset, language, hover, focus, viewport;
    unsigned wave;
    enum Status status;
    SwitchProState input;
    int bits[18];
    CellImage cells[100];
} PageImage;
static PageImage images[2], *cache = &images[0];
static bool redraw;
static unsigned waveRevision;
// Nonzero only while rendering a full scrollable page into the atlas.
static int viewport;
static int client_height(void) { return viewport ? viewport : screen.height; }
static RECT dirty;
static unsigned paints;
static int page, cachedPage = -1;
static void reset_log_font(void) {
    if (logView)
        SendMessageW(logView, WM_SETFONT, (WPARAM)GetStockObject(DEFAULT_GUI_FONT), FALSE);
}
static bool prepare(int width, int height, double zoom, bool japanese) {
    bool resized = screen.width != width || screen.height != height || screen.scale != zoom ||
                   screen.japanese != japanese;
    if (resized) {
        reset_log_font();
        free_surface(&spare);
        images[0].valid = images[1].valid = false;
    } else if (page != cachedPage && ((int64_t)width * height <= 4194304)) {
        // Two owned DIBs at most. Skip the spare above 16 MiB per buffer.
        Surface tmp = screen;
        screen = spare;
        spare = tmp;
        cache = cache == images ? images + 1 : images;
    }
    cachedPage = page;
    return resize_surface(&screen, width, height, zoom, japanese);
}
static void release_pages(void) {
    reset_log_font();
    gpu_close();
    if (checks) {
        CloseThemeData(checks);
        checks = NULL;
    }
    viewport = 0;
    free_surface(&screen);
    free_surface(&spare);
    free_panel();
    images[0].valid = images[1].valid = false;
    cachedPage = -1;
}
static MappingOptions o;
static Snapshot view;
static int hover, focus, pressed, learning = -1, popup = -1, samples;
static unsigned learnSession;
static int learnCycle;
static const wchar_t *targets[] = {L"Off", L"A",    L"B",     L"X",  L"Y",  L"↑",
                                   L"↓",   L"←",    L"→",     L"LB", L"RB", L"LT",
                                   L"RT",  L"Back", L"Start", L"LS", L"RS", L"Guide"};
static const wchar_t *keys[] = {L"X  △", L"Y  □", L"B  ×", L"A  ○", L"↑",    L"↓",
                                L"←",    L"→",    L"L",    L"R",    L"ZL",   L"ZR",
                                L"−",    L"+",    L"L3",   L"R3",   L"Home", L"Capture"};
static const wchar_t *modes[] = {L"Stock", L"Enhanced (NORMAL)", L"Enhanced (ARCADE)"};
static const wchar_t *marks[] = {L"—", L"NORMAL", L"ARCADE"};
static int history[140][4], cursor, used, identical;
static bool historyConnected;
static wchar_t logRows[250][128];
static int logCount;
static unsigned faultsSeen;
static wchar_t lastFault[100];
static void note_at(SYSTEMTIME t, const wchar_t *msg) {
    swprintf(logRows[logCount++ % 250], 128, L"%02d-%02d %02d:%02d:%02d.%03d  %.100ls", t.wMonth,
             t.wDay, t.wHour, t.wMinute, t.wSecond, t.wMilliseconds, msg);
}
static void note(const wchar_t *msg) {
    SYSTEMTIME t;
    GetLocalTime(&t);
    note_at(t, msg);
}
static const wchar_t *status(void) {
    const wchar_t *items[] = {T("已停止", "Stopped", "停止中"),
                              T("搜尋 USB 裝置", "Searching for USB", "USB 検索中"),
                              T("請只連接一台手把", "Multiple devices", "複数のデバイス"),
                              T("已連接", "Connected", "接続済み"),
                              T("已連接", "Connected", "接続済み"),
                              T("連線中斷", "Disconnected", "切断"),
                              T("訊號暫停", "Stream paused", "一時停止"),
                              T("重試中", "Retrying", "再試行中"),
                              T("連線失敗", "Connection failed", "接続失敗")};
    return items[view.status];
}

typedef struct {
    RECT rect;
    int id;
} Region;
static Region regions[100];
static int count;
static int hit(int x, int y) {
    if (!screen.scale)
        return 0;
    POINT p = {x, y};
    for (int i = count - 1; i >= 0; i--)
        if (PtInRect(&regions[i].rect, p))
            return regions[i].id;
    return 0;
}
static void rect(int x, int y, int w, int h, Color c) {
    if (viewport) {
        RECT area = {x, y, x + w, y + h};
        UnionRect(&dirty, &dirty, &area);
    }
    box(&screen, x, y, w, h, c);
}

static int *flags[] = {&o.SliderCenterBridge, &o.InvertY, &o.SwapSticks, &o.SliderToRightStick,
                       &o.TriggerFromZLZR,    &o.Auto,    &o.Reconnect,  &o.Tray};
typedef enum { UiLabel, UiButton, UiDropdown, UiToggle, UiPadSlot, UiScopeSlot, UiNativeSlot } Kind;
typedef struct {
    Kind kind;
    int font;
    Color fg, bg;
    int id;
    const wchar_t *text[3];
} Cell;
typedef struct {
    int y, h;
    Color bg;
    int first, n, weights[6];
} Band;
typedef struct {
    int height, count;
    const Band *bands;
    const Cell *cells;
} Page;
#include "layout.inc"
static int lang(void) { return o.Japanese ? 2 : o.English ? 1 : 0; }
static int d(int n) { return (int)nearbyint(n * screen.scale); }
static int scroll[7], maxScroll, popTop, dragY, dragStart;
static bool dragging, renderFailed;
static RECT thumb, anchor;

static int *values[] = {
    &o.SliderMode,         &o.SliderTriggerPct, &o.SliderHoldMs,    &o.SliderReversalPct,
    &o.SliderGlitchFrames, &o.SliderMinPulseMs, &o.SliderOutputPct, &o.Mode};
static int low[] = {0, 5, 20, 6, 0, 0, 50, 0, 0}, step[] = {1, 1, 10, 1, 1, 8, 5, 1, 1},
           length[] = {3, 31, 19, 45, 6, 9, 11, 3, 31};
static int choices(int id) {
    if (id >= MapBase && id < MapBase + 18)
        return 18;
    if (id == Language)
        return 3;
    if (id < Engine || id > Deadzone)
        return 0;
    return length[id - Engine];
}
static int choice(int id) {
    if (id >= MapBase && id < MapBase + 18)
        return o.Map[id - MapBase];
    if (id == Language)
        return lang();
    int i = id - Engine;
    if (id == Deadzone)
        return (int)nearbyint(o.Deadzone * 100);
    if (i < 0 || i >= 8)
        return 0;
    return (*values[i] - low[i] + (step[i] - 1) / 2) / step[i];
}
static const wchar_t *option(int id, int idx) {
    static wchar_t b[48];
    if (idx < 0 || idx >= choices(id))
        return L"";
    if (id >= MapBase)
        return idx ? targets[idx] : T("停用", "Off", "無効");
    if (id == Language) {
        const wchar_t *names[] = {L"繁體中文", L"English", L"日本語"};
        return names[idx];
    }
    if (id == Manual)
        return marks[idx];
    if (id == Engine)
        return idx == 0   ? cellsSlider[15].text[lang()]
               : idx == 1 ? L"Enhanced NORMAL"
                          : L"Enhanced ARCADE";
    if (id < Engine || id > Deadzone)
        return L"";
    int n = low[id - Engine] + step[id - Engine] * idx;
    if (id == Glitches && !n)
        return T("0（關閉）", "0 (Off)", "0（オフ）");
    if (id == Pulse && !n)
        return T("0 ms（關閉）", "0 ms (Off)", "0 ms（オフ）");
    swprintf(b, 48,
             id == Glitches              ? L"%d (%d ms)"
             : id == Hold || id == Pulse ? L"%d ms"
                                         : L"%d%%",
             n, n * 8);
    return b;
}
static void region(int id, int x, int y, int w, int h) {
    if (count < 100)
        regions[count++] = (Region){{x, y, x + w, y + h}, id};
}
static void scope(int x, int y, int w, int h) {
    int half = (h - 12) / 2, plot = w - 44;
    rect(x + 36, y + 6 + half, plot + 1, 1, 0x54667a);
    for (int i = 0; i < 2; i++) {
        int mid = y + 6 + half / 2 + half * i;
        rect(x + 36, mid, plot + 1, 1, 0x364454);
        label(&screen, x + 5, mid - 6, 30, 13, i ? L"RX" : L"LX", 4, 0, Muted);
        for (int k = 0; k < 2; k++)
            for (int j = 1; j < used; j++) {
                int a = (cursor + 140 - used + j - 1) % 140, b = (a + 1) % 140;
                double amp = half * .42 / (k ? 32767. : 32768.);
                double x1 = x + 36 + (140 - used + j - 1) * plot / 139.,
                       x2 = x + 36 + (140 - used + j) * plot / 139.;
                double y1 = mid - history[a][i + 2 * k] * amp,
                       y2 = mid - history[b][i + 2 * k] * amp;
                if (k)
                    trace_segment(&screen, x1, y1, x2, y2, i ? Green : Blue);
                else
                    line(&screen, (int)nearbyint(x1), (int)nearbyint(y1), (int)nearbyint(x2),
                         (int)nearbyint(y2), 1, 0x8c9eb2);
            }
    }
    if (used >= 2 && !view.input.Connected)
        label(&screen, x + 42, y + 6, 40, 14, L"—", 4, 0, Muted);
}
static void summary(int index, wchar_t *buf) {
    static const unsigned masks[] = {0,   4096, 8192, 16384, 32768, 1,  2,  4,   8,
                                     256, 512,  0,    0,     32,    16, 64, 128, 1024};
    for (int i = 0; i < (index == 9 ? 24 : 18); i++) {
        wchar_t bit[16];
        const wchar_t *name;
        if (index == 11) {
            if (!(i == 11   ? view.output.bLeftTrigger
                  : i == 12 ? view.output.bRightTrigger
                            : view.output.wButtons & masks[i]))
                continue;
            name = targets[i];
        } else if (index == 9) {
            if (!(view.input.Buttons & (1u << i)))
                continue;
            swprintf(bit, 16, L"B%d.%d", 3 + i / 8, i % 8);
            name = bit;
        } else {
            if (!(view.input.Buttons & (1u << o.Bits[i])))
                continue;
            name = cellsTest[15 + i].text[lang()];
        }
        if (*buf)
            wcscat(buf, L"   ");
        wcscat(buf, name);
    }
    if (!*buf)
        wcscpy(buf, T("全部放開", "Released", "すべてオフ"));
}
static const wchar_t *dynamic_text(int i, const Cell *c, Color *fg, wchar_t *buf) {
    const wchar_t *v = c->text[lang()];
    int id = c->id;
    SwitchProState a = view.input;
    XUSB_REPORT r = view.output;
    bool output = view.status == Running;
    if (page == 4 && i == 13 && steamState == SteamUnavailable)
        return T("無法讀取 Steam 設定。請確認已安裝 Steam 並至少啟動過一次。",
                 "Steam settings unavailable. Install and launch Steam at least once.",
                 "Steam 設定を読み込めません。Steam を一度起動してください。");
    if (c->kind == UiDropdown || (id >= MapBase && id < LearnBase))
        return option(id, choice(id));
    if (page == 0) {
        if (i == 2 && enabled)
            return T("停止轉譯", "Stop", "変換を停止");
        if (i == 6 && a.Connected) {
            *fg = Green;
            return L"057E:2009   /   Switch HID";
        }
        if (i == 8)
            return output                                ? L"Xbox 360   /   XInput"
                   : (offline || view.status == Monitor) ? v
                                                         : T("未掛載", "Not attached", "未接続");
        if (i == 10 && output)
            return T("ViGEmBus   /   已連線", "ViGEmBus   /   Connected",
                     "ViGEmBus   /   接続済み");
        if (i == 12)
            swprintf(buf, 512, L"%ls   /   %ls",
                     o.Japanese && o.SliderMode ? option(Engine, o.SliderMode)
                                                : modes[o.SliderMode],
                     marks[o.Mode]);
        if (i == 14 && view.hz)
            swprintf(buf, 512, L"%.1f Hz", view.hz);
        if (i == 15 && protectProfile) {
            *fg = Gold;
            return T("settings.ini 無法讀取，已使用預設值並關閉自動啟動轉譯。",
                     "Cannot read settings.ini. Defaults loaded, automatic translation disabled.",
                     "settings.ini を読み込めません。初期設定を使用し、自動変換を停止しました。");
        }
        if (i == 15 && *lastFault &&
            (view.status == Monitor || view.status == Failed || view.status == Recovering)) {
            *fg = Gold;
            swprintf(buf, 512, L"%ls   /   %ls",
                     view.status == Monitor ? T("僅監視輸入", "Monitor only", "入力のみ")
                                            : status(),
                     lastFault);
            return buf;
        }
        if (i == 15 && view.awaiting) {
            *fg = Gold;
            return T("啟動遊戲前請按放一個大鍵，讓 XInput 更新初始軸值。",
                     "Before playing, press and release a face button to sync XInput axes.",
                     "ゲーム起動前に大ボタンを一度押して離し、XInput の軸を同期してください。");
        }
        if (i == 15 && (view.status == Monitor || view.status == Multiple)) {
            *fg = Gold;
            return view.status == Multiple
                       ? T("請只連接一台控制器", "Connect only one controller",
                           "1台だけ接続してください")
                       : T("僅監視輸入，請檢查 ViGEmClient.dll 與 ViGEmBus。",
                           "Monitor only. Check ViGEmClient.dll and ViGEmBus.",
                           "入力のみ。ViGEmClient.dll と ViGEmBus を確認してください。");
        }
    }
    if (page == 1) {
        if (i == 1) {
            MappingOptions standard = defaults();
            if (memcmp(standard.Map, o.Map, sizeof o.Map) ||
                memcmp(standard.Bits, o.Bits, sizeof o.Bits)) {
                const wchar_t *suffix = wcsstr(v, L"   /");
                if (suffix)
                    swprintf(buf, 512, L"%ls%ls", T("自訂", "Custom", "カスタム"), suffix);
            }
        }
        if (i == 6 && learning >= 0)
            swprintf(
                buf, 512, L"%ls%ls",
                T("請按下並放開  ", "Press and release  ", "次のボタンを押して離してください　 "),
                cellsMapping[11 + 4 * learning].text[lang()]);
        else if (i == 6 && a.Connected)
            return T("選擇要辨識的按鍵", "Select a key to learn", "検出するボタンを選んでください");
        if (i >= 11) {
            int key = (i - 11) / 4, bit = o.Bits[key];
            if ((i - 11) % 4 == 1)
                swprintf(buf, 512, L"B%d.%d", 3 + bit / 8, bit % 8);
            if ((i - 11) % 4 == 0 && (a.Buttons & (1u << bit)))
                *fg = Green;
            if (id == LearnBase + key && key == learning)
                return T("取消", "Cancel", "キャンセル");
        }
    }
    if (page == 2 || page == 3) {
        if (i == (page == 2 ? 6 : 3) && a.Connected)
            swprintf(buf, 512, L"%4d %4d   /  %4d %4d", a.LX, a.LY, a.RX, a.RY);
        if (i == (page == 2 ? 8 : 5) && output)
            swprintf(buf, 512, L"%6d %6d / %6d %6d", r.sThumbLX, r.sThumbLY, r.sThumbRX,
                     r.sThumbRY);
    }
    if (page == 2) {
        if (i == 1 && o.SliderMode)
            return o.SliderMode == 1
                       ? T("Enhanced NORMAL  ·  實體開關請切至 "
                           "NORMAL，由軟體將絕對位置即時轉為街機滑動。",
                           "Enhanced NORMAL  ·  Set physical switch to NORMAL. Converts absolute "
                           "position to arcade slides.",
                           "Enhanced NORMAL  ·  本体を NORMAL "
                           "に切り替えてください。タッチ位置の変化からスライド方向を判定します。")
                       : T("Enhanced ARCADE  ·  實體開關請切至 "
                           "ARCADE，濾除初觸與滑中雜訊並強化首階反應。",
                           "Enhanced ARCADE  ·  Set physical switch to ARCADE. Filters "
                           "touch-down/mid-slide glitches and boosts response.",
                           "Enhanced ARCADE  ·  本体を ARCADE "
                           "に切り替えてください。タッチ時やスライド中のノイズを抑え、初動の反応を"
                           "改善します。");
        if (i == 10 && a.Connected) {
            const wchar_t *states[] = {T("待機", "Idle", "待機"), T("觸碰", "Touch", "タッチ"),
                                       T("← 左滑", "← Left", "← 左"),
                                       T("右滑 →", "Right →", "右 →"),
                                       T("搖桿直通", "Stick", "スティック")};
            swprintf(buf, 512, L"%ls (Δ%5d) / %ls (Δ%5d)", states[view.slider.LeftState],
                     view.slider.LeftDelta, states[view.slider.RightState], view.slider.RightDelta);
        }
        if (i == 12 && a.Connected)
            swprintf(buf, 512, L"%d   /   %ls", view.slider.GlitchesFiltered,
                     view.slider.CenterBridged ? T("已銜接", "Active", "連携中") : L"—");
    }
    if (page == 3) {
        if (i >= 15 && (a.Buttons & (1u << o.Bits[i - 15])))
            *fg = Green;
        if (((i == 7 || i == 9) && a.Connected) || (i == 11 && output))
            summary(i, buf);
        if (i == 13 && view.cycle > 0)
            swprintf(buf, 512, L"B%d.%d   ·   #%d", 3 + view.lastBit / 8, view.lastBit % 8,
                     view.cycle);
    }
    if (page == 5) {
        if (i == 2 && view.frames)
            swprintf(buf, 512, L"0x%02X   /   %d   /   %.1f Hz", view.raw[0], view.length, view.hz);
        if (i == 4)
            swprintf(buf, 512, L"%lu   /   %lu   /   %d   /   %d", view.frames, view.replies,
                     view.bad, view.corrected);
        if (i == 6 && output)
            swprintf(buf, 512, L"%.4f ms", view.ms);
        if (i == 8 && view.frames)
            for (int k = 0; k < view.length; k++)
                swprintf(buf + 3 * k, 4, L"%02X%lc", view.raw[k], k % 16 == 15 ? L'\n' : L' ');
        if (i == 9 && pending)
            return T("儲存 CSV", "Save CSV", "CSV を保存");
        if (i == 9 && recording)
            swprintf(buf, 512, L"%ls   %d", T("停止並儲存", "Stop and save", "停止して保存"),
                     samples);
    }
    return *buf ? buf : v;
}
static void paint_cell(const Cell *c, int idx, int x, int y, int w, int h, Color background) {
    int id = c->id;
    Color fg = c->fg;
    wchar_t buf[512] = {0};
    const wchar_t *v = dynamic_text(idx, c, &fg, buf);
    bool disabled = (offline && (id == Toggle || id == Reconnect)) ||
                    (id >= LearnBase && id < LearnBase + 18 && !view.input.Connected) ||
                    (id == Record && !view.input.Connected && !recording && !pending);
    if (disabled) {
        fg = Muted;
        id = 0;
    }
    bool hot = id && id == hover;
    if (id)
        region(id, x, y - (viewport ? scroll[page] : 0), w, h);
    if (y + h <= 0 || y >= screen.height)
        return;
    if (idx < 0 || idx >= 100) {
        renderFailed = true;
        return;
    }
    CellImage *old = &cache->cells[idx];
    int state = (hot ? 1 : 0) | (id && id == focus ? 2 : 0);
    if (c->kind == UiToggle && id != Login && id != SteamFilter && (id < Flag || id >= Flag + 8)) {
        renderFailed = true;
        return;
    }
    if (c->kind == UiToggle && (id == Login         ? login
                                : id == SteamFilter ? steamState == SteamBlocked
                                                    : *flags[id - Flag]))
        state |= 4;
    if (!redraw && c->kind == UiScopeSlot && viewport && cache->wave == waveRevision)
        return;
    if (!redraw && c->kind != UiScopeSlot && c->kind != UiNativeSlot) {
        if (c->kind == UiPadSlot) {
            if (!memcmp(&view.input, &cache->input, sizeof view.input) &&
                !memcmp(o.Bits, cache->bits, sizeof o.Bits))
                return;
        } else if (old->fg == fg && old->state == state && !wcscmp(v, old->text))
            return;
    }
    if (!redraw && c->kind != UiNativeSlot)
        rect(x, y, w, h, background);
    old->fg = fg;
    old->state = state;
    wcsncpy(old->text, v, 511);
    old->text[511] = 0;
    paints++;
    switch (c->kind) {
    case UiPadSlot:
        if (!panel(&screen, x, y, w, h,
                   page == 0   ? 2
                   : page == 2 ? 0
                               : 1,
                   background, &o, view.input))
            renderFailed = true;
        break;
    case UiScopeSlot:
        scope(x, y, w, h);
        break;
    case UiNativeSlot:
        if (logView) {
            SetWindowPos(logView, NULL, x, y, w, h, SWP_NOZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW);
            SendMessageW(logView, WM_SETFONT, (WPARAM)screen.font[3], FALSE);
            if (logRevision != logCount) {
                static wchar_t logs[250 * 132];
                logs[0] = 0;
                for (int j = max(0, logCount - 250); j < logCount; j++) {
                    wcscat(logs, logRows[j % 250]);
                    wcscat(logs, L"\r\n");
                }
                SetWindowTextW(logView, logs);
                SendMessageW(logView, EM_SETSEL, (WPARAM)wcslen(logs), (LPARAM)wcslen(logs));
                SendMessageW(logView, EM_SCROLLCARET, 0, 0);
                logRevision = logCount;
            }
        }
        break;
    case UiLabel:
        label(&screen, x, y, w, h, v, c->font, DT_WORDBREAK, fg);
        break;
    case UiButton:
        rect(x, y, w, h, hot ? Hot : c->bg);
        if (id >= MapBase && id < LearnBase) {
            label(&screen, x + d(7), y, w - d(23), h, v, c->font, 0, fg);
            label(&screen, x, y, w, h, L"▾", 0, DT_RIGHT | DT_WORDBREAK, Blue);
        } else
            label(&screen, x, y, w, h, v, c->font, DT_CENTER, fg);
        break;
    case UiToggle: {
        bool on = (state & 4) != 0;
        if (!checks)
            checks = OpenThemeData(window, L"BUTTON");
        SIZE glyph = {d(13), d(13)};
        int glyphState = (on ? CBS_CHECKEDNORMAL : CBS_UNCHECKEDNORMAL) + (hot ? 1 : 0);
        if (checks)
            GetThemePartSize(checks, screen.dc, BP_CHECKBOX, glyphState, NULL, TS_TRUE, &glyph);
        int size = glyph.cx, left = x + d(2), top = y + (h - glyph.cy) / 2;
        RECT glyphBox = {left, top, left + size, top + glyph.cy};
        if (!checks || FAILED(DrawThemeBackground(checks, screen.dc, BP_CHECKBOX, glyphState,
                                                  &glyphBox, NULL)))
            DrawFrameControl(screen.dc, &glyphBox, DFC_BUTTON,
                             DFCS_BUTTONCHECK | (on ? DFCS_CHECKED : 0));
        GdiFlush();
        int offset = d(2) + size + max(6, size / 2);
        label(&screen, x + offset, y, w - offset, h, v, 0, 0, fg);
        break;
    }
    case UiDropdown: {
        int bw = max(18, min(h, w / 4));
        rect(x, y, w, h, 0x526478);
        rect(x + 1, y + 1, w - 2, h - 2, hot ? 0x283442 : Well);
        rect(x + w - bw, y + 1, bw - 1, h - 2, Ink);
        label(&screen, x + 6, y, w - bw - 8, h, v, 0, 0, fg);
        int cx = x + w - bw + (bw - 1) / 2, cy = y + h / 2, a = max(3, bw / 6);
        line(&screen, cx - a, cy - a / 2, cx, cy + a / 2, 1, Well);
        line(&screen, cx, cy + a / 2, cx + a, cy - a / 2, 1, Well);
        break;
    }
    }
    if (id && id == focus) {
        for (int j = 0; j < w; j += 2) {
            rect(x + j, y, 1, 1, Ink);
            rect(x + j, y + h - 1, 1, 1, Ink);
        }
        for (int j = 0; j < h; j += 2) {
            rect(x, y + j, 1, 1, Ink);
            rect(x + w - 1, y + j, 1, 1, Ink);
        }
    }
}
static int visible_options(void) {
    return min(choices(popup), max(1, min(12, client_height() / d(24) - 1)));
}
static void draw_popup(void) {
    int n = visible_options(), h = d(24), x = anchor.left, w = anchor.right - x, y = anchor.bottom;
    if (y + n * h > screen.height)
        y = max(0, anchor.top - n * h);
    count = 0;
    rect(x - 1, y - 1, w + 2, n * h + 2, Muted);
    for (int i = 0; i < n; i++) {
        int k = popTop + i, id = Target + k;
        region(id, x, y, w, h);
        rect(x, y, w, h, id == hover || id == focus ? Hot : k == choice(popup) ? Active : Well);
        label(&screen, x + 6, y, w - 10, h, option(popup, k), 0, 0, Ink);
        y += h;
    }
}
static void draw(void) {
    if (logView && page != 5 && IsWindowVisible(logView))
        ShowWindow(logView, SW_HIDE);
    const Page *p = &pages[page];
    int height = client_height();
    SetRectEmpty(&dirty);
    int content = d(p->height);
    maxScroll = max(0, content - height);
    int sb = maxScroll ? d(14) : 0;
    int start = d(198), left = start + d(26), gap = d(8),
        width = screen.width - start - sb - 2 * (d(26) + gap);
    scroll[page] = min(maxScroll, scroll[page]);
    count = 0;
    int offset = viewport ? 0 : scroll[page];
    redraw = !cache->valid || cache->page != page || cache->offset != offset ||
             cache->viewport != viewport || cache->language != lang() || popup >= 0;
    if (redraw)
        rect(0, 0, screen.width, screen.height, BG);
    bool sidebar = redraw || cache->status != view.status || cache->hover != hover ||
                   cache->input.Connected != view.input.Connected || cache->focus != focus;
    if (sidebar) {
        rect(0, 0, start, height, Side);
        label(&screen, d(22), d(14), d(166), d(36), L"DIVA  /  XInput", 1, 0, Ink);
    }
    int y = 63;
    for (int i = 0; i < 7; i++) {
        if (i == 0 || i == 4) {
            if (sidebar)
                label(&screen, d(22), d(y), d(150), d(33),
                      i == 0 ? T("控制器", "CONTROLLER", "コントローラー")
                             : T("系統", "SYSTEM", "システム"),
                      0, 0, Muted);
            y += 35;
        }
        region(i + 1, d(10), d(y), d(178), d(41));
        if (!sidebar) {
            y += 43 + (i == 3 ? 14 : 0);
            continue;
        }
        if (i == page || i + 1 == hover)
            rect(d(10), d(y), d(178), d(41), i + 1 == hover ? Hot : Active);
        label(&screen, d(10) + d(9), d(y), d(178) - d(9), d(41), pages[i].cells[0].text[lang()],
              i == page, 0, i == page ? Blue : Ink);
        y += 43 + (i == 3 ? 14 : 0);
    }
    if (sidebar) {
        wchar_t state[128];
        swprintf(state, 128, L"●  %ls", status());
        label(&screen, d(22), d(y + 24), d(168), d(37), state, 0, 0,
              view.input.Connected      ? Green
              : view.status == Multiple ? Gold
                                        : Muted);
    }
    for (int j = 0; j < p->count; j++) {
        const Band *b = &p->bands[j];
        int inset = b->bg == BG ? 0 : d(14), x = left + inset, top = d(b->y) - offset, h = d(b->h);
        int total = width - inset * 2 - gap * (b->n - 1);
        if (redraw && b->bg != BG)
            rect(left, top, width, h, b->bg);
        for (int i = 0; i < b->n; i++) {
            const Cell *c = &p->cells[b->first + i];
            int cw = i == b->n - 1 ? left + width - inset - x : total * b->weights[i] / 100;
            int ch = c->kind == UiButton ? gap * 4 + gap / 4 : c->kind == UiDropdown ? d(28) : h;
            paint_cell(c, b->first + i, x, top + (h - ch) / 2, cw, ch, b->bg);
            x += cw + gap;
        }
    }
    if (sb) {
        int th = max(36, height * height / content),
            ty = scroll[page] * max(1, height - th) / maxScroll, m = max(2, sb / 5);
        thumb = (RECT){screen.width - sb + m, ty + 2, screen.width - m, ty + 2 + max(20, th - 4)};
        if (!viewport || redraw)
            rect(screen.width - sb, 0, sb, height, Well);
        if (!viewport)
            rect(thumb.left, thumb.top, sb - 2 * m, thumb.bottom - thumb.top,
                 dragging ? 0x667d94 : 0x4a5b6e);
    }
    cache->valid = popup < 0 && !renderFailed;
    cache->page = page;
    cache->language = lang();
    cache->offset = offset;
    cache->viewport = viewport;
    cache->wave = waveRevision;
    cache->input = view.input;
    cache->status = view.status;
    cache->hover = hover;
    cache->focus = focus;
    memcpy(cache->bits, o.Bits, sizeof o.Bits);
    if (popup >= 0)
        draw_popup();
}
static void refresh(void) { InvalidateRect(window, NULL, FALSE); }
static void error(const wchar_t *s) { MessageBoxW(window, s, APP, MB_ICONERROR); }
static void configure(bool reconnect) {
    AcquireSRWLockExclusive(&bridge.lock);
    bridge.enabled = enabled && !offline;
    bridge.config = o;
    if (reconnect)
        SetEvent(bridge.change);
    ReleaseSRWLockExclusive(&bridge.lock);
}
static void read_startup_profile(void) {
    o = defaults();
    protectProfile = false;
    if (GetFileAttributesW(profile) == INVALID_FILE_ATTRIBUTES &&
        GetLastError() == ERROR_FILE_NOT_FOUND)
        return;
    if (load_profile(profile, &o))
        return;
    o.Auto = 0;
    protectProfile = true;
    note(T("settings.ini 損毀或無法讀取，已套用預設值並關閉 Auto。",
           "Cannot read settings.ini. Defaults loaded, Auto disabled.",
           "settings.ini の読み込み失敗。初期設定を使用し Auto を無効にしました。"));
}
static bool backup_profile(void) {
    if (!protectProfile)
        return true;
    wchar_t backup[MAX_PATH + 32];
    FILETIME t;
    GetSystemTimeAsFileTime(&t);
    if (swprintf(backup, MAX_PATH + 32, L"%ls.%08lX%08lX.bak", profile, t.dwHighDateTime,
                 t.dwLowDateTime) < 0 ||
        !CopyFileW(profile, backup, TRUE))
        return false;
    protectProfile = false;
    note(T("原始設定已備份為 settings.ini.*.bak", "Original saved as settings.ini.*.bak",
           "元の設定を settings.ini.*.bak に保存しました"));
    return true;
}
static void save(void) {
    configure(false);
    if (!backup_profile()) {
        error(T("無法備份原始設定，未覆寫檔案。", "Backup failed. Original settings preserved.",
                "バックアップ失敗。元の設定を保持しました。"));
        return;
    }
    if (!save_profile(profile, &o))
        error(T("設定檔寫入失敗", "Could not save settings", "設定の保存に失敗しました"));
}
static bool choose(wchar_t path[MAX_PATH], bool open, bool csv) {
    OPENFILENAMEW d = {.lStructSize = sizeof d,
                       .hwndOwner = window,
                       .lpstrFile = path,
                       .nMaxFile = MAX_PATH,
                       .lpstrFilter = csv ? L"CSV\0*.csv\0" : L"Settings\0*.ini\0",
                       .lpstrDefExt = csv ? L"csv" : L"ini",
                       .Flags = OFN_NOCHANGEDIR | OFN_PATHMUSTEXIST |
                                (open ? OFN_FILEMUSTEXIST : OFN_OVERWRITEPROMPT)};
    return open ? GetOpenFileNameW(&d) : GetSaveFileNameW(&d);
}

static void export_data(bool events) {
    if (!events) {
        AcquireSRWLockExclusive(&bridge.lock);
        recording = bridge.record = false;
        samples = bridge.count;
        ReleaseSRWLockExclusive(&bridge.lock);
        pending = true;
    }
    wchar_t path[MAX_PATH] = {0};
    if (!choose(path, false, true))
        return;
    FILE *f = _wfopen(path, L"wb");
    bool success = false;
    if (f) {
        if (events) {
            fprintf(f, "\xef\xbb\xbf"
                       "event\r\n");
            for (int i = max(0, logCount - 250); i < logCount; i++) {
                char buf[512];
                WideCharToMultiByte(CP_UTF8, 0, logRows[i % 250], -1, buf, sizeof buf, NULL, NULL);
                fprintf(f, "%s\r\n", buf);
            }
        } else {
            fprintf(f, "us,mode,length,hex\r\n");
            for (int i = 0; i < samples; i++) {
                Sample *a = &bridge.samples[i];
                fprintf(f, "%lld,%s,%d,", a->us - bridge.samples[0].us,
                        a->mode == 1   ? "NORMAL"
                        : a->mode == 2 ? "ARCADE"
                                       : "Unspecified",
                        a->length);
                for (int j = 0; j < a->length; j++)
                    fprintf(f, "%s%02X", j ? "-" : "", a->bytes[j]);
                fprintf(f, "\r\n");
            }
        }
        success = !ferror(f);
        if (fclose(f))
            success = false;
    }
    if (!success)
        error(T("寫入失敗", "Write failed", "書き込み失敗"));
    else if (!events)
        pending = false;
}
static void toggle_steam(void) {
    enum SteamState desired = steamState == SteamBlocked ? SteamAllowed : SteamBlocked;
    const wchar_t *prompt =
        desired == SteamBlocked
            ? T("要讓 Steam 忽略所有 NS Pro（057E:2009）手把嗎？\n\n請先完全退出 "
                "Steam，再按確定。這會修改 Steam 的 config.vdf，重新啟動 Steam 後生效。Xbox 360 "
                "輸入不受影響。",
                "Have Steam ignore all NS Pro controllers (057E:2009)?\n\nExit Steam completely "
                "before clicking OK. This changes Steam's config.vdf for the next launch. Xbox 360 "
                "input is unaffected.",
                "Steam で全 NS Pro（057E:2009）を無効にしますか？\n\nSteam を終了してから OK "
                "を押してください。config.vdf を変更し、次回起動時に反映します。Xbox 360 "
                "入力は維持されます。")
            : T("要讓 Steam 恢復接收 NS Pro（057E:2009）嗎？請先完全退出 Steam，再按確定。",
                "Allow NS Pro (057E:2009) in Steam again? Exit Steam completely before clicking "
                "OK.",
                "Steam で NS Pro（057E:2009）を再び有効にしますか？Steam を終了してから OK "
                "を押してください。");
    if (MessageBoxW(window, prompt, APP, MB_OKCANCEL | MB_ICONINFORMATION) != IDOK)
        return;
    enum SteamState result;
    while ((result = steam_filter(desired)) == SteamBusy) {
        if (MessageBoxW(window,
                        T("Steam 仍在執行。請從 Steam 選單選擇「退出」，再按重試。",
                          "Steam is still running. Choose Exit in Steam, then retry.",
                          "Steam が起動中です。Steam メニューから終了し、再試行してください。"),
                        APP, MB_RETRYCANCEL | MB_ICONWARNING) != IDRETRY)
            return;
    }
    steamState = steam_filter(SteamQuery);
    if (result != desired || steamState != desired) {
        error(T(
            "無法更新或驗證 Steam 的 config.vdf，請檢查檔案格式與寫入權限。",
            "Could not update or verify Steam config.vdf. Check its format and permissions.",
            "Steam の config.vdf の更新または確認に失敗しました。形式と権限を確認してください。"));
        return;
    }
    note(
        desired == SteamBlocked
            ? T("Steam 已封鎖 NS Pro", "NS Pro blocked in Steam", "Steam の NS Pro を無効化")
            : T("Steam 已解除 NS Pro 封鎖", "NS Pro allowed in Steam", "Steam の NS Pro を有効化"));
}
static void action(int id) {
    int oldLearn = learning;
    learning = -1;
    if (popup >= 0 && id != Quit) {
        if (id >= Target && id < Target + choices(popup)) {
            int k = id - Target;
            if (popup >= MapBase)
                o.Map[popup - MapBase] = k;
            else if (popup == Language) {
                o.Japanese = k == 2;
                o.English = k == 1;
            } else if (popup == Deadzone)
                o.Deadzone = k / 100.;
            else
                *values[popup - Engine] = low[popup - Engine] + step[popup - Engine] * k;
            save();
        }
        popup = -1;
        focus = 0;
        return;
    }
    if (id >= 1 && id <= 7) {
        hover = 0;
        page = id - 1;
        if (page == 4)
            steamState = steam_filter(SteamQuery);
        return;
    }
    if ((id >= MapBase && id < MapBase + 18) || id == Language ||
        (id >= Engine && id <= Deadzone)) {
        for (int i = 0; i < count; i++)
            if (regions[i].id == id)
                anchor = regions[i].rect;
        popup = id;
        int n = visible_options();
        popTop = min(choices(id) - n, max(0, choice(id) - n / 2));
        focus = Target + choice(id);
        return;
    }
    if (id >= LearnBase && id < LearnBase + 18) {
        if (oldLearn != id - LearnBase)
            learning = id - LearnBase;
        learnCycle = view.cycle;
        learnSession = view.session;
        return;
    }
    if (id >= Flag && id < Flag + 8) {
        int *v = flags[id - Flag];
        *v = !*v;
        if (id == Flag + 6)
            configure(true);
    } else
        switch (id) {
        case SteamFilter:
            toggle_steam();
            return;
        case Driver:
            ShellExecuteW(window, L"open", L"https://github.com/nefarius/ViGEmBus/releases", NULL,
                          NULL, SW_SHOWNORMAL);
            return;
        case Toggle:
            enabled = !enabled;
            configure(true);
            return;
        case Reconnect:
            enabled = true;
            configure(true);
            return;
        case Swap: {
            int tmp = o.Map[2];
            o.Map[2] = o.Map[3];
            o.Map[3] = tmp;
            break;
        }
        case Defaults: {
            MappingOptions d = defaults();
            o.SliderTriggerPct = d.SliderTriggerPct;
            o.SliderReversalPct = d.SliderReversalPct;
            o.SliderHoldMs = d.SliderHoldMs;
            o.SliderMinPulseMs = d.SliderMinPulseMs;
            o.SliderGlitchFrames = d.SliderGlitchFrames;
            o.SliderOutputPct = d.SliderOutputPct;
            o.SliderCenterBridge = d.SliderCenterBridge;
            break;
        }
        case ResetKeys: {
            MappingOptions d = defaults();
            memcpy(o.Map, d.Map, sizeof o.Map);
            memcpy(o.Bits, d.Bits, sizeof o.Bits);
            break;
        }
        case Login: {
            HKEY key;
            LSTATUS result = RegCreateKeyExW(HKEY_CURRENT_USER, RUNKEY, 0, NULL, 0, KEY_SET_VALUE,
                                             NULL, &key, NULL);
            if (result == ERROR_SUCCESS) {
                result = login ? RegDeleteValueW(key, APP)
                               : RegSetValueExW(key, APP, 0, REG_SZ, (BYTE *)startup,
                                                (DWORD)((wcslen(startup) + 1) * sizeof(wchar_t)));
                RegCloseKey(key);
            }
            if (result == ERROR_SUCCESS)
                login = !login;
            else
                error(T("登入設定失敗", "Startup setting failed", "設定に失敗しました"));
            return;
        }
        case Import:
        case Export: {
            wchar_t path[MAX_PATH] = {0};
            bool open = id == Import;
            if (!choose(path, open, false))
                return;
            if (!open) {
                if (!save_profile(path, &o))
                    error(L"INI export failed");
                return;
            }
            if (!load_profile(path, &o)) {
                error(L"Invalid settings.ini");
                return;
            }
            break;
        }
        case Record:
            if (recording || pending)
                export_data(false);
            else {
                AcquireSRWLockExclusive(&bridge.lock);
                bridge.count = samples = 0;
                recording = bridge.record = true;
                ReleaseSRWLockExclusive(&bridge.lock);
            }
            return;
        case ExportLog:
            export_data(true);
            return;
        case Quit:
            if ((pending || recording) &&
                MessageBoxW(window,
                            T("放棄尚未匯出的擷取？", "Discard unsaved capture?",
                              "未保存の記録を破棄しますか？"),
                            APP, MB_YESNO | MB_DEFBUTTON2) != IDYES)
                return;
            DestroyWindow(window);
            return;
        default:
            return;
        }
    save();
}
typedef struct {
    bool moving;
    double current, target;
    ULONGLONG tick;
} ScrollMotion;
static ScrollMotion motion;
static ULONGLONG animation_ms(void) {
    LARGE_INTEGER now, frequency;
    QueryPerformanceFrequency(&frequency);
    QueryPerformanceCounter(&now);
    return (ULONGLONG)(now.QuadPart * 1000.0 / frequency.QuadPart);
}
static void step_scroll(void) {
    if (!motion.moving)
        return;
    ULONGLONG now = animation_ms();
    double dt = (now - motion.tick) * .001;
    motion.tick = now;
    dt = min(.05, max(.001, dt));
    double diff = motion.target - motion.current;
    if (fabs(diff) < .75) {
        motion.current = motion.target;
        motion.moving = false;
    } else
        motion.current += diff * (1 - exp(-24 * dt));
    int next = (int)nearbyint(motion.current);
    if (next != scroll[page]) {
        scroll[page] = next;
        refresh();
    }
}
static void update(void) {
    step_scroll();
    Snapshot last = view;
    AcquireSRWLockShared(&bridge.lock);
    view = bridge.view;
    samples = bridge.count;
    Fault pendingFaults[FaultCapacity];
    unsigned n = bridge.faultCount - faultsSeen;
    if (n > FaultCapacity)
        n = FaultCapacity;
    faultsSeen = bridge.faultCount;
    for (unsigned i = 0; i < n; i++)
        pendingFaults[i] = bridge.faults[(faultsSeen - n + i) % FaultCapacity];
    ReleaseSRWLockShared(&bridge.lock);
    for (unsigned i = 0; i < n; i++) {
        Fault f = pendingFaults[i];
        const wchar_t *reason = f.operation;
        if (f.code == ERROR_MOD_NOT_FOUND && !wcscmp(reason, L"ViGEmClient.dll / LoadLibrary"))
            reason =
                T("找不到 ViGEmClient.dll 或相依檔案", "ViGEmClient.dll or dependency not found",
                  "ViGEmClient.dll または依存ファイルがありません");
        else if (!wcscmp(reason, L"HID handshake / WriteFile"))
            reason = T("HID 握手失敗", "HID handshake failed", "HID ハンドシェイク失敗");
        swprintf(lastFault, 100, L"%ls  0x%08lX", reason, f.code);
        note_at(f.when, lastFault);
    }
    if (n)
        refresh();
    if (view.status != last.status)
        note(status());
    if (!view.input.Connected || learnSession != view.session)
        learning = -1;
    if (!IsWindowVisible(window) || IsIconic(window))
        return;
    bool waveChanged = false;
    if (page == 2) {
        int next[4] = {view.input.Connected ? (view.input.LX - 2048) * 16 : 0,
                       view.input.Connected ? (view.input.RX - 2048) * 16 : 0,
                       view.status == Monitor ? view.slider.LeftDir * 32767 : view.output.sThumbLX,
                       view.status == Monitor ? view.slider.RightDir * 32767
                                              : view.output.sThumbRX};
        bool same = used && view.input.Connected == historyConnected &&
                    !memcmp(next, history[(cursor + 139) % 140], sizeof next);
        if (!same || identical < 140) {
            identical = same ? identical + 1 : 1;
            historyConnected = view.input.Connected;
            memcpy(history[cursor], next, sizeof next);
            cursor = (cursor + 1) % 140;
            if (used < 140)
                used++;
            waveChanged = true;
            waveRevision++;
        }
    }
    if (learning >= 0 && view.cycle != learnCycle) {
        int bit = view.lastBit, i = learning;
        learning = -1;
        wchar_t msg[128];
        swprintf(msg, 128, L"%ls  ←  B%d.%d", keys[i], 3 + bit / 8, bit % 8);
        if (MessageBoxW(window, msg, APP, MB_YESNO) == IDYES) {
            for (int j = 0; j < 18; j++)
                if (o.Bits[j] == bit)
                    o.Bits[j] = o.Bits[i];
            o.Bits[i] = bit;
            save();
        }
        refresh();
    }
    bool changed = last.status != view.status || last.cycle != view.cycle ||
                   last.input.Buttons != view.input.Buttons;
    if (page == 0 || page == 2 || page == 3)
        changed |= last.input.LY != view.input.LY || last.input.RY != view.input.RY ||
                   last.input.LX != view.input.LX || last.input.RX != view.input.RX;
    if (page == 0)
        changed |= last.awaiting != view.awaiting || last.hz != view.hz;
    if (page == 2)
        changed |= memcmp(&last.slider, &view.slider, sizeof view.slider) != 0;
    if (page == 3 || page == 2)
        changed |= memcmp(&last.output, &view.output, sizeof view.output) != 0;
    if (page == 5)
        changed |= memcmp(&last, &view, sizeof view) != 0;
    if (changed || waveChanged) {
        if (last.status != view.status || last.input.Connected != view.input.Connected ||
            popup >= 0)
            refresh();
        else {
            RECT live = {d(224), d(63) - scroll[page], screen.width, client_height()};
            if (page == 2) {
                live.top = d(140) - scroll[page];
                live.bottom = d(678) - scroll[page];
            }
            if (page == 0 && last.hz == view.hz && last.awaiting == view.awaiting) {
                live.top = d(116) - scroll[page];
                live.bottom = d(383) - scroll[page];
            }
            if (live.bottom > 0 && live.top < client_height())
                InvalidateRect(window, &live, FALSE);
        }
    }
}
static void hide_to_tray(HWND hwnd) {
    KillTimer(hwnd, 1);
    motion.moving = dragging = false;
    popup = -1;
    hover = pressed = count = maxScroll = 0;
    if (GetCapture() == hwnd)
        ReleaseCapture();
    ShowWindow(hwnd, SW_HIDE);
    release_pages();
}
static bool show_ui(int command) {
    ShowWindow(window, command);
    return SetTimer(window, 1, 15, NULL) != 0;
}
static void restore(void) {
    bool activate = !(GetWindowLongPtrW(window, GWL_EXSTYLE) & WS_EX_NOACTIVATE);
    if (!show_ui(!activate ? SW_SHOWNOACTIVATE : IsIconic(window) ? SW_RESTORE : SW_SHOW))
        OutputDebugStringW(L"UI timer restart failed\n");
    update();
    if (activate)
        SetForegroundWindow(window);
    refresh();
}
static LRESULT CALLBACK proc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    switch (msg) {
    case WM_SETFOCUS:
        if (page == 4) {
            steamState = steam_filter(SteamQuery);
            refresh();
        }
        break;
    case WM_THEMECHANGED:
        images[0].valid = images[1].valid = false;
        if (checks) {
            CloseThemeData(checks);
            checks = NULL;
        }
        refresh();
        return 0;
    case WM_CTLCOLORSTATIC:
        SetTextColor((HDC)wp, RGB(229, 234, 240));
        SetBkColor((HDC)wp, RGB(28, 36, 46));
        SetDCBrushColor((HDC)wp, RGB(28, 36, 46));
        return (LRESULT)GetStockObject(DC_BRUSH);
    case WM_ERASEBKGND:
        return 1;
    case WM_PAINT: {
        PAINTSTRUCT ps;
        HDC dc = BeginPaint(hwnd, &ps);
        if (!IsWindowVisible(hwnd) || IsIconic(hwnd)) {
            EndPaint(hwnd, &ps);
            return 0;
        }
        RECT rc;
        GetClientRect(hwnd, &rc);
        double zoom = GetDpiForWindow(hwnd) / 96.;
        int rows = (int)nearbyint(pages[page].height * zoom);
        // Keep the native EDIT and transient menus in window coordinates.
        bool switched = cachedPage != page;
        // With no scrolling a small live BitBlt costs less than a full Present.
        bool accelerated = rows > rc.bottom && page != 5 && popup < 0 &&
                           gpu_prepare(hwnd, rc.right, rc.bottom, rows);
        if (accelerated && prepare(rc.right, rows, zoom, o.Japanese)) {
            viewport = rc.bottom;
            draw();
            // A restored CPU page can be clean while the GPU still holds another page.
            if (switched)
                dirty = (RECT){0, 0, screen.width, rows};
            int right = screen.width - (maxScroll ? d(14) : 0);
            if (gpu_present(&screen, dirty, d(198), right, scroll[page], maxScroll ? &thumb : NULL,
                            dragging ? 0x667d94 : 0x4a5b6e)) {
                EndPaint(hwnd, &ps);
                return 0;
            }
            refresh();
        }
        viewport = 0;
        if (prepare(rc.right, rc.bottom, zoom, o.Japanese)) {
            draw();
            RECT r = ps.rcPaint;
            BitBlt(dc, r.left, r.top, r.right - r.left, r.bottom - r.top, screen.dc, r.left, r.top,
                   SRCCOPY);
            GdiFlush();
        }
        EndPaint(hwnd, &ps);
        return 0;
    }
    case WM_TIMER:
        if (IsWindowVisible(hwnd))
            update();
        return 0;
    case WM_GETMINMAXINFO: {
        MINMAXINFO *mm = (MINMAXINFO *)lp;
        mm->ptMinTrackSize.x = MulDiv(800, GetDpiForWindow(hwnd), 96);
        mm->ptMinTrackSize.y = MulDiv(500, GetDpiForWindow(hwnd), 96);
        return 0;
    }
    case WM_MOUSEWHEEL: {
        int delta = GET_WHEEL_DELTA_WPARAM(wp);
        if (popup >= 0) {
            popTop -= delta / 40;
            popTop = max(0, min(choices(popup) - visible_options(), popTop));
            focus = Target + max(popTop, min(focus - Target, popTop + visible_options() - 1));
        } else {
            if (!maxScroll)
                return 0;
            if (!motion.moving) {
                motion.current = motion.target = scroll[page];
                motion.tick = animation_ms() - 8;
            }
            double pixels = max(72., client_height() * .14);
            motion.target = min((double)maxScroll, max(0., motion.target - delta * pixels / 120.));
            motion.moving = true;
            hover = 0;
            step_scroll();
        }
        refresh();
        return 0;
    }
    case WM_MOUSELEAVE:
        hover = 0;
        refresh();
        return 0;
    case WM_MOUSEMOVE: {
        if (dragging) {
            int dy = GET_Y_LPARAM(lp) - dragY;
            int pos = dragStart +
                      dy * maxScroll / max(1, client_height() - (thumb.bottom - thumb.top + 4));
            pos = min(maxScroll, max(0, pos));
            if (scroll[page] != pos) {
                scroll[page] = pos;
                refresh();
            }
            return 0;
        }
        TRACKMOUSEEVENT track = {sizeof track, TME_LEAVE, hwnd, 0};
        TrackMouseEvent(&track);
        int id = hit(GET_X_LPARAM(lp), GET_Y_LPARAM(lp));
        if (hover != id) {
            hover = id;
            refresh();
        }
        return 0;
    }
    case WM_CAPTURECHANGED:
        dragging = false;
        pressed = 0;
        refresh();
        return 0;
    case WM_KILLFOCUS:
        if (popup >= 0) {
            popup = -1;
            focus = 0;
            refresh();
        }
        return 0;
    case WM_LBUTTONDOWN:
        motion.moving = false;
        SetFocus(hwnd);
        if (popup < 0 && maxScroll && GET_X_LPARAM(lp) >= screen.width - d(14)) {
            dragY = GET_Y_LPARAM(lp);
            dragStart = scroll[page];
            if (dragY < thumb.top)
                scroll[page] = max(0, dragStart - client_height());
            else if (dragY >= thumb.bottom)
                scroll[page] = min(maxScroll, dragStart + client_height());
            else {
                dragging = true;
                SetCapture(hwnd);
            }
            refresh();
            return 0;
        }
        pressed = hit(GET_X_LPARAM(lp), GET_Y_LPARAM(lp));
        SetCapture(hwnd);
        refresh();
        return 0;
    case WM_LBUTTONUP: {
        int id = pressed;
        pressed = 0;
        ReleaseCapture();
        if (id == hit(GET_X_LPARAM(lp), GET_Y_LPARAM(lp))) {
            focus = 0;
            action(id);
        }
        refresh();
        return 0;
    }
    case WM_KEYDOWN:
        motion.moving = false;
        if (popup >= 0 && (wp == VK_HOME || wp == VK_END || wp == VK_PRIOR || wp == VK_NEXT)) {
            int n = visible_options(), k = wp == VK_HOME ? 0
                                           : wp == VK_END
                                               ? choices(popup) - 1
                                               : focus - Target + (wp == VK_PRIOR ? -n : n);
            k = min(choices(popup) - 1, max(0, k));
            focus = Target + k;
            popTop = max(k - n + 1, min(popTop, k));
            refresh();
            return 0;
        }
        if (popup >= 0 && (wp == VK_UP || wp == VK_DOWN)) {
            int k = focus - Target + (wp == VK_UP ? -1 : 1);
            k = min(choices(popup) - 1, max(0, k));
            focus = Target + k;
            popTop = max(k - visible_options() + 1, min(popTop, k));
            refresh();
            return 0;
        }
        if (wp == VK_PRIOR || wp == VK_NEXT || wp == VK_HOME || wp == VK_END) {
            int pos = wp == VK_HOME  ? 0
                      : wp == VK_END ? maxScroll
                                     : scroll[page] + (wp == VK_PRIOR ? -1 : 1) * client_height();
            scroll[page] = max(0, min(maxScroll, pos));
            popup = -1;
            refresh();
            return 0;
        }
        if (wp == VK_ESCAPE || (popup >= 0 && wp == VK_F4)) {
            focus = popup >= 0 ? popup : 0;
            learning = popup = -1;
        } else if (count && (wp == VK_TAB || wp == VK_DOWN || wp == VK_UP)) {
            int i = 0;
            while (i < count && regions[i].id != focus)
                i++;
            int delta = wp == VK_UP || (wp == VK_TAB && GetKeyState(VK_SHIFT) < 0) ? -1 : 1;
            Region next = regions[i == count ? 0 : (i + delta + count) % count];
            focus = next.id;
            if (popup < 0 && focus > 7) {
                if (next.rect.top < 0)
                    scroll[page] += next.rect.top;
                else if (next.rect.bottom > client_height())
                    scroll[page] += next.rect.bottom - client_height();
            }
        } else if (wp == VK_RETURN || wp == VK_SPACE ||
                   (wp == VK_F4 && (focus == Language || (focus >= Engine && focus <= Deadzone) ||
                                    (focus >= MapBase && focus < MapBase + 18)))) {
            for (int j = 0; j < count; j++)
                if (regions[j].id == focus) {
                    action(focus);
                    break;
                }
        }
        refresh();
        return 0;
    case WM_DPICHANGED: {
        RECT *r = (RECT *)lp;
        SetWindowPos(hwnd, NULL, r->left, r->top, r->right - r->left, r->bottom - r->top,
                     SWP_NOZORDER);
        return 0;
    }
    case RESTORE_MSG:
        restore();
        return TRUE;
    case WM_DEVICECHANGE:
        if (wp == DBT_DEVNODES_CHANGED || wp == DBT_DEVICEARRIVAL) {
            // change cancels pending I/O too. Never disturb an open or paused session.
            AcquireSRWLockExclusive(&bridge.lock);
            if (bridge.change && bridge.enabled && !bridge.suspended && !bridge.exit &&
                !bridge.inSession && o.Reconnect) {
                enum Status state = bridge.view.status;
                if (state == Searching)
                    bridge.arrivalDuringScan = true;
                else if (state == Lost || state == Multiple || state == Stopped)
                    SetEvent(bridge.change);
            }
            ReleaseSRWLockExclusive(&bridge.lock);
        }
        return TRUE;
    case WM_POWERBROADCAST:
        if (wp == PBT_APMSUSPEND || wp == PBT_APMRESUMEAUTOMATIC || wp == PBT_APMRESUMESUSPEND) {
            AcquireSRWLockExclusive(&bridge.lock);
            bridge.suspended = wp == PBT_APMSUSPEND;
            SetEvent(bridge.change);
            ReleaseSRWLockExclusive(&bridge.lock);
        }
        return TRUE;
    case TRAY_MSG:
        if (lp == WM_LBUTTONDBLCLK)
            restore();
        else if (lp == WM_RBUTTONUP) {
            POINT pt;
            GetCursorPos(&pt);
            HMENU menu = CreatePopupMenu();
            AppendMenuW(menu, MF_STRING, 1, T("顯示主視窗", "Show", "メイン画面を表示"));
            AppendMenuW(menu, MF_STRING, 2, T("結束", "Quit", "終了"));
            SetForegroundWindow(hwnd);
            int id =
                TrackPopupMenu(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON, pt.x, pt.y, 0, hwnd, NULL);
            DestroyMenu(menu);
            if (id == 1)
                restore();
            if (id == 2)
                action(Quit);
        }
        return 0;
    case WM_SIZE:
        motion.moving = false;
        popup = -1;
        InvalidateRect(hwnd, NULL, FALSE);
        if (wp == SIZE_MINIMIZED && o.Tray && trayOk)
            hide_to_tray(hwnd);
        return 0;
    case WM_CLOSE:
        if (o.Tray && trayOk && enabled)
            hide_to_tray(hwnd);
        else
            action(Quit);
        return 0;
    case WM_DESTROY:
        release_pages();
        logView = NULL;
        PostQuitMessage(0);
        return 0;
    }
    return DefWindowProcW(hwnd, msg, wp, lp);
}

static int smoke_test(void) {
    popup = -1;
    focus = hover = 0;
    view = (Snapshot){0};
    used = cursor = 0;
    for (int z = 4; z <= 8; z++) {
        for (int langId = 0; langId < 3; langId++) {
            o.English = langId == 1;
            o.Japanese = langId == 2;
            for (page = 0; page < 7; page++) {
                if (!prepare(1020 * z / 4, 706 * z / 4, z / 4., o.Japanese))
                    return 2;
                scroll[page] = 0;
                draw();
                if (count < 7 || hit(d(32), d(110)) != 1 || screen.pixels[0] != Side)
                    return 3;
                if (page == 0) {
                    view.input = (SwitchProState){2048, 2032, 2048, 2032, 0, true};
                    draw();
                    unsigned before = paints;
                    draw();
                    if (before != paints)
                        return 6;
                    view.input = (SwitchProState){4095, 0, 0, 4095, 0xffffff, true};
                    draw();
                    if (paints != before + 1)
                        return 7;
                    view.input = (SwitchProState){0};
                    draw();
                }
                if (page == 2) {
                    for (int n = 0; n < 140; n++) {
                        history[n][0] = history[n][3] = (n % 2) ? 32767 : -32767;
                        history[n][1] = history[n][2] = -history[n][0];
                    }
                    used = 140;
                    draw();
                    used = 0;
                }
                if (page == 1) {
                    action(MapBase);
                    draw();
                    if (count != visible_options())
                        return 4;
                    popup = -1;
                }
                if (maxScroll) {
                    scroll[page] = maxScroll;
                    draw();
                }
            }
        }
    }
    release_pages();
    return renderFailed ? 5 : 0;
}
static bool wake_window(HWND existing) {
    DWORD pid = 0;
    if (!existing || !GetWindowThreadProcessId(existing, &pid))
        return false;
    if (pid != GetCurrentProcessId())
        AllowSetForegroundWindow(pid);
    DWORD_PTR reply = 0;
    return SendMessageTimeoutW(existing, RESTORE_MSG, 0, 0, SMTO_ABORTIFHUNG | SMTO_BLOCK, 1500,
                               &reply) &&
           reply == TRUE;
}
static bool start_worker(void) {
    thread = CreateThread(NULL, 0, worker, &bridge, 0, NULL);
    if (!thread)
        return false;
    if (!SetThreadPriority(thread, THREAD_PRIORITY_ABOVE_NORMAL))
        OutputDebugStringW(L"Could not raise input thread priority\n");
    return true;
}
int WINAPI wWinMain(_In_ HINSTANCE inst, _In_opt_ HINSTANCE previous, _In_ LPWSTR args,
                    _In_ int show) {
    (void)previous;
    (void)show;
    o = defaults();
    if (!wcscmp(args, L"--smoke") || !wcscmp(args, L"--stress")) {
        int runs = !wcscmp(args, L"--smoke") ? 1 : 4;
        DWORD gdi = 0, handles = 0;
        for (int n = 0; n < runs; n++) {
            int rc = smoke_test();
            if (rc)
                return rc;
            DWORD nextGdi = GetGuiResources(GetCurrentProcess(), GR_GDIOBJECTS), nextHandles;
            if (!GetProcessHandleCount(GetCurrentProcess(), &nextHandles))
                return 10;
            if (n && (nextGdi > gdi || nextHandles > handles))
                return 11;
            if (!n) {
                gdi = nextGdi;
                handles = nextHandles;
            }
        }
        return 0;
    }
    int result = 1;
    HANDLE mutex = NULL;
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    wchar_t exe[MAX_PATH];
    DWORD len = GetModuleFileNameW(NULL, exe, MAX_PATH);
    if (!len || len >= MAX_PATH - 16)
        goto cleanup;
    wcscpy(profile, exe);
    wchar_t *filename = wcsrchr(profile, L'\\');
    if (!filename)
        goto cleanup;
    wcscpy(filename + 1, L"settings.ini");
    mutex = CreateMutexW(NULL, FALSE, L"DivaXInputBridge_SingleInstance");
    if (!mutex)
        return 1;
    if (GetLastError() == ERROR_ALREADY_EXISTS) {
        if (!wake_window(FindWindowW(WINDOW_CLASS, NULL))) {
            load_profile(profile, &o);
            MessageBoxW(NULL,
                        T("DIVA XInput Bridge 已在執行中，請查看系統匣。",
                          "DIVA XInput Bridge is already running. Check the system tray.",
                          "DIVA XInput Bridge は起動中です。通知領域をご確認ください。"),
                        APP, MB_ICONINFORMATION);
        }
        CloseHandle(mutex);
        return 0;
    }
    swprintf(startup, MAX_PATH + 16, L"\"%ls\" --min", exe);
    wchar_t current[MAX_PATH + 16];
    DWORD n = sizeof current;
    login = RegGetValueW(HKEY_CURRENT_USER, RUNKEY, APP, RRF_RT_REG_SZ, NULL, current, &n) ==
                ERROR_SUCCESS &&
            !wcscmp(current, startup);
    read_startup_profile();
    offline = !wcscmp(args, L"--no-hid") || !wcscmp(args, L"--no-hid --no-vigem");
    enabled = o.Auto && !offline;
    bridge.change = CreateEventW(NULL, TRUE, FALSE, NULL);
    if (!bridge.change)
        goto cleanup;
    configure(false);
    WNDCLASSW wc = {.hInstance = inst,
                    .lpfnWndProc = proc,
                    .lpszClassName = WINDOW_CLASS,
                    .hCursor = LoadCursorW(NULL, IDC_ARROW),
                    .hIcon = LoadIconW(NULL, IDI_APPLICATION)};
    if (!RegisterClassW(&wc))
        goto cleanup;
    RECT work;
    if (!SystemParametersInfoW(SPI_GETWORKAREA, 0, &work, 0))
        goto cleanup;
    double scale = GetDpiForSystem() / 96.;
    RECT r = {0, 0, (int)nearbyint(1020 * scale), (int)nearbyint(706 * scale)};
    DWORD style = WS_OVERLAPPEDWINDOW | WS_CLIPCHILDREN;
    AdjustWindowRectExForDpi(&r, style, FALSE, 0, GetDpiForSystem());
    int w = min(work.right - work.left, r.right - r.left),
        h = min(work.bottom - work.top, r.bottom - r.top);
    window = CreateWindowW(wc.lpszClassName, APP, style, (work.right + work.left - w) / 2,
                           (work.bottom + work.top - h) / 2, w, h, NULL, NULL, inst, NULL);
    if (!window)
        goto cleanup;
    logView = CreateWindowExW(0, L"EDIT", L"",
                              WS_CHILD | WS_VSCROLL | ES_MULTILINE | ES_READONLY | ES_AUTOVSCROLL,
                              0, 0, 0, 0, window, NULL, inst, NULL);
    note(T("未連接", "Disconnected", "未接続"));
    if (!logView)
        goto cleanup;
    if (!start_worker())
        goto cleanup;
    tray = (NOTIFYICONDATAW){.cbSize = sizeof tray,
                             .hWnd = window,
                             .uID = 1,
                             .uFlags = NIF_ICON | NIF_MESSAGE | NIF_TIP,
                             .uCallbackMessage = TRAY_MSG,
                             .hIcon = wc.hIcon};
    wcscpy(tray.szTip, APP);
    trayOk = Shell_NotifyIconW(NIM_ADD, &tray);
    if ((protectProfile || !trayOk || wcscmp(args, L"--min")) && !show_ui(SW_SHOW))
        goto cleanup;
    MSG msg;
    int rc;
    while ((rc = GetMessageW(&msg, NULL, 0, 0)) > 0) {
        TranslateMessage(&msg);
        DispatchMessageW(&msg);
    }
    result = rc < 0 ? 1 : 0;
cleanup:
    if (trayOk)
        Shell_NotifyIconW(NIM_DELETE, &tray);
    if (thread) {
        AcquireSRWLockExclusive(&bridge.lock);
        bridge.exit = true;
        SetEvent(bridge.change);
        ReleaseSRWLockExclusive(&bridge.lock);
        WaitForSingleObject(thread, INFINITE);
        CloseHandle(thread);
    }
    if (window && IsWindow(window))
        DestroyWindow(window);
    if (bridge.change)
        CloseHandle(bridge.change);
    if (mutex)
        CloseHandle(mutex);
    release_pages();
    return result;
}

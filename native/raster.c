// Copyright (c) 2026 SQR11211
// SPDX-License-Identifier: GPL-3.0-or-later
#include "raster.h"
#include <math.h>

void free_surface(Surface *s) {
    if (s->dc) {
        if (s->old && s->old != HGDI_ERROR)
            SelectObject(s->dc, s->old);
        DeleteDC(s->dc);
    }
    if (s->bitmap)
        DeleteObject(s->bitmap);
    for (int i = 0; i < 5; i++)
        if (s->font[i])
            DeleteObject(s->font[i]);
    *s = (Surface){0};
}
bool resize_surface(Surface *s, int width, int height, double scale, bool japanese) {
    if (width <= 0 || height <= 0 || width > 32768 || height > 32768 ||
        (uint64_t)width * height > 67108864 || !(scale >= .5 && scale <= 8))
        return false;
    if (s->width == width && s->height == height && scale == s->scale && japanese == s->japanese)
        return true;
    free_surface(s);
    s->scale = scale;
    s->japanese = japanese;
    BITMAPINFO info = {.bmiHeader = {.biSize = sizeof(BITMAPINFOHEADER),
                                     .biWidth = width,
                                     .biHeight = -height,
                                     .biPlanes = 1,
                                     .biBitCount = 32,
                                     .biCompression = BI_RGB}};
    s->dc = CreateCompatibleDC(NULL);
    s->bitmap = CreateDIBSection(NULL, &info, DIB_RGB_COLORS, (void **)&s->pixels, NULL, 0);
    if (!s->dc || !s->bitmap)
        goto error;
    s->old = SelectObject(s->dc, s->bitmap);
    if (!s->old || s->old == HGDI_ERROR)
        goto error;
    SetBkMode(s->dc, TRANSPARENT);
    int sizes[] = {15, 15, 21, 14, 11};
    for (int i = 0; i < 5; i++) {
        s->font[i] = CreateFontW(-(int)nearbyint(sizes[i] * (i == 4 ? 1 : scale)), 0, 0, 0,
                                 (i == 1 || i == 2) ? 700 : 400, 0, 0, 0, DEFAULT_CHARSET, 0, 0,
                                 DEFAULT_QUALITY, 0,
                                 i >= 3     ? L"Consolas"
                                 : japanese ? L"Yu Gothic UI"
                                            : L"Microsoft JhengHei UI");
        if (!s->font[i])
            goto error;
    }
    s->width = width;
    s->height = height;
    return true;
error:
    free_surface(s);
    return false;
}

void box(Surface *s, int x, int y, int w, int h, Color c) {
    int l = max(x, 0), r = min(x + w, s->width);
    for (int j = max(0, y); j < min(y + h, s->height); j++) {
        Color *row = s->pixels + j * s->width;
        for (int i = l; i < r; i++)
            row[i] = c;
    }
}
// Integrate a 2.2 px wide stroke by distance from the closest point.
// The extra half-pixel at each edge provides coverage on steep reversals.
void trace_segment(Surface *s, double ax, double ay, double bx, double by, Color color) {
    double dx = bx - ax, dy = by - ay, sq = dx * dx + dy * dy;
    if (sq <= 0)
        return;
    int left = max(0, (int)floor(min(ax, bx) - 2)),
        right = min(s->width - 1, (int)ceil(max(ax, bx) + 2));
    int top = max(0, (int)floor(min(ay, by) - 2)),
        bottom = min(s->height - 1, (int)ceil(max(ay, by) + 2));
    for (int y = top; y <= bottom; y++)
        for (int x = left; x <= right; x++) {
            double u = ((x - ax) * dx + (y - ay) * dy) / sq;
            u = min(1., max(0., u));
            double a = x - ax - u * dx, b = y - ay - u * dy, dist = a * a + b * b;
            if (dist >= 2.56)
                continue;
            Color *p = s->pixels + y * s->width + x;
            if (dist <= .36) {
                *p = color;
                continue;
            }
            unsigned blend = (unsigned)(256 * (1.6 - sqrt(dist)));
            unsigned rb = (blend * (color & 0xff00ff) + (256 - blend) * (*p & 0xff00ff)) >> 8;
            unsigned g = (blend * (color & 0xff00) + (256 - blend) * (*p & 0xff00)) >> 8;
            *p = (rb & 0xff00ff) | (g & 0xff00);
        }
}
void line(Surface *s, int x, int y, int x2, int y2, int weight, Color c) {
    int a = x, b = y, u = x2, v = y2;
    int dx = abs(u - a), dy = -abs(v - b), err = dx + dy, w = max(1, weight);
    for (;;) {
        for (int j = b - w / 2; j < b - w / 2 + w; j++)
            for (int i = a - w / 2; i < a - w / 2 + w; i++)
                if (i >= 0 && j >= 0 && i < s->width && j < s->height)
                    s->pixels[j * s->width + i] = c;
        if (a == u && b == v)
            break;
        int step = 2 * err;
        if (step >= dy) {
            err += dy;
            a += a < u ? 1 : -1;
        }
        if (step <= dx) {
            err += dx;
            b += b < v ? 1 : -1;
        }
    }
}

void label(Surface *s, int x, int y, int w, int h, const wchar_t *value, int font, UINT flags,
           Color c) {
    if (!value || !*value || y + h <= 0 || y >= s->height)
        return;
    SelectObject(s->dc, s->font[font]);
    SetTextColor(s->dc, RGB(c >> 16, c >> 8, c));
    TEXTMETRICW tm;
    GetTextMetricsW(s->dc, &tm);
    int pad = (tm.tmHeight + 5) / 6;
    RECT area = {x, y, x + w, y + h};
    DRAWTEXTPARAMS dt = {sizeof(dt), 0, pad, (tm.tmHeight + 3) / 4, 0};
    flags |= DT_NOPREFIX | DT_END_ELLIPSIS;
    if (flags & DT_WORDBREAK) {
        RECT bounds = area;
        DrawTextExW(s->dc, (LPWSTR)value, -1, &bounds, flags | DT_CALCRECT, &dt);
        int th = bounds.bottom - bounds.top;
        if (h > th)
            area.top += h / 2 - th / 2;
    } else
        flags |= DT_SINGLELINE | DT_VCENTER;
    DrawTextExW(s->dc, (LPWSTR)value, -1, &area, flags, &dt);
    GdiFlush();
}

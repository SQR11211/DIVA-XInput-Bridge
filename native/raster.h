// Copyright (c) 2026 SQR11211
// SPDX-License-Identifier: GPL-3.0-or-later
#pragma once
#include <stdbool.h>
#include <stdint.h>
#include <windows.h>
typedef uint32_t Color;
typedef struct {
    HDC dc;
    HBITMAP bitmap;
    HGDIOBJ old;
    HFONT font[5];
    Color *pixels;
    int width, height;
    double scale;
    bool japanese;
} Surface;
void trace_segment(Surface *s, double ax, double ay, double bx, double by, Color color);
bool resize_surface(Surface *s, int width, int height, double scale, bool japanese);
void free_surface(Surface *s);
void box(Surface *s, int x, int y, int w, int h, Color c);

void line(Surface *s, int x, int y, int x2, int y2, int weight, Color c);
#include "core.h"
bool panel(Surface *, int, int, int, int, int, Color, const MappingOptions *, SwitchProState);
void free_panel(void);
void label(Surface *, int, int, int, int, const wchar_t *, int, UINT, Color);

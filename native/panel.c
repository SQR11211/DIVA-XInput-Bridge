// Copyright (c) 2026 SQR11211
// SPDX-License-Identifier: GPL-3.0-or-later
#include "raster.h"
#include <compressapi.h>
#include <math.h>
#include <stdlib.h>

// Original PadView artwork, stored as 3 layouts x 5 DPIs. Layer 0 is the shell,
// 1..18 are active keys, 19..20 are movable released thumb caps.
typedef struct {
    int x, y, w, h;
    Color *pixels;
} Sprite;
static Sprite layers[21];
static int cached = -1;
static Sprite shell;
static Color shellBackground;
static unsigned char *data, *end;
void free_panel(void) {
    for (int i = 0; i < 21; i++) {
        free(layers[i].pixels);
        layers[i].pixels = NULL;
    }
    free(shell.pixels);
    shell = (Sprite){0};
    free(data);
    data = end = NULL;
    cached = -1;
}
static bool unpack(void) {
    HRSRC r = FindResourceW(NULL, MAKEINTRESOURCEW(101), RT_RCDATA);
    if (!r)
        return false;
    DWORD size = SizeofResource(NULL, r);
    HGLOBAL resource = LoadResource(NULL, r);
    if (!resource)
        return false;
    const unsigned char *src = LockResource(resource);
    if (!src || size < 5)
        return false;
    DWORD n;
    memcpy(&n, src, 4);
    DECOMPRESSOR_HANDLE d;
    if (!n || n > 8000000 || !CreateDecompressor(COMPRESS_ALGORITHM_XPRESS_HUFF, NULL, &d))
        return false;
    data = malloc(n);
    SIZE_T actual = 0;
    bool ok = data && Decompress(d, (void *)(src + 4), size - 4, data, n, &actual) && actual == n;
    CloseDecompressor(d);
    if (!ok) {
        free_panel();
        return false;
    }
    end = data + n;
    return true;
}
static bool select_panel(int index) {
    if (index == cached)
        return true;
    if (!data && !unpack())
        return false;
    free(shell.pixels);
    shell = (Sprite){0};
    cached = -1;
    if (!data || !end)
        return false;
    unsigned char *pos = data;
    for (int k = 0; k <= index; k++)
        for (int i = 0; i < 21; i++) {
            if (end - pos < 16)
                return false;
            Sprite sp = {0};
            memcpy(&sp, pos, 16);
            pos += 16;
            if (sp.w < 1 || sp.h < 1 || sp.w > 2048 || sp.h > 1024 || sp.x < -2048 ||
                sp.y < -1024 || sp.x > 2048 || sp.y > 1024 || (i && (sp.w > 512 || sp.h > 512)))
                return false;
            int count = sp.w * sp.h;
            if (k == index) {
                sp.pixels = malloc(count * sizeof(Color));
                if (!sp.pixels)
                    return false;
                free(layers[i].pixels);
                layers[i] = sp;
            }
            for (int j = 0; j < count;) {
                if (end - pos < 5)
                    return false;
                int run = *pos++;
                Color color;
                memcpy(&color, pos, 4);
                pos += 4;
                if (!run || run > count - j)
                    return false;
                if (sp.pixels)
                    for (int a = j; a < count && a < j + run; a++)
                        sp.pixels[a] = color;
                j += run;
            }
        }
    cached = index;
    return true;
}
static Color over(Color src, Color dst) {
    unsigned alpha = src >> 24;
    if (alpha == 255)
        return src;
    if (!alpha)
        return dst;
    unsigned inv = 255 - alpha;
    Color v = src;
    for (int i = 0; i < 24; i += 8)
        v += ((((dst >> i) & 255) * inv + 127) / 255) << i;
    return v;
}
static void blit(Surface *s, int x, int y, const Sprite *sp, double z) {
    x += (int)nearbyint(sp->x * z);
    y += (int)nearbyint(sp->y * z);
    int w = (int)nearbyint(sp->w * z), h = (int)nearbyint(sp->h * z);
    for (int j = max(0, -y); j < h && j + y < s->height; j++) {
        const Color *row = sp->pixels + (j * sp->h / h) * sp->w;
        Color *dst = s->pixels + (y + j) * s->width;
        for (int i = max(0, -x); i < w && i + x < s->width; i++)
            dst[x + i] = over(row[i * sp->w / w], dst[x + i]);
    }
}
// Cache the scaled shell over the cell's solid background. Only the small
// button and stick layers need alpha blending on each controller sample.
static void draw_shell(Surface *s, int x, int y, double z, Color background) {
    const Sprite *sp = layers;
    int w = (int)nearbyint(sp->w * z), h = (int)nearbyint(sp->h * z);
    if (w <= 0 || h <= 0 || (int64_t)w * h > 4194304) {
        blit(s, x, y, sp, z);
        return;
    }
    if (!shell.pixels || shell.w != w || shell.h != h || shellBackground != background) {
        free(shell.pixels);
        shell = (Sprite){.w = w, .h = h, .pixels = malloc((size_t)w * h * sizeof(Color))};
        if (!shell.pixels) {
            blit(s, x, y, sp, z);
            return;
        }
        shellBackground = background;
        for (int j = 0; j < h; j++) {
            const Color *row = sp->pixels + (j * sp->h / h) * sp->w;
            for (int i = 0; i < w; i++)
                shell.pixels[j * w + i] = over(row[i * sp->w / w], background);
        }
    }
    x += (int)nearbyint(sp->x * z);
    y += (int)nearbyint(sp->y * z);
    int start = max(0, -x), stop = min(w, s->width - x);
    if (start >= stop)
        return;
    for (int j = max(0, -y); j < h && j + y < s->height; j++)
        memcpy(s->pixels + (j + y) * s->width + (x + start), shell.pixels + j * w + start,
               (size_t)(stop - start) * sizeof(Color));
}
bool panel(Surface *s, int x, int y, int w, int h, int variant, Color background,
           const MappingOptions *o, SwitchProState input) {
    int dpi = (int)nearbyint((s->scale - 1) * 4);
    if ((unsigned)variant >= 3 || w <= 0 || h <= 0 ||
        !select_panel(variant * 5 + min(4, max(0, dpi))))
        return false;
    float z = min(w / 646.f, h / 382.f);
    int pw = (int)ceilf(646 * z), ph = (int)ceilf(382 * z);
    x += (w - pw) / 2;
    y += (h - ph) / 2;
    double ratio = ph / (double)layers[0].h;
    draw_shell(s, x, y, ratio, background);
    for (int i = 0; i < 18; i++) {
        bool down = (unsigned)o->Bits[i] < 24 && (input.Buttons & (1u << o->Bits[i])) != 0,
             stick = i == 14 || i == 15;
        if (!down && !stick)
            continue;
        int dx = 0, dy = 0;
        if (stick && input.Connected) {
            dx = (int)nearbyint(((i == 14 ? input.LX : input.RX) - 2048) * z / 146);
            dy = (int)nearbyint((2032 - (i == 14 ? input.LY : input.RY)) * z / 146);
        }
        blit(s, x + dx, y + dy, &layers[i + (down ? 1 : 5)], ratio);
    }
    if (input.Connected)
        for (int i = 0; i < 2; i++) {
            int d = ((i ? input.RX : input.LX) - 2048) * 128 / 2048;
            box(s, x + (int)nearbyint((190 + 266 * i + min(0, d)) * z), y + (int)nearbyint(181 * z),
                (int)nearbyint(abs(d) * z), (int)nearbyint(16 * z), 0x66c0f4);
        }
    return true;
}

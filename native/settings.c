// Copyright (c) 2026 SQR11211
// SPDX-License-Identifier: GPL-3.0-or-later
#include "core.h"
#include <errno.h>
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <windows.h>

MappingOptions defaults(void) {
    return (MappingOptions){
        .Bits = {1, 0, 2, 3, 17, 16, 19, 18, 22, 6, 23, 7, 8, 9, 11, 10, 12, 13},
        .Map = {4, 3, 1, 2, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 0},
        .Deadzone = .08,
        .Auto = 1,
        .Tray = 1,
        .Reconnect = 1,
        .SliderToRightStick = 1,
        .TriggerFromZLZR = 1,
        .SliderTriggerPct = 12,
        .SliderReversalPct = 12,
        .SliderHoldMs = 90,
        .SliderMinPulseMs = 32,
        .SliderGlitchFrames = 3,
        .SliderOutputPct = 100,
        .SliderCenterBridge = 1};
}

#define FIELD(k, a, b) {#k, offsetof(MappingOptions, k), a, b}
static const struct {
    const char *name;
    size_t offset;
    int minval, maxval;
} fields[] = {FIELD(Mode, 0, 2),
              FIELD(Auto, 0, 1),
              FIELD(Reconnect, 0, 1),
              FIELD(Tray, 0, 1),
              FIELD(English, 0, 1),
              FIELD(InvertY, 0, 1),
              FIELD(SwapSticks, 0, 1),
              FIELD(SliderToRightStick, 0, 1),
              FIELD(TriggerFromZLZR, 0, 1),
              FIELD(Japanese, 0, 1),
              FIELD(SliderMode, 0, 2),
              FIELD(SliderTriggerPct, 5, 35),
              FIELD(SliderReversalPct, 6, 50),
              FIELD(SliderHoldMs, 20, 200),
              FIELD(SliderMinPulseMs, 0, 64),
              FIELD(SliderGlitchFrames, 0, 5),
              FIELD(SliderOutputPct, 50, 100),
              FIELD(SliderCenterBridge, 0, 1)};
#define COUNT (sizeof fields / sizeof fields[0])

static bool read_array(char *v, int *dest, bool bits) {
    unsigned used = 0;
    for (int i = 0; i < 18; i++) {
        char *end;
        long n = strtol(v, &end, 10);
        if (end == v || *end != (i == 17 ? 0 : ',') || n < 0 || n > (bits ? 23 : 17))
            return false;
        if (bits && (n == 14 || n == 15 || (used & (1u << n))))
            return false;
        used |= 1u << n;
        dest[i] = (int)n;
        v = end + 1;
    }
    return true;
}

static bool parse(char *buf, MappingOptions *o) {
    unsigned seen = 0;
    int legacy = -1;
    if (!strncmp(buf, "\xef\xbb\xbf", 3))
        buf += 3;
    char *ctx = NULL;
    for (char *k = strtok_s(buf, "\r\n", &ctx); k; k = strtok_s(NULL, "\r\n", &ctx)) {
        char *v = strchr(k, '=');
        if (!v || !v[1])
            return false;
        *v++ = 0;
        char *end;
        unsigned flag;
        if (!strcmp(k, "PositionLayout")) {
            if (legacy != -1)
                return false;
            if (!strcmp(v, "1") || !_stricmp(v, "true"))
                legacy = 1;
            else if (!strcmp(v, "0") || !_stricmp(v, "false"))
                legacy = 0;
            else
                return false;
            continue;
        }
        if (!strcmp(k, "Format")) {
            flag = 1;
            if (strcmp(v, "1"))
                return false;
        } else if (!strcmp(k, "Bits")) {
            flag = 2;
            if (!read_array(v, o->Bits, true))
                return false;
        } else if (!strcmp(k, "Map")) {
            flag = 4;
            if (!read_array(v, o->Map, false))
                return false;
        } else if (!strcmp(k, "Deadzone")) {
            flag = 8;
            o->Deadzone = strtod(v, &end);
            if (v == end || *end || !(o->Deadzone >= 0 && o->Deadzone <= .30))
                return false;
        } else {
            size_t i = 0;
            while (i < COUNT && strcmp(k, fields[i].name))
                i++;
            if (i == COUNT)
                continue;
            flag = 16u << i;
            long n;
            if (fields[i].maxval == 1 && !_stricmp(v, "true"))
                n = 1;
            else if (fields[i].maxval == 1 && !_stricmp(v, "false"))
                n = 0;
            else {
                n = strtol(v, &end, 10);
                if (v == end || *end)
                    return false;
            }
            if (n < fields[i].minval || n > fields[i].maxval)
                return false;
            *(int *)((char *)o + fields[i].offset) = (int)n;
        }
        if (seen & flag)
            return false;
        seen |= flag;
    }
    if (!(seen & 1) && legacy != -1) {
        const unsigned required = 8u | ((16u | 32u | 64u | 128u) << 5);
        if ((seen & required) != required)
            return false;
        if (!legacy) {
            int old[] = {3, 4, 2, 1};
            memcpy(o->Map, old, sizeof old);
        }
        return true;
    }
    if (o->Japanese)
        o->English = 0;
    const unsigned required = (16u << 9) - 1; // base fields through TriggerFromZLZR
    return (seen & required) == required;
}
bool load_profile(const wchar_t *file, MappingOptions *o) {
    FILE *f = _wfopen(file, L"rb");
    if (!f)
        return false;
    char buf[8194];
    size_t n = fread(buf, 1, sizeof buf - 1, f);
    bool ok = !ferror(f) && n <= 8192 && !memchr(buf, 0, n);
    fclose(f);
    buf[n] = 0;
    MappingOptions next = defaults();
    if (!ok || !parse(buf, &next))
        return false;
    *o = next;
    return true;
}
bool save_profile(const wchar_t *file, const MappingOptions *o) {
    wchar_t tmp[MAX_PATH + 32];
    if (swprintf(tmp, MAX_PATH + 32, L"%ls.%lu.tmp", file, GetCurrentProcessId()) < 0)
        return false;
    FILE *f = _wfopen(tmp, L"wx");
    if (!f)
        return false;
    fprintf(f, "Format=1\nDeadzone=%.15g\n", o->Deadzone);
    for (size_t i = 0; i < COUNT; i++)
        fprintf(f, "%s=%d\n", fields[i].name, *(const int *)((const char *)o + fields[i].offset));
    for (int j = 0; j < 2; j++) {
        fprintf(f, "%s=", j ? "Bits" : "Map");
        for (int i = 0; i < 18; i++)
            fprintf(f, "%d%c", j ? o->Bits[i] : o->Map[i], i == 17 ? '\n' : ',');
    }
    bool ok = !ferror(f);
    if (fclose(f) || !ok ||
        !MoveFileExW(tmp, file, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH)) {
        DeleteFileW(tmp);
        return false;
    }
    return true;
}

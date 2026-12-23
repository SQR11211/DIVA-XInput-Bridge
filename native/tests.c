// Copyright (c) 2026 SQR11211
// SPDX-License-Identifier: GPL-3.0-or-later
#include "core.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <windows.h>

#define CHECK(x)                                                                                   \
    do {                                                                                           \
        if (!(x)) {                                                                                \
            fprintf(stderr, "failure at %d: %s\n", __LINE__, #x);                                  \
            exit(1);                                                                               \
        }                                                                                          \
    } while (0)

// Compare an optional binary stream of timestamp, report and three expected gamepads.
static int compare(const char *path) {
    FILE *f = fopen(path, "rb");
    CHECK(f);
    Session session = {0};
    Slider engines[3] = {0};
    MappingOptions o = defaults();
    int64_t us, prev = -1;
    int frames = 0;
    while (fread(&us, 1, 8, f) == 8) {
        if (us < 0) {
            session = (Session){0};
            memset(engines, 0, sizeof engines);
            prev = -1;
            continue;
        }
        uint8_t b[64];
        SwitchProState s;
        CHECK(fread(b, 1, 64, f) == 64);
        int kind = fgetc(f);
        CHECK((int)decode(&session, b, 64, us, &s) == kind);
        if (kind != Input)
            continue;
        for (int i = 0; i < 3; i++) {
            o.SliderMode = i;
            XUSB_REPORT expected;
            CHECK(fread(&expected, 1, 12, f) == 12);
            XUSB_REPORT actual = map_report(&engines[i], s, &o, prev < 0 ? 8 : (us - prev) / 1000.);
            if (memcmp(&actual, &expected, 12)) {
                fprintf(stderr, "diff frame %d mode %d\n", frames, i);
                return 1;
            }
        }
        prev = us;
        frames++;
    }
    CHECK(feof(f) && frames);
    fclose(f);
    printf("%d frames x 3 modes matched\n", frames);
    return 0;
}

int main(int argc, char **argv) {
    if (argc == 2)
        return compare(argv[1]);
    Session session = {0};
    Slider engine = {0};
    MappingOptions o = defaults();
    SwitchProState s;
    uint8_t b[64] = {0x30, 1, 0, 0, 0, 0, 240, 15, 127, 240, 15, 127};
    CHECK(decode(&session, b, 64, 0, &s) == Input && s.LX == 2048 && session.Corrected == 1);
    CHECK(decode(&session, b, 64, 151000, &s) == Input && s.LX == 4080);
    CHECK(decode(&session, b, 63, 152000, &s) == Invalid && !s.Connected);
    b[0] = 0x81;
    for (int i = 0; i < 3; i++)
        CHECK(decode(&session, b, 64, 160000, &s) == Reply);
    CHECK(decode(&session, b, 64, 160000, &s) == Invalid);
    s = (SwitchProState){2048, 2032, 2048, 2032, 0xffffff, true};
    XUSB_REPORT r = map_report(&engine, s, &o, 8);
    CHECK(r.wButtons == 0xf7ff && r.bLeftTrigger == 255 && r.bRightTrigger == 255 && !r.sThumbLX &&
          !r.sThumbRY);
    s.Buttons = 2;
    CHECK(map_report(&engine, s, &o, 8).wButtons == 0x8000);
    o.SliderMode = 1;
    s.LX = 600;
    map_report(&engine, s, &o, 8);
    s.LX = 1100;
    CHECK(map_report(&engine, s, &o, 8).sThumbLX == 32767);
    o.SliderMode = 2;
    s.LX = 4080;
    CHECK(map_report(&engine, s, &o, 8).sThumbLX == 0);
    s.LX = 2640;
    CHECK(map_report(&engine, s, &o, 8).sThumbLX == 32767);
    s.Connected = false;
    r = map_report(&engine, s, &o, 8);
    CHECK(!memcmp(&r, &(XUSB_REPORT){0}, 12));
    wchar_t file[MAX_PATH], dir[MAX_PATH];
    CHECK(GetTempPathW(MAX_PATH, dir));
    CHECK(GetTempFileNameW(dir, L"div", 0, file));
    CHECK(save_profile(file, &o));
    MappingOptions next = defaults();
    CHECK(load_profile(file, &next) && next.SliderMode == 2);
    o.Bits[1] = o.Bits[0];
    CHECK(save_profile(file, &o) && !load_profile(file, &next) && next.Bits[1] == 0);
    DeleteFileW(file);
    puts("offline OK");
    return 0;
}

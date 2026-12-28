// Copyright (c) 2026 SQR11211
// SPDX-License-Identifier: GPL-3.0-or-later
#include "worker.h"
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
    Stream streams[3] = {0};
    MappingOptions o = defaults();
    int64_t us;
    size_t got;
    int frames = 0;
    while ((got = fread(&us, 1, 8, f)) == 8) {
        if (us < 0) {
            memset(streams, 0, sizeof streams);
            continue;
        }
        uint8_t b[64];
        CHECK(fread(b, 1, 64, f) == 64);
        int kind = fgetc(f);
        for (int i = 0; i < 3; i++) {
            o.SliderMode = i;
            CHECK((int)stream_step(&streams[i], &o, b, 64, us) == kind);
            if (kind != Input)
                continue;
            XUSB_REPORT expected;
            CHECK(fread(&expected, 1, 12, f) == 12);
            XUSB_REPORT actual = streams[i].view.output;
            if (memcmp(&actual, &expected, 12)) {
                fprintf(stderr, "diff frame %d mode %d\n", frames, i);
                return 1;
            }
        }
        if (kind == Input)
            frames++;
    }
    CHECK(!got && feof(f) && !ferror(f) && frames);
    fclose(f);
    printf("%d frames x 3 modes matched\n", frames);
    return 0;
}

static void replug_checks(void) {
    MappingOptions o = defaults();
    uint8_t idle[64] = {0x30, 1, 0, 0, 0, 0, 0, 8, 127, 0, 8, 127};
    uint8_t ack[64] = {0x21, [13] = 0x80, 0x03};
    uint8_t factory[64] = {0x21, [13] = 0x90, 0x10, 0x3d, 0x60, 0, 0, 0x19};
    uint8_t left[64] = {0x30, 0x27, 0, 0, 0, 0, 0, 0, 127, 0, 8, 127};
    for (int mode = 0; mode < 3; mode++) {
        Stream s = {0};
        o.SliderMode = mode;
        // PG-SW056 replug: the second ACK immediately precedes the factory read.
        CHECK(stream_step(&s, &o, idle, 64, 237500) == Input);
        ack[14] = 0x03;
        CHECK(stream_step(&s, &o, ack, 64, 245506) == Reply);
        CHECK(stream_step(&s, &o, idle, 64, 269500) == Input);
        ack[14] = 0x40;
        CHECK(stream_step(&s, &o, ack, 64, 277523) == Reply);
        CHECK(stream_step(&s, &o, factory, 64, 285528) == Reply);
        for (int i = 0; i < 3; i++) {
            CHECK(stream_step(&s, &o, left, 64, 293549 + i * 8000) == Input);
            CHECK(s.view.input.LX == 2048 && !s.view.output.sThumbLX);
        }
        CHECK(!s.view.bad && s.view.replies == 3 && s.view.corrected == 3);
        CHECK(stream_step(&s, &o, left, 64, 317560) == Input && !s.view.input.LX);
        if (!mode)
            CHECK(s.view.output.sThumbLX == -32767);
    }
    Stream s = {0};
    CHECK(stream_step(&s, &o, idle, 64, 0) == Input);
    CHECK(stream_step(&s, &o, ack, 64, 1000) == Reply);
    CHECK(stream_step(&s, &o, left, 64, 2000) == Input && !s.view.input.LX);
    ack[14] = 0x41;
    CHECK(stream_step(&s, &o, ack, 64, 3000) == Invalid);
    ack[14] = 0x03;
    for (int i = 0; i < 3; i++)
        CHECK(stream_step(&s, &o, ack, 64, 4000 + i) == Reply);
    CHECK(stream_step(&s, &o, ack, 64, 5000) == Invalid);
}

static void stream_checks(void) {
    MappingOptions o = defaults();
    Stream s = {0};
    uint8_t b[64] = {0x30, 1, 0, 0, 0, 0, 0, 8, 127, 0, 8, 127};
    CHECK(stream_step(&s, &o, b, 64, 0) == Input);
    b[3] = 1;
    stream_step(&s, &o, b, 64, 1000);
    CHECK(s.view.output.wButtons == 0x4000);
    b[3] = 0;
    stream_step(&s, &o, b, 64, 2000);
    CHECK(s.view.cycle == 1 && s.view.lastBit == 0);
    b[3] = 3;
    stream_step(&s, &o, b, 64, 3000);
    b[3] = 0;
    stream_step(&s, &o, b, 64, 4000);
    CHECK(s.view.cycle == 1);
    b[3] = 2;
    stream_step(&s, &o, b, 64, 5000);
    CHECK(stream_step(&s, &o, NULL, 0, 155000) == Invalid);
    CHECK(!s.view.output.wButtons && s.view.status == Paused && !s.haveTime);
    b[3] = 0;
    stream_step(&s, &o, b, 64, 156000);
    CHECK(s.view.cycle == 1);
    b[0] = 0x81;
    for (int i = 0; i < 3; i++)
        CHECK(stream_step(&s, &o, b, 64, 160000) == Reply);
    for (int i = 0; i < 8; i++)
        CHECK(stream_step(&s, &o, b, 64, 170000) == Invalid);
    CHECK(s.invalid == 8 && s.view.replies == 3);
    for (int length = 1; length < 64; length++) {
        uint8_t *short_packet = malloc(length);
        CHECK(short_packet);
        memset(short_packet, 0x30, length);
        CHECK(stream_step(&s, &o, short_packet, length, 180000) == Invalid);
        free(short_packet);
    }
    CHECK(stream_step(&s, &o, b, 65, 190000) == Invalid);
    CHECK(stream_step(&s, &o, b, -1, 190000) == Invalid);
    CHECK(stream_step(&s, &o, b, 64, INT64_MAX) == Invalid);
    uint32_t seed = 8;
    for (int i = 0; i < 120000; i++) {
        if (i % 40000 == 0) {
            o.SliderMode = i / 40000;
            s = (Stream){0};
        }
        for (int j = 1; j <= 11; j++) {
            seed = 1664525u * seed + 1013904223u;
            b[j] = (uint8_t)(seed >> 24);
        }
        b[0] = (i % 13 == 0) ? 0x81 : 0x30;
        ReportKind k = stream_step(&s, &o, b, 64, (int64_t)i * 8000);
        if (k == Invalid)
            CHECK(!memcmp(&s.view.output, &(XUSB_REPORT){0}, sizeof(XUSB_REPORT)));
        CHECK(s.view.length <= 64);
    }
}
static void legacy_checks(const wchar_t *path) {
    MappingOptions o = defaults();
    FILE *f = _wfopen(path, L"wb");
    CHECK(f);
    fputs("\xef\xbb\xbf"
          "PositionLayout=False\nInvertY=True\nSwapSticks=False\nSliderToRightStick="
          "1\nTriggerFromZLZR=0\nDeadzone=0.20\n",
          f);
    CHECK(!fclose(f) && load_profile(path, &o) && o.InvertY && !o.TriggerFromZLZR &&
          o.Map[0] == 3 && o.Deadzone == .2);
    f = _wfopen(path, L"ab");
    CHECK(f);
    fputs("InvertY=0\n", f);
    CHECK(!fclose(f) && !load_profile(path, &o) && o.InvertY);
    f = _wfopen(path, L"wb");
    CHECK(f);
    for (int i = 0; i < 8193; i++)
        fputc('A', f);
    CHECK(!fclose(f) && !load_profile(path, &o));
}
int main(int argc, char **argv) {
    replug_checks();
    stream_checks();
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
    legacy_checks(file);
    CHECK(DeleteFileW(file));
    puts("offline OK");
    return 0;
}

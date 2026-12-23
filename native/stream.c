// Copyright (c) 2026 SQR11211
// SPDX-License-Identifier: GPL-3.0-or-later
#include "worker.h"
#include <string.h>
ReportKind stream_step(Stream *stream, const MappingOptions *o, const uint8_t *data, int n,
                       int64_t now) {
    Snapshot *v = &stream->view;
    if (!data || n < 0 || n > 64)
        n = 0;
    SwitchProState state;
    ReportKind kind = decode(&stream->reports, data, n, now, &state);
    if (kind == Reply)
        v->replies++;
    else {
        if (kind == Input) {
            stream->invalid = 0;
            stream->valid++;
            v->frames++;
        } else if (n) {
            stream->invalid++;
            v->bad++;
        }
        // Complete single-key cycles at HID rate so a UI frame cannot miss a tap.
        if (!state.Connected) {
            stream->armed = false;
            stream->held = 0;
        } else if (state.Buttons)
            stream->held |= state.Buttons;
        else {
            if (stream->armed && stream->held && !(stream->held & (stream->held - 1))) {
                v->lastBit = 0;
                while ((stream->held >>= 1) != 0)
                    v->lastBit++;
                v->cycle++;
            }
            stream->held = 0;
            stream->armed = true;
        }
        v->input = state;
        v->output = map_report(&stream->slider, state, o,
                               stream->haveTime ? (now - stream->prev) / 1000. : 8);
        stream->haveTime = kind == Input;
        stream->prev = now;
        v->slider = stream->slider.telemetry;
        v->corrected = stream->reports.Corrected;
        v->status = !n ? Paused : Monitor;
        v->length = n;
        if (memcmp(&v->output, &(XUSB_REPORT){0}, sizeof v->output))
            v->awaiting = false;
        memset(v->raw, 0, sizeof v->raw);
        if (n)
            memcpy(v->raw, data, n);
        if (now - stream->window >= 1000000) {
            v->hz = stream->valid * 1000000. / (now - stream->window);
            stream->window = now;
            stream->valid = 0;
        }
        if (!n) {
            v->hz = 0;
            stream->window = now;
            stream->valid = 0;
        }
    }

    return kind;
}

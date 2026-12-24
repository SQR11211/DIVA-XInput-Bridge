// Copyright (c) 2026 SQR11211
// SPDX-License-Identifier: GPL-3.0-or-later
#pragma once
#include "core.h"
#include <windows.h>
enum Status { Stopped, Searching, Multiple, Monitor, Running, Lost, Paused, Recovering, Failed };
typedef struct {
    SYSTEMTIME when;
    const wchar_t *operation;
    DWORD code;
} Fault;
enum { FaultCapacity = 16 };
typedef struct {
    SwitchProState input;
    XUSB_REPORT output;
    SliderTelemetry slider;
    enum Status status;
    double hz;
    int bad, corrected, cycle, lastBit, length;
    bool awaiting;
    unsigned session;
    double ms;
    uint8_t raw[64];
    unsigned long frames, replies;
} Snapshot;
// One per device open. The worker alone owns the output target and this state.
typedef struct {
    Session reports;
    Slider slider;
    Snapshot view;
    unsigned held;
    bool armed, haveTime;
    int64_t prev, window;
    int valid, invalid;
} Stream;
ReportKind stream_step(Stream *stream, const MappingOptions *o, const uint8_t *data, int n,
                       int64_t now);
typedef struct {
    int64_t us;
    int length;
    uint8_t bytes[64];
    int mode;
} Sample;
typedef struct {
    SRWLOCK lock;
    HANDLE change;
    bool enabled, suspended, exit, record, inSession, arrivalDuringScan;
    // Preserve errors while the tray UI sleeps. Messages are static literals.
    Fault faults[FaultCapacity];
    unsigned faultCount;
    MappingOptions config;
    Snapshot view;
    int count;
    Sample samples[15000];
} Bridge;
DWORD WINAPI worker(void *ctx);

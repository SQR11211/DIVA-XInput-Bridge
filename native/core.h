// Copyright (c) 2026 SQR11211
// SPDX-License-Identifier: GPL-3.0-or-later
#pragma once
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
typedef struct {
    int LX, LY, RX, RY;
    unsigned Buttons;
    bool Connected;
} SwitchProState;
typedef struct {
    uint16_t wButtons;
    uint8_t bLeftTrigger, bRightTrigger;
    short sThumbLX, sThumbLY, sThumbRX, sThumbRY;
} XUSB_REPORT;
_Static_assert(sizeof(XUSB_REPORT) == 12, "ViGEm ABI");
typedef struct {
    int Bits[18], Map[18];
    double Deadzone;
    int Auto, Reconnect, Tray, English, Japanese, Mode, InvertY, SwapSticks, SliderToRightStick,
        TriggerFromZLZR;
    int SliderMode, SliderTriggerPct, SliderReversalPct, SliderHoldMs, SliderMinPulseMs,
        SliderGlitchFrames, SliderOutputPct, SliderCenterBridge;
} MappingOptions;
typedef enum { Stock, EnhancedNormal, EnhancedArcade } SliderAlgorithm;
typedef enum { Idle, Touched, SlideLeft, SlideRight, StickPass } SliderSideState;
typedef struct {
    SliderAlgorithm Algorithm;
    SliderSideState LeftState, RightState;
    int LeftDir, RightDir;
    int LeftDelta, RightDelta;
    int GlitchesFiltered;
    bool CenterBridged;
} SliderTelemetry;
typedef struct {
    bool Touched;
    int Anchor;
    int LastRaw;
    int Dir;
    double HoldRemMs;
    double PulseAgeMs;
    bool HasPending;
    int PendingRaw;
    int PendingDir;
    int OutlierCount;
    int LastDelta;
    int LastReleaseDir;
    int LastReleaseRaw;
    double ReleaseAgeMs;

} NormalHalf;
typedef struct {
    int Step;
    int Dir;
    double HoldRemMs;
    double PulseAgeMs;
    int CandStep;
    int CandCount;
    int LastOffset;

} ArcadeHalf;
typedef struct {
    NormalHalf normalL, normalR;
    ArcadeHalf arcadeL, arcadeR;
    SliderTelemetry telemetry;
    int lastMode;
} Slider;
typedef struct {
    int replies, startup, calibration, Corrected;
    int64_t deadline;
    bool seen, centered;
} Session;
typedef enum { Invalid, Reply, Input } ReportKind;
ReportKind decode(Session *session, const uint8_t *b, int length, int64_t now_us,
                  SwitchProState *out);
XUSB_REPORT map_report(Slider *engine, SwitchProState s, const MappingOptions *options,
                       double dtMs);
MappingOptions defaults(void);
bool load_profile(const wchar_t *file, MappingOptions *o);
bool save_profile(const wchar_t *file, const MappingOptions *o);

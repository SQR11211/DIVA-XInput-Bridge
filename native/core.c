// Copyright (c) 2026 SQR11211
// SPDX-License-Identifier: GPL-3.0-or-later
#include "core.h"
#include <limits.h>
#include <math.h>
#include <stdlib.h>
enum { CenterX = 2048, CenterY = 2032 };
ReportKind decode(Session *session, const uint8_t *b, int length, int64_t now,
                  SwitchProState *out) {
    SwitchProState state = {0};
    if (!out)
        return Invalid;
    *out = state;
    if (!session || now < 0 || now > INT64_MAX - 150000)
        return Invalid;
    if (!b)
        length = 0;

    bool opening = !session->seen;
    session->seen = true;
    if (now > session->deadline)
        session->startup = session->calibration = 0;
    if (length == 64 && b[0] != 0x30) {
        bool usb = b[0] == 0x81 && (b[1] == 1 || b[1] == 2);
        // The 0x03 and 0x40 ACKs during replug carry no player input. Keep the
        // last centered sample for the subsequent 0x603D calibration check.
        bool ack = b[0] == 0x21 && b[13] == 0x80 &&
                   (b[14] == 0x03 || b[14] == 0x30 || b[14] == 0x40);
        bool read = b[0] == 0x21 && b[13] == 0x90 && b[14] == 0x10 && b[17] == 0 && b[18] == 0;
        bool factory = read && b[15] == 0x3d && b[16] == 0x60 && b[19] == 0x19;
        bool user = read && b[15] == 0x10 && b[16] == 0x80 && b[19] == 0x18;
        // Replies carry no new player state. A reply flood must not keep a key down.
        if ((usb || ack || factory || user) && session->replies < 3) {
            session->replies++;
            session->calibration = 0;
            if (opening && usb && b[1] == 1) {
                session->startup = 16;
                session->deadline = now + 1000000 * 15 / 100;
            } else if (!ack)
                session->startup = 0;
            if (factory && session->centered) {
                session->calibration = 3;
                session->deadline = now + 1000000 / 25;
            }
            return Reply;
        }
    }
    if (length != 64 || b[0] != 0x30 || !(b[6] | b[7] | b[8] | b[9] | b[10] | b[11])) {
        session->startup = session->calibration = 0;
        session->centered = false;
        return Invalid;
    }
    state.LX = b[6] | ((b[7] & 15) << 8);
    state.LY = (b[7] >> 4) | (b[8] << 4);
    state.RX = b[9] | ((b[10] & 15) << 8);
    state.RY = (b[10] >> 4) | (b[11] << 4);

    state.Buttons = (unsigned)(b[3] | b[4] << 8 | b[5] << 16) & 0xff3fff;
    state.Connected = true;
    session->replies = 0;
    // PG-SW056 cold replug self-test: contiguous run of both X at 4080 (with idle Y)
    // immediately after 81 01, or at session open with low counter and no buttons pressed.
    bool bothRight =
        state.LX == 4080 && state.RX == 4080 && state.LY == CenterY && state.RY == CenterY;
    if (opening && bothRight && state.Buttons == 0 && b[1] >= 1 && b[1] <= 12) {
        session->startup = 16;
        session->deadline = now + 1000000 * 15 / 100;
    }
    if (session->startup > 0 && bothRight && b[1] >= 1 && b[1] <= 20) {
        state.LX = state.RX = CenterX;
        session->Corrected++;
        session->startup--;
    } else
        session->startup = 0;
    // B12 cycles independently. Only the immediate run of zero LX after 603D qualifies.
    // The 40 ms limit only expires stale evidence. No frame is held or delayed.
    if (session->calibration > 0 && state.LX == 0 && state.LY == CenterY) {
        state.LX = CenterX;
        session->Corrected++;
        session->calibration--;
    } else
        session->calibration = 0;
    session->centered = state.LX == CenterX;

    *out = state;
    return Input;
}
static NormalHalf normal_idle(void) {
    NormalHalf h = {0};
    h.Anchor = h.LastRaw = h.PendingRaw = h.LastReleaseRaw = CenterX;
    h.ReleaseAgeMs = 1000;
    return h;
}
static double Clamp(double v, double lo, double hi) { return v < lo ? lo : v > hi ? hi : v; }
static int sign(double v) { return (v > 0) - (v < 0); }
#define MAX(a, b) ((a) > (b) ? (a) : (b))
#define MIN(a, b) ((a) < (b) ? (a) : (b))
static const int IdleBand = 16;
static const int StickYThreshold = 240;
static const int MaxNormalJump = 2200;
static const int EdgeZoneLow = 256;
static const int EdgeZoneHigh = 3840;
static const int EdgeBounceLowTarget = 768;
static const int EdgeBounceHighTarget = 3300;
static const int CenterBridgeLeftEdge = 3300;
static const int CenterBridgeRightEdge = 1024;
static const int EdgeLiftoffJump = 960;
static const int PendingConfirmStep = 160;
static const double RecentReleaseWindowMs = 40.0;

static int StepNormal(NormalHalf *h, int raw, double dtMs, const MappingOptions *o, int forceDir,
                      int *glitches) {
    int trig = MAX(120, (int)nearbyint(o->SliderTriggerPct * 2048.0 / 100.0));
    int rev = MAX(120, (int)nearbyint(o->SliderReversalPct * 2048.0 / 100.0));
    double holdMs = o->SliderHoldMs;
    double minPulseMs = o->SliderMinPulseMs;

    bool idle = abs(raw - CenterX) <= IdleBand;
    if (idle) {
        if (h->Touched) {
            h->LastReleaseDir = h->Dir;
            h->LastReleaseRaw = h->LastRaw;
            h->ReleaseAgeMs = 0;
        } else {
            h->ReleaseAgeMs = MIN(1000.0, h->ReleaseAgeMs + dtMs);
        }

        h->Touched = false;
        h->HasPending = false;
        h->OutlierCount = 0;
        h->LastDelta = 0;
        h->LastRaw = CenterX;

        if (h->Dir != 0) {
            h->PulseAgeMs += dtMs;
            if (h->PulseAgeMs < minPulseMs)
                return h->Dir;
            h->Dir = 0;
        }
        h->HoldRemMs = 0;
        return 0;
    }

    h->ReleaseAgeMs = 1000.0;

    if (!h->Touched) {
        h->Touched = true;
        h->Anchor = raw;
        h->LastRaw = raw;
        h->HasPending = false;
        h->OutlierCount = 0;
        h->LastDelta = 0;

        if (forceDir != 0) {
            h->Dir = forceDir;
            h->HoldRemMs = holdMs;
            h->PulseAgeMs = 0;
            return h->Dir;
        }

        if (h->Dir != 0) {
            h->PulseAgeMs += dtMs;
            h->HoldRemMs -= dtMs;
            if (h->HoldRemMs <= 0)
                h->Dir = 0;
        }
        return h->Dir;
    }

    // Reject a 1-packet impossible wrap/jump across more than half the bar.
    if (abs(raw - h->LastRaw) > MaxNormalJump) {
        if (h->OutlierCount == 0) {
            h->OutlierCount = 1;
            if (*glitches < INT_MAX)
                (*glitches)++;
            if (h->Dir != 0) {
                h->PulseAgeMs += dtMs;
                h->HoldRemMs -= dtMs;
                if (h->HoldRemMs <= 0)
                    h->Dir = 0;
            }
            return h->Dir;
        }
        // Two consecutive packets at the distant position: accept as real new touch position.
        h->OutlierCount = 0;
        h->Anchor = raw;
        h->LastRaw = raw;
        h->HasPending = false;
        h->LastDelta = 0;
        return h->Dir;
    }
    h->OutlierCount = 0;

    int delta = raw - h->Anchor;
    h->LastDelta = delta;

    if (h->Dir == 0) {
        if (abs(delta) >= trig) {
            int newDir = delta > 0 ? 1 : -1;
            bool edgeLiftoffCandidate =
                (h->Anchor <= EdgeZoneLow && newDir == 1 && delta >= EdgeLiftoffJump) ||
                (h->Anchor >= EdgeZoneHigh && newDir == -1 && -delta >= EdgeLiftoffJump);

            if (edgeLiftoffCandidate) {
                if (!h->HasPending || h->PendingDir != newDir) {
                    h->HasPending = true;
                    h->PendingRaw = raw;
                    h->PendingDir = newDir;
                } else if ((raw - h->PendingRaw) * newDir >= PendingConfirmStep) {
                    h->Dir = newDir;
                    h->Anchor = raw;
                    h->HoldRemMs = holdMs;
                    h->PulseAgeMs = 0;
                    h->HasPending = false;
                }
            } else {
                h->Dir = newDir;
                h->Anchor = raw;
                h->HoldRemMs = holdMs;
                h->PulseAgeMs = 0;
                h->HasPending = false;
            }
        } else if (h->HasPending) {
            h->HasPending = false;
        }
    } else {
        h->PulseAgeMs += dtMs;
        if (delta * h->Dir > 0) {
            // Continuing motion in the active direction keeps chain slides alive.
            h->Anchor = raw;
            h->HoldRemMs = holdMs;
            h->HasPending = false;
        } else if (delta * h->Dir < 0 && abs(delta) >= rev) {
            int newDir = -h->Dir;
            // Guard ONLY against PG-SW056 single-step edge liftoff jump straight past pad 2
            // (e.g. 0 -> 1008 or 240 -> 1008 -> 2048), never blocking normal reversals (0 -> 752,
            // 4080 -> 3824).
            bool edgeLiftoffBounce =
                (h->Anchor <= EdgeZoneLow && h->Dir == -1 && raw > EdgeBounceLowTarget) ||
                (h->Anchor >= EdgeZoneHigh && h->Dir == 1 && raw < EdgeBounceHighTarget);

            if (edgeLiftoffBounce) {
                if (!h->HasPending || h->PendingDir != newDir) {
                    h->HasPending = true;
                    h->PendingRaw = raw;
                    h->PendingDir = newDir;
                    h->HoldRemMs -= dtMs;
                    if (h->HoldRemMs <= 0) {
                        h->Dir = 0;
                        h->Anchor = raw;
                        h->HasPending = false;
                    }
                } else if ((raw - h->PendingRaw) * newDir >= PendingConfirmStep) {
                    h->Dir = newDir;
                    h->Anchor = raw;
                    h->HoldRemMs = holdMs;
                    h->PulseAgeMs = 0;
                    h->HasPending = false;
                } else {
                    h->HoldRemMs -= dtMs;
                    if (h->HoldRemMs <= 0) {
                        h->Dir = 0;
                        h->Anchor = raw;
                        h->HasPending = false;
                    }
                }
            } else {
                h->Dir = newDir;
                h->Anchor = raw;
                h->HoldRemMs = holdMs;
                h->PulseAgeMs = 0;
                h->HasPending = false;
            }
        } else if (delta * h->Dir < 0 && abs(delta) >= 128) {
            // Finger has clearly started moving opposite to the active slide:
            // drop the stale old direction immediately so it cannot cause a WRONG judgment.
            h->Dir = 0;
            h->HoldRemMs = 0;
            h->HasPending = false;
        } else {
            h->HoldRemMs -= dtMs;
            if (h->HoldRemMs <= 0) {
                h->Dir = 0;
                h->Anchor = raw;
                h->HasPending = false;
            }
        }
    }

    h->LastRaw = raw;
    return h->Dir;
}

static bool IsArcadeNormalLeak(int raw) {
    int b = raw >> 4;
    return (b & 0x0F) == 0x0F && b != 0xFF && b != 0xBF;
}

static int ArcadeLadderStep(int raw, int centerBand) {
    if (abs(raw - CenterX) <= centerBand)
        return 0;
    if (raw <= 16)
        return -3;
    if (raw >= 4064)
        return 3;
    if (raw < 900)
        return -2;
    if (raw < CenterX)
        return -1;
    if (raw <= 3200)
        return 1;
    return 2;
}

static int StepArcade(ArcadeHalf *h, int raw, double dtMs, const MappingOptions *o, int *glitches) {
    // PG-SW056 hardware ARCADE mode outputs a 7-level clamped accumulator (-3..+3):
    // 0x00(-3), 0x25(-2), 0x40/0x5A(-1), 0x80(0), 0xA5/0xBF(+1), 0xDA/0xF4(+2), 0xFF(+3),
    // interspersed with 1-2 packet NORMAL-mode 0x_F position leaks.
    // Differentiating ladder steps detects non-lifting L/R reversals immediately (e.g. +3 -> +2),
    // without waiting 150-250ms for the firmware accumulator to cross 2048.
    int trig = MAX(120, (int)nearbyint(o->SliderTriggerPct * 2048.0 / 100.0));
    int centerBand = MAX(96, MIN(240, trig / 2));
    int revConfirm = MAX(1, o->SliderGlitchFrames);
    int edgeConfirm = o->SliderGlitchFrames == 0 ? 1 : o->SliderGlitchFrames * 2;
    double holdMs = MAX(o->SliderHoldMs, 100.0);
    double bridgeHoldMs = o->SliderCenterBridge ? MIN(o->SliderHoldMs, 56.0) : o->SliderMinPulseMs;
    double minPulseMs = o->SliderMinPulseMs;

    h->LastOffset = raw - CenterX;
    bool pegged = (h->Dir == 1 && h->Step == 3) || (h->Dir == -1 && h->Step == -3);

    // Filter PG-SW056 NORMAL-mode 0x_F position leaks without disturbing ladder state.
    if (o->SliderGlitchFrames > 0 && IsArcadeNormalLeak(raw)) {
        if (*glitches < INT_MAX)
            (*glitches)++;
        if (h->Dir != 0) {
            h->PulseAgeMs += dtMs;
            if (!pegged) {
                h->HoldRemMs -= dtMs;
                if (h->HoldRemMs <= 0 && h->PulseAgeMs >= minPulseMs)
                    h->Dir = 0;
            }
        }
        return h->Dir;
    }

    int s = ArcadeLadderStep(raw, centerBand);

    if (s == h->Step) {
        h->CandCount = 0;
        if (h->Dir != 0) {
            h->PulseAgeMs += dtMs;
            if (pegged) {
                // Pegged at clamp in active slide direction: keep chain slide alive.
                h->HoldRemMs = bridgeHoldMs;
            } else {
                h->HoldRemMs -= dtMs;
                if (h->HoldRemMs <= 0 && h->PulseAgeMs >= minPulseMs)
                    h->Dir = 0;
            }
        }
        return h->Dir;
    }

    // Hardware returned to center (step 0).
    if (s == 0) {
        bool liftoff = abs(h->Step) >= 2;
        h->Step = 0;
        h->CandCount = 0;
        if (h->Dir != 0) {
            h->PulseAgeMs += dtMs;
            // Liftoff from +-2/+-3 uses short bridge; stepping cleanly through +-1 -> 0 bridges
            // full hold.
            h->HoldRemMs = liftoff ? MIN(h->HoldRemMs, bridgeHoldMs) : MAX(h->HoldRemMs, holdMs);
            if (h->HoldRemMs <= 0 && h->PulseAgeMs >= minPulseMs)
                h->Dir = 0;
        }
        return h->Dir;
    }

    int moveDir = s > h->Step ? 1 : -1;
    int need = 1;
    if (h->Step == 0 && abs(s) == 3) {
        // Suppress initial touch-down extreme edge spike (0 or 4080 straight from idle).
        need = edgeConfirm;
    } else if (h->Dir != 0 && moveDir == -h->Dir) {
        // Debounce opposite ladder transitions so 1-2 packet dips never cause false reversal.
        need = revConfirm;
    } else if (h->Dir == 0 && abs(s) == 3) {
        // Prevent 1-packet edge wobble (e.g. +2 -> +3 -> +2) when hovering near clamp.
        need = MAX(2, revConfirm);
    }

    if (s == h->CandStep)
        h->CandCount++;
    else {
        h->CandStep = s;
        h->CandCount = 1;
    }

    if (h->CandCount < need) {
        if (h->Dir != 0) {
            h->PulseAgeMs += dtMs;
            if (!pegged) {
                h->HoldRemMs -= dtMs;
                if (h->HoldRemMs <= 0 && h->PulseAgeMs >= minPulseMs)
                    h->Dir = 0;
            }
        }
        return h->Dir;
    }

    // Confirmed ladder step transition: emit immediate direction of step change!
    h->Step = s;
    h->CandCount = 0;
    h->Dir = moveDir;
    h->HoldRemMs = holdMs;
    h->PulseAgeMs = 0;
    return h->Dir;
}

static SliderSideState DirectionToState(int dir, bool touched) {
    if (dir < 0)
        return SlideLeft;
    if (dir > 0)
        return SlideRight;
    return touched ? Touched : Idle;
}

static double ComputeAxisY(int rawY, const MappingOptions *o) {
    double y = (rawY - CenterY) / 2048.0;
    if (o->InvertY)
        y = -y;
    double mag = fabs(y);
    if (mag <= o->Deadzone)
        return 0;
    double scale = (mag - o->Deadzone) / (1.0 - o->Deadzone) / mag;
    return Clamp(y * scale, -1.0, 1.0);
}

static void ComputeStick(int rawX, int rawY, const MappingOptions *o, double *x, double *y) {
    (*x) = (rawX - CenterX) / 2048.0;
    (*y) = (rawY - CenterY) / 2048.0;
    if (o->InvertY)
        (*y) = -(*y);
    double mag = sqrt((*x) * (*x) + (*y) * (*y));
    if (mag <= o->Deadzone) {
        (*x) = 0;
        (*y) = 0;
        return;
    }
    double scale = (mag - o->Deadzone) / (1.0 - o->Deadzone) / mag;
    (*x) = Clamp((*x) * scale, -1.0, 1.0);
    (*y) = Clamp((*y) * scale, -1.0, 1.0);
}

static short ToShort(double v) {
    double s = v * 32767.0;
    if (s > 32767)
        s = 32767;
    else if (s < -32768)
        s = -32768;
    return (short)nearbyint(s);
}
static void Reset(Slider *engine) {
    engine->normalL = normal_idle();
    engine->normalR = normal_idle();
    engine->arcadeL = (ArcadeHalf){0};
    engine->arcadeR = (ArcadeHalf){0};
    engine->telemetry = (SliderTelemetry){0};
    if (engine->lastMode >= 0)
        engine->telemetry.Algorithm = (SliderAlgorithm)engine->lastMode;
}

static void Apply(Slider *engine, SwitchProState s, const MappingOptions *o, double dtMs,
                  XUSB_REPORT *r) {
    if (!s.Connected) {
        Reset(engine);
        r->sThumbLX = r->sThumbLY = r->sThumbRX = r->sThumbRY = 0;
        return;
    }

    if (o->SliderMode != engine->lastMode) {
        engine->lastMode = o->SliderMode;
        Reset(engine);
    }

    if (o->SliderMode == (int)Stock) {

        {
            double lx, ly, rx, ry;
            ComputeStick(s.LX, s.LY, o, &lx, &ly);
            ComputeStick(s.RX, s.RY, o, &rx, &ry);

            if (o->SwapSticks) {
                double tx = lx, ty = ly;
                lx = rx;
                ly = ry;
                rx = tx;
                ry = ty;
            }

            if (!o->SliderToRightStick) {
                // treat slider (right stick) as unavailable; keep right stick centered
                rx = 0;
                ry = 0;
            }

            r->sThumbLX = ToShort(lx);
            r->sThumbLY = ToShort(ly);
            r->sThumbRX = ToShort(rx);
            r->sThumbRY = ToShort(ry);
        }

        engine->telemetry.Algorithm = Stock;
        engine->telemetry.LeftDir = sign(r->sThumbLX);
        engine->telemetry.RightDir = sign(r->sThumbRX);
        engine->telemetry.LeftDelta = s.LX - CenterX;
        engine->telemetry.RightDelta = s.RX - CenterX;
        engine->telemetry.LeftState = DirectionToState(engine->telemetry.LeftDir,
                                                       abs(engine->telemetry.LeftDelta) > IdleBand);
        engine->telemetry.RightState = DirectionToState(
            engine->telemetry.RightDir, abs(engine->telemetry.RightDelta) > IdleBand);
        engine->telemetry.CenterBridged = false;
        return;
    }

    if (isnan(dtMs) || dtMs < 0)
        dtMs = 0;
    else if (dtMs > 100.0)
        dtMs = 100.0;

    double lx, ly, rx, ry;
    bool stickPassL = abs(s.LY - CenterY) > StickYThreshold;
    bool stickPassR = abs(s.RY - CenterY) > StickYThreshold;

    double strength = Clamp(o->SliderOutputPct / 100.0, 0.5, 1.0);
    bool bridged = false;

    if (stickPassL) {
        engine->normalL = normal_idle();
        engine->arcadeL = (ArcadeHalf){0};
        ComputeStick(s.LX, s.LY, o, &lx, &ly);
        engine->telemetry.LeftState = StickPass;
        engine->telemetry.LeftDir = sign(lx);
        engine->telemetry.LeftDelta = s.LX - CenterX;
    } else {
        ly = ComputeAxisY(s.LY, o);
        lx = 0;
    }

    if (stickPassR) {
        engine->normalR = normal_idle();
        engine->arcadeR = (ArcadeHalf){0};
        ComputeStick(s.RX, s.RY, o, &rx, &ry);
        engine->telemetry.RightState = StickPass;
        engine->telemetry.RightDir = sign(rx);
        engine->telemetry.RightDelta = s.RX - CenterX;
    } else {
        ry = ComputeAxisY(s.RY, o);
        rx = 0;
    }

    if (o->SliderMode == (int)EnhancedNormal) {
        engine->telemetry.Algorithm = EnhancedNormal;
        int forceL = 0, forceR = 0;
        if (o->SliderCenterBridge && !stickPassL && !stickPassR) {
            bool leftIdle = abs(s.LX - CenterX) <= IdleBand;
            bool rightIdle = abs(s.RX - CenterX) <= IdleBand;
            bool leftSlidingRightNearCenter =
                (engine->normalL.Dir == 1 && engine->normalL.LastRaw >= CenterBridgeLeftEdge) ||
                (engine->normalL.ReleaseAgeMs <= RecentReleaseWindowMs &&
                 engine->normalL.LastReleaseDir == 1 &&
                 engine->normalL.LastReleaseRaw >= CenterBridgeLeftEdge);
            bool rightSlidingLeftNearCenter =
                (engine->normalR.Dir == -1 && engine->normalR.LastRaw <= CenterBridgeRightEdge) ||
                (engine->normalR.ReleaseAgeMs <= RecentReleaseWindowMs &&
                 engine->normalR.LastReleaseDir == -1 &&
                 engine->normalR.LastReleaseRaw <= CenterBridgeRightEdge);

            if (!engine->normalR.Touched && !rightIdle && s.RX <= CenterBridgeRightEdge &&
                leftSlidingRightNearCenter) {
                forceR = 1;
                bridged = true;
            }
            if (!engine->normalL.Touched && !leftIdle && s.LX >= CenterBridgeLeftEdge &&
                rightSlidingLeftNearCenter) {
                forceL = -1;
                bridged = true;
            }
        }

        int dirL = 0, dirR = 0;
        int prevDirL = engine->normalL.Dir, prevDirR = engine->normalR.Dir;
        if (!stickPassL)
            dirL = StepNormal(&engine->normalL, s.LX, dtMs, o, forceL,
                              &engine->telemetry.GlitchesFiltered);
        if (!stickPassR)
            dirR = StepNormal(&engine->normalR, s.RX, dtMs, o, forceR,
                              &engine->telemetry.GlitchesFiltered);

        // Cancel stale opposite-direction tail across the center seam on continuous hand reversals.
        if (o->SliderCenterBridge && !stickPassL && !stickPassR) {
            if (dirL != 0 && dirL != prevDirL && engine->normalL.LastRaw >= CenterBridgeLeftEdge &&
                dirR == -dirL &&
                (!engine->normalR.Touched || (engine->normalR.LastRaw <= CenterBridgeRightEdge &&
                                              (engine->normalR.HoldRemMs < o->SliderHoldMs ||
                                               engine->normalR.LastDelta == 0)))) {
                engine->normalR.Dir = 0;
                engine->normalR.HoldRemMs = 0;
                engine->normalR.Anchor = engine->normalR.LastRaw;
                dirR = 0;
            } else if (dirR != 0 && dirR != prevDirR &&
                       engine->normalR.LastRaw <= CenterBridgeRightEdge && dirL == -dirR &&
                       (!engine->normalL.Touched ||
                        (engine->normalL.LastRaw >= CenterBridgeLeftEdge &&
                         (engine->normalL.HoldRemMs < o->SliderHoldMs ||
                          engine->normalL.LastDelta == 0)))) {
                engine->normalL.Dir = 0;
                engine->normalL.HoldRemMs = 0;
                engine->normalL.Anchor = engine->normalL.LastRaw;
                dirL = 0;
            }
        }

        if (!stickPassL) {
            lx = dirL * strength;
            engine->telemetry.LeftDir = dirL;
            engine->telemetry.LeftDelta = engine->normalL.LastDelta;
            engine->telemetry.LeftState = DirectionToState(dirL, engine->normalL.Touched);
        }
        if (!stickPassR) {
            rx = dirR * strength;
            engine->telemetry.RightDir = dirR;
            engine->telemetry.RightDelta = engine->normalR.LastDelta;
            engine->telemetry.RightState = DirectionToState(dirR, engine->normalR.Touched);
        }
    } else {
        engine->telemetry.Algorithm = EnhancedArcade;
        if (!stickPassL) {
            int dirL =
                StepArcade(&engine->arcadeL, s.LX, dtMs, o, &engine->telemetry.GlitchesFiltered);
            lx = dirL * strength;
            engine->telemetry.LeftDir = dirL;
            engine->telemetry.LeftDelta = engine->arcadeL.LastOffset;
            engine->telemetry.LeftState =
                DirectionToState(dirL, abs(engine->arcadeL.LastOffset) > IdleBand);
        }
        if (!stickPassR) {
            int dirR =
                StepArcade(&engine->arcadeR, s.RX, dtMs, o, &engine->telemetry.GlitchesFiltered);
            rx = dirR * strength;
            engine->telemetry.RightDir = dirR;
            engine->telemetry.RightDelta = engine->arcadeR.LastOffset;
            engine->telemetry.RightState =
                DirectionToState(dirR, abs(engine->arcadeR.LastOffset) > IdleBand);
        }
    }

    engine->telemetry.CenterBridged = bridged;

    if (o->SwapSticks) {
        double tx = lx, ty = ly;
        lx = rx;
        ly = ry;
        rx = tx;
        ry = ty;
    }
    if (!o->SliderToRightStick) {
        rx = 0;
        ry = 0;
    }

    r->sThumbLX = ToShort(lx);
    r->sThumbLY = ToShort(ly);
    r->sThumbRX = ToShort(rx);
    r->sThumbRY = ToShort(ry);
}

XUSB_REPORT map_report(Slider *engine, SwitchProState s, const MappingOptions *options,
                       double dtMs) {
    static const unsigned short masks[] = {0,   4096, 8192, 16384, 32768, 1,  2,  4,   8,
                                           256, 512,  0,    0,     32,    16, 64, 128, 1024};
    XUSB_REPORT r = {0};
    if (!engine)
        return r;
    if (!options || !s.Connected || (unsigned)s.LX > 4095 || (unsigned)s.LY > 4095 ||
        (unsigned)s.RX > 4095 || (unsigned)s.RY > 4095 ||
        !(options->Deadzone >= 0 && options->Deadzone <= .30)) {
        Reset(engine);
        return r;
    }
    for (int i = 0; i < 18; i++) {
        if ((unsigned)options->Bits[i] >= 24 || (unsigned)options->Map[i] >= 18 ||
            !(s.Buttons & (1u << options->Bits[i])))
            continue;
        int t = options->Map[i];
        r.wButtons |= masks[t];
        if (options->TriggerFromZLZR && t == 11)
            r.bLeftTrigger = 255;
        if (options->TriggerFromZLZR && t == 12)
            r.bRightTrigger = 255;
    }
    Apply(engine, s, options, dtMs, &r);
    return r;
}

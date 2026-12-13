// Copyright (c) 2026 DIVA XInput Bridge copyright holder.
// SPDX-License-Identifier: GPL-3.0-or-later
//
// This file is part of DIVA XInput Bridge.
// You may redistribute and/or modify this program under the GNU General
// Public License as published by the Free Software Foundation, either
// version 3 of the License, or (at your option) any later version.
// This program comes WITHOUT ANY WARRANTY. See LICENSE or
// <https://www.gnu.org/licenses/> for details.

using System;

namespace XInputBridge
{
    public enum SliderAlgorithm
    {
        Stock = 0,
        EnhancedNormal = 1,
        EnhancedArcade = 2
    }

    public enum SliderSideState
    {
        Idle = 0,
        Touched = 1,
        SlideLeft = 2,
        SlideRight = 3,
        StickPass = 4
    }

    public struct SliderTelemetry
    {
        public SliderAlgorithm Algorithm;
        public SliderSideState LeftState, RightState;
        public int LeftDir, RightDir;
        public int LeftDelta, RightDelta;
        public int GlitchesFiltered;
        public bool CenterBridged;
    }

    // Per-session stateful Enhanced Arcade slider engine. Zero heap allocations on the hot path.
    public sealed class EnhancedSlider
    {
        const int IdleBand = 16;
        const int StickYThreshold = 240;
        const int MaxNormalJump = 2200;
        const int EdgeZoneLow = 256;
        const int EdgeZoneHigh = 3840;
        const int EdgeBounceLowTarget = 768;
        const int EdgeBounceHighTarget = 3300;
        const int CenterBridgeLeftEdge = 3300;
        const int CenterBridgeRightEdge = 1024;
        const int EdgeLiftoffJump = 960;
        const int PendingConfirmStep = 160;
        const double RecentReleaseWindowMs = 40.0;

        struct NormalHalf
        {
            public bool Touched;
            public int Anchor;
            public int LastRaw;
            public int Dir;
            public double HoldRemMs;
            public double PulseAgeMs;
            public bool HasPending;
            public int PendingRaw;
            public int PendingDir;
            public int OutlierCount;
            public int LastDelta;
            public int LastReleaseDir;
            public int LastReleaseRaw;
            public double ReleaseAgeMs;

            public void Reset()
            {
                Touched = false;
                Anchor = StockSlider.CenterX;
                LastRaw = StockSlider.CenterX;
                Dir = 0;
                HoldRemMs = 0;
                PulseAgeMs = 0;
                HasPending = false;
                PendingRaw = StockSlider.CenterX;
                PendingDir = 0;
                OutlierCount = 0;
                LastDelta = 0;
                LastReleaseDir = 0;
                LastReleaseRaw = StockSlider.CenterX;
                ReleaseAgeMs = 1000.0;
            }
        }

        struct ArcadeHalf
        {
            public int Step;
            public int Dir;
            public double HoldRemMs;
            public double PulseAgeMs;
            public int CandStep;
            public int CandCount;
            public int LastOffset;

            public void Reset()
            {
                Step = 0;
                Dir = 0;
                HoldRemMs = 0;
                PulseAgeMs = 0;
                CandStep = 0;
                CandCount = 0;
                LastOffset = 0;
            }
        }

        NormalHalf normalL, normalR;
        ArcadeHalf arcadeL, arcadeR;
        SliderTelemetry telemetry;
        int lastMode = -1;

        public EnhancedSlider() { Reset(); }

        public SliderTelemetry Telemetry => telemetry;

        public void Reset()
        {
            normalL.Reset();
            normalR.Reset();
            arcadeL.Reset();
            arcadeR.Reset();
            telemetry = default;
            if (lastMode >= 0) telemetry.Algorithm = (SliderAlgorithm)lastMode;
        }

        public void Apply(SwitchProState s, MappingOptions o, double dtMs, ref XUSB_REPORT r)
        {
            if (!s.Connected)
            {
                Reset();
                r.sThumbLX = r.sThumbLY = r.sThumbRX = r.sThumbRY = 0;
                return;
            }

            if (o.SliderMode != lastMode)
            {
                lastMode = o.SliderMode;
                Reset();
            }

            if (o.SliderMode == (int)SliderAlgorithm.Stock)
            {
                StockSlider.Apply(s, o, ref r);
                telemetry.Algorithm = SliderAlgorithm.Stock;
                telemetry.LeftDir = Math.Sign(r.sThumbLX);
                telemetry.RightDir = Math.Sign(r.sThumbRX);
                telemetry.LeftDelta = s.LX - StockSlider.CenterX;
                telemetry.RightDelta = s.RX - StockSlider.CenterX;
                telemetry.LeftState = DirectionToState(telemetry.LeftDir, Math.Abs(telemetry.LeftDelta) > IdleBand);
                telemetry.RightState = DirectionToState(telemetry.RightDir, Math.Abs(telemetry.RightDelta) > IdleBand);
                telemetry.CenterBridged = false;
                return;
            }

            if (double.IsNaN(dtMs) || dtMs < 0) dtMs = 0;
            else if (dtMs > 100.0) dtMs = 100.0;

            double lx, ly, rx, ry;
            bool stickPassL = Math.Abs(s.LY - StockSlider.CenterY) > StickYThreshold;
            bool stickPassR = Math.Abs(s.RY - StockSlider.CenterY) > StickYThreshold;

            double strength = Clamp(o.SliderOutputPct / 100.0, 0.5, 1.0);
            bool bridged = false;

            if (stickPassL)
            {
                normalL.Reset();
                arcadeL.Reset();
                ComputeStick(s.LX, s.LY, o, out lx, out ly);
                telemetry.LeftState = SliderSideState.StickPass;
                telemetry.LeftDir = Math.Sign(lx);
                telemetry.LeftDelta = s.LX - StockSlider.CenterX;
            }
            else
            {
                ly = ComputeAxisY(s.LY, o);
                lx = 0;
            }

            if (stickPassR)
            {
                normalR.Reset();
                arcadeR.Reset();
                ComputeStick(s.RX, s.RY, o, out rx, out ry);
                telemetry.RightState = SliderSideState.StickPass;
                telemetry.RightDir = Math.Sign(rx);
                telemetry.RightDelta = s.RX - StockSlider.CenterX;
            }
            else
            {
                ry = ComputeAxisY(s.RY, o);
                rx = 0;
            }

            if (o.SliderMode == (int)SliderAlgorithm.EnhancedNormal)
            {
                telemetry.Algorithm = SliderAlgorithm.EnhancedNormal;
                int forceL = 0, forceR = 0;
                if (o.SliderCenterBridge && !stickPassL && !stickPassR)
                {
                    bool leftIdle = Math.Abs(s.LX - StockSlider.CenterX) <= IdleBand;
                    bool rightIdle = Math.Abs(s.RX - StockSlider.CenterX) <= IdleBand;
                    bool leftSlidingRightNearCenter =
                        (normalL.Dir == 1 && normalL.LastRaw >= CenterBridgeLeftEdge) ||
                        (normalL.ReleaseAgeMs <= RecentReleaseWindowMs && normalL.LastReleaseDir == 1 && normalL.LastReleaseRaw >= CenterBridgeLeftEdge);
                    bool rightSlidingLeftNearCenter =
                        (normalR.Dir == -1 && normalR.LastRaw <= CenterBridgeRightEdge) ||
                        (normalR.ReleaseAgeMs <= RecentReleaseWindowMs && normalR.LastReleaseDir == -1 && normalR.LastReleaseRaw <= CenterBridgeRightEdge);

                    if (!normalR.Touched && !rightIdle && s.RX <= CenterBridgeRightEdge && leftSlidingRightNearCenter)
                    {
                        forceR = 1;
                        bridged = true;
                    }
                    if (!normalL.Touched && !leftIdle && s.LX >= CenterBridgeLeftEdge && rightSlidingLeftNearCenter)
                    {
                        forceL = -1;
                        bridged = true;
                    }
                }

                int dirL = 0, dirR = 0;
                int prevDirL = normalL.Dir, prevDirR = normalR.Dir;
                if (!stickPassL)
                    dirL = StepNormal(ref normalL, s.LX, dtMs, o, forceL, ref telemetry.GlitchesFiltered);
                if (!stickPassR)
                    dirR = StepNormal(ref normalR, s.RX, dtMs, o, forceR, ref telemetry.GlitchesFiltered);

                // Cancel stale opposite-direction tail across the center seam on continuous hand reversals.
                if (o.SliderCenterBridge && !stickPassL && !stickPassR)
                {
                    if (dirL != 0 && dirL != prevDirL && normalL.LastRaw >= CenterBridgeLeftEdge &&
                        dirR == -dirL && (!normalR.Touched || (normalR.LastRaw <= CenterBridgeRightEdge && (normalR.HoldRemMs < o.SliderHoldMs || normalR.LastDelta == 0))))
                    {
                        normalR.Dir = 0;
                        normalR.HoldRemMs = 0;
                        normalR.Anchor = normalR.LastRaw;
                        dirR = 0;
                    }
                    else if (dirR != 0 && dirR != prevDirR && normalR.LastRaw <= CenterBridgeRightEdge &&
                        dirL == -dirR && (!normalL.Touched || (normalL.LastRaw >= CenterBridgeLeftEdge && (normalL.HoldRemMs < o.SliderHoldMs || normalL.LastDelta == 0))))
                    {
                        normalL.Dir = 0;
                        normalL.HoldRemMs = 0;
                        normalL.Anchor = normalL.LastRaw;
                        dirL = 0;
                    }
                }

                if (!stickPassL)
                {
                    lx = dirL * strength;
                    telemetry.LeftDir = dirL;
                    telemetry.LeftDelta = normalL.LastDelta;
                    telemetry.LeftState = DirectionToState(dirL, normalL.Touched);
                }
                if (!stickPassR)
                {
                    rx = dirR * strength;
                    telemetry.RightDir = dirR;
                    telemetry.RightDelta = normalR.LastDelta;
                    telemetry.RightState = DirectionToState(dirR, normalR.Touched);
                }
            }
            else
            {
                telemetry.Algorithm = SliderAlgorithm.EnhancedArcade;
                if (!stickPassL)
                {
                    int dirL = StepArcade(ref arcadeL, s.LX, dtMs, o, ref telemetry.GlitchesFiltered);
                    lx = dirL * strength;
                    telemetry.LeftDir = dirL;
                    telemetry.LeftDelta = arcadeL.LastOffset;
                    telemetry.LeftState = DirectionToState(dirL, Math.Abs(arcadeL.LastOffset) > IdleBand);
                }
                if (!stickPassR)
                {
                    int dirR = StepArcade(ref arcadeR, s.RX, dtMs, o, ref telemetry.GlitchesFiltered);
                    rx = dirR * strength;
                    telemetry.RightDir = dirR;
                    telemetry.RightDelta = arcadeR.LastOffset;
                    telemetry.RightState = DirectionToState(dirR, Math.Abs(arcadeR.LastOffset) > IdleBand);
                }
            }

            telemetry.CenterBridged = bridged;

            if (o.SwapSticks)
            {
                double tx = lx, ty = ly; lx = rx; ly = ry; rx = tx; ry = ty;
            }
            if (!o.SliderToRightStick)
            {
                rx = 0; ry = 0;
            }

            r.sThumbLX = ToShort(lx);
            r.sThumbLY = ToShort(ly);
            r.sThumbRX = ToShort(rx);
            r.sThumbRY = ToShort(ry);
        }

        static int StepNormal(ref NormalHalf h, int raw, double dtMs, MappingOptions o, int forceDir, ref int glitches)
        {
            int trig = Math.Max(120, (int)Math.Round(o.SliderTriggerPct * 2048.0 / 100.0));
            int rev = Math.Max(120, (int)Math.Round(o.SliderReversalPct * 2048.0 / 100.0));
            double holdMs = o.SliderHoldMs;
            double minPulseMs = o.SliderMinPulseMs;

            bool idle = Math.Abs(raw - StockSlider.CenterX) <= IdleBand;
            if (idle)
            {
                if (h.Touched)
                {
                    h.LastReleaseDir = h.Dir;
                    h.LastReleaseRaw = h.LastRaw;
                    h.ReleaseAgeMs = 0;
                }
                else
                {
                    h.ReleaseAgeMs = Math.Min(1000.0, h.ReleaseAgeMs + dtMs);
                }

                h.Touched = false;
                h.HasPending = false;
                h.OutlierCount = 0;
                h.LastDelta = 0;
                h.LastRaw = StockSlider.CenterX;

                if (h.Dir != 0)
                {
                    h.PulseAgeMs += dtMs;
                    if (h.PulseAgeMs < minPulseMs)
                        return h.Dir;
                    h.Dir = 0;
                }
                h.HoldRemMs = 0;
                return 0;
            }

            h.ReleaseAgeMs = 1000.0;

            if (!h.Touched)
            {
                h.Touched = true;
                h.Anchor = raw;
                h.LastRaw = raw;
                h.HasPending = false;
                h.OutlierCount = 0;
                h.LastDelta = 0;

                if (forceDir != 0)
                {
                    h.Dir = forceDir;
                    h.HoldRemMs = holdMs;
                    h.PulseAgeMs = 0;
                    return h.Dir;
                }

                if (h.Dir != 0)
                {
                    h.PulseAgeMs += dtMs;
                    h.HoldRemMs -= dtMs;
                    if (h.HoldRemMs <= 0) h.Dir = 0;
                }
                return h.Dir;
            }

            // Reject a 1-packet impossible wrap/jump across more than half the bar.
            if (Math.Abs(raw - h.LastRaw) > MaxNormalJump)
            {
                if (h.OutlierCount == 0)
                {
                    h.OutlierCount = 1;
                    glitches++;
                    if (h.Dir != 0)
                    {
                        h.PulseAgeMs += dtMs;
                        h.HoldRemMs -= dtMs;
                        if (h.HoldRemMs <= 0) h.Dir = 0;
                    }
                    return h.Dir;
                }
                // Two consecutive packets at the distant position: accept as real new touch position.
                h.OutlierCount = 0;
                h.Anchor = raw;
                h.LastRaw = raw;
                h.HasPending = false;
                h.LastDelta = 0;
                return h.Dir;
            }
            h.OutlierCount = 0;

            int delta = raw - h.Anchor;
            h.LastDelta = delta;

            if (h.Dir == 0)
            {
                if (Math.Abs(delta) >= trig)
                {
                    int newDir = delta > 0 ? 1 : -1;
                    bool edgeLiftoffCandidate =
                        (h.Anchor <= EdgeZoneLow && newDir == 1 && delta >= EdgeLiftoffJump) ||
                        (h.Anchor >= EdgeZoneHigh && newDir == -1 && -delta >= EdgeLiftoffJump);

                    if (edgeLiftoffCandidate)
                    {
                        if (!h.HasPending || h.PendingDir != newDir)
                        {
                            h.HasPending = true;
                            h.PendingRaw = raw;
                            h.PendingDir = newDir;
                        }
                        else if ((raw - h.PendingRaw) * newDir >= PendingConfirmStep)
                        {
                            h.Dir = newDir;
                            h.Anchor = raw;
                            h.HoldRemMs = holdMs;
                            h.PulseAgeMs = 0;
                            h.HasPending = false;
                        }
                    }
                    else
                    {
                        h.Dir = newDir;
                        h.Anchor = raw;
                        h.HoldRemMs = holdMs;
                        h.PulseAgeMs = 0;
                        h.HasPending = false;
                    }
                }
                else if (h.HasPending)
                {
                    h.HasPending = false;
                }
            }
            else
            {
                h.PulseAgeMs += dtMs;
                if (delta * h.Dir > 0)
                {
                    // Continuing motion in the active direction keeps chain slides alive.
                    h.Anchor = raw;
                    h.HoldRemMs = holdMs;
                    h.HasPending = false;
                }
                else if (delta * h.Dir < 0 && Math.Abs(delta) >= rev)
                {
                    int newDir = -h.Dir;
                    // Guard ONLY against PG-SW056 single-step edge liftoff jump straight past pad 2
                    // (e.g. 0 -> 1008 or 240 -> 1008 -> 2048), never blocking normal reversals (0 -> 752, 4080 -> 3824).
                    bool edgeLiftoffBounce =
                        (h.Anchor <= EdgeZoneLow && h.Dir == -1 && raw > EdgeBounceLowTarget) ||
                        (h.Anchor >= EdgeZoneHigh && h.Dir == 1 && raw < EdgeBounceHighTarget);

                    if (edgeLiftoffBounce)
                    {
                        if (!h.HasPending || h.PendingDir != newDir)
                        {
                            h.HasPending = true;
                            h.PendingRaw = raw;
                            h.PendingDir = newDir;
                            h.HoldRemMs -= dtMs;
                            if (h.HoldRemMs <= 0)
                            {
                                h.Dir = 0;
                                h.Anchor = raw;
                                h.HasPending = false;
                            }
                        }
                        else if ((raw - h.PendingRaw) * newDir >= PendingConfirmStep)
                        {
                            h.Dir = newDir;
                            h.Anchor = raw;
                            h.HoldRemMs = holdMs;
                            h.PulseAgeMs = 0;
                            h.HasPending = false;
                        }
                        else
                        {
                            h.HoldRemMs -= dtMs;
                            if (h.HoldRemMs <= 0)
                            {
                                h.Dir = 0;
                                h.Anchor = raw;
                                h.HasPending = false;
                            }
                        }
                    }
                    else
                    {
                        h.Dir = newDir;
                        h.Anchor = raw;
                        h.HoldRemMs = holdMs;
                        h.PulseAgeMs = 0;
                        h.HasPending = false;
                    }
                }
                else if (delta * h.Dir < 0 && Math.Abs(delta) >= 128)
                {
                    // Finger has clearly started moving opposite to the active slide:
                    // drop the stale old direction immediately so it cannot cause a WRONG judgment.
                    h.Dir = 0;
                    h.HoldRemMs = 0;
                    h.HasPending = false;
                }
                else
                {
                    h.HoldRemMs -= dtMs;
                    if (h.HoldRemMs <= 0)
                    {
                        h.Dir = 0;
                        h.Anchor = raw;
                        h.HasPending = false;
                    }
                }
            }

            h.LastRaw = raw;
            return h.Dir;
        }

        static bool IsArcadeNormalLeak(int raw)
        {
            int b = raw >> 4;
            return (b & 0x0F) == 0x0F && b != 0xFF && b != 0xBF;
        }

        static int ArcadeLadderStep(int raw, int centerBand)
        {
            if (Math.Abs(raw - StockSlider.CenterX) <= centerBand) return 0;
            if (raw <= 16) return -3;
            if (raw >= 4064) return 3;
            if (raw < 900) return -2;
            if (raw < StockSlider.CenterX) return -1;
            if (raw <= 3200) return 1;
            return 2;
        }

        static int StepArcade(ref ArcadeHalf h, int raw, double dtMs, MappingOptions o, ref int glitches)
        {
            // PG-SW056 hardware ARCADE mode outputs a 7-level clamped accumulator (-3..+3):
            // 0x00(-3), 0x25(-2), 0x40/0x5A(-1), 0x80(0), 0xA5/0xBF(+1), 0xDA/0xF4(+2), 0xFF(+3),
            // interspersed with 1-2 packet NORMAL-mode 0x_F position leaks.
            // Differentiating ladder steps detects non-lifting L/R reversals immediately (e.g. +3 -> +2),
            // without waiting 150-250ms for the firmware accumulator to cross 2048.
            int trig = Math.Max(120, (int)Math.Round(o.SliderTriggerPct * 2048.0 / 100.0));
            int centerBand = Math.Max(96, Math.Min(240, trig / 2));
            int revConfirm = Math.Max(1, o.SliderGlitchFrames);
            int edgeConfirm = o.SliderGlitchFrames == 0 ? 1 : o.SliderGlitchFrames * 2;
            double holdMs = Math.Max(o.SliderHoldMs, 100.0);
            double bridgeHoldMs = o.SliderCenterBridge ? Math.Min(o.SliderHoldMs, 56.0) : o.SliderMinPulseMs;
            double minPulseMs = o.SliderMinPulseMs;

            h.LastOffset = raw - StockSlider.CenterX;
            bool pegged = (h.Dir == 1 && h.Step == 3) || (h.Dir == -1 && h.Step == -3);

            // Filter PG-SW056 NORMAL-mode 0x_F position leaks without disturbing ladder state.
            if (o.SliderGlitchFrames > 0 && IsArcadeNormalLeak(raw))
            {
                glitches++;
                if (h.Dir != 0)
                {
                    h.PulseAgeMs += dtMs;
                    if (!pegged)
                    {
                        h.HoldRemMs -= dtMs;
                        if (h.HoldRemMs <= 0 && h.PulseAgeMs >= minPulseMs) h.Dir = 0;
                    }
                }
                return h.Dir;
            }

            int s = ArcadeLadderStep(raw, centerBand);

            if (s == h.Step)
            {
                h.CandCount = 0;
                if (h.Dir != 0)
                {
                    h.PulseAgeMs += dtMs;
                    if (pegged)
                    {
                        // Pegged at clamp in active slide direction: keep chain slide alive.
                        h.HoldRemMs = bridgeHoldMs;
                    }
                    else
                    {
                        h.HoldRemMs -= dtMs;
                        if (h.HoldRemMs <= 0 && h.PulseAgeMs >= minPulseMs) h.Dir = 0;
                    }
                }
                return h.Dir;
            }

            // Hardware returned to center (step 0).
            if (s == 0)
            {
                bool liftoff = Math.Abs(h.Step) >= 2;
                h.Step = 0;
                h.CandCount = 0;
                if (h.Dir != 0)
                {
                    h.PulseAgeMs += dtMs;
                    // Liftoff from +-2/+-3 uses short bridge; stepping cleanly through +-1 -> 0 bridges full hold.
                    h.HoldRemMs = liftoff ? Math.Min(h.HoldRemMs, bridgeHoldMs) : Math.Max(h.HoldRemMs, holdMs);
                    if (h.HoldRemMs <= 0 && h.PulseAgeMs >= minPulseMs) h.Dir = 0;
                }
                return h.Dir;
            }

            int moveDir = s > h.Step ? 1 : -1;
            int need = 1;
            if (h.Step == 0 && Math.Abs(s) == 3)
            {
                // Suppress initial touch-down extreme edge spike (0 or 4080 straight from idle).
                need = edgeConfirm;
            }
            else if (h.Dir != 0 && moveDir == -h.Dir)
            {
                // Debounce opposite ladder transitions so 1-2 packet dips never cause false reversal.
                need = revConfirm;
            }
            else if (h.Dir == 0 && Math.Abs(s) == 3)
            {
                // Prevent 1-packet edge wobble (e.g. +2 -> +3 -> +2) when hovering near clamp.
                need = Math.Max(2, revConfirm);
            }

            if (s == h.CandStep) h.CandCount++;
            else { h.CandStep = s; h.CandCount = 1; }

            if (h.CandCount < need)
            {
                if (h.Dir != 0)
                {
                    h.PulseAgeMs += dtMs;
                    if (!pegged)
                    {
                        h.HoldRemMs -= dtMs;
                        if (h.HoldRemMs <= 0 && h.PulseAgeMs >= minPulseMs) h.Dir = 0;
                    }
                }
                return h.Dir;
            }

            // Confirmed ladder step transition: emit immediate direction of step change!
            h.Step = s;
            h.CandCount = 0;
            h.Dir = moveDir;
            h.HoldRemMs = holdMs;
            h.PulseAgeMs = 0;
            return h.Dir;
        }

        static SliderSideState DirectionToState(int dir, bool touched)
        {
            if (dir < 0) return SliderSideState.SlideLeft;
            if (dir > 0) return SliderSideState.SlideRight;
            return touched ? SliderSideState.Touched : SliderSideState.Idle;
        }

        static double ComputeAxisY(int rawY, MappingOptions o)
        {
            double y = (rawY - StockSlider.CenterY) / 2048.0;
            if (o.InvertY) y = -y;
            double mag = Math.Abs(y);
            if (mag <= o.Deadzone) return 0;
            double scale = (mag - o.Deadzone) / (1.0 - o.Deadzone) / mag;
            return Clamp(y * scale, -1.0, 1.0);
        }

        static void ComputeStick(int rawX, int rawY, MappingOptions o, out double x, out double y)
        {
            x = (rawX - StockSlider.CenterX) / 2048.0;
            y = (rawY - StockSlider.CenterY) / 2048.0;
            if (o.InvertY) y = -y;
            double mag = Math.Sqrt(x * x + y * y);
            if (mag <= o.Deadzone) { x = 0; y = 0; return; }
            double scale = (mag - o.Deadzone) / (1.0 - o.Deadzone) / mag;
            x = Clamp(x * scale, -1.0, 1.0);
            y = Clamp(y * scale, -1.0, 1.0);
        }

        static double Clamp(double v, double lo, double hi) => v < lo ? lo : (v > hi ? hi : v);

        static short ToShort(double v)
        {
            double s = v * 32767.0;
            if (s > 32767) s = 32767; else if (s < -32768) s = -32768;
            return (short)Math.Round(s);
        }
    }
}

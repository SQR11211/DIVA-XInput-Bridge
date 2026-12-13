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
using System.Globalization;
using System.IO;
using System.Linq;

namespace XInputBridge
{
    public struct SwitchProState
    {
        public bool Connected;
        public uint Buttons;
        public int LX, LY, RX, RY;
        public bool Held(int bit) => (Buttons & (1u << bit)) != 0;
    }

    public static class ReportParser
    {
        public static bool TryParse(byte[] b, int length, out SwitchProState s)
        {
            s = default;
            if (length != 64 || b == null || b.Length < length || b[0] != 0x30) return false;
            s.LX = b[6] | ((b[7] & 15) << 8);
            s.LY = (b[7] >> 4) | (b[8] << 4);
            s.RX = b[9] | ((b[10] & 15) << 8);
            s.RY = (b[10] >> 4) | (b[11] << 4);
            // A zero-filled payload has no plausible idle axis on this board.
            if ((s.LX | s.LY | s.RX | s.RY) == 0) return false;
            s.Buttons = (uint)(b[3] | b[4] << 8 | b[5] << 16) & 0xff3fff;
            return s.Connected = true;
        }
    }

    public class MappingOptions
    {
        public bool InvertY = false, SwapSticks, SliderToRightStick = true, TriggerFromZLZR = true;
        public double Deadzone = .08;
        public bool Auto = true, Reconnect = true, Tray = true, English, Japanese;
        public int Mode; // operator annotation only
        public int SliderMode; // 0=Stock, 1=EnhancedNormal, 2=EnhancedArcade
        public int SliderTriggerPct = 12; // 5..35
        public int SliderReversalPct = 12; // 6..50
        public int SliderHoldMs = 90; // 20..200
        public int SliderMinPulseMs = 32; // 0..64
        public int SliderGlitchFrames = 3; // 0..5
        public int SliderOutputPct = 100; // 50..100
        public bool SliderCenterBridge = true;

        public void ResetSliderDefaults()
        {
            SliderTriggerPct = 12;
            SliderReversalPct = 12;
            SliderHoldMs = 90;
            SliderMinPulseMs = 32;
            SliderGlitchFrames = 3;
            SliderOutputPct = 100;
            SliderCenterBridge = true;
        }
        internal static readonly string[] FaceLegends = {"X","Y","B","A"};
        public static readonly string[] Keys = "△ □ × ○ ↑ ↓ ← → L R ZL ZR − + L3 R3 Home Capture".Split();
        internal static string PhysicalLabel(int i) =>
            i < FaceLegends.Length ? FaceLegends[i] + "  (" + Keys[i] + ")" : Keys[i];
        public static readonly string[] Targets = "Off A B X Y ↑ ↓ ← → LB RB LT RT Back Start LS RS Guide".Split();
        // PG-SW056 0x30, checked by isolated press and release in both modes (2026-12-12).
        public int[] Bits = {1,0,2,3,17,16,19,18,22,6,23,7,8,9,11,10,12,13};
        public int[] Map = {4,3,1,2,5,6,7,8,9,10,11,12,13,14,15,16,17,0};

        public void Bind(int index, int bit)
        {
            int previous = Array.IndexOf(Bits, bit);
            if (previous >= 0) Bits[previous] = Bits[index];
            Bits[index] = bit;
        }

        public MappingOptions Copy()
        {
            var o = (MappingOptions)MemberwiseClone();
            o.Map = (int[])Map.Clone();
            o.Bits = (int[])Bits.Clone();
            return o;
        }

        static readonly CultureInfo inv = CultureInfo.InvariantCulture;
        public void Save(string path)
        {
            string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllLines(tmp, new[] {
                    "Format=1", "Bits=" + string.Join(",", Bits), "Map=" + string.Join(",", Map),
                    "Deadzone=" + Deadzone.ToString(inv), "InvertY=" + InvertY,
                    "SwapSticks=" + SwapSticks, "SliderToRightStick=" + SliderToRightStick,
                    "TriggerFromZLZR=" + TriggerFromZLZR, "Auto=" + Auto, "Tray=" + Tray,
                    "Reconnect=" + Reconnect, "English=" + English, "Japanese=" + Japanese, "Mode=" + Mode,
                    "SliderMode=" + SliderMode, "SliderTriggerPct=" + SliderTriggerPct,
                    "SliderReversalPct=" + SliderReversalPct, "SliderHoldMs=" + SliderHoldMs,
                    "SliderMinPulseMs=" + SliderMinPulseMs, "SliderGlitchFrames=" + SliderGlitchFrames,
                    "SliderOutputPct=" + SliderOutputPct, "SliderCenterBridge=" + SliderCenterBridge });
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }

        public static MappingOptions Load(string path)
        {
            if (new FileInfo(path).Length > 8192) throw new InvalidDataException("Profile too large");
            var rows = File.ReadAllLines(path).Where(l => l.Trim().Length > 0)
                .Select(l => l.Split('=')).ToDictionary(a => a[0], a => a.Length == 2 ? a[1] : throw new FormatException());
            bool Flag(string key) => rows[key] == "1" || (rows[key] != "0" && bool.Parse(rows[key]));
            int[] Read(string key) => rows[key].Split(',').Select(v => int.Parse(v, inv)).ToArray();
            var o = new MappingOptions {
                InvertY = Flag("InvertY"), SwapSticks = Flag("SwapSticks"),
                TriggerFromZLZR = Flag("TriggerFromZLZR"), SliderToRightStick = Flag("SliderToRightStick"),
                Deadzone = double.Parse(rows["Deadzone"], NumberStyles.AllowDecimalPoint, inv)
            };
            if (!(o.Deadzone >= 0 && o.Deadzone <= .30)) throw new FormatException("Deadzone");
            if (!rows.ContainsKey("Format") && rows.ContainsKey("PositionLayout"))
            {
                if (!Flag("PositionLayout")) Array.Copy(new[] {3,4,2,1}, o.Map, 4);
                return o;
            }
            if (rows["Format"] != "1") throw new FormatException("Format");
            o.Map = Read("Map");
            o.Bits = Read("Bits");
            o.Mode = int.Parse(rows["Mode"], inv);
            if (o.Map.Length != Keys.Length || o.Map.Any(v => v < 0 || v >= Targets.Length)
                || o.Bits.Length != Keys.Length || o.Bits.Distinct().Count() != Keys.Length
                || o.Bits.Any(v => v < 0 || v > 23 || v == 14 || v == 15) || o.Mode < 0 || o.Mode > 2)
                throw new FormatException("Invalid bindings or mode");
            o.Auto = Flag("Auto");
            o.Reconnect = Flag("Reconnect");
            o.Tray = Flag("Tray");
            o.Japanese = rows.ContainsKey("Japanese") && Flag("Japanese");
            o.English = !o.Japanese && Flag("English");
            int OptInt(string key, int fallback, int min, int max)
            {
                if (!rows.ContainsKey(key)) return fallback;
                int v = int.Parse(rows[key], inv);
                if (v < min || v > max) throw new FormatException(key);
                return v;
            }
            o.SliderMode = OptInt("SliderMode", 0, 0, 2);
            o.SliderTriggerPct = OptInt("SliderTriggerPct", 12, 5, 35);
            o.SliderReversalPct = OptInt("SliderReversalPct", 12, 6, 50);
            o.SliderHoldMs = OptInt("SliderHoldMs", 90, 20, 200);
            o.SliderMinPulseMs = OptInt("SliderMinPulseMs", 32, 0, 64);
            o.SliderGlitchFrames = OptInt("SliderGlitchFrames", 3, 0, 5);
            o.SliderOutputPct = OptInt("SliderOutputPct", 100, 50, 100);
            if (rows.ContainsKey("SliderCenterBridge")) o.SliderCenterBridge = Flag("SliderCenterBridge");
            return o;
        }
    }

    public static class Mapper
    {
        static readonly ushort[] Masks = {0,ViGEm.A,ViGEm.B,ViGEm.X,ViGEm.Y,
            ViGEm.DPAD_UP,ViGEm.DPAD_DOWN,ViGEm.DPAD_LEFT,ViGEm.DPAD_RIGHT,
            ViGEm.LEFT_SHOULDER,ViGEm.RIGHT_SHOULDER,0,0,ViGEm.BACK,ViGEm.START,
            ViGEm.LEFT_THUMB,ViGEm.RIGHT_THUMB,ViGEm.GUIDE};

        public static bool Active(XUSB_REPORT r, int t) => t == 11 ? r.bLeftTrigger != 0 :
            t == 12 ? r.bRightTrigger != 0 : (r.wButtons & Masks[t]) != 0;

        public static XUSB_REPORT Map(SwitchProState s, MappingOptions o) => Map(s, o, null, 0);

        public static XUSB_REPORT Map(SwitchProState s, MappingOptions o, EnhancedSlider slider, double dtMs)
        {
            XUSB_REPORT r = default;
            if (!s.Connected)
            {
                slider?.Reset();
                return r;
            }
            for (int i = 0; i < o.Bits.Length; i++)
            {
                if (!s.Held(o.Bits[i])) continue;
                int t = o.Map[i];
                r.wButtons |= Masks[t];
                if (o.TriggerFromZLZR && t == 11) r.bLeftTrigger = 255;
                if (o.TriggerFromZLZR && t == 12) r.bRightTrigger = 255;
            }
            if (slider != null) slider.Apply(s, o, dtMs, ref r);
            else StockSlider.Apply(s, o, ref r);
            return r;
        }
    }
}

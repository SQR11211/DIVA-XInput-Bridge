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
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace XInputBridge
{
    public static class StockSlider
    {
        // PG-SW056 rest values from the guided capture. X and Y have different centres.
        internal const int CenterX = 2048, CenterY = 2032;

        public static void Apply(SwitchProState s, MappingOptions o, ref XUSB_REPORT r)
        {
            double lx, ly, rx, ry;
            Stick(s.LX, s.LY, o, out lx, out ly);
            Stick(s.RX, s.RY, o, out rx, out ry);

            if (o.SwapSticks)
            {
                double tx = lx, ty = ly; lx = rx; ly = ry; rx = tx; ry = ty;
            }

            if (!o.SliderToRightStick)
            {
                // treat slider (right stick) as unavailable; keep right stick centered
                rx = 0; ry = 0;
            }

            r.sThumbLX = ToShort(lx);
            r.sThumbLY = ToShort(ly);
            r.sThumbRX = ToShort(rx);
            r.sThumbRY = ToShort(ry);

        }

        private static void Stick(int rawX, int rawY, MappingOptions o, out double x, out double y)
        {
            x = (rawX - CenterX) / 2048.0;
            y = (rawY - CenterY) / 2048.0;
            if (o.InvertY) y = -y;

            double mag = Math.Sqrt(x * x + y * y);
            if (mag <= o.Deadzone)
            {
                x = 0; y = 0;
            }
            else
            {
                double scale = (mag - o.Deadzone) / (1.0 - o.Deadzone) / mag;
                x *= scale; y *= scale;
            }
            if (x > 1) x = 1; else if (x < -1) x = -1;
            if (y > 1) y = 1; else if (y < -1) y = -1;
        }

        private static short ToShort(double v)
        {
            double s = v * 32767.0;
            if (s > 32767) s = 32767; else if (s < -32768) s = -32768;
            return (short)Math.Round(s);
        }
    }



}

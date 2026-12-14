// Copyright (c) 2026 DIVA XInput Bridge copyright holder.
// SPDX-License-Identifier: GPL-3.0-or-later
//
// This file is part of DIVA XInput Bridge.
// You may redistribute and/or modify this program under the GNU General
// Public License as published by the Free Software Foundation, either
// version 3 of the License, or (at your option) any later version.
// This program comes WITHOUT ANY WARRANTY. See LICENSE or
// <https://www.gnu.org/licenses/> for details.

using System.Diagnostics;

namespace XInputBridge
{
    enum ReportKind { Invalid, Reply, Input }

    // One instance per HID open. Keep this state out of the stateless 0x30 decoder.
    sealed class SessionReports
    {
        int replies, startup, calibration;
        long deadline;
        bool first=true, centered;
        public int Corrected { get; private set; }

        public ReportKind Read(byte[] b,int length,long now,out SwitchProState state)
        {
            state=default;
            bool opening=first;
            first=false;
            if (now>deadline) startup=calibration=0;
            if (length==64 && b!=null && b.Length>=64 && b[0]!=0x30)
            {
                bool usb=b[0]==0x81 && (b[1]==1 || b[1]==2);
                bool mode=b[0]==0x21 && b[13]==0x80 && b[14]==0x30;
                bool read=b[0]==0x21 && b[13]==0x90 && b[14]==0x10 && b[17]==0 && b[18]==0;
                bool factory=read && b[15]==0x3d && b[16]==0x60 && b[19]==0x19;
                bool user=read && b[15]==0x10 && b[16]==0x80 && b[19]==0x18;
                // Replies carry no new player state. A reply flood must not keep a key down.
                if ((usb || mode || factory || user) && replies<3)
                {
                    replies++;
                    calibration=0;
                    if (opening && usb && b[1]==1)
                    {
                        startup=16;
                        deadline=now+Stopwatch.Frequency*15/100;
                    }
                    else if (!mode) startup=0;
                    if (factory && centered)
                    {
                        calibration=3;
                        deadline=now+Stopwatch.Frequency/25;
                    }
                    return ReportKind.Reply;
                }
            }
            if (!ReportParser.TryParse(b,length,out state))
            {
                startup=calibration=0;
                centered=false;
                return ReportKind.Invalid;
            }
            replies=0;
            // PG-SW056 cold replug self-test: contiguous run of both X at 4080 (with idle Y)
            // immediately after 81 01, or at session open with low counter and no buttons pressed.
            bool bothRight=state.LX==4080 && state.RX==4080 &&
                state.LY==StockSlider.CenterY && state.RY==StockSlider.CenterY;
            if (opening && bothRight && state.Buttons==0 && b[1]>=1 && b[1]<=12)
            {
                startup=16;
                deadline=now+Stopwatch.Frequency*15/100;
            }
            if (startup>0 && bothRight && b[1]>=1 && b[1]<=20)
            {
                state.LX=state.RX=StockSlider.CenterX;
                Corrected++;
                startup--;
            }
            else startup=0;
            // B12 cycles independently. Only the immediate run of zero LX after 603D qualifies.
            // The 40 ms limit only expires stale evidence. No frame is held or delayed.
            if (calibration>0 && state.LX==0 && state.LY==StockSlider.CenterY)
            {
                state.LX=StockSlider.CenterX;
                Corrected++;
                calibration--;
            }
            else calibration=0;
            centered=state.LX==StockSlider.CenterX;
            return ReportKind.Input;
        }
    }
}

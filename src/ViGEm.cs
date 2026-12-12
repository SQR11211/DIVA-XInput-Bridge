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
    #region ViGEm interop

    [StructLayout(LayoutKind.Sequential)]
    public struct XUSB_REPORT
    {
        public ushort wButtons;
        public byte bLeftTrigger;
        public byte bRightTrigger;
        public short sThumbLX;
        public short sThumbLY;
        public short sThumbRX;
        public short sThumbRY;
    }

    public static class ViGEm
    {
        public const ushort DPAD_UP = 0x0001;
        public const ushort DPAD_DOWN = 0x0002;
        public const ushort DPAD_LEFT = 0x0004;
        public const ushort DPAD_RIGHT = 0x0008;
        public const ushort START = 0x0010;
        public const ushort BACK = 0x0020;
        public const ushort LEFT_THUMB = 0x0040;
        public const ushort RIGHT_THUMB = 0x0080;
        public const ushort LEFT_SHOULDER = 0x0100;
        public const ushort RIGHT_SHOULDER = 0x0200;
        public const ushort GUIDE = 0x0400;
        public const ushort A = 0x1000;
        public const ushort B = 0x2000;
        public const ushort X = 0x4000;
        public const ushort Y = 0x8000;

        [DllImport("ViGEmClient.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr vigem_alloc();
        [DllImport("ViGEmClient.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern void vigem_free(IntPtr client);
        [DllImport("ViGEmClient.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int vigem_connect(IntPtr client);
        [DllImport("ViGEmClient.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern void vigem_disconnect(IntPtr client);
        [DllImport("ViGEmClient.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr vigem_target_x360_alloc();
        [DllImport("ViGEmClient.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern void vigem_target_free(IntPtr target);
        [DllImport("ViGEmClient.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int vigem_target_add(IntPtr client, IntPtr target);
        [DllImport("ViGEmClient.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int vigem_target_remove(IntPtr client, IntPtr target);
        [DllImport("ViGEmClient.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int vigem_target_x360_update(IntPtr client, IntPtr target, XUSB_REPORT report);

        public const int ERROR_NONE = 0x20000000;

        internal sealed class Pad : IOutput
        {
            IntPtr client, target;
            bool bus, attached;

            static void Check(int result, string operation)
            {
                if (result != ERROR_NONE) throw new IOException(operation + " 0x" + result.ToString("X8"));
            }

            public void Open()
            {
                if (client != IntPtr.Zero) throw new InvalidOperationException("Already open");
                if (!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ViGEmClient.dll")))
                    throw new FileNotFoundException("ViGEmClient.dll (x64)");
                client = vigem_alloc();
                if (client == IntPtr.Zero) throw new IOException("vigem_alloc");
                Check(vigem_connect(client), "ViGEmBus connect");
                bus = true;
                target = vigem_target_x360_alloc();
                if (target == IntPtr.Zero) throw new IOException("vigem_target_x360_alloc");
                Check(vigem_target_add(client, target), "ViGEmBus add");
                attached = true;
                Send(default);
            }

            public void Send(XUSB_REPORT r)
            {
                if (!attached) throw new InvalidOperationException("No XInput target");
                Check(vigem_target_x360_update(client, target, r), "ViGEmBus update");
            }

            public void Dispose()
            {
                try
                {
                    if (attached)
                    {
                        attached = false;
                        Check(vigem_target_remove(client, target), "ViGEmBus remove");
                    }
                }
                finally
                {
                    if (target != IntPtr.Zero) vigem_target_free(target);
                    target = IntPtr.Zero;
                    if (bus) vigem_disconnect(client);
                    bus = false;
                    if (client != IntPtr.Zero) vigem_free(client);
                    client = IntPtr.Zero;
                }
            }
        }
    }
    #endregion
    interface IOutput : IDisposable
    {
        void Open();
        void Send(XUSB_REPORT r);
    }
}

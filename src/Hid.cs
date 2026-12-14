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
    #region HID interop / enumeration

    [StructLayout(LayoutKind.Sequential)]
    public struct SP_DEVICE_INTERFACE_DATA
    {
        public int cbSize;
        public Guid InterfaceClassGuid;
        public int Flags;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct HIDD_ATTRIBUTES
    {
        public int Size;
        public ushort VendorID;
        public ushort ProductID;
        public ushort VersionNumber;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct HIDP_CAPS
    {
        public ushort Usage;
        public ushort UsagePage;
        public ushort InputReportByteLength;
        public ushort OutputReportByteLength;
        public ushort FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
        public ushort[] Reserved;
        public ushort NumberLinkCollectionNodes;
        public ushort NumberInputButtonCaps;
        public ushort NumberInputValueCaps;
        public ushort NumberInputDataIndices;
        public ushort NumberOutputButtonCaps;
        public ushort NumberOutputValueCaps;
        public ushort NumberOutputDataIndices;
        public ushort NumberFeatureButtonCaps;
        public ushort NumberFeatureValueCaps;
        public ushort NumberFeatureDataIndices;
    }

    public class HidDeviceInfo
    {
        public string Path = "";
        public string Product = "";
        public ushort Vid;
        public ushort Pid;
        public ushort Version;
        public ushort UsagePage;
        public ushort Usage;
        public ushort InputLength;
        public ushort OutputLength;
        public string Display
        {
            get
            {
                return string.Format("{0} ({1:X4}:{2:X4})", string.IsNullOrEmpty(Product) ? "HID" : Product, Vid, Pid);
            }
        }
    }

    public static class HidNative
    {
        public const uint GENERIC_READ = 0x80000000;
        public const uint GENERIC_WRITE = 0x40000000;
        public const uint FILE_SHARE_READ = 1;
        public const uint FILE_SHARE_WRITE = 2;
        public const uint OPEN_EXISTING = 3;
        public const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        public const int ERROR_IO_PENDING = 997;

        [DllImport("hid.dll")] public static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] public static extern bool HidD_GetAttributes(IntPtr h, ref HIDD_ATTRIBUTES a);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)] public static extern bool HidD_GetProductString(IntPtr h, StringBuilder b, int len);
        [DllImport("hid.dll")] public static extern bool HidD_GetPreparsedData(IntPtr h, out IntPtr p);
        [DllImport("hid.dll")] public static extern bool HidD_FreePreparsedData(IntPtr p);
        [DllImport("hid.dll")] public static extern int HidP_GetCaps(IntPtr p, ref HIDP_CAPS caps);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_SetNumInputBuffers(IntPtr h, uint count);

        [DllImport("setupapi.dll", SetLastError=true, CharSet = CharSet.Unicode)]
        public static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr hwnd, int flags);
        [DllImport("setupapi.dll", SetLastError=true)]
        public static extern bool SetupDiEnumDeviceInterfaces(IntPtr h, IntPtr di, ref Guid g, int idx, ref SP_DEVICE_INTERFACE_DATA d);
        [DllImport("setupapi.dll", SetLastError=true, CharSet = CharSet.Unicode)]
        public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr h, ref SP_DEVICE_INTERFACE_DATA d, IntPtr detail, int size, out int needed, IntPtr info);
        [DllImport("setupapi.dll", SetLastError=true)]
        public static extern bool SetupDiDestroyDeviceInfoList(IntPtr h);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ReadFile(IntPtr h, IntPtr buf, int n, out int read, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool WriteFile(IntPtr h, IntPtr buf, int n, out int written, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CancelIoEx(IntPtr h, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetOverlappedResult(IntPtr h, IntPtr ov, out int transferred, bool wait);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);


        public static IntPtr OverlappedNew(IntPtr ev)
        {
            IntPtr p = Marshal.AllocHGlobal(32);
            for (int i = 0; i < 32; i++) Marshal.WriteByte(p, i, 0);
            Marshal.WriteIntPtr(p, 24, ev);
            return p;
        }

        public static void OverlappedFree(IntPtr p)
        {
            if (p != IntPtr.Zero) Marshal.FreeHGlobal(p);
        }
    }

    public static class HidEnumerator
    {
        public static List<HidDeviceInfo> Enumerate()
        {
            var list = new List<HidDeviceInfo>();
            Guid g;
            HidNative.HidD_GetHidGuid(out g);
            IntPtr set = HidNative.SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);
            if (set == new IntPtr(-1)) throw new System.ComponentModel.Win32Exception();
            try
            {
                var did = new SP_DEVICE_INTERFACE_DATA();
                did.cbSize = Marshal.SizeOf(did);
                for (int i = 0; ; i++)
                {
                    if (!HidNative.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref did))
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error == 259) break;
                        throw new System.ComponentModel.Win32Exception(error);
                    }
                    int need;
                    HidNative.SetupDiGetDeviceInterfaceDetail(set, ref did, IntPtr.Zero, 0, out need, IntPtr.Zero);
                    if (need <= 0) continue;
                    IntPtr buf = Marshal.AllocHGlobal(need);
                    string path;
                    try
                    {
                        Marshal.WriteInt32(buf, 8);
                        if (!HidNative.SetupDiGetDeviceInterfaceDetail(set, ref did, buf, need, out need, IntPtr.Zero)) continue;
                        path = Marshal.PtrToStringUni(IntPtr.Add(buf, 4));
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                    if (string.IsNullOrEmpty(path) || path.IndexOf("vid_057e&pid_2009", StringComparison.OrdinalIgnoreCase) < 0) continue;

                    IntPtr h = HidNative.CreateFileW(path, 0, HidNative.FILE_SHARE_READ | HidNative.FILE_SHARE_WRITE, IntPtr.Zero, HidNative.OPEN_EXISTING, 0, IntPtr.Zero);
                    if (h == new IntPtr(-1)) continue;
                    try
                    {
                        var dev = new HidDeviceInfo();
                        dev.Path = path;
                        var a = new HIDD_ATTRIBUTES(); a.Size = Marshal.SizeOf(a);
                        if (HidNative.HidD_GetAttributes(h, ref a))
                        {
                            dev.Vid = a.VendorID; dev.Pid = a.ProductID; dev.Version = a.VersionNumber;
                        }
                        var sb = new StringBuilder(512);
                        if (HidNative.HidD_GetProductString(h, sb, 1024)) dev.Product = sb.ToString().Trim();
                        IntPtr pp;
                        if (HidNative.HidD_GetPreparsedData(h, out pp))
                        {
                            try {
                            var caps = new HIDP_CAPS();
                            caps.Reserved = new ushort[17];
                            if (HidNative.HidP_GetCaps(pp, ref caps) < 0) continue;
                            dev.UsagePage = caps.UsagePage;
                            dev.Usage = caps.Usage;
                            dev.InputLength = caps.InputReportByteLength;
                            dev.OutputLength = caps.OutputReportByteLength;
                            } finally { HidNative.HidD_FreePreparsedData(pp); }
                        }
                        if (Matches(dev)) list.Add(dev);
                    }
                    finally { HidNative.CloseHandle(h); }
                }
            }
            finally { HidNative.SetupDiDestroyDeviceInfoList(set); }
            return list;
        }

        public static bool Matches(HidDeviceInfo d) =>
            d.Vid == 0x057e && d.Pid == 0x2009 && d.UsagePage == 1 &&
            d.Usage == 4 && d.InputLength == 64 && d.OutputLength == 64;
    }
    #endregion

    interface IInput : IDisposable
    {
        int Read(byte[] report);
    }

    sealed class HidTransport : IInput
    {
        readonly ManualResetEvent done = new ManualResetEvent(false);
        readonly WaitHandle stop;
        readonly IntPtr[] events;
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern int WaitForMultipleObjects(int count, IntPtr[] handles, bool all, int timeout);
        IntPtr handle, ov, buffer;
        public static IInput Find(WaitHandle stop)
        {
            var devices = HidEnumerator.Enumerate();
            if (devices.Count > 1) throw new IOException("Multiple 057E:2009 devices. Connect just one.");
            return devices.Count == 0 ? null : new HidTransport(devices[0], stop);
        }

        HidTransport(HidDeviceInfo device, WaitHandle stop)
        {
            this.stop = stop;
            // The worker owns done and Bridge keeps stop alive until the worker exits.
            events = new[] { stop.SafeWaitHandle.DangerousGetHandle(), done.SafeWaitHandle.DangerousGetHandle() };
            try
            {
                handle = Open(device, HidNative.GENERIC_READ | HidNative.GENERIC_WRITE);
                bool writable = handle != new IntPtr(-1);
                if (!writable) handle = Open(device, HidNative.GENERIC_READ);
                if (handle == new IntPtr(-1)) throw new System.ComponentModel.Win32Exception();
                HidNative.HidD_SetNumInputBuffers(handle, 64);
                buffer = Marshal.AllocHGlobal(64);
                ov = HidNative.OverlappedNew(done.SafeWaitHandle.DangerousGetHandle());
                // Preserve the supplied board's startup sequence, once per open.
                if (writable)
                {
                    var bytes = new byte[64];
                    bytes[0] = 0x80;
                    bytes[1] = 1;
                    Write(bytes);
                    Array.Clear(bytes, 0, 64);
                    bytes[0] = 1;
                    bytes[9] = 3;
                    bytes[10] = 0x30;
                    Write(bytes);
                }
            }
            catch { Dispose(); throw; }
        }

        static IntPtr Open(HidDeviceInfo d, uint access) =>
            HidNative.CreateFileW(d.Path, access, 3, IntPtr.Zero, HidNative.OPEN_EXISTING,
                HidNative.FILE_FLAG_OVERLAPPED, IntPtr.Zero);

        void Write(byte[] data)
        {
            Marshal.Copy(data, 0, buffer, 64);
            if (Transfer(true) != 64) throw new IOException("Short HID handshake");
        }

        public int Read(byte[] report)
        {
            int n = Transfer(false);
            if (n < 0 || n > 64) throw new IOException("HID length " + n);
            if (n > 0) Marshal.Copy(buffer, report, 0, n);
            return n;
        }

        int Transfer(bool write)
        {
            if (stop.WaitOne(0)) throw new OperationCanceledException();
            done.Reset();
            Marshal.WriteInt64(ov, 0, 0);
            Marshal.WriteInt64(ov, 8, 0);
            int count = 0;
            bool ok = write ? HidNative.WriteFile(handle, buffer, 64, out count, ov)
                            : HidNative.ReadFile(handle, buffer, 64, out count, ov);
            if (ok) return count;
            int error = Marshal.GetLastWin32Error();
            if (error != HidNative.ERROR_IO_PENDING) throw new System.ComponentModel.Win32Exception(error);
            int signal = -1;
            bool completedOnCancel = false;
            try
            {
                signal = WaitForMultipleObjects(2, events, false, write ? 300 : 150);
                if (signal < 0) throw new System.ComponentModel.Win32Exception();
            }
            finally
            {
                // Cancel requests completion. The kernel still owns ov and buffer until drained.
                if (signal != 1)
                {
                    bool cancelled = HidNative.CancelIoEx(handle, ov);
                    int code = Marshal.GetLastWin32Error();
                    bool completed = HidNative.GetOverlappedResult(handle, ov, out count, true);
                    int result = Marshal.GetLastWin32Error();
                    completedOnCancel = completed;
                    if (!cancelled && code != 1168) throw new System.ComponentModel.Win32Exception(code);
                    if (!completed && result != 995) throw new System.ComponentModel.Win32Exception(result);
                }
            }
            if (signal == 0) throw new OperationCanceledException();
            if (signal != 1)
            {
                if (write) throw new TimeoutException("HID handshake timeout");
                if (completedOnCancel && count > 0) return count;
                // Windows 11 overlays (e.g. Xbox Game Bar triggered by Home/Guide) temporarily pause HID
                // report delivery to background processes while the USB device remains attached.
                var attr = new HIDD_ATTRIBUTES { Size = Marshal.SizeOf(typeof(HIDD_ATTRIBUTES)) };
                if (!HidNative.HidD_GetAttributes(handle, ref attr) || attr.VendorID != 0x057E || attr.ProductID != 0x2009)
                    throw new System.ComponentModel.Win32Exception(1167);
                return 0;
            }
            if (!HidNative.GetOverlappedResult(handle, ov, out count, false))
                throw new System.ComponentModel.Win32Exception();
            return count;
        }

        public void Dispose()
        {
            if (handle != IntPtr.Zero && handle != new IntPtr(-1)) HidNative.CloseHandle(handle);
            handle = IntPtr.Zero;
            HidNative.OverlappedFree(ov);
            ov = IntPtr.Zero;
            if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
            buffer = IntPtr.Zero;
            done.Dispose();
        }
    }
}

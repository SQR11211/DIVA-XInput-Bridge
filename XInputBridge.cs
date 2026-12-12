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
        private static readonly object _sync = new object();

        public static IntPtr Client = IntPtr.Zero;
        public static IntPtr Target = IntPtr.Zero;
        public static bool Connected = false;
        public static string LastError = "";

        public static bool Connect()
        {
            lock (_sync)
            {
            if (Connected) return true;
            try
            {
                if (Client == IntPtr.Zero)
                {
                    Client = vigem_alloc();
                    if (Client == IntPtr.Zero) { LastError = "vigem_alloc 失敗"; return false; }
                }
                int r = vigem_connect(Client);
                if (r != ERROR_NONE)
                {
                    LastError = string.Format("ViGEmBus 連線失敗 (0x{0:X8})，可能未安裝驅動", r);
                    vigem_free(Client); Client = IntPtr.Zero;
                    return false;
                }
                if (Target == IntPtr.Zero)
                {
                    Target = vigem_target_x360_alloc();
                    if (Target == IntPtr.Zero) { LastError = "建立虛擬 Xbox 360 手把失敗"; return false; }
                }
                r = vigem_target_add(Client, Target);
                if (r != ERROR_NONE)
                {
                    LastError = string.Format("虛擬手把掛載失敗 (0x{0:X8})", r);
                    return false;
                }
                Connected = true; LastError = "";
                return true;
            }
            catch (DllNotFoundException)
            {
                LastError = "找不到 ViGEmClient.dll";
                return false;
            }
            catch (BadImageFormatException)
            {
                LastError = "ViGEmClient.dll 位元數不符（本程式為 x64）";
                return false;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return false;
            }
            }
        }

        public static void Disconnect()
        {
            lock (_sync)
            {
            if (!Connected) return;
            try
            {
                if (Client != IntPtr.Zero && Target != IntPtr.Zero) vigem_target_remove(Client, Target);
            }
            catch { }
            try
            {
                if (Target != IntPtr.Zero) { vigem_target_free(Target); Target = IntPtr.Zero; }
                if (Client != IntPtr.Zero) { vigem_disconnect(Client); vigem_free(Client); Client = IntPtr.Zero; }
            }
            catch { }
            Connected = false;
            }
        }

        public static int LastUpdateResult = 0;

        public static void Update(XUSB_REPORT report)
        {
            lock (_sync)
            {
                if (!Connected) return;
                try { LastUpdateResult = vigem_target_x360_update(Client, Target, report); }
                catch (Exception ex) { LastUpdateResult = -1; LastError = ex.Message; }
            }
        }
    }

    #endregion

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
        public string Manufacturer = "";
        public string Serial = "";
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
        public const uint WAIT_OBJECT_0 = 0;
        public const uint WAIT_TIMEOUT = 258;

        [DllImport("hid.dll")] public static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] public static extern bool HidD_GetAttributes(IntPtr h, ref HIDD_ATTRIBUTES a);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)] public static extern bool HidD_GetProductString(IntPtr h, StringBuilder b, int len);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)] public static extern bool HidD_GetManufacturerString(IntPtr h, StringBuilder b, int len);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)] public static extern bool HidD_GetSerialNumberString(IntPtr h, StringBuilder b, int len);
        [DllImport("hid.dll")] public static extern bool HidD_GetPreparsedData(IntPtr h, out IntPtr p);
        [DllImport("hid.dll")] public static extern bool HidD_FreePreparsedData(IntPtr p);
        [DllImport("hid.dll")] public static extern int HidP_GetCaps(IntPtr p, ref HIDP_CAPS caps);
        [DllImport("hid.dll")] public static extern bool HidD_SetNumInputBuffers(IntPtr h, int n);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr hwnd, int flags);
        [DllImport("setupapi.dll")]
        public static extern bool SetupDiEnumDeviceInterfaces(IntPtr h, IntPtr di, ref Guid g, int idx, ref SP_DEVICE_INTERFACE_DATA d);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr h, ref SP_DEVICE_INTERFACE_DATA d, IntPtr detail, int size, out int needed, IntPtr info);
        [DllImport("setupapi.dll")]
        public static extern bool SetupDiDestroyDeviceInfoList(IntPtr h);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ReadFile(IntPtr h, IntPtr buf, int n, out int read, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool WriteFile(IntPtr h, IntPtr buf, int n, out int written, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CancelIo(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetOverlappedResult(IntPtr h, IntPtr ov, out int transferred, bool wait);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr CreateEvent(IntPtr a, bool manual, bool init, IntPtr name);
        [DllImport("kernel32.dll")] public static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll")] public static extern bool ResetEvent(IntPtr h);
        [DllImport("kernel32.dll")] public static extern bool SetEvent(IntPtr h);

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
            if (set == new IntPtr(-1)) return list;
            try
            {
                var did = new SP_DEVICE_INTERFACE_DATA();
                did.cbSize = Marshal.SizeOf(did);
                for (int i = 0; HidNative.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref did); i++)
                {
                    int need;
                    HidNative.SetupDiGetDeviceInterfaceDetail(set, ref did, IntPtr.Zero, 0, out need, IntPtr.Zero);
                    if (need <= 0) continue;
                    IntPtr buf = Marshal.AllocHGlobal(need);
                    Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                    bool ok = HidNative.SetupDiGetDeviceInterfaceDetail(set, ref did, buf, need, out need, IntPtr.Zero);
                    string path = ok ? Marshal.PtrToStringUni(IntPtr.Add(buf, 4)) : null;
                    Marshal.FreeHGlobal(buf);
                    if (string.IsNullOrEmpty(path)) continue;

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
                        sb.Clear();
                        if (HidNative.HidD_GetManufacturerString(h, sb, 1024)) dev.Manufacturer = sb.ToString().Trim();
                        sb.Clear();
                        if (HidNative.HidD_GetSerialNumberString(h, sb, 1024)) dev.Serial = sb.ToString().Trim();
                        IntPtr pp;
                        if (HidNative.HidD_GetPreparsedData(h, out pp))
                        {
                            var caps = new HIDP_CAPS();
                            caps.Reserved = new ushort[17];
                            HidNative.HidP_GetCaps(pp, ref caps);
                            dev.UsagePage = caps.UsagePage;
                            dev.Usage = caps.Usage;
                            dev.InputLength = caps.InputReportByteLength;
                            dev.OutputLength = caps.OutputReportByteLength;
                            HidNative.HidD_FreePreparsedData(pp);
                        }
                        list.Add(dev);
                    }
                    finally { HidNative.CloseHandle(h); }
                }
            }
            finally { HidNative.SetupDiDestroyDeviceInfoList(set); }
            return list;
        }

        public static HidDeviceInfo FindSwitchPro()
        {
            List<HidDeviceInfo> all = Enumerate();
            foreach (HidDeviceInfo d in all)
            {
                if (d.Vid == 0x057E && (d.Pid == 0x2009 || d.Pid == 0x2007) && d.UsagePage == 1 && d.Usage == 4)
                    return d;
            }
            foreach (HidDeviceInfo d in all)
            {
                if (d.Vid == 0x057E && d.UsagePage == 1 && d.Usage == 4)
                    return d;
            }
            return null;
        }
    }

    #endregion

    #region Controller state / reader

    public enum SwitchButton
    {
        Y = 0, X = 1, B = 2, A = 3, SR = 4, SL = 5, R = 6, ZR = 7,
        Minus = 8, Plus = 9, RStick = 10, LStick = 11, Home = 12, Capture = 13,
        Down = 16, Up = 17, Right = 18, Left = 19, SR2 = 20, SL2 = 21, L = 22, ZL = 23
    }

    public class SwitchProState
    {
        public bool Connected;
        public uint Buttons;
        public int LX, LY, RX, RY;
        public int Battery;
        public string RawHex = "";
        public double Rate;
        public DateTime LastReport = DateTime.MinValue;
        public string DeviceName = "";
        public string DeviceId = "";

        public bool Has(SwitchButton b)
        {
            return (Buttons & (1u << (int)b)) != 0;
        }

        public SwitchProState Clone()
        {
            return (SwitchProState)MemberwiseClone();
        }
    }

    public class SwitchProReader
    {
        private Thread _thread;
        private volatile bool _running;
        private readonly object _lock = new object();
        private SwitchProState _state = new SwitchProState();
        private IntPtr _handle = IntPtr.Zero;
        private string _status = "未啟動";
        private int _reportCount;
        private DateTime _rateStart = DateTime.Now;
        private bool _handshakeSent;
        private readonly string _preferredPath;
        private readonly IntPtr _readBuf;
        private readonly IntPtr _writeBuf;

        public SwitchProReader(string preferredPath)
        {
            _preferredPath = preferredPath;
            // Unmanaged buffers are required for overlapped I/O: the I/O manager writes
            // into them after ReadFile returns ERROR_IO_PENDING, so a managed (movable)
            // array would be unsafe.
            _readBuf = Marshal.AllocHGlobal(64);
            _writeBuf = Marshal.AllocHGlobal(64);
        }

        public SwitchProState Snapshot()
        {
            lock (_lock) { return _state.Clone(); }
        }

        public string Status
        {
            get { lock (_lock) { return _status; } }
        }

        public void Start()
        {
            if (_running) return;
            _running = true;
            _thread = new Thread(Loop);
            _thread.IsBackground = true;
            _thread.Name = "SwitchProReader";
            _thread.Start();
        }

        public void Stop()
        {
            _running = false;
            try
            {
                IntPtr h;
                lock (_lock) { h = _handle; }
                if (h != IntPtr.Zero) HidNative.CancelIo(h);
            }
            catch { }
            if (_thread != null)
            {
                try { _thread.Join(1500); } catch { }
                _thread = null;
            }
        }

        private void SetStatus(string s)
        {
            lock (_lock) { _status = s; }
        }

        private void Loop()
        {
            while (_running)
            {
                try { LoopCore(); }
                catch (Exception ex)
                {
                    SetStatus("讀取執行緒例外：" + ex.GetType().Name + ": " + ex.Message);
                    Thread.Sleep(1000);
                }
            }
        }

        private void LoopCore()
        {
            while (_running)
            {
                HidDeviceInfo dev = null;
                if (!string.IsNullOrEmpty(_preferredPath))
                {
                    List<HidDeviceInfo> all = HidEnumerator.Enumerate();
                    foreach (HidDeviceInfo d in all)
                    {
                        if (string.Equals(d.Path, _preferredPath, StringComparison.OrdinalIgnoreCase)) { dev = d; break; }
                    }
                }
                if (dev == null) dev = HidEnumerator.FindSwitchPro();
                if (dev == null)
                {
                    SetStatus("找不到控制器（請確認已插線且不在更新模式）");
                    lock (_lock) { _state.Connected = false; }
                    Thread.Sleep(1000);
                    continue;
                }

                IntPtr h = HidNative.CreateFileW(dev.Path,
                    HidNative.GENERIC_READ | HidNative.GENERIC_WRITE,
                    HidNative.FILE_SHARE_READ | HidNative.FILE_SHARE_WRITE,
                    IntPtr.Zero, HidNative.OPEN_EXISTING, HidNative.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
                if (h == new IntPtr(-1))
                {
                    h = HidNative.CreateFileW(dev.Path,
                        HidNative.GENERIC_READ,
                        HidNative.FILE_SHARE_READ | HidNative.FILE_SHARE_WRITE,
                        IntPtr.Zero, HidNative.OPEN_EXISTING, HidNative.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
                }
                if (h == new IntPtr(-1))
                {
                    SetStatus("無法開啟控制器（可能被其他程式獨占）");
                    Thread.Sleep(800);
                    continue;
                }

                lock (_lock)
                {
                    _handle = h;
                    _state.Connected = true;
                    _state.DeviceName = dev.Product;
                    _state.DeviceId = string.Format("{0:X4}:{1:X4}", dev.Vid, dev.Pid);
                }
                SetStatus("已連線：" + dev.Display);
                HidNative.HidD_SetNumInputBuffers(h, 64);
                _handshakeSent = false;
                _rateStart = DateTime.Now;
                _reportCount = 0;

                try
                {
                    ReadLoop(h);
                }
                catch (Exception ex)
                {
                    SetStatus("讀取錯誤：" + ex.Message);
                }
                finally
                {
                    lock (_lock) { _handle = IntPtr.Zero; _state.Connected = false; }
                    HidNative.CloseHandle(h);
                }
                SetStatus("控制器已斷線，等待重連…");
                Thread.Sleep(700);
            }
        }

        private void ReadLoop(IntPtr h)
        {
            IntPtr ev = HidNative.CreateEvent(IntPtr.Zero, true, false, IntPtr.Zero);
            IntPtr ov = HidNative.OverlappedNew(ev);
            byte[] buf = new byte[64];
            byte[] outBuf = new byte[64];
            DateTime lastHandshake = DateTime.MinValue;

            try
            {
                while (_running)
                {
                    if (!_handshakeSent || (DateTime.Now - lastHandshake).TotalSeconds > 5)
                    {
                        TryHandshake(h, ev, ov, outBuf);
                        lastHandshake = DateTime.Now;
                        _handshakeSent = true;
                    }

                    HidNative.ResetEvent(ev);
                    int read;
                    bool ok = HidNative.ReadFile(h, _readBuf, 64, out read, ov);
                    if (!ok)
                    {
                        int err = Marshal.GetLastWin32Error();
                        if (err == HidNative.ERROR_IO_PENDING)
                        {
                            uint w = HidNative.WaitForSingleObject(ev, 250);
                            if (w == HidNative.WAIT_TIMEOUT)
                            {
                                HidNative.CancelIo(h);
                                continue;
                            }
                            if (!HidNative.GetOverlappedResult(h, ov, out read, false)) break;
                        }
                        else break;
                    }
                    if (read <= 0) continue;
                    Marshal.Copy(_readBuf, buf, 0, Math.Min(read, 64));
                    if (buf[0] == 0x30) HandleFullReport(buf, read);
                    else if (buf[0] == 0x3F) HandleSimpleReport(buf, read);
                }
            }
            finally
            {
                HidNative.CloseHandle(ev);
                HidNative.OverlappedFree(ov);
            }
        }

        private void TryHandshake(IntPtr h, IntPtr ev, IntPtr ov, byte[] outBuf)
        {
            try
            {
                // USB handshake: output report 0x80 with 0x01
                Array.Clear(outBuf, 0, outBuf.Length);
                outBuf[0] = 0x80; outBuf[1] = 0x01;
                WriteOverlapped(h, ev, ov, outBuf, 64);

                // Set input report mode to 0x30 (full reports)
                Array.Clear(outBuf, 0, outBuf.Length);
                outBuf[0] = 0x01;      // rumble/subcommand report
                outBuf[9] = 0x03;      // subcommand: set input report mode
                outBuf[10] = 0x30;
                WriteOverlapped(h, ev, ov, outBuf, 64);
            }
            catch { }
        }

        private void WriteOverlapped(IntPtr h, IntPtr ev, IntPtr ov, byte[] data, int len)
        {
            HidNative.ResetEvent(ev);
            int written;
            Marshal.Copy(data, 0, _writeBuf, Math.Min(len, 64));
            bool ok = HidNative.WriteFile(h, _writeBuf, len, out written, ov);
            if (!ok && Marshal.GetLastWin32Error() == HidNative.ERROR_IO_PENDING)
                HidNative.WaitForSingleObject(ev, 300);
        }

        private void HandleFullReport(byte[] b, int len)
        {
            uint buttons = (uint)(b[3] | (b[4] << 8) | (b[5] << 16));
            int lx = b[6] | ((b[7] & 0x0F) << 8);
            int ly = (b[7] >> 4) | (b[8] << 4);
            int rx = b[9] | ((b[10] & 0x0F) << 8);
            int ry = (b[10] >> 4) | (b[11] << 4);
            int battery = (b[2] >> 4) & 0x0F;
            string hex = BitConverter.ToString(b, 0, Math.Min(24, len));

            _reportCount++;
            double rate;
            lock (_lock)
            {
                TimeSpan span = DateTime.Now - _rateStart;
                rate = span.TotalSeconds > 0.5 ? _reportCount / span.TotalSeconds : _state.Rate;
                if (span.TotalSeconds > 2.0) { _rateStart = DateTime.Now; _reportCount = 0; }
                _state.Buttons = buttons;
                _state.LX = lx; _state.LY = ly;
                _state.RX = rx; _state.RY = ry;
                _state.Battery = battery;
                _state.RawHex = hex;
                _state.Rate = rate;
                _state.LastReport = DateTime.Now;
                _state.Connected = true;
            }
        }

        private void HandleSimpleReport(byte[] b, int len)
        {
            // 0x3F: buttons + hat only, no analog. Keep buttons updated.
            uint buttons = 0;
            if (len > 2)
            {
                int hat = b[2] & 0x0F;
                if (hat == 0) buttons |= (1u << (int)SwitchButton.Up);
                else if (hat == 1) { buttons |= (1u << (int)SwitchButton.Up); buttons |= (1u << (int)SwitchButton.Right); }
                else if (hat == 2) buttons |= (1u << (int)SwitchButton.Right);
                else if (hat == 3) { buttons |= (1u << (int)SwitchButton.Right); buttons |= (1u << (int)SwitchButton.Down); }
                else if (hat == 4) buttons |= (1u << (int)SwitchButton.Down);
                else if (hat == 5) { buttons |= (1u << (int)SwitchButton.Down); buttons |= (1u << (int)SwitchButton.Left); }
                else if (hat == 6) buttons |= (1u << (int)SwitchButton.Left);
                else if (hat == 7) { buttons |= (1u << (int)SwitchButton.Left); buttons |= (1u << (int)SwitchButton.Up); }
                if ((b[1] & 0x01) != 0) buttons |= (1u << (int)SwitchButton.B);
                if ((b[1] & 0x02) != 0) buttons |= (1u << (int)SwitchButton.A);
                if ((b[1] & 0x04) != 0) buttons |= (1u << (int)SwitchButton.Y);
                if ((b[1] & 0x08) != 0) buttons |= (1u << (int)SwitchButton.X);
                if ((b[1] & 0x10) != 0) buttons |= (1u << (int)SwitchButton.L);
                if ((b[1] & 0x20) != 0) buttons |= (1u << (int)SwitchButton.R);
                if ((b[1] & 0x40) != 0) buttons |= (1u << (int)SwitchButton.ZL);
                if ((b[1] & 0x80) != 0) buttons |= (1u << (int)SwitchButton.ZR);
                if ((b[2] & 0x10) != 0) buttons |= (1u << (int)SwitchButton.Plus);
                if ((b[2] & 0x20) != 0) buttons |= (1u << (int)SwitchButton.Minus);
                if ((b[2] & 0x40) != 0) buttons |= (1u << (int)SwitchButton.Home);
                if ((b[2] & 0x80) != 0) buttons |= (1u << (int)SwitchButton.Capture);
            }
            lock (_lock)
            {
                _state.Buttons = buttons;
                _state.LastReport = DateTime.Now;
                _state.RawHex = BitConverter.ToString(b, 0, Math.Min(16, len));
            }
        }
    }

    #endregion

    #region Mapping

    public class MappingOptions
    {
        public bool InvertY = true;
        public bool SwapSticks = false;
        public bool SliderToRightStick = true;
        public double Deadzone = 0.08;
        public bool TriggerFromZLZR = true;
        public bool PositionLayout = true;
    }

    public static class Mapper
    {
        public static XUSB_REPORT Map(SwitchProState s, MappingOptions o)
        {
            var r = new XUSB_REPORT();
            uint b = s.Buttons;

            Func<SwitchButton, bool> Has = delegate(SwitchButton sb) { return (b & (1u << (int)sb)) != 0; };

            if (o.PositionLayout)
            {
                // Nintendo face buttons -> Xbox face buttons by physical position
                if (Has(SwitchButton.B)) r.wButtons |= ViGEm.A;
                if (Has(SwitchButton.A)) r.wButtons |= ViGEm.B;
                if (Has(SwitchButton.Y)) r.wButtons |= ViGEm.X;
                if (Has(SwitchButton.X)) r.wButtons |= ViGEm.Y;
            }
            else
            {
                if (Has(SwitchButton.A)) r.wButtons |= ViGEm.A;
                if (Has(SwitchButton.B)) r.wButtons |= ViGEm.B;
                if (Has(SwitchButton.X)) r.wButtons |= ViGEm.X;
                if (Has(SwitchButton.Y)) r.wButtons |= ViGEm.Y;
            }

            if (Has(SwitchButton.Up)) r.wButtons |= ViGEm.DPAD_UP;
            if (Has(SwitchButton.Down)) r.wButtons |= ViGEm.DPAD_DOWN;
            if (Has(SwitchButton.Left)) r.wButtons |= ViGEm.DPAD_LEFT;
            if (Has(SwitchButton.Right)) r.wButtons |= ViGEm.DPAD_RIGHT;

            if (Has(SwitchButton.L)) r.wButtons |= ViGEm.LEFT_SHOULDER;
            if (Has(SwitchButton.R)) r.wButtons |= ViGEm.RIGHT_SHOULDER;
            if (Has(SwitchButton.LStick)) r.wButtons |= ViGEm.LEFT_THUMB;
            if (Has(SwitchButton.RStick)) r.wButtons |= ViGEm.RIGHT_THUMB;
            if (Has(SwitchButton.Plus)) r.wButtons |= ViGEm.START;
            if (Has(SwitchButton.Minus)) r.wButtons |= ViGEm.BACK;
            if (Has(SwitchButton.Home)) r.wButtons |= ViGEm.GUIDE;

            if (o.TriggerFromZLZR)
            {
                r.bLeftTrigger = Has(SwitchButton.ZL) ? (byte)255 : (byte)0;
                r.bRightTrigger = Has(SwitchButton.ZR) ? (byte)255 : (byte)0;
            }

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
            return r;
        }

        private static void Stick(int rawX, int rawY, MappingOptions o, out double x, out double y)
        {
            const double center = 2048.0;
            x = (rawX - center) / center;
            y = (rawY - center) / center;
            if (o.InvertY) y = -y;

            double mag = Math.Sqrt(x * x + y * y);
            if (mag < o.Deadzone)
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

    #endregion

    #region UI

    public class PadView : Control
    {
        private XUSB_REPORT _report;
        private SwitchProState _state;
        private readonly MappingOptions _options;

        public PadView(MappingOptions options)
        {
            _options = options;
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.FromArgb(17, 20, 24);
        }

        public void SetState(XUSB_REPORT report, SwitchProState state)
        {
            _report = report;
            _state = state;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            int w = Width, h = Height;
            if (w < 100 || h < 100) return;

            float cx = w / 2f;
            float cy = h / 2f;
            float scale = Math.Min(w / 900f, h / 520f);
            if (scale <= 0) scale = 1;

            Color body = Color.FromArgb(28, 34, 41);
            Color edge = Color.FromArgb(48, 58, 70);
            Color accent = Color.FromArgb(76, 194, 255);
            Color dim = Color.FromArgb(70, 82, 96);
            Color text = Color.FromArgb(210, 218, 226);

            // controller body
            float bw = 640 * scale, bh = 300 * scale;
            RectangleF bodyRect = new RectangleF(cx - bw / 2, cy - bh / 2 + 20 * scale, bw, bh);
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(bodyRect);
                using (var brush = new SolidBrush(body)) g.FillPath(brush, path);
                using (var pen = new Pen(edge, 2f * scale)) g.DrawPath(pen, path);
            }

            // grips
            using (var brush = new SolidBrush(body))
            using (var pen = new Pen(edge, 2f * scale))
            {
                RectangleF gl = new RectangleF(cx - bw / 2 - 55 * scale, cy + 25 * scale, 190 * scale, 230 * scale);
                RectangleF gr = new RectangleF(cx + bw / 2 - 135 * scale, cy + 25 * scale, 190 * scale, 230 * scale);
                g.FillEllipse(brush, gl); g.DrawEllipse(pen, gl);
                g.FillEllipse(brush, gr); g.DrawEllipse(pen, gr);
            }

            // shoulders / triggers
            DrawShoulder(g, cx - 170 * scale, cy - bh / 2 - 2 * scale, 150 * scale, 34 * scale, "LB", (uint)(_report.wButtons & ViGEm.LEFT_SHOULDER) != 0, accent, body, edge, text);
            DrawShoulder(g, cx + 20 * scale, cy - bh / 2 - 2 * scale, 150 * scale, 34 * scale, "RB", (uint)(_report.wButtons & ViGEm.RIGHT_SHOULDER) != 0, accent, body, edge, text);

            // triggers bars
            DrawTrigger(g, cx - 170 * scale, cy - bh / 2 - 44 * scale, 150 * scale, 18 * scale, _report.bLeftTrigger, "LT", accent, body, edge, text);
            DrawTrigger(g, cx + 20 * scale, cy - bh / 2 - 44 * scale, 150 * scale, 18 * scale, _report.bRightTrigger, "RT", accent, body, edge, text);

            // guide button
            DrawRoundButton(g, cx - 22 * scale, cy - 40 * scale, 44 * scale, 44 * scale, "G", (uint)(_report.wButtons & ViGEm.GUIDE) != 0, Color.FromArgb(120, 210, 150), body, edge, text, scale);

            // start / back
            DrawRoundButton(g, cx - 78 * scale, cy - 18 * scale, 40 * scale, 20 * scale, "BACK", (uint)(_report.wButtons & ViGEm.BACK) != 0, dim, body, edge, text, scale * 0.65f);
            DrawRoundButton(g, cx + 38 * scale, cy - 18 * scale, 40 * scale, 20 * scale, "START", (uint)(_report.wButtons & ViGEm.START) != 0, dim, body, edge, text, scale * 0.65f);

            // left stick
            DrawStick(g, cx - 185 * scale, cy + 10 * scale, 52 * scale, _report.sThumbLX, _report.sThumbLY, "L", (uint)(_report.wButtons & ViGEm.LEFT_THUMB) != 0, accent, body, edge, dim);
            // right stick
            DrawStick(g, cx + 185 * scale, cy + 70 * scale, 52 * scale, _report.sThumbRX, _report.sThumbRY, "R", (uint)(_report.wButtons & ViGEm.RIGHT_THUMB) != 0, accent, body, edge, dim);

            // dpad
            DrawDPad(g, cx - 185 * scale, cy + 100 * scale, 52 * scale, _report.wButtons, accent, body, edge);

            // face buttons
            DrawFace(g, cx + 185 * scale, cy - 35 * scale, 30 * scale, _report.wButtons, body, edge, text, scale);

            // bottom labels
            using (var f = new Font("Consolas", 10f * Math.Max(0.8f, scale), FontStyle.Regular))
            using (var br = new SolidBrush(Color.FromArgb(120, 132, 146)))
            {
                string s = _state != null && _state.Connected
                    ? string.Format("LX {0,4}  LY {1,4}   RX {2,4}  RY {3,4}", _state.LX, _state.LY, _state.RX, _state.RY)
                    : "no controller";
                g.DrawString(s, f, br, cx - 190 * scale, h - 26 * scale);
            }
        }

        private static void DrawShoulder(Graphics g, float x, float y, float w, float h, string label, bool pressed, Color accent, Color body, Color edge, Color text)
        {
            using (var path = RoundRect(new RectangleF(x, y, w, h), 10))
            using (var brush = new SolidBrush(pressed ? accent : body))
            using (var pen = new Pen(edge, 2f))
            {
                g.FillPath(brush, path); g.DrawPath(pen, path);
                using (var f = new Font("Segoe UI", 9f, FontStyle.Bold))
                using (var br = new SolidBrush(pressed ? Color.Black : text))
                {
                    SizeF sz = g.MeasureString(label, f);
                    g.DrawString(label, f, br, x + (w - sz.Width) / 2, y + (h - sz.Height) / 2);
                }
            }
        }

        private static void DrawTrigger(Graphics g, float x, float y, float w, float h, byte value, string label, Color accent, Color body, Color edge, Color text)
        {
            using (var path = RoundRect(new RectangleF(x, y, w, h), 6))
            using (var brush = new SolidBrush(body))
            using (var pen = new Pen(edge, 2f))
            {
                g.FillPath(brush, path); g.DrawPath(pen, path);
            }
            if (value > 0)
            {
                float fill = w * value / 255f;
                using (var path = RoundRect(new RectangleF(x, y, fill, h), 6))
                using (var brush = new SolidBrush(accent))
                    g.FillPath(brush, path);
            }
            using (var f = new Font("Segoe UI", 7.5f, FontStyle.Bold))
            using (var br = new SolidBrush(text))
            {
                SizeF sz = g.MeasureString(label, f);
                g.DrawString(label, f, br, x + (w - sz.Width) / 2, y + (h - sz.Height) / 2);
            }
        }

        private static void DrawRoundButton(Graphics g, float x, float y, float w, float h, string label, bool pressed, Color onColor, Color body, Color edge, Color text, float scale)
        {
            using (var path = RoundRect(new RectangleF(x, y, w, h), Math.Min(w, h) / 2))
            using (var brush = new SolidBrush(pressed ? onColor : body))
            using (var pen = new Pen(edge, 2f))
            {
                g.FillPath(brush, path); g.DrawPath(pen, path);
            }
            using (var f = new Font("Segoe UI", 8f * Math.Max(0.7f, scale), FontStyle.Bold))
            using (var br = new SolidBrush(pressed ? Color.Black : text))
            {
                SizeF sz = g.MeasureString(label, f);
                Font drawFont = f;
                if (sz.Width > w) { drawFont = new Font("Segoe UI", 6f, FontStyle.Bold); sz = g.MeasureString(label, drawFont); }
                g.DrawString(label, f, br, x + (w - sz.Width) / 2, y + (h - sz.Height) / 2);
            }
        }

        private static void DrawStick(Graphics g, float cx, float cy, float radius, short vx, short vy, string label, bool pressed, Color accent, Color body, Color edge, Color dim)
        {
            using (var brush = new SolidBrush(Color.FromArgb(22, 27, 33)))
            using (var pen = new Pen(edge, 2f))
            {
                g.FillEllipse(brush, cx - radius, cy - radius, radius * 2, radius * 2);
                g.DrawEllipse(pen, cx - radius, cy - radius, radius * 2, radius * 2);
            }
            float nx = vx / 32767f, ny = vy / 32767f;
            float dx = cx + nx * radius * 0.62f;
            float dy = cy - ny * radius * 0.62f;
            float kr = radius * 0.55f;
            using (var brush = new SolidBrush(pressed ? accent : Color.FromArgb(52, 63, 76)))
            {
                g.FillEllipse(brush, dx - kr, dy - kr, kr * 2, kr * 2);
            }
            using (var f = new Font("Segoe UI", 7f, FontStyle.Bold))
            using (var br = new SolidBrush(Color.FromArgb(160, 175, 190)))
            {
                g.DrawString(label, f, br, cx - radius, cy + radius + 2);
            }
        }

        private static void DrawDPad(Graphics g, float cx, float cy, float size, ushort buttons, Color accent, Color body, Color edge)
        {
            float half = size / 2f;
            float arm = size * 0.34f;
            DrawDPadArm(g, cx - arm / 2, cy - half, arm, half - arm / 2, (buttons & ViGEm.DPAD_UP) != 0, accent, body, edge);
            DrawDPadArm(g, cx - arm / 2, cy + arm / 2, arm, half - arm / 2, (buttons & ViGEm.DPAD_DOWN) != 0, accent, body, edge);
            DrawDPadArm(g, cx - half, cy - arm / 2, half - arm / 2, arm, (buttons & ViGEm.DPAD_LEFT) != 0, accent, body, edge);
            DrawDPadArm(g, cx + arm / 2, cy - arm / 2, half - arm / 2, arm, (buttons & ViGEm.DPAD_RIGHT) != 0, accent, body, edge);
        }

        private static void DrawDPadArm(Graphics g, float x, float y, float w, float h, bool pressed, Color accent, Color body, Color edge)
        {
            using (var path = RoundRect(new RectangleF(x, y, w, h), 4))
            using (var brush = new SolidBrush(pressed ? accent : body))
            using (var pen = new Pen(edge, 1.5f))
            {
                g.FillPath(brush, path); g.DrawPath(pen, path);
            }
        }

        private static void DrawFace(Graphics g, float cx, float cy, float r, ushort buttons, Color body, Color edge, Color text, float scale)
        {
            Color cyColor = Color.FromArgb(241, 196, 15);
            Color cxColor = Color.FromArgb(52, 152, 219);
            Color cbColor = Color.FromArgb(231, 76, 60);
            Color caColor = Color.FromArgb(46, 204, 113);
            DrawFaceButton(g, cx, cy - r * 1.35f, r, "Y", (buttons & ViGEm.Y) != 0, cyColor, body, edge, text, scale);
            DrawFaceButton(g, cx - r * 1.35f, cy, r, "X", (buttons & ViGEm.X) != 0, cxColor, body, edge, text, scale);
            DrawFaceButton(g, cx + r * 1.35f, cy, r, "B", (buttons & ViGEm.B) != 0, cbColor, body, edge, text, scale);
            DrawFaceButton(g, cx, cy + r * 1.35f, r, "A", (buttons & ViGEm.A) != 0, caColor, body, edge, text, scale);
        }

        private static void DrawFaceButton(Graphics g, float cx, float cy, float r, string label, bool pressed, Color color, Color body, Color edge, Color text, float scale)
        {
            using (var brush = new SolidBrush(pressed ? color : body))
            using (var pen = new Pen(pressed ? color : edge, 2f))
            {
                g.FillEllipse(brush, cx - r, cy - r, r * 2, r * 2);
                g.DrawEllipse(pen, cx - r, cy - r, r * 2, r * 2);
            }
            using (var f = new Font("Segoe UI", 10f * Math.Max(0.8f, scale), FontStyle.Bold))
            using (var br = new SolidBrush(pressed ? Color.Black : color))
            {
                SizeF sz = g.MeasureString(label, f);
                g.DrawString(label, f, br, cx - sz.Width / 2, cy - sz.Height / 2);
            }
        }

        private static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = radius * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    public class MainForm : Form
    {
        private readonly MappingOptions _options = new MappingOptions();
        private SwitchProReader _reader;
        private System.Windows.Forms.Timer _uiTimer;
        private XUSB_REPORT _lastReport;
        private SwitchProState _lastState;
        private DateTime _lastUi = DateTime.Now;

        private Label _lblController;
        private Label _lblDevice;
        private Label _lblRate;
        private Label _lblBattery;
        private Label _lblViGEm;
        private Label _lblRaw;
        private Label _lblOutput;
        private Button _btnStart;
        private Button _btnRescan;
        private Button _btnInstall;
        private CheckBox _chkInvertY;
        private CheckBox _chkSwap;
        private CheckBox _chkSlider;
        private CheckBox _chkTriggers;
        private CheckBox _chkPosition;
        private TrackBar _tbDeadzone;
        private Label _lblDeadzone;
        private TextBox _txtLog;
        private PadView _padView;
        private bool _outputEnabled = true;
        private string _lastReaderStatus = "";
        private Thread _outThread;
        private volatile bool _outRunning;

        public MainForm()
        {
            Text = "DIVA → XInput Bridge";
            Width = 1280;
            Height = 840;
            MinimumSize = new Size(1100, 740);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(14, 17, 21);
            ForeColor = Color.FromArgb(225, 231, 238);
            Font = new Font("Segoe UI", 9f);
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;

            LoadSettings();
            BuildUi();

            _reader = new SwitchProReader(null);
            if (!AppFlags.NoHid) _reader.Start();

            if (!AppFlags.NoVigem && !AppFlags.NoOutput)
            {
                _outRunning = true;
                _outThread = new Thread(OutputLoop);
                _outThread.IsBackground = true;
                _outThread.Name = "ViGEmOutput";
                _outThread.Start();
            }

            if (AppFlags.Minimized) WindowState = FormWindowState.Minimized;

            _uiTimer = new System.Windows.Forms.Timer();
            _uiTimer.Interval = 15;
            _uiTimer.Tick += UiTimer_Tick;
            _uiTimer.Start();

            FormClosing += delegate
            {
                SaveSettings();
                _outRunning = false;
                if (_outThread != null) { try { _outThread.Join(600); } catch { } }
                _uiTimer.Stop();
                _reader.Stop();
                ViGEm.Disconnect();
            };
            Shown += delegate
            {
                Log("程式啟動。等待控制器…" + (AppFlags.NoHid ? " (HID disabled)" : "") + (AppFlags.NoVigem ? " (ViGEm disabled)" : ""));
                if (!AppFlags.NoVigem) TryConnectViGEm(true);
                else { _lblViGEm.Text = "ViGEm：停用"; _lblViGEm.ForeColor = Color.FromArgb(180, 180, 100); }
            };
        }

        private void BuildUi()
        {
            var header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = 70;
            header.Padding = new Padding(18, 10, 18, 6);
            header.BackColor = Color.FromArgb(18, 22, 27);
            Controls.Add(header);

            var title = new Label();
            title.Text = "DIVA → XInput Bridge";
            title.Font = new Font("Segoe UI Semibold", 15f, FontStyle.Bold);
            title.ForeColor = Color.FromArgb(120, 210, 255);
            title.AutoSize = true;
            title.Location = new Point(18, 8);
            header.Controls.Add(title);

            var subtitle = new Label();
            subtitle.Text = "Switch Pro / iPega DIVA controller  →  virtual Xbox 360 pad";
            subtitle.Font = new Font("Segoe UI", 8.5f);
            subtitle.ForeColor = Color.FromArgb(140, 154, 170);
            subtitle.AutoSize = true;
            subtitle.Location = new Point(20, 38);
            header.Controls.Add(subtitle);

            _lblController = MakePill(header, "控制器：搜尋中", 890, 16, Color.FromArgb(230, 180, 80));
            _lblViGEm = MakePill(header, "ViGEm：檢查中", 1060, 16, Color.FromArgb(230, 180, 80));
            _lblBattery = new Label();
            _lblBattery.Text = "";
            _lblBattery.AutoSize = true;
            _lblBattery.ForeColor = Color.FromArgb(160, 175, 190);
            _lblBattery.Location = new Point(1060, 40);
            header.Controls.Add(_lblBattery);

            var left = new Panel();
            left.Dock = DockStyle.Left;
            left.Width = 340;
            left.Padding = new Padding(12, 8, 6, 8);
            left.BackColor = Color.FromArgb(14, 17, 21);
            Controls.Add(left);

            var grpDev = MakeGroup(left, "控制器", 8, 8, 312, 168);
            _lblDevice = MakeLabel(grpDev, "尚未連線", 12, 24, 288, Color.FromArgb(210, 220, 230), 8.5f, true);
            _lblDevice.Height = 40;
            _lblRate = MakeLabel(grpDev, "回報率：—", 12, 66, 288, Color.FromArgb(150, 165, 180), 8.5f, false);
            _lblRaw = MakeLabel(grpDev, "", 12, 88, 288, Color.FromArgb(120, 140, 158), 7.5f, false);
            _lblRaw.Font = new Font("Consolas", 7.5f);

            _btnStart = MakeButton(grpDev, "停止輸出", 12, 118, 138, 32);
            _btnStart.Click += delegate { _outputEnabled = !_outputEnabled; _btnStart.Text = _outputEnabled ? "停止輸出" : "開始輸出"; _lastReport = new XUSB_REPORT(); ViGEm.Update(_lastReport); UpdatePills(); Log(_outputEnabled ? "輸出已啟用" : "輸出已暫停"); };
            _btnRescan = MakeButton(grpDev, "重新掃描", 160, 118, 138, 32);
            _btnRescan.Click += delegate { Rescan(); };

            var grpMap = MakeGroup(left, "對應設定", 8, 186, 312, 250);
            _chkInvertY = MakeCheck(grpMap, "反轉 Y 軸（推薦）", 12, 24, _options.InvertY);
            _chkSwap = MakeCheck(grpMap, "交換左右搖桿", 12, 50, _options.SwapSticks);
            _chkSlider = MakeCheck(grpMap, "滑條 → 右搖桿", 12, 76, _options.SliderToRightStick);
            _chkTriggers = MakeCheck(grpMap, "ZL / ZR → LT / RT", 12, 102, _options.TriggerFromZLZR);
            _chkPosition = MakeCheck(grpMap, "依按鍵位置對應（Nintendo 版面）", 12, 128, _options.PositionLayout);

            _lblDeadzone = MakeLabel(grpMap, "死區：8%", 12, 156, 288, Color.FromArgb(170, 185, 200), 8.5f, false);
            _tbDeadzone = new TrackBar();
            _tbDeadzone.Minimum = 0;
            _tbDeadzone.Maximum = 30;
            _tbDeadzone.Value = (int)Math.Round(_options.Deadzone * 100);
            _tbDeadzone.TickFrequency = 5;
            _tbDeadzone.Location = new Point(8, 178);
            _tbDeadzone.Width = 292;
            _tbDeadzone.Height = 36;
            _tbDeadzone.BackColor = Color.FromArgb(22, 27, 33);
            _tbDeadzone.ForeColor = Color.FromArgb(170, 185, 200);
            _tbDeadzone.Scroll += delegate
            {
                _options.Deadzone = _tbDeadzone.Value / 100.0;
                _lblDeadzone.Text = string.Format("死區：{0}%", _tbDeadzone.Value);
                SaveSettings();
            };
            grpMap.Controls.Add(_tbDeadzone);

            _chkInvertY.CheckedChanged += delegate { _options.InvertY = _chkInvertY.Checked; SaveSettings(); };
            _chkSwap.CheckedChanged += delegate { _options.SwapSticks = _chkSwap.Checked; SaveSettings(); };
            _chkSlider.CheckedChanged += delegate { _options.SliderToRightStick = _chkSlider.Checked; SaveSettings(); };
            _chkTriggers.CheckedChanged += delegate { _options.TriggerFromZLZR = _chkTriggers.Checked; SaveSettings(); };
            _chkPosition.CheckedChanged += delegate { _options.PositionLayout = _chkPosition.Checked; SaveSettings(); };

            var grpDrv = MakeGroup(left, "ViGEmBus 驅動", 8, 446, 312, 108);
            MakeLabel(grpDrv, "需要 ViGEmBus 才能建立虛擬 Xbox 手把。", 12, 24, 288, Color.FromArgb(150, 165, 180), 8f, false);
            _btnInstall = MakeButton(grpDrv, "安裝 / 修復驅動", 12, 52, 288, 34);
            _btnInstall.Click += delegate { InstallDriver(); };

            var note = MakeLabel(left, "提示：控制器要離開 Update 模式；\n連線後在遊戲裡會多一個 Xbox 360 手把。", 12, 566, 312, Color.FromArgb(120, 138, 155), 8f, false);
            note.Height = 50;

            var right = new Panel();
            right.Dock = DockStyle.Right;
            right.Width = 300;
            right.Padding = new Padding(6, 8, 12, 8);
            right.BackColor = Color.FromArgb(14, 17, 21);
            Controls.Add(right);

            var grpInfo = MakeGroup(right, "狀態", 6, 8, 282, 170);
            _lblOutput = MakeLabel(grpInfo, "輸出：—", 12, 24, 258, Color.FromArgb(180, 195, 210), 8.5f, false);
            var lblHint = MakeLabel(grpInfo, "1. 確認控制器不在更新模式\n2. 安裝 ViGEmBus\n3. 按「開始輸出」\n4. 遊戲中會看到 Xbox 360 手把", 12, 50, 258, Color.FromArgb(140, 155, 170), 8f, false);
            lblHint.Height = 110;

            var grpLog = MakeGroup(right, "紀錄", 6, 186, 282, 520);
            _txtLog = new TextBox();
            _txtLog.Multiline = true;
            _txtLog.ReadOnly = true;
            _txtLog.ScrollBars = ScrollBars.Vertical;
            _txtLog.BackColor = Color.FromArgb(10, 13, 16);
            _txtLog.ForeColor = Color.FromArgb(150, 170, 188);
            _txtLog.BorderStyle = BorderStyle.None;
            _txtLog.Font = new Font("Consolas", 8f);
            _txtLog.Location = new Point(10, 24);
            _txtLog.Size = new Size(258, 480);
            grpLog.Controls.Add(_txtLog);

            var center = new Panel();
            center.Dock = DockStyle.Fill;
            center.Padding = new Padding(8, 8, 8, 8);
            center.BackColor = Color.FromArgb(14, 17, 21);
            Controls.Add(center);

            _padView = new PadView(_options);
            _padView.Dock = DockStyle.Fill;
            center.Controls.Add(_padView);

            Controls.Remove(header); Controls.Remove(left); Controls.Remove(right); Controls.Remove(center);
            Controls.Add(center); Controls.Add(right); Controls.Add(left); Controls.Add(header);
        }

        private static Label MakePill(Control parent, string text, int x, int y, Color color)
        {
            var l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.ForeColor = color;
            l.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            l.Location = new Point(x, y);
            parent.Controls.Add(l);
            return l;
        }

        private static GroupBox MakeGroup(Control parent, string title, int x, int y, int w, int h)
        {
            var g = new GroupBox();
            g.Text = title;
            g.ForeColor = Color.FromArgb(150, 170, 188);
            g.BackColor = Color.FromArgb(17, 21, 26);
            g.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            g.Location = new Point(x, y);
            g.Size = new Size(w, h);
            parent.Controls.Add(g);
            return g;
        }

        private static Label MakeLabel(Control parent, string text, int x, int y, int w, Color color, float size, bool bold)
        {
            var l = new Label();
            l.Text = text;
            l.AutoSize = false;
            l.Location = new Point(x, y);
            l.Size = new Size(w, 22);
            l.ForeColor = color;
            l.Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
            parent.Controls.Add(l);
            return l;
        }

        private static Button MakeButton(Control parent, string text, int x, int y, int w, int h)
        {
            var b = new Button();
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(w, h);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Color.FromArgb(55, 70, 85);
            b.BackColor = Color.FromArgb(24, 30, 37);
            b.ForeColor = Color.FromArgb(220, 230, 240);
            b.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            b.Cursor = Cursors.Hand;
            parent.Controls.Add(b);
            return b;
        }

        private static CheckBox MakeCheck(Control parent, string text, int x, int y, bool value)
        {
            var c = new CheckBox();
            c.Text = text;
            c.Checked = value;
            c.AutoSize = true;
            c.Location = new Point(x, y);
            c.ForeColor = Color.FromArgb(200, 212, 224);
            c.BackColor = Color.Transparent;
            c.Font = new Font("Segoe UI", 9f);
            parent.Controls.Add(c);
            return c;
        }

        private void OutputLoop()
        {
            while (_outRunning)
            {
                try
                {
                    SwitchProState st = _reader.Snapshot();
                    XUSB_REPORT rep = Mapper.Map(st, _options);
                    if (!_outputEnabled) rep = new XUSB_REPORT();
                    ViGEm.Update(rep);
                }
                catch { }
                Thread.Sleep(8);
            }
        }

        private void UiTimer_Tick(object sender, EventArgs e)
        {
            SwitchProState s = _reader.Snapshot();
            _lastState = s;
            string st = _reader.Status;
            if (st != _lastReaderStatus) { _lastReaderStatus = st; Log(st); }

            XUSB_REPORT report = Mapper.Map(s, _options);
            if (!_outputEnabled) report = new XUSB_REPORT();
            _lastReport = report;
            if (!AppFlags.NoPaint) _padView.SetState(report, s);
            if (AppFlags.NoUi) return;

            _lblDevice.Text = s.Connected
                ? string.Format("{0}\n{1}", string.IsNullOrEmpty(s.DeviceName) ? "Switch Pro Controller" : s.DeviceName, s.DeviceId)
                : "尚未連線\n請確認已插線，且不在 Update 模式";
            _lblDevice.Height = 44;
            _lblRate.Text = string.Format("回報率：{0:0} Hz   封包：{1:0} ms 前", s.Rate, s.LastReport == DateTime.MinValue ? 0 : (DateTime.Now - s.LastReport).TotalMilliseconds);
            _lblRaw.Text = string.IsNullOrEmpty(s.RawHex) ? "" : "RAW " + s.RawHex;
            _lblBattery.Text = s.Connected ? string.Format("電量：{0}%", Math.Min(100, s.Battery * 100 / 8)) : "";

            _lblController.Text = s.Connected ? "控制器：已連線" : "控制器：未連線";
            _lblController.ForeColor = s.Connected ? Color.FromArgb(90, 220, 140) : Color.FromArgb(230, 120, 110);
            _lblViGEm.Text = ViGEm.Connected ? "ViGEm：已連線" : "ViGEm：未連線";
            _lblViGEm.ForeColor = ViGEm.Connected ? Color.FromArgb(90, 220, 140) : Color.FromArgb(230, 120, 110);
            _lblOutput.Text = ViGEm.Connected
                ? string.Format("輸出：{0}   {1} Hz", _outputEnabled ? "啟用" : "暫停", (int)(1000.0 / Math.Max(1, (DateTime.Now - _lastUi).TotalMilliseconds)))
                : "輸出：未連線";
            _lastUi = DateTime.Now;

            if (!ViGEm.Connected && _lblViGEm.Text.Contains("未"))
                _btnInstall.Enabled = true;
        }

        private void TryConnectViGEm(bool log)
        {
            if (AppFlags.NoVigem) return;
            bool ok = ViGEm.Connect();
            if (ok)
            {
                _btnInstall.Enabled = false;
                if (log) Log("ViGEmBus 已連線，虛擬 Xbox 360 手把已建立。");
            }
            else
            {
                _btnInstall.Enabled = true;
                if (log) Log("ViGEmBus 連線失敗：" + ViGEm.LastError);
            }
            UpdatePills();
        }

        private void UpdatePills()
        {
            if (ViGEm.Connected)
            {
                _lblViGEm.Text = "ViGEm：已連線";
                _lblViGEm.ForeColor = Color.FromArgb(90, 220, 140);
            }
            else
            {
                _lblViGEm.Text = "ViGEm：未連線";
                _lblViGEm.ForeColor = Color.FromArgb(230, 120, 110);
            }
        }

        private void Rescan()
        {
            Log("重新掃描 HID 裝置…");
            _reader.Stop();
            _reader.Start();
        }

        private void InstallDriver()
        {
            string exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ViGEmBus_1.22.0_setup.exe");
            if (!File.Exists(exe))
            {
                Log("找不到安裝檔：" + exe);
                MessageBox.Show(this, "找不到 ViGEmBus 安裝檔。\n請將 ViGEmBus_1.22.0_setup.exe 放在程式同一資料夾。", "缺少安裝檔", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            try
            {
                Log("啟動 ViGEmBus 安裝程式（需要管理員權限）…");
                var psi = new System.Diagnostics.ProcessStartInfo();
                psi.FileName = exe;
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi);
                if (p != null)
                {
                    p.EnableRaisingEvents = true;
                    p.Exited += delegate
                    {
                        BeginInvoke(new Action(delegate
                        {
                            Log("安裝程式已結束，重新檢查驅動…");
                            Thread.Sleep(1200);
                            TryConnectViGEm(true);
                        }));
                    };
                }
            }
            catch (Exception ex)
            {
                Log("安裝失敗：" + ex.Message);
                MessageBox.Show(this, "無法啟動安裝程式（可能取消了 UAC）。\n" + ex.Message, "安裝失敗", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void Log(string msg)
        {
            if (_txtLog == null) return;
            string line = DateTime.Now.ToString("HH:mm:ss") + "  " + msg + "\r\n";
            _txtLog.AppendText(line);
        }

        private void LoadSettings()
        {
            try
            {
                string f = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.ini");
                if (!File.Exists(f)) return;
                foreach (string line in File.ReadAllLines(f))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string k = line.Substring(0, i).Trim();
                    string v = line.Substring(i + 1).Trim();
                    if (k == "InvertY") _options.InvertY = v == "1";
                    else if (k == "SwapSticks") _options.SwapSticks = v == "1";
                    else if (k == "SliderToRightStick") _options.SliderToRightStick = v == "1";
                    else if (k == "TriggerFromZLZR") _options.TriggerFromZLZR = v == "1";
                    else if (k == "PositionLayout") _options.PositionLayout = v == "1";
                    else if (k == "Deadzone") { double d; if (double.TryParse(v, out d)) _options.Deadzone = d; }
                }
            }
            catch { }
        }

        private void SaveSettings()
        {
            try
            {
                string f = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.ini");
                var sb = new StringBuilder();
                sb.AppendLine("InvertY=" + (_options.InvertY ? "1" : "0"));
                sb.AppendLine("SwapSticks=" + (_options.SwapSticks ? "1" : "0"));
                sb.AppendLine("SliderToRightStick=" + (_options.SliderToRightStick ? "1" : "0"));
                sb.AppendLine("TriggerFromZLZR=" + (_options.TriggerFromZLZR ? "1" : "0"));
                sb.AppendLine("PositionLayout=" + (_options.PositionLayout ? "1" : "0"));
                sb.AppendLine("Deadzone=" + _options.Deadzone.ToString(System.Globalization.CultureInfo.InvariantCulture));
                File.WriteAllText(f, sb.ToString());
            }
            catch { }
        }
    }

    static class AppFlags
    {
        public static bool NoHid;
        public static bool NoVigem;
        public static bool NoPaint;
        public static bool NoUi;
        public static bool NoOutput;
        public static bool Minimized;
        public static string Tag = "";

        public static void Parse(string[] args)
        {
            foreach (string a in args)
            {
                if (a == "--no-hid") NoHid = true;
                else if (a == "--no-vigem") NoVigem = true;
                else if (a == "--no-paint") NoPaint = true;
                else if (a == "--no-ui") NoUi = true;
                else if (a == "--no-output") NoOutput = true;
                else if (a == "--min") Minimized = true;
                else if (a.StartsWith("--tag=")) Tag = a.Substring(6);
            }
        }
    }

    static class Program
    {
        private static Mutex _mutex;

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        static void LogCrash(string tag, Exception ex)
        {
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log");
                File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " [" + tag + "] " + (ex == null ? "(null)" : ex.ToString()) + "\r\n\r\n");
            }
            catch { }
        }

        [STAThread]
        static void Main(string[] args)
        {
            // Deliberately DPI-unaware: Windows scales the whole window uniformly,
            // so the 1280x840 design layout stays intact at 150%/200% scaling.
            AppFlags.Parse(args);
            if (args.Length > 0 && args[0] == "--enum")
            {
                var sb = new StringBuilder();
                var list = HidEnumerator.Enumerate();
                sb.AppendLine("count=" + list.Count);
                foreach (HidDeviceInfo d in list)
                {
                    sb.AppendLine(string.Format("{0:X4}:{1:X4} up={2:X4}/{3:X4} in={4} out={5} | {6} | {7}",
                        d.Vid, d.Pid, d.UsagePage, d.Usage, d.InputLength, d.OutputLength, d.Product, d.Path));
                }
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "enum.txt"), sb.ToString());
                return;
            }
            try
            {
                bool created;
                string mutexName = "DivaXInputBridge_" + (AppFlags.Tag == "" ? "SingleInstance" : AppFlags.Tag);
                _mutex = new Mutex(true, mutexName, out created);
                if (!created)
                {
                    MessageBox.Show("DIVA → XInput Bridge 已在執行中。", "XInput Bridge", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
            }
            catch { }
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
            {
                LogCrash("ThreadException", e.Exception);
                try { MessageBox.Show("程式發生錯誤，已寫入 crash.log：\n" + e.Exception.Message, "XInput Bridge", MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { }
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                LogCrash("UnhandledException", e.ExceptionObject as Exception);
            };

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    #endregion
}




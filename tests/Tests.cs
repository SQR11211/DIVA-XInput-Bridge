using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Runtime.InteropServices;
using XInputBridge;

class Tests
{
    static int checkedCount;
    static void Assert(bool ok, string why)
    {
        if (!ok) throw new Exception(why);
        checkedCount++;
    }

    static byte[] Frame(uint buttons = 0)
    {
        var b = new byte[64];
        b[0] = 0x30;
        b[3] = (byte)buttons;
        b[4] = (byte)(buttons >> 8);
        b[5] = (byte)(buttons >> 16);
        b[7] = b[10] = 8;
        b[8] = b[11] = 128;
        return b;
    }

    sealed class Source : IInput
    {
        public WaitHandle Stop;
        public volatile byte[] Data = Frame(15);
        public volatile bool Fail;
        public int Read(byte[] b)
        {
            if (Stop.WaitOne(2)) throw new OperationCanceledException();
            if (Fail) throw new IOException("USB gone");
            Buffer.BlockCopy(Data,0,b,0,64);
            return 64;
        }
        public void Dispose() {}
    }
    sealed class Pad : IOutput
    {
        public int Live, Peak, Closed, Stuck;
        public volatile bool Fail;
        public XUSB_REPORT Report;
        public void Open() { Peak = Math.Max(++Live, Peak); }
        public void Send(XUSB_REPORT r)
        {
            if (Fail && r.wButtons != 0) throw new IOException("backend lost");
            Report = r;
        }
        public void Dispose()
        {
            if (!Report.Equals(default(XUSB_REPORT))) Stuck++;
            Live--;
            Closed++;
        }
    }
    static void Until(Func<bool> f, string why) => Assert(SpinWait.SpinUntil(f, 3000), why);

    static void Lifecycle()
    {
        var input = new Source();
        var pad = new Pad();
        int present = 1;
        using (var bridge = new Bridge(new MappingOptions(), stop => {
            input.Stop = stop;
            return Volatile.Read(ref present) == 1 ? input : null;
        }, () => pad))
        {
            Until(() => bridge.Read().Output.wButtons == 0xf000, "start");
            var rec = new Recording("NORMAL");
            bridge.Exchange(rec);
            input.Data = Frame();
            Until(() => bridge.Read().Output.wButtons == 0, "release");
            input.Data = Frame(2);
            Until(() => bridge.Read().Output.wButtons == ViGEm.Y, "press");
            input.Data = Frame();
            Until(() => bridge.Read().Cycle == 1 && bridge.Read().Released == 1, "learn");
            Assert(bridge.Exchange(null).Count >= 3, "record");
            input.Data = Frame(15);
            Until(() => bridge.Read().Output.wButtons != 0, "hold");
            Volatile.Write(ref present, 0);
            input.Fail = true;
            Until(() => bridge.Read().Life == Life.Disconnected, "disconnect");
            Assert(pad.Live == 0 && pad.Stuck == 0, "disconnect neutral");
            input.Fail = false;
            Volatile.Write(ref present, 1);
            bridge.Arrived();
            Until(() => bridge.Read().Target, "hotplug");
            for (int i = 0; i < 30; ++i)
            {
                bridge.Suspend(true);
                Until(() => bridge.Read().Life == Life.Disconnected, "suspend");
                bridge.Suspend(false);
                Until(() => bridge.Read().Target, "resume");
            }
            input.Data = new byte[64];
            Until(() => bridge.Read().Bad > 0 && bridge.Read().Output.wButtons == 0, "reject neutral");
            bridge.Enable(false);
            Until(() => !bridge.Read().Target, "stop");
            input.Data = Frame(1);
            pad.Fail = true;
            bridge.Enable(true);
            Until(() => bridge.Read().Life == Life.Error, "retry budget");
            Assert(pad.Peak == 1 && pad.Stuck == 0 && pad.Live == 0, "unique, neutral");
        }
        using (var bridge = new Bridge(new MappingOptions(), stop => { input.Stop = stop; return input; },
                () => throw new IOException("no driver")))
        {
            Until(() => bridge.Read().Life == Life.Error, "missing driver");
            Assert(bridge.Read().Input.Connected && !bridge.Read().Target, "monitor only");
        }
    }

    static void Core()
    {
        var o = new MappingOptions();
        Assert(Marshal.SizeOf(typeof(XUSB_REPORT)) == 12, "ABI");
        Assert(Mapper.Map(default,o).Equals(default(XUSB_REPORT)), "disconnected");
        var b = Frame();
        for (int i = -1; i < 130; i++)
            Assert(ReportParser.TryParse(b,i,out _) == (i == 64), "length");
        for (int i = 0; i < 256; i++)
        {
            b[0] = (byte)i;
            Assert(ReportParser.TryParse(b,64,out _) == (i == 48), "ID");
        }
        Assert(!ReportParser.TryParse(null,64,out _) && !ReportParser.TryParse(new byte[]{48},64,out _), "short");
        b = new byte[64]; b[0] = 48;
        Assert(!ReportParser.TryParse(b,64,out _), "empty");
        int[] expected = {0x8000,0x4000,0x1000,0x2000,1,2,4,8,256,512,0,0,32,16,64,128,1024,0};
        int[] bits = {1,0,2,3,17,16,19,18,22,6,23,7,8,9,11,10,12,13};
        for (int i = 0; i < bits.Length; i++)
        {
            Assert(ReportParser.TryParse(Frame(1u<<bits[i]),64,out var s), "parse");
            var r = Mapper.Map(s,o);
            Assert(r.wButtons == expected[i] && r.bLeftTrigger == (i == 10 ? 255 : 0)
                && r.bRightTrigger == (i == 11 ? 255 : 0), "candidate "+i);
        }
        b = Frame();
        b[6] = 0xbc; b[7] = 0x3a; b[8] = 0x12;
        b[9] = 0xff; b[10] = 15; b[11] = 0;
        Assert(ReportParser.TryParse(b,64,out var axes) && axes.LX == 0xabc && axes.LY == 0x123 &&
            axes.RX == 4095 && axes.RY == 0, "12-bit");
        Assert(Mapper.Map(axes,o).sThumbRX > 32000, "axis");
        o.Deadzone = 0;
        ReportParser.TryParse(Frame(),64,out var idle);
        Assert(Mapper.Map(idle,o).Equals(default(XUSB_REPORT)), "center");
        o.Bind(0,3);
        o.Map[0] = 1;
        string path = "out/test.ini";
        o.Save(path); o.Save(path);
        var copy = MappingOptions.Load(path);
        Assert(copy.Map[0] == 1 && copy.Bits[0] == 3 && copy.Bits[3] == 1, "profile");
        File.AppendAllText(path,"Deadzone=NaN");
        try { MappingOptions.Load(path); throw new Exception("invalid accepted"); }
        catch (ArgumentException) { }
    }

    static void Bench()
    {
        var o = new MappingOptions();
        var b = Frame();
        var samples = new long[500000];
        var pad = new Pad();
        int gc = GC.CollectionCount(0);
        for (int i=0; i<samples.Length; i++)
        {
            b[3] = (byte)(i<250000 || i%2 == 1 ? 15 : 0);
            long t = Stopwatch.GetTimestamp();
            ReportParser.TryParse(b,64,out var s);
            pad.Send(Mapper.Map(s,o));
            samples[i] = Stopwatch.GetTimestamp()-t;
            Assert(pad.Report.wButtons == (b[3]==15 ? 0xf000 : 0), "hold/chord/release");
        }
        gc = GC.CollectionCount(0)-gc;
        Array.Sort(samples);
        double us = 1e6 / Stopwatch.Frequency;
        Console.WriteLine("Synthetic parse/map/fake send us p50={0:F3} p99={1:F3} max={2:F3} gen0={3}",
            samples[250000]*us,samples[495000]*us,samples.Last()*us,gc);
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            Core(); Lifecycle(); Bench();
            Console.WriteLine("PASS " + checkedCount);
            if (args.Contains("--native")) Native();
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    [DllImport("xinput1_4.dll")] static extern int XInputGetState(int slot, out State s);
    [StructLayout(LayoutKind.Sequential)] struct State { public uint Packet; public XUSB_REPORT Gamepad; }
    static int Slots() => Enumerable.Range(0,4).Count(i => XInputGetState(i,out _) == 0);
    static void Native()
    {
        Console.WriteLine("Matching HID: "+HidEnumerator.Enumerate().Count);
        int initial = Slots();
        for (int i = 0; i < 3; ++i)
        {
            using (var p = new ViGEm.Pad())
            {
                p.Open();
                Until(() => Slots() == initial+1, "XInput attach");
                p.Send(default);
            }
            Until(() => Slots() == initial, "XInput remove");
        }
        Console.WriteLine("PASS ViGEm neutral attach/remove x3");
    }
}

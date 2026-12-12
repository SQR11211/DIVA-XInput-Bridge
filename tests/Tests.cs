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
        b[8] = b[11] = 127;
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

    static void StartupReports()
    {
        var stream=new SessionReports();
        byte[] usb=new byte[64],ack=Frame();
        usb[0]=0x81; usb[1]=1;
        ack[0]=0x21; ack[13]=0x90; ack[14]=0x10; ack[15]=0x3d; ack[16]=0x60; ack[19]=0x19;
        long t=0;
        SwitchProState Input(byte[] bytes)
        {
            Assert(stream.Read(bytes,64,t,out var state)==ReportKind.Input,"expected input");
            t+=Stopwatch.Frequency/125;
            return state;
        }
        void Reply(byte[] bytes) => Assert(stream.Read(bytes,64,t,out _)==ReportKind.Reply,"expected reply");
        Reply(usb);
        var frame=Frame(2);
        frame[6]=frame[9]=240; frame[7]=frame[10]=15;
        for (byte i=1;i<=5;i++)
        {
            frame[1]=i; frame[12]=(byte)(9+i);
            var r=Input(frame);
            Assert(r.LX==(i<=4?2048:4080) && r.LX==r.RX && r.Buttons==2,"startup axes only");
        }
        Input(Frame());
        Reply(ack);
        var left=Frame(15);
        left[7]=0; left[10]=15;
        for (byte phase=9;phase<=12;phase++)
        {
            left[12]=phase;
            var r=Input(left);
            Assert(r.LX==(phase<=11?2048:0) && r.RX==3840 && r.Buttons==15,"reply transient");
        }
        Assert(stream.Corrected==7 && left[7]==0 && frame[7]==15,"original bytes preserved");
        left[12]=9;
        Reply(ack);
        Assert(Input(left).LX==0,"already holding left");
        Input(Frame());
        Reply(ack);
        t+=Stopwatch.Frequency/10;
        Assert(Input(left).LX==0,"expired marker");
        Input(Frame());
        Reply(ack);
        Input(Frame());
        left[12]=10;
        Assert(Input(left).LX==0,"intervening normal input ends adjustment");
        for (int start=0;start<4;start++)
        {
            Input(Frame());
            Reply(ack);
            for(int k=0;k<4;k++)
            {
                left[12]=(byte)(9+((start+k)%4));
                Assert(Input(left).LX==(k<3?2048:0),"independent phase "+start);
            }
        }
        Input(Frame());
        ack[15]=0x10; ack[16]=0x80; ack[19]=24;
        Reply(ack);
        left[12]=9;
        Assert(Input(left).LX==0,"unrelated reply");
        Reply(ack); Reply(ack); Reply(ack);
        Assert(stream.Read(ack,64,t,out _)==ReportKind.Invalid,"reply flood");
        Assert(stream.Read(ack,63,t,out _)==ReportKind.Invalid,"short reply");
        Assert(stream.Read(null,64,t,out _)==ReportKind.Invalid,"missing data");
        stream=new SessionReports();
        frame[1]=1; frame[12]=10;
        Assert(Input(frame).LX==4080,"no startup marker");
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
                && r.bRightTrigger == (i == 11 ? 255 : 0), "PG-SW056 key "+i);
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
        var stick = Frame();
        stick[8] = stick[11] = 255;
        ReportParser.TryParse(stick,64,out var up);
        var result = Mapper.Map(up,o);
        Assert(result.sThumbLY == 32767 && result.sThumbRY == 32767, "raw 4080 is up");
        o.InvertY = true;
        Assert(Mapper.Map(up,o).sThumbLY == -32767, "explicit inversion");
        o.InvertY = false;
        stick[8] = stick[11] = 0;
        ReportParser.TryParse(stick,64,out var down);
        result = Mapper.Map(down,o);
        Assert(result.sThumbLY < -32000 && result.sThumbRY < -32000, "raw 0 is down");
        var horizontal = Frame();
        horizontal[6] = horizontal[9] = 240;
        horizontal[7] = horizontal[10] = 15;
        ReportParser.TryParse(horizontal,64,out var right);
        foreach (double dz in new[]{0.0, .08})
        {
            o.Deadzone = dz;
            result = Mapper.Map(right,o);
            Assert(result.sThumbLX > 32000 && result.sThumbRX > 32000 &&
                result.sThumbLY == 0 && result.sThumbRY == 0, "horizontal did not move Y");
        }
        // Confirm-key swap must leave the other two face buttons unchanged.
        var swapped=o.Copy();
        int first=swapped.Map[2]; swapped.Map[2]=swapped.Map[3]; swapped.Map[3]=first;
        int[] afterSwap={0x8000,0x4000,0x2000,0x1000};
        for (int k=0;k<4;k++)
        {
            ReportParser.TryParse(Frame(1u<<bits[k]),64,out var face);
            Assert(Mapper.Map(face,swapped).wButtons==afterSwap[k],"confirm swap "+k);
        }
        Assert(Mapper.Map(idle,swapped).Equals(default(XUSB_REPORT)),"release after swap");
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
            // Observe the shipping process from outside. Never open HID or create a target here.
            if (args.Length==2 && args[0]=="--watch-xinput")
            {
                WatchXInput(int.Parse(args[1]));
                return 0;
            }
            using (var guard=new Mutex(true,"DivaXInputBridge_SingleInstance",out bool first))
            {
            if (!first && args.Any(a=>a.StartsWith("--live") || a=="--ui-live" || a=="--native" || a=="--verify" || a=="--missing-client"))
                throw new InvalidOperationException("Close the other bridge before live tests");
            if (args.Contains("--missing-client"))
            {
                Assert(!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ViGEmClient.dll")),
                    "Run a separate copy of Tests.exe in an empty folder");
                int slots=Slots();
                using (var bridge=new Bridge(new MappingOptions(),HidTransport.Find,()=>new ViGEm.Pad()))
                {
                    Until(()=>bridge.Read().Life==Life.Error && bridge.Read().Good>=100,"monitor without client");
                    var s=bridge.Read();
                    Assert(s.Usb && s.Input.Connected && !s.Target && s.Output.Equals(default(XUSB_REPORT)),
                        "missing client monitor state");
                    Assert(s.Error!=null && s.Error.Contains("ViGEmClient.dll"),"missing client message");
                    Console.WriteLine($"Missing client: {s.Error}, reports={s.Good}, target={s.Target}");
                }
                Assert(Slots()==slots,"unexpected XInput slot");
                Console.WriteLine("PASS no native client, live monitor only");
                return 0;
            }
            if (args.Contains("--verify"))
            {
                Program.SetProcessDPIAware();
                System.Windows.Forms.Application.EnableVisualStyles();
                using (var verify=new Verify()) System.Windows.Forms.Application.Run(verify);
                return 0;
            }
            if (args.Contains("--ui")) { Screens(); UiProfile.CheckRepaints(); return 0; }
            if (args.Contains("--ui-live")) { UiLive(args.Contains("--power-events")); return 0; }
            if (args.Length==2 && (args[0]=="--replay" || args[0]=="--replay-idle-reconnect"))
            { Replay(args[1],args[0]=="--replay-idle-reconnect"); return 0; }
            Core(); StartupReports(); Lifecycle(); Bench();
            Console.WriteLine("PASS " + checkedCount);
            if (args.Contains("--native")) Native();
            if (args.Contains("--live")) Live(args.Contains("--soak"));
            return 0;
            }
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    [DllImport("xinput1_4.dll")] static extern int XInputGetState(int slot, out State s);
    [StructLayout(LayoutKind.Sequential)] struct State { public uint Packet; public XUSB_REPORT Gamepad; }
    static int Slots() => Enumerable.Range(0,4).Count(i => XInputGetState(i,out _) == 0);
    static void WatchXInput(int seconds)
    {
        if (seconds<1 || seconds>1800) throw new ArgumentOutOfRangeException(nameof(seconds));
        int mask=0;
        for (int i=0;i<4;i++) if (XInputGetState(i,out _)==0) mask|=1<<i;
        Console.WriteLine("Initial XInput slot mask 0x{0:X}. Start the bridge now.",mask);
        var time=Stopwatch.StartNew();
        int slot=-1,attachments=0,changes=0;
        long scan=0;
        XUSB_REPORT last=default;
        while (time.Elapsed.TotalSeconds<seconds)
        {
            long now=time.ElapsedMilliseconds;
            if (now>=scan)
            {
                scan=now+250;
                int found=-1;
                for (int i=0;i<4;i++)
                {
                    if ((mask&(1<<i))!=0 || XInputGetState(i,out _)!=0) continue;
                    Assert(found<0,"Multiple new XInput slots. Check for duplicate devices.");
                    found=i;
                }
                if (slot<0 && found>=0)
                {
                    slot=found;
                    attachments++;
                    Console.WriteLine("{0} ms attach slot={1}",now,slot);
                    last=default;
                }
            }
            if (slot<0) { Thread.Sleep(50); continue; }
            int result=XInputGetState(slot,out var state);
            if (result==1167)
            {
                Console.WriteLine("{0} ms removed slot={1}",now,slot);
                slot=-1;
                continue;
            }
            Assert(result==0,"XInputGetState error "+result);
            var r=state.Gamepad;
            if (!r.Equals(last))
            {
                Console.WriteLine("{0} ms keys={1:X4} LT={2} RT={3} L={4},{5} R={6},{7}",
                    now,r.wButtons,r.bLeftTrigger,r.bRightTrigger,r.sThumbLX,r.sThumbLY,r.sThumbRX,r.sThumbRY);
                last=r;
                changes++;
            }
            Thread.Sleep(4);
        }
        Console.WriteLine("Observed attachments={0} changes={1} final slot={2}",attachments,changes,slot);
        Assert(attachments>0,"No new XInput slot observed");
    }
    static void Replay(string path,bool reconnect)
    {
        var stream=new SessionReports();
        int corrected=0,replies=0,breaks=0;
        bool sawLeft=false,sawRight=false;
        XUSB_REPORT final=default;
        var options=new MappingOptions();
        int valid=0, rejected=0, edges=0, neutral=0, chord=0;
        int up=0, down=0;
        // Independent expectations for the PG-SW056 default profile.
        int[] masks = {0x4000,0x8000,0x1000,0x2000,0,0,0x200,0,
            0x20,0x10,0x80,0x40,0x400,0,0,0,2,1,8,4,0,0,0x100,0};
        uint before=0;
        long last=-1;
        foreach (var line in File.ReadLines(path).Skip(1))
        {
            var columns=line.Split(',');
            if (columns.Length!=4) throw new InvalidDataException(line);
            long t=long.Parse(columns[0]);
            Assert(t>=last,"timestamp");
            if (last>=0 && t-last>150000) { stream=new SessionReports(); breaks++; }
            last=t;
            var data=columns[3].Length==0?Array.Empty<byte>():columns[3].Split('-').Select(h=>Convert.ToByte(h,16)).ToArray();
            Assert(data.Length==int.Parse(columns[2]),"length mismatch");
            int previous=stream.Corrected;
            var kind=stream.Read(data,data.Length,(long)(t*(Stopwatch.Frequency/1e6)),out var s);
            corrected+=stream.Corrected-previous;
            if (kind!=ReportKind.Input)
            {
                if (kind==ReportKind.Reply) replies++;
                Assert(Mapper.Map(s,options).Equals(default(XUSB_REPORT)), "reject leaked input");
                rejected++;
                continue;
            }
            var r=Mapper.Map(s,options);
            if (reconnect)
            {
                Assert(s.Buttons==0 || s.Buttons==2,"unexpected button in idle fixture");
                if (edges<2)
                    Assert(r.sThumbLX==0 && r.sThumbLY==0 && r.sThumbRX==0 && r.sThumbRY==0,
                        "idle reconnect axis at "+t);
                sawLeft |= r.sThumbLX!=0;
                sawRight |= r.sThumbRX!=0;
                final=r;
            }
            int buttons=data[3] | data[4]<<8 | data[5]<<16, expected=0;
            for(int i=0;i<masks.Length;i++) if ((buttons & (1<<i))!=0) expected |= masks[i];
            Assert(r.wButtons==expected && r.bLeftTrigger==((data[5]&128)!=0?255:0)
                && r.bRightTrigger==((data[3]&128)!=0?255:0), "button mismatch at "+t);
            if ((buttons&15)==15) chord++;
            void CheckAxis(int raw,int center,short value)
            {
                if (raw==center) Assert(value==0,"unexpected deflection at "+t);
                if (Math.Abs(raw-center)>170) Assert(Math.Sign(raw-center)==Math.Sign(value),"axis direction at "+t);
            }
            CheckAxis(s.LX,2048,r.sThumbLX);
            CheckAxis(s.LY,2032,r.sThumbLY);
            CheckAxis(s.RX,2048,r.sThumbRX);
            CheckAxis(s.RY,2032,r.sThumbRY);
            if (r.sThumbLY>0 || r.sThumbRY>0) up++;
            if (r.sThumbLY<0 || r.sThumbRY<0) down++;
            if (buttons==0 && s.LX==2048 && s.RX==2048 && s.LY==2032 && s.RY==2032)
            {
                Assert(r.Equals(default(XUSB_REPORT)), "not neutral at "+t);
                neutral++;
            }
            if (s.Buttons!=before)
            {
                Console.WriteLine("{0} us {1} HID={2:X6} Xbox={3:X4} LT={4} RT={5}",t,columns[1],s.Buttons,r.wButtons,r.bLeftTrigger,r.bRightTrigger);
                edges++;
                before=s.Buttons;
            }
            valid++;
        }
        if (reconnect)
        {
            Console.WriteLine($"Reconnect sessions={breaks+1} replies={replies} adjusted={corrected}");
            bool idle=corrected==18 && valid==11454 && !sawLeft && !sawRight;
            bool slide=corrected==19 && valid==7330 && sawLeft && sawRight;
            Assert(breaks==1 && replies==14 && rejected==replies && (idle || slide) &&
                edges==2 && before==0 && final.Equals(default(XUSB_REPORT)),"M4 reconnect fixture");
        }
        Assert(valid>0,"empty capture");
        Console.WriteLine($"Replay inputs={valid} non-input={rejected} button changes={edges} four-held={chord} idle={neutral} Y+={up} Y-={down}");
    }

    [DllImport("user32.dll", EntryPoint="SendMessageW", ExactSpelling=true)]
    static extern IntPtr SendMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    static void UiLive(bool powerEvents)
    {
        Program.SetProcessDPIAware();
        System.Windows.Forms.Application.EnableVisualStyles();
        int initial=Slots();
        using (var form=new MainForm(Array.Empty<string>()))
        {
            form.ShowInTaskbar=false;
            form.StartPosition=System.Windows.Forms.FormStartPosition.Manual;
            form.Location=new System.Drawing.Point(-8000,0);
            form.Show();
            void Pump(int ms)
            {
                var t=Stopwatch.StartNew();
                while (t.ElapsedMilliseconds<ms)
                {
                    System.Windows.Forms.Application.DoEvents();
                    Thread.Sleep(5);
                }
            }
            Pump(1300);
            Assert(form.Current.Target && Slots()==initial+1,"UI target");
            long session=form.Current.Session;
            foreach (int page in new[]{0,3,5,1,2,4,6,0})
            {
                form.Navigate(page);
                var n=form.Current.Good;
                Pump(1100);
                Assert(form.Current.Good-n>100 && form.Current.Session==session,"UI page "+page);
                using (var bmp=new System.Drawing.Bitmap(form.Width,form.Height))
                {
                    form.DrawToBitmap(bmp,new System.Drawing.Rectangle(0,0,form.Width,form.Height));
                    bmp.Save("out/live-ui-"+page+".png");
                }
            }
            form.Close();
            Pump(200);
            Assert(!form.Visible && !form.IsDisposed,"close to tray");
            long start=form.Current.Good;
            Pump(2000);
            Assert(form.Current.Good>start+200 && form.Current.Session==session,"tray");
            // Only this form receives WM_POWERBROADCAST. The PC and USB bus stay awake.
            void CheckPowerEvents(int resumeCode)
            {
                const uint powerBroadcast=0x218;
                var before=form.Current;
                void Notify(int code) => SendMessage(form.Handle,powerBroadcast,(IntPtr)code,IntPtr.Zero);
                Notify(4); // PBT_APMSUSPEND
                Until(()=>form.Current.Life==Life.Disconnected && Slots()==initial,"suspend cleanup");
                var paused=form.Current;
                Assert(!paused.Target && !paused.Usb && paused.Output.Equals(default(XUSB_REPORT)),"suspend neutral");
                Notify(resumeCode); // PBT_APMRESUMEAUTOMATIC or PBT_APMRESUMESUSPEND
                Until(()=>form.Current.Target && form.Current.Input.Connected && Slots()==initial+1,"resume target");
                Notify(7); // Follow-up resume must not create another session.
                Pump(600);
                var after=form.Current;
                Assert(after.Session==before.Session+1 && after.Target && after.Life==Life.Connected &&
                    after.Good>paused.Good+30 && after.Bad==0 && Slots()==initial+1,"resume once");
                Console.WriteLine($"PASS simulated power messages, visible={form.Visible}, resume={resumeCode}, session={after.Session}");
            }
            if (powerEvents) CheckPowerEvents(18);
            form.Restore(); Pump(250);
            if (powerEvents) CheckPowerEvents(7);
            Console.WriteLine($"UI live {form.Current.Good} reports, {form.Current.Bad} invalid, sessions={form.Current.Session}");
            Assert(form.Visible && form.Current.Bad==0 && form.Current.Target,"restore");
            form.Quit();
        }
        Until(()=>Slots()==initial,"UI remove");
        Console.WriteLine("PASS live navigation, tray close/restore and quit");
    }

    static void Screens()
    {
        Program.SetProcessDPIAware();
        System.Windows.Forms.Application.EnableVisualStyles();
        foreach (float scale in new[]{1f,1.5f,2f})
        using (var form=new MainForm(new[]{"--no-hid","--no-vigem"}, scale))
        {
            form.ShowInTaskbar=false;
            form.StartPosition=System.Windows.Forms.FormStartPosition.Manual;
            form.Location=new System.Drawing.Point(-8000,0);
            form.Show();
            foreach (int width in new[]{1020,800})
            {
                form.ClientSize=new System.Drawing.Size((int)(width*scale),(int)(706*scale));
                for(int i=0;i<7;i++)
                {
                    form.Navigate(i);
                    System.Windows.Forms.Application.DoEvents();
                    using(var bmp=new System.Drawing.Bitmap(form.Width,form.Height))
                    {
                        form.DrawToBitmap(bmp,new System.Drawing.Rectangle(0,0,form.Width,form.Height));
                        bmp.Save("out/ui-"+(int)(scale*100)+"-"+width+"-"+i+".png");
                    }
                }
            }
            form.Quit();
        }
        Console.WriteLine("PASS 42 UI renders");
    }

    static void Live(bool soak)
    {
        foreach (var d in HidEnumerator.Enumerate()) Console.WriteLine(d.Display);
        var process = Process.GetCurrentProcess();
        using (var bridge = new Bridge(new MappingOptions(), HidTransport.Find, () => new ViGEm.Pad()))
        {
            var record = new Recording("Unspecified");
            bridge.Exchange(record);
            var raw = new byte[64];
            var timings = new System.Collections.Generic.List<double>();
            long previous = 0;
            var watch = Stopwatch.StartNew();
            var cpu = process.TotalProcessorTime;
            int iterations=soak ? 6000 : 150;
            int completed=0;
            for (int i=0; i<iterations; i++)
            {
                Thread.Sleep(33);
                var s = bridge.Read(raw);
                if (s.Good != previous && s.Target && s.Input.Connected) timings.Add(s.Milliseconds*1000);
                previous = s.Good;
                if (i%150 == 149 || i == 30)
                {
                    process.Refresh();
                    Console.WriteLine("{0:F1}s {1} reports={2} invalid={3} Hz={4:F2} handles={5} managed={6} cpu_s={7:F3}",
                        watch.Elapsed.TotalSeconds,s.Life,s.Good,s.Bad,s.Hz,process.HandleCount,GC.GetTotalMemory(false),
                        (process.TotalProcessorTime-cpu).TotalSeconds);
                    Console.WriteLine(BitConverter.ToString(raw,0,Math.Min(12,s.Length)));
                    if (!s.Input.Connected) break;
                }
                completed++;
            }
            bridge.Exchange(null);
            if (record.Count > 0) record.Export("out/live-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".csv");
            Console.WriteLine(bridge.Log);
            var all = record.Durations();
            if (all.Length > 0)
            {
                Array.Sort(all);
                Console.WriteLine("Recorded reports {0} parse/map/send us median={1:F3} p99={2:F3} max={3:F3}",
                    all.Length,all[all.Length/2]*1000,all[all.Length*99/100]*1000,all.Last()*1000);
            }
            Assert(completed==iterations,"live test ended before its sampling window completed");
            var final=bridge.Read();
            Assert(timings.Count > 0 && final.Target && final.Input.Connected && final.Good>0,"live USB to ViGEm");
            Assert(final.Session==1 && final.Bad==0 && final.Life==Life.Connected,"uninterrupted valid HID session");
            timings.Sort();
            Console.WriteLine("UI samples {0} parse/map/ViGEm us median={1:F3} p99={2:F3} max={3:F3}",
                timings.Count,timings[timings.Count/2],timings[timings.Count*99/100],timings.Last());
        }
    }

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

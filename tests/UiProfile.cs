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
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using XInputBridge;

// Independent test executable. The same probe runs against unmodified rc.3 and Beta.
static class UiProfile
{
    [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process, int flags);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll")] static extern bool GetThreadTimes(IntPtr h,out long a,out long b,out long kernel,out long user);
    static readonly Process process = Process.GetCurrentProcess();
    static long Now => Stopwatch.GetTimestamp();
    static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
    static double Cpu()
    {
        if (!GetThreadTimes(GetCurrentThread(),out _,out _,out long k,out long u)) throw new InvalidOperationException();
        return (k+u)/10000.0;
    }
    static string Resources()
    {
        process.Refresh();
        return $"gdi={GetGuiResources(process.Handle,0)} handles={process.HandleCount} privateMiB={process.PrivateMemorySize64/1048576.0:F1}";
    }
    sealed class Samples
    {
        readonly double[] data;
        int n;
        public Samples(int size=2048) { data=new double[size]; }
        public void Add(double value) { if(n<data.Length) data[n++]=value; }
        public override string ToString()
        {
            if(n==0) return "n=0";
            Array.Sort(data,0,n);
            double P(double q) => data[(int)Math.Ceiling(n*q)-1];
            return $"n={n} avg={data.Take(n).Average():F4} p50={P(.5):F4} p95={P(.95):F4} p99={P(.99):F4} max={P(1):F4}";
        }
    }
    // Off-screen windows may be clipped by the desktop. Force the actual dirty
    // rectangle through both paint stages, independently of WM_PAINT delivery.
    sealed class PaintProbe : IDisposable
    {
        readonly PadView view;
        readonly Bitmap image;
        readonly Graphics graphics;
        readonly Action<PaintEventArgs> background,paint;
        Rectangle dirty;
        public readonly Samples Paints=new Samples(20000);
        public PaintProbe(PadView view)
        {
            this.view=view;
            image=new Bitmap(view.Width,view.Height);
            graphics=Graphics.FromImage(image);
            Action<PaintEventArgs> Bind(string method) => (Action<PaintEventArgs>)Delegate.CreateDelegate(
                typeof(Action<PaintEventArgs>),view,typeof(PadView).GetMethod(method,Private));
            background=Bind("OnPaintBackground"); paint=Bind("OnPaint");
            view.Invalidated+=Invalidated;
            dirty=view.ClientRectangle;
            Draw();
        }
        void Invalidated(object sender,InvalidateEventArgs e) => dirty=dirty.IsEmpty?e.InvalidRect:Rectangle.Union(dirty,e.InvalidRect);
        public void Draw()
        {
            if(dirty.IsEmpty) return;
            long t=Now;
            var state=graphics.Save();
            graphics.SetClip(dirty);
            using(var e=new PaintEventArgs(graphics,dirty)) { background(e); paint(e); }
            graphics.Restore(state);
            dirty=Rectangle.Empty;
            Paints.Add(Ms(Now-t));
        }
        public void CheckDirty(PadView pad)
        {
            Draw();
            int[] Pixels()
            {
                var pixels=new int[image.Width*image.Height];
                var bits=image.LockBits(pad.ClientRectangle,System.Drawing.Imaging.ImageLockMode.ReadOnly,
                    System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                try { Marshal.Copy(bits.Scan0,pixels,0,pixels.Length); }
                finally { image.UnlockBits(bits); }
                return pixels;
            }
            var partial=Pixels();
            dirty=pad.ClientRectangle;
            Draw();
            var full=Pixels();
            for(int i=0;i<full.Length;i++)
                if (partial[i]!=full[i]) throw new Exception($"Dirty paint mismatch at {i%image.Width},{i/image.Width}");
        }
        public void Dispose() { view.Invalidated-=Invalidated; graphics.Dispose(); image.Dispose(); }
    }
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    static FieldInfo Field(object o,string name) => o.GetType().GetField(name,Private);
    static Panel Page(MainForm f) => (Panel)Field(f,"page").GetValue(f);
    static PadView Pad(MainForm f) => Page(f).Controls.Cast<Control>().SelectMany(r=>r.Controls.Cast<Control>()).OfType<PadView>().First();
    static System.Windows.Forms.Timer Clock(MainForm f) => (System.Windows.Forms.Timer)Field(f,"clock").GetValue(f);
    static MainForm Open(float scale,bool skip)
    {
        var args=skip ? new[]{"--no-hid","--no-output","--no-paint"} : new[]{"--no-hid","--no-output"};
        var f=new MainForm(args,scale){ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,Location=new Point(-10000,0)};
        f.Show();
        Application.DoEvents();
        return f;
    }
    public static void CheckRepaints()
    {
        var options=new MappingOptions();
        foreach(float scale in new[]{1f,1.5f,2f})
        using(var f=Open(scale,false))
        {
            Clock(f).Stop();
            var pad=Pad(f);
            using(var probe=new PaintProbe(pad))
            {
                var s=new SwitchProState { Connected=true,LX=2048,LY=2032,RX=2048,RY=2032 };
                foreach(int bit in options.Bits)
                {
                    s.Buttons=1u<<bit;
                    pad.UpdatePad(s);
                    probe.CheckDirty(pad);
                }
                s.Buttons=0xff3fff;
                s.LX=0; s.LY=4095; s.RX=4095; s.RY=0;
                pad.UpdatePad(s);
                probe.CheckDirty(pad);
                s.LX=4095; s.LY=0;
                pad.UpdatePad(s);
                probe.CheckDirty(pad);
                pad.UpdatePad(default);
                probe.CheckDirty(pad);
            }
            f.Navigate(1);
            f.Navigate(0);
            if (!ReferenceEquals(Pad(f),pad) || Page(f).Left<=0) throw new Exception("Page cache or sidebar");
            f.Quit();
        }
        Console.WriteLine("PASS partial vs full paint, page reuse and sidebar at 3 scales");
    }
    static void Steps(string label,int count,Action<int> step)
    {
        var s=new Samples();
        for(int i=0;i<count;i++)
        {
            long t=Now;
            step(i);
            Application.DoEvents();
            s.Add(Ms(Now-t));
        }
        Console.WriteLine(label+" ms "+s);
    }
    static void Pages(float scale)
    {
        long t=Now;
        using(var f=Open(scale,false))
        {
            Console.WriteLine($"scale={scale} startup ms={Ms(Now-t):F2} "+Resources());
            int layouts=0;
            f.Layout+=(sender,e)=>layouts++;
            Steps("first page",7,i=>{ long a=Now; f.Navigate((i+1)%7); Console.Write($" {(i+1)%7}={Ms(Now-a):F1} "); });
            Steps("warm page",35,i=>f.Navigate((i+1)%7));
            Console.WriteLine($"form layouts={layouts} "+Resources());
            f.Navigate(1);
            var panel=Page(f);
            Steps("scroll",40,i=>panel.AutoScrollPosition=new Point(0,(int)((i%10)*55*scale)));
            f.Navigate(0);
            Steps("resize",40,i=>f.ClientSize=new Size((int)((800+Math.Abs(10-i%20)*22)*scale),(int)(660*scale)));
            Steps("move",20,i=>f.Left=-10000+i*3);
            f.WindowState=FormWindowState.Minimized;
            Application.DoEvents();
            if(Clock(f).Enabled) throw new Exception("timer in tray");
            f.Restore();
            Application.DoEvents();
            if(!Clock(f).Enabled) throw new Exception("timer on restore");
            f.Quit();
        }
    }

    // A paced, synthetic source and in-memory sink. No device or game receives input.
    sealed class Source : IInput, IOutput
    {
        [DllImport("kernel32.dll")] static extern IntPtr CreateWaitableTimerEx(IntPtr attrs,string name,uint flags,uint access);
        [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(IntPtr timer,ref long due,int period,IntPtr cb,IntPtr arg,bool resume);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h,uint ms);
        IntPtr timer;
        long prev;
        int tick;
        public readonly Samples Interval=new Samples(15000);
        public void Open()
        {
            timer=CreateWaitableTimerEx(IntPtr.Zero,null,2,0x1f0003);
            if(timer==IntPtr.Zero) throw new InvalidOperationException("High resolution timer unavailable");
        }
        public int Read(byte[] b)
        {
            long due=-80000;
            if(!SetWaitableTimer(timer,ref due,0,IntPtr.Zero,IntPtr.Zero,false) || WaitForSingleObject(timer,100)!=0)
                throw new InvalidOperationException("Waitable timer");
            long now=Now;
            if(prev!=0) Interval.Add(Ms(now-prev));
            prev=now;
            b[0]=0x30; b[1]=(byte)tick; b[3]=(byte)((tick/4)%16);
            b[5]=(byte)((tick/10)%16);
            int x=tick++*69 & 4095;
            b[6]=(byte)x; b[7]=(byte)(x>>8); b[8]=127;
            b[9]=(byte)(4095-x); b[10]=(byte)((4095-x)>>8); b[11]=127;
            return 64;
        }
        public void Send(XUSB_REPORT report) {}
        public void Dispose() { if(timer!=IntPtr.Zero) CloseHandle(timer); timer=IntPtr.Zero; }
    }

    static void Stream(int page,bool skip,int seconds,float scale=2)
    {
        using(var f=Open(scale,skip))
        {
            var source=new Source();
            var field=Field(f,"bridge");
            ((Bridge)field.GetValue(f)).Dispose();
            var bridge=new Bridge(new MappingOptions(),_=>source,()=>source);
            field.SetValue(f,bridge);
            if(!SpinWait.SpinUntil(()=>bridge.Read().Target,2000)) throw new Exception(bridge.Log);
            for(int i=0;i<250;i++) bridge.Note("synthetic connection log "+i);
            f.Navigate(page);
            Application.DoEvents();
            var probe=page==5 || skip?null:new PaintProbe(Pad(f));
            var frames=new Samples(20000);
            var reads=new Samples(20000);
            var queue=new Samples(20000);
            int layout=0;
            Page(f).Layout+=(s,e)=>layout++;
            var record=new Recording("Synthetic");
            bridge.Exchange(record);
            long posted=0;
            Action arrived=()=>queue.Add(Ms(Now-posted));
            var clock=Clock(f);
            clock.Stop();
            var refresh=(Action)Delegate.CreateDelegate(typeof(Action),f,typeof(MainForm).GetMethod("UpdateScreen",Private));
            double cpu=Cpu();
            long allocated=GC.GetAllocatedBytesForCurrentThread();
            int gen0=GC.CollectionCount(0),gen1=GC.CollectionCount(1),gen2=GC.CollectionCount(2);
            var cadence=new System.Windows.Forms.Timer { Interval=clock.Interval };
            long start=Now,report=start;
            bool done=false,inTick=false;
            cadence.Tick+=(sender,e)=>{
                if(Ms(Now-start)>=seconds*1000) { cadence.Stop(); done=true; return; }
                if(inTick) return;
                inTick=true;
                long t=Now;
                bridge.Read();
                reads.Add(Ms(Now-t)*1000);
                posted=Now;
                f.BeginInvoke(arrived);
                t=Now;
                refresh();
                probe?.Draw();
                Application.DoEvents();
                frames.Add(Ms(Now-t));
                inTick=false;
                if(Ms(Now-report)>30000) { Console.WriteLine(Resources()); report=Now; }
            };
            cadence.Start();
            while(!done) { Application.DoEvents(); Thread.Sleep(1); }
            cadence.Dispose();
            double elapsed=Ms(Now-start),busy=Cpu()-cpu;
            int g0=GC.CollectionCount(0)-gen0,g1=GC.CollectionCount(1)-gen1,g2=GC.CollectionCount(2)-gen2;
            long bytes=GC.GetAllocatedBytesForCurrentThread()-allocated;
            bridge.Exchange(null);
            probe?.Dispose();
            var state=bridge.Read();
            Console.WriteLine("end "+Resources());
            if(!state.Target || state.Bad!=0 || state.Session!=1) throw new Exception(bridge.Log);
            f.Quit();
            var us=new Samples(15000);
            foreach(double d in record.Durations()) us.Add(d*1000);
            Console.WriteLine($"page={page} noPaint={skip} seconds={elapsed/1000:F1} UIcpu={100*busy/elapsed:F2}% bytes/s={bytes*1000/elapsed:F0} GC={g0}/{g1}/{g2} layouts={layout} "+Resources());
            Console.WriteLine($"update+pump ms {frames}\npad paint ms {probe?.Paints}\nposted ms {queue}\nread us {reads}\nmock core us {us}\nmock interval ms {source.Interval}");
        }
    }
    static void Stress(int cycles)
    {
        using(var f=Open(2,false))
        {
            var random=new Random(56);
            var sw=Stopwatch.StartNew();
            for(int i=0;i<cycles;i++)
            {
                for(int j=0;j<7;j++)
                {
                    f.Navigate(j);
                    if(j==1) Page(f).AutoScrollPosition=new Point(0,(i%10)*100);
                    if(j==0 || j==2 || j==3)
                    {
                        var pad=Pad(f);
                        pad.UpdatePad(new SwitchProState { Connected=true,Buttons=(uint)random.Next(1<<24),
                            LX=random.Next(4096),LY=random.Next(4096),RX=random.Next(4096),RY=random.Next(4096) });
                        using(var probe=new PaintProbe(pad)) {}
                    }
                    Application.DoEvents();
                }
                f.ClientSize=new Size(1600+(i%10)*48,1300);
                if(i==0 || (i+1)%100==0 || i+1==cycles)
                    Console.WriteLine($"cycles={i+1} seconds={sw.Elapsed.TotalSeconds:F1} "+Resources());
            }
            f.Quit();
        }
    }
    [STAThread]
    static void Main(string[] args)
    {
        Program.SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        if(args.Length>1 && int.Parse(args[1])>0) { Stress(int.Parse(args[1])); return; }
        foreach(float scale in new[]{2f,1f,1.5f}) Pages(scale);
        Stream(0,true,4);
        Stream(0,false,6);
        Stream(3,false,6);
        Stream(5,false,int.Parse(args[0]));
    }
}

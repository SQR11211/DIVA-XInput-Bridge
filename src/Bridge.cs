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
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace XInputBridge
{
    enum Life { Disconnected, Connecting, Connected, Recovering, Error, ShuttingDown }

    struct Snapshot
    {
        public Life Life;
        public string Error;
        public bool Target, Usb, AwaitingAction;
        public int Corrected;
        public SwitchProState Input;
        public XUSB_REPORT Output;
        public SliderTelemetry Slider;
        public long Good, Bad, Cycle, Session, Replies;
        public int Released, Length;
        public double Hz, Milliseconds;
    }

    // A finite, opt-in recording. No strings, file IO or queue growth on the input path.
    sealed class Recording
    {
        const int Capacity = 15000;
        readonly byte[] bytes = new byte[64 * Capacity];
        readonly long[] times = new long[Capacity];
        readonly double[] duration = new double[Capacity];
        readonly int[] sizes = new int[Capacity];
        public readonly string Mode;
        public int Count { get; private set; }
        public bool Full => Count == Capacity;
        public Recording(string mode) { Mode = mode; }
        public double[] Durations() => Array.FindAll(duration, ms => ms > 0);
        public void Add(byte[] b, int n, long t, double ms = 0)
        {
            if (Full) return;
            times[Count] = t;
            duration[Count] = ms;
            sizes[Count] = n;
            Buffer.BlockCopy(b, 0, bytes, Count * 64, n);
            Count++;
        }
        public void Export(string file)
        {
            using (var w = new StreamWriter(file))
            {
                w.WriteLine("us,mode,length,hex");
                for (int i = 0; i < Count; i++)
                    w.WriteLine("{0},{1},{2},{3}", (long)((times[i]-times[0])*1e6/Stopwatch.Frequency),
                        Mode, sizes[i], BitConverter.ToString(bytes, i*64, sizes[i]));
            }
        }
    }

    sealed class Bridge : IDisposable
    {
        readonly object sync = new object();
        readonly ManualResetEvent change = new ManualResetEvent(false);
        readonly Thread worker;
        readonly Func<WaitHandle,IInput> find;
        readonly Func<IOutput> create;
        readonly Queue<string> events = new Queue<string>();
        readonly byte[] latest = new byte[64];
        volatile MappingOptions options;
        Snapshot state;
        Recording recording;
        bool requested, sleeping, exit, arrivalDuringScan;
        IOutput pad;
        

        public Bridge(MappingOptions o, Func<WaitHandle,IInput> discover, Func<IOutput> backend)
        {
            options = o.Copy();
            find = discover;
            create = backend;
            requested = o.Auto;
            worker = new Thread(Run) { Name = "HID to XInput", IsBackground = true, Priority = ThreadPriority.AboveNormal };
            worker.Start();
        }

        public void Configure(MappingOptions o) => options = o.Copy();
        public void Enable(bool value) { lock (sync) { requested = value; change.Set(); } }
        public void Suspend(bool value) { lock (sync) { sleeping = value; change.Set(); } }
        public void Shutdown() { lock (sync) { exit = true; change.Set(); } }
        public void Arrived()
        {
            lock (sync)
            {
                if (!requested || sleeping || !options.Reconnect) return;
                if (state.Life == Life.Disconnected) change.Set();
                if (state.Life == Life.Connecting && !state.Usb) arrivalDuringScan = true;
            }
        }

        public Snapshot Read(byte[] raw = null)
        {
            lock (sync)
            {
                if (raw != null) Buffer.BlockCopy(latest, 0, raw, 0, state.Length);
                return state;
            }
        }

        public Recording Exchange(Recording next)
        {
            lock (sync) { var old = recording; recording = next; return old; }
        }
        public int Recorded { get { lock (sync) return recording?.Count ?? -1; } }
        // UI diagnostics only. Avoid copying the whole queue when no event was added.
        int logRevision;
        internal int LogRevision { get { lock (sync) return logRevision; } }
        public string Log
        {
            get
            {
                string[] lines;
                lock (sync) lines = events.ToArray();
                return string.Join(Environment.NewLine, lines);
            }
        }
        public void Note(string text)
        {
            lock (sync)
            {
                if (events.Count == 250) events.Dequeue();
                events.Enqueue(DateTime.Now.ToString("MM-dd HH:mm:ss.fff  ") + text);
                unchecked { logRevision++; }
            }
        }

        void Transition(Life life, string error = null)
        {
            lock (sync)
            {
                state.Life = life;
                state.Error = error;
                Note(life + "  " + error);
            }
        }

        void Detach()
        {
            var old = pad;
            pad = null;
            if (old == null) return;
            try { old.Send(default); }
            catch (Exception e) { Note("Neutral failed, removing target: " + e.Message); }
            finally { old.Dispose(); }
        }

        void Run()
        {
            int failures = 0;
            while (true)
            {
                bool active;
                lock (sync)
                {
                    if (exit) { Transition(Life.ShuttingDown); return; }
                    active = requested && !sleeping;
                    if (change.WaitOne(0)) failures = 0;
                    change.Reset();
                    arrivalDuringScan = false;
                    if (!active) Transition(Life.Disconnected);
                }
                if (!active) { change.WaitOne(); continue; }

                string fault = null;
                bool missing = false;
                try
                {
                    Transition(Life.Connecting);
                    using (var device = find(change))
                    {
                        missing = device == null;
                        if (!missing)
                        {
                            try { Stream(device, ref failures); }
                            finally
                            {
                                try { Detach(); }
                                finally
                                {
                                    lock (sync)
                                    {
                                        state.Input = default;
                                        state.Output = default;
                                        state.Slider = default;
                                        state.Usb = state.Target = state.AwaitingAction = false;
                                        state.Hz = state.Milliseconds = state.Length = 0;
                                    }
                                }
                            }
                        }
                    }
                }
                catch (OperationCanceledException) when (change.WaitOne(0)) { continue; }
                catch (Exception ex)
                {
                    fault = ex.GetType().Name + "  " + ex.Message;
                    Note(fault);
                }
                if (change.WaitOne(0)) continue;
                if (missing)
                {
                    lock (sync)
                    {
                        Transition(Life.Disconnected);
                        if (arrivalDuringScan) change.Set();
                    }
                    change.WaitOne(); // WM_DEVICECHANGE or explicit rescan
                }
                else if (options.Reconnect && ++failures <= 3)
                {
                    Transition(Life.Recovering, fault);
                    change.WaitOne(150 << (failures - 1));
                }
                else
                {
                    Transition(Life.Error, fault);
                    change.WaitOne();
                }
            }
        }

        void Stream(IInput device, ref int failures)
        {
            lock (sync) { state.Usb = true; state.Session++; }
            string backendError = null;
            if (create != null)
            {
                try
                {
                    pad = create();
                    pad.Open();
                }
                catch (Exception e)
                {
                    backendError = "XInput  " + e.Message;
                    Note(backendError);
                    var partial = pad;
                    pad = null;
                    partial?.Dispose();
                }
            }
            var packet = new byte[64];
            long window = Stopwatch.GetTimestamp();
            int count = 0, invalid = 0, stableWindows = 0;
            uint held = 0;
            bool first = true, armed = false, paused = false;
            bool awaitingAction=pad!=null && !pad.NeutralVerified;
            var reports=new SessionReports();
            var slider=new EnhancedSlider();
            long lastInputTick=0;
            int corrected=0;
            while (!change.WaitOne(0))
            {
                int n = device.Read(packet);
                long start = Stopwatch.GetTimestamp();
                if (change.WaitOne(0)) return;
                if (n == 0)
                {
                    slider.Reset();
                    lastInputTick = 0;
                    pad?.Send(default);
                    lock (sync)
                    {
                        if (!paused) { paused = true; Note("HID stream paused"); }
                        armed = false;
                        held = 0;
                        count = 0;
                        window = start;
                        state.Target = pad != null;
                        state.Output = default;
                        state.Slider = default;
                        state.Hz = 0;
                        state.Milliseconds = 0;
                        if (state.Input.Connected)
                        {
                            state.Input.Buttons = 0;
                            state.Input.LX = StockSlider.CenterX;
                            state.Input.LY = StockSlider.CenterY;
                            state.Input.RX = StockSlider.CenterX;
                            state.Input.RY = StockSlider.CenterY;
                        }
                    }
                    continue;
                }
                if (paused)
                {
                    paused = false;
                    Note("HID stream resumed");
                }
                var kind=reports.Read(packet,n,start,out var input);
                if (kind==ReportKind.Reply)
                {
                    lock (sync) { state.Replies++; recording?.Add(packet,n,start); }
                    continue;
                }
                bool valid=kind==ReportKind.Input;
                XUSB_REPORT output = default;
                if (valid)
                {
                    double dtMs = lastInputTick == 0 ? 8.0 : (start - lastInputTick) * 1000.0 / Stopwatch.Frequency;
                    lastInputTick = start;
                    var mapped = Mapper.Map(input, options, slider, dtMs);
                    if (pad != null) output = mapped;
                }
                else
                {
                    slider.Reset();
                    lastInputTick = 0;
                }
                pad?.Send(output);
                if (awaitingAction && (output.wButtons!=0 || output.bLeftTrigger!=0 || output.bRightTrigger!=0 ||
                    output.sThumbLX!=0 || output.sThumbLY!=0 || output.sThumbRX!=0 || output.sThumbRY!=0))
                    awaitingAction=false;
                double ms = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;

                lock (sync)
                {
                    state.Target = pad != null;
                    state.AwaitingAction=awaitingAction;
                    if (reports.Corrected!=corrected)
                    {
                        state.Corrected++;
                        corrected=reports.Corrected;
                    }
                    state.Length = n;
                    Buffer.BlockCopy(packet, 0, latest, 0, n);
                    recording?.Add(packet, n, start, pad != null && valid ? ms : 0);
                    state.Input = input;
                    state.Output = output;
                    state.Slider = slider.Telemetry;
                    state.Milliseconds = pad != null && valid ? ms : 0;
                    if (!valid)
                    {
                        armed = false;
                        held = 0;
                        state.Bad++;
                        if (++invalid == 1) Note("Rejected HID  length=" + n + " id=" + (n == 0 ? "-" : packet[0].ToString("X2")));
                        if (invalid >= 8) throw new InvalidDataException("8 invalid HID reports");
                        continue;
                    }
                    if (first)
                    {
                        Transition(backendError == null ? Life.Connected : Life.Error, backendError);
                        first = false;
                    }
                    invalid = 0;
                    state.Good++;
                    count++;
                    if (start - window >= Stopwatch.Frequency)
                    {
                        state.Hz = count * (double)Stopwatch.Frequency / (start - window);
                        count = 0;
                        window = start;
                        if (++stableWindows == 10) failures = 0;
                    }
                    // Learn only a complete single-bit press between two idle frames.
                    if (input.Buttons == 0)
                    {
                        if (armed && held != 0 && (held & (held - 1)) == 0)
                        {
                            state.Released = 0;
                            while ((held >>= 1) != 0) state.Released++;
                            state.Cycle++;
                        }
                        held = 0;
                        armed = true;
                    }
                    else held |= input.Buttons;
                }
            }
        }

        public void Dispose()
        {
            Shutdown();
            if (!worker.Join(2500)) { Note("Worker did not exit in 2500 ms"); return; }
            change.Dispose();
        }
    }
}

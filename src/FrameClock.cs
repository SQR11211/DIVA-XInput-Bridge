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
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace XInputBridge
{
    // Never queue a backlog behind a busy UI. No link to the HID worker.
    sealed class FrameClock : IDisposable
    {
        public const int Message = 0x8000 + 56;
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)]
        static extern SafeWaitHandle CreateWaitableTimerEx(IntPtr attributes,string name,uint flags,uint access);
        [DllImport("kernel32.dll")]
        static extern bool SetWaitableTimer(SafeWaitHandle timer,ref long due,int period,IntPtr callback,IntPtr arg,bool resume);
        [DllImport("user32.dll")]
        static extern bool PostMessage(IntPtr hwnd,int message,IntPtr w,IntPtr l);

        readonly AutoResetEvent changed=new AutoResetEvent(false);
        readonly EventWaitHandle timer=new EventWaitHandle(false,EventResetMode.AutoReset);
        readonly Thread thread;
        volatile bool active, stopped;
        volatile int rateHz = 60;
        IntPtr window;
        int posted;

        public FrameClock()
        {
            var handle=CreateWaitableTimerEx(IntPtr.Zero,null,2,0x100002);
            if(handle.IsInvalid) { handle.Dispose(); return; }
            timer.SafeWaitHandle=handle;
            thread=new Thread(Pump) { IsBackground=true, Name="Live display" };
            thread.Start();
        }

        public bool Running => thread!=null && thread.IsAlive;
        public bool Set(IntPtr hwnd, int hz = 60)
        {
            if(!Running) return false;
            window=hwnd;
            rateHz=hz>0?hz:60;
            active=hwnd!=IntPtr.Zero;
            changed.Set();
            return active;
        }
        public void Acknowledge() => Interlocked.Exchange(ref posted,0);

        void Pump()
        {
            var waits=new WaitHandle[]{changed,timer};
            while(!stopped)
            {
                if(!active) { changed.WaitOne(); continue; }
                long next=Stopwatch.GetTimestamp();
                while(active && !stopped)
                {
                    long step=Stopwatch.Frequency/rateHz;
                    long now=Stopwatch.GetTimestamp();
                    next+=step;
                    if(next<=now) next=now+step;
                    long due=-Math.Max(1,(next-now)*10000000/Stopwatch.Frequency);
                    if(!SetWaitableTimer(timer.SafeWaitHandle,ref due,0,IntPtr.Zero,IntPtr.Zero,false)) return;
                    if(WaitHandle.WaitAny(waits)==0) break;
                    var target=window;
                    if(target!=IntPtr.Zero && Interlocked.Exchange(ref posted,1)==0 &&
                        !PostMessage(target,Message,IntPtr.Zero,IntPtr.Zero)) Acknowledge();
                }
            }
        }
        public void Dispose()
        {
            stopped=true;
            changed.Set();
            thread?.Join();
            timer.Dispose();
            changed.Dispose();
        }
    }
}

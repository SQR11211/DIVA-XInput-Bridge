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
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace XInputBridge
{
    // Rolling signal history scope: muted raw LX/RX overlaid with bright processed output LX/RX.
    sealed class SliderScope : Control
    {
        const int Capacity = 140;
        readonly float[] rawL = new float[Capacity];
        readonly float[] rawR = new float[Capacity];
        readonly float[] outL = new float[Capacity];
        readonly float[] outR = new float[Capacity];
        readonly PointF[] pts = new PointF[Capacity];
        int head, count;
        bool hasData;
        int identical;

        readonly Pen grid = new Pen(Color.FromArgb(54, 68, 84), 1);
        readonly Pen divider = new Pen(Color.FromArgb(84, 102, 122), 1);
        readonly Pen rawPen = new Pen(Color.FromArgb(140, 158, 178), 1.5f);
        readonly Pen outLeftPen = new Pen(MainForm.Blue, 2.2f);
        readonly Pen outRightPen = new Pen(Color.FromArgb(139, 197, 63), 2.2f);
        readonly Brush textBrush = new SolidBrush(Color.FromArgb(167, 181, 197));
        readonly Font labelFont = new Font("Consolas", 11f, FontStyle.Regular, GraphicsUnit.Pixel);
        Bitmap backdrop;
        readonly NativeBackBuffer backdropDdb = new NativeBackBuffer();
        int viewWidth, viewHeight;
        internal Action<Rectangle> OnDirty;
        bool released;

        public SliderScope()
        {
            DoubleBuffered = ResizeRedraw = true;
            BackColor = MainForm.Well;
            AccessibleName = "Slider signal history scope";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !released)
            {
                released = true;
                backdrop?.Dispose();
                backdrop = null;
                backdropDdb.Dispose();
                grid.Dispose();
                divider.Dispose();
                rawPen.Dispose();
                outLeftPen.Dispose();
                outRightPen.Dispose();
                textBrush.Dispose();
                labelFont.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            SetViewport(ClientSize.Width, ClientSize.Height);
        }

        internal void SetViewport(int w, int h)
        {
            if (viewWidth == w && viewHeight == h) return;
            viewWidth = w;
            viewHeight = h;
            backdrop?.Dispose();
            backdrop = null;
            backdropDdb.Dispose();
        }

        public void Push(Snapshot s)
        {
            float rl = s.Input.Connected ? Clamp((s.Input.LX - StockSlider.CenterX) / 2048f) : 0f;
            float rr = s.Input.Connected ? Clamp((s.Input.RX - StockSlider.CenterX) / 2048f) : 0f;
            float ol = s.Target ? Clamp(s.Output.sThumbLX / 32767f) : s.Slider.LeftDir;
            float or_ = s.Target ? Clamp(s.Output.sThumbRX / 32767f) : s.Slider.RightDir;

            int last=(head+Capacity-1)%Capacity;
            if (count>0 && hasData==s.Input.Connected && rawL[last]==rl && rawR[last]==rr &&
                outL[last]==ol && outR[last]==or_)
            {
                if(identical>=Capacity) return;
                identical++;
            }
            else identical=1;
            rawL[head] = rl;
            rawR[head] = rr;
            outL[head] = ol;
            outR[head] = or_;
            head = (head + 1) % Capacity;
            if (count < Capacity) count++;
            hasData = s.Input.Connected;
            if (OnDirty != null)
            {
                if (viewWidth > 0 && viewHeight > 0) OnDirty(new Rectangle(0, 0, viewWidth, viewHeight));
            }
            else Invalidate();
        }

        static float Clamp(float v) => v < -1f ? -1f : (v > 1f ? 1f : v);

        protected override void OnPaint(PaintEventArgs e)
        {
            if (viewWidth != ClientSize.Width || viewHeight != ClientSize.Height)
                SetViewport(ClientSize.Width, ClientSize.Height);
            Render(e.Graphics, e.ClipRectangle);
        }

        internal void Render(Graphics g, Rectangle clipRect) => Render(g, clipRect, IntPtr.Zero, 0, 0);

        internal void Render(Graphics g, Rectangle clipRect, IntPtr hostHwnd, int originX, int originY)
        {
            int w = viewWidth > 0 ? viewWidth : ClientSize.Width;
            int h = viewHeight > 0 ? viewHeight : ClientSize.Height;
            if (w <= 4 || h <= 8) return;

            int padLeft = 36, padRight = 8, padY = 6;
            int plotW = Math.Max(10, w - padLeft - padRight);
            int halfH = (h - padY * 2) / 2;
            int topMid = padY + halfH / 2;
            int botMid = padY + halfH + halfH / 2;
            float amp = Math.Max(4f, halfH * 0.42f);

            if (hostHwnd != IntPtr.Zero && backdropDdb.Hdc == IntPtr.Zero && backdropDdb.Ensure(hostHwnd, w, h))
            {
                using (var bg = Graphics.FromHdc(backdropDdb.Hdc))
                {
                    bg.FillRectangle(BrushCache.Get(MainForm.Well), 0, 0, w, h);
                    bg.DrawLine(grid, padLeft, topMid, padLeft + plotW, topMid);
                    bg.DrawLine(grid, padLeft, botMid, padLeft + plotW, botMid);
                    bg.DrawLine(divider, padLeft, padY + halfH, padLeft + plotW, padY + halfH);
                    bg.DrawString("LX", labelFont, textBrush, 6, topMid - 6);
                    bg.DrawString("RX", labelFont, textBrush, 6, botMid - 6);
                }
            }
            else if (backdropDdb.Hdc == IntPtr.Zero && backdrop == null)
            {
                var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                try
                {
                    using (var bg = Graphics.FromImage(bmp))
                    {
                        bg.Clear(MainForm.Well);
                        bg.DrawLine(grid, padLeft, topMid, padLeft + plotW, topMid);
                        bg.DrawLine(grid, padLeft, botMid, padLeft + plotW, botMid);
                        bg.DrawLine(divider, padLeft, padY + halfH, padLeft + plotW, padY + halfH);
                        bg.DrawString("LX", labelFont, textBrush, 6, topMid - 6);
                        bg.DrawString("RX", labelFont, textBrush, 6, botMid - 6);
                    }
                    backdrop = bmp;
                }
                catch { bmp.Dispose(); throw; }
            }

            var clip = Rectangle.Intersect(clipRect, new Rectangle(0, 0, w, h));
            if (clip.IsEmpty) return;
            if (backdropDdb.Hdc != IntPtr.Zero)
                backdropDdb.PresentAt(g, originX + clip.X, originY + clip.Y, clip.Width, clip.Height, clip.X, clip.Y);
            else
                g.DrawImage(backdrop, clip, clip.X, clip.Y, clip.Width, clip.Height, GraphicsUnit.Pixel);

            if (count < 2) return;
            var oldMode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.HighSpeed;
            DrawTrace(g, rawL, rawPen, padLeft, plotW, topMid, amp);
            DrawTrace(g, rawR, rawPen, padLeft, plotW, botMid, amp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            DrawTrace(g, outL, outLeftPen, padLeft, plotW, topMid, amp);
            DrawTrace(g, outR, outRightPen, padLeft, plotW, botMid, amp);
            g.SmoothingMode = oldMode;

            if (!hasData)
                g.DrawString("—", labelFont, textBrush, padLeft + 6, padY);
        }

        void DrawTrace(Graphics g, float[] ring, Pen pen, int x0, int plotW, int midY, float amp)
        {
            int start = (head - count + Capacity) % Capacity;
            float step = (float)plotW / (Capacity - 1);
            int offset = Capacity - count;
            for (int i = 0; i < count; i++)
            {
                int idx = (start + i) % Capacity;
                pts[offset+i].X = x0 + (offset + i) * step;
                pts[offset+i].Y = midY - ring[idx] * amp;
            }
            // A zero-length prefix keeps the partial history right-aligned.
            for(int i=0;i<offset;i++) pts[i]=pts[offset];
            g.DrawLines(pen,pts);
        }
    }
}

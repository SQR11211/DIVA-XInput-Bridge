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
    sealed class PadView : Control
    {
        // Coordinates in the 646 x 382 front view. Only reported controls light up.
        static readonly Point[] Shell = {
            new Point(12,67), new Point(129,14), new Point(163,9), new Point(484,9),
            new Point(518,14), new Point(635,67), new Point(635,116), new Point(614,141),
            new Point(614,251), new Point(635,280), new Point(635,320), new Point(517,366),
            new Point(487,371), new Point(160,371), new Point(130,366), new Point(12,320),
            new Point(12,280), new Point(33,251), new Point(33,141), new Point(12,116)
        };
        static readonly Point[] CapturePanel = {
            new Point(255,152), new Point(281,99), new Point(365,99), new Point(391,152)
        };
        static readonly Point[] Cross = {
            new Point(218,87), new Point(236,87), new Point(236,104), new Point(253,104),
            new Point(253,122), new Point(236,122), new Point(236,139), new Point(218,139),
            new Point(218,122), new Point(201,122), new Point(201,104), new Point(218,104)
        };
        static readonly Point[] Arrows = {
            new Point(227,96), new Point(227,130), new Point(210,113), new Point(244,113)
        };

        SwitchProState input;
        readonly MappingOptions options;
        public PadView(MappingOptions o)
        {
            options = o;
            DoubleBuffered = ResizeRedraw = true;
            BackColor = MainForm.Well;
            AccessibleName = "PG-SW056   X   Y   B   A";
        }

        readonly Pen edge = new Pen(Color.FromArgb(101,122,146),2) { LineJoin=LineJoin.Round };
        readonly Pen inset = new Pen(Color.FromArgb(72,91,114),2);
        readonly Brush accent = new SolidBrush(MainForm.Blue), body = new SolidBrush(Color.FromArgb(44,57,73)),
            well = new SolidBrush(MainForm.Well), ink = new SolidBrush(MainForm.Ink),
            muted = new SolidBrush(Color.FromArgb(166,186,206));
        readonly Font small = new Font("Segoe UI",14,FontStyle.Bold,GraphicsUnit.Pixel);
        readonly Font letter = new Font("Segoe UI",55,FontStyle.Bold,GraphicsUnit.Pixel);
        readonly StringFormat format = new StringFormat { Alignment=StringAlignment.Center, LineAlignment=StringAlignment.Center };
        Bitmap panel;
        readonly NativeBackBuffer panelDdb = new NativeBackBuffer();
        readonly Bitmap[] highlights=new Bitmap[20];
        float scale;
        int left,top;
        bool released;

        protected override void Dispose(bool disposing)
        {
            if (disposing && !released)
            {
                released=true;
                ClearImages();
                edge.Dispose(); inset.Dispose(); accent.Dispose(); body.Dispose();
                well.Dispose(); ink.Dispose(); muted.Dispose();
                small.Dispose(); letter.Dispose(); format.Dispose();
            }
            base.Dispose(disposing);
        }

        void ClearImages()
        {
            panel?.Dispose();
            panel=null;
            panelDdb.Dispose();
            for(int i=0;i<highlights.Length;i++)
            {
                highlights[i]?.Dispose();
                highlights[i]=null;
            }
        }

        int viewWidth, viewHeight;
        internal Action<Rectangle> OnDirty;

        // Only the fitted illustration needs storage. Changing the side margins is free.
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            SetViewport(Width, Height);
        }
        internal void SetViewport(int w, int h)
        {
            viewWidth = w; viewHeight = h;
            if (w <= 0 || h <= 0) { scale = 0; return; }
            float fit=Math.Min(w/646f,h/382f);
            if (fit!=scale) { ClearImages(); scale=fit; }
            left=(w-(int)Math.Ceiling(646*scale))/2;
            top=(h-(int)Math.Ceiling(382*scale))/2;
        }
        void Dirty(Rectangle r)
        {
            if (OnDirty != null) OnDirty(r);
            else Invalidate(r);
        }
        Rectangle Pixels(int x,int y,int w,int h) => Rectangle.FromLTRB(
            left+(int)(x*scale)-2,top+(int)(y*scale)-2,
            left+(int)Math.Ceiling((x+w)*scale)+2,top+(int)Math.Ceiling((y+h)*scale)+2);

        static int X(int i) => i<4 ? 143+i*120 : i<8 ? Arrows[i-4].X :
            i<14 ? 435+(i-8)*29 : i<16 ? 79+(i-14)*75 : i==16 ? 580 : 323;
        Rectangle KeyArea(int i)
        {
            int x=X(i);
            if (i<4) return Pixels(x-54,233,108,108);
            if (i<8) return Pixels(x-11,Arrows[i-4].Y-11,22,22);
            if (i==17) return Pixels(252,96,142,59);
            if (i==14 || i==15) return Pixels(x-38,75,76,76);
            return Pixels(x-20,(i==16 ? 94 : 126)-16,40,32);
        }

        public void UpdatePad(SwitchProState s)
        {
            var old=input;
            input=s;
            if (scale<=0) return;
            uint diff=old.Buttons^s.Buttons;
            if (diff!=0)
                for (int i=0;i<options.Bits.Length;i++)
                    if ((diff & (1u<<options.Bits[i]))!=0) Dirty(KeyArea(i));
            bool connection=s.Connected!=old.Connected;
            if (connection || old.LX!=s.LX || old.LY!=s.LY) Dirty(KeyArea(14));
            if (connection || old.RX!=s.RX || old.RY!=s.RY) Dirty(KeyArea(15));
            if (connection || old.LX!=s.LX) Dirty(Pixels(60,179,260,20));
            if (connection || old.RX!=s.RX) Dirty(Pixels(326,179,260,20));
        }

        protected override void OnPaint(PaintEventArgs e) => Render(e.Graphics, e.ClipRectangle);

        internal void Render(Graphics g, Rectangle clipRect) => Render(g, clipRect, IntPtr.Zero, 0, 0);

        internal void Render(Graphics g, Rectangle clipRect, IntPtr hostHwnd, int originX, int originY)
        {
            if (scale<=0) return;
            if (panel==null)
            {
                var bitmap=new Bitmap((int)Math.Ceiling(646*scale),(int)Math.Ceiling(382*scale),
                    System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                try
                {
                    using (var surface=Graphics.FromImage(bitmap))
                    {
                        surface.Clear(MainForm.Well);
                        surface.ScaleTransform(scale,scale);
                        surface.SmoothingMode=SmoothingMode.AntiAlias;
                        DrawPanel(surface);
                    }
                    panel=bitmap;
                }
                catch { bitmap.Dispose(); throw; }
                if (hostHwnd != IntPtr.Zero && panelDdb.Ensure(hostHwnd, panel.Width, panel.Height))
                {
                    using (var pg = Graphics.FromHdc(panelDdb.Hdc))
                        pg.DrawImageUnscaled(panel, 0, 0);
                }
            }
            var clip=Rectangle.Intersect(clipRect,new Rectangle(left,top,panel.Width,panel.Height));
            if (clip.IsEmpty) return;
            if (panelDdb.Hdc != IntPtr.Zero)
                panelDdb.PresentAt(g, originX + clip.X, originY + clip.Y, clip.Width, clip.Height, clip.X - left, clip.Y - top);
            else
                g.DrawImage(panel,clip,clip.X-left,clip.Y-top,clip.Width,clip.Height,GraphicsUnit.Pixel);
            for (int i=0;i<18;i++)
            {
                bool down=input.Held(options.Bits[i]);
                if (!down && i!=14 && i!=15) continue;
                var area=KeyArea(i);
                if (!clip.IntersectsWith(area)) continue;
                bool stick=i==14 || i==15;
                int slot=stick && !down ? i+4 : i;
                if (highlights[slot]==null) highlights[slot]=Highlight(area,i,down);
                if (stick && input.Connected)
                    area.Offset((int)Math.Round(((i==14?input.LX:input.RX)-StockSlider.CenterX)*scale/146),
                        (int)Math.Round((StockSlider.CenterY-(i==14?input.LY:input.RY))*scale/146));
                g.DrawImageUnscaled(highlights[slot],area.Location);
            }
            if (!input.Connected) return;
            var saved=g.Save();
            g.TranslateTransform(left,top);
            g.ScaleTransform(scale,scale);
            for (int i=0;i<2;i++)
            {
                int x=190+i*266;
                int offset=((i==0 ? input.LX : input.RX)-StockSlider.CenterX)*128/2048;
                if (offset!=0 && clip.IntersectsWith(Pixels(x-130,179,260,20)))
                    g.FillRectangle(accent,x+Math.Min(0,offset),181,Math.Abs(offset),16);
            }
            g.Restore(saved);
        }

        // Transparent, tightly bounded sprites keep glyph rasterization off the hot path.
        Bitmap Highlight(Rectangle area,int i,bool down)
        {
            var image=new Bitmap(area.Width,area.Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            try
            {
                using (var g=Graphics.FromImage(image))
                {
                    g.TranslateTransform(left-area.Left,top-area.Top);
                    g.ScaleTransform(scale,scale);
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    if (i==14 || i==15)
                    {
                        int x=X(i);
                        g.FillEllipse(down?accent:body,x-20,93,40,40);
                        g.DrawEllipse(edge,x-20,93,40,40);
                        g.DrawString(i==14?"L":"R",small,down?well:ink,x,113,format);
                    }
                    else Key(g,i,down);
                }
                return image;
            }
            catch { image.Dispose(); throw; }
        }

        void Key(Graphics g,int i,bool down)
        {
            int x=X(i);
            Brush glyph=down?well:ink;
            if (i<4)
            {
                g.FillEllipse(down?accent:body,x-50,237,100,100);
                g.DrawEllipse(inset,x-50,237,100,100);
                g.DrawString(MappingOptions.FaceLegends[i],letter,glyph,x,285,format);
            }
            else if (i<8)
            {
                int y=Arrows[i-4].Y;
                if (down) g.FillRectangle(accent,x-8,y-8,16,16);
                g.DrawString(MappingOptions.Keys[i],small,down?well:muted,x,y,format);
            }
            else if (i==17)
            {
                g.FillPolygon(down?accent:well,CapturePanel);
                g.DrawPolygon(edge,CapturePanel);
                g.DrawString("Capture",small,glyph,x,126,format);
            }
            else
            {
                int y=i==16?94:126;
                g.FillEllipse(down?accent:well,x-13,y-13,26,26);
                g.DrawEllipse(edge,x-13,y-13,26,26);
                g.DrawString(i==16?"H":MappingOptions.Keys[i],small,glyph,x,y,format);
            }
        }

        void DrawPanel(Graphics g)
        {
            g.FillPolygon(body,Shell);
            g.DrawPolygon(edge,Shell);
            g.DrawLines(inset,new[]{new Point(14,84),new Point(130,34),new Point(163,30),
                new Point(484,30),new Point(517,34),new Point(633,84)});
            g.DrawLines(inset,new[]{new Point(14,307),new Point(136,350),new Point(164,354),
                new Point(482,354),new Point(510,350),new Point(633,307)});
            g.FillRectangle(well,315,7,16,6);
            g.FillRectangle(well,316,367,14,6);
            g.DrawString("PG-SW056",small,muted,323,54,format);


            for (int i=14;i<16;i++)
            {
                g.FillEllipse(well,X(i)-35,78,70,70);
                g.DrawEllipse(edge,X(i)-35,78,70,70);
            }
            g.FillPolygon(well,Cross);
            g.DrawPolygon(edge,Cross);
            // LED and the physical switch are landmarks only. No state is inferred.
            g.DrawEllipse(edge,393,115,23,23);
            g.DrawString("LED",small,muted,405,97,format);
            g.FillRectangle(well,509,88,45,17);
            g.DrawRectangle(edge,509,88,45,17);
            for(int x=517;x<553;x+=7) g.DrawLine(edge,x,91,x,102);
            g.DrawString("MODE",small,muted,531,73,format);

            // Shared axes only, never inferred touch cells.
            g.FillRectangle(well,57,159,532,60);
            g.DrawRectangle(edge,57,159,532,60);
            g.DrawLine(inset,323,162,323,216);
            g.DrawLine(edge,190,170,190,208);
            g.DrawLine(edge,456,170,456,208);
            for (int i=0;i<18;i++)
            {
                if (i<4)
                {
                    g.FillEllipse(well,X(i)-58,229,116,116);
                    g.DrawEllipse(edge,X(i)-58,229,116,116);
                }
                if (i!=14 && i!=15) Key(g,i,false);
            }
        }
    }
}

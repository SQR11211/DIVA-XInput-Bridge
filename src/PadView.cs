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
        public void UpdatePad(SwitchProState s)
        {
            if (s.Connected == input.Connected && s.Buttons == input.Buttons &&
                s.LX == input.LX && s.LY == input.LY && s.RX == input.RX && s.RY == input.RY) return;
            input = s;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float scale = Math.Min(Width/646f,Height/382f);
            if (scale <= 0) return;
            g.TranslateTransform((Width-646*scale)/2,(Height-382*scale)/2);
            g.ScaleTransform(scale,scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var edge = new Pen(Color.FromArgb(101,122,146),2) { LineJoin=LineJoin.Round })
            using (var inset = new Pen(Color.FromArgb(72,91,114),2))
            using (var accent = new SolidBrush(MainForm.Blue))
            using (var body = new SolidBrush(Color.FromArgb(44,57,73)))
            using (var well = new SolidBrush(MainForm.Well))
            using (var ink = new SolidBrush(MainForm.Ink))
            using (var muted = new SolidBrush(Color.FromArgb(166,186,206)))
            using (var small = new Font("Segoe UI",14,FontStyle.Bold,GraphicsUnit.Pixel))
            using (var letter = new Font("Segoe UI",55,FontStyle.Bold,GraphicsUnit.Pixel))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                bool On(int i) => input.Held(options.Bits[i]);
                g.FillPolygon(body,Shell);
                g.DrawPolygon(edge,Shell);
                g.DrawLines(inset,new[]{new Point(14,84),new Point(130,34),new Point(163,30),
                    new Point(484,30),new Point(517,34),new Point(633,84)});
                g.DrawLines(inset,new[]{new Point(14,307),new Point(136,350),new Point(164,354),
                    new Point(482,354),new Point(510,350),new Point(633,307)});
                g.FillRectangle(well,315,7,16,6);
                g.FillRectangle(well,316,367,14,6);
                g.DrawString("PG-SW056",small,muted,323,54,format);

                void Stick(int x,int a,int b,int index)
                {
                    g.FillEllipse(well,x-35,78,70,70);
                    g.DrawEllipse(edge,x-35,78,70,70);
                    float dx = input.Connected ? (a-StockSlider.CenterX)/146f : 0;
                    float dy = input.Connected ? (StockSlider.CenterY-b)/146f : 0;
                    g.FillEllipse(On(index)?accent:body,x-20+dx,93+dy,40,40);
                    g.DrawEllipse(edge,x-20+dx,93+dy,40,40);
                    g.DrawString(index==14?"L":"R",small,On(index)?well:ink,x+dx,113+dy,format);
                }
                Stick(79,input.LX,input.LY,14);
                Stick(154,input.RX,input.RY,15);
                g.FillPolygon(well,Cross);
                g.DrawPolygon(edge,Cross);
                for (int i=0; i<4; i++)
                {
                    var p=Arrows[i];
                    if (On(i+4)) g.FillRectangle(accent,p.X-8,p.Y-8,16,16);
                    g.DrawString(MappingOptions.Keys[i+4],small,On(i+4)?well:muted,p.X,p.Y,format);
                }

                g.FillPolygon(On(17)?accent:well,CapturePanel);
                g.DrawPolygon(edge,CapturePanel);
                g.DrawString("Capture",small,On(17)?well:ink,323,126,format);

                // LED and the physical switch are landmarks only. No state is inferred.
                g.DrawEllipse(edge,393,115,23,23);
                g.DrawString("LED",small,muted,405,97,format);
                g.FillRectangle(well,509,88,45,17);
                g.DrawRectangle(edge,509,88,45,17);
                for(int x=517;x<553;x+=7) g.DrawLine(edge,x,91,x,102);
                g.DrawString("MODE",small,muted,531,73,format);
                void Key(int x,int y,int idx,string label)
                {
                    g.FillEllipse(On(idx)?accent:well,x-13,y-13,26,26);
                    g.DrawEllipse(edge,x-13,y-13,26,26);
                    g.DrawString(label,small,On(idx)?well:ink,x,y,format);
                }
                Key(580,94,16,"H");
                for(int i=0;i<6;i++) Key(435+i*29,126,8+i,MappingOptions.Keys[8+i]);

                // One physical strip. Bars show two shared X axes, never sensor cells.
                g.FillRectangle(well,57,159,532,60);
                g.DrawRectangle(edge,57,159,532,60);
                g.DrawLine(inset,323,162,323,216);
                for (int i=0; i<2; ++i)
                {
                    int x=190+i*266;
                    g.DrawLine(edge,x,170,x,208);
                    int offset=((i==0 ? input.LX : input.RX)-StockSlider.CenterX)*128/2048;
                    if (input.Connected && offset!=0)
                        g.FillRectangle(accent,x+Math.Min(0,offset),181,Math.Abs(offset),16);
                }

                for (int i=0;i<4;i++)
                {
                    int x=143+i*120;
                    g.FillEllipse(well,x-58,229,116,116);
                    g.DrawEllipse(edge,x-58,229,116,116);
                    g.FillEllipse(On(i)?accent:body,x-50,237,100,100);
                    g.DrawEllipse(inset,x-50,237,100,100);
                    g.DrawString(MappingOptions.FaceLegends[i],letter,On(i)?well:ink,x,285,format);
                }
            }
        }
    }
}

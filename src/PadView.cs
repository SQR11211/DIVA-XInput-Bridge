using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace XInputBridge
{
    sealed class PadView : Control
    {
        SwitchProState input;
        readonly MappingOptions options;
        public PadView(MappingOptions o)
        {
            options = o;
            DoubleBuffered = ResizeRedraw = true;
            BackColor = MainForm.Well;
            AccessibleName = "PG-SW056";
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
            float scale = Math.Min(Width/646f,Height/372f);
            if (scale <= 0) return;
            g.TranslateTransform((Width-646*scale)/2,(Height-372*scale)/2);
            g.ScaleTransform(scale,scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var edge = new Pen(Color.FromArgb(94,113,135),2))
            using (var accent = new SolidBrush(MainForm.Blue))
            using (var body = new SolidBrush(Color.FromArgb(44,57,73)))
            using (var well = new SolidBrush(MainForm.Well))
            using (var ink = new SolidBrush(MainForm.Ink))
            using (var small = new Font("Segoe UI",14,FontStyle.Bold,GraphicsUnit.Pixel))
            using (var font = new Font("Segoe UI Symbol",42,GraphicsUnit.Pixel))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                bool On(int i) => input.Held(options.Bits[i]);
                void Shape(params Point[] points)
                {
                    g.FillPolygon(body,points);
                    g.DrawPolygon(edge,points);
                }
                Shape(new Point(12,67),new Point(130,14),new Point(162,10),new Point(484,10),
                    new Point(516,14),new Point(634,67),new Point(634,114),new Point(614,139),
                    new Point(614,251),new Point(634,278),new Point(634,318),new Point(507,363),
                    new Point(139,363),new Point(12,318),new Point(12,278),new Point(32,251),
                    new Point(32,139),new Point(12,114));
                g.DrawString("PG-SW056",small,ink,323,48,format);
                void Stick(int x,int a,int b,int index)
                {
                    g.FillEllipse(well,x-35,73,70,70);
                    g.DrawEllipse(edge,x-35,73,70,70);
                    float dx = input.Connected ? (a-2048)/146f : 0;
                    float dy = input.Connected ? (b-2032)/146f : 0;
                    g.FillEllipse(On(index) ? accent : body,x-20+dx,88+dy,40,40);
                    g.DrawEllipse(edge,x-20+dx,88+dy,40,40);
                    g.DrawString(index==14?"L":"R",small,On(index)?well:ink,x+dx,108+dy,format);
                }
                Stick(78,input.LX,input.LY,14);
                Stick(154,input.RX,input.RY,15);
                for (int i = 0; i < 4; i++)
                {
                    int x = 143+i*120;
                    g.FillEllipse(well,x-57,224,114,114);
                    g.DrawEllipse(edge,x-57,224,114,114);
                    g.FillEllipse(On(i) ? accent : body,x-48,233,96,96);
                    g.DrawEllipse(edge,x-48,233,96,96);
                    g.DrawString(MappingOptions.Keys[i],font,On(i)?well:ink,x,277,format);
                    g.DrawString("XYBA"[i].ToString(),small,On(i)?well:ink,x,313,format);
                    int px = 227 + (i==2?-19:i==3?19:0), py = 108 + (i==0?-19:i==1?19:0);
                    g.FillRectangle(On(i+4)?accent:well,px-9,py-9,18,18);
                }
                void Key(int x,int y,int idx,string label)
                {
                    g.FillEllipse(On(idx)?accent:well,x-15,y-15,30,30);
                    g.DrawString(label,small,On(idx)?well:ink,x,y,format);
                }
                Key(317,120,17,"C");
                Key(582,80,16,"H");
                for(int i=0;i<6;i++) Key(407+i*35,120,8+i,MappingOptions.Keys[8+i]);
                g.DrawString(options.Mode==1?"NORMAL":options.Mode==2?"ARCADE":"—",small,ink,521,80,format);
                for (int i=0; i<2; ++i)
                {
                    int x = 55+i*270;
                    g.FillRectangle(well,x,156,266,55);
                    g.DrawLine(edge,x+133,163,x+133,204);
                    int offset = ((i==0 ? input.LX : input.RX)-2048)*128/2048;
                    if (input.Connected)
                        g.FillRectangle(accent,x+133+Math.Min(0,offset),176,Math.Abs(offset),15);
                }
            }
        }
    }
}

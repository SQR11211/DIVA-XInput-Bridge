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
            float scale = Math.Min(Width/620f,Height/232f);
            if (scale <= 0) return;
            g.TranslateTransform((Width-620*scale)/2,(Height-232*scale)/2);
            g.ScaleTransform(scale,scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var edge = new Pen(Color.FromArgb(94,113,135),1.6f))
            using (var accent = new SolidBrush(MainForm.Blue))
            using (var body = new SolidBrush(Color.FromArgb(44,57,73)))
            using (var well = new SolidBrush(MainForm.Well))
            using (var ink = new SolidBrush(MainForm.Ink))
            using (var model = new Font("Segoe UI",14,GraphicsUnit.Pixel))
            using (var font = new Font("Segoe UI Symbol",25,GraphicsUnit.Pixel))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                var shell = new[] { new Point(34,12), new Point(586,12), new Point(601,27),
                    new Point(601,204),new Point(586,219),new Point(34,219),new Point(19,204),new Point(19,27) };
                g.FillPolygon(body,shell);
                g.DrawPolygon(edge,shell);
                bool On(int i) => input.Held(options.Bits[i]);
                void Stick(int x,int a,int b,int index)
                {
                    g.FillEllipse(well,x-23,24,46,46);
                    g.DrawEllipse(edge,x-23,24,46,46);
                    float dx = input.Connected ? (a-2048)/205f : 0;
                    float dy = input.Connected ? (b-2048)/205f : 0;
                    g.FillEllipse(On(index) ? accent : body,x-13+dx,34+dy,26,26);
                    g.DrawEllipse(edge,x-13+dx,34+dy,26,26);
                }
                Stick(110,input.LX,input.LY,14);
                Stick(510,input.RX,input.RY,15);
                g.FillRectangle(well,150,25,320,42);
                g.DrawString("PG-SW056",model,ink,310,46,format);
                for (int i = 0; i < 4; i++)
                {
                    int x = 145+i*110;
                    g.FillEllipse(well,x-45,116,90,90);
                    g.DrawEllipse(edge,x-45,116,90,90);
                    g.FillEllipse(On(i) ? accent : body,x-37,124,74,74);
                    g.DrawEllipse(edge,x-37,124,74,74);
                    g.DrawString(MappingOptions.Keys[i],font,On(i)?well:ink,x,160,format);
                    int px = 49 + new[]{0,0,-15,15}[i], py = 47 + new[]{-15,15,0,0}[i];
                    g.FillRectangle(On(i+4)?accent:well,px-7,py-7,14,14);
                    g.FillEllipse(On(i+8)?accent:well,550+21*(i%2),29+21*(i/2),16,16);
                }
                for (int i=0; i<2; ++i)
                {
                    int x = 43+i*270;
                    g.FillRectangle(well,x,83,264,18);
                    g.DrawLine(edge,x+132,83,x+132,101);
                    int offset = ((i==0 ? input.LX : input.RX)-2048)*128/2048;
                    if (input.Connected)
                        g.FillRectangle(accent,x+132+Math.Min(0,offset),88,Math.Abs(offset),8);
                }
            }
        }
    }
}


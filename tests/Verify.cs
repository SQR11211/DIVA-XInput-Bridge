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
using System.IO;
using System.Windows.Forms;
using XInputBridge;

// Separate from the shipping UI. Never injects an input or changes the user's profile.
internal sealed class Verify : Form
{
    readonly Label title = new Label { Dock=DockStyle.Top,Height=76,TextAlign=ContentAlignment.MiddleCenter };
    readonly Label info = new Label { Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter };
    readonly Button next = new Button { Dock=DockStyle.Bottom,Height=54,Text="開始 NORMAL" };
    readonly Timer timer = new Timer {Interval=40};
    readonly Bridge bridge;
    readonly string prefix;
    int mode, index;
    long cycle,session;
    bool active;
    string[] tasks = {"左搖桿上下左右，再放開","右搖桿上下左右，再放開","滑條左右各滑一次，再放開","四鍵快速連打，同按並長按 5 秒，再放開"};
    string Mode => mode==0?"NORMAL":"ARCADE";
    string Key => index<MappingOptions.Keys.Length?MappingOptions.PhysicalLabel(index):tasks[index-MappingOptions.Keys.Length];

    public Verify()
    {
        Text="DIVA  /  實機逐鍵記錄   ·   僅讀取";
        AutoScaleMode=AutoScaleMode.None;
        float scale;
        using (var g=CreateGraphics()) scale=g.DpiX/96f;
        int D(int n) => (int)Math.Round(scale*n);
        Font=new Font("Microsoft JhengHei UI",D(16),GraphicsUnit.Pixel);
        title.Font=new Font(Font.FontFamily,D(23),FontStyle.Bold,GraphicsUnit.Pixel);
        title.Height=D(86);
        next.Height=D(52);
        BackColor=Color.FromArgb(23,29,37);
        ForeColor=Color.White;
        next.BackColor=Color.FromArgb(33,102,152);
        next.FlatStyle=FlatStyle.Flat;
        var area=Screen.PrimaryScreen.WorkingArea;
        ClientSize=new Size(D(650),D(246));
        MinimumSize=new Size(Math.Min(area.Width,D(545)),Math.Min(area.Height,D(274)));
        StartPosition=FormStartPosition.Manual;
        Size=new Size(Math.Min(Width,area.Width),Math.Min(Height,area.Height));
        Location=new Point(area.Left+(area.Width-Width)/2,area.Top+(area.Height-Height)/2);
        Shown+=(s,e)=>{ TopMost=true; Activate(); };
        Controls.Add(info); Controls.Add(title); Controls.Add(next);
        prefix=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"verify-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-");
        bridge=new Bridge(new MappingOptions(),HidTransport.Find,null);
        next.Click+=(s,e)=>{
            if (mode==2) { Close(); return; }
            var snap=bridge.Read();
            if (!active)
            {
                if (!snap.Input.Connected) return;
                TopMost=false;
                active=true; index=0; cycle=snap.Cycle; session=snap.Session;
                bridge.Exchange(new Recording(Mode));
            }
            else Advance(index<MappingOptions.Keys.Length ? "skip" : "manual");
        };
        timer.Tick+=(s,e)=>Tick();
        timer.Start();
        FormClosed+=(s,e)=>{
            timer.Dispose();
            var rec=bridge.Exchange(null);
            bridge.Dispose();
            if (rec!=null) rec.Export(prefix+Mode+"-partial.csv");
        };
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg==0x219 && (m.WParam.ToInt64()==7 || m.WParam.ToInt64()==0x8000))
            bridge?.Arrived();
        base.WndProc(ref m);
    }

    void Advance(string result)
    {
        var snap=bridge.Read();
        File.AppendAllText(prefix+"labels.log",Mode+"  "+bridge.Recorded+"  "+Key+"  "+result+Environment.NewLine);
        cycle=snap.Cycle;
        if (++index==MappingOptions.Keys.Length+tasks.Length)
        {
            bridge.Exchange(null).Export(prefix+Mode+".csv");
            active=false;
            mode++;
        }
    }

    void Tick()
    {
        if (mode==2)
        {
            title.Text="記錄完成"; info.Text="CSV 與按鍵標記已存至測試程式旁。"; next.Text="結束"; return;
        }
        var s=bridge.Read();
        next.Enabled=s.Input.Connected;
        if (!active)
        {
            title.Text="請將實體開關切到 "+Mode;
            info.Text=s.Input.Connected?"請先放開所有按鍵。開始後依畫面提示逐一操作。\n每個模式最多約 120 秒，沒有該鍵可略過。":s.Error??"等待 USB 控制器";
            next.Text="開始 "+Mode;
            return;
        }
        if (s.Session!=session || bridge.Recorded>=15000)
        {
            bridge.Exchange(null).Export(prefix+Mode+"-partial-"+DateTime.Now.Ticks+".csv");
            active=false;
            return;
        }
        bool key=index<MappingOptions.Keys.Length;
        title.Text=Mode+"  /  "+(key?"按下並放開  ":"")+Key;
        info.Text=$"第 {index+1} / 22 項     ·     {bridge.Recorded} / 15000 筆\n"+
            (key?"僅按一鍵，放開後自動前進。大鍵由左至右為 X、Y、B、A。":"完成操作後按下方按鈕。");
        next.Text=key?"略過此鍵":"完成，下一項";
        if (s.Cycle!=cycle && key)
            Advance(s.Cycle==cycle+1 ? $"0x30 B{3+s.Released/8}.{s.Released%8} 0-1-0" : "ambiguous");
        cycle=s.Cycle;
    }
}

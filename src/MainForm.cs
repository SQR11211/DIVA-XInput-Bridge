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
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace XInputBridge
{
    sealed class MainForm : Form
    {
        static Color C(int n) => Color.FromArgb(255,Color.FromArgb(n));
        internal static readonly Color Blue=C(0x66c0f4), Ink=C(0xe5eaf0), Well=C(0x1c242e);
        static readonly Color Bg=C(0x171d25), Side=C(0x202731), Row=C(0x252f3c),
            Muted=C(0xa7b5c5), Live=C(0x8bc53f), Selection=C(0x364c62), Warning=C(0xffbc78);
        static readonly string[] Modes = {"—","NORMAL","ARCADE"};
        readonly string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"settings.ini");
        readonly Timer clock = new Timer();
        readonly NotifyIcon tray = new NotifyIcon { Icon=SystemIcons.Application,Text="DIVA XInput Bridge" };
        readonly Panel sidebar = new Panel { Dock=DockStyle.Left, BackColor=Side, AutoScroll=true };
        sealed class View : Panel
        {
            public Action<Snapshot> LiveInput, State, Numbers, Statistics, Packet;
            public Action LeavePage;
            public View() { Dock=DockStyle.Fill; AutoScroll=true; Visible=false; }
        }
        readonly View[] pages=new View[7];
        readonly Button[] navigation=new Button[7];
        View page;
        long nextFrame,nextNumbers,nextStats,nextPacket;
        Snapshot previous;
        bool firstUpdate,wasRunning;
        static readonly string[] LifeNames={"未連接","連接中","已連接","正在恢復","連線錯誤","正在結束"};
        static void ShowText(Control c,string text) { if (c.Text!=text) c.Text=text; }
        static void Tint(Control c,Color color) { if (c.ForeColor!=color) c.ForeColor=color; }
        readonly byte[] raw = new byte[64];
        readonly Font emphasis, heading, mono;
        readonly float scale;
        readonly Bridge bridge;
        bool suspended;
        readonly bool offline, monitor, noPaint;
        MappingOptions o;
        int position, selection;
        bool running, quitting, ready;
        string configError;
        Label status;
        Recording pending;
        string T(string zh,string en) => o.English ? en : zh;
        int D(int n) => (int)Math.Round(scale*n);
        string[] Titles => T("總覽|按鍵配置|觸控滑條|輸入測試|設定|診斷|關於",
            "Overview|Button layout|Touch slider|Input test|Settings|Diagnostics|About").Split('|');
        string LifeText(Life life) => o.English ? life.ToString() :
            LifeNames[(int)life];

        public MainForm(string[] args, float testScale=0)
        {
            offline=args.Contains("--no-hid");
            monitor=args.Contains("--no-vigem") || args.Contains("--no-output");
            noPaint=args.Contains("--no-paint");
            try { o = File.Exists(file) ? MappingOptions.Load(file) : new MappingOptions(); }
            catch (Exception e) { o = new MappingOptions {Auto=false}; configError=e.Message; }
            AutoScaleMode=AutoScaleMode.None;
            using (var g=CreateGraphics()) scale=testScale>0 ? testScale : g.DpiX/96f;
            Font=new Font("Microsoft JhengHei UI",D(15),GraphicsUnit.Pixel);
            emphasis=new Font(Font,FontStyle.Bold);
            heading=new Font(Font.FontFamily,D(21),FontStyle.Bold,GraphicsUnit.Pixel);
            mono=new Font("Consolas",D(14),GraphicsUnit.Pixel);
            Text="DIVA XInput Bridge";
            StartPosition=FormStartPosition.CenterScreen;
            BackColor=Bg; ForeColor=Ink;
            MinimumSize=new Size(D(800),D(500));
            ClientSize=new Size(D(1020),D(706));
            var work=Screen.FromControl(this).WorkingArea;
            if (testScale==0) Size=new Size(Math.Min(Width,work.Width),Math.Min(Height,work.Height));
            sidebar.Width=D(198);
            Controls.Add(sidebar);
            running=o.Auto && !offline;
            var initial=o.Copy();
            initial.Auto=running;
            bridge=new Bridge(initial,offline ? new Func<System.Threading.WaitHandle,IInput>(_=>null) : HidTransport.Find,
                monitor ? null : new Func<IOutput>(()=>new ViGEm.Pad()));
            if (configError!=null) bridge.Note(configError);
            tray.DoubleClick += (s,e)=>Restore();
            clock.Tick += (s,e)=>UpdateScreen();
            Navigate(0);
            ready=true;
            Shown += (s,e)=>{
                if (args.Contains("--min")) WindowState=FormWindowState.Minimized;
                if (WindowState!=FormWindowState.Minimized) clock.Start();
            };
            Resize += (s,e)=>{
                if (WindowState==FormWindowState.Minimized)
                {
                    clock.Stop();
                    if (o.Tray) { tray.Visible=true; Hide(); }
                }
                else if (Visible && !quitting && !clock.Enabled) { RefreshNow(); clock.Start(); }
            };
        }

        internal Snapshot Current => bridge.Read();
        internal void Restore()
        {
            Show(); WindowState=FormWindowState.Normal; Activate(); tray.Visible=false; RefreshNow(); clock.Start();
        }

        public void Quit()
        {
            quitting=true;
            bridge.Shutdown();
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!quitting && e.CloseReason==CloseReason.UserClosing && running && o.Tray)
            {
                e.Cancel=true;
                WindowState=FormWindowState.Minimized;
                return;
            }
            quitting=true;
            clock.Stop();
            bridge.Shutdown();
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && ready)
            {
                ready=false;
                clock.Dispose();
                tray.Visible=false;
                tray.ContextMenuStrip?.Dispose();
                tray.Dispose();
                bridge.Dispose();
                heading.Dispose(); emphasis.Dispose(); mono.Dispose(); Font.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void WndProc(ref Message m)
        {
            if (ready && !quitting)
            {
                long code=m.WParam.ToInt64();
                if (m.Msg==0x219 && (code==7 || code==0x8000)) bridge.Arrived();
                if (m.Msg==0x218 && (code==4 || code==18 || code==7) && suspended!=(code==4))
                {
                    suspended=code==4;
                    bridge.Suspend(suspended);
                }
            }
            base.WndProc(ref m);
        }

        void Safe(Action action)
        {
            try { action(); }
            catch (Exception e)
            {
                bridge.Note(e.Message);
                MessageBox.Show(this,e.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        }

        void Save()
        {
            bool hadError=configError!=null;
            bridge.Configure(o);
            Safe(()=>{
                if (configError!=null && File.Exists(file))
                    File.Copy(file,file+"."+DateTime.Now.ToString("yyyyMMddHHmmss")+".bak");
                o.Save(file);
                configError=null;
                if (hadError) BeginInvoke(new Action(()=>Rebuild(selection,true)));
            });
        }

        static void Empty(Control c)
        {
            while (c.Controls.Count>0) c.Controls[0].Dispose();
        }

        Label LabelOf(string text,Color color,Font font=null) => new Label {
            AutoEllipsis=true, Text=text, TextAlign=ContentAlignment.MiddleLeft,
            ForeColor=color, Font=font??Font, UseMnemonic=false, BackColor=Color.Transparent
        };

        Button ButtonOf(string caption,Action action,bool primary=false)
        {
            var b=new Button { Text=caption, FlatStyle=FlatStyle.Flat, BackColor=primary?C(0x216698):Selection,
                ForeColor=Ink, Cursor=Cursors.Hand, UseMnemonic=false, Font=emphasis };
            b.FlatAppearance.BorderSize=0;
            b.FlatAppearance.MouseOverBackColor=C(0x456481);
            b.Click+=(s,e)=>Safe(action);
            return b;
        }

        // Full width horizontal bands. Columns share unused space on resize.
        void Band(int h,Color color,int[] weights,params Control[] controls)
        {
            var row=new Panel { BackColor=color };
            row.SetBounds(D(26),D(position),Math.Max(D(480),page.ClientSize.Width-D(72)),D(h));
            row.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right;
            int gap=D(8), inset=color==Bg ? 0 : D(14);
            void LayoutColumns()
            {
                int x=inset, width=row.Width-inset*2-gap*(controls.Length-1);
                row.SuspendLayout();
                for (int i=0;i<controls.Length;i++)
                {
                    var c=controls[i];
                    int w=i==controls.Length-1 ? row.Width-inset-x : width*weights[i]/100;
                    int high=c is Button ? D(34) : c is ComboBox ? c.PreferredSize.Height : row.Height;
                    c.SetBounds(x,(row.Height-high)/2,Math.Max(1,w),high);
                    x+=w+gap;
                }
                row.ResumeLayout(false);
            }
            foreach (var c in controls) if (c is Label) c.BackColor=color;
            row.Controls.AddRange(controls);
            row.Resize+=(s,e)=>LayoutColumns();
            page.Controls.Add(row);
            LayoutColumns();
            position+=h+1;
        }

        void Line(string text,int h=38,Color? color=null) =>
            Band(h,Bg,null,LabelOf(text,color??Muted));
        void Section(string text)
        {
            position+=10;
            Band(36,Bg,null,LabelOf(text,Blue,emphasis));
        }
        Label Value(string name)
        {
            var v=LabelOf("—",Ink);
            Band(40,Row,new[]{40},LabelOf(name,Muted),v);
            return v;
        }
        void Actions(params Button[] buttons) =>
            Band(48,Bg,Enumerable.Repeat(100/buttons.Length,buttons.Length).ToArray(),buttons);
        void Toggle(string title,bool value,Action<bool> set)
        {
            var c=new CheckBox { Text="  "+title, Checked=value, Padding=new Padding(D(2),0,0,0),
                ForeColor=Ink, Cursor=Cursors.Hand };
            c.Click+=(s,e)=>Safe(()=>{set(c.Checked); Save();});
            Band(44,Row,null,c);
        }
        ComboBox Choice(string[] values,int index,Action<int> set)
        {
            var combo=new ComboBox { DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=D(22),DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,
                BackColor=Well, ForeColor=Ink, MaxDropDownItems=12 };
            combo.DrawItem+=(s,e)=>{
                if (e.Index<0) return;
                using (var fill=new SolidBrush((e.State & DrawItemState.Selected)!=0 ? Selection : Well))
                    e.Graphics.FillRectangle(fill,e.Bounds);
                TextRenderer.DrawText(e.Graphics,values[e.Index],Font,e.Bounds,Ink,TextFormatFlags.VerticalCenter|TextFormatFlags.Left);
            };
            combo.Items.AddRange(values);
            combo.SelectedIndex=index;
            combo.SelectionChangeCommitted+=(s,e)=>Safe(()=>set(combo.SelectedIndex));
            return combo;
        }

        void Sidebar()
        {
            sidebar.SuspendLayout();
            Empty(sidebar);
            var title=LabelOf("DIVA  /  XInput",Ink,emphasis);
            title.SetBounds(D(22),D(14),D(166),D(36));
            sidebar.Controls.Add(title);
            int y=63;
            var names=Titles;
            for (int i=0;i<names.Length;i++)
            {
                if (i==0 || i==4)
                {
                    var group=LabelOf(i==0?T("控制器","CONTROLLER"):T("系統","SYSTEM"),Muted);
                    group.SetBounds(D(22),D(y),D(150),D(33));
                    sidebar.Controls.Add(group);
                    y+=35;
                }
                int target=i;
                var btn=ButtonOf(names[i],()=>Navigate(target));
                btn.SetBounds(D(10),D(y),D(178),D(41));
                btn.TextAlign=ContentAlignment.MiddleLeft;
                btn.Padding=new Padding(D(17),0,0,0);
                navigation[i]=btn;
                btn.BackColor=Side;
                btn.Font=Font;
                sidebar.Controls.Add(btn);
                y+=43+(i==3?14:0);
            }
            status=LabelOf("",Muted);
            status.SetBounds(D(22),D(y+24),D(168),D(37));
            sidebar.Controls.Add(status);
            tray.ContextMenuStrip?.Dispose();
            var menu=new ContextMenuStrip();
            menu.Items.Add(T("顯示主視窗","Show"),null,(s,e)=>Restore());
            menu.Items.Add(T("結束","Quit"),null,(s,e)=>Quit());
            tray.ContextMenuStrip=menu;
            sidebar.ResumeLayout();
        }

        void SelectButton(int index,bool active)
        {
            var b=navigation[index];
            b.BackColor=active?Selection:Side;
            b.ForeColor=active?Blue:Ink;
            b.Font=active?emphasis:Font;
        }

        void Rebuild(int index,bool all=false)
        {
            for (int i=0;i<pages.Length;i++)
            {
                if (!all && i!=index) continue;
                pages[i]?.Dispose();
                pages[i]=null;
            }
            if (all) status=null;
            Navigate(index);
        }

        internal void Navigate(int index)
        {
            if (page!=null && page==pages[index]) return;
            SuspendLayout();
            try
            {
                if (status==null) Sidebar();
                if (page!=null && !page.IsDisposed)
                {
                    page.LeavePage?.Invoke();
                    page.Hide();
                    SelectButton(selection,false);
                }
                selection=index;
                SelectButton(index,true);
                if (pages[index]==null)
                {
                    page=pages[index]=new View { Size=new Size(ClientSize.Width-sidebar.Width,ClientSize.Height) };
                    page.SuspendLayout();
                    BuildPage(index);
                    Controls.Add(page);
                    page.BringToFront();
                    page.ResumeLayout();
                }
                else page=pages[index];
                page.Show();
                clock.Interval=index==0 || index==2 || index==3 ? 16 : index==1 ? 33 : index==5 ? 100 : 200;
                RefreshNow();
            }
            finally { ResumeLayout(); }
        }

        void BuildPage(int index)
        {
            var names=Titles;
            position=14;
            Band(48,Bg,null,LabelOf(names[index],Ink,heading));
            if (configError!=null) Line(T("設定載入失敗，已暫停自動啟動。","Profile error. Auto start paused. ")+configError,50,Warning);
            switch (index)
            {
                case 0: Overview(); break;
                case 1: LayoutPage(); break;
                case 2: Slider(); break;
                case 3: Test(); break;
                case 4: Settings(); break;
                case 5: Diagnostics(); break;
                case 6: About(); break;
            }
            page.AutoScrollMinSize=new Size(0,D(position+20));
        }

        void RefreshNow()
        {
            firstUpdate=true;
            nextFrame=nextNumbers=nextStats=nextPacket=0;
            UpdateScreen();
        }

        static bool Due(long now,ref long next,int hz)
        {
            if (now<next) return false;
            long step=Stopwatch.Frequency/hz;
            next=next==0 || now-next>=step ? now+step : next+step;
            return true;
        }

        void UpdateScreen()
        {
            if (quitting || WindowState==FormWindowState.Minimized) return;
            long now=Stopwatch.GetTimestamp();
            bool packet=page.Packet!=null && Due(now,ref nextPacket,10);
            var s=bridge.Read(packet?raw:null);
            bool changed=firstUpdate || wasRunning!=running || s.Life!=previous.Life;
            if (changed)
            {
                ShowText(status,"●  "+(running?LifeText(s.Life):T("已停止","Stopped")));
                Tint(status,s.Life==Life.Connected?Live:s.Life==Life.Error?Warning:Muted);
            }
            if (changed || s.Usb!=previous.Usb || s.Target!=previous.Target || s.Error!=previous.Error || s.AwaitingAction!=previous.AwaitingAction)
                page.State?.Invoke(s);
            if (page.LiveInput!=null && Due(now,ref nextFrame,60)) page.LiveInput(s);
            if (page.Numbers!=null && Due(now,ref nextNumbers,25)) page.Numbers(s);
            if (packet) page.Packet(s);
            if (page.Statistics!=null && Due(now,ref nextStats,4)) page.Statistics(s);
            previous=s;
            wasRunning=running;
            firstUpdate=false;
        }

        void Pad(int h)
        {
            var pad=new PadView(o);
            Band(h,Well,null,pad);
            if (!noPaint) page.LiveInput=s=>pad.UpdatePad(s.Input);
        }

        string Rate(Snapshot s) => s.Hz>0 ? s.Hz.ToString("F1")+" Hz" : "—";
        void Overview()
        {
            var action=ButtonOf("",()=>{running=!running; bridge.Enable(running);},true);
            action.Enabled=!offline;
            Band(52,Bg,new[]{67},LabelOf("iPega PG-SW056",Ink,emphasis),action);
            Pad(267);
            Line(T("橫條顯示 LX / RX 軸偏移，無法區分觸碰和搖桿。","Bars show LX / RX deflection. Sticks and touch share these axes."),40);
            var usb=Value(T("USB 連接","USB device"));
            var x=Value(T("虛擬控制器","Virtual controller"));
            var driver=Value(T("輸出驅動","Output driver"));
            var mode=Value(T("滑條  ·  手動標記","Slider  ·  manual label"));
            var hz=Value(T("HID 回報率","HID report rate"));
            var detail=LabelOf("",Warning);
            Band(48,Bg,null,detail);
            page.State=s=>{
                ShowText(mode,"Stock   /   "+Modes[o.Mode]);
                ShowText(action,running?T("停止轉譯","Stop"):T("啟動轉譯","Start"));
                ShowText(usb,s.Usb ? "057E:2009   /   Switch HID" : T("未連接","Disconnected"));
                Tint(usb,s.Usb?Live:Muted);
                ShowText(x,s.Target?"Xbox 360   /   XInput":monitor?T("僅監視","Monitor only"):T("未掛載","Not attached"));
                ShowText(driver,"ViGEmBus   /   "+(s.Target?T("已連線","Connected"):T("未連線","Offline")));
                Tint(detail,s.Error==null && !s.AwaitingAction?Muted:Warning);
                ShowText(detail,s.Error??(s.AwaitingAction ?
                    T("啟動遊戲前請按放一個大鍵，讓 XInput 更新初始軸值。","Before playing, press and release a face button to sync XInput axes.") :
                    T("若遊戲重複輸入，請停用該遊戲的 Steam Input。","For duplicate inputs, disable Steam Input for this game.")));
            };
            double rate=-1;
            page.Statistics=s=>{ if (rate!=s.Hz) { rate=s.Hz; ShowText(hz,Rate(s)); } };
        }

        void ProfileFile(bool save)
        {
            using (FileDialog dialog=save ? (FileDialog)new SaveFileDialog() : new OpenFileDialog())
            {
                dialog.Filter="DIVA profile|*.ini";
                dialog.FileName="DIVA.ini";
                if (dialog.ShowDialog(this)!=DialogResult.OK) return;
                if (save) o.Save(dialog.FileName);
                else { o=MappingOptions.Load(dialog.FileName); Save(); Rebuild(1,true); }
            }
        }

        static string Bit(int bit) => "B"+(3+bit/8)+"."+bit%8;
        void LayoutPage()
        {
            var standard=new MappingOptions();
            var profile=LabelOf("",Muted);
            void UpdateName()
            {
                bool custom=!standard.Map.SequenceEqual(o.Map) || !standard.Bits.SequenceEqual(o.Bits);
                ShowText(profile,(custom?T("自訂","Custom"):T("預設","Default"))+T("   /   如需更改來源，選擇辨識後，單獨按下並放開該鍵。",
                    "   /   To change a source, choose Learn, press one key and release."));
            }
            UpdateName();
            Band(42,Bg,null,profile);
            Actions(ButtonOf(T("交換 ○ / ×","Swap ○ / ×"),()=>{
                int a=o.Map[2]; o.Map[2]=o.Map[3]; o.Map[3]=a; Save(); Rebuild(1);
            }),ButtonOf(T("還原預設","Reset keys"),()=>{o.Bits=standard.Bits;o.Map=standard.Map;Save();Rebuild(1);}),
            ButtonOf(T("匯入","Import"),()=>ProfileFile(false)),ButtonOf(T("匯出","Export"),()=>ProfileFile(true)));
            int learning=-1;
            long cycle=0,session=0;
            var prompt=LabelOf("",Blue);
            Band(38,Bg,null,prompt);
            var keys=new List<Label>();
            var learn=new List<Button>();
            // One keyboard-accessible menu instead of creating 18 native combo boxes.
            var targets=new ContextMenuStrip { ShowImageMargin=false, ShowCheckMargin=true, Font=Font };
            page.Disposed+=(s,e)=>targets.Dispose();
            var choices=new Button[o.Bits.Length];
            int editing=-1;
            for(int i=0;i<MappingOptions.Targets.Length;i++)
            {
                int target=i;
                targets.Items.Add(MappingOptions.Targets[i],null,(s,e)=>Safe(()=>{
                    if (editing<0 || o.Map[editing]==target) return;
                    o.Map[editing]=target;
                    ShowText(choices[editing],MappingOptions.Targets[target]);
                    Save();
                    UpdateName();
                    Tint(prompt,Live);
                    ShowText(prompt,T("已套用自訂配置","Custom mapping applied"));
                }));
            }
            int[] widths={23,23,30};
            Band(36,Well,widths,LabelOf(T("實體鍵","Button"),Muted),LabelOf("HID",Muted),LabelOf("XInput",Muted),LabelOf(T("來源","Source"),Muted));
            for(int i=0;i<o.Bits.Length;i++)
            {
                int k=i;
                var name=LabelOf(MappingOptions.PhysicalLabel(k),Ink,emphasis);
                keys.Add(name);
                var detect=ButtonOf(T("辨識","Learn"),()=>{
                    var snap=bridge.Read();
                    learning=learning==k?-1:k; prompt.ForeColor=Blue;
                    cycle=snap.Cycle; session=snap.Session;
                });
                learn.Add(detect);
                var combo=choices[k]=ButtonOf(MappingOptions.Targets[o.Map[k]],()=>{
                    editing=k;
                    for(int j=0;j<targets.Items.Count;j++)
                        ((ToolStripMenuItem)targets.Items[j]).Checked=j==o.Map[k];
                    targets.MinimumSize=new Size(choices[k].Width,0);
                    targets.Show(choices[k],0,choices[k].Height);
                });
                combo.AccessibleName=MappingOptions.PhysicalLabel(k)+"  XInput";
                combo.Font=Font;
                combo.BackColor=Well;
                combo.TextAlign=ContentAlignment.MiddleLeft;
                combo.Padding=new Padding(D(7),0,D(16),0);
                combo.Paint+=(sender,e)=>TextRenderer.DrawText(e.Graphics,"▾",Font,combo.ClientRectangle,Blue,
                    TextFormatFlags.Right|TextFormatFlags.VerticalCenter);
                combo.KeyDown+=(sender,e)=>{
                    if (e.KeyCode==Keys.Down || e.KeyCode==Keys.F4) { combo.PerformClick(); e.Handled=true; }
                };
                Band(44,Row,widths,name,LabelOf(Bit(o.Bits[k]),Muted,mono),combo,detect);
            }
            int shown=-2;
            page.LeavePage=()=>{learning=-1; shown=-2; Tint(prompt,Blue);};
            page.LiveInput=s=>{
                if (!s.Input.Connected || session!=s.Session) learning=-1;
                bool update=firstUpdate || shown!=learning || previous.Input.Connected!=s.Input.Connected || previous.Usb!=s.Usb;
                if (update || previous.Input.Buttons!=s.Input.Buttons)
                    for(int k=0;k<keys.Count;k++)
                    {
                        Tint(keys[k],s.Input.Held(o.Bits[k])?Live:Ink);
                        if (!update) continue;
                        if (learn[k].Enabled!=s.Input.Connected) learn[k].Enabled=s.Input.Connected;
                        ShowText(learn[k],learning==k?T("取消","Cancel"):T("辨識","Learn"));
                    }
                shown=learning;
                if (learning<0)
                {
                    if (update && prompt.ForeColor==Blue) ShowText(prompt,s.Usb ? T("選擇要辨識的按鍵","Select a key to learn") : T("請先連接控制器","Connect the controller first"));
                    return;
                }
                if (update) ShowText(prompt,T("請按下並放開  ","Press and release  ")+MappingOptions.PhysicalLabel(learning));
                if (s.Cycle==cycle) return;
                int index=learning;
                learning=-1;
                int old=Array.IndexOf(o.Bits,s.Released);
                string message=MappingOptions.PhysicalLabel(index)+"  ←  "+Bit(s.Released);
                if (old>=0 && old!=index) message+=T("   交換來源  ","   Swap with  ")+MappingOptions.PhysicalLabel(old);
                BeginInvoke(new Action(()=>{
                    if (selection!=1 || quitting) return;
                    if (MessageBox.Show(this,message,Text,MessageBoxButtons.OKCancel)==DialogResult.OK)
                    {
                        o.Bind(index,s.Released);
                        bridge.Note(Modes[o.Mode]+"  "+MappingOptions.PhysicalLabel(index)+"  0x30 "+Bit(s.Released)+"  0→1→0");
                        Save();
                    }
                    Rebuild(1);
                }));
            };
        }

        void Axes()
        {
            var rawAxes=Value(T("解析軸  L / R","Parsed axes  L / R"));
            var output=Value(T("送出軸  L / R","Sent axes  L / R"));
            rawAxes.Font=output.Font=mono;
            Snapshot last=default;
            page.Numbers=s=>{
                var a=s.Input; var b=s.Output;
                var p=last.Input; var q=last.Output;
                if (firstUpdate || a.Connected!=p.Connected || a.LX!=p.LX || a.LY!=p.LY || a.RX!=p.RX || a.RY!=p.RY)
                    ShowText(rawAxes,a.Connected?$"{a.LX,4} {a.LY,4}   /  {a.RX,4} {a.RY,4}":"—");
                if (firstUpdate || s.Target!=last.Target || b.sThumbLX!=q.sThumbLX || b.sThumbLY!=q.sThumbLY ||
                    b.sThumbRX!=q.sThumbRX || b.sThumbRY!=q.sThumbRY)
                    ShowText(output,s.Target?$"{b.sThumbLX,6} {b.sThumbLY,6} / {b.sThumbRX,6} {b.sThumbRY,6}":"—");
                last=s;
            };
        }

        void Slider()
        {
            Line(T("Stock  ·  保留原廠雙軸訊號。滑條與實體搖桿共用軸，無獨立觸控區資料。",
                "Stock  ·  Shared axes. Individual touch regions are unavailable."),44);
            Pad(230);
            Axes();
            Section(T("硬體模式","Hardware mode"));
            Band(46,Row,new[]{55},LabelOf(T("實體開關位置（手動標記）","Switch position (manual label)"),Ink),
                Choice(Modes,o.Mode,v=>{o.Mode=v; Save();}));
            Line(T("NORMAL 左右半區對應雙軸，ARCADE 由硬體判定方向。此標記只供紀錄。",
                "NORMAL uses two halves. ARCADE direction comes from hardware. Label only."),53);
            Section(T("軸映射","Axis mapping"));
            Band(44,Row,new[]{55},LabelOf(T("徑向死區","Radial dead zone"),Ink),
                Choice(Enumerable.Range(0,31).Select(i=>i+"%").ToArray(),(int)Math.Round(o.Deadzone*100),
                    v=>{o.Deadzone=v/100.0; Save();}));
            Toggle(T("反轉 Y 軸","Invert Y axes"),o.InvertY,v=>o.InvertY=v);
            Toggle(T("交換左右搖桿","Swap sticks"),o.SwapSticks,v=>o.SwapSticks=v);
            Toggle(T("啟用右搖桿輸出","Enable right stick output"),o.SliderToRightStick,v=>o.SliderToRightStick=v);
        }

        void Test()
        {
            Pad(245);
            Axes();
            var pressed=Value(T("實體按鍵（依配置）","Physical (profile)"));
            var parsed=Value(T("解析結果","Parsed bits"));
            var sent=Value(T("虛擬按鍵","Virtual buttons"));
            var recent=Value(T("最近放開的單鍵","Last single release"));
            Line(T("綠色代表按下，灰色代表放開。按鍵名稱依目前配置顯示。","Green means pressed. Grey means released. Labels follow your profile."),42);
            var labels=new List<Label>();
            for (int i=0;i<18;i+=6)
            {
                var cells=Enumerable.Range(i,6).Select(k=>LabelOf(MappingOptions.PhysicalLabel(k),Muted,emphasis)).ToArray();
                labels.AddRange(cells);
                Band(38,Row,new[]{16,16,16,16,16},cells);
            }
            Snapshot last=default;
            var names=new List<string>(24);
            var physical=Enumerable.Range(0,o.Bits.Length).Select(MappingOptions.PhysicalLabel).ToArray();
            var bits=Enumerable.Range(0,24).Select(Bit).ToArray();
            string Summary() => names.Count==0?T("全部放開","Released"):string.Join("   ",names);
            page.Numbers+=s=>{
                if (firstUpdate || last.Input.Buttons!=s.Input.Buttons || last.Input.Connected!=s.Input.Connected)
                {
                    names.Clear();
                    for(int i=0;i<labels.Count;i++)
                    {
                        bool held=s.Input.Held(o.Bits[i]);
                        Tint(labels[i],held?Live:Muted);
                        if (held) names.Add(physical[i]);
                    }
                    ShowText(pressed,s.Input.Connected?Summary():"—");
                    names.Clear();
                    for(int i=0;i<bits.Length;i++) if(s.Input.Held(i)) names.Add(bits[i]);
                    ShowText(parsed,s.Input.Connected?Summary():"—");
                }
                var a=s.Output; var b=last.Output;
                if (firstUpdate || last.Target!=s.Target || a.wButtons!=b.wButtons ||
                    a.bLeftTrigger!=b.bLeftTrigger || a.bRightTrigger!=b.bRightTrigger)
                {
                    names.Clear();
                    for(int i=0;i<MappingOptions.Targets.Length;i++)
                        if(Mapper.Active(a,i)) names.Add(MappingOptions.Targets[i]);
                    ShowText(sent,s.Target?Summary():"—");
                }
                if (firstUpdate || s.Cycle!=last.Cycle) ShowText(recent,s.Cycle==0?"—":Bit(s.Released)+"   ·   #"+s.Cycle);
                last=s;
            };
        }

        const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
        string Startup => "\""+Application.ExecutablePath+"\" --min";
        void Settings()
        {
            Section(T("啟動與連線","Startup and connection"));
            Toggle(T("啟動時自動連接","Connect on launch"),o.Auto,v=>o.Auto=v);
            Toggle(T("自動重連與熱插拔","Reconnect on device arrival"),o.Reconnect,v=>o.Reconnect=v);
            Toggle(T("最小化至系統匣，運行時關閉視窗也收至系統匣","Minimize to tray and keep running on close"),o.Tray,v=>o.Tray=v);
            Safe(()=>{
                bool enabled=(string)Registry.GetValue(@"HKEY_CURRENT_USER\"+RunKey,Text,null)==Startup;
                Toggle(T("登入 Windows 時啟動","Launch at Windows sign-in"),enabled,v=>{
                    try
                    {
                        using(var key=Registry.CurrentUser.CreateSubKey(RunKey))
                        {
                            if (v) key.SetValue(Text,Startup);
                            else if ((string)key.GetValue(Text)==Startup) key.DeleteValue(Text,false);
                        }
                    }
                    finally { BeginInvoke(new Action(()=>Rebuild(4))); }
                });
            });
            Band(46,Row,new[]{45},LabelOf(T("介面語言","Language"),Ink),
                Choice(new[]{"繁體中文","English"},o.English?1:0,v=>{
                    o.English=v==1; Save(); BeginInvoke(new Action(()=>Rebuild(4,true)));
                }));
            Section(T("輸出後端","Output backend"));
            Value(T("虛擬手把","Virtual gamepad")).Text="ViGEmBus   /   Xbox 360";
            Toggle(T("啟用 LT / RT 數位扳機","Enable digital LT / RT"),o.TriggerFromZLZR,v=>o.TriggerFromZLZR=v);
            var rescan=ButtonOf(T("重新連接","Reconnect"),()=>{running=true;bridge.Enable(true);});
            rescan.Enabled=!offline;
            Actions(rescan,ButtonOf(T("驅動下載頁","Driver releases"),
                ()=>Process.Start("https://github.com/nefarius/ViGEmBus/releases")),ExportLog());
            Line(T("安裝或修復 ViGEmBus 後請重新連接。","Reconnect after installing or repairing ViGEmBus."));
            Actions(ButtonOf(T("停止並結束程式","Stop and exit"),Quit));
        }

        Button ExportLog() => ButtonOf(T("匯出日誌","Export log"),()=>{
            using (var dialog=new SaveFileDialog{ Filter="Log|*.log", FileName="DIVA.log" })
                if (dialog.ShowDialog(this)==DialogResult.OK) File.WriteAllText(dialog.FileName,bridge.Log);
        });

        void Diagnostics()
        {
            var info=Value(T("回報 ID / 長度 / 頻率","ID / bytes / rate"));
            var counts=Value(T("有效 / 回覆 / 錯誤 / 校正","Valid / ACK / bad / adjusted"));
            var latency=Value(T("解析至送出（最近一筆）","Parse to send (last)"));
            Section(T("原始封包","Raw HID report"));
            var hex=LabelOf("",Muted,mono);
            Band(106,Well,null,hex);
            var record=ButtonOf("",()=>{
                if (bridge.Recorded<0 && pending==null)
                {
                    bridge.Exchange(new Recording(o.Mode==0?"Unspecified":Modes[o.Mode]));
                    return;
                }
                if (pending==null) pending=bridge.Exchange(null);
                using(var d=new SaveFileDialog { Filter="Raw CSV|*.csv",FileName="DIVA-"+pending.Mode+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".csv" })
                    if (d.ShowDialog(this)==DialogResult.OK) { pending.Export(d.FileName); pending=null; }
            },true);
            Actions(record,ExportLog());
            Line(T("擷取上限 15,000 筆。請先標記硬體模式，結束前儲存 CSV。","Limit 15,000 reports. Set the hardware label first. Save before exit."),42);
            Section(T("連線紀錄","Connection log"));
            var log=new TextBox { Multiline=true, ReadOnly=true, BorderStyle=BorderStyle.None,
                BackColor=Well, ForeColor=Ink, ScrollBars=ScrollBars.Vertical,Font=mono };
            Band(175,Well,null,log);
            int length=-1,revision=-1;
            var previousRaw=new byte[64];
            var digits=new char[64*3+4];
            const string alphabet="0123456789ABCDEF";
            page.Packet=s=>{
                bool changed=length!=s.Length;
                for (int i=0;!changed && i<s.Length;i++) changed=previousRaw[i]!=raw[i];
                if (!changed) return;
                int at=0;
                length=s.Length;
                for (int i=0;i<length;i++)
                {
                    if (i>0 && i%16==0) { digits[at++]='\r'; digits[at++]='\n'; }
                    else if (i>0) digits[at++]=' ';
                    byte b=previousRaw[i]=raw[i];
                    digits[at++]=alphabet[b>>4];
                    digits[at++]=alphabet[b&15];
                }
                ShowText(hex,new string(digits,0,at));
            };
            Snapshot last=default;
            byte id=0;
            page.Statistics=s=>{
                if (firstUpdate || length!=last.Length || id!=raw[0] || last.Hz!=s.Hz)
                    ShowText(info,length==0?"—":"0x"+raw[0].ToString("X2")+"   /   "+length+"   /   "+Rate(s));
                if (firstUpdate || last.Good!=s.Good || last.Replies!=s.Replies || last.Bad!=s.Bad || last.Corrected!=s.Corrected)
                    ShowText(counts,$"{s.Good}   /   {s.Replies}   /   {s.Bad}   /   {s.Corrected}");
                if (firstUpdate || last.Target!=s.Target || last.Input.Connected!=s.Input.Connected || last.Milliseconds!=s.Milliseconds)
                    ShowText(latency,s.Target && s.Input.Connected?s.Milliseconds.ToString("F4")+" ms":"—");
                last=s;
                last.Length=length;
                id=raw[0];
                int n=bridge.Recorded;
                bool enabled=n>=0 || pending!=null || s.Usb;
                if (record.Enabled!=enabled) record.Enabled=enabled;
                ShowText(record,pending!=null?T("儲存 CSV","Save CSV"):n<0?T("開始擷取","Record HID"):T("停止並儲存  ","Stop and save  ")+n);
                int current=bridge.LogRevision;
                if (current==revision) return;
                revision=current;
                string history=bridge.Log;
                log.Text=history;
                log.SelectionStart=history.Length;
                log.ScrollToCaret();
            };
        }

        void About()
        {
            Section("DIVA XInput Bridge   /   v1.0.0");
            Line(T("Project DIVA 專用 Windows x64 控制器轉譯工具。",
                "Windows x64 controller bridge for Project DIVA."));
            Value(T("目標機型","Target model")).Text="iPega PG-SW056";
            Value(T("主機板","Board")).Text="BM-945(SW056)-V1.1";
            Value(T("執行環境","Runtime")).Text=".NET Framework 4.8   /   WinForms";
            Section(T("自由軟體授權","Free software license"));
            Line("Copyright (c) 2026 DIVA XInput Bridge copyright holder.",48);
            Line("GNU GPL v3.0 or later   /   GPL-3.0-or-later");
            Line(T("可依 GPL 條款修改及再散布。本程式不提供擔保。全文見 LICENSE。",
                "You may modify and redistribute under the GPL. No warranty. See LICENSE."),58);
            Line(T("本程式與硬體及遊戲廠商無隸屬關係。第三方資訊請參閱隨附聲明。",
                "Independent project. See bundled third-party notices."),54);
        }
    }
}

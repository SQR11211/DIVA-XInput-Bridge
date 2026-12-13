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
        string SliderEngineName(int m) => m == 1 ? T("Enhanced (NORMAL)", "Enhanced (NORMAL)","Enhanced NORMAL")
            : m == 2 ? T("Enhanced (ARCADE)", "Enhanced (ARCADE)","Enhanced ARCADE") : "Stock";
        string SideStateText(SliderSideState s)
        {
            switch (s)
            {
                case SliderSideState.Touched: return T("觸碰", "Touch","タッチ");
                case SliderSideState.SlideLeft: return T("← 左滑", "← Left","← 左");
                case SliderSideState.SlideRight: return T("右滑 →", "Right →","右 →");
                case SliderSideState.StickPass: return T("搖桿直通", "Stick","スティック");
                default: return T("待機", "Idle","待機");
            }
        }
        readonly string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"settings.ini");
        FrameClock frames;
        bool paced;
        readonly Timer clock = new Timer();
        NotifyIcon tray;
        readonly Panel sidebar = new Panel { Dock=DockStyle.Left, BackColor=Side, AutoScroll=true };
        sealed class View : Panel
        {
            public Action<Snapshot> LiveInput, State, Numbers, Statistics, Packet;
            public Action LeavePage;
            readonly List<Action<Graphics,Rectangle>> painters=new List<Action<Graphics,Rectangle>>();
            readonly List<Label> captions=new List<Label>();
            readonly ToolTip tips=new ToolTip();
            Label hover;

            public View()
            {
                Dock=DockStyle.Fill;
                AutoScroll=true;
                Visible=false;
                BackColor=Bg;
                ResizeRedraw=true;
            }
            public void AddBand(Rectangle initial, Color color, int inset, int gap, int[] weights, Control[] cells)
            {
                var bounds=initial;
                void LayoutCells()
                {
                    bounds.Width=Math.Max(1,ClientSize.Width-initial.X*2-gap*2);
                    int x=bounds.Left+inset, width=bounds.Width-inset*2-gap*(cells.Length-1);
                    for(int i=0;i<cells.Length;i++)
                    {
                        var c=cells[i];
                        int w=i==cells.Length-1?bounds.Right-inset-x:width*weights[i]/100;
                        int h=c is Button?gap*4+gap/4:c is ComboBox?c.Height:bounds.Height;
                        var pos=c is Label?Point.Empty:AutoScrollPosition;
                        c.SetBounds(x+pos.X,bounds.Y+(bounds.Height-h)/2+pos.Y,Math.Max(1,w),h);
                        x+=gap+w;
                    }
                }
                foreach(var c in cells)
                {
                    if(c is Label label)
                    {
                        captions.Add(label);
                        void Dirty(object sender,EventArgs args)
                        {
                            if(!Visible) return;
                            var area=label.Bounds;
                            area.Offset(AutoScrollPosition);
                            Invalidate(area);
                        }
                        label.TextChanged+=Dirty;
                        label.ForeColorChanged+=Dirty;
                    }
                    else
                    {
                        if(c is CheckBox) c.BackColor=color;
                        Controls.Add(c);
                    }
                }
                LayoutCells();
                arrange+=LayoutCells;
                painters.Add((g,clip)=>{
                    var row=bounds;
                    row.Offset(AutoScrollPosition);
                    if(!row.IntersectsWith(clip)) return;
                    if(color!=Bg) using(var fill=new SolidBrush(color)) g.FillRectangle(fill,row);
                    foreach(var c in cells)
                    {
                        if(!(c is Label label)) continue;
                        var box=label.Bounds;
                        box.Offset(AutoScrollPosition);
                        if(!box.IntersectsWith(clip)) continue;
                        TextRenderer.DrawText(g,label.Text,label.Font,box,label.ForeColor,
                            TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|
                            TextFormatFlags.EndEllipsis|TextFormatFlags.PreserveGraphicsClipping);
                    }
                });
            }
            Action arrange;
            int lastWidth;
            protected override void OnLayout(LayoutEventArgs e)
            {
                // Update absolute cell bounds before AutoScroll measures the content.
                if(lastWidth!=ClientSize.Width)
                {
                    lastWidth=ClientSize.Width;
                    arrange?.Invoke();
                }
                base.OnLayout(e);
                if(lastWidth!=ClientSize.Width)
                {
                    lastWidth=ClientSize.Width;
                    arrange?.Invoke();
                }
            }
            protected override void OnPaintBackground(PaintEventArgs e)
            {
                base.OnPaintBackground(e);
                foreach(var paint in painters) paint(e.Graphics,e.ClipRectangle);
            }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                var p=new Point(e.X-AutoScrollPosition.X,e.Y-AutoScrollPosition.Y);
                foreach(var label in captions)
                {
                    if(!label.Bounds.Contains(p)) continue;
                    if(hover==label) return;
                    hover=label;
                    var size=TextRenderer.MeasureText(label.Text,label.Font,new Size(label.Width,int.MaxValue),
                        TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix);
                    tips.SetToolTip(this,size.Height>label.Height || size.Width>label.Width?label.Text:null);
                    return;
                }
                if(hover!=null) { hover=null; tips.SetToolTip(this,null); }
            }
            protected override void Dispose(bool disposing)
            {
                if(disposing)
                {
                    tips.Dispose();
                    foreach(var label in captions) label.Dispose();
                    captions.Clear();
                }
                base.Dispose(disposing);
            }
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
        Font emphasis, heading, mono;
        bool japaneseFont;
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
        string T(string zh,string en,string ja) => o.Japanese ? ja : o.English ? en : zh;
        static readonly string[] JapaneseLife={"未接続","接続中","接続済み","再接続中","接続エラー","終了中"};
        string Target(int index) => index==0 ? T("停用","Off","無効") : MappingOptions.Targets[index];
        int D(int n) => (int)Math.Round(scale*n);
        string[] Titles => T("總覽|按鍵配置|觸控滑條|輸入測試|設定|診斷|關於",
            "Overview|Button layout|Touch slider|Input test|Settings|Diagnostics|About","概要|ボタン割り当て|タッチスライダー|入力テスト|設定|診断|このアプリについて").Split('|');
        string LifeText(Life life) => o.Japanese ? JapaneseLife[(int)life] : o.English ? life.ToString() :
            LifeNames[(int)life];

        public MainForm(string[] args, float testScale=0)
        {
            offline=args.Contains("--no-hid");
            monitor=args.Contains("--no-vigem") || args.Contains("--no-output");
            noPaint=args.Contains("--no-paint");
            try { o = File.Exists(file) ? MappingOptions.Load(file) : new MappingOptions(); }
            catch (Exception e) { o = new MappingOptions {Auto=false}; configError=e.Message; }
            AutoScaleMode=AutoScaleMode.None;
            using (var g=Graphics.FromHwnd(IntPtr.Zero)) scale=testScale>0 ? testScale : g.DpiX/96f;
            ApplyFont();
            mono=new Font("Consolas",D(14),GraphicsUnit.Pixel);
            Text="DIVA XInput Bridge";
            StartPosition=FormStartPosition.CenterScreen;
            BackColor=Bg; ForeColor=Ink;
            MinimumSize=new Size(D(800),D(500));
            ClientSize=new Size(D(1020),D(706));
            var work=Screen.PrimaryScreen.WorkingArea;
            if (testScale==0) Size=new Size(Math.Min(Width,work.Width),Math.Min(Height,work.Height));
            sidebar.Width=D(198);
            Controls.Add(sidebar);
            running=o.Auto && !offline;
            var initial=o.Copy();
            initial.Auto=running;
            bridge=new Bridge(initial,offline ? new Func<System.Threading.WaitHandle,IInput>(_=>null) : HidTransport.Find,
                monitor ? null : new Func<IOutput>(()=>new ViGEm.Pad()));
            if (configError!=null) bridge.Note(configError);

            clock.Tick += (s,e)=>{
                if(paced && !frames.Running) { paced=false; clock.Interval=15; }
                if(!paced) UpdateScreen();
            };
            saveDelay.Tick+=(sender,e)=>QueueSettings();
            Navigate(0);
            ready=true;
            Shown += (s,e)=>{
                if(testScale==0)
                {
                    PrepareViews();
                    warmup.Tick+=WarmNext;
                    warmup.Start();
                }
                if (args.Contains("--min")) WindowState=FormWindowState.Minimized;
                if (WindowState!=FormWindowState.Minimized) StartDisplay();
            };
            Resize += (s,e)=>{
                if (WindowState==FormWindowState.Minimized)
                {
                    StopDisplay();
                    if (o.Tray) { if(tray==null) BuildTray(); tray.Visible=true; Hide(); }
                }
                else if (Visible && !quitting && !clock.Enabled) { RefreshNow(); StartDisplay(); }
            };
        }

        // Compile the large page builders after first paint. No controls, handles,
        // application data or settings are accessed from the pool thread.
        static void PrepareViews()
        {
            System.Threading.ThreadPool.QueueUserWorkItem(_=>{
                foreach(string name in new[]{nameof(Slider),nameof(LayoutPage),nameof(Settings),nameof(Choice),
                    nameof(Test),nameof(Axes),nameof(Diagnostics),nameof(About)})
                {
                    var method=typeof(MainForm).GetMethod(name,System.Reflection.BindingFlags.Instance|
                        System.Reflection.BindingFlags.NonPublic);
                    System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(method.MethodHandle);
                }
            });
        }

        void StartDisplay()
        {
            if(quitting || !Visible || WindowState==FormWindowState.Minimized) return;
            if(frames==null && page.LiveInput!=null) frames=new FrameClock();
            paced=frames!=null && frames.Set(page.LiveInput!=null?Handle:IntPtr.Zero);
            clock.Interval=paced?500:page.LiveInput!=null?15:selection==5?100:200;
            clock.Start();
        }
        void StopDisplay()
        {
            clock.Stop();
            frames?.Set(IntPtr.Zero);
            paced=false;
        }

        void ApplyFont()
        {
            if(emphasis!=null && japaneseFont==o.Japanese) return;
            japaneseFont=o.Japanese;
            var old=emphasis==null?null:Font;
            heading?.Dispose();
            emphasis?.Dispose();
            Font=new Font(o.Japanese?"Yu Gothic UI":"Microsoft JhengHei UI",D(15),GraphicsUnit.Pixel);
            emphasis=new Font(Font,FontStyle.Bold);
            heading=new Font(Font.FontFamily,D(21),FontStyle.Bold,GraphicsUnit.Pixel);
            old?.Dispose();
        }

        internal Snapshot Current => bridge.Read();
        internal void Restore()
        {
            Show(); WindowState=FormWindowState.Normal; Activate(); if(tray!=null) tray.Visible=false; RefreshNow(); StartDisplay();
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
            StopDisplay();
            bridge.Shutdown();
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && ready)
            {
                ready=false;
                quitting=true;
                if(writeTask!=null || unsaved) FlushSettings();
                saveDelay.Dispose();
                warmup.Dispose();
                frames?.Dispose();
                clock.Dispose();
                if(tray!=null) tray.Visible=false;
                tray?.ContextMenuStrip?.Dispose();
                tray?.Dispose();
                bridge.Dispose();
                heading.Dispose(); emphasis.Dispose(); mono.Dispose(); Font.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void WndProc(ref Message m)
        {
            if (ready && !quitting)
            {
                if(m.Msg==FrameClock.Message)
                {
                    frames.Acknowledge();
                    if(paced && clock.Enabled) UpdateScreen();
                    return;
                }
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
                Report(e);
            }
        }

        void Report(Exception e)
        {
            bridge.Note(e.Message);
            string title=e is FormatException || e is InvalidDataException || e is KeyNotFoundException ||
                e is ArgumentException || e is OverflowException
                ? T("設定檔格式錯誤","Invalid profile","設定ファイルの形式が正しくありません")
                : T("操作失敗","Operation failed","操作に失敗しました");
            MessageBox.Show(quitting?null:this,title+Environment.NewLine+Localize(e.Message),Text,
                MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }

        // Keep the original device and OS details for exported support logs.
        internal string Fatal(Exception e) =>
            T("程式發生錯誤，已停止轉譯。","An error stopped translation.","エラーのため変換を停止しました。")+
            Environment.NewLine+Localize(e.Message);

        string Localize(string text)
        {
            if(string.IsNullOrEmpty(text)) return text;
            foreach(Life life in Enum.GetValues(typeof(Life)))
                text=text.Replace(life+"  ",LifeText(life)+"  ");
            return text
                .Replace("Multiple 057E:2009 devices. Connect just one.",T("請僅連接一台 057E:2009 裝置。","Connect just one 057E:2009 device.","057E:2009 の機器は 1 台だけ接続してください。"))
                .Replace("Short HID handshake",T("HID 交握資料過短","Short HID handshake","HID 初期化データが短すぎます"))
                .Replace("HID handshake timeout",T("HID 交握逾時","HID handshake timeout","HID 初期化がタイムアウトしました"))
                .Replace("No HID report for 150 ms",T("150 ms 未收到 HID 回報","No HID report for 150 ms","150 ms 以上 HID 入力がありません"))
                .Replace("8 invalid HID reports",T("連續 8 筆無效 HID 回報","8 invalid HID reports","HID レポートが 8 回連続で無効です"))
                .Replace("Rejected HID  length=",T("已略過 HID，長度=","Rejected HID  length=","無効な HID レポート　長さ="))
                .Replace("HID length ",T("HID 長度 ","HID length ","HID データ長 "))
                .Replace("Neutral failed, removing target: ",T("回中失敗，移除虛擬控制器。","Neutral failed, removing target: ","中立に戻せないため仮想パッドを解除します。"))
                .Replace("Worker did not exit in 2500 ms",T("轉譯未在 2500 ms 內結束","Worker did not exit in 2500 ms","変換処理が 2500 ms 以内に終了しませんでした"))
                .Replace("No XInput target",T("無虛擬手把","No XInput target","仮想パッドがありません"))
                .Replace("Already open",T("已開啟","Already open","すでに開いています"))
                .Replace("ViGEmClient.dll (x64)",T("找不到 ViGEmClient.dll (x64)","Missing ViGEmClient.dll (x64)","ViGEmClient.dll (x64) が見つかりません"))
                .Replace("ViGEmBus connect",T("ViGEmBus 連接失敗","ViGEmBus connection failed","ViGEmBus 接続失敗"))
                .Replace("ViGEmBus add",T("ViGEmBus 建立失敗","ViGEmBus add failed","ViGEmBus 登録失敗"))
                .Replace("ViGEmBus update",T("ViGEmBus 更新失敗","ViGEmBus update failed","ViGEmBus 更新失敗"))
                .Replace("ViGEmBus remove",T("ViGEmBus 移除失敗","ViGEmBus removal failed","ViGEmBus 解除失敗"))
                .Replace("Profile too large",T("設定檔過大","Profile too large","設定ファイルが大きすぎます"))
                .Replace("Invalid bindings or mode",T("按鍵配置或模式無效","Invalid bindings or mode","ボタン割り当てまたはモードが無効です"));
        }

        readonly Timer saveDelay=new Timer { Interval=240 };
        bool unsaved;
        void Save(bool configure=true)
        {
            if(configure) bridge.Configure(o);
            unsaved=true;
            saveDelay.Stop();
            saveDelay.Start();
        }

        System.Threading.Tasks.Task writeTask;
        void QueueSettings()
        {
            if(writeTask!=null && !writeTask.IsCompleted) return;
            if(!FinishWrite()) { saveDelay.Stop(); return; }
            saveDelay.Stop();
            if(!unsaved) return;
            var copy=o.Copy();
            unsaved=false;
            bool backup=configError!=null;
            var task=writeTask=System.Threading.Tasks.Task.Run(()=>{
                if(backup && File.Exists(file))
                    File.Copy(file,file+"."+DateTime.Now.ToString("yyyyMMddHHmmssfff")+".bak");
                copy.Save(file);
            });
            if(quitting) return;
            task.ContinueWith(done=>{
                if(!quitting && writeTask==done) FinishWrite();
            },System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
        }
        bool FinishWrite()
        {
            var task=writeTask;
            if(task==null) return true;
            writeTask=null;
            try { task.GetAwaiter().GetResult(); }
            catch(Exception ex)
            {
                unsaved=true;
                Report(ex);
                return false;
            }
            if(configError!=null)
            {
                configError=null;
                if(!quitting) BeginInvoke(new Action(()=>Rebuild(selection,true)));
            }
            return true;
        }
        void FlushSettings()
        {
            saveDelay.Stop();
            if(!FinishWrite() || !unsaved) return;
            QueueSettings();
            FinishWrite();
        }

        static void Empty(Control c)
        {
            while (c.Controls.Count>0) c.Controls[0].Dispose();
        }

        Label LabelOf(string text,Color color,Font font=null) => new Label {
            AutoEllipsis=false, Text=text, TextAlign=ContentAlignment.MiddleLeft,
            ForeColor=color, Font=font??Font, UseMnemonic=false, BackColor=Color.Transparent
        };

        sealed class FlatButton : Button
        {
            bool hovered;
            protected override void OnMouseEnter(EventArgs e) { hovered=true; base.OnMouseEnter(e); Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { hovered=false; base.OnMouseLeave(e); Invalidate(); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var bg=hovered && Enabled?FlatAppearance.MouseOverBackColor:BackColor;
                e.Graphics.Clear(bg);
                var rect=new Rectangle(Padding.Left,0,Width-Padding.Horizontal,Height);
                TextRenderer.DrawText(e.Graphics,Text,Font,rect,Enabled?ForeColor:Muted,
                    TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|
                    (TextAlign==ContentAlignment.MiddleLeft?TextFormatFlags.Left:TextFormatFlags.HorizontalCenter));
                if(Padding.Right>0)
                    TextRenderer.DrawText(e.Graphics,"▾",Font,ClientRectangle,Blue,TextFormatFlags.Right|TextFormatFlags.VerticalCenter);
                if(Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics,ClientRectangle,Ink,bg);
            }
        }

        Button ButtonOf(string caption,Action action,bool primary=false)
        {
            var b=new FlatButton { Text=caption, FlatStyle=FlatStyle.Flat, BackColor=primary?C(0x216698):Selection,
                ForeColor=Ink, Cursor=Cursors.Hand, UseMnemonic=false, Font=emphasis };
            b.FlatAppearance.BorderSize=0;
            b.FlatAppearance.MouseOverBackColor=C(0x456481);
            b.Click+=(s,e)=>Safe(action);
            return b;
        }

        // Full width horizontal bands. Columns share unused space on resize.
        void Band(int h,Color color,int[] weights,params Control[] controls)
        {
            page.AddBand(new Rectangle(D(26),D(position),0,D(h)),color,color==Bg?0:D(14),D(8),weights,controls);
            position+=h+1;
        }

        void Line(string text,int h=38,Color? color=null) =>
            Band(h,Bg,null,LabelOf(text,color??Muted));
        void Section(string text)
        {
            position+=10;
            Band(36,Bg,null,LabelOf(text,Blue,emphasis));
        }
        Label Value(string name,int height=40)
        {
            var v=LabelOf("—",Ink);
            Band(height,Row,new[]{40},LabelOf(name,Muted),v);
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
        // Native drop-down lists populate their edit and list windows synchronously.
        // Keep the selected item ready for paint, materialize the list on focus.
        ComboBox Choice(string[] values,int index,Action<int> set)
        {
            var combo=new ComboBox { DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=D(22),DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,
                BackColor=Well, ForeColor=Ink, MaxDropDownItems=12 };
            combo.DrawItem+=(s,e)=>{
                if (e.Index<0) return;
                using (var fill=new SolidBrush((e.State & DrawItemState.Selected)!=0 ? Selection : Well))
                    e.Graphics.FillRectangle(fill,e.Bounds);
                TextRenderer.DrawText(e.Graphics,(string)combo.Items[e.Index],Font,e.Bounds,Ink,TextFormatFlags.VerticalCenter|TextFormatFlags.Left);
            };
            combo.Font=Font;
            combo.Items.Add(values[index]);
            combo.SelectedIndex=0;
            void Populate(object sender,EventArgs e)
            {
                combo.Enter-=Populate;
                combo.DropDown-=Populate;
                combo.BeginUpdate();
                try
                {
                    combo.Items.Clear();
                    combo.Items.AddRange(values);
                    combo.SelectedIndex=index;
                }
                finally { combo.EndUpdate(); }
            }
            combo.Enter+=Populate;
            combo.DropDown+=Populate;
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
                    var group=LabelOf(i==0?T("控制器","CONTROLLER","コントローラー"):T("系統","SYSTEM","システム"),Muted);
                    group.SetBounds(D(22),D(y),D(150),D(33));
                    sidebar.Controls.Add(group);
                    y+=35;
                }
                int target=i;
                var btn=ButtonOf(names[i],()=>Navigate(target));
                btn.SetBounds(D(10),D(y),D(178),D(41));
                btn.TextAlign=ContentAlignment.MiddleLeft;
                btn.Padding=new Padding(D(9),0,0,0);
                navigation[i]=btn;
                btn.BackColor=Side;
                btn.Font=Font;
                sidebar.Controls.Add(btn);
                y+=43+(i==3?14:0);
            }
            status=LabelOf("",Muted);
            status.SetBounds(D(22),D(y+24),D(168),D(37));
            sidebar.Controls.Add(status);
            if(tray!=null) BuildTray();
            sidebar.ResumeLayout();
        }
        void BuildTray()
        {
            tray?.ContextMenuStrip?.Dispose();
            if(tray==null)
            {
                tray=new NotifyIcon { Icon=SystemIcons.Application,Text=Text };
                tray.DoubleClick+=(s,e)=>Restore();
            }
            var menu=new ContextMenuStrip();
            menu.Items.Add(T("顯示主視窗","Show","メイン画面を表示"),null,(s,e)=>Restore());
            menu.Items.Add(T("結束","Quit","終了"),null,(s,e)=>Quit());
            tray.ContextMenuStrip=menu;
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
            if (all)
            {
                Empty(sidebar);
                ApplyFont();
                status=null;
                warmIndex=0;
                warmup.Start();
            }
            Navigate(index);
        }

        internal void Navigate(int index)
        {
            if (page!=null && page==pages[index]) return;
            lastActivity=Stopwatch.GetTimestamp();
            SuspendLayout();
            try
            {
                if (status==null) Sidebar();
                if (page!=null && !page.IsDisposed)
                {
                    page.LeavePage?.Invoke();
                    // Keep the previous page painted until the next view is ready.
                    SelectButton(selection,false);
                }
                var old=page;
                selection=index;
                SelectButton(index,true);
                page=pages[index]??CreatePage(index);
                page.Show();
                if(old!=null && !old.IsDisposed) old.Hide();
                if(ready) StartDisplay();
                RefreshNow();
            }
            finally { ResumeLayout(); }
        }

        View CreatePage(int index)
        {
            var current=page;
            try
            {
                page=new View { Size=new Size(ClientSize.Width-sidebar.Width,ClientSize.Height) };
                page.SuspendLayout();
                BuildPage(index);
                Controls.Add(page);
                page.BringToFront();
                page.ResumeLayout();
                return pages[index]=page;
            }
            finally { page=current; }
        }

        // Only prefetch while idle. Yield between pages and between small batches
        // of native handles. The active page and its refresh callbacks never change.
        readonly Timer warmup=new Timer { Interval=80 };
        readonly int[] warmOrder={1,2,3,5,6};
        int warmIndex;
        long lastActivity;
        void WarmNext(object sender,EventArgs args)
        {
            if(!Visible || quitting || WindowState==FormWindowState.Minimized ||
                Stopwatch.GetTimestamp()-lastActivity<Stopwatch.Frequency/5) return;
            if(warmIndex>=warmOrder.Length) { warmup.Stop(); return; }
            int index=warmOrder[warmIndex];
            var view=pages[index];
            if(view==null)
            {
                SuspendLayout();
                try { CreatePage(index); }
                finally { ResumeLayout(false); }
                return;
            }
            if(!view.Visible)
            {
                long start=Stopwatch.GetTimestamp();
                foreach(Control child in view.Controls)
                {
                    if(child.IsHandleCreated) continue;
                    _=child.Handle;
                    if(Stopwatch.GetTimestamp()-start>Stopwatch.Frequency/300) return;
                }
            }
            warmIndex++;
        }

        void BuildPage(int index)
        {
            var names=Titles;
            position=14;
            Band(48,Bg,null,LabelOf(names[index],Ink,heading));
            if (configError!=null) Line(T("設定載入失敗，已暫停自動啟動。","Profile error. Auto start paused. ","設定を読み込めないため、自動接続を停止しました。 ")+Localize(configError),80,Warning);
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
                ShowText(status,"●  "+(running?LifeText(s.Life):T("已停止","Stopped","停止中")));
                Tint(status,s.Life==Life.Connected?Live:s.Life==Life.Error?Warning:Muted);
            }
            if (changed || s.Usb!=previous.Usb || s.Target!=previous.Target || s.Error!=previous.Error || s.AwaitingAction!=previous.AwaitingAction)
                page.State?.Invoke(s);
            if (page.LiveInput!=null && (paced || Due(now,ref nextFrame,60))) page.LiveInput(s);
            if (page.Numbers!=null && Due(now,ref nextNumbers,25)) page.Numbers(s);
            if (packet) page.Packet(s);
            if (page.Statistics!=null && Due(now,ref nextStats,4)) page.Statistics(s);
            if(s.Input.Buttons!=previous.Input.Buttons || Math.Abs(s.Input.LX-previous.Input.LX)>16 ||
                Math.Abs(s.Input.RX-previous.Input.RX)>16) lastActivity=now;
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
            Line(T("橫條顯示 LX / RX 軸偏移，無法區分觸碰和搖桿。","Bars show LX / RX deflection. Sticks and touch share these axes.","バーは LX / RX の値です。スティックとタッチの区別はできません。"),40);
            var usb=Value(T("USB 連接","USB device","USB 接続"));
            var x=Value(T("虛擬控制器","Virtual controller","仮想コントローラー"));
            var driver=Value(T("輸出驅動","Output driver","出力ドライバー"));
            var mode=Value(T("滑條  ·  手動標記","Slider  ·  manual label","モード・本体の設定"));
            var hz=Value(T("HID 回報率","HID report rate","HID レポートレート"));
            var detail=LabelOf("",Warning);
            Band(48,Bg,null,detail);
            page.State=s=>{
                ShowText(mode,SliderEngineName(o.SliderMode)+"   /   "+Modes[o.Mode]);
                ShowText(action,running?T("停止轉譯","Stop","変換を停止"):T("啟動轉譯","Start","変換を開始"));
                ShowText(usb,s.Usb ? "057E:2009   /   Switch HID" : T("未連接","Disconnected","未接続"));
                Tint(usb,s.Usb?Live:Muted);
                ShowText(x,s.Target?"Xbox 360   /   XInput":monitor?T("僅監視","Monitor only","モニターのみ"):T("未掛載","Not attached","未接続"));
                ShowText(driver,"ViGEmBus   /   "+(s.Target?T("已連線","Connected","接続済み"):T("未連線","Offline","未接続")));
                Tint(detail,s.Error==null && !s.AwaitingAction?Muted:Warning);
                ShowText(detail,Localize(s.Error)??(s.AwaitingAction ?
                    T("啟動遊戲前請按放一個大鍵，讓 XInput 更新初始軸值。","Before playing, press and release a face button to sync XInput axes.","ゲーム起動前に大ボタンを一度押して離し、XInput の軸を同期してください。") :
                    T("若遊戲重複輸入，請停用該遊戲的 Steam Input。","For duplicate inputs, disable Steam Input for this game.","入力が重複する場合は、このゲームの Steam Input を無効にしてください。")));
            };
            double rate=-1;
            page.Statistics=s=>{ if (rate!=s.Hz) { rate=s.Hz; ShowText(hz,Rate(s)); } };
        }

        void ProfileFile(bool save)
        {
            FlushSettings();
            using (FileDialog dialog=save ? (FileDialog)new SaveFileDialog() : new OpenFileDialog())
            {
                dialog.Title=save?T("匯出配置","Export profile","設定の書き出し"):T("匯入配置","Import profile","設定の読み込み");
                dialog.Filter=T("DIVA 配置","DIVA profile","DIVA 設定")+"|*.ini";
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
                ShowText(profile,(custom?T("自訂","Custom","カスタム"):T("預設","Default","初期設定"))+T("   /   如需更改來源，選擇辨識後，單獨按下並放開該鍵。",
                    "   /   To change a source, choose Learn, press one key and release.","   /   「検出」を選び、割り当てたいボタンだけを押して離します。"));
            }
            UpdateName();
            Band(42,Bg,null,profile);
            int learning=-1;
            long cycle=0,session=0;
            var prompt=LabelOf("",Blue);

            var keys=new List<Label>();
            var sources=new List<Label>();
            var learn=new List<Button>();
            // One keyboard-accessible menu instead of creating 18 native combo boxes.
            ContextMenuStrip targets=null;
            page.Disposed+=(s,e)=>targets?.Dispose();
            var choices=new Button[o.Bits.Length];
            void RefreshBindings()
            {
                for(int k=0;k<choices.Length;k++)
                {
                    ShowText(choices[k],Target(o.Map[k]));
                    ShowText(sources[k],Bit(o.Bits[k]));
                }
                learning=-1;
                Tint(prompt,Blue);
                UpdateName();
                RefreshNow();
            }
            Actions(ButtonOf(T("交換 ○ / ×","Swap ○ / ×","○ / × を交換"),()=>{
                int a=o.Map[2]; o.Map[2]=o.Map[3]; o.Map[3]=a; Save(); RefreshBindings();
            }),ButtonOf(T("還原預設","Reset keys","初期化"),()=>{o.Bits=(int[])standard.Bits.Clone();o.Map=(int[])standard.Map.Clone();Save();RefreshBindings();}),
            ButtonOf(T("匯入","Import","読み込み"),()=>ProfileFile(false)),ButtonOf(T("匯出","Export","書き出し"),()=>ProfileFile(true)));
            Band(38,Bg,null,prompt);
            int editing=-1;
            void EnsureMenu()
            {
                if(targets!=null) return;
                targets=new ContextMenuStrip { ShowImageMargin=false, ShowCheckMargin=true, Font=Font };
                for(int i=0;i<MappingOptions.Targets.Length;i++)
                {
                    int target=i;
                    targets.Items.Add(Target(i),null,(s,e)=>Safe(()=>{
                        if (editing<0 || o.Map[editing]==target) return;
                        o.Map[editing]=target;
                        ShowText(choices[editing],Target(target));
                        Save();
                        UpdateName();
                        Tint(prompt,Live);
                        ShowText(prompt,T("已套用自訂配置","Custom mapping applied","割り当てを変更しました"));
                    }));
                }
            }
            int[] widths={23,23,30};
            Band(36,Well,widths,LabelOf(T("實體鍵","Button","本体ボタン"),Muted),LabelOf("HID",Muted),LabelOf("XInput",Muted),LabelOf(T("來源","Source","入力元"),Muted));
            for(int i=0;i<o.Bits.Length;i++)
            {
                int k=i;
                var name=LabelOf(MappingOptions.PhysicalLabel(k),Ink,emphasis);
                keys.Add(name);
                var detect=ButtonOf(T("辨識","Learn","検出"),()=>{
                    var snap=bridge.Read();
                    learning=learning==k?-1:k; prompt.ForeColor=Blue;
                    cycle=snap.Cycle; session=snap.Session;
                });
                learn.Add(detect);
                var combo=choices[k]=ButtonOf(Target(o.Map[k]),()=>{
                    EnsureMenu();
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
                combo.KeyDown+=(sender,e)=>{
                    if (e.KeyCode==Keys.Down || e.KeyCode==Keys.F4) { combo.PerformClick(); e.Handled=true; }
                };
                var source=LabelOf(Bit(o.Bits[k]),Muted,mono);
                sources.Add(source);
                Band(44,Row,widths,name,source,combo,detect);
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
                        ShowText(learn[k],learning==k?T("取消","Cancel","キャンセル"):T("辨識","Learn","検出"));
                    }
                shown=learning;
                if (learning<0)
                {
                    if (update && prompt.ForeColor==Blue) ShowText(prompt,s.Usb ? T("選擇要辨識的按鍵","Select a key to learn","検出するボタンを選んでください") : T("請先連接控制器","Connect the controller first","コントローラーを接続してください"));
                    return;
                }
                if (update) ShowText(prompt,T("請按下並放開  ","Press and release  ","次のボタンを押して離してください　 ")+MappingOptions.PhysicalLabel(learning));
                if (s.Cycle==cycle) return;
                int index=learning;
                learning=-1;
                int old=Array.IndexOf(o.Bits,s.Released);
                string message=MappingOptions.PhysicalLabel(index)+"  ←  "+Bit(s.Released);
                if (old>=0 && old!=index) message+=T("   交換來源  ","   Swap with  ","   入力元を交換する相手　 ")+MappingOptions.PhysicalLabel(old);
                message+="\n"+T("套用此按鍵配置？","Apply this mapping?","この割り当てを適用しますか？");
                BeginInvoke(new Action(()=>{
                    if (selection!=1 || quitting || prompt.IsDisposed) return;
                    if (MessageBox.Show(this,message,Text,MessageBoxButtons.OKCancel)==DialogResult.OK)
                    {
                        o.Bind(index,s.Released);
                        bridge.Note(Modes[o.Mode]+"  "+MappingOptions.PhysicalLabel(index)+"  0x30 "+Bit(s.Released)+"  0→1→0");
                        Save();
                    }
                    RefreshBindings();
                }));
            };
        }

        void Axes()
        {
            var rawAxes=Value(T("解析軸  L / R","Parsed axes  L / R","入力軸  L / R"));
            var output=Value(T("送出軸  L / R","Sent axes  L / R","出力軸  L / R"));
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
            var subtitle = LabelOf("", Muted);
            void UpdateSubtitle()
            {
                string msg = o.SliderMode == 1
                    ? T("Enhanced NORMAL  ·  實體開關請切至 NORMAL，由軟體將絕對位置即時轉為街機滑動。",
                        "Enhanced NORMAL  ·  Set physical switch to NORMAL. Converts absolute position to arcade slides.","Enhanced NORMAL  ·  本体を NORMAL に切り替えてください。タッチ位置の変化からスライド方向を判定します。")
                    : o.SliderMode == 2
                    ? T("Enhanced ARCADE  ·  實體開關請切至 ARCADE，濾除初觸與滑中雜訊並強化首階反應。",
                        "Enhanced ARCADE  ·  Set physical switch to ARCADE. Filters touch-down/mid-slide glitches and boosts response.","Enhanced ARCADE  ·  本体を ARCADE に切り替えてください。タッチ時やスライド中のノイズを抑え、初動の反応を改善します。")
                    : T("Stock  ·  保留 v1.0.0 原廠雙軸直通。滑條與實體搖桿共用軸，無獨立觸控區資料。",
                        "Stock  ·  Preserves v1.0.0 raw axis passthrough. Shared axes with physical sticks.","Stock  ·  純正モード。スティックと共通の軸をそのまま出力します。各タッチ位置の個別データは取得できません。");
                ShowText(subtitle, msg);
            }
            UpdateSubtitle();
            Band(76, Bg, null, subtitle);
            Pad(210);
            var scope = new SliderScope { AccessibleName=T("滑條訊號波形","Slider signal history","スライダーの波形") };
            Band(116, Well, null, scope);
            Line(T("波形：灰線 = 原始 LX / RX，藍線 = 左輸出，綠線 = 右輸出。",
                "Scope: grey = raw LX / RX, blue = left output, green = right output.","灰は LX / RX の入力、青は左の出力、緑は右の出力です。"), 46);
            Axes();
            var sliderState = Value(T("滑條狀態  L / R", "Slider state  L / R","スライダー状態  L / R"));
            var sliderDiag = Value(T("濾除雜訊  ·  跨區銜接", "Glitches filtered  ·  bridge","ノイズ除去数・中央連携"));
            sliderDiag.Font = mono;
            if (!noPaint)
            {
                var padHook = page.LiveInput;
                page.LiveInput = s => { padHook?.Invoke(s); scope.Push(s); };
            }
            SliderTelemetry lastTel = default;
            bool lastConn = false;
            page.Numbers += s => {
                var t = s.Slider;
                if (firstUpdate || lastConn != s.Input.Connected ||
                    t.LeftState != lastTel.LeftState || t.RightState != lastTel.RightState ||
                    t.LeftDelta != lastTel.LeftDelta || t.RightDelta != lastTel.RightDelta)
                {
                    ShowText(sliderState, s.Input.Connected
                        ? $"{SideStateText(t.LeftState)} (Δ{t.LeftDelta,+5}) / {SideStateText(t.RightState)} (Δ{t.RightDelta,+5})"
                        : "—");
                }
                if (firstUpdate || lastConn != s.Input.Connected ||
                    t.GlitchesFiltered != lastTel.GlitchesFiltered || t.CenterBridged != lastTel.CenterBridged)
                {
                    ShowText(sliderDiag, s.Input.Connected
                        ? $"{t.GlitchesFiltered}   /   {(t.CenterBridged ? T("已銜接", "Active","連携中") : "—")}"
                        : "—");
                }
                lastTel = t;
                lastConn = s.Input.Connected;
            };

            Section(T("滑條演算法", "Slider algorithm","スライドの判定"));
            string[] algNames = {
                T("Stock（v1.0.0 原廠直通）", "Stock (raw passthrough)","Stock（純正モード）"),
                T("Enhanced NORMAL", "Enhanced NORMAL","Enhanced NORMAL（強化モード）"),
                T("Enhanced ARCADE", "Enhanced ARCADE","Enhanced ARCADE（強化モード）")
            };
            Band(46, Row, new[] { 32 }, LabelOf(T("滑條模式", "Slider engine","スライダーモード"), Ink),
                Choice(algNames, o.SliderMode, v => { o.SliderMode = v; UpdateSubtitle(); Save(); }));

            Section(T("實體搖桿使用限制",
                "Physical analog stick limitation",
                "アナログスティックの使用制限"));
            Line(T("啟用加強滑條模式後，由於實體類比搖桿與觸控滑條共用輸入軸，實體搖桿將無法正常使用。如需使用實體搖桿，請切回 Stock 原廠模式。",
                "When an enhanced slider mode is enabled, the physical analog sticks may not function normally because the sticks and touch slider share the same input axes. Switch back to Stock mode when physical analog stick functionality is required.",
                "強化スライダーモードを有効にすると、アナログスティックとタッチスライダーが同じ入力軸を共有しているため、アナログスティックが正常に動作しなくなります。アナログスティックを使用する場合は、Stock（純正モード）に戻してください。"), 130, Warning);
            Section(T("推薦滑條模式",
                "Recommended slider mode",
                "推奨スライダーモード"));
            Line(T("建議將控制器的實體模式開關切換至 NORMAL，並在本程式選擇 Enhanced NORMAL 加強模式，以取得最佳滑條操作體驗。",
                "For the best slider experience, set the controller's physical mode switch to NORMAL and select Enhanced NORMAL in the application.",
                "最適なスライダー操作を実現するには、コントローラー本体のモードスイッチを NORMAL に切り替え、アプリ内で Enhanced NORMAL（強化モード）を選択することを推奨します。"), 98);
            Line(T("Enhanced ARCADE 模式雖然已改善原廠滑條的操作問題，但仍受到原廠韌體訊號特性的限制，部分滑動操作可能不如 Enhanced NORMAL 流暢或準確。",
                "Enhanced ARCADE improves the original slider behavior but remains limited by the stock firmware's signal characteristics. Certain slide movements may be less responsive or accurate than in Enhanced NORMAL.",
                "Enhanced ARCADE は純正スライダーの動作を改善していますが、純正ファームウェアの信号特性による制限が残っています。一部のスライド操作では、Enhanced NORMAL よりも反応や精度が劣る場合があります。"), 126);

            int[] holdValues = Enumerable.Range(2, 19).Select(i => i * 10).ToArray(); // 20..200 ms
            int[] pulseValues = Enumerable.Range(0, 9).Select(i => i * 8).ToArray(); // 0..64 ms
            int[] outValues = Enumerable.Range(10, 11).Select(i => i * 5).ToArray(); // 50..100 %
            int Nearest(int[] arr, int val)
            {
                int best = 0, dist = int.MaxValue;
                for (int i = 0; i < arr.Length; i++)
                {
                    int d = Math.Abs(arr[i] - val);
                    if (d < dist) { dist = d; best = i; }
                }
                return best;
            }

            Band(44, Row, new[] { 55 }, LabelOf(T("觸發門檻（越低越靈敏）", "Trigger (lower = more sensitive)","判定しきい値（低いほど高感度）"), Ink),
                Choice(Enumerable.Range(5, 31).Select(i => i + "%").ToArray(), o.SliderTriggerPct - 5,
                    v => { o.SliderTriggerPct = v + 5; Save(); }));
            Band(44, Row, new[] { 55 }, LabelOf(T("連滑保持時間（防長滑條斷連）", "Chain hold time (ms)","チェーンスライドの保持時間"), Ink),
                Choice(holdValues.Select(v => v + " ms").ToArray(), Nearest(holdValues, o.SliderHoldMs),
                    v => { o.SliderHoldMs = holdValues[v]; Save(); }));
            Band(44, Row, new[] { 55 }, LabelOf(T("反向門檻（NORMAL 快速反向遲滯）", "Reversal threshold (NORMAL)","切り返しのしきい値（NORMAL）"), Ink),
                Choice(Enumerable.Range(6, 45).Select(i => i + "%").ToArray(), o.SliderReversalPct - 6,
                    v => { o.SliderReversalPct = v + 6; Save(); }));
            Band(44, Row, new[] { 55 }, LabelOf(T("雜訊濾波幀數（ARCADE 反向防抖）", "Glitch filter frames (ARCADE)","ノイズ除去フレーム数（ARCADE）"), Ink),
                Choice(Enumerable.Range(0, 6).Select(i => i == 0 ? T("0（關閉）", "0 (Off)","0（オフ）") : i + " (" + (i * 8) + " ms)").ToArray(),
                    o.SliderGlitchFrames, v => { o.SliderGlitchFrames = v; Save(); }));
            Band(44, Row, new[] { 55 }, LabelOf(T("最短滑動脈衝（防極短滑漏判）", "Min flick pulse (ms)","短いスライドの最小出力時間"), Ink),
                Choice(pulseValues.Select(v => v == 0 ? T("0 ms（關閉）", "0 ms (Off)","0 ms（オフ）") : v + " ms").ToArray(),
                    Nearest(pulseValues, o.SliderMinPulseMs), v => { o.SliderMinPulseMs = pulseValues[v]; Save(); }));
            Band(44, Row, new[] { 55 }, LabelOf(T("虛擬搖桿輸出強度", "Virtual stick output strength","仮想スティックの出力強度"), Ink),
                Choice(outValues.Select(v => v + "%").ToArray(), Nearest(outValues, o.SliderOutputPct),
                    v => { o.SliderOutputPct = outValues[v]; Save(); }));
            Toggle(T("中央跨區無縫銜接（左右半區連滑不中斷）", "Center-crossing bridge (seamless L ↔ R handoff)","中央をまたぐスライドを左右でつなぐ"),
                o.SliderCenterBridge, v => o.SliderCenterBridge = v);
            Actions(ButtonOf(T("還原滑條參數預設", "Reset slider defaults","スライダーの設定を初期値に戻す"), () => {
                o.ResetSliderDefaults();
                Save();
                Rebuild(2);
            }));

            Section(T("硬體模式", "Hardware mode","本体のモード"));
            Band(46, Row, new[] { 55 }, LabelOf(T("實體開關位置（手動標記）", "Switch position (manual label)","本体スイッチの位置（記録用）"), Ink),
                Choice(Modes, o.Mode, v => { o.Mode = v; Save(); }));
            Line(T("NORMAL 左右半區輸出絕對位置，ARCADE 由硬體判定方向。此標記只供紀錄與擷取檔名。",
                "NORMAL reports absolute position per half. ARCADE direction comes from hardware. Label only.","NORMAL は左右のタッチ位置、ARCADE は本体が判定した方向を送信します。この設定は記録とファイル名にのみ使います。"), 68);
            Section(T("軸映射", "Axis mapping","軸の設定"));
            Band(44, Row, new[] { 55 }, LabelOf(T("徑向死區（Stock 與實體搖桿）", "Radial dead zone (Stock & sticks)","円形デッドゾーン（純正・スティック）"), Ink),
                Choice(Enumerable.Range(0, 31).Select(i => i + "%").ToArray(), (int)Math.Round(o.Deadzone * 100),
                    v => { o.Deadzone = v / 100.0; Save(); }));
            Toggle(T("反轉 Y 軸", "Invert Y axes","Y 軸を反転"), o.InvertY, v => o.InvertY = v);
            Toggle(T("交換左右搖桿", "Swap sticks","左右のスティックを入れ替える"), o.SwapSticks, v => o.SwapSticks = v);
            Toggle(T("啟用右搖桿輸出", "Enable right stick output","右スティックの出力を有効にする"), o.SliderToRightStick, v => o.SliderToRightStick = v);
        }

        void Test()
        {
            Pad(245);
            Axes();
            var pressed=Value(T("實體按鍵（依配置）","Physical (profile)","本体ボタン（設定順）"),84);
            var parsed=Value(T("解析結果","Parsed bits","入力ビット"),110);
            var sent=Value(T("虛擬按鍵","Virtual buttons","仮想ボタン"),70);
            var recent=Value(T("最近放開的單鍵","Last single release","最後に離したボタン"));
            Line(T("綠色代表按下，灰色代表放開。按鍵名稱依目前配置顯示。","Green means pressed. Grey means released. Labels follow your profile.","緑は押しているボタン、灰色は離しているボタンです。現在の割り当てで表示します。"),60);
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
            string Summary() => names.Count==0?T("全部放開","Released","すべてオフ"):string.Join("   ",names);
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
                        if(Mapper.Active(a,i)) names.Add(Target(i));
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
            Section(T("啟動與連線","Startup and connection","起動と接続"));
            Toggle(T("啟動時自動連接","Connect on launch","起動時に自動接続する"),o.Auto,v=>o.Auto=v);
            Toggle(T("自動重連與熱插拔","Reconnect on device arrival","接続を検出したら自動で再接続する"),o.Reconnect,v=>o.Reconnect=v);
            Toggle(T("最小化至系統匣，運行時關閉視窗也收至系統匣","Minimize to tray and keep running on close","最小化時はタスクトレイに格納し、変換中は閉じても動作を続ける"),o.Tray,v=>o.Tray=v);
            Safe(()=>{
                bool enabled=(string)Registry.GetValue(@"HKEY_CURRENT_USER\"+RunKey,Text,null)==Startup;
                Toggle(T("登入 Windows 時啟動","Launch at Windows sign-in","Windows へのサインイン時に起動する"),enabled,v=>{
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
            Band(46,Row,new[]{45},LabelOf(T("介面語言","Language","表示言語"),Ink),
                Choice(new[]{"繁體中文","English","日本語"},o.Japanese?2:o.English?1:0,v=>{
                    o.Japanese=v==2; o.English=v==1; Save(false); BeginInvoke(new Action(()=>Rebuild(4,true)));
                }));
            Section(T("輸出後端","Output backend","出力設定"));
            Value(T("虛擬手把","Virtual gamepad","仮想ゲームパッド")).Text="ViGEmBus   /   Xbox 360";
            Toggle(T("啟用 LT / RT 數位扳機","Enable digital LT / RT","LT / RT をデジタル入力として使う"),o.TriggerFromZLZR,v=>o.TriggerFromZLZR=v);
            var rescan=ButtonOf(T("重新連接","Reconnect","再接続"),()=>{running=true;bridge.Enable(true);});
            rescan.Enabled=!offline;
            Actions(rescan,ButtonOf(T("驅動下載頁","Driver releases","ドライバー入手"),
                ()=>Process.Start("https://github.com/nefarius/ViGEmBus/releases")),ExportLog());
            Line(T("安裝或修復 ViGEmBus 後請重新連接。","Reconnect after installing or repairing ViGEmBus.","ViGEmBus をインストールまたは修復した後、再接続してください。"));
            Actions(ButtonOf(T("停止並結束程式","Stop and exit","停止して終了"),Quit));
        }

        Button ExportLog() => ButtonOf(T("匯出日誌","Export log","ログを書き出す"),()=>{
            using (var dialog=new SaveFileDialog{ Title=T("匯出日誌","Export log","ログの書き出し"), Filter=T("日誌","Log","ログ")+"|*.log", FileName="DIVA.log" })
                if (dialog.ShowDialog(this)==DialogResult.OK) File.WriteAllText(dialog.FileName,bridge.Log);
        });

        void Diagnostics()
        {
            var info=Value(T("回報 ID / 長度 / 頻率","ID / bytes / rate","ID / バイト数 / 頻度"));
            var counts=Value(T("有效 / 回覆 / 錯誤 / 校正","Valid / ACK / bad / adjusted","有効 / 応答 / 異常 / 補正"));
            var latency=Value(T("解析至送出（最近一筆）","Parse to send (last)","解析から送信まで（直近）"));
            Section(T("原始封包","Raw HID report","HID 生データ"));
            var hex=LabelOf("",Muted,mono);
            Band(106,Well,null,hex);
            var record=ButtonOf("",()=>{
                if (bridge.Recorded<0 && pending==null)
                {
                    bridge.Exchange(new Recording(o.Mode==0?"Unspecified":Modes[o.Mode]));
                    return;
                }
                if (pending==null) pending=bridge.Exchange(null);
                using(var d=new SaveFileDialog { Title=T("儲存 CSV","Save CSV","CSV の保存"), Filter=T("原始封包","Raw CSV","生データ")+"|*.csv",FileName="DIVA-"+pending.Mode+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".csv" })
                    if (d.ShowDialog(this)==DialogResult.OK) { pending.Export(d.FileName); pending=null; }
            },true);
            Actions(record,ExportLog());
            Line(T("擷取上限 15,000 筆。請先標記硬體模式，結束前儲存 CSV。","Limit 15,000 reports. Set the hardware label first. Save before exit.","最大 15,000 件。先に本体のモードを記録し、終了前に CSV を保存してください。"),60);
            Section(T("連線紀錄","Connection log","接続ログ"));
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
                ShowText(record,pending!=null?T("儲存 CSV","Save CSV","CSV を保存"):n<0?T("開始擷取","Record HID","記録を開始"):T("停止並儲存  ","Stop and save  ","停止して保存　 ")+n);
                int current=bridge.LogRevision;
                if (current==revision) return;
                revision=current;
                string history=Localize(bridge.Log);
                log.Text=history;
                log.SelectionStart=history.Length;
                log.ScrollToCaret();
            };
        }

        void About()
        {
            Section("DIVA XInput Bridge   /   v1.1.0");
            Line(T("Project DIVA 專用 Windows x64 控制器轉譯工具。",
                "Windows x64 controller bridge for Project DIVA.","Project DIVA 用のコントローラー変換ツール（Windows x64）"));
            Value(T("目標機型","Target model","対応機種")).Text="iPega PG-SW056";
            Value(T("主機板","Board","基板")).Text="BM-945(SW056)-V1.1";
            Value(T("執行環境","Runtime","動作環境")).Text=".NET Framework 4.8   /   WinForms";
            Section(T("自由軟體授權","Free software license","フリーソフトウェアのライセンス"));
            Line("Copyright (c) 2026 DIVA XInput Bridge copyright holder.",48);
            Line("GNU GPL v3.0 or later   /   GPL-3.0-or-later");
            Line(T("可依 GPL 條款修改及再散布。本程式不提供擔保。全文見 LICENSE。",
                "You may modify and redistribute under the GPL. No warranty. See LICENSE.","GPL に基づき改変・再配布できます。無保証です。全文は LICENSE をご覧ください。"),58);
            Line(T("本程式與硬體及遊戲廠商無隸屬關係。第三方資訊請參閱隨附聲明。",
                "Independent project. See bundled third-party notices.","本プロジェクトは機器・ゲームメーカーとは無関係です。第三者の権利については同梱の文書をご覧ください。"),54);
        }
    }
}

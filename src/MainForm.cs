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
        readonly Timer clock = new Timer { Interval=33 };
        readonly NotifyIcon tray = new NotifyIcon { Icon=SystemIcons.Application,Text="DIVA XInput Bridge" };
        readonly Panel sidebar = new Panel { Dock=DockStyle.Left, BackColor=Side, AutoScroll=true };
        readonly Panel page = new Panel { Dock=DockStyle.Fill, AutoScroll=true };
        readonly List<Action<Snapshot>> refresh = new List<Action<Snapshot>>();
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
            new[]{"未連接","連接中","已連接","正在恢復","連線錯誤","正在結束"}[(int)life];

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
            Controls.Add(page);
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
                else if (Visible && !quitting) clock.Start();
            };
        }

        internal Snapshot Current => bridge.Read();
        internal void Restore()
        {
            Show(); WindowState=FormWindowState.Normal; Activate(); tray.Visible=false; clock.Start();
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
            bridge.Configure(o);
            Safe(()=>{
                if (configError!=null && File.Exists(file))
                    File.Copy(file,file+"."+DateTime.Now.ToString("yyyyMMddHHmmss")+".bak");
                o.Save(file);
                configError=null;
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
                for (int i=0;i<controls.Length;i++)
                {
                    var c=controls[i];
                    int w=i==controls.Length-1 ? row.Width-inset-x : width*weights[i]/100;
                    int high=c is Button ? D(34) : c is ComboBox ? c.PreferredSize.Height : row.Height;
                    c.SetBounds(x,(row.Height-high)/2,Math.Max(1,w),high);
                    x+=w+gap;
                }
            }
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

        internal void Navigate(int index)
        {
            selection=index;
            SuspendLayout(); page.SuspendLayout(); sidebar.SuspendLayout();
            refresh.Clear();
            Empty(page); Empty(sidebar);
            page.AutoScrollPosition=Point.Empty;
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
                btn.BackColor=i==index?Selection:Side;
                btn.ForeColor=i==index?Blue:Ink;
                btn.Font=i==index?emphasis:Font;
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
            sidebar.ResumeLayout(); page.ResumeLayout(); ResumeLayout();
            UpdateScreen();
        }

        void UpdateScreen()
        {
            var s=bridge.Read(selection==5?raw:null);
            status.Text="●  "+(running?LifeText(s.Life):T("已停止","Stopped"));
            status.ForeColor=s.Life==Life.Connected?Live:s.Life==Life.Error?Warning:Muted;
            foreach (var f in refresh) f(s);
        }

        void Pad(int h)
        {
            var pad=new PadView(o);
            Band(h,Well,null,pad);
            if (!noPaint) refresh.Add(s=>pad.UpdatePad(s.Input));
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
            mode.Text="Stock   /   "+Modes[o.Mode];
            var hz=Value(T("HID 回報率","HID report rate"));
            var detail=LabelOf("",Warning);
            Band(48,Bg,null,detail);
            refresh.Add(s=>{
                action.Text=running?T("停止轉譯","Stop"):T("啟動轉譯","Start");
                usb.Text=s.Usb ? "057E:2009   /   Switch HID" : T("未連接","Disconnected");
                usb.ForeColor=s.Usb?Live:Muted;
                x.Text=s.Target?"Xbox 360   /   XInput":monitor?T("僅監視","Monitor only"):T("未掛載","Not attached");
                driver.Text="ViGEmBus   /   "+(s.Target?T("已連線","Connected"):T("未連線","Offline"));
                hz.Text=Rate(s);
                detail.ForeColor=s.Error==null?Muted:Warning;
                detail.Text=s.Error??T("若遊戲重複輸入，請停用該遊戲的 Steam Input。","For duplicate inputs, disable Steam Input for this game.");
            });
        }

        void ProfileFile(bool save)
        {
            using (FileDialog dialog=save ? (FileDialog)new SaveFileDialog() : new OpenFileDialog())
            {
                dialog.Filter="DIVA profile|*.ini";
                dialog.FileName="DIVA.ini";
                if (dialog.ShowDialog(this)!=DialogResult.OK) return;
                if (save) o.Save(dialog.FileName);
                else { o=MappingOptions.Load(dialog.FileName); Save(); Navigate(1); }
            }
        }

        static string Bit(int bit) => "B"+(3+bit/8)+"."+bit%8;
        void LayoutPage()
        {
            var standard=new MappingOptions();
            bool custom=!standard.Map.SequenceEqual(o.Map) || !standard.Bits.SequenceEqual(o.Bits);
            Line((custom?T("自訂","Custom"):T("預設","Default"))+T("   /   位元待實機驗證。選擇辨識後，單獨按下並放開該鍵。",
                "   /   Provisional bits. Choose Learn, press one key and release."),42);
            Actions(ButtonOf(T("交換 ○ / ×","Swap ○ / ×"),()=>{
                int a=o.Map[2]; o.Map[2]=o.Map[3]; o.Map[3]=a; Save(); Navigate(1);
            }),ButtonOf(T("還原預設","Reset keys"),()=>{o.Bits=standard.Bits;o.Map=standard.Map;Save();Navigate(1);}),
            ButtonOf(T("匯入","Import"),()=>ProfileFile(false)),ButtonOf(T("匯出","Export"),()=>ProfileFile(true)));
            int learning=-1;
            long cycle=0,session=0;
            var prompt=LabelOf("",Blue);
            Band(38,Bg,null,prompt);
            var keys=new List<Label>();
            var learn=new List<Button>();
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
                var combo=Choice(MappingOptions.Targets,o.Map[k],v=>{o.Map[k]=v;Save();prompt.ForeColor=Live;prompt.Text=T("已套用自訂配置","Custom mapping applied");});
                Band(44,Row,widths,name,LabelOf(Bit(o.Bits[k]),Muted,mono),combo,detect);
            }
            refresh.Add(s=>{
                if (!s.Input.Connected || session!=s.Session) learning=-1;
                for(int k=0;k<keys.Count;k++)
                {
                    keys[k].ForeColor=s.Input.Held(o.Bits[k])?Live:Ink;
                    learn[k].Enabled=s.Input.Connected;
                    learn[k].Text=learning==k?T("取消","Cancel"):T("辨識","Learn");
                }
                if (learning<0)
                {
                    if (prompt.ForeColor==Blue) prompt.Text=s.Usb ? T("選擇要辨識的按鍵","Select a key to learn") : T("請先連接控制器","Connect the controller first");
                    return;
                }
                prompt.Text=T("請按下並放開  ","Press and release  ")+MappingOptions.PhysicalLabel(learning);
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
                    Navigate(1);
                }));
            });
        }

        void Axes()
        {
            var rawAxes=Value(T("原始軸  L / R","Raw axes  L / R"));
            var output=Value(T("輸出軸  L / R","Output axes  L / R"));
            rawAxes.Font=output.Font=mono;
            refresh.Add(s=>{
                var a=s.Input; var b=s.Output;
                rawAxes.Text=a.Connected?$"{a.LX,4} {a.LY,4}   /  {a.RX,4} {a.RY,4}":"—";
                output.Text=s.Target?$"{b.sThumbLX,6} {b.sThumbLY,6} / {b.sThumbRX,6} {b.sThumbRY,6}":"—";
            });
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
            Line(T("綠色代表按下，灰色代表放開。實體標籤需逐鍵辨識確認。","Green means pressed. Grey means released. Verify labels in Button layout."),42);
            var labels=new List<Label>();
            for (int i=0;i<18;i+=6)
            {
                var cells=Enumerable.Range(i,6).Select(k=>LabelOf(MappingOptions.PhysicalLabel(k),Muted,emphasis)).ToArray();
                labels.AddRange(cells);
                Band(38,Row,new[]{16,16,16,16,16},cells);
            }
            refresh.Add(s=>{
                string Show(IEnumerable<string> names)
                {
                    var str=string.Join("   ",names);
                    return str==""?T("全部放開","Released"):str;
                }
                for(int i=0;i<labels.Count;i++) labels[i].ForeColor=s.Input.Held(o.Bits[i])?Live:Muted;
                pressed.Text=s.Input.Connected?Show(Enumerable.Range(0,o.Bits.Length).Where(i=>s.Input.Held(o.Bits[i])).Select(MappingOptions.PhysicalLabel)):"—";
                parsed.Text=s.Input.Connected?Show(Enumerable.Range(0,24).Where(s.Input.Held).Select(Bit)):"—";
                sent.Text=s.Target?Show(MappingOptions.Targets.Where((k,i)=>Mapper.Active(s.Output,i))):"—";
                recent.Text=s.Cycle==0?"—":Bit(s.Released)+"   ·   #"+s.Cycle;
            });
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
                    finally { BeginInvoke(new Action(()=>Navigate(4))); }
                });
            });
            Band(46,Row,new[]{45},LabelOf(T("介面語言","Language"),Ink),
                Choice(new[]{"繁體中文","English"},o.English?1:0,v=>{
                    o.English=v==1; Save(); BeginInvoke(new Action(()=>Navigate(4)));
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
            var counts=Value(T("有效 / 回覆 / 錯誤","Valid / ACK / invalid"));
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
            int tick=0;
            refresh.Add(s=>{
                if (tick++%3!=0) return;
                info.Text=s.Length==0?"—":"0x"+raw[0].ToString("X2")+"   /   "+s.Length+"   /   "+Rate(s);
                counts.Text=$"{s.Good}   /   {s.Replies}   /   {s.Bad}";
                latency.Text=s.Target && s.Input.Connected?s.Milliseconds.ToString("F4")+" ms":"—";
                hex.Text=string.Join(Environment.NewLine,Enumerable.Range(0,(s.Length+15)/16)
                    .Select(i=>BitConverter.ToString(raw,i*16,Math.Min(16,s.Length-i*16)).Replace('-',' ')));
                int n=bridge.Recorded;
                record.Enabled=n>=0 || pending!=null || s.Usb;
                record.Text=pending!=null?T("儲存 CSV","Save CSV"):n<0?T("開始擷取","Record HID"):T("停止並儲存  ","Stop and save  ")+n;
                string history=bridge.Log;
                if (history!=log.Text) { log.Text=history; log.SelectionStart=history.Length; log.ScrollToCaret(); }
            });
        }

        void About()
        {
            Section("DIVA XInput Bridge   /   v1.0.0-rc.2");
            Line(T("Project DIVA 專用 Windows x64 控制器轉譯工具。",
                "Windows x64 controller bridge for Project DIVA."));
            Value(T("目標機型","Target model")).Text="iPega PG-SW056";
            Value(T("主機板","Board")).Text="BM-945(SW056)-V1.1";
            Value(T("執行環境","Runtime")).Text=".NET Framework 4.8   /   WinForms";
            Section(T("驗收版本","Release candidate"));
            Line(T("按鍵來源與遊戲相容性仍待驗證。此版本供本機驗收。",
                "Button sources and game support pending verification. Local testing only."),56);
            Line(T("本程式與硬體及遊戲廠商無隸屬關係。第三方資訊請參閱隨附聲明。",
                "Independent project. See bundled third-party notices."),54);
        }
    }
}

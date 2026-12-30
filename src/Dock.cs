using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace LumaDock
{
    internal sealed partial class DockWindow : Window
    {
        readonly Strip strip=new Strip();
        readonly Layout layout=new Layout();
        readonly EventWaitHandle revealRequest;
        readonly Stopwatch timer=Stopwatch.StartNew();
        readonly DispatcherTimer idle=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(70) };
        readonly DispatcherTimer scan=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(1750) };
        List<TaskItem> windows=new List<TaskItem>();
        HashSet<string> background;
        long nextActivity,nextBinCheck;
        PreviewWindow preview;
        StackDrag pinDrag;
        MouseButton pressedButton;
        Pin hoveredFolder;
        Flyout flyout;
        Point pressed;
        long grace, lastFrame, hoverStart, previewUntil, bounceAt, lastMode, resumeAfter;
        bool animating, collapse, full, over, dragging, closed;
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern short GetAsyncKeyState(int key);
        double target=1;
        Slot shownFor;
        string openPage, pendingKey;
        long pendingUntil;

        public DockWindow(EventWaitHandle request=null)
        {
            revealRequest=request;
            Title="LumaDock";
            WindowStyle=WindowStyle.None; AllowsTransparency=true; Topmost=true;
            ResizeMode=ResizeMode.NoResize; Background=Brushes.Transparent;
            ShowActivated=false; ShowInTaskbar=false;
            AllowDrop=true; Content=strip;
            layout.Load();
            windows=Tasks.ListWindows();
            Position();
            SourceInitialized+=delegate { Glass.ToolWindow(this,true);WatchDisplay(); };
            Loaded+=delegate {
                EmptyBin.Changed+=strip.RefreshBin;
                EmptyBin.Refresh();
                nextBinCheck=timer.ElapsedMilliseconds+30000;
                CheckMode(timer.ElapsedMilliseconds);
                UpdateDesktop();
                ScanChat(null);
                QueueDisplay(0,75);
                grace=timer.ElapsedMilliseconds+4500;
                idle.Start(); scan.Start();
            };
            Closed+=delegate {
                closed=true;
                EmptyBin.Changed-=strip.RefreshBin;
                if(pinDrag!=null){pinDrag.Dispose();pinDrag=null;}
                idle.Stop(); scan.Stop(); displayDelay.Stop(); StopFrames(); Dismiss();
                CloseDesktop();
            };
            idle.Tick+=delegate { Poll(); };
            scan.Tick+=delegate { Scan(); };
            MouseMove+=(s,e)=>Motion(e.GetPosition(strip));
            MouseLeave+=delegate {if(!closed && IsVisible && strip.Down==null && !strip.External)Motion(Glass.Cursor(this));};
            MouseDown+=Press;
            MouseUp+=Release;
            LostMouseCapture+=delegate { if(strip.Down!=null) CancelDrag(); };
            PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Escape && strip.Down!=null){CancelDrag();e.Handled=true;}
            };
            DragEnter+=OverFiles; DragOver+=OverFiles;
            DragLeave+=delegate { ClearFiles(); };
            Drop+=DropFiles;
        }
        double BottomEdge()
        {
            return layout.AutoHideTaskbar ? Display.Height : Display.WorkArea.Bottom;
        }
        void Position()
        {
            var area=Display.WorkArea;
            if(!IsLoaded)strip.Width=area.Width;
            strip.AvailableWidth=area.Width-44;
            Rebuild();
        }
        void Rebuild()
        {
            ClosePreview();
            ReadActivity();
            strip.Populate(layout.Pins,windows,layout.Size,background);
            strip.UpdateBadges(windows);
            var area=Display.WorkArea;
            Height=strip.Height=Math.Ceiling(1.55*strip.BaseSize+90);
            Top=BottomEdge()-Height;
            // Include drag-out feedback and the longest hint without using a full-screen layer.
            Width=strip.Width=Math.Min(area.Width,Math.Max(306,Math.Ceiling(strip.RestWidth+strip.BaseSize*1.2+100)));
            Left=area.Left+Math.Round((area.Width-Width)/2);
            strip.Place();
            if(IsLoaded) {
                ReserveDock();
                Frames();
            }
        }
        void ReadActivity()
        {
            background=Tasks.Background(layout.Pins.Where(p=>!p.IsFolder).Concat(strip.Slots.Where(s=>!s.Fixed && !s.Utility).Select(s=>s.App)),windows);
            if(strip.Reminders.Count!=0) {
                foreach(var entry in strip.Reminders.ToArray())
                    if(!Tasks.StillRunning(entry.Value.Source))ClearReminder(entry.Key);
            }
            nextActivity=timer.ElapsedMilliseconds+3200;
        }
        void Save()
        {
            layout.Save(); Rebuild();
            grace=timer.ElapsedMilliseconds+1500;
        }
        void Scan()
        {
            if(closed)return;
            if(Ui.Refresh())ReloadLanguage();
            if(timer.ElapsedMilliseconds>=nextBinCheck){
                nextBinCheck=timer.ElapsedMilliseconds+30000;
                EmptyBin.Refresh();
            }
            if(timer.ElapsedMilliseconds>=nextUpdateCheck)CheckUpdate(false);
            if(Display.Read())Relayout();
            SyncTaskbar();
            RefreshWidgets();
            var area=Display.WorkArea;
            if(Math.Abs(BottomEdge()-(Top+Height))>1 || Math.Abs(area.Width-44-strip.AvailableWidth)>1 ||
               Math.Abs(Width-strip.Width)>1 || Math.Abs(Height-strip.Height)>1 ||
               Math.Abs(area.Left+(area.Width-Width)/2-Left)>1) {
                Dismiss(); Position();
            }
            AlignDock();
            if(full)return;
            if(menuBar!=null && menuBar.IsVisible)menuBar.Refresh(ActiveName());
            if(strip.Down!=null || strip.External || preview!=null || strip.Bounce!=null)return;
            var found=Tasks.ListWindows();
            bool changed=found.Count!=windows.Count || found.Any(task=>!windows.Contains(task));
            windows=found;
            ScanChat(null);
            if(!changed)strip.UpdateBadges(windows);
            if(changed)Rebuild();
            else if(timer.ElapsedMilliseconds>=nextActivity) {
                var before=background;
                ReadActivity();
                if(!before.SetEquals(background))Rebuild();
            }
        }

        void ReloadLanguage()
        {
            Dismiss();DismissAlert();ClosePreview();
            if(strip.Down!=null)CancelDrag();
            if(menuBar!=null){menuBar.Close();menuBar=null;}
            UpdateDesktop();
            Rebuild();
        }

        void CheckMode(long now)
        {
            lastMode=now;
            bool covered=Tasks.IsFullscreen();
            // Bridge transient focus loss while a game switches resolution.
            if(covered)resumeAfter=now+210;
            else if(full && now<resumeAfter)return;
            collapse=layout.Mode==2 || (layout.Mode==1 && Tasks.IsMaximized());
            if(covered==full)return;
            full=covered;
            RefreshWidgets();
            if(full){
                // Auto-hide leaves a clickable handle. In a game neither the Dock
                // nor its glass layer should have a visible window or a hit target.
                if(strip.Down!=null)CancelDrag();
                if(strip.External)ClearFiles();
                Dismiss();DismissAlert();StopFrames();
                if(strip.Bounce!=null){strip.Bounce.Lift=0;strip.Bounce=null;}
                strip.Hover=null;strip.Hint=null;hoveredFolder=null;over=false;
                grace=0;
                if(IsVisible)Hide();
                if(menuBar!=null && menuBar.IsVisible)menuBar.Hide();
                banners.Tick(false);
                idle.Interval=TimeSpan.FromMilliseconds(170);
            }else{
                // Restore the existing mode without changing pins or reservations.
                target=strip.Reveal=collapse?0:1;
                strip.ArrangeIcons(1000,false);
                if(menuBar!=null){menuBar.Show();menuBar.AlignAfterChange();}
                if(!taskbar.Peeking){Show();AlignDock();}
                Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(Scan));
            }
        }

        void Poll()
        {
            if(closed)return;
            long now=timer.ElapsedMilliseconds;
            if(now-lastMode>=150){
                CheckMode(now);
                CheckReminders(now);
            }
            taskbar.KeepHidden(full);
            if(full || taskbar.Peeking)return;
            if(!IsVisible)Show();
            if(revealRequest!=null && revealRequest.WaitOne(0)) {
                if(WindowState==WindowState.Minimized) WindowState=WindowState.Normal;
                grace=now+5500;
            }
            Point point=Glass.Cursor(this);
            if(strip.Down!=null && GetAsyncKeyState(0x1B)<0)CancelDrag();
            banners.Tick(layout.TopAlerts);
            if(strip.Down==null && !strip.External && flyout==null) Motion(point);
            if(preview!=null) {
                if(strip.Hover!=null && strip.Hover!=shownFor && now-hoverStart>=120 && !preview.IsMouseOver) {
                    var next=strip.Hover;
                    ClosePreview();
                    if(next.Windows.Count>0)Preview(next);
                }
            }
            if(preview!=null) {
                if(preview.IsMouseOver || Inside(preview,point,6) || strip.Hover==shownFor) previewUntil=now+360;
                if(now>previewUntil) ClosePreview();
            }
            if(over || strip.Down!=null || strip.External || preview!=null || flyout!=null || FolderStack.IsOpen) grace=Math.Max(grace,now+650);
            if(Math.Abs(point.X-Width/2)<Math.Max(118,strip.Bar.Width/2) &&
                point.Y>=Height-32 && point.Y<=Height+3) grace=Math.Max(grace,now+1150);
            double to=collapse && now>grace?0:1;
            if(to!=target) {target=to;Frames();}
            var interval=TimeSpan.FromMilliseconds(over || preview!=null || strip.Down!=null || collapse ? 60 : 190);
            if(idle.Interval!=interval)idle.Interval=interval;
            var hover=strip.Hover;
            var folder=hover!=null && hover.App.IsFolder?hover.App:null;
            if(folder!=hoveredFolder)hoveredFolder=null;
            FolderStack.TrackDock(folder);
            if(hover==null || flyout!=null || preview!=null || strip.Down!=null || strip.External || FolderStack.IsOpen)return;
            if(folder!=null){
                if(hoveredFolder==null && now-hoverStart>=325 && GetAsyncKeyState(2)>=0 &&
                    !Application.Current.Windows.OfType<Flyout>().Any(w=>w.IsVisible)){
                    hoveredFolder=folder;
                    OpenFolder(hover,true);
                }
            }
            else if(now-hoverStart>=400 && hover.Windows.Count>0) Preview(hover);
            else if(now-hoverStart>=300 && hover.Windows.Count==0 && strip.Hint==null) {
                strip.Hint=hover.App.Name; strip.InvalidateVisual();
            }
        }
        bool Inside(Window panel, Point cursor, double pad)
        {
            return new Rect(panel.Left-Left-pad,panel.Top-Top-pad,panel.Width+2*pad,panel.Height+2*pad).Contains(cursor);
        }
        void Motion(Point p)
        {
            if(closed || full || flyout!=null)return;
            var previous=strip.Pointer;
            strip.Pointer=p;
            if(strip.Down!=null && pressedButton==MouseButton.Left && strip.Down.Fixed && (dragging || (p-pressed).Length>6)) {
                if(GetAsyncKeyState(0x1B)<0){CancelDrag();return;}
                if(!dragging){
                    FolderStack.CloseCurrent();
                    pinDrag=StackDrag.Begin(strip.Down.Icon,strip.BaseSize*(strip.Down.App.IsFolder?1:1.125));
                    strip.FloatingDrag=pinDrag!=null;
                }else if(pinDrag!=null)pinDrag.Follow();
                strip.Drag=strip.Down;
                // A dragged Dock item is a reference. Dropping it on the bin only unpins it.
                bool remove=strip.Hit(p)==strip.Bin || p.Y<strip.Bar.Top-40 || p.X<strip.Bar.Left-50 || p.X>strip.Bar.Right+50;
                int at=remove?-1:strip.IndexAt(p.X);
                // The preview follows every move. Only redraw the bar when its cue changes.
                if(dragging && strip.FloatingDrag && strip.RemovePin==remove && strip.Insertion==at)return;
                strip.RemovePin=remove;
                strip.Insertion=at;
                dragging=true;
                Frames(); return;
            }
            if(strip.External)return;
            Slot hit=strip.Hit(p);
            bool inside=strip.Reveal>.65 && (strip.OnPlate(p) || hit!=null);
            // Polling also sees the pointer while another application owns a drag.
            // Let that drag pass over the Dock without opening a thumbnail.
            if((inside || over) && strip.Down==null && GetAsyncKeyState(1)<0) {
                inside=false;hit=null;
                if(preview!=null)ClosePreview();
            }
            bool changed=inside!=over;
            over=inside;
            if(hit!=strip.Hover) {
                strip.Hover=hit; strip.Hint=null;
                if(hit!=null && hit==strip.Bin)EmptyBin.Refresh();
                hoverStart=timer.ElapsedMilliseconds;
                changed=true;
            }
            if(changed || (over && (p-previous).Length>.25)) Frames();
        }
        void Frames()
        {
            if(animating || closed || full)return;
            lastFrame=timer.ElapsedMilliseconds;
            CompositionTarget.Rendering+=Animate;
            animating=true;
        }
        void StopFrames()
        {
            if(!animating)return;
            CompositionTarget.Rendering-=Animate; animating=false;
        }
        void Animate(object sender, EventArgs e)
        {
            long now=timer.ElapsedMilliseconds;
            double dt=Math.Min(50,Math.Max(1,now-lastFrame));
            lastFrame=now;
            if(strip.Bounce!=null) {
                double phase=(now-bounceAt)/380.0;
                if(phase>=1) {strip.Bounce.Lift=0; strip.Bounce=null;}
                else strip.Bounce.Lift=16*Math.Sin(phase*Math.PI)*Math.Pow(1-phase,.5);
            }
            strip.Reveal=SystemParameters.ClientAreaAnimation ? strip.Reveal+(target-strip.Reveal)*(1-Math.Exp(-dt/54)) : target;
            if(Math.Abs(target-strip.Reveal)<.003) strip.Reveal=target;
            bool zoom=over && !dragging && !strip.External && flyout==null && target>0 && SystemParameters.ClientAreaAnimation;
            bool moving=strip.ArrangeIcons(SystemParameters.ClientAreaAnimation?dt:1000,zoom);
            if(!moving && strip.Reveal==target && strip.Bounce==null) StopFrames();
        }

        void ClosePreview()
        {
            if(preview!=null) preview.Close();
        }
        void Dismiss()
        {
            FolderStack.CloseCurrent();
            ClosePreview();
            if(flyout!=null) flyout.Close();
        }
        void Preview(Slot slot)
        {
            if(preview!=null || slot.Windows.Count==0)return;
            shownFor=slot;
            strip.Hint=null;
            previewUntil=timer.ElapsedMilliseconds+650;
            preview=new PreviewWindow(slot.Windows, Left+slot.Center, Top+Math.Min(strip.Bar.Top,slot.Y)-11);
            preview.Closed+=delegate { preview=null; shownFor=null; hoverStart=timer.ElapsedMilliseconds; Frames(); };
            preview.Show();
            Frames();
        }
        void Panel(FrameworkElement content, string page, double center, int padding, bool fromTop=false)
        {
            Dismiss(); openPage=page;
            strip.Hint=null;
            double edge=fromTop && menuBar!=null ? menuBar.Top+menuBar.Height+7 : Top+strip.Bar.Top-12;
            flyout=new Flyout(content,fromTop?center:Left+center,edge,padding,fromTop);
            flyout.Closed+=delegate{
                flyout=null;openPage=null;
                if(!closed)Motion(Glass.Cursor(this));
                hoverStart=timer.ElapsedMilliseconds; Frames();
            };
            flyout.Show();
            flyout.Activate();
            Frames();
        }
        void Launch(Pin pin)
        {
            Dismiss();
            if(pin.IsFolder || !Reuse(pin,null))Pin.Open(pin);
        }
        bool Reuse(Pin pin,Slot source)
        {
            string key=Pin.Key(pin.Path);
            // The last scan may precede a close-to-tray, a restore or a launch.
            var live=Tasks.ListWindows().FindAll(item=>Tasks.Matches(item,key));
            var wx=live.Find(Tasks.Weixin);
            if(wx==null && (key.EndsWith(@"\weixin.exe") || key.EndsWith(@"\wechat.exe")) && live.Count>0) {
                var main=Tasks.Hidden(pin);
                if(main!=null && Tasks.Weixin(main)) {
                    if(pendingKey!=key || timer.ElapsedMilliseconds>=pendingUntil) {
                        pendingKey=key;pendingUntil=timer.ElapsedMilliseconds+950;Wake(main,pin.Name);
                    }
                    return true;
                }
            }
            if(live.Count>0) {
                pendingKey=null;
                if(wx!=null)Tasks.Activate(wx,source!=null);
                else if(source!=null && live.Count>1){source.Windows=live;Preview(source);}
                else Tasks.Activate(live[0],source!=null);
                return true;
            }
            long now=timer.ElapsedMilliseconds;
            if(pendingKey==key && now<pendingUntil)return true;
            if(AppQuit.Steam(pin)) {
                pendingKey=key;pendingUntil=now+800;
                AppQuit.SteamCommand(pin,false);
                return true;
            }
            var hidden=Tasks.Hidden(pin);
            pendingKey=key;
            pendingUntil=now+(hidden==null?1600:950);
            if(hidden==null)return false;
            Wake(hidden,pin.Name);
            return true;
        }
        async void Wake(TaskItem item,string name)
        {
            bool restored=await Tasks.Restore(item);
            if(closed)return;
            if(!restored)Alert(Ui.F("未能唤醒 {0}","無法喚回 {0}","Couldn’t restore {0}",name),
                Ui.T("请检查应用是否有待确认的窗口。","請檢查應用程式是否有待確認的視窗。","Check the app for a pending dialog."));
            Scan();
        }
        void OpenFolder(Slot s,bool peek)
        {
            strip.Hint=null;
            var anchor=new Rect(Left+Width/2+s.Rest-strip.BaseSize/2,Top+Math.Min(strip.Bar.Top,s.Y),strip.BaseSize,strip.BaseSize);
            FolderStack.ShowFolder(this,anchor,s.App,layout.Save,peek);
        }
        void Run(Slot s,bool fresh)
        {
            if(!fresh && FolderStack.IsShowing(s.App)) {hoveredFolder=s.App;FolderStack.ToggleOpen();return;}
            if(openPage==s.App.Path) {Dismiss();return;}
            Dismiss();
            if(s.App.IsFolder) {
                hoveredFolder=s.App;
                if(fresh)Pin.Open(s.App);
                else OpenFolder(s,false);
                return;
            }
            switch(s.App.Path) {
                case "@start": ControlCenter.WinKey(0);return;
                case "@apps": Panel(new Launcher(layout.Pins,Launch,Toggle),s.App.Path,Width/2,16);return;
                case SystemTools.RecycleBin: SystemTools.Open(s.App.Path);return;
            }
            if(!fresh && Reuse(s.App,s))return;
            if(strip.Bounce!=null)strip.Bounce.Lift=0;
            if(SystemParameters.ClientAreaAnimation) {strip.Bounce=s;bounceAt=timer.ElapsedMilliseconds;Frames();}
            Pin.Open(s.App);
        }
        void Toggle(Pin pin)
        {
            var existing=layout.Pins.Find(p=>p.IsFolder==pin.IsFolder && Pin.Key(p.Path)==Pin.Key(pin.Path));
            if(existing!=null) layout.Pins.Remove(existing);
            else layout.Pins.Add(pin);
            Save();
            Alert(existing!=null?Ui.T("已取消固定","已取消釘選","Unpinned"):Ui.T("已固定到 Dock","已釘選至 Dock","Pinned to Dock"),pin.Name);
        }
        internal void AddStackFolder(string path)
        {
            if(!DeskZone.Local(path) || !Directory.Exists(path))return;
            var dir=new DirectoryInfo(path);
            string key=dir.FullName.TrimEnd('\\');
            if(layout.Pins.Any(p=>p.IsFolder && String.Equals(p.Path.TrimEnd('\\'),key,StringComparison.OrdinalIgnoreCase)))return;
            layout.Pins.Add(new Pin(dir.Name,dir.FullName){StackMode=1});
            Save();
            Alert(Ui.T("已固定到 Dock","已釘選至 Dock","Pinned to Dock"),dir.Name);
        }
        internal void BinPanel(FrameworkElement content,int padding)
        {
            Panel(content,"@bin",Width/2+strip.Bin.Rest,padding);
        }
        void Menu(Slot s, double x)
        {
            if(s!=null && s.App.Path==SystemTools.RecycleBin) {
                StackActions.Show(this,new Point(),s.App.Path,()=>SystemTools.Open(SystemTools.RecycleBin));
                return;
            }
            if(s==null || s.Utility) {DockSettings(x,false);return;}
            var menu=new Commands{Width=176};
            if(s.App.IsFolder) {
                menu.Width=Ui.IsEnglish?194:175;
                menu.Add(Ui.T("在资源管理器中打开","在檔案總管中開啟","Open in File Explorer"),()=>Launch(s.App));
                menu.Add(Ui.T("显示方式","顯示方式","View as")+"   "+FolderStack.ModeName(s.App.StackMode)+"   ›",delegate{
                    var modes=new Commands{Width=150};
                    foreach(int mode in new[]{1,0,2}) {
                        int choice=mode;
                        modes.Add(FolderStack.ModeName(choice),()=>{s.App.StackMode=choice;layout.Save();},s.App.StackMode==mode);
                    }
                    Panel(modes,"@views",x,8);
                });
                menu.Add(Ui.T("取消固定","取消釘選","Unpin from Dock"),()=>Toggle(s.App));
                Panel(menu,"@folder",x,8);
                return;
            }
            string key=Pin.Key(s.App.Path);
            var visible=Tasks.ListWindows().FindAll(item=>Tasks.Matches(item,key));
            var hidden=visible.Count==0?Tasks.Hidden(s.App):null;
            menu.Add(Ui.T("打开","開啟","Open"),()=>Launch(s.App));
            var admin=AdminLaunch.Prepare(s.App);
            if(admin!=null) {
                if(Ui.IsEnglish)menu.Width=194;
                menu.Add(AdminLaunch.Label,delegate {
                    string error=AdminLaunch.Start(admin,Process.Start);
                    if(error!=null)Alert(Ui.F("无法以管理员身份启动 {0}","無法以系統管理員身分啟動 {0}","Couldn’t run {0} as administrator",s.App.Name),error,true);
                });
            }
            menu.Add(s.Fixed?Ui.T("取消固定","取消釘選","Unpin from Dock"):Ui.T("固定到 Dock","釘選至 Dock","Pin to Dock"),()=>Toggle(s.App));
            if(AppQuit.Available(s.App,visible,hidden)) {
                menu.Rule();
                menu.Add(Ui.T("退出 ","結束 ","Quit ")+s.App.Name,()=>AppQuit.Request(s.App,visible,hidden,
                    (title,body)=>Alert(title,body,true),()=>{nextActivity=0;Scan();}));
            }
            Panel(menu,"@menu",x,8);
        }
        void DockSettings(double x,bool top)
        {
            var menu=new Commands{Width=Ui.IsEnglish?284:208};
            menu.Add(Ui.T("始终显示（全屏除外）","永遠顯示（全螢幕除外）","Always Show Except in Full Screen"),()=>{layout.Mode=0;Save();},layout.Mode==0);
            menu.Add(Ui.T("最大化时收起","最大化時隱藏","Hide When Maximized"),()=>{layout.Mode=1;Save();},layout.Mode==1);
            menu.Add(Ui.T("自动收起","自動隱藏","Auto-Hide"),()=>{layout.Mode=2;Save();},layout.Mode==2);
            menu.Rule();
            menu.Add(Ui.F("图标大小　{0} px　›","圖示大小　{0} px　›","Icon Size   {0} px   ›",layout.Size),()=>Sizes(x,top));
            menu.Add(Ui.T("灵动岛与小组件　›","動態島與小工具　›","Island & Widgets   ›"),()=>WidgetSettings(x,top));
            if(!top) {
                menu.Rule();
                menu.Add(Ui.T("桌面与启动设置　›","桌面與啟動設定　›","Desktop & Startup   ›"),()=>DesktopMenu(x,false));
                if(menuBar==null)menu.Add(Ui.T("控制中心","控制中心","Control Center"),()=>Panel(new ControlCenter(layout.Pins,Launch,Dismiss),"controls",x,16));
            }
            Panel(menu,"preferences",x,8,top);
        }
        void Sizes(double x,bool top)
        {
            var size=new Commands();
            foreach(int n in new[]{36,42,48,56,64}) {
                int selected=n;
                size.Add(n+" px",()=>{layout.Size=selected;Save();},layout.Size==n);
            }
            Panel(size,"@size",x,8,top);
        }
        void Press(object sender,MouseButtonEventArgs e)
        {
            if(strip.Down!=null){
                if(e.ChangedButton==MouseButton.Right)CancelDrag();
                e.Handled=true;return;
            }
            pressed=e.GetPosition(strip);
            var hit=strip.Hit(pressed);
            if(e.ChangedButton==MouseButton.Right) {
                Menu(hit,pressed.X);e.Handled=true;return;
            }
            if(hit==null) { Dismiss();grace=timer.ElapsedMilliseconds+2000;return; }
            if(e.ChangedButton!=MouseButton.Left && e.ChangedButton!=MouseButton.Middle)return;
            strip.Down=hit;pressedButton=e.ChangedButton;
            strip.Hint=null;
            if(openPage!=hit.App.Path && !FolderStack.IsShowing(hit.App)) Dismiss();
            if(!CaptureMouse()){CancelDrag();return;}
            strip.InvalidateVisual();
            Frames();
        }
        void CancelDrag()
        {
            if(pinDrag!=null){pinDrag.Dispose();pinDrag=null;}
            strip.FloatingDrag=false;
            strip.Drag=strip.Down=null;
            dragging=strip.RemovePin=false;
            strip.Insertion=-1;
            if(IsMouseCaptured)ReleaseMouseCapture();
            hoverStart=timer.ElapsedMilliseconds;
            Frames();
        }
        void Release(object sender, MouseButtonEventArgs e)
        {
            var slot=strip.Down;
            if(slot==null || e.ChangedButton!=pressedButton)return;
            if(GetAsyncKeyState(0x1B)<0){CancelDrag();return;}
            var p=e.GetPosition(strip);
            if(dragging){Motion(p);if(strip.Down==null)return;}
            bool moved=dragging, remove=strip.RemovePin;
            int index=strip.Insertion;
            CancelDrag();
            if(moved) {
                layout.Pins.Remove(slot.App);
                if(!remove)layout.Pins.Insert(Math.Max(0,Math.Min(index,layout.Pins.Count)),slot.App);
                Save();
                if(remove)Alert(Ui.T("已取消固定","已取消釘選","Unpinned"),slot.App.Name);
            } else if((pressed-p).Length<9 || slot==strip.Hit(p)) Run(slot,e.ChangedButton==MouseButton.Middle);
        }
        static string[] DroppedFiles(DragEventArgs e)
        {
            if(!e.Data.GetDataPresent(DataFormats.FileDrop))return new string[0];
            return e.Data.GetData(DataFormats.FileDrop) as string[] ?? new string[0];
        }
        static string[] Paths(DragEventArgs e)
        {
            return DroppedFiles(e).Where(path=>DeskZone.Local(path) && (Directory.Exists(path) ||
                new []{".exe",".lnk",".url",".appref-ms"}.Contains(Path.GetExtension(path).ToLowerInvariant()))).ToArray();
        }
        void OverFiles(object sender, DragEventArgs e)
        {
            e.Handled=true; e.Effects=DragDropEffects.None;
            var point=e.GetPosition(strip);
            bool bin=strip.Hit(point)==strip.Bin;
            if(!strip.External || bin!=strip.BinDrop) {
                var paths=bin?DroppedFiles(e):Paths(e);
                if(paths.Length==0 || (bin && (paths.Length!=1 || !RecycleItem.CanOffer(paths[0])))) {
                    if(strip.External)ClearFiles();
                    return;
                }
                strip.FolderDrop=!bin && Directory.Exists(paths[0]);
            }
            e.Effects=SafePinEffect(e.AllowedEffects);
            if(e.Effects==DragDropEffects.None)return;
            if(!strip.External)Dismiss();
            strip.Pointer=point;
            grace=timer.ElapsedMilliseconds+1400;
            int at=bin?-1:strip.IndexAt(strip.Pointer.X);
            if(strip.External && strip.BinDrop==bin && strip.Insertion==at)return;
            strip.BinDrop=bin;
            strip.External=true; strip.Hint=null;
            strip.Insertion=at;
            Frames();
        }
        void ClearFiles()
        {
            strip.External=strip.FolderDrop=strip.BinDrop=false; strip.Insertion=-1; Frames();
        }
        static DragDropEffects SafePinEffect(DragDropEffects allowed)
        {
            return (allowed & DragDropEffects.Link)!=0?DragDropEffects.Link:(allowed & DragDropEffects.Copy);
        }
        void DropFiles(object sender, DragEventArgs e)
        {
            e.Handled=true;
            var point=e.GetPosition(strip);
            bool bin=strip.Hit(point)==strip.Bin;
            bool indicated=strip.BinDrop;
            int index=strip.IndexAt(point.X);
            ClearFiles();
            e.Effects=DragDropEffects.None;
            if(SafePinEffect(e.AllowedEffects)==DragDropEffects.None || bin!=indicated)return;
            if(bin) {
                var files=DroppedFiles(e);
                if(files.Length!=1 || !RecycleItem.CanOffer(files[0]))return;
                string path=files[0];
                e.Effects=SafePinEffect(e.AllowedEffects);
                Dispatcher.BeginInvoke(new Action(delegate{if(!closed)StackActions.Confirm(this,new Point(),path);}));
                return;
            }
            foreach(var path in Paths(e)) {
                bool folder=Directory.Exists(path);
                string name=folder?new DirectoryInfo(path).Name:Path.GetFileNameWithoutExtension(path);
                var current=layout.Pins.Find(p=>p.IsFolder==folder && (folder?
                    String.Equals(p.Path.TrimEnd('\\'),path.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase):Pin.Key(p.Path)==Pin.Key(path)));
                if(current!=null) {
                    if(layout.Pins.IndexOf(current)<index)index--;
                    layout.Pins.Remove(current);
                }
                layout.Pins.Insert(index++, current ?? new Pin(name,path){StackMode=folder?1:-1});
                e.Effects=SafePinEffect(e.AllowedEffects);
            }
            if(e.Effects!=DragDropEffects.None) { Save(); Alert(Ui.T("已固定到 Dock","已釘選至 Dock","Pinned to Dock"),Ui.T("左右拖动图标可调整顺序。","左右拖曳圖示可調整順序。","Drag icons to reorder them.")); }
        }
    }

    internal static class Program
    {
        [STAThread] static void Main(string[] args)
        {
            if(args.Length>0 && args[0]=="--taskbar-recovery"){ Taskbar.Recover(args); return; }
            if(args.Length>0 && args[0]=="--install-update"){ Environment.ExitCode=UpdateInstall.Run(args);return; }
            AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges",false);
            Ui.Refresh();
            Run(args);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void Run(string[] args)
        {
            bool created;
            using(var single=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\LumaDock.Show.14B41B67",out created)) {
                if(!created) { single.Set(); return; }
                ResidentMemory.Configure();
                // These small, mostly idle transparent surfaces use pre-rendered icons.
                RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
                var app=new Application { ShutdownMode=ShutdownMode.OnMainWindowClose };
                DockWindow dock=null;
                try {
                    dock=new DockWindow(single);
                    if(args.Length==3 && (args[0]=="--updated" || args[0]=="--rolled-back"))
                        dock.Loaded+=delegate {dock.UpdateStarted(args);};
                    app.Run(dock);
                }
                catch(Exception ex) {
                    if(dock!=null)dock.RestoreTaskbar();
                    if(args.Length==3 && args[0]=="--updated")return;
                    MessageBox.Show(Ui.T("LumaDock 运行中断。\n","LumaDock 已停止運作。\n","LumaDock stopped unexpectedly.\n")+ex.Message,"LumaDock");
                } finally { if(dock!=null)dock.RestoreTaskbar(); }
            }
        }
    }
}


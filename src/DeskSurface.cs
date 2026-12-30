using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace LumaDock
{
    // A small surface per zone, never a full-display transparent overlay. No
    // topmost desktop windows, shell parenting or input hooks into Explorer.
    internal abstract class DeskSurface : Window
    {
        [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr handle,int command);
        [DllImport("user32.dll")]static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr handle,IntPtr after,int x,int y,int w,int h,uint flags);
        [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr handle,int index);
        [DllImport("user32.dll")]static extern bool IsIconic(IntPtr handle);
        protected readonly StackBoard board;
        protected readonly GlassCard card;
        protected readonly Grid content=new Grid();
        protected const int Pad=10;
        // The shell can change both the HWND and WPF's window properties.
        // Keep the intended card in DIPs independently of either one.
        internal Rect Box {get;private set;}
        internal double CardWidth {get{return Box.Width;}}
        static readonly Brush Soft=Tint();
        static readonly Brush Over=Icons.B("#31FFFFFF");
        static readonly Brush DropBorder=Icons.B("#FF82DDFF");
        static readonly Brush Subtle=Icons.B("#C5EFF6FF");
        static readonly FontFamily Symbols=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        IntPtr handle;
        bool stopped;
        static Brush Tint()
        {
            var g=new LinearGradientBrush{StartPoint=new Point(.1,0),EndPoint=new Point(.45,1)};
            g.GradientStops.Add(new GradientStop(Icons.ColorOf("#854D637E"),0));
            g.GradientStops.Add(new GradientStop(Icons.ColorOf("#80253854"),.28));
            g.GradientStops.Add(new GradientStop(Icons.ColorOf("#9620324B"),1));
            g.Freeze();return g;
        }

        protected DeskSurface(StackBoard board,bool widget=false,bool textOnly=false)
        {
            this.board=board;
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
            ShowInTaskbar=false;ShowActivated=false;AllowsTransparency=true;
            Background=Brushes.Transparent;Foreground=Brushes.White;
            FontFamily=Ui.Font;UseLayoutRounding=true;
            card=new GlassCard{Margin=new Thickness(Pad),CornerRadius=new CornerRadius(23),Child=content,
                BorderThickness=new Thickness(1),BorderBrush=Glass.Rim,Background=Glass.Pane};
            if(textOnly){
                card.Child=null;content.Margin=new Thickness(Pad);Content=content;
            }else{
                if(widget){
                    card.CornerRadius=new CornerRadius(19);
                    card.Background=Icons.Gradient("#BB1B222C","#A5181B24");
                    card.BorderThickness=new Thickness(.8);
                    card.BorderBrush=Icons.Gradient("#52FFFFFF","#1BFFFFFF");
                }
                new Frost(card,widget?Icons.Gradient("#760F151C","#8A11141B"):Soft,true);
                Content=card;
            }
            SourceInitialized+=delegate{
                Glass.ToolWindow(this,true);
                handle=new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(handle).AddHook(OnPosition);
            };
            Loaded+=delegate{Lower();AlignFrame(true);Enter(content);};
            Closed+=delegate{stopped=true;};
        }
        static IntPtr Desktop()
        {
            return IconGuard.DesktopHandle!=IntPtr.Zero?IconGuard.DesktopHandle:GetShellWindow();
        }
        // Pin just in front of Explorer's desktop and behind ordinary windows.
        // HWND_BOTTOM alone can place the surface behind a wallpaper host.
        protected void Lower()
        {
            if(handle==IntPtr.Zero || stopped)return;
            var desktop=Desktop();
            if(desktop==IntPtr.Zero)return;
            var above=GetWindow(desktop,3);
            if(above==handle)return;
            if(above!=IntPtr.Zero && (GetWindowLong(above,-20)&8)!=0)above=IntPtr.Zero;
            SetWindowPos(handle,above,0,0,0,0,0x213);
        }
        IntPtr OnPosition(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled)
        {
            // Ctrl+Win+D and Show Desktop can briefly minimize a tool window.
            if(msg==5 && w.ToInt64()==1 && !stopped)
                Dispatcher.BeginInvoke(new Action(delegate{KeepOnDesktop();}));
            if((msg==0x7E || msg==0x2E0) && !stopped)InterruptLayout();
            return IntPtr.Zero;
        }
        protected virtual void InterruptLayout() {}
        internal void KeepOnDesktop(bool realign=false)
        {
            if(stopped || !IsVisible || handle==IntPtr.Zero)return;
            if(IsIconic(handle)){WindowState=WindowState.Normal;Lower();}
            if(WindowState==WindowState.Normal)AlignFrame(realign);
            // Do not reshuffle every glass layer on the regular Dock tick.
            var desktop=Desktop();
            if(desktop==IntPtr.Zero)return;
            var ptr=handle;
            for(int i=0;i<128;i++){
                ptr=GetWindow(ptr,2);
                if(ptr==desktop)return;
                if(ptr==IntPtr.Zero)break;
            }
            Lower();
        }
        protected void Frame(Rect box)
        {
            Box=box;
            Width=box.Width+2*Pad;Height=box.Height+2*Pad;
            Left=box.Left-Pad;Top=box.Top-Pad;
        }
        void AlignFrame(bool force)
        {
            if(Box.Width<=0 || Box.Height<=0)return;
            if(IsMouseCaptured || (HasAnimatedProperties &&
                (Height!=(double)GetAnimationBaseValue(HeightProperty) || Top!=(double)GetAnimationBaseValue(TopProperty))))return;
            var target=Box;
            target.Inflate(Pad,Pad);
            double epsilon=1/Display.Scale;
            if(force || !(Math.Abs(Left-target.Left)<=epsilon && Math.Abs(Top-target.Top)<=epsilon &&
                Math.Abs(Width-target.Width)<=epsilon && Math.Abs(Height-target.Height)<=epsilon))Frame(Box);
            Display.Align(handle,Display.Pixels(target.Left),Display.Pixels(target.Top),
                Display.Pixels(target.Width),Display.Pixels(target.Height),1);
        }
        protected static void Enter(UIElement target)
        {
            if(!SystemParameters.ClientAreaAnimation)return;
            var move=new TranslateTransform();
            target.RenderTransform=move;
            move.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(5,0,TimeSpan.FromMilliseconds(205)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
            target.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.15,1,TimeSpan.FromMilliseconds(160)){FillBehavior=FillBehavior.Stop});
        }
        protected static TextBlock Text(string s,double size,bool light=false)
        {
            return new TextBlock{Text=s,FontSize=size,FontWeight=light?FontWeights.Normal:FontWeights.SemiBold,
                TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,
                Foreground=light?Subtle:Brushes.White};
        }
        protected static Border IconButton(string glyph,string hint,Action action)
        {
            var mark=Text(glyph,13);
            mark.FontFamily=Symbols;mark.HorizontalAlignment=HorizontalAlignment.Center;
            var b=new Border{Width=27,Height=27,CornerRadius=new CornerRadius(13.5),
                Child=mark,Cursor=Cursors.Hand,Background=Brushes.Transparent,ToolTip=hint};
            System.Windows.Automation.AutomationProperties.SetName(b,hint);
            b.MouseEnter+=delegate{b.Background=Over;};
            b.MouseLeave+=delegate{b.Background=Brushes.Transparent;};
            b.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;};
            b.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;action();};
            return b;
        }
        // Retarget from the actual scale on rapid reversals. The base value is
        // the destination, so a finished animation never has to hold its frame.
        internal static void Zoom(ScaleTransform zoom,double target)
        {
            bool animate=SystemParameters.ClientAreaAnimation;
            if(!animate)target=1;
            if(animate && (double)zoom.GetAnimationBaseValue(ScaleTransform.ScaleXProperty)==target)return;
            double from=zoom.ScaleX;
            AnimationClock clock=null;
            if(animate && Math.Abs(target-from)>.001) {
                var motion=new DoubleAnimation(from,target,TimeSpan.FromMilliseconds(target<1?65:target>1?125:155)){
                    EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
                motion.Freeze();
                clock=(AnimationClock)motion.CreateClock(false);
            }
            zoom.ApplyAnimationClock(ScaleTransform.ScaleXProperty,clock);
            zoom.ApplyAnimationClock(ScaleTransform.ScaleYProperty,clock);
            zoom.ScaleX=zoom.ScaleY=target;
        }
        protected static void Spring(Border b,FrameworkElement tile)
        {
            var zoom=new ScaleTransform();
            tile.RenderTransformOrigin=new Point(.5,.62);tile.RenderTransform=zoom;
            b.MouseEnter+=delegate{b.Background=Over;Zoom(zoom,1.085);};
            b.MouseLeave+=delegate{b.Background=Brushes.Transparent;Zoom(zoom,1);};
            b.PreviewMouseLeftButtonDown+=delegate{Zoom(zoom,.92);};
            b.PreviewMouseLeftButtonUp+=delegate{Zoom(zoom,b.IsMouseOver?1.085:1);};
            b.LostMouseCapture+=delegate{Zoom(zoom,b.IsMouseOver?1.085:1);};
        }
        protected void Popup(Commands menu,Point pos)
        {
            FolderStack.CloseCurrent();
            var area=Display.WorkArea;
            var bottom=pos.Y+menu.Height+28;
            bool down=bottom<area.Bottom;
            var w=new Flyout(menu,pos.X,down?pos.Y:Math.Max(area.Top+menu.Height+26,pos.Y),7,down);
            w.Show();w.Activate();
        }
        protected static Rect Anchor(FrameworkElement target)
        {
            var p=target.PointToScreen(new Point());
            var q=target.PointToScreen(new Point(target.ActualWidth,target.ActualHeight));
            return new Rect(p.X/Display.Scale,p.Y/Display.Scale,(q.X-p.X)/Display.Scale,(q.Y-p.Y)/Display.Scale);
        }
        // A Link drop communicates that the source is to be left untouched.
        protected void AcceptLinks(UIElement where,Action<string[]> receive)
        {
            where.AllowDrop=true;
            DragEventHandler over=(s,e)=>{
                e.Handled=true;
                e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?e.AllowedEffects&DragDropEffects.Link:DragDropEffects.None;
                if(e.Effects!=DragDropEffects.None)card.BorderBrush=DropBorder;
            };
            where.DragEnter+=over;where.DragOver+=over;
            where.DragLeave+=delegate{card.BorderBrush=Glass.Rim;};
            where.Drop+=(s,e)=>{
                e.Handled=true;e.Effects=DragDropEffects.None;card.BorderBrush=Glass.Rim;
                if((e.AllowedEffects&DragDropEffects.Link)==0)return;
                var paths=e.Data.GetData(DataFormats.FileDrop) as string[];
                if(paths==null || paths.Length==0 || !paths.All(DeskZone.Local))return;
                e.Effects=DragDropEffects.Link;
                receive(paths);
            };
        }
    }

    internal sealed class DeskShelf : DeskSurface
    {
        string dragPath;
        bool multiColumn;
        int? arriving;
        Border highlight;
        Border pending;
        readonly DispatcherTimer dwell=new DispatcherTimer(DispatcherPriority.Background);
        static readonly Brush DropTint=Icons.B("#873389F6"),DropEdge=Icons.B("#CCE1F8FF");
        internal DeskShelf(StackBoard b):base(b)
        {
            Title="LumaDock.Stacks";
            dwell.Tick+=delegate{
                var tile=pending;
                CancelPeek();
                if(tile==null || !tile.IsLoaded || !tile.IsMouseOver || !IsVisible || dragPath!=null ||
                    !FolderStack.CanPeek(this) || Mouse.LeftButton!=MouseButtonState.Released ||
                    Mouse.RightButton!=MouseButtonState.Released || Mouse.Captured!=null ||
                    Application.Current.Windows.OfType<Flyout>().Any(w=>w.IsVisible))return;
                Expand(tile,(DeskGroup)tile.Tag,true);
            };
            Closed+=delegate{CancelPeek();};
            MouseRightButtonUp+=delegate{Menu();};
            // A private in-process drag session identifies the source. Never
            // interpret an external data format as a request to reclassify.
            card.PreviewDragEnter+=RouteDrag;
            card.PreviewDragOver+=RouteDrag;
            card.PreviewDrop+=RouteDrag;
            card.PreviewDragLeave+=delegate{Highlight(null);};
            AcceptLinks(card,paths=>{
                if(paths.Length==1 && Directory.Exists(paths[0]))board.Map(paths[0]);
                else board.Create(paths);
            });
        }
        void CancelPeek(){dwell.Stop();pending=null;}
        protected override void InterruptLayout(){CancelPeek();}
        void Hover(Border tile,DeskGroup group)
        {
            CancelPeek();
            if(dragPath!=null || Mouse.LeftButton!=MouseButtonState.Released ||
                FolderStack.TrackGroup(this,group,true) || !FolderStack.CanPeek(this))return;
            pending=tile;
            // Crossing the left column on the way into an open panel must not
            // eagerly swap the folder under the pointer.
            bool crossing=FolderStack.IsOpen && multiColumn && Canvas.GetLeft(tile)<15;
            dwell.Interval=TimeSpan.FromMilliseconds(crossing?345:FolderStack.IsOpen?155:225);
            dwell.Start();
        }
        internal void DragItem(Border origin,ImageSource image,string path,DataObject data,DragDropEffects allowed)
        {
            CancelPeek();
            dragPath=path;
            try {StackDrag.Run(origin,image,data,allowed);}
            finally {dragPath=null;Highlight(null);}
        }
        void Highlight(Border next)
        {
            if(highlight==next)return;
            if(highlight!=null) {
                highlight.Background=Brushes.Transparent;
                highlight.BorderBrush=Brushes.Transparent;
            }
            highlight=next;
            if(next!=null){next.Background=DropTint;next.BorderBrush=DropEdge;}
        }
        void RouteDrag(object sender,DragEventArgs e)
        {
            if(dragPath==null)return;
            e.Handled=true;
            var hit=e.OriginalSource as Visual;
            while(hit!=null && hit!=card && !(hit is Border && ((Border)hit).Tag is DeskGroup))
                hit=VisualTreeHelper.GetParent(hit) as Visual;
            var tile=hit as Border;
            var group=tile==null?null:tile.Tag as DeskGroup;
            bool valid=group!=null && group.Kind!=0 && (e.AllowedEffects&DragDropEffects.Link)!=0 &&
                !group.Paths.Contains(dragPath,StringComparer.OrdinalIgnoreCase);
            if(e.RoutedEvent==DragDrop.PreviewDropEvent){
                Highlight(null);
                if(valid){
                    arriving=group.Kind;
                    try {valid=board.Assign(dragPath,group.Kind);}
                    finally {arriving=null;}
                }
            }else Highlight(valid?tile:null);
            e.Effects=valid?DragDropEffects.Link:DragDropEffects.None;
        }
        internal bool IsAssigned(string path){return board.Prefs.Overrides.ContainsKey(path);}
        internal void ResetItem(string path){board.ResetItem(path);}
        internal int StackMode(int kind)
        {
            int mode;
            return board.Prefs.StackModes.TryGetValue(kind,out mode)?mode:0;
        }
        internal void SetStackMode(int kind,int mode)
        {
            if(mode==0)board.Prefs.StackModes.Remove(kind);
            else board.Prefs.StackModes[kind]=mode;
            board.Save();
        }
        void Expand(Border tile,DeskGroup group,bool peek=false)
        {
            CancelPeek();
            // Anchor beside the whole shelf. In a two-column arrangement the
            // open stack must leave every drop target exposed.
            var anchor=Anchor(tile);
            var box=Box;
            anchor.X=box.Left;anchor.Width=box.Width;
            FolderStack.ShowGroup(this,anchor,group.Name,group.Paths,group,peek);
        }
        internal void GroupMenu(DeskGroup group,Point point,Action expand=null)
        {
            CancelPeek();
            var m=new Commands{Width=Ui.IsEnglish?244:202};
            if(expand!=null)m.Add(Ui.T("展开分类","展開分類","Open Stack"),expand);
            if(group.Kind==0)
                m.Add(Ui.T("隐藏最近添加","隱藏最近加入","Hide Recent"),()=>board.HideGroup(0));
            else if(group.Kind!=DeskGroup.Unsorted)
                m.Add(Ui.T("删除分类 · 保留文件","刪除分類 · 保留檔案","Remove Stack, Keep Files"),()=>board.HideGroup(group.Kind),false,true);
            board.RestoreCommand(m);
            if(m.Children.Count>0)Popup(m,point);
        }
        void Menu()
        {
            var m=new Commands{Width=Ui.IsEnglish?250:214};
            board.FillMenu(m);
            m.Rule();
            m.Add(Ui.T("打开桌面文件夹","開啟桌面資料夾","Open Desktop Folder"),()=>Pin.Open(new Pin("Desktop",StackBoard.DesktopPath)));
            m.Add(Ui.T("回收站","資源回收筒","Recycle Bin"),()=>Pin.Open(new Pin("Recycle Bin","shell:RecycleBinFolder")));
            var box=Box;
            Popup(m,new Point(box.Left-m.Width/2-11,Math.Min(box.Top,board.Work.Bottom-m.Height-32)));
        }
        internal static int Columns(int count,double available,double width,double lane)
        {
            int rows=Math.Max(1,(int)Math.Floor((available-47)/78));
            int limit=Math.Max(1,(int)((width-14)/lane));
            return Math.Min(limit,Math.Max(1,(count+rows-1)/rows));
        }
        internal void Fill(DeskGroup[] groups)
        {
            CancelPeek();
            FolderStack.RefreshGroup(this,groups);
            FontFamily=Ui.Font;
            var area=board.Work;
            int count=Math.Max(1,groups.Length);
            double lane=Ui.IsEnglish?99:91;
            int columns=Columns(count,area.Height,area.Width,lane);
            multiColumn=columns>1;
            int rows=(count+columns-1)/columns;
            double cell=Math.Max(62,Math.Min(95,Math.Floor((area.Height-47)/rows)));
            double width=columns*lane+14,height=47+cell*rows;
            double scale=Math.Min(1,Math.Min(area.Width/width,area.Height/height));
            Frame(new Rect(area.Right-width*scale,area.Top,width*scale,height*scale));
            var grid=new Canvas{Width=width-2,Height=height-2};
            if(scale<1)grid.LayoutTransform=new ScaleTransform(scale,scale);
            var add=IconButton("\uE710",Ui.T("新建自由分区","新增自由分區","New Desktop Zone"),()=>board.Create(null));
            var more=IconButton("\uE712",Ui.T("桌面整理","桌面整理","Desktop Stacks"),Menu);
            Canvas.SetLeft(add,10);Canvas.SetTop(add,7);
            Canvas.SetLeft(more,width-39);Canvas.SetTop(more,7);
            grid.Children.Add(add);grid.Children.Add(more);
            var rule=new Border{Width=width-32,Height=1,Background=Icons.B("#37FFFFFF")};
            Canvas.SetLeft(rule,15);Canvas.SetTop(rule,36);grid.Children.Add(rule);
            if(groups.Length==0) {
                var empty=Text(Ui.T("桌面为空","桌面空白","Empty"),12,true);
                empty.Width=width;empty.TextAlignment=TextAlignment.Center;
                Canvas.SetTop(empty,66);grid.Children.Add(empty);
            }
            for(int i=0;i<groups.Length;i++){
                var group=groups[i];
                var image=StackArt.Pile(group.Paths,cell-31);
                var label=Text(group.Name,Ui.IsEnglish?11.6:12.5);
                label.HorizontalAlignment=HorizontalAlignment.Center;label.Margin=new Thickness(0,0,0,4);
                var body=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Children={image,label}};
                var number=Text(group.Paths.Length.ToString(),10.5);
                number.HorizontalAlignment=HorizontalAlignment.Center;
                var badge=new Border{CornerRadius=new CornerRadius(9),Height=18,MinWidth=18,Padding=new Thickness(4,0,4,0),
                    BorderBrush=Icons.B("#7AFEFFFF"),BorderThickness=new Thickness(.75),Background=Icons.B("#E1395479"),
                    HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Child=number,Margin=new Thickness(0,4,7,0)};
                var tile=new Border{Width=lane-2,Height=cell-2,CornerRadius=new CornerRadius(16),Background=Brushes.Transparent,
                    AllowDrop=true,Tag=group,BorderBrush=Brushes.Transparent,BorderThickness=new Thickness(1),
                    Cursor=Cursors.Hand,Child=new Grid{Children={body,badge}}};
                // The last file can empty the source stack and reflow both columns.
                // Follow the destination instead of flashing its old screen position.
                if(arriving==group.Kind && SystemParameters.ClientAreaAnimation){
                    var glow=DropTint.Clone();
                    glow.Opacity=0;
                    tile.Background=glow;
                    glow.BeginAnimation(Brush.OpacityProperty,new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(520)){
                        EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
                }
                System.Windows.Automation.AutomationProperties.SetName(tile,group.Name+" "+number.Text);
                Spring(tile,image);
                tile.MouseEnter+=delegate{Hover(tile,group);};
                tile.MouseLeave+=delegate{
                    if(pending==tile)CancelPeek();
                    FolderStack.TrackGroup(this,group,false);
                };
                tile.MouseLeftButtonUp+=(s,e)=>{
                    e.Handled=true;
                    Expand(tile,group);
                };
                tile.MouseRightButtonUp+=(s,e)=>{
                    e.Handled=true;
                    var pos=tile.PointToScreen(e.GetPosition(tile));
                    GroupMenu(group,new Point(pos.X/Display.Scale,pos.Y/Display.Scale),()=>Expand(tile,group));
                };
                Canvas.SetLeft(tile,7+(i/rows)*lane); Canvas.SetTop(tile,41+i%rows*cell);
                grid.Children.Add(tile);
            }
            content.Children.Clear();content.Children.Add(grid);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace LumaDock
{
    // Dragging never advertises Move. Recycling is a separate confirmed action.
    internal sealed class FolderStack : Window
    {
        internal static readonly ImageSource DockIcon=MakeFolder();
        static readonly Brush Muted=Icons.B("#D9DAEAFF"),Hover=Icons.B("#36FFFFFF"),Active=Icons.B("#6048A9FF");
        static readonly Brush Caption=Icons.Gradient("#C3475F7D","#D71C2A43"),CaptionHover=Icons.B("#F02271CC");
        static readonly FontFamily Symbols=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        static FolderStack current;
        internal static bool IsOpen {get{return current!=null;}}
        internal static bool IsShowing(Pin pin) {return current!=null && !current.retreating && current.pin==pin;}
        internal static bool CanPeek(DeskShelf shelf)
        {
            var w=current;
            return w==null || (w.shelf==shelf && (w.peek || w.retreating) && !w.closing &&
                !w.dragging && w.itemPanel==null);
        }
        internal static bool TrackGroup(DeskShelf shelf,DeskGroup group,bool inside)
        {
            var w=current;
            if(w==null || w.retreating || w.shelf!=shelf || w.category==null || w.category.Kind!=group.Kind || !w.peek)return false;
            w.TrackAnchor(inside);
            return true;
        }
        internal static void RefreshGroup(DeskShelf shelf,DeskGroup[] groups)
        {
            var w=current;
            if(w==null || w.shelf!=shelf || w.category==null || w.dragging || w.closing || w.retreating)return;
            var next=Array.Find(groups,g=>g.Kind==w.category.Kind);
            if(next==null){w.Close();return;}
            // A file watcher replaces all shelf tiles. Retain the click target
            // even when an unrelated category was the only one that changed.
            if(w.peek)w.TrackAnchor(false);
            w.category=next;w.group=next.Paths;
            if(w.level.Folder!=null || w.items.SequenceEqual(w.group))return;
            w.items=w.group;
            w.RenderPage(false);
        }
        internal static void TrackDock(Pin hovered)
        {
            var w=current;
            if(w!=null && w.peek && !w.retreating && w.pin!=null)w.TrackAnchor(w.pin==hovered);
        }
        internal static void ToggleOpen()
        {
            if(current==null)return;
            if(current.peek)current.KeepOpen();else Collapse();
        }
        internal static void CloseCurrent()
        {
            var previous=current;
            if(previous!=null && !previous.dragging)previous.Close();
        }
        internal static void Collapse(){if(current!=null)current.Retreat();}
        internal static string ModeName(int mode)
        {
            return mode==1?Ui.T("扇形","扇形","Fan"):mode==2?Ui.T("列表","列表","List"):Ui.T("网格","格狀","Grid");
        }
        internal static void ShowGroup(Window owner,Rect anchor,string title,string[] paths,DeskGroup category=null,bool peek=false)
        {
            if(current!=null && !current.retreating && current.pin==null && current.anchor==anchor && current.group==paths) {
                if(!peek)ToggleOpen();
                return;
            }
            // A hover crossing between categories can keep the HWND and glass.
            // Never retarget a click-locked panel, nested folder, menu or drag.
            var popup=current;
            if(peek && popup!=null && popup.peek && !popup.retreating && popup.shelf==owner &&
                popup.shelf!=null && popup.level.Folder==null && CanPeek(popup.shelf)) {
                popup.anchor=anchor;
                popup.TrackAnchor(true);
            } else {
                popup=new FolderStack(owner,anchor,null,null);
                if(peek)popup.StartPeek();
            }
            popup.zone=owner as ZoneWindow;
            popup.shelf=owner as DeskShelf;
            popup.category=category;
            // A hover transition can reuse the same window for a different group.
            popup.mode=popup.zone!=null?popup.zone.StackMode:
                popup.shelf!=null && category!=null?popup.shelf.StackMode(category.Kind):0;
            popup.level=new Level{Title=title};
            popup.group=popup.items=paths??new string[0];
            popup.RenderPage(true);
        }
        internal static void ShowFolder(Window owner,Rect anchor,Pin pin,Action save,bool peek=false)
        {
            var popup=new FolderStack(owner,anchor,pin,save);
            if(peek)popup.StartPeek();
            popup.mode=pin.StackMode;
            popup.Navigate(new Level{Title=pin.Name,Folder=pin.Path});
        }

        sealed class Level
        {
            internal string Title,Folder;
            internal int Page;
        }
        readonly Stack<Level> history=new Stack<Level>();
        Rect anchor;
        Border frame;
        readonly Pin pin;
        readonly Action save;
        Level level;
        string[] items,group;
        bool failed,dragging,closing,retreating;
        Flyout itemPanel;
        ZoneWindow zone;
        DeskShelf shelf;
        DeskGroup category;
        bool peek,onAnchor;
        DispatcherTimer leave;
        readonly List<UIElement> leaves=new List<UIElement>(8);
        readonly List<Border> tags=new List<Border>(8);
        readonly List<Frost> lenses=new List<Frost>(8);
        readonly DispatcherTimer settle=new DispatcherTimer(DispatcherPriority.Background);
        bool fanAbove;
        int towardSide;
        int mode,pages,capacity;
        volatile int serial;
        int pendingEvent;
        FileSystemWatcher watcher;
        readonly DispatcherTimer debounce=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(260)};

        FolderStack(Window owner,Rect anchor,Pin pin,Action save)
        {
            CloseCurrent();
            current=this;
            this.anchor=anchor;this.pin=pin;this.save=save;
            WindowStyle=WindowStyle.None;
            ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=Topmost=UseLayoutRounding=true;
            ShowInTaskbar=false;
            Background=Brushes.Transparent;
            FontFamily=Ui.Font;
            Foreground=Brushes.White;
            Title="LumaDock · "+Ui.T("堆叠","堆疊","Stack");
            SourceInitialized+=delegate{Glass.ToolWindow(this,false);};
            if(owner!=null)owner.Closed+=ParentClosed;
            Deactivated+=delegate{if(itemPanel==null)Retreat();};
            Closing+=delegate {
                closing=true;serial++;ClearGlass();
                if(leave!=null)leave.Stop();
                if(owner!=null)owner.Closed-=ParentClosed;
                if(current==this)current=null;
                Unwatch();
            };
            debounce.Tick+=delegate{debounce.Stop();if(!closing && !dragging)ReadLevel();};
            // Clip each caption only once it reaches its final position. No
            // native window resizing or blur-region updates during the fan wave.
            settle.Tick+=delegate{
                settle.Stop();
                if(closing || retreating)return;
                foreach(var tag in tags)if(tag.IsLoaded)lenses.Add(new Frost(tag,Glass.FrostedCard));
            };
            PreviewMouseWheel+=(s,e)=>{Page(e.Delta>0?-1:1);e.Handled=true;};
            PreviewKeyDown+=(s,e)=>{
                switch(e.Key) {
                    case Key.Escape:Retreat();break;
                    case Key.Back:Back();break;
                    case Key.Left:case Key.PageUp:case Key.Up:Page(-1);break;
                    case Key.Right:case Key.PageDown:case Key.Down:Page(1);break;
                    default:return;
                }
                e.Handled=true;
            };
            MouseLeftButtonDown+=(s,e)=>{if(!e.Handled)Retreat();};
        }
        // A hover preview must not take focus from the foreground application.
        // Wait on exit only, so the gap and a neighbouring column are traversable.
        void StartPeek()
        {
            peek=onAnchor=true;
            ShowActivated=false;
            leave=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(400)};
            leave.Tick+=delegate{
                leave.Stop();
                if(peek && !onAnchor && !IsMouseOver && itemPanel==null && !dragging)Retreat();
            };
            MouseEnter+=delegate{leave.Stop();};
            MouseLeave+=delegate{if(peek && !onAnchor && !closing && !retreating)leave.Start();};
            PreviewMouseDown+=delegate{if(peek)KeepOpen();};
        }
        void TrackAnchor(bool inside)
        {
            if(inside==onAnchor)return;
            onAnchor=inside;
            if(inside || IsMouseOver)leave.Stop();
            else leave.Start();
        }
        void KeepOpen()
        {
            peek=false;leave.Stop();
            ShowActivated=true;
            if(IsVisible && !IsActive)Activate();
        }
        internal void OwnPanel(Flyout next)
        {
            var prior=itemPanel;
            itemPanel=next;
            next.Owner=this;
            next.Closed+=delegate{
                if(itemPanel!=next)return;
                itemPanel=null;
                // The menu can hand focus straight to its confirmation panel.
                Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(delegate{
                    if(!closing && itemPanel==null && !IsActive)Retreat();
                }));
            };
            if(prior!=null)prior.Close();
        }
        internal static void Forget(string path)
        {
            var w=current;
            if(w==null || w.closing || w.retreating)return;
            if(w.group!=null)
                w.group=w.group.Where(p=>!String.Equals(p,path,StringComparison.OrdinalIgnoreCase)).ToArray();
            if(w.level.Folder!=null){w.ReadLevel();return;}
            if(w.items==null || !w.items.Contains(path,StringComparer.OrdinalIgnoreCase))return;
            w.items=w.group;
            if(w.items.Length==0)w.Close();else w.RenderPage(false);
        }
        void ClearGlass()
        {
            settle.Stop();
            foreach(var glass in lenses)glass.Dispose();
            lenses.Clear();tags.Clear();
        }
        void Retreat()
        {
            if(closing || dragging || retreating)return;
            if(!IsVisible || !SystemParameters.ClientAreaAnimation || (frame==null && leaves.Count==0)){Close();return;}
            retreating=true;
            if(leave!=null)leave.Stop();
            ClearGlass();
            IsHitTestVisible=false;
            serial++;Unwatch();
            if(frame!=null) {
                var body=frame.Child;
                var shift=body.RenderTransform as TranslateTransform;
                if(shift==null)body.RenderTransform=shift=new TranslateTransform();
                var fade=new DoubleAnimation(0,TimeSpan.FromMilliseconds(88));
                shift.BeginAnimation(towardSide!=0?TranslateTransform.XProperty:TranslateTransform.YProperty,
                    new DoubleAnimation(5*(towardSide!=0?towardSide:fanAbove?1:-1),fade.Duration){
                        EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseIn}});
                fade.Completed+=delegate{if(!closing)Close();};
                body.BeginAnimation(OpacityProperty,fade);
                return;
            }
            for(int i=0;i<leaves.Count;i++) {
                int pos=fanAbove?leaves.Count-i-1:i;
                var element=leaves[i];
                var shift=element.RenderTransform as TranslateTransform;
                if(shift==null)element.RenderTransform=shift=new TranslateTransform();
                var wait=TimeSpan.FromMilliseconds((leaves.Count-pos-1)*12);
                var fall=new DoubleAnimation((fanAbove?1:-1)*(25+pos*34),TimeSpan.FromMilliseconds(130)){
                    BeginTime=wait,EasingFunction=new CubicEase{EasingMode=EasingMode.EaseIn}};
                shift.BeginAnimation(TranslateTransform.YProperty,fall);
                shift.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(pos*pos*1.2,fall.Duration){BeginTime=wait});
                var fade=new DoubleAnimation(0,fall.Duration){BeginTime=wait};
                if(pos==0)fade.Completed+=delegate{if(!closing)Close();};
                element.BeginAnimation(OpacityProperty,fade);
            }
        }
        void ParentClosed(object sender,EventArgs e){if(!closing)Close();}
        void Unwatch()
        {
            debounce.Stop();
            if(watcher!=null){watcher.Dispose();watcher=null;}
        }
        void Changed(object sender,FileSystemEventArgs e)
        {
            if(System.Threading.Interlocked.Exchange(ref pendingEvent,1)!=0)return;
            Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                System.Threading.Interlocked.Exchange(ref pendingEvent,0);
                if(closing || watcher==null)return;
                debounce.Stop();debounce.Start();
            }));
        }
        void Navigate(Level next)
        {
            Unwatch();serial++;
            level=next;
            failed=false;
            if(level.Folder==null){items=group;RenderPage(true);return;}
            items=null;
            try {
                watcher=new FileSystemWatcher(level.Folder){NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName};
                watcher.Created+=Changed;watcher.Renamed+=Changed;watcher.Deleted+=Changed;
                watcher.EnableRaisingEvents=true;
            } catch(Exception){Unwatch();}
            ReadLevel();
        }
        async void ReadLevel()
        {
            int id=++serial;
            string folder=level.Folder;
            var scan=Task.Run(delegate{
                var files=new List<string>();
                foreach(var file in new DirectoryInfo(folder).EnumerateFileSystemInfos()) {
                    if(id!=serial)return null;
                    if((file.Attributes&(FileAttributes.Hidden|FileAttributes.System))==0)files.Add(file.FullName);
                }
                files.Sort(StringComparer.CurrentCultureIgnoreCase);
                return files.ToArray();
            });
            if(items==null && !scan.IsCompleted) {
                await Task.WhenAny(scan,Task.Delay(120));
                if(id==serial && !scan.IsCompleted)RenderPage(false);
            }
            string[] result=null;
            try {result=await scan;}catch(Exception){}
            if(id!=serial || closing)return;
            if(items!=null && (result==null?failed:!failed && items.SequenceEqual(result)))return;
            bool animate=items==null;
            failed=result==null;
            items=result??new string[0];
            if(!dragging)RenderPage(animate);
        }
        void Back()
        {
            if(history.Count>0)Navigate(history.Pop());
        }
        void Open(string path)
        {
            if(SystemTools.IsTool(path)){Close();SystemTools.Open(path);return;}
            if(Directory.Exists(path)) {
                history.Push(level);
                Navigate(new Level{Title=Path.GetFileName(path),Folder=path});
                return;
            }
            Close();
            Pin.Open(new Pin(Path.GetFileName(path),path));
        }
        void Page(int delta)
        {
            if(dragging || level.Page+delta<0 || level.Page+delta>=pages)return;
            level.Page+=delta;
            RenderPage(false,-1,delta);
        }
        void Switch(int next)
        {
            if(mode==next)return;
            int first=capacity*level.Page;
            mode=next;
            if(pin!=null) {
                pin.StackMode=mode;
                if(save!=null)save();
            } else if(zone!=null)zone.StackMode=mode;
            else if(shelf!=null && category!=null)shelf.SetStackMode(category.Kind,mode);
            RenderPage(true,first);
        }

        // Only the visible page gets WPF controls and thumbnail requests.
        void RenderPage(bool animate,int first=-1,int direction=0)
        {
            if(closing || retreating)return;
            ClearGlass();leaves.Clear();
            bool motion=SystemParameters.ClientAreaAnimation;
            var work=Display.WorkArea;
            double cx=anchor.Left+anchor.Width/2;
            bool side=pin==null && Math.Max(anchor.Left-work.Left,work.Right-anchor.Right)>=344;
            bool above=pin!=null || anchor.Top-work.Top>=work.Bottom-anchor.Bottom;
            fanAbove=above;
            towardSide=side?(anchor.Left-work.Left>=work.Right-anchor.Right?1:-1):0;
            double span=side?Math.Max(anchor.Left-work.Left,work.Right-anchor.Right):work.Width;
            double room=side?work.Height:above?anchor.Top-work.Top:work.Bottom-anchor.Bottom;
            double available=Math.Max(120,room-34);
            bool fan=mode==1 && items!=null && items.Length!=0;
            int count=items==null?0:items.Length;
            double cell=mode==0?98:fan?57:37;
            double width=Math.Min(Math.Max(250,span-42),mode==0?484:fan?378:368);
            int cols=mode==0?Math.Max(2,(int)(width/92)):1;
            int rows=Math.Max(1,Math.Min(mode==0?4:fan?8:12,(int)((available-91)/cell)));
            capacity=cols*rows;
            pages=Math.Max(1,(count+capacity-1)/capacity);
            level.Page=Math.Min(pages-1,first<0?level.Page:first/capacity);
            int start=level.Page*capacity,visible=Math.Min(capacity,count-start);
            // Keep controls under the pointer even when the last page is shorter.
            int renderedRows=pages>1?rows:(int)Math.Ceiling((double)visible/cols);
            double height=(count==0?76:cell*renderedRows)+43+(pages>1?32:0);
            var body=new StackPanel{Width=width,Height=height};
            var head=Header();
            if(fan) {
                var controls=new StackPanel{Width=width-18};
                controls.Children.Add(head);
                if(pages>1)controls.Children.Add(Pager());
                controls.Height=controls.Children.Cast<FrameworkElement>().Sum(c=>c.Height);
                body.Children.Add(Flyout.Wrap(controls,8));
                height=body.Height=height+23;
            } else body.Children.Add(head);
            if(count==0) {
                body.Children.Add(new Grid{Height=76,Children={Label(items==null?Ui.T("正在读取…","正在讀取…","Loading…"):
                    failed?Ui.T("文件夹不可用","資料夾無法使用","Folder unavailable"):
                    Ui.T("空文件夹","空資料夾","Empty folder"),13,Muted,23)}});
            } else {
                var page=new UniformGrid{Columns=cols,Rows=renderedRows,Height=cell*renderedRows};
                if(fan) {
                    page.Margin=new Thickness(0,5,0,0);
                    if(above)for(int i=visible;i<renderedRows;i++)page.Children.Add(new Border());
                }
                for(int i=0;i<visible;i++) {
                    int pos=fan && above?visible-i-1:i;
                    string path=items[start+pos];
                    var tile=Item(path,width/cols,cell,pos,visible);
                    if(fan)leaves.Add(tile);
                    if(fan && animate && motion)FloatIn(tile,pos,above);
                    page.Children.Add(tile);
                }
                if(direction!=0 && motion)Slide(page,false,8*direction,115);
                body.Children.Add(page);
                if(!fan && pages>1)body.Children.Add(Pager());
            }
            // Keep the rounded blur stationary. Grid/list items share one
            // transition; only a fan needs a separate trajectory per icon.
            bool reuse=!fan && frame!=null;
            if(!fan && animate && motion) {
                int sign=side?towardSide:above?1:-1;
                Slide(body,side,sign*(reuse?6:10),reuse?125:165);
            }
            double w=width+(fan?0:24),h=height+(fan?0:24);
            double scale=Math.Min(1,Math.Min(Math.Max(1,span-28)/w,available/h));
            Width=Math.Ceiling(w*scale)+24;Height=Math.Ceiling(h*scale)+24;
            double left=side?(towardSide>0?anchor.Left-Width:anchor.Right):
                fan?cx-Width+42:cx-Width/2;
            double top=side?anchor.Top+anchor.Height/2-Height/2:above?anchor.Top-Height:anchor.Bottom;
            Left=Math.Max(work.Left,Math.Min(work.Right-Width,left));
            Top=Math.Max(work.Top,Math.Min(work.Bottom-Height,top));
            if(reuse)frame.Child=body;
            else {
                frame=fan?null:Flyout.Wrap(body,11);
                Content=new Viewbox{Child=fan?(FrameworkElement)body:frame,Stretch=Stretch.Uniform,Margin=new Thickness(12)};
            }
            if(!IsVisible){Show();if(!closing && !peek)Activate();}
            if(fan && !closing && !retreating) {
                settle.Interval=TimeSpan.FromMilliseconds(!motion?1:animate?290:135);
                settle.Start();
            }
        }
        static TextBlock Label(string text,double size,Brush color,double height)
        {
            return new TextBlock{Text=text,FontSize=size,Foreground=color,Height=height,
                TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
        }
        static Border Button(string glyph,string tip,Action action,bool selected=false)
        {
            var icon=new TextBlock{Text=glyph,FontFamily=Symbols,FontSize=14,TextAlignment=TextAlignment.Center,
                Foreground=selected?Brushes.White:Muted,VerticalAlignment=VerticalAlignment.Center};
            var idle=selected?Active:Brushes.Transparent;
            var b=new Border{Child=icon,ToolTip=tip,Height=28,Width=31,CornerRadius=new CornerRadius(8),
                Background=idle,Cursor=Cursors.Hand,VerticalAlignment=VerticalAlignment.Center};
            System.Windows.Automation.AutomationProperties.SetName(b,tip);
            b.MouseEnter+=delegate {b.Background=Hover;};
            b.MouseLeave+=delegate {b.Background=idle;};
            b.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;b.Background=Active;};
            b.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;b.Background=idle;action();};
            return b;
        }
        FrameworkElement Header()
        {
            var line=new DockPanel{Height=43,Margin=new Thickness(3,0,3,0)};
            if(history.Count>0)line.Children.Add(Button("\uE72B",Ui.T("返回","返回","Back"),Back));
            var options=new StackPanel{Orientation=Orientation.Horizontal};
            foreach(int m in new[]{1,0,2}) {
                int selected=m;
                options.Children.Add(Button(m==1?"\uE8F1":m==0?"\uF0E2":"\uEA37",ModeName(m),()=>Switch(selected),mode==m));
            }
            var segment=new Border{Child=options,CornerRadius=new CornerRadius(9),Background=Icons.B("#30050C1C"),
                Padding=new Thickness(2),VerticalAlignment=VerticalAlignment.Center};
            DockPanel.SetDock(segment,Dock.Right);
            line.Children.Add(segment);
            if(level.Folder!=null) {
                var explore=Button("\uE8DA",Ui.T("在资源管理器中打开","在檔案總管中開啟","Open in File Explorer"),
                    delegate{Close();Pin.Open(new Pin(level.Title,level.Folder));});
                DockPanel.SetDock(explore,Dock.Right);
                line.Children.Add(explore);
            }
            var name=new TextBlock{Text=level.Title,ToolTip=level.Title,Foreground=Brushes.White,FontWeight=FontWeights.SemiBold,
                FontSize=14,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,
                Margin=new Thickness(history.Count==0?9:3,0,8,0)};
            if(shelf!=null && category!=null && level.Folder==null){
                line.Background=Brushes.Transparent;
                line.MouseRightButtonUp+=(s,e)=>{
                    e.Handled=true;
                    var pos=line.PointToScreen(e.GetPosition(line));
                    shelf.GroupMenu(category,new Point(pos.X/Display.Scale,pos.Y/Display.Scale));
                };
            }
            line.Children.Add(name);
            return line;
        }
        FrameworkElement Pager()
        {
            var row=new StackPanel{Orientation=Orientation.Horizontal,Height=32,HorizontalAlignment=HorizontalAlignment.Center};
            var prev=Button("\uE76B",Ui.T("上一页","上一頁","Previous page"),()=>Page(-1));
            var next=Button("\uE76C",Ui.T("下一页","下一頁","Next page"),()=>Page(1));
            if(level.Page==0){prev.Opacity=.35;prev.IsEnabled=false;}
            if(level.Page+1>=pages){next.Opacity=.35;next.IsEnabled=false;}
            row.Children.Add(prev);
            row.Children.Add(new TextBlock{Text=(level.Page+1)+"  /  "+pages,MinWidth=80,Foreground=Muted,FontSize=12,
                VerticalAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Center});
            row.Children.Add(next);
            return row;
        }
        Border Item(string path,double width,double height,int index,int count)
        {
            bool system=SystemTools.IsTool(path);
            string name=system?SystemTools.Name(path):Path.GetFileName(path);
            string ext=system?"":Path.GetExtension(name).ToLowerInvariant();
            if((ext==".lnk" || ext==".url" || ext==".website" || ext==".appref-ms") && name.Length>ext.Length)
                name=Path.GetFileNameWithoutExtension(name);
            bool grid=mode==0,fan=mode==1;
            double size=grid?49:fan?46:25;
            var icon=StackArt.Tile(path,size);
            var text=new TextBlock{Text=name,TextTrimming=TextTrimming.CharacterEllipsis,Foreground=Brushes.White,
                FontSize=grid?12:13,VerticalAlignment=VerticalAlignment.Center,TextAlignment=grid?TextAlignment.Center:TextAlignment.Left};
            var box=new StackPanel{Orientation=grid?Orientation.Vertical:Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            Border caption=null;
            double bend=0;
            if(fan) {
                bend=78*Math.Pow(index/(double)Math.Max(5,count-1),1.85);
                box.Background=Brushes.Transparent;
                box.HorizontalAlignment=HorizontalAlignment.Right;
                text.MaxWidth=Math.Max(60,width-158);
                caption=new GlassCard{Child=text,Padding=new Thickness(12,6,12,6),Background=Caption,
                    BorderBrush=Glass.Rim,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(15),
                    Margin=new Thickness(0,0,10,0),VerticalAlignment=VerticalAlignment.Center};
                box.Children.Add(caption);box.Children.Add(icon);
                tags.Add(caption);
            } else {
                text.MaxWidth=width-(grid?12:76);
                text.Margin=grid?new Thickness(2,6,2,0):new Thickness(11,0,0,0);
                if(grid) {
                    text.TextWrapping=TextWrapping.Wrap;
                    text.LineHeight=16;text.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
                    text.Height=32;
                } else box.Margin=new Thickness(10,0,0,0);
                box.Children.Add(icon);box.Children.Add(text);
            }
            var tile=new Border{Height=height-2,Margin=new Thickness(1),Background=Brushes.Transparent,
                CornerRadius=new CornerRadius(grid?14:9),Child=box,ToolTip=name,Cursor=Cursors.Hand};
            if(fan) {
                // The space beside and between the leaves is transparent to input.
                tile.HorizontalAlignment=HorizontalAlignment.Right;
                tile.Margin=new Thickness(1,1,8+bend,1);
                tile.Background=null;
            }
            System.Windows.Automation.AutomationProperties.SetName(tile,name);
            var zoom=new ScaleTransform();
            icon.RenderTransform=zoom;
            icon.RenderTransformOrigin=new Point(.5,.5);
            tile.MouseEnter+=delegate{if(fan)caption.Background=CaptionHover;else tile.Background=Hover;DeskSurface.Zoom(zoom,1.085);};
            tile.MouseLeave+=delegate{if(fan)caption.Background=Caption;else tile.Background=Brushes.Transparent;DeskSurface.Zoom(zoom,1);};
            tile.LostMouseCapture+=delegate{DeskSurface.Zoom(zoom,tile.IsMouseOver?1.085:1);};
            Point down=new Point();
            tile.MouseRightButtonUp+=(s,e)=>{
                e.Handled=true;
                if(closing || retreating || dragging)return;
                var pos=tile.PointToScreen(e.GetPosition(tile));
                StackActions.Show(this,new Point(pos.X/Display.Scale,pos.Y/Display.Scale),path,()=>Open(path),menu=>{
                    if(shelf!=null && level.Folder==null && shelf.IsAssigned(path))
                        menu.Add(Ui.T("恢复自动分类","恢復自動分類","Restore Auto Grouping"),delegate{Close();shelf.ResetItem(path);});
                    if(!system && Directory.Exists(path))
                        menu.Add(Ui.T("在资源管理器中打开","在檔案總管中開啟","Open in File Explorer"),delegate{
                            Close();Pin.Open(new Pin(name,path));
                        });
                    if(level.Folder==null && zone!=null && !zone.Zone.Mapped)
                        menu.Add(Ui.T("从分区移除","從分區移除","Remove from Zone"),delegate{zone.Forget(path);Forget(path);});
                });
            };
            tile.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;down=e.GetPosition(tile);if(tile.CaptureMouse())DeskSurface.Zoom(zoom,.92);};
            tile.MouseMove+=(s,e)=>{
                if(!tile.IsMouseCaptured || e.LeftButton!=MouseButtonState.Pressed || (e.GetPosition(tile)-down).Length<6)return;
                bool classify=shelf!=null && level.Folder==null;
                if(system && !classify)return;
                tile.ReleaseMouseCapture();
                dragging=true;
                try {
                    var data=system?new DataObject("LumaDock.VirtualItem","tool"):new DataObject(DataFormats.FileDrop,new[]{path});
                    var allowed=system?DragDropEffects.Link:DragDropEffects.Copy|DragDropEffects.Link;
                    if(classify)shelf.DragItem(tile,icon.Source,path,data,allowed);
                    else StackDrag.Run(tile,icon.Source,data,allowed);
                } catch(System.Runtime.InteropServices.COMException){}
                finally {dragging=false;if(!closing)Close();}
            };
            tile.MouseLeftButtonUp+=(s,e)=>{
                if(!tile.IsMouseCaptured)return;
                e.Handled=true;tile.ReleaseMouseCapture();
                if(new Rect(tile.RenderSize).Contains(e.GetPosition(tile)))Open(path);
            };
            return tile;
        }
        static void Slide(UIElement element,bool horizontal,double distance,int duration)
        {
            var shift=new TranslateTransform();
            element.RenderTransform=shift;
            var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
            shift.BeginAnimation(horizontal?TranslateTransform.XProperty:TranslateTransform.YProperty,
                new DoubleAnimation(distance,0,TimeSpan.FromMilliseconds(duration)){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
            element.BeginAnimation(OpacityProperty,new DoubleAnimation(.32,1,TimeSpan.FromMilliseconds(duration*.8)){
                EasingFunction=ease,FillBehavior=FillBehavior.Stop});
        }
        static void FloatIn(UIElement element,int index,bool above)
        {
            var translation=new TranslateTransform();
            element.RenderTransform=translation;
            var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
            var wait=TimeSpan.FromMilliseconds(index*11);
            var shift=new DoubleAnimation((above?1:-1)*(26+index*34),0,TimeSpan.FromMilliseconds(185)){
                EasingFunction=ease,BeginTime=wait,FillBehavior=FillBehavior.Stop};
            translation.BeginAnimation(TranslateTransform.YProperty,shift);
            translation.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(index*index*1.2,0,shift.Duration){EasingFunction=ease,BeginTime=wait,FillBehavior=FillBehavior.Stop});
            var fade=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
            fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0,KeyTime.FromTimeSpan(TimeSpan.Zero)));
            if(index>0)fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0,KeyTime.FromTimeSpan(wait)));
            fade.KeyFrames.Add(new EasingDoubleKeyFrame(1,KeyTime.FromTimeSpan(wait+TimeSpan.FromMilliseconds(145)),ease));
            element.BeginAnimation(OpacityProperty,fade);
        }
        static ImageSource MakeFolder()
        {
            var group=new DrawingGroup();
            using(var dc=group.Open()) {
                dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,100,100));
                dc.DrawGeometry(Icons.Gradient("#89E8FF","#0A74E4"),null,
                    Geometry.Parse("M3,22 Q3,12 14,12 H35 Q41,12 45,17 L51,23 H86 Q97,23 97,34 V79 Q97,89 87,89 H13 Q3,89 3,79 Z"));
                dc.DrawRoundedRectangle(Icons.B("#C5DEFE"),null,new Rect(10,28,80,52),6,6);
                dc.DrawRoundedRectangle(Brushes.White,null,new Rect(8,32,84,52),6,6);
                dc.DrawRoundedRectangle(Icons.Gradient("#88DFFF","#3096F2"),new Pen(Glass.Rim,1.2),new Rect(2,36,96,54),9,9);
                dc.DrawRoundedRectangle(Icons.B("#78E1F9FF"),null,new Rect(14,40,72,1.4),.7,.7);
            }
            var image=new DrawingImage(group);image.Freeze();return image;
        }
    }
}

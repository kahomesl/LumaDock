using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace LumaDock
{
    internal sealed class ZoneWindow : DeskSurface
    {
        internal readonly DeskZone Zone;
        internal int StackMode {
            get {return Zone.StackMode;}
            set {Zone.StackMode=value;board.Save();}
        }
        readonly Grid header=new Grid{Height=42,VerticalAlignment=VerticalAlignment.Top,Background=Brushes.Transparent};
        readonly Grid body=new Grid{Margin=new Thickness(8,42,8,8)};
        readonly TextBlock grip=Text("◢",11,true);
        readonly TextBlock caption=Text("",13);
        readonly TextBlock number=Text("",11,true);
        DeskSource source;
        string[] items=new string[0];
        bool failed,changing,sizing,interrupted;
        int page,pageSize;
        Point start;
        Rect original;
        internal ZoneWindow(StackBoard board,DeskZone zone):base(board)
        {
            Zone=zone;
            Title="LumaDock.Zone";
            caption.Margin=new Thickness(40,0,76,0);
            number.HorizontalAlignment=HorizontalAlignment.Right;
            number.Margin=new Thickness(0,0,45,0);
            header.Cursor=Cursors.SizeAll;
            header.MouseLeftButtonDown+=(s,e)=>{
                if(e.ClickCount==2){Roll();e.Handled=true;}
                else Begin(false,e);
            };
            grip.Cursor=Cursors.SizeNWSE;grip.HorizontalAlignment=HorizontalAlignment.Right;
            grip.VerticalAlignment=VerticalAlignment.Bottom;grip.Opacity=.65;
            grip.Margin=new Thickness(0,0,9,7);grip.Padding=new Thickness(7);
            grip.MouseLeftButtonDown+=(s,e)=>Begin(true,e);
            content.Children.Add(body);content.Children.Add(header);content.Children.Add(grip);
            if(!zone.Mapped) {
                items=Zone.Links.ToArray();
                AcceptLinks(card,paths=>{zone.Add(paths);UpdateLinks();});
            } else source=new DeskSource(new[]{Zone.Folder},false,groups=>{
                failed=groups==null;
                items=failed?new string[0]:groups[0].Paths;
                RenderItems();
            });
            Closed+=delegate{if(source!=null)source.Dispose();};
            header.MouseRightButtonUp+=(s,e)=>{Menu();e.Handled=true;};
            MouseRightButtonUp+=delegate{Menu();};
            MouseMove+=Move;
            MouseLeftButtonUp+=(s,e)=>{if(changing){Finish();e.Handled=true;}};
            LostMouseCapture+=delegate{if(changing)Finish();};
            MouseWheel+=(s,e)=>{if(!Zone.Rolled)Page(e.Delta>0?-1:1);e.Handled=true;};
            RefreshTitle();
            ArrangeZone();
        }
        internal void RefreshTitle()
        {
            FontFamily=Ui.Font;
            caption.Text=Zone.Name;
            caption.ToolTip=Zone.Name;
            header.Children.Clear();
            var collapse=IconButton(Zone.Rolled?"\uE76C":"\uE70D",Zone.Rolled?Ui.T("展开","展開","Expand"):Ui.T("收起","收合","Collapse"),Roll);
            collapse.HorizontalAlignment=HorizontalAlignment.Left;
            collapse.Margin=new Thickness(8,0,0,0);
            var more=IconButton("\uE712",Ui.T("分区选项","分區選項","Zone Options"),Menu);
            more.HorizontalAlignment=HorizontalAlignment.Right;more.Margin=new Thickness(0,0,9,0);
            header.Children.Add(collapse);header.Children.Add(caption);header.Children.Add(number);header.Children.Add(more);
            number.Text=items.Length.ToString();
        }
        void UpdateLinks()
        {
            items=Zone.Links.ToArray();
            board.Save();
            if(Zone.Rolled)Roll();
            else {page=Math.Max(0,items.Length-1)/Math.Max(1,pageSize);RenderItems();}
        }
        internal void Forget(string path)
        {
            if(Zone.Mapped){source.Refresh();return;}
            if(Zone.Links.RemoveAll(p=>String.Equals(p,path,StringComparison.OrdinalIgnoreCase))==0)return;
            items=Zone.Links.ToArray();RenderItems();board.Save();
        }
        internal void Reveal()
        {
            if(Zone.Rolled)Roll();
            Enter(content);
        }
        void Menu()
        {
            var menu=new Commands{Width=Ui.IsEnglish?222:189};
            if(Zone.Mapped){
                menu.Add(Ui.T("打开文件夹","開啟資料夾","Open Folder"),()=>Pin.Open(new Pin(Zone.Name,Zone.Folder)));
                menu.Add(Ui.T("固定到 Dock","釘選到 Dock","Pin to Dock"),()=>board.Dock.AddStackFolder(Zone.Folder));
            }
            if(items.Length!=0)menu.Add(Ui.T("展开全部","展開全部","Show All"),()=>FolderStack.ShowGroup(this,Box,Zone.Name,items));
            menu.Add(Ui.T("重命名分区…","重新命名分區…","Rename Zone…"),()=>board.Prompt(
                Ui.T("分区名称","分區名稱","Zone Name"),Zone.Name,name=>{Zone.Name=name;RefreshTitle();board.Save();}));
            if(Zone.Mapped)menu.Add(Ui.T("刷新内容","重新整理","Refresh"),source.Refresh);
            menu.Rule();
            menu.Add(Ui.T("移除分区 · 保留文件","移除分區 · 保留檔案","Remove Zone, Keep Files"),()=>board.Remove(this));
            Popup(menu,new Point(Box.Right-36,Box.Top+36));
        }
        internal void Roll()
        {
            BeginAnimation(HeightProperty,null);
            BeginAnimation(TopProperty,null);
            double fromHeight=Height,fromTop=Top;
            var current=Box;
            Zone.Rolled=!Zone.Rolled;
            var target=Zone.Place(board.Free);
            target.Y=Math.Min(current.Top,board.Free.Bottom-target.Height);
            Zone.Remember(board.Free,target);
            ArrangeZone();RefreshTitle();
            if(SystemParameters.ClientAreaAnimation) {
                var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
                var speed=TimeSpan.FromMilliseconds(Zone.Rolled?148:198);
                if(Math.Abs(fromTop-Top)>1)
                    BeginAnimation(TopProperty,new DoubleAnimation(fromTop,Top,speed){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
                BeginAnimation(HeightProperty,new DoubleAnimation(fromHeight,Height,speed){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
                if(!Zone.Rolled)Enter(body);
            }
            board.Save();
        }
        protected override void InterruptLayout()
        {
            // Capture loss normally commits a drag. A DPI change invalidates
            // both its starting point and its pixel-to-DIP conversion.
            if(!changing)return;
            interrupted=true;changing=false;
            if(IsMouseCaptured)ReleaseMouseCapture();
        }
        internal void CheckLayout(bool changed,bool realign)
        {
            if(changed || interrupted)ArrangeZone(true);
            if(!changing)KeepOnDesktop(realign);
        }
        internal void ArrangeZone(bool displayChanged=false)
        {
            if(displayChanged)InterruptLayout();
            if(changing)return;
            interrupted=false;
            BeginAnimation(HeightProperty,null);
            BeginAnimation(TopProperty,null);
            var target=Zone.Place(board.Free);
            if(displayChanged && target==Box)return;
            Frame(target);
            grip.Visibility=body.Visibility=Zone.Rolled?Visibility.Collapsed:Visibility.Visible;
            RenderItems();
        }

        void Begin(bool resize,MouseButtonEventArgs e)
        {
            if(changing)return;
            if(interrupted)ArrangeZone();
            BeginAnimation(HeightProperty,null);BeginAnimation(TopProperty,null);
            FolderStack.CloseCurrent();
            start=PointToScreen(e.GetPosition(this));original=Box;sizing=resize;
            changing=CaptureMouse();
            e.Handled=true;
        }
        void Move(object sender,MouseEventArgs e)
        {
            if(!changing)return;
            if(e.LeftButton!=MouseButtonState.Pressed){Finish();return;}
            var offset=(PointToScreen(e.GetPosition(this))-start)/Display.Scale;
            var target=Adjust(original,offset,sizing,board.Free,board.Zones.Where(w=>w!=this).Select(w=>w.Box));
            Frame(target);
        }
        internal static Rect Adjust(Rect prior,Vector delta,bool resize,Rect area,IEnumerable<Rect> others)
        {
            var target=prior;
            if(resize){
                target.Width=Math.Max(1,Math.Min(area.Right-target.Left,Math.Max(228,target.Width+delta.X)));
                target.Height=Math.Max(1,Math.Min(area.Bottom-target.Top,Math.Max(156,target.Height+delta.Y)));
            } else {
                target.Offset(delta);
                foreach(var other in others) {
                    if(Math.Abs(target.Left-other.Left)<8)target.X=other.Left;
                    else if(Math.Abs(target.Right-other.Left+12)<8)target.X=other.Left-12-target.Width;
                    else if(Math.Abs(target.Left-other.Right-12)<8)target.X=other.Right+12;
                    if(Math.Abs(target.Top-other.Top)<8)target.Y=other.Top;
                    else if(Math.Abs(target.Bottom-other.Top+12)<8)target.Y=other.Top-12-target.Height;
                    else if(Math.Abs(target.Top-other.Bottom-12)<8)target.Y=other.Bottom+12;
                }
                if(target.Left<area.Left+8)target.X=area.Left;
                if(target.Top<area.Top+8)target.Y=area.Top;
                if(target.Right>area.Right-8)target.X=area.Right-target.Width;
                if(target.Bottom>area.Bottom-8)target.Y=area.Bottom-target.Height;
            }
            return target;
        }
        void Finish()
        {
            changing=false;
            ReleaseMouseCapture();
            Rect box=Box;
            if(sizing){Zone.Width=box.Width;Zone.Height=box.Height;}
            Zone.Remember(board.Free,box);
            ArrangeZone();
            board.Save();
        }
        void Page(int by)
        {
            int next=page+by;
            if(next>=0 && next*pageSize<items.Length){page=next;RenderItems();Enter(body);}
        }
        void RenderItems()
        {
            body.Children.Clear();
            number.Text=items.Length.ToString();
            if(Zone.Rolled || Double.IsNaN(Width) || Box.Height<96)return;
            double width=Box.Width-18,height=Box.Height-52;
            if(items.Length==0) {
                var hint=Text(failed?Ui.T("文件夹暂不可用","資料夾暫時無法使用","Folder unavailable"):
                  Zone.Mapped?Ui.T("空文件夹","空資料夾","Empty folder"):
                  Ui.T("拖入文件或文件夹\n原文件保留在原处","拖入檔案或資料夾\n原始檔案留在原處","Drop files or folders here\nOriginals stay in place"),12.5,true);
                hint.TextAlignment=TextAlignment.Center;
                body.Children.Add(new Border{CornerRadius=new CornerRadius(16),Background=Icons.B("#14000000"),Child=hint});
                return;
            }
            int cols=Math.Max(1,(int)(width/77)),rows=Math.Max(1,(int)(height/86));
            if(items.Length>cols*rows)rows=Math.Max(1,(int)((height-24)/82));
            // Keep the first visible item in view while the grid reflows.
            int first=page*pageSize;
            pageSize=rows*cols;
            page=first/pageSize;
            page=Math.Min(page,(items.Length-1)/pageSize);
            var canvas=new Canvas{ClipToBounds=true};
            double cw=width/cols,ch=Math.Min(96,(height-(items.Length>pageSize?23:0))/rows);
            for(int i=0;i<pageSize && i+page*pageSize<items.Length;i++){
                string path=items[i+page*pageSize];
                var tile=Item(path,cw-2,ch-2);
                Canvas.SetLeft(tile,1+(i%cols)*cw);Canvas.SetTop(tile,1+(i/cols)*ch);
                canvas.Children.Add(tile);
            }
            body.Children.Add(canvas);
            if(items.Length>pageSize) {
                var nav=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Bottom,
                    HorizontalAlignment=HorizontalAlignment.Center,Height=24};
                nav.Children.Add(IconButton("\uE76B",Ui.T("上一页","上一頁","Previous"),()=>Page(-1)));
                nav.Children.Add(Text("  "+(page+1)+"  /  "+((items.Length+pageSize-1)/pageSize)+"  ",10.5,true));
                nav.Children.Add(IconButton("\uE76C",Ui.T("下一页","下一頁","Next"),()=>Page(1)));
                body.Children.Add(nav);
            }
        }
        Border Item(string path,double width,double height)
        {
            var name=System.IO.Path.GetFileName(path);
            if(name.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase))name=System.IO.Path.GetFileNameWithoutExtension(name);
            if(String.IsNullOrEmpty(name))name=path;
            var tile=StackArt.Tile(path,Math.Max(16,Math.Min(48,height-28)));
            var label=Text(name,11.5);label.FontWeight=FontWeights.Normal;
            label.TextAlignment=TextAlignment.Center;label.Margin=new Thickness(4,4,4,0);
            var panel=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Children={tile,label}};
            var hit=new Border{CornerRadius=new CornerRadius(13),Width=width,Height=height,Child=panel,
                ToolTip=name,Cursor=Cursors.Hand,Background=Brushes.Transparent};
            Spring(hit,tile);
            Point down=new Point();
            bool pressed=false;
            hit.MouseLeftButtonDown+=(s,e)=>{down=e.GetPosition(hit);pressed=hit.CaptureMouse();e.Handled=true;};
            hit.LostMouseCapture+=delegate{pressed=false;};
            hit.MouseMove+=(s,e)=>{
                if(!pressed || e.LeftButton!=MouseButtonState.Pressed || (e.GetPosition(hit)-down).Length<6)return;
                hit.ReleaseMouseCapture();
                var data=new DataObject(DataFormats.FileDrop,new string[]{path});
                try{StackDrag.Run(hit,tile.Source,data,DragDropEffects.Copy|DragDropEffects.Link);}
                catch(System.Runtime.InteropServices.COMException){}
            };
            hit.MouseLeftButtonUp+=(s,e)=>{
                e.Handled=true;
                if(!pressed)return;
                hit.ReleaseMouseCapture();
                if(new Rect(hit.RenderSize).Contains(e.GetPosition(hit)))Pin.Open(new Pin(name,path));
            };
            hit.MouseRightButtonUp+=(s,e)=>{
                e.Handled=true;
                var pos=hit.PointToScreen(e.GetPosition(hit));
                StackActions.Show(this,new Point(pos.X/Display.Scale,pos.Y/Display.Scale),path,()=>Pin.Open(new Pin(name,path)),m=>{
                    if(Directory.Exists(path)){
                        m.Add(Ui.T("固定到 Dock","釘選到 Dock","Pin to Dock"),()=>board.Dock.AddStackFolder(path));
                        m.Add(Ui.T("映射为分区","對應為分區","Show as Zone"),()=>board.Map(path));
                    }
                    if(!Zone.Mapped)m.Add(Ui.T("从分区移除","從分區移除","Remove from Zone"),()=>Forget(path));
                });
            };
            return hit;
        }
    }
}

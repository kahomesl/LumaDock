using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Linq;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Runtime.InteropServices;

namespace LumaDock
{
    internal sealed partial class MenuBar : Window
    {
        readonly StackPanel left=Row(),right=Row();
        readonly TextBlock app=Label(Ui.T("桌面","桌面","Desktop")),date=Label(""),power=Label("");
        readonly Image network=StatusArt.View(StatusArt.Offline), volume=StatusArt.View(StatusArt.Audio[0],21), cell=StatusArt.View(null,23);
        int lastPower=-1;
        readonly Border go,library,battery,search,windowMenu,activeMenu;
        readonly Border updateDot=new Border{Width=8,Height=8,CornerRadius=new CornerRadius(4),Margin=new Thickness(0,-2,-3,0),
            BorderThickness=new Thickness(1),BorderBrush=Icons.B("#FF183457"),Background=Icons.B("#FF6BDEFF"),
            VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Right,Visibility=Visibility.Collapsed};
        internal bool UpdateAvailable {set {updateDot.Visibility=value?Visibility.Visible:Visibility.Collapsed;}}
        readonly UsageMeter usage=new UsageMeter();
        readonly ProxyBadge proxy=new ProxyBadge();
        bool updatingNetwork;
        [StructLayout(LayoutKind.Sequential)]
        struct PowerStatus { public byte Line,Flags,Percent,Saver; public uint Remaining,Full; }
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out PowerStatus status);
        readonly Action<string,double> select;
        TopReservation reservation;
        int tick;
        public MenuBar(Action<string,double> select,bool island=false)
        {
            this.select=select;
            Title="LumaDock.Top";WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=true;Topmost=true;ShowActivated=ShowInTaskbar=false;
            Left=Top=0;Width=Display.Width;Height=32;
            Background=Brushes.Transparent;
            left.ClipToBounds=true;
            var surface=new LiquidBorder {Background=Glass.TopTint,CornerRadius=new CornerRadius(9),
                BorderBrush=Glass.LiquidRim,BorderThickness=new Thickness(.65),Padding=new Thickness(9,0,9,0)};
            new Frost(surface,Glass.FrostedTop);
            if(island)InstallIsland(surface);
            else {
                var inner=new DockPanel();
                DockPanel.SetDock(right,Dock.Right);
                inner.Children.Add(right);inner.Children.Add(left);
                surface.Child=inner;
            }
            Content=surface;
            var logo=StatusArt.View(StatusArt.Logo,21);
            RenderOptions.SetBitmapScalingMode(logo,BitmapScalingMode.HighQuality);
            Entry(left,new Grid{Width=21,Height=21,Children={logo,updateDot}},"desktop",Ui.T("LumaDock 设置","LumaDock 設定","LumaDock Settings"));
            app.FontWeight=FontWeights.SemiBold;app.MaxWidth=180;app.TextTrimming=TextTrimming.CharacterEllipsis;
            activeMenu=Entry(left,app,"current",Ui.T("当前应用","目前的應用程式","Current App"));
            library=Entry(left,Label(Ui.T("应用库","應用程式庫","Apps")),"library",Ui.T("搜索全部应用","搜尋所有應用程式","Search Apps"));
            go=Entry(left,Label(Ui.T("前往","前往","Go")),"go",Ui.T("常用文件夹","常用資料夾","Common Folders"));
            windowMenu=Entry(left,Label(Ui.T("窗口","視窗","Window")),"windows",Ui.T("打开的窗口","打開的視窗","Open Windows"));
            right.Children.Add(usage);
            power.Margin=new Thickness(4,0,0,0);
            power.FontSize=12;
            var powerInfo=Row();powerInfo.Children.Add(cell);powerInfo.Children.Add(power);
            battery=Entry(right,powerInfo,"power",Ui.T("电源与电池","電源與電池","Power & Battery"));
            Entry(right,StatusArt.View(StatusArt.Bluetooth,19),"bluetooth",Ui.T("蓝牙设备","藍牙裝置","Bluetooth Devices"));
            right.Children.Add(proxy);
            Entry(right,network,"network",Ui.T("Wi-Fi 网络","Wi-Fi 網路","Wi-Fi Networks"));
            Entry(right,volume,"volume",Ui.T("音量与音频输出","音量與音訊輸出","Volume & Audio Output"));
            search=Entry(right,StatusArt.View(StatusArt.Search,18.5),"search",Ui.T("Windows 搜索","Windows 搜尋","Windows Search"));
            Entry(right,StatusArt.View(StatusArt.Bell,20.5),"alerts",Ui.T("通知和日历","通知與行事曆","Notifications & Calendar"));
            Entry(right,StatusArt.View(StatusArt.Tray,19),"tray",Ui.T("后台程序 · 系统托盘","背景應用程式 · 系統匣","Tray Apps"));
            var controls=Row();
            var settings=StatusArt.View(StatusArt.Switches,18);
            settings.Margin=new Thickness(0,0,12,0);
            controls.Children.Add(settings);
            date.FontWeight=FontWeights.Medium;
            System.Windows.Documents.Typography.SetNumeralAlignment(date,FontNumeralAlignment.Tabular);
            controls.Children.Add(date);
            Entry(right,controls,"controls",Ui.T("控制中心","控制中心","Control Center"));
            SizeChanged+=delegate { Compact(); };
            right.SizeChanged+=delegate { Compact(); };
            Loaded+=delegate {RefreshNetwork();NetworkChange.NetworkAddressChanged+=AddressChanged;};
            SourceInitialized+=delegate { Glass.ToolWindow(this,true);reservation=new TopReservation(this); };
            Closing+=delegate { NetworkChange.NetworkAddressChanged-=AddressChanged;proxy.Stop();usage.Close();if(reservation!=null)reservation.Dispose(); };
            MouseRightButtonUp+=(s,e)=>select("preferences",e.GetPosition(this).X+Left);
            Compact();
            Refresh(Ui.T("桌面","桌面","Desktop"));
        }
        internal void Relayout()
        {
            ResetIsland();
            usage.Close();proxy.Close();
            Width=Display.Width;
            if(reservation!=null)reservation.Reapply();
            Compact();
            tick=0;
            Refresh(app.Text);
        }
        internal void AlignAfterChange()
        {
            if(reservation!=null)reservation.AlignTop();
            Compact();
        }
        void Compact()
        {
            double width=ActualWidth>0?ActualWidth:Width;
            double room=width-Math.Max(right.ActualWidth,right.DesiredSize.Width)-22;
            if(pill!=null){
                pill.Width=width>=1440?196:width>=1160?162:width>=820?132:96;
                summary.MaxWidth=pill.Width-76;
                room=Math.Max(0,(width-pill.Width)/2-22);
                proxy.Compact=room<515;
            }
            usage.Compact=pill!=null?room<745:width<1010;
            search.Visibility=(pill!=null?room<407:width<780)?Visibility.Collapsed:Visibility.Visible;
            go.Visibility=room<444?Visibility.Collapsed:Visibility.Visible;
            library.Visibility=room<348?Visibility.Collapsed:Visibility.Visible;
            windowMenu.Visibility=room<245?Visibility.Collapsed:Visibility.Visible;
            activeMenu.Visibility=room<118?Visibility.Collapsed:Visibility.Visible;
            app.MaxWidth=room>=528?180:room>=440?107:room>=348?100:room>=245?88:Math.Max(32,room-70);
        }
        static StackPanel Row(){return new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};}
        static TextBlock Label(string text){
            return new TextBlock {Text=text,Foreground=Brushes.White,FontFamily=Ui.Font,
                FontSize=13,VerticalAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Center};
        }
        Border Entry(StackPanel parent,FrameworkElement item,string key,string tip)
        {
            bool symbol=item is Image;
            var hit=new Border {Height=27,Padding=new Thickness(symbol?0:parent==left?10:8,0,symbol?0:parent==left?10:8,0),
                CornerRadius=new CornerRadius(8),Child=item,ToolTip=tip,Cursor=Cursors.Hand};
            if(symbol)hit.Width=34;
            var group=item as StackPanel;
            StatusArt.Feedback(hit,symbol || item is Grid ? item:group!=null?group.Children[0] as Image:null);
            hit.MouseEnter+=delegate {usage.Close();};
            hit.MouseLeftButtonUp+=delegate {select(key,Left+hit.TranslatePoint(new Point(hit.ActualWidth*.5,0),this).X); };
            parent.Children.Add(hit);
            return hit;
        }
        public void Refresh(string name)
        {
            RefreshIsland();
            if(reservation!=null)reservation.AlignTop();
            proxy.Refresh();
            proxy.Foreground(name);
            if(app.Text!=name)app.Text=name;
            string now=DateTime.Now.ToString(pill!=null || Width<900?"HH:mm":Ui.IsEnglish?"ddd, MMM d   HH:mm":"M月d日  ddd   HH:mm",Ui.Culture);
            if(date.Text!=now)date.Text=now;
            if(tick++%2==0){
                int level=ControlCenter.OutputVolume();
                volume.Source=StatusArt.Audio[level<=0?0:level<34?1:level<67?2:3];
                ((Border)volume.Parent).ToolTip=level<0?Ui.T("声音设置","音效設定","Sound Settings"):Ui.T("音量  ","音量  ","Volume  ")+level+"%";
            }
            if(tick%9!=1)return;
            PowerStatus status;
            bool hasBattery=GetSystemPowerStatus(out status) && (status.Flags&128)==0 && status.Percent<=100;
            battery.Visibility=hasBattery && Width>1000 ? Visibility.Visible : Visibility.Collapsed;
            if(hasBattery && lastPower!=status.Percent+256*status.Line) {
                lastPower=status.Percent+256*status.Line;
                cell.Source=StatusArt.Battery(status.Percent,status.Line==1);
                power.Text=status.Percent+"%";
            }
            if(IsLoaded)RefreshNetwork();
        }
        void AddressChanged(object sender,EventArgs args)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate {if(IsLoaded){proxy.NetworkChanged();RefreshNetwork();}}));
        }
        async void RefreshNetwork()
        {
            if(updatingNetwork)return;
            updatingNetwork=true;
            try {
                bool tunnel=false;
                int kind=await Task.Run(()=>{
                    var all=NetworkInterface.GetAllNetworkInterfaces();
                    tunnel=all.Any(ProxyBadge.IsTun);
                    if(all.Any(n=>n.OperationalStatus==OperationalStatus.Up && n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211))
                        return 2;
                    return all.Any(n=>n.OperationalStatus==OperationalStatus.Up && n.NetworkInterfaceType!=NetworkInterfaceType.Loopback &&
                        n.NetworkInterfaceType!=NetworkInterfaceType.Tunnel)?1:0;
                });
                network.Source=kind==2?StatusArt.Wifi:kind==1?StatusArt.Wired:StatusArt.Offline;
                proxy.Refresh(tunnel);
            } catch(Exception) {network.Source=StatusArt.Offline;}
            finally{updatingNetwork=false;}
        }
    }

    internal sealed class CornerAlert : Window
    {
        readonly DispatcherTimer lifetime=new DispatcherTimer{Interval=TimeSpan.FromSeconds(4)};
        public readonly bool Actionable;
        public CornerAlert(string title,string body,Pin app=null,Action open=null,ChatPreview chat=null)
        {
            Actionable=open!=null;
            Title="LumaDock.Alert";WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=true;Topmost=true;ShowActivated=ShowInTaskbar=false;Background=Brushes.Transparent;
            FontFamily=Ui.Font;Width=382;Height=108;
            var area=Display.WorkArea;
            Left=area.Right-Width-3;Top=area.Top;
            SourceInitialized+=delegate{Glass.ToolWindow(this,true);};
            var content=new DockPanel {LastChildFill=true,Margin=new Thickness(15,0,12,0)};
            var logo=new Image {Source=Icons.Get(app ?? new Pin("","@logo")),Height=39,Width=39,Margin=new Thickness(0,0,13,0)};
            RenderOptions.SetBitmapScalingMode(logo,BitmapScalingMode.HighQuality);
            if(chat==null)content.Children.Add(logo);
            else {
                var avatar=new Grid{Width=46,Height=46,Margin=new Thickness(0,0,11,0),VerticalAlignment=VerticalAlignment.Center};
                var face=new Border{Width=41,Height=41,CornerRadius=new CornerRadius(21),HorizontalAlignment=HorizontalAlignment.Left,
                    VerticalAlignment=VerticalAlignment.Top,Background=Icons.Gradient("#748CAA","#415D82")};
                if(chat.Avatar!=null)face.Background=new ImageBrush(chat.Avatar){Stretch=Stretch.UniformToFill};
                else face.Child=new TextBlock{Text=StringInfo.GetNextTextElement(chat.Name),FontSize=17,FontWeight=FontWeights.SemiBold,
                    HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Foreground=Brushes.White};
                avatar.Children.Add(face);logo.Margin=new Thickness();logo.Width=logo.Height=17;
                avatar.Children.Add(new Border{CornerRadius=new CornerRadius(6),Background=Brushes.White,
                    HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,Padding=new Thickness(1),Child=logo});
                content.Children.Add(avatar);
            }
            var close=new TextBlock {Text="\uE711",FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),FontSize=11,
                Foreground=Icons.B("#BDDDE8FA"),VerticalAlignment=VerticalAlignment.Center,Padding=new Thickness(8),Background=Brushes.Transparent};
            close.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;Close();};
            DockPanel.SetDock(close,Dock.Right);content.Children.Add(close);
            var text=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            var heading=new DockPanel();
            if(Actionable) {
                lifetime.Interval=TimeSpan.FromSeconds(6);
                var time=new TextBlock {Text=Ui.T("刚刚","剛剛","Now"),FontSize=11.5,Foreground=Icons.B("#C0EBF1FF"),VerticalAlignment=VerticalAlignment.Center};
                DockPanel.SetDock(time,Dock.Right);heading.Children.Add(time);
            }
            heading.Children.Add(new TextBlock {Text=title,Foreground=Brushes.White,FontSize=14,FontWeight=FontWeights.SemiBold,
                TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,0,6,0)});
            text.Children.Add(heading);
            text.Children.Add(new TextBlock {Text=body,FontSize=12.5,TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,
                LineHeight=18,MaxHeight=36,Margin=new Thickness(0,4,0,0),Foreground=Icons.B("#EDF0F6FF")});
            content.Children.Add(text);
            var card=new GlassCard { Background=Icons.Gradient("#F12D405F","#F31A263E"),CornerRadius=new CornerRadius(18),
                BorderThickness=new Thickness(1),BorderBrush=Icons.B("#64DCF0FF"),Child=content,Margin=new Thickness(12),
                Cursor=Cursors.Hand };
            new Frost(card,Glass.FrostedCard);
            Content=card;
            card.MouseLeftButtonUp+=delegate{Close();if(open!=null)open();};
            MouseEnter+=delegate{lifetime.Stop();};
            MouseLeave+=delegate{lifetime.Start();};
            lifetime.Tick+=delegate{lifetime.Stop();Close();};
            Closed+=delegate{lifetime.Stop();};
            Loaded+=delegate{
                if(!SystemParameters.ClientAreaAnimation){lifetime.Start();return;}
                var slide=new TranslateTransform();
                content.RenderTransform=slide;
                slide.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(12,0,TimeSpan.FromMilliseconds(190)){
                   EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
                content.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(150)));
                lifetime.Start();
            };
        }
    }
}

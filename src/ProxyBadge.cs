using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace LumaDock
{
    // WinINet supplies mode flags only. The public address is the exit of the HTTPS probe.
    internal sealed class ProxyBadge : Border
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Options { public int Size; public IntPtr Name; public int Count,Error; public IntPtr Items; }
        [StructLayout(LayoutKind.Explicit,Size=16)]
        struct Option { [FieldOffset(0)]public int Kind; [FieldOffset(8)]public int Flags; }
        [DllImport("wininet.dll",CharSet=CharSet.Unicode)]
        static extern bool InternetQueryOption(IntPtr internet,int option,ref Options data,ref int bytes);
        static int Flags()
        {
            var size=Marshal.SizeOf(typeof(Options));
            var pin=GCHandle.Alloc(new Option{Kind=10},GCHandleType.Pinned);
            try {
                var request=new Options{Size=size,Count=1,Items=pin.AddrOfPinnedObject()};
                return InternetQueryOption(IntPtr.Zero,75,ref request,ref size) ? ((Option)pin.Target).Flags & 6 : -1;
            } finally {pin.Free();}
        }

        internal static bool IsTun(NetworkInterface adapter)
        {
            if(adapter.OperationalStatus!=OperationalStatus.Up || adapter.NetworkInterfaceType==NetworkInterfaceType.Loopback)return false;
            string id=(adapter.Name+" "+adapter.Description).ToLowerInvariant();
            return id.Contains("wintun") || id.Contains("mihomo") || id.Contains("flclash") ||
                id.Contains("clash") || id.Contains("sing-box") || id.Contains("singbox") || id.Contains("v2raytun") ||
                id.Contains("meta tunnel") || id.Contains("sing-tun");
        }

        readonly Popup info=new Popup{Placement=PlacementMode.Bottom,AllowsTransparency=true,Focusable=false,StaysOpen=true,IsHitTestVisible=false,VerticalOffset=-2};
        readonly DispatcherTimer delay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(185)};
        readonly Image mark=new Image{Width=18,Height=17};
        readonly Image flag=new Image{Width=20,Height=15,Stretch=Stretch.Uniform};
        readonly TextBlock ip=new TextBlock{Foreground=Brushes.White,FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI"),
            FontSize=12.5,FontWeight=FontWeights.Medium,Margin=new Thickness(6,0,0,0),VerticalAlignment=VerticalAlignment.Center};
        ProxyWake wake;
        NetworkStatus exit;
        string local;
        DateTime nextCheck;
        bool querying,again,failed;
        int state=-2;
        bool tunnel;
        internal bool Compact {set{ip.Visibility=value?Visibility.Collapsed:Visibility.Visible;}}
        internal ProxyBadge()
        {
            var strip=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            strip.Children.Add(mark);strip.Children.Add(flag);strip.Children.Add(ip);
            Child=strip;Padding=new Thickness(9,0,9,0);Height=27;CornerRadius=new CornerRadius(8);
            RenderOptions.SetBitmapScalingMode(flag,BitmapScalingMode.HighQuality);
            System.Windows.Documents.Typography.SetNumeralAlignment(ip,FontNumeralAlignment.Tabular);
            Loaded+=delegate {
                if(wake==null)wake=new ProxyWake(Dispatcher,RefreshExit);
                Refresh();
            };
            Unloaded+=delegate {Stop();};
            Background=Brushes.Transparent;Cursor=Cursors.Hand;flag.Visibility=Visibility.Collapsed;
            info.PlacementTarget=this;
            StatusArt.Feedback(this,mark);
            MouseEnter+=delegate { delay.Start(); };
            MouseLeave+=delegate { Close(); };
            MouseLeftButtonDown+=(s,e)=>{if(!querying)Probe();ShowInfo();e.Handled=true;};
            delay.Tick+=delegate {ShowInfo();};
            IsVisibleChanged+=delegate{if(!IsVisible)Close();};
        }
        internal void Close()
        {
            delay.Stop();info.IsOpen=false;info.Child=null;
        }
        internal void Stop()
        {
            Close();
            if(wake!=null){wake.Dispose();wake=null;}
        }
        internal void Foreground(string name)
        {
            if(wake!=null)wake.Foreground(name);
        }
        void RefreshExit()
        {
            if(wake==null)return;
            if(querying){again=true;return;}
            nextCheck=DateTime.MinValue;
            if(IsVisible)Probe();
        }
        internal void NetworkChanged()
        {
            if(querying)again=true;
            if(wake!=null)wake.Schedule();
        }
        internal void Refresh(bool? tun=null)
        {
            if(tun.HasValue)tunnel=tun.Value;
            int flags=Flags();
            int next=(flags<0?16:flags)|(tunnel?8:0);
            if(next!=state) {
                bool first=state==-2;
                state=next;
                mark.Source=Symbol(state);
                if(!first)NetworkChanged();else Paint();
            }
            if(IsLoaded && IsVisible && !querying && DateTime.UtcNow>=nextCheck)Probe();
        }
        async void Probe()
        {
            if(querying || wake==null)return;
            querying=true;again=false;
            nextCheck=DateTime.MaxValue;
            Paint();
            try {
                string lan=null;
                var result=await Task.Run(()=>{
                    try {lan=NetworkStatus.LocalAddress();} catch(Exception) { }
                    try {return NetworkStatus.Lookup();} catch(Exception) {return null;}
                });
                if(wake==null || again)return;
                bool changed=result!=null && (exit==null || result.Country!=exit.Country || result.Address!=exit.Address);
                local=lan;
                if(result!=null) {
                    exit=result;failed=false;
                    nextCheck=DateTime.UtcNow.AddMinutes((state&14)!=0?2:10);
                } else {
                    exit=null;
                    nextCheck=DateTime.UtcNow.AddSeconds(failed?60:4);
                    failed=true;
                }
                if(changed && SystemParameters.ClientAreaAnimation && IsVisible) {
                    var fade=new DoubleAnimation(.28,1,TimeSpan.FromMilliseconds(210)){
                        EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
                    ip.BeginAnimation(OpacityProperty,fade);
                    flag.BeginAnimation(OpacityProperty,fade);
                }
            } finally {
                querying=false;
                if(wake!=null) {
                    if(again)wake.Schedule();
                    Paint();
                }
            }
        }
        static ImageSource Flag(string code)
        {
            if(String.IsNullOrEmpty(code) || code.Length!=2)return null;
            try {
                var app=Assembly.GetExecutingAssembly();
                string codes;
                using(var r=new StreamReader(app.GetManifestResourceStream("FlagCodes")))codes=r.ReadToEnd();
                int index=0;
                while(index+1<codes.Length && (codes[index]!=code[0] || codes[index+1]!=code[1]))index+=2;
                if(index+1>=codes.Length)return null;
                index/=2;
                using(var s=app.GetManifestResourceStream("Flags")) {
                    var image=new BitmapImage();
                    image.BeginInit();image.StreamSource=s;image.CacheOption=BitmapCacheOption.OnLoad;
                    image.SourceRect=new Int32Rect(index%16*48,index/16*32,48,32);
                    image.EndInit();image.Freeze();return image;
                }
            }catch(Exception){return null;}
        }
        void Paint()
        {
            var region=exit==null?null:exit.Country;
            if((string)flag.Tag!=region) {
                flag.Source=Flag(region);
                flag.Tag=region;
                flag.Visibility=flag.Source==null?Visibility.Collapsed:Visibility.Visible;
            }
            mark.Visibility=(state&14)!=0 || flag.Source==null ? Visibility.Visible:Visibility.Collapsed;
            flag.Margin=new Thickness(mark.Visibility==Visibility.Visible?7:0,0,0,0);
            ip.Text=exit==null?(querying?"IP …":"IP —"):exit.Address;
            ip.FontSize=ip.Text.Length>24?11.5:12.5;
            System.Windows.Automation.AutomationProperties.SetName(this,Title()+" "+ip.Text);
            if(info.IsOpen)ShowInfo();
        }
        string Title()
        {
            if((state&14)==0)return Ui.T("网络状态","網路狀態","Network status");
            return tunnel ? ((state&6)!=0 ? Ui.T("代理与 TUN","代理伺服器與 TUN","Proxy and TUN") : Ui.T("TUN 接口","TUN 介面","TUN interface")) :
                (state&6)==6 ? Ui.T("系统代理与 PAC","系統代理伺服器與 PAC","System proxy and PAC") :
                (state&2)!=0 ? Ui.T("系统代理","系統代理伺服器","System proxy") : Ui.T("自动代理 · PAC","自動代理 · PAC","Auto proxy · PAC");
        }
        static DrawingImage Symbol(int mode)
        {
            if((mode&14)==0)return StatusArt.Wired;
            var art=new DrawingGroup();
            using(var dc=art.Open()) {
                var a=Icons.Gradient("#F1FFFF","#72F5DE");
                var b=Icons.Gradient("#CEEBFF",(mode&8)!=0?"#CC94FF":(mode&4)!=0?"#FFD08A":"#68CEFF");
                var p=new Pen(a,2.25){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                var q=new Pen(b,2.25){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                dc.DrawGeometry(null,p,Geometry.Parse("M8 7 L11.3 3.7 A5 5 0 0 1 18.4 10.8 L15.1 14.1"));
                dc.DrawGeometry(null,q,Geometry.Parse("M14 13 L10.7 16.3 A5 5 0 0 1 3.6 9.2 L6.9 5.9"));
                dc.DrawLine(new Pen(Brushes.White,2.15){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},new Point(8.3,12.7),new Point(13.7,7.3));
                if((mode&8)!=0)dc.DrawEllipse(b,new Pen(Icons.B("#B4231E48"),1),new Point(18.6,16.7),3.1,3.1);
            }
            var img=new DrawingImage(art);img.Freeze();return img;
        }
        void ShowInfo()
        {
            delay.Stop();
            if(!IsVisible || !IsMouseOver)return;
            bool opening=!info.IsOpen;
            var stack=InfoPanel();
            info.Child=new Border{Padding=new Thickness(12),Child=Flyout.Wrap(stack,14)};
            info.HorizontalOffset=(ActualWidth-364)/2;
            info.IsOpen=true;
            if(opening && SystemParameters.ClientAreaAnimation) {
                var shift=new TranslateTransform();
                stack.RenderTransform=shift;
                var duration=TimeSpan.FromMilliseconds(145);
                shift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(-4,0,duration){
                    EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
                stack.BeginAnimation(OpacityProperty,new DoubleAnimation(.32,1,duration){FillBehavior=FillBehavior.Stop});
            }
        }
        internal StackPanel InfoPanel()
        {
            var stack=new StackPanel{Width=310};
            var header=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,1,0,10)};
            header.Children.Add(new Image{Source=mark.Source,Width=21,Height=20});
            header.Children.Add(new TextBlock{Text=Title(),Foreground=Brushes.White,FontWeight=FontWeights.SemiBold,FontSize=14,Margin=new Thickness(8,0,0,0)});
            stack.Children.Add(header);
            string unknown=querying?Ui.T("查询中…","查詢中…","Checking…"):Ui.T("暂不可用","暫時無法取得","Unavailable");
            foreach(bool remote in new[]{true,false}) {
                var row=new DockPanel{Margin=new Thickness(0,2,0,7)};
                string key=remote?Ui.T("出口 IP","出口 IP","Public IP"):Ui.T("本机 IP","本機 IP","Local IP");
                row.Children.Add(new TextBlock{Text=key,Width=70,FontSize=12.5,Foreground=Icons.B("#D0E7F0FF")});
                string value=remote?(exit==null?unknown:exit.Address):local??unknown;
                var badge=new Image{Source=remote?flag.Source:StatusArt.Wired,Width=21,Height=17,
                    VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(1,0,7,0)};
                RenderOptions.SetBitmapScalingMode(badge,BitmapScalingMode.HighQuality);
                row.Children.Add(badge);
                row.Children.Add(new TextBlock{Text=value,TextAlignment=TextAlignment.Right,TextWrapping=TextWrapping.Wrap,FontSize=13,
                    FontWeight=FontWeights.SemiBold,FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI"),Foreground=Brushes.White});
                stack.Children.Add(row);
            }
            stack.Children.Add(new Border{Height=1,Background=Icons.B("#36FFFFFF"),Margin=new Thickness(0,0,0,5)});
            string[] modes={Ui.T("系统代理","系統代理伺服器","System proxy"),Ui.T("自动配置 PAC","自動設定 PAC","PAC script"),Ui.T("TUN 网卡","TUN 網路介面","TUN adapter")};
            for(int i=0;i<3;i++) {
                bool on=(state&(2<<i))!=0;
                var row=new Grid{Height=25};
                row.Children.Add(new TextBlock{Text=modes[i],Foreground=Brushes.White,FontSize=12.5,VerticalAlignment=VerticalAlignment.Center});
                row.Children.Add(new TextBlock{Text=i<2 && (state&16)!=0 ? Ui.T("未知","未知","Unknown") :
                  i==2 ? (on ? Ui.T("已检测到","已偵測到","Detected") : Ui.T("未检测到","未偵測到","Not detected")) :
                  on ? Ui.T("已开启","已開啟","On") : Ui.T("未开启","未開啟","Off"),
                  Foreground=Icons.B(on?"#8EF4D8":"#C6D3E7"),FontSize=12.5,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right});
                stack.Children.Add(row);
            }
            stack.Children.Add(new TextBlock{Text=querying?Ui.T("正在刷新出口状态…","正在重新整理出口狀態…","Refreshing exit status…"):
                Ui.T("Cloudflare 请求出口 · 点击顶栏地址刷新","Cloudflare 請求出口 · 按頂端位址更新","Cloudflare exit · Click the address to refresh"),
                Margin=new Thickness(0,9,0,0),FontSize=11.5,Foreground=Icons.B("#CBE4EEFF")});
            return stack;
        }
    }
}

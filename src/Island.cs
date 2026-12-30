using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using UI=LumaDock.ControlCenter;

namespace LumaDock
{
    internal sealed partial class MenuBar
    {
        Border pill;
        TextBlock summary;
        Border activity;
        MusicWave wave;
        UI.Audio.Peaks peaks;
        static readonly Brush fallbackArt=Icons.Gradient("#F2A7FF","#8146F2");
        IslandWindow dashboard;
        DispatcherTimer retract,expand,release;
        DateTime hold;
        internal Func<bool> MenuOpen;
        internal Action CloseMenu;
        void InstallIsland(Border surface)
        {
            var row=Row();row.HorizontalAlignment=HorizontalAlignment.Center;
            activity=new Border{Width=10,Height=10,CornerRadius=new CornerRadius(5),
                Margin=new Thickness(0,0,7,0),Background=fallbackArt};
            row.Children.Add(activity);
            summary=Label("");summary.FontWeight=FontWeights.SemiBold;summary.FontSize=12;
            summary.TextTrimming=TextTrimming.CharacterEllipsis;
            row.Children.Add(summary);
            wave=new MusicWave(5){Width=19,Height=15,Margin=new Thickness(7,0,0,0)};
            row.Children.Add(wave);
            var zoom=new ScaleTransform();
            pill=new LiquidBorder{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,
                RenderTransformOrigin=new Point(.5,.5),RenderTransform=zoom,Height=26,Padding=new Thickness(8,0,8,0),
                Background=Glass.Pill,CornerRadius=new CornerRadius(13),
                BorderBrush=Glass.LiquidRim,BorderThickness=new Thickness(.8),Child=row,Cursor=Cursors.Hand};
            // The centre column never borrows space from either set of buttons.
            var root=new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition());
            root.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
            root.ColumnDefinitions.Add(new ColumnDefinition());
            var status=new Viewbox{Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,
                HorizontalAlignment=HorizontalAlignment.Right,Child=right,Margin=new Thickness(12,0,0,0)};
            left.Margin=new Thickness(0,0,12,0);
            Grid.SetColumn(pill,1);Grid.SetColumn(status,2);
            root.Children.Add(left);root.Children.Add(pill);root.Children.Add(status);
            surface.Child=root;
            expand=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(112)};
            retract=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(190)};
            release=new DispatcherTimer{Interval=TimeSpan.FromSeconds(5)};
            expand.Tick+=delegate{expand.Stop();if(pill.IsMouseOver)OpenIsland();};
            retract.Tick+=delegate{
                retract.Stop();
                if(dashboard==null || dashboard.IsMouseOver || pill.IsMouseOver)return;
                dashboard.Retract();
                release.Start();
            };
            release.Tick+=delegate{
                release.Stop();
                if(dashboard!=null && !dashboard.IsVisible)DisposeIsland();
            };
            pill.MouseEnter+=delegate{
                retract.Stop();
                ZoomPill(zoom,1.032);
                if(DateTime.UtcNow>=hold)expand.Start();
            };
            pill.MouseLeave+=delegate{
                expand.Stop();ZoomPill(zoom,1);
                if(dashboard!=null && dashboard.IsVisible)retract.Start();
            };
            pill.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;ZoomPill(zoom,.964);};
            pill.MouseLeftButtonUp+=(s,e)=>{
                e.Handled=true;ZoomPill(zoom,1.032);
                if(CloseMenu!=null)CloseMenu();
                OpenIsland();
            };
            pill.MouseRightButtonUp+=(s,e)=>{e.Handled=true;IslandAction("widgets");};
            IsVisibleChanged+=delegate{
                if(IsVisible){MediaTile.Changed+=RefreshIsland;RefreshIsland();}
                else StopIsland();
            };
            Closing+=delegate{StopIsland();};
        }
        void StopIsland()
        {
            MediaTile.Changed-=RefreshIsland;
            StopPeaks();
            ResetIsland();
        }
        void StopPeaks()
        {
            if(peaks==null)return;
            peaks.Dispose();peaks=null;
            wave.Reset();
            if(dashboard!=null)dashboard.PlayerWave.Reset();
        }
        void DrawPeak(float value)
        {
            wave.Push(value);
            if(dashboard!=null && dashboard.IsVisible)dashboard.PlayerWave.Push(value);
        }
        static void ZoomPill(ScaleTransform zoom,double amount)
        {
            if(!SystemParameters.ClientAreaAnimation)return;
            var motion=new DoubleAnimation(zoom.ScaleX,amount,TimeSpan.FromMilliseconds(amount<1?72:145)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
            zoom.ScaleX=zoom.ScaleY=amount;
            zoom.BeginAnimation(ScaleTransform.ScaleXProperty,motion);
            zoom.BeginAnimation(ScaleTransform.ScaleYProperty,motion);
        }
        void DisposeIsland()
        {
            if(dashboard!=null){dashboard.Close();dashboard=null;}
        }
        internal void ResetIsland()
        {
            if(pill==null)return;
            DisposeIsland();
            release.Stop();retract.Stop();expand.Stop();
        }
        void RefreshIsland()
        {
            if(pill==null)return;
            string name=MediaTile.NowPlaying;
            string value=MediaTile.Playing && String.IsNullOrWhiteSpace(name)?Ui.T("播放中","播放中","Playing"):
                String.IsNullOrWhiteSpace(name)?DateTime.Now.ToString(
                Width<820?"M/d":Width<1160?(Ui.IsEnglish?"MMM d":"M月d日"):Ui.IsEnglish?"ddd, MMM d":"M月d日  ddd",Ui.Culture):name;
            if(summary.Text!=value)summary.Text=value;
            var cover=MediaTile.Artwork;
            var previous=activity.Background as ImageBrush;
            if(cover!=(previous==null?null:previous.ImageSource)){
                activity.Width=activity.Height=cover==null?10:19;
                activity.Background=cover==null?fallbackArt:new ImageBrush(cover){Stretch=Stretch.UniformToFill};
                if(IsVisible && SystemParameters.ClientAreaAnimation)
                    activity.BeginAnimation(OpacityProperty,new DoubleAnimation(.25,1,TimeSpan.FromMilliseconds(180)){FillBehavior=FillBehavior.Stop});
            }
            activity.Opacity=MediaTile.Playing?1:.82;
            if(MediaTile.Playing && IsVisible && SystemParameters.ClientAreaAnimation){
                if(peaks==null)peaks=new UI.Audio.Peaks(Dispatcher,DrawPeak);
            }else StopPeaks();
            if(dashboard!=null && dashboard.IsVisible)dashboard.Refresh();
        }
        internal void OpenIsland()
        {
            if(!IsVisible || pill==null || (MenuOpen!=null && MenuOpen()))return;
            expand.Stop();retract.Stop();release.Stop();
            usage.Close();proxy.Close();
            if(dashboard==null){
                dashboard=new IslandWindow(IslandAction);
                dashboard.MouseEnter+=delegate{retract.Stop();release.Stop();dashboard.Present();};
                dashboard.MouseLeave+=delegate{if(dashboard!=null && dashboard.IsVisible)retract.Start();};
            }
            dashboard.Top=Math.Ceiling(Top+ActualHeight)+4;
            dashboard.Present();
        }
        void IslandAction(string key)
        {
            hold=DateTime.UtcNow.AddMilliseconds(400);
            ResetIsland();
            select(key,Left+ActualWidth/2);
        }
    }

    internal sealed class IslandWindow : Window
    {
        readonly MediaTile player=new MediaTile(true);
        internal MusicWave PlayerWave {get{return player.Wave;}}
        readonly MonthTile mini=new MonthTile(true);
        readonly PerformanceTile meters=new PerformanceTile();
        readonly TextBlock time=UI.Label("",30),date=UI.Label("",11.5);
        readonly Action<string> select;
        readonly Grid body=new Grid{Width=666,Height=126};
        readonly Border surface;
        readonly Frost glass;
        readonly ScaleTransform size=new ScaleTransform();
        bool expanded;
        internal bool BackdropActive {get{return glass.Active;}}
        static readonly DependencyProperty RevealProperty=DependencyProperty.Register("Reveal",typeof(double),typeof(IslandWindow),
            new PropertyMetadata(1.0,(s,e)=>((IslandWindow)s).RenderReveal((double)e.NewValue)));
        internal IslandWindow(Action<string> action)
        {
            select=action;
            Title="LumaDock.Island";FontFamily=Ui.Font;
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;
            ShowActivated=false;ShowInTaskbar=false;Topmost=true;Background=Brushes.Transparent;
            SourceInitialized+=delegate{Glass.ToolWindow(this,true);};
            double scale=Math.Min(1,(Display.Width-16)/670);
            Width=670*scale;Height=130*scale;Left=Math.Round((Display.Width-Width)/2);Top=36;
            surface=new LiquidBorder{Background=Glass.IslandTint,
                BorderThickness=new Thickness(.8),BorderBrush=Glass.LiquidRim,
                RenderTransform=size,RenderTransformOrigin=new Point(.5,0),
                CornerRadius=new CornerRadius(26),VerticalAlignment=VerticalAlignment.Top,
                HorizontalAlignment=HorizontalAlignment.Center,Width=Width,Height=Height,
                Child=new Viewbox{Child=body,Stretch=Stretch.Uniform}};
            glass=new Frost(surface,Glass.FrostedIsland);
            glass.Reveal(1,1,1);
            Content=surface;
            UI.Place(body,mini,15,11,74,67);
            UI.Place(body,player,107,11,176,66);
            time.FontFamily=new FontFamily("Segoe UI Variable Display, Segoe UI");
            time.FontWeight=FontWeights.Bold;time.TextAlignment=date.TextAlignment=TextAlignment.Center;
            date.Opacity=.75;
            UI.Place(body,date,295,14,148,20);UI.Place(body,time,295,32,148,43);
            UI.Place(body,meters,473,12,170,64);
            UI.Place(body,new Border{Background=Icons.B("#26FFFFFF")},19,85,628,1);
            Button(0,"islandSettings","\uE713","设置","設定","Settings");
            Button(1,"library","\uE80A","应用库","應用程式庫","Apps");
            Button(2,"widgets","\uE74C","小组件","小工具","Widgets");
            Button(3,"controls","\uE9E9","控制中心","控制中心","Control Center");
            Button(4,"tray",null,"后台程序","背景應用程式","Tray Apps");
            MouseRightButtonUp+=delegate{select("widgets");};
            Refresh();
        }
        internal void Present()
        {
            if(expanded)return;
            expanded=true;
            if(!IsVisible){
                SetValue(RevealProperty,0.0);
                Refresh();
                Show();
            }
            AnimateTo(1);
        }
        internal void Retract()
        {
            if(!expanded)return;
            expanded=false;
            AnimateTo(0);
        }
        void AnimateTo(double target)
        {
            double start=(double)GetValue(RevealProperty);
            if(!SystemParameters.ClientAreaAnimation || Math.Abs(start-target)<.005){
                SetValue(RevealProperty,target);
                BeginAnimation(RevealProperty,null);
                if(!expanded)Hide();
                return;
            }
            var span=TimeSpan.FromMilliseconds((expanded?242:154)*Math.Sqrt(Math.Abs(target-start)));
            var motion=new DoubleAnimation(start,target,span){
                EasingFunction=new CubicEase{EasingMode=expanded?EasingMode.EaseOut:EasingMode.EaseInOut}};
            motion.Completed+=delegate{
                if(expanded!=(target==1))return;
                SetValue(RevealProperty,target);
                BeginAnimation(RevealProperty,null);
                if(!expanded && IsVisible)Hide();
            };
            BeginAnimation(RevealProperty,motion);
        }
        void RenderReveal(double progress)
        {
            // A single reversible clock controls tint, content and live backdrop.
            // The body stays measured at full size throughout the transition.
            size.ScaleX=.34+.66*progress;
            size.ScaleY=.28+.72*progress;
            surface.Opacity=Math.Min(1,progress*2.2);
            body.Opacity=Math.Max(0,(progress-.36)/.64);
            glass.Reveal(size.ScaleX,size.ScaleY,surface.Opacity);
        }
        void Button(int index,string key,string glyph,string cn,string tw,string en)
        {
            string text=Ui.T(cn,tw,en);
            var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
            row.Children.Add(glyph==null?(FrameworkElement)StatusArt.View(StatusArt.Tray,16):UI.Icon(glyph,13));
            var label=UI.Label(text,12);label.Margin=new Thickness(6,0,0,0);row.Children.Add(label);
            UI.Place(body,UI.Button(text,row,()=>select(key),true),10+index*129,90,127,32);
        }
        internal void Refresh()
        {
            var now=DateTime.Now;
            time.Text=now.ToString("HH:mm",Ui.Culture);
            date.Text=now.ToString(Ui.IsEnglish?"ddd, MMM d":"M月d日  ddd",Ui.Culture);
            mini.Refresh();player.Refresh();meters.Refresh();
        }
    }
}


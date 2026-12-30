using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using C=LumaDock.ControlCenter;

namespace LumaDock
{
    // The surrounding Flyout owns the rounded compositor backdrop. Keep the
    // notes and their scroll position alive when only the download changes.
    internal sealed class UpdatePanel : StackPanel
    {
        readonly Action close,check,install;
        readonly StackPanel body=new StackPanel(),footer=new StackPanel();
        readonly TextBlock title=C.Label("",17),version=C.Label("",12.5);
        readonly TextBlock status=C.Label("",12.5),percent=C.Label("",12.5);
        readonly ScaleTransform fill=new ScaleTransform(0,1);
        readonly Border bar=new Border{CornerRadius=new CornerRadius(3),Background=Icons.Gradient("#FF79DCFF","#FF3399FF")};
        ReleaseFeed shown;
        internal ScrollViewer Notes {get;private set;}
        internal string ProgressText {get{return percent.Text;}}
        internal string StateText {get{return status.Text;}}
        static readonly Brush Secondary=Icons.B("#D2E4EEFF");

        internal UpdatePanel(Action close,Action check,Action install)
        {
            this.close=close;this.check=check;this.install=install;
            Width=360;
            var row=new DockPanel{Height=48};
            var icon=new Image{Source=Icons.Get(new Pin("","@logo")),Width=46,Height=46,Margin=new Thickness(0,0,13,0)};
            RenderOptions.SetBitmapScalingMode(icon,BitmapScalingMode.HighQuality);
            row.Children.Add(icon);
            var hide=C.Button(Ui.T("收起","收合","Dismiss"),C.Icon("\uE711",11),close);
            hide.Width=hide.Height=26;
            DockPanel.SetDock(hide,Dock.Right);
            row.Children.Add(hide);
            title.FontWeight=FontWeights.SemiBold;
            version.Margin=new Thickness(0,3,0,0);version.Foreground=Secondary;
            row.Children.Add(new StackPanel{VerticalAlignment=VerticalAlignment.Center,Children={title,version}});
            Children.Add(row);
            Children.Add(new Border{Height=1,Margin=new Thickness(0,15,0,13),Background=Icons.B("#37EAF7FF")});
            Children.Add(body);
            footer.Margin=new Thickness(0,15,0,0);
            Children.Add(footer);
            status.FontWeight=FontWeights.SemiBold;
            percent.Foreground=Secondary;
            Typography.SetNumeralAlignment(percent,FontNumeralAlignment.Tabular);
            bar.RenderTransform=fill;
        }

        static string SizeText(int bytes)
        {
            if(bytes<1024)return bytes+" B";
            if(bytes<1048576)return (bytes/1024d).ToString("0.#",Ui.Culture)+" KB";
            return (bytes/1048576d).ToString("0.##",Ui.Culture)+" MB";
        }

        static TextBlock Text(string value)
        {
            return new TextBlock{Text=value,FontSize=13,FontFamily=Ui.Font,Foreground=Icons.B("#F5F9FCFF"),
                TextWrapping=TextWrapping.Wrap,LineHeight=20};
        }

        static Button ActionButton(string caption,Action action,bool primary)
        {
            var label=C.Label(caption,13);
            label.TextAlignment=TextAlignment.Center;
            label.FontWeight=FontWeights.SemiBold;
            var button=C.Button(caption,label,action);
            button.Height=36;
            var tile=(Border)button.Content;
            tile.CornerRadius=new CornerRadius(13);
            tile.BorderThickness=new Thickness(.7);
            tile.BorderBrush=Icons.Gradient("#64FFFFFF","#18FFFFFF");
            Brush rest=primary?(Brush)Icons.Gradient("#FF399DFF","#F81572E4"):Icons.B("#22F5FAFF");
            Brush hover=primary?(Brush)Icons.Gradient("#FF56B1FF","#FF2583F5"):Icons.B("#3EF3FAFF");
            tile.Background=rest;
            button.MouseEnter+=delegate{tile.Background=hover;};
            button.MouseLeave+=delegate{tile.Background=rest;};
            return button;
        }

        void Changelog(string text)
        {
            var heading=C.Label(Ui.T("本次更新","本次更新","What’s New"),14);
            heading.FontWeight=FontWeights.SemiBold;
            heading.Margin=new Thickness(0,0,0,9);
            body.Children.Add(heading);
            if(text.Length==0) {
                body.Children.Add(Text(Ui.T("此版本没有附加更新说明。","此版本未附更新說明。","No release notes were provided.")));
                return;
            }
            var lines=new StackPanel{Margin=new Thickness(0,0,5,0)};
            foreach(var line in text.Split('\n')) {
                bool bullet=line.StartsWith("• ",StringComparison.Ordinal);
                var row=new DockPanel{Margin=new Thickness(0,lines.Children.Count==0?0:7,0,0)};
                if(bullet)row.Children.Add(new Border{Width=5,Height=5,Background=Icons.B("#9FDCFF"),CornerRadius=new CornerRadius(3),
                    VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(2,8,10,0)});
                row.Children.Add(Text(bullet?line.Substring(2):line));
                lines.Children.Add(row);
            }
            Notes=new NoteScroll{Content=lines};
            body.Children.Add(Notes);
        }

        sealed class NoteScroll : ScrollViewer
        {
            // Only this constant is parsed. Release content never enters the template.
            static readonly Style scroll=(Style)XamlReader.Parse(
                @"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ScrollBar'>
                    <Setter Property='Width' Value='7'/><Setter Property='MinWidth' Value='7'/>
                    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
                      <Track Name='PART_Track' IsDirectionReversed='True' Orientation='Vertical'>
                        <Track.DecreaseRepeatButton><RepeatButton Opacity='0' Command='ScrollBar.PageUpCommand'/></Track.DecreaseRepeatButton>
                        <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>
                          <Border CornerRadius='3' Margin='1,0' Background='#72FFFFFF'/>
                        </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
                        <Track.IncreaseRepeatButton><RepeatButton Opacity='0' Command='ScrollBar.PageDownCommand'/></Track.IncreaseRepeatButton>
                      </Track>
                    </ControlTemplate></Setter.Value></Setter>
                  </Style>");
            static readonly DependencyProperty Travel=DependencyProperty.Register("Travel",typeof(double),typeof(NoteScroll),
                new PropertyMetadata(0d,(d,e)=>((NoteScroll)d).ScrollToVerticalOffset((double)e.NewValue)));
            double target;
            bool moving;
            internal NoteScroll()
            {
                MaxHeight=206;PanningMode=PanningMode.VerticalOnly;
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
                Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar),scroll);
            }
            protected override void OnMouseWheel(MouseWheelEventArgs e)
            {
                if(!SystemParameters.ClientAreaAnimation || ScrollableHeight<=0){base.OnMouseWheel(e);return;}
                target=Math.Max(0,Math.Min(ScrollableHeight,(moving?target:VerticalOffset)-e.Delta*.55));
                var glide=new DoubleAnimation(VerticalOffset,target,TimeSpan.FromMilliseconds(135)){
                    EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
                moving=true;
                glide.Completed+=delegate{moving=false;};
                BeginAnimation(Travel,glide);
                e.Handled=true;
            }
        }

        static void Reveal(FrameworkElement item)
        {
            if(!SystemParameters.ClientAreaAnimation || !item.IsLoaded)return;
            var shift=new TranslateTransform();
            item.RenderTransform=shift;
            var time=TimeSpan.FromMilliseconds(165);
            var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
            shift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(5,0,time){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
            item.BeginAnimation(OpacityProperty,new DoubleAnimation(.25,1,time){FillBehavior=FillBehavior.Stop});
        }

        internal void ShowState(ReleaseFeed release,bool checking,string failure,bool installing,int received,bool verified)
        {
            bool offer=release!=null && failure==null && !checking;
            title.Text=offer?"LumaDock "+release.Version.ToString(3):"LumaDock";
            version.Text=Ui.T("当前版本 ","目前版本 ","Current version ")+UpdateInstall.Current.ToString(3)+
                (offer?"   ·   "+SizeText(release.Size):"");
            if(!offer || shown!=release) {
                body.Children.Clear();Notes=null;shown=offer?release:null;
                if(offer)Changelog(ReleaseNotes.Read(release.Body,Ui.Culture.Name));
                else body.Children.Add(Text(checking?Ui.T("正在检查 GitHub 上的正式版本…","正在檢查 GitHub 上的正式版本…","Checking GitHub for a stable release…"):
                    failure??Ui.T("目前没有可用更新。","目前沒有可用更新。","You’re up to date.")));
                Reveal(body);
            }
            footer.Children.Clear();
            if(installing && offer) {
                var labels=new DockPanel();
                DockPanel.SetDock(percent,Dock.Right);
                labels.Children.Add(percent);labels.Children.Add(status);
                footer.Children.Add(labels);
                footer.Children.Add(new Grid{Height=6,Margin=new Thickness(0,9,0,3),Children={
                    new Border{Background=Icons.B("#3BC2DBFF"),CornerRadius=new CornerRadius(3)},bar}});
                Progress(received,verified);
            } else if(offer) {
                var actions=new DockPanel{Height=36};
                var later=ActionButton(Ui.T("稍后","稍後","Later"),close,false);
                later.Width=108;later.Margin=new Thickness(0,0,10,0);
                actions.Children.Add(later);
                actions.Children.Add(ActionButton(Ui.T("更新并重启","更新並重新啟動","Update & Restart"),install,true));
                footer.Children.Add(actions);
            } else if(failure!=null)footer.Children.Add(ActionButton(Ui.T("重新检查","重新檢查","Check Again"),check,true));
            else footer.Children.Add(ActionButton(checking?Ui.T("收起","收合","Dismiss"):Ui.T("完成","完成","Done"),close,false));
            Reveal(footer);
            Height=Double.NaN;
            Measure(new Size(Width,Double.PositiveInfinity));
            Height=Math.Ceiling(DesiredSize.Height);
        }

        internal void Progress(int bytes,bool verified)
        {
            if(shown==null)return;
            double fraction=Math.Max(0,Math.Min(1,(double)bytes/shown.Size));
            int value=(int)(fraction*100);
            status.Text=verified?Ui.T("校验通过，正在重启…","驗證通過，正在重新啟動…","Verified. Restarting…"):
                bytes==0?Ui.T("正在连接…","正在連線…","Connecting…"):
                value==100?Ui.T("正在校验…","正在驗證…","Verifying…"):
                Ui.T("正在下载","正在下載","Downloading");
            percent.Text=SizeText(bytes)+" / "+SizeText(shown.Size)+"   "+value+"%";
            double from=fill.ScaleX;
            fill.BeginAnimation(ScaleTransform.ScaleXProperty,null);
            fill.ScaleX=fraction;
            if(IsLoaded && SystemParameters.ClientAreaAnimation && fraction>from)
                fill.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(from,fraction,TimeSpan.FromMilliseconds(135)){
                    EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
        }
    }
}

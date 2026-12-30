using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace LumaDock
{
    internal sealed class Flyout : Window
    {
        internal int SystemDialogs;
        internal readonly Action FitContent;
        public static Border Wrap(FrameworkElement content, int padding)
        {
            bool library=content is Launcher;
            var frame=new GlassCard {
                Child=content, Padding=new Thickness(padding), CornerRadius=new CornerRadius(22),
                BorderThickness=new Thickness(1), BorderBrush=library?Icons.Gradient("#65FFFFFF","#2EFFFFFF"):Glass.Rim,
                Background=library?Icons.Gradient("#ED25272F","#E7101117"):Glass.Pane
            };
            new Frost(frame,library?Icons.Gradient("#B620222A","#BD101015"):Glass.FrostedCard);
            return frame;
        }
        public Flyout(FrameworkElement content, double center, double bottom, int padding, bool fromTop=false)
        {
            WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=true; Topmost=true; ShowInTaskbar=false;
            Background=Brushes.Transparent;
            FontFamily=Ui.Font;
            Foreground=Brushes.White;
            bool library=content is Launcher;
            var panel=Wrap(content,padding);
            var box=new Viewbox { Stretch=Stretch.Uniform,Child=panel,Margin=new Thickness(13) };
            Content=box;
            FitContent=delegate {
                var area=Display.WorkArea;
                double w=content.Width+padding*2+2, h=content.Height+padding*2+2;
                double space=library?area.Height-12:fromTop?area.Bottom-bottom:bottom-area.Top;
                double scale=Math.Min(1,Math.Min((area.Width-32)/w,Math.Max(1,space-20)/h));
                Width=Math.Ceiling(w*scale)+26; Height=Math.Ceiling(h*scale)+26;
                if(library){
                    Left=area.Left+Math.Round((area.Width-Width)/2);
                    Top=area.Top+Math.Round((area.Height-Height)/2);
                    return;
                }
                Left=Math.Max(area.Left,Math.Min(area.Right-Width,center-Width/2));
                Top=fromTop ? Math.Max(0,bottom-13) : Math.Max(area.Top,bottom-Height+13);
            };
            FitContent();
            SourceInitialized+=delegate{Glass.ToolWindow(this,false);};
            PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;Close();}};
            bool closing=false;
            Closing+=delegate{closing=true;};
            Deactivated+=delegate{if(IsVisible && !closing && SystemDialogs==0) Close();};
            Loaded+=delegate {
                if(!SystemParameters.ClientAreaAnimation)return;
                var trans=new TranslateTransform();
                var grow=new ScaleTransform(1,1);
                content.RenderTransformOrigin=library?new Point(.5,.5):new Point(Math.Max(0,Math.Min(1,(center-Left)/Width)),fromTop?0:1);
                var group=new TransformGroup();
                group.Children.Add(grow);group.Children.Add(trans);content.RenderTransform=group;
                var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
                var growIn=new DoubleAnimation(library?.93:.976,1,TimeSpan.FromMilliseconds(library?220:165)){EasingFunction=ease,FillBehavior=FillBehavior.Stop};
                grow.BeginAnimation(ScaleTransform.ScaleXProperty,growIn);
                grow.BeginAnimation(ScaleTransform.ScaleYProperty,growIn);
                var slide=new DoubleAnimation(library?9:fromTop?-6:7,0,TimeSpan.FromMilliseconds(165)){EasingFunction=ease,FillBehavior=FillBehavior.Stop};
                trans.BeginAnimation(TranslateTransform.YProperty,slide);
                (library?panel:content).BeginAnimation(OpacityProperty,new DoubleAnimation(library?0:.28,1,TimeSpan.FromMilliseconds(library?165:120)){FillBehavior=FillBehavior.Stop});
            };
        }
    }

    internal sealed class Commands : StackPanel
    {
        public Commands() { Width=208; Height=0; }
        public void Rule()
        {
            Children.Add(new Border{Height=1,Background=Icons.B("#38FFFFFF"),Margin=new Thickness(9,5,9,5)});
            Height+=11;
        }
        public void Add(string text, Action action, bool check=false,bool destructive=false)
        {
            var label=new TextBlock { Text=text,Foreground=Brushes.White,FontSize=13,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(10,0,check?30:10,0),VerticalAlignment=VerticalAlignment.Center };
            if(destructive)label.Foreground=Icons.B("#FFFFA89F");
            var mark=new TextBlock {Text=check?"\uE73E":"",FontSize=13,FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                Foreground=Icons.B("#80D6FF"),VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,0,12,0)};
            var row=new Border { Height=33,CornerRadius=new CornerRadius(9),Cursor=Cursors.Hand,Background=Brushes.Transparent,Child=new Grid{ Children={label,mark}} };
            row.MouseEnter+=delegate {row.Background=Icons.B(destructive?"#924C1D28":"#B42C83EB");};
            row.MouseLeave+=delegate {row.Background=Brushes.Transparent;};
            row.MouseLeftButtonUp+=delegate {Window.GetWindow(this).Close(); action();};
            Children.Add(row); Height+=33;
        }
    }
}

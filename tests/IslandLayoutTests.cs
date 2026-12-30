using System;
using System.Windows;
using System.Windows.Controls;

namespace LumaDock
{
    internal sealed partial class MenuBar
    {
        internal void VerifyFit(string lang)
        {
            var surface=(Border)Content;
            Content=null;
            var label=(TextBlock)((StackPanel)proxy.Child).Children[2];
            foreach(int w in new[]{2560,1920,1680,1536,1366,1280,1160,1024,900,820,800,640,512,2560}){
                Width=w;
                Refresh("Application name with a very long title");
                battery.Visibility=Visibility.Visible;
                power.Text="100%";
                Compact();
                foreach(var sample in new[]{"203.0.113.240","2001:0db8:1234:ffff:0000:0000:1234:abcd"}){
                    label.Text=sample;
                    surface.Measure(new Size(w,32));
                    surface.Arrange(new Rect(0,0,w,32));
                    surface.UpdateLayout();
                    double l=left.TranslatePoint(new Point(left.ActualWidth,0),surface).X;
                    double c=pill.TranslatePoint(new Point(),surface).X;
                    double r=right.TranslatePoint(new Point(),surface).X;
                    double end=right.TranslatePoint(new Point(right.ActualWidth,0),surface).X;
                    if(Math.Abs(c+pill.ActualWidth/2-w/2)>.6 || l>c-6 || r<c+pill.ActualWidth+6 ||
                        end>w || end<w-13 || c<0 || !date.IsArrangeValid ||
                        app.ActualHeight<10 || pill.ActualHeight>32 || right.ActualHeight<16 ||
                        (w>=1280 && label.Visibility!=Visibility.Visible))
                        throw new Exception(lang+" width "+w+" left "+l+" centre "+c+" right "+r+" end "+end);
                }
            }
        }
    }
    internal static class IslandLayoutTests
    {
        [STAThread]static int Main(){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            try{
                foreach(string lang in new[]{"zh-CN","zh-TW","en-US"}){
                    Ui.Use(lang);
                    var bar=new MenuBar(delegate{},true);
                    bar.VerifyFit(lang);
                    bar.Close();
                }
                Console.WriteLine("84 menu layouts passed, 512-2560 DIP, IPv4 and IPv6, three languages.");
                return 0;
            }catch(Exception e){Console.WriteLine(e);return 1;}
            finally{app.Shutdown();}
        }
    }
}

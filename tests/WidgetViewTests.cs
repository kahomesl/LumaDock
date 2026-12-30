using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LumaDock
{
    internal static class WidgetViewTests
    {
        static int checks;
        static void Check(bool yes,string name){if(!yes)throw new Exception(name);checks++;}
        static void Wait(int ms)
        {
            var frame=new DispatcherFrame();
            var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};
            t.Tick+=delegate{t.Stop();frame.Continue=false;};t.Start();Dispatcher.PushFrame(frame);
        }
        static void Draw(string preview)
        {
            var island=new IslandWindow(delegate{});
            var expanded=(Border)island.Content;island.Content=null;
            expanded.BeginAnimation(FrameworkElement.WidthProperty,null);
            expanded.BeginAnimation(FrameworkElement.HeightProperty,null);
            var body=((Viewbox)expanded.Child).Child;
            body.BeginAnimation(UIElement.OpacityProperty,null);
            var sheet=new Grid{Width=722,Height=645,Background=Icons.Gradient("#374153","#182330")};
            var panel=new WidgetPanel(new WidgetLayout{Mask=15},true,delegate{});
            var month=new MonthTile(false);
            var media=new MediaTile(false);
            var perf=new PerformanceTile();
            ControlCenter.Place(sheet,expanded,26,16,670,130);
            ControlCenter.Place(sheet,Flyout.Wrap(panel,14),28,168,368,459);
            ControlCenter.Place(sheet,Flyout.Wrap(month,12),425,168,246,210);
            ControlCenter.Place(sheet,Flyout.Wrap(media,13),425,397,246,110);
            ControlCenter.Place(sheet,Flyout.Wrap(perf,13),425,525,246,98);
            sheet.Measure(new Size(722,645));sheet.Arrange(new Rect(0,0,722,645));sheet.UpdateLayout();
            Check(month.Children.Count>=39,"days");
            Check(panel.Children.OfType<Border>().Count()==7,"six switches and location");
            Check(((Grid)body).Children.OfType<Button>().Count()==5,"shortcuts");
            Check(((Grid)body).Children.OfType<MonthTile>().Count()==1,"island calendar");
            Check(expanded.ActualWidth==670 && expanded.ActualHeight==130,"island bounds");
            if(preview!=null){
                var image=new RenderTargetBitmap(722,645,96,96,PixelFormats.Pbgra32);
                image.Render(sheet);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
                using(var file=File.Create(preview))png.Save(file);
            }
            island.Close();
        }
        [STAThread]static int Main(string[] args)
        {
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            string path=Path.Combine(Path.GetTempPath(),"WidgetLayout-"+Guid.NewGuid().ToString("N")+".json");
            try{
                var prefs=WidgetLayout.Read(path);
                Check(prefs.Island && prefs.Mask==11 && prefs.City=="" && !prefs.Enabled(2),"defaults");
                prefs.Island=false;prefs.Mask=23;prefs.City="Test City";
                prefs.Move(4,new Point(.3,.9));prefs.Move(1,new Point(-.1,1.4));
                Check(prefs.Write(path),"initial save");
                var saved=WidgetLayout.Read(path);
                Check(!saved.Island && saved.Mask==23 && saved.City==prefs.City && saved.Anchor(4)==new Point(.3,.9) &&
                    saved.Anchor(1)==new Point(0,1) && saved.Anchor(0)==null,"position persist");
                saved.Reset();Check(saved.Write(path) && WidgetLayout.Read(path).Anchor(1)==null,"reset");
                File.WriteAllText(path,"{broken");
                Check(WidgetLayout.Read(path).Island,"fallback");
                foreach(string lang in new[]{"zh-CN","zh-TW","en-US"}){
                    Ui.Use(lang);
                    Draw(args.Contains("--preview")?Path.Combine(AppDomain.CurrentDomain.BaseDirectory,lang+".png"):null);
                }
                if(args.Contains("--weather")){
                    Ui.Refresh();
                    var weather=new WeatherTile("",delegate{});
                    weather.Refresh();var timer=Stopwatch.StartNew();
                    while(weather.Status=="pending" && timer.ElapsedMilliseconds<30000)Wait(120);
                    Console.WriteLine("Automatic weather result: "+weather.Status);
                    Check(weather.Ready,"system location and live weather");
                }
                Console.WriteLine(checks+" widget checks passed");return 0;
            }catch(Exception ex){Console.WriteLine(ex.GetType().Name+": "+ex.Message+" in "+ex.TargetSite.Name);return 1;}
            finally{app.Shutdown();if(File.Exists(path))File.Delete(path);}
        }
    }
}

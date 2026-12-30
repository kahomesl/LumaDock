using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LumaDock
{
    internal sealed partial class MenuBar
    {
        internal void CheckPlaying(BitmapSource art)
        {
            RefreshIsland();
            if(((ImageBrush)activity.Background).ImageSource!=art || summary.Text!="Amber Skies" ||
                activity.Width!=19 || wave.Width<15)throw new Exception("playing pill");
        }
        internal void CheckIdle()
        {
            RefreshIsland();
            if(activity.Background is ImageBrush || summary.Text=="Amber Skies" || activity.Width!=10)
                throw new Exception("stale metadata");
        }
        internal MusicWave SmallWave {get{return wave;}}
    }
    internal static class IslandPlaybackTests
    {
        static BitmapSource Cover()
        {
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen()){
                dc.DrawRectangle(Icons.Gradient("#532175","#FF8357"),null,new Rect(0,0,136,136));
                dc.DrawEllipse(Icons.B("#FFFFB9"),null,new Point(83,61),29,29);
                dc.DrawGeometry(Icons.B("#974170"),null,Geometry.Parse("M0,77 L26,50 43,69 49,62 82,93 112,69 136,78 136,136 0,136 Z"));
                dc.DrawGeometry(Icons.B("#431D52"),null,Geometry.Parse("M0,91 L17,82 82,108 136,77 136,136 0,136 Z"));
                dc.DrawGeometry(Icons.B("#1B1739"),null,Geometry.Parse("M0,89 Q56,132 136,101 L136,136 0,136 Z"));
            }
            var cover=new RenderTargetBitmap(136,136,96,96,PixelFormats.Pbgra32);
            cover.Render(visual);cover.Freeze();return cover;
        }
        static void Verify(string path)
        {
            var field=typeof(MediaTile).GetField("current",BindingFlags.Static|BindingFlags.NonPublic);
            var original=field.GetValue(null);
            var test=Activator.CreateInstance(field.FieldType,true);
            var art=Cover();
            Action<string,object> assign=(id,value)=>field.FieldType.GetField(id,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(test,value);
            assign("Cover",art);assign("Title","Amber Skies");assign("Artist","Luma");assign("Playing",true);
            assign("Previous",true);assign("Toggle",true);assign("Next",true);
            assign("Position",48.0);assign("Duration",121.0);
            field.SetValue(null,test);
            var bar=new MenuBar(delegate{},true){Width=1280};
            var panel=new IslandWindow(delegate{});
            try{
                bar.CheckPlaying(art);
                if(panel.PlayerWave.Visibility!=Visibility.Visible)throw new Exception("playing indicator");
                foreach(var level in new float[]{.02f,.85f,.05f,.32f,.008f,.98f,.03f,.65f,.09f,.38f,.001f}){
                    bar.SmallWave.Push(level);panel.PlayerWave.Push(level);
                }
                var history=typeof(MusicWave).GetField("history",BindingFlags.NonPublic|BindingFlags.Instance);
                var samples=(double[])history.GetValue(bar.SmallWave);
                if(samples[1]<=samples[0] || samples[3]<=samples[2])throw new Exception("motion");
                var top=(Border)bar.Content;bar.Content=null;top.Background=Glass.FrostedTop;
                var card=(Border)panel.Content;panel.Content=null;card.Background=Glass.FrostedIsland;
                var canvas=new Canvas{Width=1280,Height=189,Background=new LinearGradientBrush(Color.FromRgb(25,51,68),Color.FromRgb(101,81,117),12)};
                canvas.Children.Add(top);top.Width=1280;top.Height=32;
                canvas.Children.Add(card);Canvas.SetLeft(card,305);Canvas.SetTop(card,36);
                canvas.Measure(new Size(1280,189));canvas.Arrange(new Rect(0,0,1280,189));canvas.UpdateLayout();
                if(path!=null){
                    var bitmap=new RenderTargetBitmap(1280,189,96,96,PixelFormats.Pbgra32);bitmap.Render(canvas);
                    var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using(var stream=File.Create(path))encoder.Save(stream);
                }
                for(int i=0;i<21;i++)bar.SmallWave.Push(0);
                if(Array.Exists(samples,x=>x!=0))throw new Exception("silence");
                field.SetValue(null,original);panel.Refresh();bar.CheckIdle();
                if(panel.PlayerWave.Visibility!=Visibility.Collapsed)throw new Exception("stop");
            }finally{field.SetValue(null,original);bar.Close();panel.Close();}
        }
        [STAThread] static int Main(string[] args){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            try{
                foreach(string locale in new[]{"zh-CN","zh-TW","en-US"}){
                    Ui.Use(locale);
                    Verify(args.Length>0 && locale=="zh-CN"?Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"playback.png"):null);
                }
                Console.WriteLine("Three locales, cover, playback, peaks, silence and teardown passed.");return 0;
            }catch(Exception e){Console.WriteLine(e);return 1;}
            finally{app.Shutdown();}
        }
    }
}
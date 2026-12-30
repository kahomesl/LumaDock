using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
namespace LumaDock {
 internal static class StatusArtTests {
    const BindingFlags Access=BindingFlags.NonPublic|BindingFlags.Instance;
    internal static T Field<T>(object o,string name){return (T)o.GetType().GetField(name,Access).GetValue(o);}
    internal static void Invoke(object o,string name){o.GetType().GetMethod(name,Access).Invoke(o,null);}
    internal static FrameworkElement Layout(MenuBar menu,string ip,double width) {
        var proxy=Field<ProxyBadge>(menu,"proxy");
        proxy.GetType().GetField("exit",Access).SetValue(proxy,NetworkStatus.Parse("ip="+ip+"\nloc=JP"));
        Invoke(proxy,"Paint");
        var flag=Field<Image>(proxy,"flag").Source as BitmapSource;
        if(flag==null || flag.PixelWidth!=48 || flag.PixelHeight!=32)throw new Exception("missing or wrong flag size");
        var popup=proxy.InfoPanel();
        var remote=(DockPanel)popup.Children[1];
        var local=(DockPanel)popup.Children[2];
        if(((Image)remote.Children[1]).Source!=flag || ((Image)local.Children[1]).Source!=StatusArt.Wired)
            throw new Exception("Public and local address icons must be distinct");
        menu.Width=width;
        menu.Refresh("LumaDock");
        var root=(FrameworkElement)menu.Content;
        for(int i=0;i<3;i++) {
            Invoke(menu,"Compact");
            root.Measure(new Size(width,32));root.Arrange(new Rect(0,0,width,32));root.UpdateLayout();
        }
        var right=Field<StackPanel>(menu,"right");
        var left=Field<StackPanel>(menu,"left");
        foreach(var item in right.Children)
        {
            var button=item as Border;
            if(button!=null && button.Child is Image && button.Width!=34)throw new Exception("inconsistent hit target");
        }
        var text=Field<TextBlock>(proxy,"ip");
        if(right.DesiredSize.Width+60>width || text.Text!=ip || text.ActualWidth<text.DesiredSize.Width-6)
            throw new Exception("Network clipping at "+width+" right "+right.DesiredSize.Width);
        var end=left.Children[0].TranslatePoint(new Point(left.Children[0].RenderSize.Width,0),root);
        if(end.X>right.TranslatePoint(new Point(0,0),root).X)throw new Exception("Logo overlap");
        return root;
    }
    [STAThread]static void Main() {
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        foreach(var language in new[]{"zh-CN","zh-TW","en-US"}) {
            Ui.Use(language);
            var m=new MenuBar(delegate{});
            foreach(var ip in new[]{"192.0.2.114","2001:db8:abcd:1234:5678:abcd:9abc:1234"})
              foreach(double width in new double[]{2048,1440,1280,1100,1024,960,800,720}) Layout(m,ip,width);
            m.Close();
        }
        Console.WriteLine("48 flag, IPv4/IPv6, locale and menu width tests passed");
        app.Shutdown();
    }
 }
}

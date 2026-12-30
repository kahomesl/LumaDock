using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace LumaDock
{
    // Run beside LumaDock. Changes only the test window, never the display mode or user settings.
    internal static class FullscreenTests
    {
        [DllImport("user32",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string cls,string title);
        [DllImport("user32")]static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32")]static extern bool GetWindowRect(IntPtr h,out Tasks.RectI r);
        [DllImport("user32")]static extern IntPtr WindowFromPoint(long p);
        [DllImport("user32")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
        static IntPtr dock,top,test;
        static readonly IntPtr[] widgets=new IntPtr[5];
        static Window w;
        static int checks;
        static void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
        static Tasks.RectI R(int l,int t,int r,int b){return new Tasks.RectI{Left=l,Top=t,Right=r,Bottom=b};}
        static void Bounds()
        {
            foreach(int width in new[]{1280,1920,2560,3840}){
                int height=width*9/16;
                var screen=R(0,0,width,height);
                Check(Tasks.CoversScreen(screen,screen),"full");
                Check(Tasks.CoversScreen(R(1,1,width-1,height-1),screen),"border");
                Check(Tasks.CoversScreen(R(-8,-8,width+8,height+8),screen),"overhang");
                Check(!Tasks.CoversScreen(R(0,0,width,height-2),screen),"short");
                Check(!Tasks.CoversScreen(R(0,32,width,height-90),screen),"work area");
                Check(!Tasks.CoversScreen(R(width,0,2*width,height),screen),"other display");
                Check(!Tasks.CoversScreen(R(0,0,width/2,height),screen),"snapped");
            }
        }
        static bool Bars(bool expected)
        {
            foreach(var h in widgets)if(h!=IntPtr.Zero && IsWindowVisible(h)!=expected)return false;
            return IsWindowVisible(dock)==expected && IsWindowVisible(top)==expected;
        }
        static async Task WaitBars(bool expected,string stage)
        {
            var watch=Stopwatch.StartNew();
            while(!Bars(expected) && watch.ElapsedMilliseconds<1700)await Task.Delay(20);
            Console.WriteLine("{0} Dock={1} Top={2} after {3}ms",stage,IsWindowVisible(dock),IsWindowVisible(top),watch.ElapsedMilliseconds);
            Check(Bars(expected),stage);
            Check(Tasks.Foreground()==test,"test lost foreground");
        }
        static bool Hit(int x,int y)
        {
            return WindowFromPoint(((long)y<<32)|(uint)x)==test;
        }
        static async Task Cover(int inset,int duration)
        {
            w.WindowState=WindowState.Normal;
            w.WindowStyle=WindowStyle.None;w.ResizeMode=ResizeMode.NoResize;
            w.Left=0;w.Top=0;w.Width=Display.Width;w.Height=Display.Height-inset/Display.Scale;
            await WaitBars(false,"full screen inset="+inset);
            Tasks.RectI r;
            Check(GetWindowRect(test,out r) && r.Left==0 && r.Top==0 && r.Right==Display.PixelWidth &&
                r.Bottom==Display.PixelHeight-inset,"actual test bounds");
            var clock=Stopwatch.StartNew();
            do {
                await Task.Delay(55);
                Check(Bars(false) && Tasks.Foreground()==test,"unexpected reappearance");
                int cx=Display.PixelWidth/2;
                Check(Hit(cx,4) && Hit(cx,r.Bottom-1) && Hit(cx,r.Bottom-Display.Pixels(14)) &&
                      Hit(cx-35,r.Bottom-Display.Pixels(37)) && Hit(cx+35,r.Bottom-Display.Pixels(37)),"glass or bar intercepts input");
            }while(clock.ElapsedMilliseconds<duration);
            Console.WriteLine("Hit testing passed {0}x{1}, {2}ms",r.Right,r.Bottom,clock.ElapsedMilliseconds);
        }
        static async Task Windowed()
        {
            w.Width=590;w.Height=236;
            w.Left=(Display.Width-w.Width)/2;w.Top=(Display.Height-w.Height)/2;
            await WaitBars(true,"windowed");
        }
        static async Task Run()
        {
            test=new WindowInteropHelper(w).Handle;
            w.Activate();
            await Task.Delay(300);
            Check(Tasks.Foreground()==test,"test never received foreground");
            var work=Display.WorkArea;
            w.WindowState=WindowState.Maximized;
            await Task.Delay(550);
            await WaitBars(true,"ordinary maximize");
            await Cover(0,2200);
            await Windowed();
            await Cover(1,500);
            await Windowed();
            Display.Read();
            Check(work==Display.WorkArea,"work area changed during test");
            Tasks.RectI r;
            Check(GetWindowRect(dock,out r) && Math.Abs(r.Bottom-Display.PixelHeight)<=1,"dock bottom after restore");
        }
        [STAThread]static int Main(string[] args)
        {
            try{
                Bounds();
                if(args.Length==1 && args[0]=="--live"){
                    dock=FindWindow(null,"LumaDock");top=FindWindow(null,"LumaDock.Top");
                    int count=0;
                    for(int i=0;i<widgets.Length;i++){
                        var h=widgets[i]=FindWindow(null,"LumaDock.Widget."+i);
                        if(h==IntPtr.Zero)continue;
                        Tasks.RectI box;
                        Check(GetWindowRect(h,out box) && box.Left>=0 && box.Top>=0 &&
                           box.Right<=Display.PixelWidth && box.Bottom<=Display.PixelHeight,"widget outside screen: "+i);
                        Console.WriteLine("widget {0} x={1} y={2} w={3} h={4}",i,box.Left,box.Top,box.Right-box.Left,box.Bottom-box.Top);
                        count++;
                    }
                    Console.WriteLine("Tracking "+count+" desktop widgets");
                    uint a,b;
                    Check(dock!=IntPtr.Zero && top!=IntPtr.Zero && GetWindowThreadProcessId(dock,out a)!=0 &&
                        GetWindowThreadProcessId(top,out b)!=0 && a==b && Bars(true),"LumaDock and top bar must be visible");
                    Check(!Tasks.IsFullscreen(),"another full-screen application is already running");
                    var app=new Application();
                    w=new Window{Title="LumaDock · 显示测试",Width=590,Height=236,WindowStartupLocation=WindowStartupLocation.CenterScreen,
                        Background=Icons.Gradient("#13253D","#192D42"),ShowInTaskbar=false,Content=new TextBlock{
                            Text="LumaDock   ·   全屏切换测试，稍后自动恢复",FontSize=18,Foreground=Brushes.White,
                            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
                    Exception error=null;
                    w.Loaded+=async delegate{try{await Run();}catch(Exception e){error=e;}finally{w.Close();}};
                    app.Run(w);
                    if(error!=null)throw error;
                }
                Console.WriteLine(checks+" fullscreen checks passed");return 0;
            }catch(Exception ex){Console.WriteLine("FAILED: "+ex.Message);return 1;}
        }
    }
}

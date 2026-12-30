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
    // An isolated WPF window outside the desktop. Exercise the real compositor
    // without registering a second appbar or sending input to other programs.
    internal static class IslandCycleTests
    {
        [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr h,int type);
        static async Task Check(int countLimit)
        {
            var panel=new IslandWindow(delegate{}){Top=-24000,Left=-24000,Topmost=false};
            var surface=(Border)panel.Content;
            var zoom=(ScaleTransform)surface.RenderTransform;
            var process=Process.GetCurrentProcess();
            var hwnd=IntPtr.Zero;
            int gdi=0,gui=0;
            try{
                for(int count=1;count<=countLimit;count++){
                    panel.Present();
                    await Task.Delay(315);
                    var handle=new WindowInteropHelper(panel).Handle;
                    if(count==1)hwnd=handle;
                    if(hwnd==IntPtr.Zero || hwnd!=handle || !panel.IsVisible || surface.Opacity<.99 || zoom.ScaleX<.999 ||
                        zoom.ScaleY<.999 || Application.Current.Windows.Count!=1)
                        throw new Exception("presentation "+count);
                    panel.Retract();
                    await Task.Delay(235);
                    if(panel.IsVisible || surface.Opacity>.01)throw new Exception("collapse "+count);
                    if(count%10!=2)continue;
                    process.Refresh();
                    int a=GetGuiResources(process.Handle,0),b=GetGuiResources(process.Handle,1);
                    if(count==2){gdi=a;gui=b;}
                    Console.WriteLine("cycles={0} GDI={1} USER={2} handles={3} private={4:0.0} MiB backdrop={5}",
                        count,a,b,process.HandleCount,process.PrivateMemorySize64/1048576.0,panel.BackdropActive);
                    if(a>gdi+6 || b>gui+5)throw new Exception("increasing GUI handles");
                }
            }finally{panel.Close();process.Dispose();}
            await Task.Delay(120);
            if(Application.Current.Windows.Count!=0 || panel.BackdropActive)throw new Exception("teardown");
        }
        [STAThread] static int Main(string[] args)
        {
            if(!ResidentMemory.Configure())return 4;
            RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            int result=1;
            app.Startup+=async delegate{
                try{await Check(Array.IndexOf(args,"--stress")>=0?122:32);Console.WriteLine("Reopen and release passed.");result=0;}
                catch(Exception e){Console.WriteLine(e.Message);}
                finally{app.Shutdown();}
            };
            app.Run();
            return result;
        }
    }
}

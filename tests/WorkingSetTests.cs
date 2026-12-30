using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LumaDock
{
    // Standalone STA test. No AppBar registration, real launches, desktop
    // changes, forced collections or calls that empty a working set.
    internal static class WorkingSetTests
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Stats {
            public uint Size, Faults;
            public long Peak, Resident, PeakPaged, Paged, PeakUnpaged, Unpaged, File, PeakFile, Private;
        }
        [DllImport("psapi")] static extern bool GetProcessMemoryInfo(IntPtr p,ref Stats stats,int size);
        [DllImport("user32")] static extern int GetGuiResources(IntPtr p,int type);
        static readonly IntPtr self=new IntPtr(-1);
        static Stats Read(){
            var s=new Stats{Size=(uint)Marshal.SizeOf(typeof(Stats))};
            if(!GetProcessMemoryInfo(self,ref s,(int)s.Size))throw new Exception("process metrics");
            return s;
        }
        static void State(string stage){
            var s=Read();
            Console.WriteLine("{0} WS={1:F2} peak={2:F2} private={3:F2} managed={4:F2} GDI={5} USER={6}",stage,
                s.Resident/1048576.0,s.Peak/1048576.0,s.Private/1048576.0,GC.GetTotalMemory(false)/1048576.0,
                GetGuiResources(self,0),GetGuiResources(self,1));
        }
        static void Report(string name,List<double> costs,uint faults){
            costs.Sort();
            Console.WriteLine("{0} n={1} median={2:F3} p95={3:F3} p99={4:F3} max={5:F3} faults={6}",name,costs.Count,
                costs[costs.Count/2],costs[(costs.Count*95-1)/100],costs[(costs.Count*99-1)/100],costs.Last(),faults);
        }
        static void Paint(FrameworkElement ui,RenderTargetBitmap target){
            var size=new Size(target.PixelWidth,target.PixelHeight);
            ui.Measure(size);ui.Arrange(new Rect(size));ui.UpdateLayout();
            target.Clear();target.Render(ui);
        }
        static async Task Run(int loops,bool limited,bool pressure)
        {
            var clock=Stopwatch.StartNew();
            var pins=Enumerable.Range(0,16).Select(i=>new Pin("Sample"+i,i%2==0?"@start":"@apps")).ToList();
            var strip=new Strip{Width=1360,Height=165,AvailableWidth=1316};
            strip.Populate(pins,new List<TaskItem>(),48);
            var bar=new MenuBar(delegate{},true);
            var panel=new IslandWindow(delegate{}){Left=-24000,Top=-24000,Topmost=false};
            var buffer=new RenderTargetBitmap(1360,165,96,96,PixelFormats.Pbgra32);
            var uiBuffer=new RenderTargetBitmap(860,550,96,96,PixelFormats.Pbgra32);
            var library=new List<double>();
            var control=new List<double>();
            var times=new List<double>();
            var first=new List<double>();
            panel.Present();
            await Task.Delay(300);
            bool glass=panel.BackdropActive;
            panel.Retract();
            Paint(strip,buffer);
            State("before-menus");
            // Simulate cold pages after an extended session separately from
            // the natural workload. Never allocate this ballast in production.
            byte[] cold=null;
            if(pressure){
                cold=new byte[96*1024*1024];
                for(int i=0;i<cold.Length;i+=4096)cold[i]=123;
                State("synthetic-cold-pages");
            }
            uint faults=0,menuFaults=0;
            for(int pass=0;pass<loops;pass++){
                uint start=Read().Faults;
                clock.Restart();
                var launcher=new Launcher(pins,delegate{},delegate{});
                Paint(Flyout.Wrap(launcher,16),uiBuffer);
                double apps=clock.Elapsed.TotalMilliseconds;
                clock.Restart();
                Paint(Flyout.Wrap(new ControlCenter(pins,delegate{},delegate{}),14),uiBuffer);
                double center=clock.Elapsed.TotalMilliseconds;
                menuFaults+=Read().Faults-start;
                if(pass==0){
                    Console.WriteLine("cold apps={0:F1} controls={1:F1} backdrop={2}",apps,center,glass);
                    if(!Pin.CatalogReady){
                        var startLoad=Stopwatch.StartNew();
                        var firstLoad=Pin.LoadApps();
                        var secondLoad=Pin.LoadApps();
                        var all=await firstLoad;
                        if(all.Count==0 || all!=await secondLoad)throw new Exception("shared catalogue");
                        Console.WriteLine("asynchronous catalogue ms="+startLoad.ElapsedMilliseconds);
                    }
                    State("cold");
                }else{library.Add(apps);control.Add(center);}
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                start=Read().Faults;
                for(int k=0;k<48;k++){
                    strip.Pointer=new Point(680+548*(1-Math.Abs(2-k/12.0)),120);
                    clock.Restart();
                    strip.ArrangeIcons(1000.0/120,true);
                    Paint(strip,buffer);
                    var elapsed=clock.Elapsed.TotalMilliseconds;
                    if(k==0)first.Add(elapsed);else times.Add(elapsed);
                }
                faults+=Read().Faults-start;
                bar.Refresh("Desktop");
                if(pass%6==0)panel.Present();
                if(pass%6==3)panel.Retract();
                if((pass+1)%12==0)State("cycle"+(pass+1));
                await Task.Delay(12);
            }
            Report("apps",library,menuFaults);Report("control",control,0);
            Report("firstDock",first,0);Report("sweep",times,faults);
            panel.Close();bar.Close();
            await Task.Delay(230);
            State("end");
            GC.KeepAlive(cold);
            if(limited && Read().Peak>=100000000L)throw new Exception("working set target");
        }
        [STAThread] static int Main(string[] args)
        {
            bool limited=args.Contains("--budget");
            if(limited && !ResidentMemory.Configure()){Console.WriteLine("budget unavailable");return 2;}
            Console.WriteLine(limited?(ResidentMemory.Budget>>20)+"MiB":"unrestricted");
            int result=1;
            RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.Startup+=async delegate{
                try{await Run(args.Contains("--stress")?120:24,limited,args.Contains("--pressure"));result=0;}
                catch(Exception e){Console.WriteLine("FAILED "+e.GetType().Name+" "+e.Message);}
                finally{app.Shutdown();}
            };
            app.Run();return result;
        }
    }
}

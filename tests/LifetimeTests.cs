using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace LumaDock
{
    // Standalone fixture only. No production process, appbar, personal settings,
    // shell inventory, media session, or network. Collect only in this test process.
    internal static class LifetimeTests
    {
        const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Static;
        static readonly Dictionary<string,List<WeakReference>> tracked=new Dictionary<string,List<WeakReference>>();
        static void Track(string name,object target)
        {
            List<WeakReference> list;
            if(!tracked.TryGetValue(name,out list))tracked[name]=list=new List<WeakReference>();
            list.Add(new WeakReference(target));
        }

        static void Drain(int delay)
        {
            var frame=new DispatcherFrame();
            var timer=new DispatcherTimer(DispatcherPriority.ApplicationIdle){Interval=TimeSpan.FromMilliseconds(delay)};
            timer.Tick+=delegate{timer.Stop();frame.Continue=false;};
            timer.Start();Dispatcher.PushFrame(frame);
        }

        static void Checkpoint()
        {
            for(int i=0;i<3;i++){
                Drain(45);
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            Console.WriteLine("Open windows {0}, live managed bytes {1}",Application.Current.Windows.Count,GC.GetTotalMemory(false));
            foreach(var pair in tracked)
                Console.WriteLine("{0} held {1}/{2}",pair.Key,pair.Value.Count(x=>x.IsAlive),pair.Value.Count);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Cycle(string id,Window w,bool offscreen)
        {
            Track(id,w);
            Track(id+" content",w.Content);
            w.ShowInTaskbar=false;
            w.ShowActivated=false;
            w.Topmost=false;
            w.Left=w.Top=-24000;
            if(offscreen){
                var island=w as IslandWindow;
                if(island!=null)island.Present();else w.Show();
                Drain(12);
                if(island!=null)island.Retract();
            }
            w.Close();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Batch(bool offscreen,int n)
        {
            var pins=new List<Pin>{new Pin("Fixture","fixture://pinned")};
            for(int i=0;i<n;i++){
                var commands=new Commands();
                commands.Add("Open",delegate{});
                commands.Add("Quit",delegate{});
                Cycle("Command",new Flyout(commands,400,400,6),offscreen);
                Cycle("Island",new IslandWindow(delegate{}),offscreen);
                Cycle("Alert",new CornerAlert("Sample","Sample"),offscreen);
                Cycle("Library",new Flyout(new Launcher(pins,delegate{},delegate{}),400,400,12),offscreen);
                Cycle("Widgets",new Flyout(new WidgetPanel(new WidgetLayout(),true,delegate{}),400,400,12),offscreen);
                Cycle("Bin",new Flyout(StackArt.Tile(SystemTools.RecycleBin,42),400,400,12),offscreen);
                // Keep actual endpoint probing and the topbar reservation disabled.
                Cycle("Controls",new Flyout(new ControlCenter(pins,delegate{},delegate{}),400,400,12),false);
                for(int j=0;j<10;j++)Track("Icon",Icons.Get(new Pin("Icon","fixture://icon/"+i+"/"+j),true));
            }
        }

        // Stress the path matcher independently of WPF and its 52-entry image LRU.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Paths(int count)
        {
            for(int i=0;i<count;i++){
                string path=@"C:\Fixture\Programs\Fictional App "+i.ToString("D6")+@"\bin\Example-X64.exe";
                if(Pin.Key(path)!=path.ToLowerInvariant())throw new Exception("key normalization");
            }
        }

        static void ProfilePaths()
        {
            var keys=(Dictionary<string,string>)typeof(Pin).GetField("keys",Hidden).GetValue(null);
            Paths(20);
            int baseline=keys.Count;
            long before=GC.GetTotalMemory(true);
            Paths(10020);
            long growth=GC.GetTotalMemory(true)-before;
            Console.WriteLine("10000 unique synthetic paths: +{0} retained cache keys, {1} live managed bytes",keys.Count-baseline,growth);
            if(keys.Count-baseline>256)throw new Exception("path cache unbounded");
        }

        [STAThread]static int Main(string[] args)
        {
            RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            try{
                var apps=Enumerable.Range(0,40).Select(i=>new Pin("App "+i,"fixture://app/"+i)).ToList();
                typeof(Pin).GetField("apps",Hidden).SetValue(null,apps);
                bool offscreen=args.Contains("--offscreen");
                Batch(offscreen,18);
                // WPF keeps short-lived references to recently focused search boxes.
                // Wait beyond those timers before declaring a retained window.
                Drain(offscreen?2500:340);Checkpoint();
                if(args.Contains("--paths"))ProfilePaths();
                if(app.Windows.Count!=0 || tracked.Any(x=>x.Value.Count(v=>v.IsAlive)>(x.Key=="Icon"?52:0)))
                    throw new Exception("unexpected retained windows or cache entries");
                return 0;
            }catch(Exception e){Console.WriteLine(e);return 1;}
            finally{app.Shutdown();}
        }
    }
}

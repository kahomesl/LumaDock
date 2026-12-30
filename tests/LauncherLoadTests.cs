using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace LumaDock
{
    // Exercise the real Loaded handler, including a dismissal during Shell enumeration.
    internal static class LauncherLoadTests
    {
        static T Read<T>(Launcher ui,string name)
        {
            return (T)typeof(Launcher).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(ui);
        }
        static Window Host(Launcher content)
        {
            return new Window{Left=-24000,Top=-24000,Width=860,Height=560,ShowActivated=false,ShowInTaskbar=false,
                IsEnabled=false,WindowStyle=WindowStyle.None,Content=content};
        }
        static async Task Check()
        {
            var pins=new List<Pin>{new Pin("Test unique pin 123","@apps")};
            var dismissed=new Launcher(pins,delegate{},delegate{});
            var a=Host(dismissed);
            a.Show();
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Loaded);
            a.Close();
            var ui=new Launcher(pins,delegate{},delegate{});
            var b=Host(ui);
            if(Read<List<Pin>>(ui,"results").Count!=1)throw new Exception("pinned first");
            b.Show();
            try{
                var field=Read<TextBox>(ui,"search");
                field.Text=pins[0].Name;
                for(int i=0;i<240 && Read<bool>(ui,"loading");i++)await Task.Delay(40);
                if(!Pin.CatalogReady || Read<bool>(ui,"loading"))throw new Exception("background result");
                if(field.Text!=pins[0].Name || Read<List<Pin>>(ui,"results").Count!=1)
                    throw new Exception("search changed");
                field.Clear();
                if(Read<List<Pin>>(ui,"results").Count<2 || Read<List<Pin>>(dismissed,"apps").Count!=0)
                    throw new Exception("closed launcher updated or no catalogue");
                Console.WriteLine("Pinned first frame, quick close/reopen, preserved search and live catalogue passed");
            }finally{b.Close();}
        }
        [STAThread] static int Main()
        {
            if(!ResidentMemory.Configure())return 2;
            RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
            int result=1;
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.Startup+=async delegate {
                try{await Check();result=0;}catch(Exception e){Console.WriteLine(e.GetType().Name+" "+e.Message);}
                finally{app.Shutdown();}
            };
            app.Run();
            return result;
        }
    }
}

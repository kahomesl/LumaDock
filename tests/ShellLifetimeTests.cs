using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
namespace LumaDock
{
    static class ShellLifetimeTests
    {
        [STAThread] static int Main(){
            int code=1;
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.Startup+=async delegate{
                try{
                    using(var p=Process.GetCurrentProcess()){
                        var name=Path.GetFileName(Assembly.GetExecutingAssembly().Location);
                        if(!Tasks.IsProcessImage(p.Id,name) || Tasks.IsProcessImage(p.Id,"other.exe") || Tasks.IsProcessImage(0,name))
                            throw new Exception("process identification");
                    }
                    var folder=typeof(Pin).GetField("folder",BindingFlags.Static|BindingFlags.NonPublic);
                    string pin=Pin.Shell+"Microsoft.Windows.Explorer";
                    var key=Pin.Key(pin);
                    if(folder.GetValue(null)==null)throw new Exception("batch");
                    await Dispatcher.Yield(DispatcherPriority.SystemIdle);
                    if(folder.GetValue(null)!=null || Pin.Key(pin)!=key)throw new Exception("retained Shell");
                    Console.WriteLine("Image-name validation and batch release passed");code=0;
                }catch(Exception e){Console.WriteLine(e.Message);}
                finally{app.Shutdown();}
            };
            app.Run();return code;
        }
    }
}
using System;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace LumaDock
{
    internal static class ProxyWakeTests
    {
        [STAThread]static int Main()
        {
            var dispatcher=Dispatcher.CurrentDispatcher;
            var folder=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"LumaDock-"+Guid.NewGuid().ToString("N"))).FullName;
            int fired=0,result=1;
            var clock=new Stopwatch();
            var watch=new ProxyWake(dispatcher,delegate {
                fired++;Console.WriteLine("Wake {0} after {1}ms",fired,clock.ElapsedMilliseconds);
            },folder);
            dispatcher.BeginInvoke(new Action(async delegate{
                try {
                    File.WriteAllText(Path.Combine(folder,"usage.sqlite-wal"),"irrelevant");
                    File.WriteAllText(Path.Combine(folder,"database.sqlite-shm"),"irrelevant");
                    await Task.Delay(1230);
                    if(fired!=0)throw new Exception("unrelated files");
                    for(int n=0;n<6;n++){
                        File.AppendAllText(Path.Combine(folder,"database.sqlite-wal"),"fixture");
                        await Task.Delay(65);
                    }
                    clock.Restart();
                    await Task.Delay(600);
                    if(fired!=0)throw new Exception("client still changing route");
                    await Task.Delay(870);
                    if(fired!=1)throw new Exception("coalescing");
                    clock.Restart();
                    File.WriteAllText(Path.Combine(folder,"database.sqlite"),"fixture");
                    await Task.Delay(2580);
                    if(fired!=2)throw new Exception("db signal");
                    watch.Dispose();
                    File.AppendAllText(Path.Combine(folder,"database.sqlite"),"fixture");
                    await Task.Delay(1150);
                    if(fired!=2)throw new Exception("disposed watcher");
                    result=0;
                }catch(Exception error){Console.WriteLine(error.Message);}
                finally {dispatcher.InvokeShutdown();}
            }));
            Dispatcher.Run();
            watch.Dispose();
            Directory.Delete(folder,true);
            return result;
        }
    }
}

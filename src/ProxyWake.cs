using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace LumaDock
{
    // FlClash persists selection changes asynchronously in the profile database.
    // Observe write notifications only. A write is a reason to check, not proof
    // that a route changed. Do not open the database or enable a controller.
    internal sealed class ProxyWake : IDisposable
    {
        readonly Dispatcher dispatcher;
        readonly DispatcherTimer delay;
        readonly Action refresh;
        readonly FileSystemWatcher watcher;
        DateTime first,lastProbe;
        int queued;
        bool disposed,focused;
        [StructLayout(LayoutKind.Sequential)]
        struct InputTime {public uint Size,Tick;}
        [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref InputTime time);
        uint lastInput;

        // No hooks or input contents. The timestamp is a fallback for clients
        // that delay database writes until the profile or window closes.
        internal void Foreground(string name)
        {
            bool active=name!=null && name.IndexOf("clash",StringComparison.OrdinalIgnoreCase)>=0;
            if(active) {
                var input=new InputTime{Size=8};
                if(GetLastInputInfo(ref input) && input.Tick!=lastInput && (DateTime.UtcNow-lastProbe).TotalSeconds>=4) {
                    lastInput=input.Tick;Schedule();
                }
            } else if(focused)Schedule();
            focused=active;
        }
        internal ProxyWake(Dispatcher dispatcher,Action refresh,string folder=null)
        {
            this.dispatcher=dispatcher;
            this.refresh=refresh;
            delay=new DispatcherTimer(DispatcherPriority.Background,dispatcher);
            delay.Tick+=Wake;
            if(folder==null)folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"com.follow\clash");
            if(!Directory.Exists(folder))return;
            try {
                watcher=new FileSystemWatcher(folder,"database.sqlite*"){
                    NotifyFilter=NotifyFilters.LastWrite|NotifyFilters.FileName|NotifyFilters.Size
                };
                watcher.Changed+=Changed;watcher.Created+=Changed;
                watcher.Renamed+=Changed;watcher.Deleted+=Changed;
                watcher.EnableRaisingEvents=true;
            } catch(Exception) {if(watcher!=null)watcher.Dispose();}
        }

        void Changed(object sender,FileSystemEventArgs e)
        {
            if(!String.Equals(e.Name,"database.sqlite-wal",StringComparison.OrdinalIgnoreCase) &&
               !String.Equals(e.Name,"database.sqlite",StringComparison.OrdinalIgnoreCase))return;
            if(Interlocked.Exchange(ref queued,1)!=0 || dispatcher.HasShutdownStarted)return;
            dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                Interlocked.Exchange(ref queued,0);
                Schedule();
            }));
        }

        internal void Schedule()
        {
            if(disposed)return;
            // Coalesce bursts while the client settles. Do not starve a busy WAL.
            DateTime now=DateTime.UtcNow;
            if(!delay.IsEnabled)first=now;
            else if((now-first).TotalSeconds>=2)return;
            delay.Stop();
            delay.Interval=TimeSpan.FromMilliseconds(Math.Max(960,2400-(now-lastProbe).TotalMilliseconds));
            delay.Start();
        }
        void Wake(object sender,EventArgs e)
        {
            delay.Stop();
            lastProbe=DateTime.UtcNow;
            if(!disposed)refresh();
        }
        public void Dispose()
        {
            disposed=true;delay.Stop();
            if(watcher!=null)watcher.Dispose();
        }
    }
}

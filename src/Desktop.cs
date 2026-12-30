using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace LumaDock
{
    internal static class Login
    {
        static readonly string Startup=Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        static readonly string FileName=Path.Combine(Startup,"LumaDock.lnk");
        static readonly string App=Assembly.GetExecutingAssembly().Location;
        static object Link()
        {
            var shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            try {return shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{FileName});}
            finally { Marshal.ReleaseComObject(shell); }
        }
        static void Set(object link,string name,string text)
        {
            link.GetType().InvokeMember(name,BindingFlags.SetProperty,null,link,new object[]{text});
        }
        public static bool Enabled
        {
            get {
                if(!File.Exists(FileName)) return false;
                object link=null;
                try {
                    link=Link();
                    string path=(string)link.GetType().InvokeMember("TargetPath",BindingFlags.GetProperty,null,link,null);
                    return String.Equals(path,App,StringComparison.OrdinalIgnoreCase);
                }
                catch(Exception) { return false; }
                finally { if(link!=null)Marshal.ReleaseComObject(link); }
            }
        }
        public static void Change(bool enabled)
        {
            if(String.IsNullOrEmpty(Startup))throw new IOException(Ui.T("未找到当前账户的启动文件夹。","找不到目前帳戶的啟動資料夾。","Your Startup folder could not be found."));
            if(File.Exists(FileName) && !Enabled)throw new IOException(Ui.T("启动文件夹已有同名快捷方式，请先检查它的目标。","啟動資料夾已有同名捷徑，請先檢查捷徑目標。","A shortcut with this name exists in Startup. Check its target first."));
            if(enabled) {
                Directory.CreateDirectory(Startup);
                var link=Link();
                try {
                    Set(link,"TargetPath",App);
                    Set(link,"WorkingDirectory",Path.GetDirectoryName(App));
                    Set(link,"Description","LumaDock");
                    link.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
                } finally {Marshal.ReleaseComObject(link);}
            } else if(Enabled) File.Delete(FileName);
            if(Enabled!=enabled) throw new IOException(Ui.T("未能更新启动快捷方式。","無法更新啟動捷徑。","Couldn’t update the startup shortcut."));
        }
    }

    // Only the native toast container is repositioned. We never read a message,
    // access notification history or display a window that Windows has hidden.
    internal sealed class NativeBanners : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Monitor { public int Size; public Tasks.RectI Screen,Work; public int Flags; }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string title);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr hwnd,out int pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Tasks.RectI rect);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd,int flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor,ref Monitor info);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int cx,int cy,int flags);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int attr,out int value,int size);
        delegate void Changed(IntPtr hook,uint message,IntPtr window,int obj,int child,uint thread,uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,Changed handler,int pid,int thread,uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        readonly Changed onChange;
        readonly Stopwatch clock=Stopwatch.StartNew();
        IntPtr boundsHook,visibleHook,showHook;
        IntPtr target;
        int processId;
        long lastCheck, lastMove, appeared;
        int retries;
        bool moved,pending,visible;
        const string ClassName="Windows.UI.Core.CoreWindow";

        public NativeBanners()
        {
            onChange=delegate(IntPtr hook,uint message,IntPtr window,int obj,int child,uint thread,uint time) {
                if(window!=target || obj!=0 || child!=0)return;
                if(message==0x8003 || message==0x8017)Reset();
                else Position(clock.ElapsedMilliseconds,true);
            };
        }
        void Reset()
        {
            moved=pending=visible=false;retries=0;lastMove=-100;
        }
        void Detach()
        {
            if(boundsHook!=IntPtr.Zero) UnhookWinEvent(boundsHook);
            if(visibleHook!=IntPtr.Zero) UnhookWinEvent(visibleHook);
            if(showHook!=IntPtr.Zero)UnhookWinEvent(showHook);
            boundsHook=visibleHook=showHook=target=IntPtr.Zero;
            Reset();lastCheck=0;
        }
        void Find()
        {
            IntPtr candidate=FindWindow(ClassName,"新通知");
            if(candidate==IntPtr.Zero)candidate=FindWindow(ClassName,"New notification");
            if(target==candidate)return;
            Detach();
            int pid;
            if(candidate==IntPtr.Zero || GetWindowThreadProcessId(candidate,out pid)==0)return;
            if(!Tasks.IsProcessImage(pid,"ShellExperienceHost.exe"))return;
            target=candidate;processId=pid;
            // Watch only this shell process, out of process. A size change
            // or an uncloak can arrive before the next dispatcher timer tick.
            boundsHook=SetWinEventHook(0x800B,0x800B,IntPtr.Zero,onChange,pid,0,2);
            visibleHook=SetWinEventHook(0x8017,0x8018,IntPtr.Zero,onChange,pid,0,2);
            showHook=SetWinEventHook(0x8002,0x8003,IntPtr.Zero,onChange,pid,0,2);
        }
        public void Tick(bool enabled)
        {
            if(!enabled) { if(target!=IntPtr.Zero)Dispose(); return; }
            long now=clock.ElapsedMilliseconds;
            if(now-lastCheck>1500 || lastCheck==0) { Find();lastCheck=now; }
            else if(!pending && boundsHook!=IntPtr.Zero && visibleHook!=IntPtr.Zero && showHook!=IntPtr.Zero)return;
            Position(now,true);
        }
        public bool Showing(bool refresh)
        {
            if(refresh) { Find();Position(clock.ElapsedMilliseconds,true); }
            return visible;
        }
        public bool JustAppeared { get { return visible && clock.ElapsedMilliseconds-appeared<950; } }
        void Position(long now,bool enabled)
        {
            bool wasVisible=visible;
            visible=pending=false;
            Tasks.RectI r; int pid,cloaked;
            if(target==IntPtr.Zero || !IsWindowVisible(target) || !GetWindowRect(target,out r) ||
                r.Bottom<=r.Top || r.Right<=r.Left ||
                DwmGetWindowAttribute(target,14,out cloaked,4)!=0 || cloaked!=0) {
                Reset();return;
            }
            if(GetWindowThreadProcessId(target,out pid)==0 || pid!=processId){Detach();return;}
            var info=new Monitor { Size=Marshal.SizeOf(typeof(Monitor)) };
            if(!GetMonitorInfo(MonitorFromWindow(target,0),ref info))return;
            var work=info.Work;
            int w=r.Right-r.Left,h=r.Bottom-r.Top;
            if(w>=work.Right-work.Left || h>=work.Bottom-work.Top ||
               r.Left>=info.Screen.Right || r.Top>=info.Screen.Bottom ||
               r.Right<=info.Screen.Left || r.Bottom<=info.Screen.Top)return;
            visible=true;
            if(!wasVisible)appeared=now;
            int x=work.Right-w, y=enabled ? work.Top : work.Bottom-h;
            if(x==r.Left && y==r.Top){retries=0;return;}
            if(enabled && retries>=6)return;
            // SWP_ASYNCWINDOWPOS queues a request. Recheck the actual position.
            pending=enabled;
            if(enabled && now-lastMove<100)return;
            lastMove=now;
            if(SetWindowPos(target,IntPtr.Zero,x,y,0,0,0x4215)) moved=enabled;
            retries++;
        }
        public void Dispose()
        {
            if(moved)Position(clock.ElapsedMilliseconds,false);
            Detach();
        }
    }
}


using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

namespace LumaDock
{
    // Hide Explorer's primary bar itself. Its "automatically hide" preference
    // stays untouched, so there is no new hot edge or permanent shell change.
    internal sealed class Taskbar : IDisposable
    {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr FindWindow(string cls,string name);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window,int command);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out int pid);
        static readonly string Marker=Path.Combine(Layout.Folder,"taskbar.hidden");
        // One sleeping guard protects both shell surfaces, including the case where
        // the user wants the original taskbar visible and only groups desktop icons.
        internal static readonly string Session=Guid.NewGuid().ToString("N");
        static Process recovery;
        IntPtr shell;
        bool active;
        bool warn;
        long peekUntil;
        public bool Peeking {get{return active && Stopwatch.GetTimestamp()<peekUntil;}}
        public void Peek()
        {
            if(!active || shell==IntPtr.Zero || shell!=Primary())return;
            peekUntil=Stopwatch.GetTimestamp()+12*Stopwatch.Frequency;
            ShowWindowAsync(shell,8);
        }

        // An old bundled guard cannot signal this version of the handshake.
        const string Ready=@"Local\LumaDock.Ready2.";
        static Process StartGuard(string path,string args,bool native)
        {
            using(var ready=new EventWaitHandle(false,EventResetMode.AutoReset,Ready+(native?"":"CLR.")+Session)) {
                var child=Process.Start(new ProcessStartInfo(path,args){UseShellExecute=false,CreateNoWindow=true});
                if(child==null)return null;
                // Only hide after the guard has verified and opened this process.
                if(ready.WaitOne(2000) && !child.HasExited)return child;
                child.Dispose();
                return null;
            }
        }
        static Process Guard()
        {
            var app=Assembly.GetExecutingAssembly();
            string args;
            using(var self=Process.GetCurrentProcess())args=self.Id+" "+Session;
            string path=Path.Combine(Path.GetDirectoryName(app.Location),"LumaDock.Recovery.exe");
            string data=Environment.GetEnvironmentVariable("LOCALAPPDATA")??"";
            if(File.Exists(path) && String.Equals(Path.GetFileName(app.Location),"LumaDock.exe",StringComparison.OrdinalIgnoreCase)
                && String.Equals(Path.Combine(data,@"LumaDock\taskbar.hidden"),Marker,StringComparison.OrdinalIgnoreCase)) {
                try {
                    // Keep a read lock through startup. A missing or replaced companion
                    // must never execute in place of the copy we built.
                    using(var expected=app.GetManifestResourceStream("Recovery"))
                    using(var file=File.OpenRead(path)) {
                        if(expected!=null && file.Length==expected.Length) {
                            int b;
                            while((b=expected.ReadByte())!=-1 && b==file.ReadByte()) { }
                            if(b==-1) {
                                var native=StartGuard(path,args,true);
                                if(native!=null)return native;
                            }
                        }
                    }
                } catch(IOException) { } catch(UnauthorizedAccessException) { } catch(System.ComponentModel.Win32Exception) { }
            }
            return StartGuard(app.Location,"--taskbar-recovery "+args,false);
        }

        internal static bool EnsureGuard()
        {
            try {
                if(recovery!=null && !recovery.HasExited)return true;
                if(recovery!=null){recovery.Dispose();recovery=null;}
                recovery=Guard();
                return recovery!=null;
            } catch(Exception){return false;}
        }

        static IntPtr Primary()
        {
            var hwnd=FindWindow("Shell_TrayWnd",null);
            int pid;
            if(hwnd==IntPtr.Zero || GetWindowThreadProcessId(hwnd,out pid)==0)return IntPtr.Zero;
            return Tasks.IsProcessImage(pid,"explorer.exe")?hwnd:IntPtr.Zero;
        }
        public bool Update(bool hide)
        {
            if(!hide) {Dispose();warn=false;return true;}
            var current=FindWindow("Shell_TrayWnd",null);
            if(current==IntPtr.Zero){shell=IntPtr.Zero;return true;}
            if(active && current==shell && recovery!=null && !recovery.HasExited)return true;
            shell=Primary();
            if(shell==IntPtr.Zero)return true;
            if(!active && !IsWindowVisible(shell) && !File.Exists(Marker))return true;
            try {
                Directory.CreateDirectory(Layout.Folder);
                if(!EnsureGuard())throw new IOException();
                File.WriteAllText(Marker,Session);
                active=true;warn=false;
                KeepHidden();
                return true;
            } catch(Exception) {
                Dispose();
                bool first=!warn; warn=true;return !first;
            }
        }
        public void KeepHidden(bool cancelPeek=false)
        {
            if(cancelPeek)peekUntil=0;
            if(active && !Peeking && shell!=IntPtr.Zero && IsWindowVisible(shell) && shell==FindWindow("Shell_TrayWnd",null))
                ShowWindowAsync(shell,0);
        }
        static void Restore(string owner)
        {
            try {
                if(!File.Exists(Marker) || File.ReadAllText(Marker)!=owner)return;
                var hwnd=Primary();
                if(hwnd!=IntPtr.Zero && !IsWindowVisible(hwnd)) {
                    ShowWindowAsync(hwnd,8); // SW_SHOWNA
                    for(int i=0;i<12 && !IsWindowVisible(hwnd);i++)Thread.Sleep(15);
                    if(!IsWindowVisible(hwnd))return;
                }
                if(File.ReadAllText(Marker)==owner)File.Delete(Marker);
            } catch(IOException) { } catch(UnauthorizedAccessException) { }
        }
        public void Dispose()
        {
            if(!active)return;
            active=false;
            peekUntil=0;
            Restore(Session);
            shell=IntPtr.Zero;
        }

        // If the UI process is forcibly closed, its finally block cannot run.
        // This instance waits without polling and never starts a replacement UI.
        public static void Recover(string[] args)
        {
            int id;Guid token;
            if(args.Length!=3 || !int.TryParse(args[1],out id) || !Guid.TryParseExact(args[2],"N",out token))return;
            try {
                using(var parent=Process.GetProcessById(id)) {
                    if(!String.Equals(parent.MainModule.FileName,Assembly.GetExecutingAssembly().Location,StringComparison.OrdinalIgnoreCase))return;
                    if(parent.HasExited)return;
                    using(var ready=EventWaitHandle.OpenExisting(Ready+"CLR."+args[2]))ready.Set();
                    parent.WaitForExit();
                }
            } catch(WaitHandleCannotBeOpenedException) {return;} catch(UnauthorizedAccessException) {return;}
            catch(ArgumentException) { } catch(InvalidOperationException) { } catch(System.ComponentModel.Win32Exception) {return;}
            IconGuard.Recover(args[2]);
            Restore(args[2]);
        }
    }
}

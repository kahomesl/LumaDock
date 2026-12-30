using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Linq;

namespace LumaDock
{
    internal static partial class Tasks
    {
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        struct Entry
        {
            public uint Size, Usage, Pid;
            public UIntPtr Heap;
            public uint Module, Threads, Parent;
            public int Priority;
            public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=260)] public string File;
        }
        [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(uint flags,uint pid);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool Process32First(IntPtr snap,ref Entry e);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool Process32Next(IntPtr snap,ref Entry e);
        [DllImport("kernel32.dll")] static extern bool ProcessIdToSessionId(uint pid,out uint session);

        // The dot belongs to the app, independently of the visible window previews.
        // Only look up executable paths for candidates from this Dock and session.
        internal static HashSet<string> Background(IEnumerable<Pin> apps,List<TaskItem> visible)
        {
            var result=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var app in apps) {
                string key=Pin.Key(app.Path);
                if(key.Length==0 || key[0]=='@' || visible.Any(item=>Matches(item,key)))continue;
                if(key.EndsWith(@"\explorer.exe",StringComparison.OrdinalIgnoreCase))continue;
                if(known.Values.Any(item=>Matches(item,key) && Alive(item))) {
                    result.Add(key);continue;
                }
                if(key.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) && Path.IsPathRooted(key)) {
                    names.Add(Path.GetFileName(key));paths.Add(key);
                }
            }
            uint own;
            if(names.Count==0 || !ProcessIdToSessionId(OwnPid,out own))return result;
            var snap=CreateToolhelp32Snapshot(2,0);
            if(snap==new IntPtr(-1))return result;
            try {
                var e=new Entry{Size=(uint)Marshal.SizeOf(typeof(Entry))};
                if(!Process32First(snap,ref e))return result;
                do {
                    uint session;
                    if(e.Pid==OwnPid || !names.Contains(e.File) ||
                        !ProcessIdToSessionId(e.Pid,out session) || session!=own)continue;
                    var item=new TaskItem();
                    if(Identify(e.Pid,item) && paths.Contains(item.Path)) {
                        result.Add(item.Path);
                        names.Remove(e.File);
                    }
                } while(names.Count>0 && Process32Next(snap,ref e));
            } finally { CloseHandle(snap); }
            return result;
        }
    }
}

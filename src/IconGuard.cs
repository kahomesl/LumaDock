using System;
using System.Runtime.InteropServices;

namespace LumaDock
{
    // Only change the visibility of Explorer's icon list. Leave the shell view
    // itself in place for the wallpaper and background context menu. In particular
    // never toggle Explorer's persistent "Show desktop icons" setting.
    internal static class IconGuard
    {
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window,uint flags);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window,int command);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool SetProp(IntPtr window,string key,IntPtr value);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetProp(IntPtr window,string key);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr RemoveProp(IntPtr window,string key);
        [DllImport("shell32.dll")] static extern void SHGetSettings(out uint flags,uint mask);

        const string Prefix="LumaDock.Icons.";
        static readonly string Key=Prefix+Taskbar.Session;
        static IntPtr desktop,list;
        static bool wanted;
        internal static IntPtr DesktopHandle {get{return desktop;}}

        static uint ProcessOf(IntPtr window)
        {
            uint pid;
            return window!=IntPtr.Zero && GetWindowThreadProcessId(window,out pid)!=0?pid:0;
        }
        static IntPtr Discover()
        {
            var shell=GetShellWindow();
            uint pid=ProcessOf(shell);
            desktop=IntPtr.Zero;
            if(pid==0)return IntPtr.Zero;
            // The view can move between Progman and an Explorer WorkerW, e.g.
            // while switching wallpapers, with or without restarting Explorer.
            var worker=IntPtr.Zero;
            for(var root=shell;root!=IntPtr.Zero;root=worker=FindWindowEx(IntPtr.Zero,worker,"WorkerW",null)) {
                if(ProcessOf(root)!=pid)continue;
                var view=FindWindowEx(root,IntPtr.Zero,"SHELLDLL_DefView",null);
                if(ProcessOf(view)!=pid)continue;
                var icons=FindWindowEx(view,IntPtr.Zero,"SysListView32",null);
                if(ProcessOf(icons)!=pid)continue;
                desktop=root;
                return icons;
            }
            return IntPtr.Zero;
        }
        static bool HiddenByExplorer()
        {
            uint flags;
            SHGetSettings(out flags,0x4000); // SSF_HIDEICONS, SHELLFLAGSTATE.fHideIcons
            return (flags&0x1000)!=0;
        }
        internal static bool Hide()
        {
            var icons=Discover();
            if(list!=icons)Release(list,Key);
            list=icons;
            if(list==IntPtr.Zero)return false;
            if(!Taskbar.EnsureGuard()){Release(list,Key);return false;}
            if(IsWindowVisible(list)) {
                // A window property dies with this precise control. Even after a
                // shell restart a recycled handle cannot restore somebody else's list.
                if(!SetProp(list,Key,new IntPtr(1)))return false;
                if(!ShowWindowAsync(list,0)){RemoveProp(list,Key);return false;}
            }
            wanted=true;
            return true;
        }
        internal static void Ensure()
        {
            if(!wanted)return;
            if(list==IntPtr.Zero || GetAncestor(list,2)!=desktop || IsWindowVisible(list))Hide();
            else if(!Taskbar.EnsureGuard())Release(list,Key);
        }
        static void Release(IntPtr icons,string key)
        {
            if(icons==IntPtr.Zero || GetProp(icons,key)==IntPtr.Zero)return;
            // Post a matching show even if a just-queued hide has not run yet.
            if(HiddenByExplorer() || ShowWindowAsync(icons,8))RemoveProp(icons,key);
        }
        internal static void Restore()
        {
            wanted=false;
            Release(list,Key);
            list=desktop=IntPtr.Zero;
        }
        internal static void Recover(string owner)
        {
            Release(Discover(),Prefix+owner);
        }
    }
}

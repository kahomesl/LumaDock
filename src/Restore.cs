using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace LumaDock
{
    internal static partial class Tasks
    {
        [StructLayout(LayoutKind.Sequential)]
        struct TrayIcon { public int Size; public IntPtr Window; public uint Id; public Guid Guid; }
        [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(ref TrayIcon icon,out RectI bounds);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);

        static string WindowClass(IntPtr h)
        {
            var name=new StringBuilder(128);
            GetClassName(h,name,name.Capacity);
            return name.ToString();
        }

        internal static bool Matches(TaskItem item,string key)
        {
            return !String.IsNullOrEmpty(key) && (String.Equals(item.Path,key,StringComparison.OrdinalIgnoreCase) ||
                String.Equals(item.AppId,key,StringComparison.OrdinalIgnoreCase));
        }

        // A hidden helper (e.g. a tray message sink) must never be made visible.
        // Only reuse a former app window, or a recognisable main window on cold start.
        internal static TaskItem Hidden(Pin pin)
        {
            string key=Pin.Key(pin.Path);
            if(!key.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) || !Path.IsPathRooted(key))return null;
            string leaf=Path.GetFileNameWithoutExtension(key);
            bool wechat=leaf=="weixin" || leaf=="wechat";
            TaskItem best=null;
            int rank=0;
            var text=new StringBuilder(260);
            EnumWindows(delegate(IntPtr h,IntPtr unused) {
                uint pid;
                int cloaked;
                RectI r;
                if(IsWindowVisible(h) || !IsWindowEnabled(h) || GetWindow(h,4)!=IntPtr.Zero ||
                    (GetWindowLong(h,-20)&0x08000080)!=0 || !GetWindowRect(h,out r) ||
                    (!IsIconic(h) && (r.Right-r.Left<210 || r.Bottom-r.Top<110)) ||
                    GetWindowThreadProcessId(h,out pid)==0 || pid==OwnPid || GetWindowText(h,text,text.Capacity)==0) return true;
                TaskItem old;
                bool seen=known.TryGetValue(h,out old) && old.ProcessId==pid && Matches(old,key);
                string title=text.ToString();
                bool named=String.Equals(title,pin.Name,StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(title,leaf,StringComparison.OrdinalIgnoreCase);
                if(wechat)named=ChatTitle(title);
                if(!seen && !named)return true;
                string cls=WindowClass(h);
                if(cls.EndsWith("TrayIconMessageWindowClass",StringComparison.Ordinal) ||
                    cls=="#32770" || cls=="ApplicationFrameWindow" ||
                    (DwmGetWindowAttribute(h,14,out cloaked,4)==0 && cloaked!=0))return true;
                if(wechat && (!named || !(cls=="WeChatMainWndForPC" ||
                    (cls.StartsWith("Qt",StringComparison.Ordinal) && cls.EndsWith("QWindowIcon",StringComparison.Ordinal)))))return true;
                int score=(seen?4:0)+(named?2:0)+(wechat && title=="微信"?1:0);
                if(score<=rank)return true;
                var item=new TaskItem{Handle=h,ProcessId=pid,Title=title};
                if(Identify(pid,item) && Matches(item,key)) {best=item;rank=score;}
                return true;
            },IntPtr.Zero);
            return best;
        }

        internal static IntPtr QtTray(TaskItem main)
        {
            string cls=WindowClass(main.Handle);
            if(!cls.StartsWith("Qt",StringComparison.Ordinal) || !cls.EndsWith("QWindowIcon",StringComparison.Ordinal))return IntPtr.Zero;
            string prefix=cls.Substring(0,cls.Length-"QWindowIcon".Length);
            IntPtr tray=IntPtr.Zero;
            EnumWindows(delegate(IntPtr h,IntPtr unused){
                uint pid;
                if(GetWindowThreadProcessId(h,out pid)==0 || pid!=main.ProcessId)return true;
                string type=WindowClass(h);
                if(type!=prefix+"WxTrayIconMessageWindowClass" && type!=prefix+"TrayIconMessageWindowClass")return true;
                var id=new TrayIcon{Size=Marshal.SizeOf(typeof(TrayIcon)),Window=h};
                RectI bounds;
                if(Shell_NotifyIconGetRect(ref id,out bounds)!=0)return true;
                tray=h;return false;
            },IntPtr.Zero);
            return tray;
        }

        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(uint processId);
        static bool ChatTitle(string title)
        {
            return title!=null && System.Text.RegularExpressions.Regex.IsMatch(title,
                @"^(?:微信|WeChat|Weixin)(?:\s*(?:\([0-9]{1,7}\+?\)|（[0-9]{1,7}\+?）|\[[0-9]{1,7}\+?\]))?$");
        }
        internal static int? ChatWindowCount(TaskItem main)
        {
            if(!Alive(main))return null;
            var text=new StringBuilder(80);
            if(GetWindowText(main.Handle,text,text.Capacity)==0 || !ChatTitle(text.ToString()))return null;
            return BadgeCount.Read(new TaskItem{Name=main.Name,Title=text.ToString()});
        }
        internal static bool Weixin(TaskItem item)
        {
            return item!=null && (string.Equals(item.Name,"Weixin",StringComparison.OrdinalIgnoreCase) ||
                string.Equals(item.Name,"WeChat",StringComparison.OrdinalIgnoreCase)) &&
                ChatTitle(item.Title);
        }

        internal static async Task<bool> Restore(TaskItem main)
        {
            if(!Alive(main))return false;
            var tray=QtTray(main);
            bool wx=Weixin(main) && tray!=IntPtr.Zero && WindowClass(tray).EndsWith("WxTrayIconMessageWindowClass",StringComparison.Ordinal);
            uint pid;
            if(tray!=IntPtr.Zero && GetWindowThreadProcessId(tray,out pid)!=0 && pid==main.ProcessId) {
                // Weixin 4 registers its own Qt tray callback. One selection asks
                // the app to unhide its UI. A second message would toggle it back.
                AllowSetForegroundWindow(pid);
                if(!PostMessage(tray,wx?0x8385u:0x8065u,IntPtr.Zero,new IntPtr(wx?0x400:0x203)))return false;
            } else if(Weixin(main) && WindowClass(main.Handle).StartsWith("Qt",StringComparison.Ordinal)) {
                // Do not reveal a non-interactive Qt frame behind the application's back.
                return false;
            } else if(!ShowWindowAsync(main.Handle,IsIconic(main.Handle)?9:5))return false;
            for(int i=0;i<54 && Alive(main);i++) {
                if(IsWindowVisible(main.Handle) && !IsIconic(main.Handle)) {
                    if(Foreground()!=main.Handle)SetForegroundWindow(main.Handle);
                    return true;
                }
                await Task.Delay(16);
            }
            return false;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32.SafeHandles;

namespace LumaDock
{
    internal static class AppQuit
    {
        const uint QueryAndWait = 0x1000 | 0x100000, Terminate = 1;
        delegate bool Visitor(IntPtr window, IntPtr data);
        [DllImport("kernel32")] static extern uint GetCurrentProcessId();
        [DllImport("kernel32")] static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32")] static extern uint WaitForSingleObject(SafeProcessHandle process, uint timeout);
        [DllImport("kernel32")] static extern bool ProcessIdToSessionId(uint pid, out uint session);
        [DllImport("kernel32")] static extern bool IsProcessCritical(SafeProcessHandle process, out bool critical);
        [DllImport("kernel32")] static extern bool GetProcessInformation(SafeProcessHandle process, int kind, out uint level, int length);
        [DllImport("kernel32", CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(SafeProcessHandle process, int flags, StringBuilder path, ref int length);
        [DllImport("kernel32")] static extern bool TerminateProcess(SafeProcessHandle process, uint code);
        [DllImport("advapi32")] static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);
        [DllImport("advapi32")] static extern bool GetTokenInformation(SafeAccessTokenHandle token, int kind, out int value, int length, out int size);
        [DllImport("user32")] static extern bool EnumWindows(Visitor visit, IntPtr data);
        [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32")] static extern bool IsWindowEnabled(IntPtr h);
        [DllImport("user32")] static extern IntPtr GetWindow(IntPtr h, int command);
        [DllImport("user32")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder name, int length);

        static readonly HashSet<uint> pending = new HashSet<uint>();
        // Steam can keep its main process alive without a top-level window.
        // Use its own client commands only for the registered, running copy.
        internal static bool Steam(Pin pin)
        {
            var key=Pin.Key(pin.Path);
            if(!key.EndsWith(@"\steam.exe",StringComparison.OrdinalIgnoreCase))return false;
            try {
                var installed=Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamExe",null) as string;
                if(String.IsNullOrEmpty(installed) || !string.Equals(Path.GetFullPath(installed),key,StringComparison.OrdinalIgnoreCase))return false;
                return Tasks.Background(new[]{pin},new List<TaskItem>()).Contains(key);
            } catch(Exception) {return false;}
        }

        internal static void SteamCommand(Pin pin,bool quit)
        {
            if(!Steam(pin))return;
            try {
                var info=new System.Diagnostics.ProcessStartInfo(Pin.Key(pin.Path),quit?"-shutdown":"steam://open/main")
                    {UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(Pin.Key(pin.Path))};
                using(var request=System.Diagnostics.Process.Start(info)) { }
            } catch(Exception) { MessageBox.Show(Ui.T("无法向 Steam 提交请求，请从客户端操作。","無法向 Steam 傳送要求，請從用戶端操作。","Couldn’t reach Steam. Try again in the Steam client."),"LumaDock"); }
        }
        static readonly HashSet<string> reserved = new HashSet<string>(
            ("explorer applicationframehost runtimebroker startmenuexperiencehost shellexperiencehost shellhost " +
             "searchhost textinputhost lockapp taskmgr systemsettings lumadock windowsterminal openconsole conhost " +
             "cmd powershell powershell_ise pwsh dotnet java javaw python pythonw node electron msedgewebview2 " +
             "systemsettingsadminflows taskhost backgroundtaskhost windowspackagemanagerserver vshost wsl wt " +
             "rundll32 dllhost wscript cscript mmc svchost msiexec mshta regedit regsvr32 taskhostw " +
             "securityhealthsystray securityhealthhost msmpeng mssense smartscreen avp qhsafetray qqpctray " +
             "360tray 360safe 360sd 360safebox huorong hipsmain hipstray hipstray64").Split(' '),
            StringComparer.OrdinalIgnoreCase);
        static readonly string[] protectedPaths = {
            @"\MicrosoftWindows.Client.", @"\Microsoft.Windows.", "Windows Defender", "Windows Security",
            "SecHealthUI", "Antivirus", "Internet Security", "Endpoint Security", "Kaspersky", "ESET Security",
            "Bitdefender", "McAfee", "Norton", "Symantec", "Malwarebytes", "CrowdStrike", "Sophos",
            "Huorong", "360Safe", "QQPCMgr", "火绒", "安全卫士"
        };

        static bool ApplicationPath(string path)
        {
            if (String.IsNullOrEmpty(path) || path.Length < 7 || path[1] != ':' || path[2] != '\\' ||
                !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\", StringComparison.OrdinalIgnoreCase) ||
                reserved.Contains(Path.GetFileNameWithoutExtension(path))) return false;
            foreach (string component in protectedPaths)
                if (path.IndexOf(component, StringComparison.OrdinalIgnoreCase) >= 0) return false;
            return true;
        }

        static bool MainWindow(TaskItem item)
        {
            if (item == null || item.ProcessId == 0 || item.ProcessId == GetCurrentProcessId() ||
                !Tasks.Alive(item) || !IsWindowEnabled(item.Handle) || GetWindow(item.Handle, 4) != IntPtr.Zero ||
                (GetWindowLong(item.Handle, -16) & 0x40000000) != 0 || (GetWindowLong(item.Handle, -20) & 0x08000080) != 0) return false;
            var name = new StringBuilder(256);
            if (GetClassName(item.Handle, name, name.Capacity) == 0) return false;
            switch (name.ToString()) {
                case "#32770": case "Progman": case "WorkerW": case "Shell_TrayWnd": case "Shell_SecondaryTrayWnd":
                case "ConsoleWindowClass": case "ApplicationFrameWindow": return false;
            }
            return !name.ToString().EndsWith("TrayIconMessageWindowClass", StringComparison.Ordinal);
        }

        static bool Running(SafeProcessHandle process)
        {
            return !process.IsInvalid && WaitForSingleObject(process, 0) == 258; // WAIT_TIMEOUT
        }

        static bool Verified(TaskItem item, SafeProcessHandle process)
        {
            uint own, session, protection;
            bool critical;
            if (!Running(process) || !MainWindow(item) || !ApplicationPath(item.Path) ||
                !ProcessIdToSessionId(GetCurrentProcessId(), out own) || !ProcessIdToSessionId(item.ProcessId, out session) || own != session ||
                !IsProcessCritical(process, out critical) || critical ||
                !GetProcessInformation(process, 7, out protection, 4) || protection != 0xfffffffe) return false;
            var path = new StringBuilder(2048);
            int length = path.Capacity;
            if (!QueryFullProcessImageName(process, 0, path, ref length) ||
                !String.Equals(item.Path, path.ToString(), StringComparison.OrdinalIgnoreCase)) return false;
            SafeAccessTokenHandle token;
            if (!OpenProcessToken(process, 8, out token)) return false;
            using (token) {
                int elevated, size;
                if (!GetTokenInformation(token, 20, out elevated, 4, out size) || elevated != 0) return false;
                using (var me = WindowsIdentity.GetCurrent())
                using (var other = new WindowsIdentity(token.DangerousGetHandle()))
                    return me.User != null && me.User.Equals(other.User);
            }
        }

        static List<TaskItem> Targets(Pin pin, List<TaskItem> visible, TaskItem hidden)
        {
            if (pin == null || String.IsNullOrWhiteSpace(pin.Name) || String.IsNullOrEmpty(pin.Path) || pin.Path[0] == '@') return null;
            bool shown = visible != null && visible.Count != 0;
            var items = shown ? new List<TaskItem>(visible) : new List<TaskItem> {hidden};
            string key = Pin.Key(pin.Path);
            foreach (var item in items) {
                if (!MainWindow(item) || pending.Contains(item.ProcessId) || !Tasks.Matches(item, key) ||
                    IsWindowVisible(item.Handle) != shown) return null;
                using (var process = OpenProcess(QueryAndWait, false, item.ProcessId))
                    if (!Verified(item, process)) return null;
            }
            return items;
        }

        public static bool Available(Pin pin, List<TaskItem> visible, TaskItem hidden)
        {
            try { return (pin!=null && Steam(pin)) || Targets(pin, visible, hidden) != null; }
            catch (Exception) { return false; }
        }

        // Include owned prompts, untitled windows and other virtual desktops.
        // A pending save prompt must never lead to an offer to force quit.
        static bool Background(TaskItem item)
        {
            return MainWindow(item) && !IsWindowVisible(item.Handle) && EnumWindows(delegate(IntPtr h, IntPtr data) {
                uint pid;
                return GetWindowThreadProcessId(h, out pid) == 0 || pid != item.ProcessId || !IsWindowVisible(h);
            }, IntPtr.Zero);
        }

        static bool Confirm(string name, string path)
        {
            var panel = new StackPanel { Width=326 };
            var cancel = new Button { Content=Ui.T("取消","取消","Cancel"), Width=90, Height=32, IsCancel=true, IsDefault=true };
            var force = new Button { Content=Ui.T("强制退出","強制結束","Force Quit"), Width=104, Height=32, Margin=new Thickness(10,0,0,0),
                Background=Brushes.Firebrick, Foreground=Brushes.White };
            panel.Children.Add(new TextBlock { Text=Ui.F("强制退出“{0}”？","要強制結束「{0}」嗎？","Force quit {0}?",name), FontSize=17, FontWeight=FontWeights.SemiBold,
                TextWrapping=TextWrapping.Wrap });
            panel.Children.Add(new TextBlock { Text=Ui.F("{0} 仍在后台运行。强制退出可能导致未保存的内容丢失。","{0} 仍在背景執行。強制結束可能會遺失尚未儲存的內容。","{0} is still running. If you force quit, you may lose unsaved changes.",Path.GetFileName(path)),
                TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,10,0,20), FontSize=13, LineHeight=22 });
            panel.Children.Add(new StackPanel { Orientation=Orientation.Horizontal, HorizontalAlignment=HorizontalAlignment.Right,
                Children={cancel, force} });
            var dialog = new Window { Title=Ui.T("强制退出","強制結束","Force Quit"), WindowStyle=WindowStyle.None, ResizeMode=ResizeMode.NoResize,
                Background=Brushes.Transparent, AllowsTransparency=true, Topmost=true, ShowInTaskbar=false,
                WindowStartupLocation=WindowStartupLocation.CenterScreen, SizeToContent=SizeToContent.WidthAndHeight,
                FontFamily=Ui.Font, Foreground=Brushes.White, Content=Flyout.Wrap(panel,22) };
            force.Click += delegate { dialog.DialogResult=true; };
            dialog.Loaded += delegate { cancel.Focus(); };
            return dialog.ShowDialog() == true;
        }

        public static async void Request(Pin pin, List<TaskItem> visible, TaskItem hidden, Action<string,string> notify, Action refresh)
        {
            List<TaskItem> items = null;
            try {
                if(Steam(pin)) {SteamCommand(pin,true);return;}
                items = Targets(pin, visible, hidden);
                if (items == null) return;
                var main = items[0];
                foreach (var item in items) pending.Add(item.ProcessId);
                // Retain this exact process object across the delay and the modal dialog.
                // No name search, child enumeration or new-instance fallback.
                using (var original = OpenProcess(QueryAndWait, false, main.ProcessId)) {
                    if (!Verified(main, original)) return;
                    foreach (var item in items)
                        if (MainWindow(item)) Tasks.RequestClose(item);
                    for (int i=0; i<15 && Running(original); i++) await Task.Delay(100);
                    if (!Running(original) || items.Count != 1) return;
                    if (!Tasks.Alive(main)) {
                        notify(pin.Name, Ui.T("窗口已关闭，应用仍在运行。如需退出，请检查应用的托盘菜单。","視窗已關閉，應用程式仍在執行。請從系統匣選單結束。","Window closed. The app is still running. Quit it from its tray menu."));
                        return;
                    }
                    if (!Background(main)) return;
                    if (!String.Equals(Pin.Key(pin.Path), main.Path, StringComparison.OrdinalIgnoreCase) ||
                        !Verified(main, original)) {
                        notify(pin.Name, Ui.T("应用仍在后台运行，请从应用的托盘菜单退出。","應用程式仍在背景執行，請從系統匣選單結束。","The app is running in the background. Quit it from its tray menu."));
                        return;
                    }
                    if (!Confirm(pin.Name, main.Path) || !Running(original) || !Background(main)) return;
                    using (var target = OpenProcess(QueryAndWait | Terminate, false, main.ProcessId)) {
                        if (!Running(original)) return;
                        if (Verified(main, target) && Background(main) && TerminateProcess(target, 1))
                            for (int i=0; i<10 && Running(original); i++) await Task.Delay(100);
                        if (Running(original)) notify(pin.Name, Ui.T("未能退出应用，请从应用的托盘菜单退出。","無法結束應用程式，請從系統匣選單結束。","Couldn’t quit the app. Try its tray menu."));
                    }
                }
            }
            catch (Exception) { notify(Ui.T("退出应用","結束應用程式","Quit App"), Ui.T("无法确认应用状态，请从应用内退出。","無法確認應用程式狀態，請在程式內結束。","Couldn’t check the app’s status. Use its own Quit command.")); }
            finally {
                if (items != null) foreach (var item in items) pending.Remove(item.ProcessId);
                refresh();
            }
        }
    }
}

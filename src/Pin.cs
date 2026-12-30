using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace LumaDock
{
    internal sealed class Pin
    {
        public string Name, Path;
        public int StackMode=-1;
        public bool IsFolder {get{return StackMode>=0;}}
        public Pin(string name, string path) { Name = name; Path = path; }
        public const string Shell = @"shell:AppsFolder\";
        static readonly Dictionary<string,string> keys = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        // Shell keys belong to the installed catalogue. Ordinary executable
        // and shortcut paths can be transient and must age out separately.
        static readonly Queue<string> recentPaths = new Queue<string>();
        static readonly Dictionary<string,string> folders = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string,Pin> resolved = new Dictionary<string,Pin>(StringComparer.OrdinalIgnoreCase);
        static List<Pin> apps;
        static object folder;

        // Use IDispatch directly, without warming up a dynamic binder for every Shell member.
        static object Get(object item, string name, params object[] args)
        {
            return item.GetType().InvokeMember(name, BindingFlags.GetProperty | BindingFlags.InvokeMethod,
                null, item, args);
        }

        // Share the Shell namespace only while resolving a batch of pins.
        // The managed app list and IDs live on without retaining the COM folder.
        static object AppsMember(string member, params object[] args)
        {
            var app = Application.Current;
            bool ui = app != null && app.Dispatcher.CheckAccess() && !app.Dispatcher.HasShutdownStarted;
            if (ui && folder != null) return Get(folder, member, args);
            object current;
            object shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            try { current = Get(shell, "NameSpace", "shell:AppsFolder"); }
            finally { Marshal.ReleaseComObject(shell); }
            if (current == null) return null;
            try { return Get(current, member, args); }
            finally
            {
                if (ui && folder == null) {
                    folder = current;
                    app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate {
                        var old = folder;
                        folder = null;
                        Marshal.ReleaseComObject(old);
                    }));
                } else Marshal.ReleaseComObject(current);
            }
        }

        // Do not hand Shell objects to another apartment. Enumerate and
        // release them on one thread, publish only normalized managed data.
        sealed class Entry
        {
            internal Pin App;
            internal string Package,Key;
            internal Pin Publish()
            {
                if(!String.IsNullOrEmpty(Package))folders[App.Path.Substring(Shell.Length).Split('!')[0]]=Package;
                keys[App.Path]=Key;
                resolved[App.Path]=App;
                return App;
            }
        }
        static Entry Read(object item)
        {
            if (item == null) return null;
            try
            {
                string name = (string)Get(item, "Name"), id = (string)Get(item, "Path");
                if (String.IsNullOrWhiteSpace(name) || String.IsNullOrWhiteSpace(id) ||
                    name.Contains("卸载") || name.Contains("解除安裝") || name.IndexOf("uninstall", StringComparison.OrdinalIgnoreCase) >= 0) return null;
                string path = Shell + id;
                string root=id.Contains("!")?Get(item,"ExtendedProperty","System.AppUserModel.PackageInstallPath") as string:null;
                string target = id == "Microsoft.Windows.Explorer" ? Environment.ExpandEnvironmentVariables(@"%windir%\explorer.exe")
                    : Get(item, "ExtendedProperty", "System.Link.TargetParsingPath") as string;
                string key = !String.IsNullOrEmpty(target) && target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                    && System.IO.Path.IsPathRooted(target) && !target.StartsWith(@"\\") ? target : id;
                return new Entry{App=new Pin(name,path),Key=key.ToLowerInvariant(),Package=root};
            }
            catch (Exception) { return null; }
            finally { Marshal.ReleaseComObject(item); }
        }

        static Pin Lookup(string id)
        {
            Pin pin;
            if (String.IsNullOrEmpty(id)) return null;
            if (resolved.TryGetValue(Shell + id, out pin)) return pin;
            try {
                var entry=Read(AppsMember("ParseName",id));
                return entry==null?null:entry.Publish();
            }
            catch (Exception) { return null; }
        }

        public static string PackageFolder(string appId)
        {
            string root, family = appId.Split('!')[0];
            if (!folders.TryGetValue(family, out root)) Lookup(appId);
            if (!folders.TryGetValue(family, out root)) folders[family] = root = PackageIcon.InstallPath(family);
            return root;
        }

        static List<Entry> CollectApps()
        {
            var list=new List<Entry>();
            object items = null;
            try {
                items = AppsMember("Items");
                foreach (object item in (System.Collections.IEnumerable)items) {
                    var pin = Read(item);
                    if (pin != null) list.Add(pin);
                }
            } catch (Exception) { }
            finally { if (items != null) Marshal.ReleaseComObject(items); }
            return list;
        }
        static Task<List<Entry>> pending;
        internal static bool CatalogReady {get{return apps!=null;}}
        public static List<Pin> Apps()
        {
            return apps??(apps=CollectApps().Select(e=>e.Publish()).ToList());
        }
        internal static async Task<List<Pin>> LoadApps()
        {
            if(apps!=null)return apps;
            var batch=pending??(pending=Task.Run((Func<List<Entry>>)CollectApps));
            try{
                var entries=await batch;
                if(apps!=null)return apps;
                var list=entries.Select(e=>e.Publish()).ToList();
                if(list.Count!=0)apps=list;
                return list;
            }finally{if(pending==batch)pending=null;}
        }

        // Optional Windows shell resolver. Never launch or pin its candidate without
        // checking the executable or application ID against the actual task.
        [ComImport, Guid("660B90C8-73A9-4B58-8CAE-355B7F55341B")] class Resolver { }
        [ComImport, Guid("DE25675A-72DE-44B4-9373-05170450C140"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IResolver
        {
            void ForShortcut(); void ForShortcutObject();
            [PreserveSig] int ForWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.LPWStr)] out string id, IntPtr a, IntPtr b, IntPtr c);
            void ForProcess(); void ShortcutForProcess(); void ShortcutForId();
            [PreserveSig] int ForPath([MarshalAs(UnmanagedType.LPWStr)] string path, IntPtr item, [MarshalAs(UnmanagedType.LPWStr)] out string id);
        }

        public static Pin Running(TaskItem task)
        {
            string path = Key(task.Path), id = (task.AppId ?? "").ToLowerInvariant();
            Predicate<Pin> match = p => p != null && (Key(p.Path) == path || (id != "" && Key(p.Path) == id));
            if (apps != null) return apps.Find(match);
            var pin = Lookup(task.AppId);
            if (match(pin)) return pin;
            if (path == Environment.ExpandEnvironmentVariables(@"%windir%\explorer.exe").ToLowerInvariant())
                return Lookup("Microsoft.Windows.Explorer");
            IResolver resolver = null;
            try
            {
                resolver = (IResolver)new Resolver();
                string candidate;
                if (task.Handle != IntPtr.Zero && resolver.ForWindow(task.Handle, out candidate, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero) >= 0)
                {
                    pin = Lookup(candidate);
                    if (match(pin)) return pin;
                }
                if (!String.IsNullOrEmpty(path) && resolver.ForPath(path, IntPtr.Zero, out candidate) >= 0)
                {
                    pin = Lookup(candidate);
                    if (match(pin)) return pin;
                }
            }
            catch (COMException) { }
            catch (InvalidCastException) { }
            finally { if (resolver != null) Marshal.ReleaseComObject(resolver); }
            return null;
        }

        public static string Key(string path)
        {
            if (String.IsNullOrEmpty(path)) return "";
            string result;
            if (keys.TryGetValue(path, out result)) return result;
            result = path;
            if (path.StartsWith(Shell, StringComparison.OrdinalIgnoreCase)) {
                result = path.Substring(Shell.Length);
                var pin = Lookup(result);
                if (pin != null) return keys[pin.Path];
                return result.ToLowerInvariant();
            }
            else if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(path)) {
                object wsh = null, link = null;
                try {
                    wsh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                    link = Get(wsh, "CreateShortcut", path);
                    string target = (string)Get(link, "TargetPath");
                    if (!String.IsNullOrWhiteSpace(target) && String.IsNullOrEmpty((string)Get(link, "Arguments"))) result = target;
                } catch (Exception) { }
                finally {
                    if (link != null) Marshal.ReleaseComObject(link);
                    if (wsh != null) Marshal.ReleaseComObject(wsh);
                }
            }
            result=result.ToLowerInvariant();
            if(recentPaths.Count>=256)keys.Remove(recentPaths.Dequeue());
            recentPaths.Enqueue(path);
            keys[path]=result;
            return result;
        }

        public static List<Pin> Defaults()
        {
            var choices = new [] {
                "微信|Weixin|WeChat", "Google Chrome|Microsoft Edge|Firefox", "QQ|Telegram|LocalSend",
                "ChatGPT|Codex", "Claude", "Blender|画图|小畫家|Paint", "Adobe Photoshop|WPS Office|Word",
                "剪映专业版|截图工具|剪取工具|Snipping Tool", "终端|終端機|Terminal|Windows PowerShell", "设置|設定|Settings",
                "记事本|記事本|Notepad", "计算器|小算盤|Calculator", "Excel", "Microsoft Store", "照片|相片|Photos"
            };
            var result = new List<Pin> { new Pin(Ui.T("文件资源管理器","檔案總管","File Explorer"), Environment.ExpandEnvironmentVariables(@"%windir%\explorer.exe")) };
            foreach (string group in choices) {
                var match = group.Split('|').Select(name => Apps().FirstOrDefault(app => !app.Path.Contains("://") &&
                    String.Equals(app.Name, name, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(x => x != null);
                if (match != null) result.Add(match);
                if (result.Count >= 10) break;
            }
            if (result.Count == 1) {
                result.Add(new Pin(Ui.T("记事本","記事本","Notepad"), Environment.ExpandEnvironmentVariables(@"%windir%\system32\notepad.exe")));
                result.Add(new Pin(Ui.T("计算器","小算盤","Calculator"), Environment.ExpandEnvironmentVariables(@"%windir%\system32\calc.exe")));
            }
            return result;
        }

        public static void Open(Pin pin)
        {
            try {
                if (pin.Path.StartsWith(Shell,StringComparison.OrdinalIgnoreCase)) {
                    object item=AppsMember("ParseName",pin.Path.Substring(Shell.Length));
                    if(item!=null) {
                        try {
                            item.GetType().InvokeMember("InvokeVerb",BindingFlags.InvokeMethod|BindingFlags.OptionalParamBinding,null,item,new object[]{Type.Missing});
                            return;
                        } finally {Marshal.ReleaseComObject(item);}
                    }
                }
                Process.Start(new ProcessStartInfo(pin.Path) { UseShellExecute = true });
            } catch (Exception ex) {
                MessageBox.Show(Ui.F("无法打开“{0}”。\n","無法開啟「{0}」。\n","Couldn’t open {0}.\n",pin.Name) + ex.Message, "LumaDock", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
    }

    internal sealed class Layout
    {
        public List<Pin> Pins = new List<Pin>();
        public int Size = 48, Mode = 0;
        public bool AutoHideTaskbar=true, ShowMenu=true, TopAlerts=true;
        public bool ChatPreviews;
        internal static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LumaDock");
        static readonly string FileName = Path.Combine(Folder, "layout.txt");
        // Keep the two-column pin format so previous releases can still read all pins.
        internal void GroupFolders()
        {
            if(!Pins.Any(p=>p.IsFolder))return;
            var folders=Pins.FindAll(p=>p.IsFolder);
            Pins.RemoveAll(p=>p.IsFolder);
            Pins.AddRange(folders);
        }
        public void Load()
        {
            Pins.Clear();
            try {
                var lines = File.ReadAllLines(FileName);
                var heading = lines[0].Split('\t');
                int size = int.Parse(heading[0]), mode = int.Parse(heading[1]);
                if (size >= 32 && size <= 64) Size = size;
                if (mode >= 0 && mode <= 2) Mode = mode;
                AutoHideTaskbar=heading.Length<3 || heading[2]!="0";
                ShowMenu=heading.Length<4 || heading[3]!="0";
                TopAlerts=heading.Length<5 || heading[4]!="0";
                ChatPreviews=heading.Length>=6 && heading[5]=="1";
                string views=heading.Length>6?heading[6]:"";
                int row=0;
                foreach (var line in lines.Skip(1)) {
                    var values = line.Split('\t');
                    char view=row<views.Length?views[row]:'?';
                    row++;
                    if (values.Length == 2 && !String.IsNullOrWhiteSpace(values[1]) &&
                        !values[1].StartsWith(@"\\") && (values[1].StartsWith(Pin.Shell) || Path.IsPathRooted(values[1]))) {
                        var pin=new Pin(values[0],values[1]);
                        if(!values[1].StartsWith(Pin.Shell)) {
                            if(view>='0' && view<='2')pin.StackMode=view-'0';
                            else if(view!='-' && Directory.Exists(pin.Path))pin.StackMode=1;
                        }
                        Pins.Add(pin);
                    }
                }
                GroupFolders();
            } catch (Exception) { Pins = Pin.Defaults(); }
        }
        public void Save()
        {
            try {
                Directory.CreateDirectory(Folder);
                GroupFolders();
                var views=new string(Pins.Select(p=>p.IsFolder?(char)('0'+p.StackMode):'-').ToArray());
                var lines = new List<string> { String.Join("\t", Size, Mode, AutoHideTaskbar?1:0, ShowMenu?1:0, TopAlerts?1:0,ChatPreviews?1:0,views) };
                lines.AddRange(Pins.Select(p => p.Name.Replace('\t',' ') + "\t" + p.Path));
                File.WriteAllLines(FileName + ".tmp", lines);
                if (File.Exists(FileName)) File.Replace(FileName + ".tmp", FileName, null);
                else File.Move(FileName + ".tmp", FileName);
            } catch (Exception e) {
                MessageBox.Show(Ui.T("本次布局无法保存。\n","無法儲存此版面配置。\n","Couldn’t save your layout.\n") + e.Message, "LumaDock");
            }
        }
    }
}

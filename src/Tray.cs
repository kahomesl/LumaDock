using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace LumaDock
{
    internal static partial class Tasks
    {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr FindWindowEx(IntPtr parent,IntPtr previous,string cls,string title);

        internal sealed class TrayEntry
        {
            public string Name,Path;
            public ImageSource Icon;
            public IntPtr Window;
            public uint Pid,Id;
            public Guid Guid;
            public bool Pinned;

            internal bool Active()
            {
                uint actual;
                if(Window!=IntPtr.Zero && (GetWindowThreadProcessId(Window,out actual)==0 || actual!=Pid))return false;
                var identity=new TrayIcon{Size=Marshal.SizeOf(typeof(TrayIcon)),Window=Window,Id=Id,Guid=Guid};
                RectI r;
                return Shell_NotifyIconGetRect(ref identity,out r)==0 && r.Right>r.Left && r.Bottom>r.Top;
            }

            // Only use known callbacks on verified, live tray windows. There is
            // no universal notification message for third-party tray programs.
            public bool Invoke(bool right)
            {
                if(Window==IntPtr.Zero || String.IsNullOrEmpty(Path) || !Active())return false;
                string cls=WindowClass(Window);
                if(cls=="FlClashTray" && Path.EndsWith(@"\FlClash.exe",StringComparison.OrdinalIgnoreCase)) {
                    AllowSetForegroundWindow(Pid);
                    return PostMessage(Window,right?0x8002u:0x8001u,IntPtr.Zero,right?IntPtr.Zero:new IntPtr(0x202));
                }
                if(Id==0 && cls.StartsWith("Qt",StringComparison.Ordinal) &&
                    cls.EndsWith("TrayIconMessageWindowClass",StringComparison.Ordinal)) {
                    bool wx=cls.EndsWith("WxTrayIconMessageWindowClass",StringComparison.Ordinal);
                    if(wx && !(Path.EndsWith(@"\Weixin.exe",StringComparison.OrdinalIgnoreCase) ||
                        Path.EndsWith(@"\WeChat.exe",StringComparison.OrdinalIgnoreCase)))return false;
                    AllowSetForegroundWindow(Pid);
                    return PostMessage(Window,wx?0x8385u:0x8065u,IntPtr.Zero,new IntPtr(right?0x7B:wx?0x400:0x203));
                }
                return false;
            }
        }

        // The registry contains historical icons too. Ask Explorer to verify
        // each GUID or window/ID pair before decoding its local PNG snapshot.
        internal static List<TrayEntry> TrayItems()
        {
            var result=new List<TrayEntry>();
            // A protected tray owner can supply a display icon even if its
            // executable path is inaccessible. Only resolve paths for real icons.
            var owners=new Dictionary<uint,string>();
            var snap=CreateToolhelp32Snapshot(2,0);
            if(snap!=new IntPtr(-1)) {
                try {
                    var e=new Entry{Size=(uint)Marshal.SizeOf(typeof(Entry))};
                    if(Process32First(snap,ref e))do {
                        owners[e.Pid]=Path.GetFileNameWithoutExtension(e.File);
                    } while(Process32Next(snap,ref e));
                } finally {CloseHandle(snap);}
            }
            var windows=new Dictionary<string,List<IntPtr>>(StringComparer.OrdinalIgnoreCase);
            Visitor collect=delegate(IntPtr w,IntPtr unused) {
                uint pid;
                if(GetWindowThreadProcessId(w,out pid)==0 || pid==OwnPid)return true;
                string owner;
                if(!owners.TryGetValue(pid,out owner) || String.IsNullOrEmpty(owner))return true;
                List<IntPtr> list;
                if(!windows.TryGetValue(owner,out list))windows[owner]=list=new List<IntPtr>();
                list.Add(w);
                return true;
            };
            EnumWindows(collect,IntPtr.Zero);
            var last=IntPtr.Zero;
            for(int i=0;i<8192;i++) {
                var w=FindWindowEx(new IntPtr(-3),last,null,null);
                if(w==IntPtr.Zero || w==last)break;
                collect(w,IntPtr.Zero);last=w;
            }

            var found=new HashSet<string>();
            using(var root=Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings")) {
                if(root==null)return result;
                foreach(string key in root.GetSubKeyNames()) {
                    try {
                        using(var item=root.OpenSubKey(key)) {
                            if(item==null)continue;
                            string exe=item.GetValue("ExecutablePath","",RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                            string name=Path.GetFileNameWithoutExtension(exe);
                            if(String.IsNullOrWhiteSpace(name))continue;
                            Guid guid;
                            Guid.TryParse(item.GetValue("IconGuid") as string,out guid);
                            object uid=item.GetValue("UID");
                            List<IntPtr> candidates;
                            if(guid!=Guid.Empty)candidates=new List<IntPtr>{IntPtr.Zero};
                            else if(!(uid is int) || !windows.TryGetValue(name,out candidates))continue;
                            foreach(var w in candidates) {
                                var entry=new TrayEntry{Name=name,Guid=guid,Window=w,Id=guid==Guid.Empty?unchecked((uint)(int)uid):0};
                                if(w!=IntPtr.Zero) {
                                    string owner;
                                    if(GetWindowThreadProcessId(w,out entry.Pid)==0 || !owners.TryGetValue(entry.Pid,out owner)
                                        || !String.Equals(owner,name,StringComparison.OrdinalIgnoreCase))continue;
                                }
                                if(!entry.Active() || !found.Add(guid!=Guid.Empty?guid.ToString():w.ToString()+"/"+entry.Id))continue;
                                var app=new TaskItem();
                                if(w!=IntPtr.Zero && Identify(entry.Pid,app))entry.Path=app.Path;
                                entry.Pinned=Object.Equals(item.GetValue("IsPromoted"),1);
                                if(name.Equals("Weixin",StringComparison.OrdinalIgnoreCase) || name.Equals("WeChat",StringComparison.OrdinalIgnoreCase))entry.Name="微信";
                                if(name.Equals("explorer",StringComparison.OrdinalIgnoreCase))entry.Name=Ui.T("Windows 系统托盘","Windows 系統匣","Windows Tray");
                                result.Add(entry);
                                var bytes=item.GetValue("IconSnapshot") as byte[];
                                if(bytes==null || bytes.Length>1024*1024)continue;
                                using(var data=new MemoryStream(bytes,false)) {
                                    var bmp=new BitmapImage();
                                    bmp.BeginInit();bmp.StreamSource=data;bmp.CacheOption=BitmapCacheOption.OnLoad;
                                    bmp.DecodePixelWidth=40;bmp.EndInit();bmp.Freeze();entry.Icon=bmp;
                                }
                            }
                        }
                    } catch(Exception) { /* A single stale entry must not hide the remaining icons. */ }
                }
            }
            result.Sort((a,b)=>a.Pinned==b.Pinned?String.Compare(a.Name,b.Name,StringComparison.CurrentCultureIgnoreCase):b.Pinned.CompareTo(a.Pinned));
            return result;
        }
    }

    internal sealed class TrayPanel : StackPanel
    {
        readonly UniformGrid tiles=new UniformGrid{Columns=5,VerticalAlignment=VerticalAlignment.Top};
        readonly TextBlock title=new TextBlock{Text=Ui.T("后台程序","背景應用程式","Tray Apps"),FontSize=14,FontWeight=FontWeights.SemiBold};
        readonly TextBlock status=new TextBlock{Text=Ui.T("正在读取系统托盘…","正在讀取系統匣…","Loading tray icons…"),FontSize=12,Foreground=Icons.B("#DDE5F0FF"),TextTrimming=TextTrimming.CharacterEllipsis};
        readonly Action<Tasks.TrayEntry,bool> open;
        bool busy;
        string summary;

        public TrayPanel(Action<Tasks.TrayEntry,bool> open,Action native)
        {
            this.open=open;
            Width=280;Height=236;
            var header=new DockPanel{Height=32,Margin=new Thickness(5,0,3,6)};
            var refresh=new Border{Width=30,Height=28,CornerRadius=new CornerRadius(8),Cursor=Cursors.Hand,ToolTip=Ui.T("刷新托盘","重新整理系統匣","Refresh tray"),Background=Brushes.Transparent,
                Child=new TextBlock{Text="\uE72C",FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),FontSize=14,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
            refresh.MouseLeftButtonUp+=delegate{Read();};
            refresh.MouseEnter+=delegate{refresh.Background=Icons.B("#30FFFFFF");};
            refresh.MouseLeave+=delegate{refresh.Background=Brushes.Transparent;};
            DockPanel.SetDock(refresh,Dock.Right);header.Children.Add(refresh);
            title.VerticalAlignment=VerticalAlignment.Center;header.Children.Add(title);
            Children.Add(header);
            Children.Add(new Border{Background=Icons.B("#18FFFFFF"),CornerRadius=new CornerRadius(14),Padding=new Thickness(5,4,5,4),
                Child=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                    Height=150,Content=tiles}});
            var footer=new DockPanel{Height=28,Margin=new Thickness(5,12,5,0)};
            var link=new TextBlock{Text=Ui.T("原生托盘  ↗","原生系統匣  ↗","Windows Tray  ↗"),Foreground=Icons.B("#A6DFFF"),FontSize=12,VerticalAlignment=VerticalAlignment.Center,
                Cursor=Cursors.Hand,ToolTip=Ui.T("临时显示 Windows 任务栏，使用原生托盘菜单","暫時顯示 Windows 工作列以使用系統匣選單","Temporarily show the Windows taskbar to access tray menus")};
            link.MouseLeftButtonUp+=delegate{native();};
            DockPanel.SetDock(link,Dock.Right);footer.Children.Add(link);
            status.VerticalAlignment=VerticalAlignment.Center;status.Margin=new Thickness(0,0,8,0);footer.Children.Add(status);
            Children.Add(footer);
            Loaded+=delegate{Read();};
        }

        async void Read()
        {
            if(busy)return;
            busy=true;
            try {
                var items=await Task.Run(()=>Tasks.TrayItems());
                if(!IsLoaded)return;
                tiles.Children.Clear();
                summary=items.Count==0 ? Ui.T("未检测到图标","未偵測到圖示","No tray icons found") :
                    Ui.F("{0} 个托盘图标","{0} 個系統匣圖示",items.Count==1 ? "{0} tray icon" : "{0} tray icons",items.Count);
                status.Text=summary;
                foreach(var entry in items) {
                    string label=entry.Name=="微信" ? Ui.T("微信","微信","WeChat") : entry.Name;
                    var cell=new Border{Height=44,Margin=new Thickness(2,3,2,3),CornerRadius=new CornerRadius(10),Background=Brushes.Transparent,Cursor=Cursors.Hand,ToolTip=label};
                    if(entry.Icon!=null)cell.Child=new Image{Source=entry.Icon,Width=23,Height=23};
                    else cell.Child=new TextBlock{Text=label.Substring(0,1),FontSize=15,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
                    RenderOptions.SetBitmapScalingMode(cell,BitmapScalingMode.HighQuality);
                    cell.MouseEnter+=delegate{status.Text=label;cell.Background=Icons.B("#3BFFFFFF");};
                    cell.MouseLeave+=delegate{status.Text=summary;cell.Background=Brushes.Transparent;};
                    cell.MouseUp+=(s,e)=>{if(e.ChangedButton==MouseButton.Left || e.ChangedButton==MouseButton.Right){e.Handled=true;open(entry,e.ChangedButton==MouseButton.Right);}};
                    tiles.Children.Add(cell);
                }
            } catch(Exception){status.Text=Ui.T("请使用右侧原生托盘","請使用右側的原生系統匣","Use Windows Tray");}
            finally {busy=false;}
        }
    }
}


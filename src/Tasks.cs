using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace LumaDock
{
    internal sealed class TaskItem
    {
        public IntPtr Handle;
        public string Name, Path, Title, AppId;
        internal uint ProcessId;
    }

    internal static partial class Tasks
    {
        [StructLayout(LayoutKind.Sequential)] internal struct RectI { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public RectI Bounds, Work; public int Flags; }
        delegate bool Visitor(IntPtr window, IntPtr data);
        [DllImport("user32")] static extern bool EnumWindows(Visitor visit, IntPtr data);
        [DllImport("user32")] static extern bool EnumChildWindows(IntPtr hwnd, Visitor visit, IntPtr data);
        [DllImport("user32")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32")] static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32")] static extern IntPtr GetWindow(IntPtr hwnd, int cmd);
        [DllImport("user32")] static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder text, int length);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int length);
        [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32")] static extern bool ShowWindowAsync(IntPtr hwnd, int command);
        [DllImport("user32")] static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32")] static extern bool GetWindowRect(IntPtr hwnd, out RectI bounds);
        [DllImport("user32")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);
        [DllImport("user32")] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
        [DllImport("kernel32")] static extern uint GetCurrentProcessId();
        [DllImport("kernel32")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int size);
        [DllImport("kernel32", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern int GetApplicationUserModelId(IntPtr process, ref int length, StringBuilder name);

        static readonly uint OwnPid = GetCurrentProcessId();
        internal static IntPtr Foreground() { return GetForegroundWindow(); }
        internal static bool Maximized(TaskItem item) { return Alive(item) && IsZoomed(item.Handle); }
        internal static void Resize(TaskItem item)
        {
            if(!Alive(item)) return;
            ShowWindowAsync(item.Handle,IsZoomed(item.Handle)?9:3);
            SetForegroundWindow(item.Handle);
        }
        internal static void Minimize(TaskItem item) { if(Alive(item))ShowWindowAsync(item.Handle,6); }
        static bool IsDesktop(IntPtr hwnd)
        {
            var text = new StringBuilder(128);
            GetClassName(hwnd, text, text.Capacity);
            string kind = text.ToString();
            return kind == "Progman" || kind == "WorkerW" || kind == "Shell_TrayWnd" || kind == "Shell_SecondaryTrayWnd";
        }

        // Query the owner directly. On .NET Framework Process.ProcessName
        // can materialize a system-wide process snapshot for a single PID.
        internal static bool IsProcessImage(int pid, string fileName)
        {
            var item = new TaskItem();
            return pid > 0 && Identify((uint)pid, item, false) &&
                String.Equals(Path.GetFileName(item.Path), fileName, StringComparison.OrdinalIgnoreCase);
        }

        static bool Identify(uint pid, TaskItem item, bool includeDetails = true)
        {
            IntPtr process = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (process == IntPtr.Zero) return false;
            try
            {
                int length = includeDetails ? 2048 : 512;
                var text = new StringBuilder(length);
                if (!QueryFullProcessImageName(process, 0, text, ref length)) return false;
                item.Path = text.ToString();
                if (!includeDetails) return true;
                item.Name = Path.GetFileNameWithoutExtension(item.Path);
                length = text.Capacity;
                item.AppId = GetApplicationUserModelId(process, ref length, text.Clear()) == 0 ? text.ToString() : "";
                return true;
            }
            finally { CloseHandle(process); }
        }

        static readonly Dictionary<IntPtr,TaskItem> known = new Dictionary<IntPtr,TaskItem>();
        public static List<TaskItem> ListWindows()
        {
            var result = new List<TaskItem>();
            foreach(var handle in new List<IntPtr>(known.Keys))
                if (!Alive(known[handle])) known.Remove(handle);
            var title = new StringBuilder(1024);
            EnumWindows(delegate(IntPtr hwnd, IntPtr unused)
            {
                uint pid;
                int cloaked;
                if (!IsWindowVisible(hwnd) || GetWindowThreadProcessId(hwnd, out pid) == 0 || pid == OwnPid) return true;
                int ex = GetWindowLong(hwnd, -20);
                if ((ex & 0x40000) == 0 && ((ex & 0x08000080) != 0 || GetWindow(hwnd, 4) != IntPtr.Zero)) return true;
                if (GetWindowText(hwnd, title, title.Capacity) <= 0 || IsDesktop(hwnd)) return true;
                if (DwmGetWindowAttribute(hwnd, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                TaskItem item;
                if (known.TryGetValue(hwnd,out item) && item.ProcessId==pid) {
                    item.Title=title.ToString();
                    result.Add(item);
                    return true;
                }
                if (WindowClass(hwnd).EndsWith("TrayIconMessageWindowClass",StringComparison.Ordinal)) return true;
                item = new TaskItem { Handle = hwnd, ProcessId = pid, Title = title.ToString() };
                if (!Identify(pid, item)) return true;
                switch (item.Name.ToLowerInvariant())
                {
                    case "shellexperiencehost": case "startmenuexperiencehost": case "searchhost":
                    case "textinputhost": case "lockapp": case "shellhost": return true;
                    case "applicationframehost":
                        // A packaged application's frame and its content can belong to different processes.
                        EnumChildWindows(hwnd, delegate(IntPtr child, IntPtr data)
                        {
                            uint childPid;
                            return GetWindowThreadProcessId(child, out childPid) == 0 || childPid == pid || !Identify(childPid, item);
                        }, IntPtr.Zero);
                        break;
                }
                if (!String.Equals(item.Name,"ApplicationFrameHost",StringComparison.OrdinalIgnoreCase))
                    known[hwnd]=item;
                result.Add(item);
                return true;
            }, IntPtr.Zero);
            return result;
        }

        internal static bool Alive(TaskItem item)
        {
            uint pid;
            return item != null && GetWindowThreadProcessId(item.Handle, out pid) != 0 && pid == item.ProcessId;
        }

        public static void Activate(TaskItem item, bool minimizeIfActive)
        {
            if (!Alive(item)) return;
            if (minimizeIfActive && GetForegroundWindow() == item.Handle && !IsIconic(item.Handle))
                ShowWindowAsync(item.Handle, 6);
            else
            {
                if (IsIconic(item.Handle)) ShowWindowAsync(item.Handle, 9);
                SetForegroundWindow(item.Handle);
            }
        }

        internal static void RequestClose(TaskItem item)
        {
            if (Alive(item)) PostMessage(item.Handle, 0x10, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE, let the app prompt to save.
        }

        static bool OnPrimary(IntPtr hwnd, out MonitorInfo info)
        {
            uint pid;
            info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            return hwnd != IntPtr.Zero && GetWindowThreadProcessId(hwnd, out pid) != 0 && pid != OwnPid &&
                   IsWindowVisible(hwnd) && !IsIconic(hwnd) && GetMonitorInfo(MonitorFromWindow(hwnd, 0), ref info) &&
                   (info.Flags & 1) != 0 && !IsDesktop(hwnd);
        }

        public static bool IsMaximized()
        {
            IntPtr hwnd = GetForegroundWindow();
            MonitorInfo info;
            return IsZoomed(hwnd) && OnPrimary(hwnd, out info);
        }

        [DllImport("shell32.dll")] internal static extern int SHQueryUserNotificationState(out int state);
        [DllImport("user32")] static extern bool GetClientRect(IntPtr window,out RectI client);
        [DllImport("user32")] static extern int MapWindowPoints(IntPtr from,IntPtr to,ref RectI points,uint count);
        internal static bool CoversScreen(RectI r,RectI screen)
        {
            // Some borderless games leave a one-pixel strip at the taskbar edge.
            return r.Left<=screen.Left+1 && r.Top<=screen.Top+1 &&
                   r.Right>=screen.Right-1 && r.Bottom>=screen.Bottom-1;
        }
        public static bool IsFullscreen()
        {
            IntPtr hwnd=GetForegroundWindow();
            MonitorInfo info;
            if(!OnPrimary(hwnd,out info))return false;
            RectI rect;
            if(GetWindowRect(hwnd,out rect) && CoversScreen(rect,info.Bounds)){
                // A maximized frame can overhang the display. Measure the content
                // inside it so a visible title bar does not count as a game.
                if((GetWindowLong(hwnd,-16)&0x00C00000)==0)return true;
                if(GetClientRect(hwnd,out rect)){
                    MapWindowPoints(hwnd,IntPtr.Zero,ref rect,2);
                    if(CoversScreen(rect,info.Bounds))return true;
                }
            }
            // Exclusive Direct3D can render at a different resolution from its HWND.
            int state;
            return SHQueryUserNotificationState(out state)==0 && state==3;
        }
    }

    internal sealed class PreviewWindow : Window
    {
        [StructLayout(LayoutKind.Sequential)] struct Dimensions { public int Width, Height; }
        [StructLayout(LayoutKind.Sequential)] struct Thumbnail
        {
            public int Flags;
            public Tasks.RectI Destination, Source;
            public byte Opacity;
            public int Visible, ClientOnly;
        }
        [DllImport("dwmapi")] static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr source, out IntPtr thumb);
        [DllImport("dwmapi")] static extern int DwmUnregisterThumbnail(IntPtr thumb);
        [DllImport("dwmapi")] static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out Dimensions size);
        [DllImport("dwmapi")] static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref Thumbnail props);
        [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
        [DllImport("dwmapi")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd,ref Tasks.RectI margins);
        [DllImport("user32")] static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32")] static extern int SetWindowLong(IntPtr hwnd, int index, int value);

        readonly List<IntPtr> live = new List<IntPtr>();
        readonly StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4) };
        readonly List<TaskItem> items;
        readonly int capacity;
        readonly double cardWidth;
        int first;
        IntPtr handle;

        public PreviewWindow(List<TaskItem> items, double centerX, double bottomY)
        {
            this.items = items;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = ShowActivated = false;
            Topmost = UseLayoutRounding = true;
            FontFamily = Ui.Font;
            Foreground = Brushes.White;
            // A non-layered top-level destination lets DWM compose previews without a screen capture.
            Background = new LinearGradientBrush(Color.FromRgb(37, 54, 83), Color.FromRgb(16, 26, 47), 75);
            double room = Display.Width - 32;
            bool paged = items.Count * 202 + 8 > room;
            capacity = Math.Max(1, Math.Min(items.Count, (int)((room - (paged ? 64 : 8)) / 202)));
            cardWidth = Math.Min(234, Math.Floor((room - (paged ? 64 : 8)) / capacity));
            Width = capacity * cardWidth + (paged ? 64 : 8);
            Height = Math.Floor(cardWidth * 0.565) + 47;
            Left = Math.Max(12, Math.Min(centerX - Width / 2, Display.Width - 12 - Width));
            Top = Math.Max(8, bottomY - Height);
            Content = row;
            SourceInitialized += delegate
            {
                handle = new WindowInteropHelper(this).Handle;
                SetWindowLong(handle, -20, GetWindowLong(handle, -20) | 0x08000080); // NOACTIVATE | TOOLWINDOW
                int round = 2;
                DwmSetWindowAttribute(handle, 33, ref round, 4);
                // Live DWM thumbnails need an ordinary non-layered destination.
                // Use the native transient-window material on this frame only.
                int acrylic=3,dark=1;
                var margins=new Tasks.RectI{Left=-1,Top=-1,Right=-1,Bottom=-1};
                if(!SystemParameters.HighContrast && DwmSetWindowAttribute(handle,38,ref acrylic,4)==0 &&
                    DwmExtendFrameIntoClientArea(handle,ref margins)==0) {
                    DwmSetWindowAttribute(handle,20,ref dark,4);
                    HwndSource.FromHwnd(handle).CompositionTarget.BackgroundColor=Colors.Transparent;
                    Background=Glass.FrostedCard;
                }
            };
            Loaded += delegate { RenderPage(0); };
            Closed += delegate { Release(); };
            if (paged) MouseWheel += delegate(object sender, MouseWheelEventArgs e) { RenderPage(e.Delta < 0 ? 1 : -1); };
        }

        void Release()
        {
            foreach (IntPtr thumb in live) DwmUnregisterThumbnail(thumb);
            live.Clear();
        }

        void RenderPage(int step)
        {
            Release();
            row.Children.Clear();
            first = Math.Max(0, Math.Min(first + step * capacity, items.Count - capacity));
            if (items.Count > capacity) row.Children.Add(Arrow(-1, first > 0));
            var targets = new List<Border>();
            for (int i = first; i < Math.Min(first + capacity, items.Count); i++) targets.Add(Card(items[i]));
            if (items.Count > capacity) row.Children.Add(Arrow(1, first + capacity < items.Count));
            UpdateLayout();
            for (int i = 0; i < targets.Count; i++) Attach(items[first + i], targets[i]);
        }

        Border Arrow(int step, bool enabled)
        {
            var arrow = new Border { Width = 28, Background = Brushes.Transparent, Cursor = enabled ? Cursors.Hand : Cursors.Arrow,
                Opacity = enabled ? 1 : 0.25, Child = Label(step < 0 ? "‹" : "›", 23) };
            if (enabled) arrow.MouseLeftButtonUp += delegate { RenderPage(step); };
            return arrow;
        }

        static TextBlock Label(string text, double size)
        {
            return new TextBlock { Text = text, FontSize = size, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        }

        Border Card(TaskItem item)
        {
            var content = new DockPanel();
            var card = new Border { Width = cardWidth, Padding = new Thickness(7, 0, 7, 7), Child = content,
                CornerRadius = new CornerRadius(8), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            card.MouseEnter += delegate { card.Background = new SolidColorBrush(Color.FromArgb(42, 136, 188, 255)); };
            card.MouseLeave += delegate { card.Background = Brushes.Transparent; };
            card.MouseLeftButtonUp += delegate { Close(); Tasks.Activate(item, false); };
            var header = new DockPanel { Height = 32 };
            DockPanel.SetDock(header, Dock.Top);
            content.Children.Add(header);
            var muted = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255));
            var close = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10),
                Background = muted, Child = Label("×", 15) };
            close.MouseEnter += delegate { close.Background = new SolidColorBrush(Color.FromRgb(221, 73, 76)); };
            close.MouseLeave += delegate { close.Background = muted; };
            close.MouseLeftButtonDown += delegate { close.CaptureMouse(); };
            close.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (!close.IsMouseCaptured) return;
                close.ReleaseMouseCapture();
                if (!close.IsMouseOver) return;
                Close();
                Tasks.RequestClose(item);
            };
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close);
            var title = Label(item.Title, 12);
            title.HorizontalAlignment = HorizontalAlignment.Left;
            title.Margin = new Thickness(2, 0, 6, 0);
            header.Children.Add(title);
            var target = new Border { Background = new SolidColorBrush(Color.FromArgb(62, 0, 0, 0)),
                CornerRadius = new CornerRadius(5), Child = Label(item.Name, 13) };
            content.Children.Add(target);
            row.Children.Add(card);
            return target;
        }

        void Attach(TaskItem item, Border target)
        {
            IntPtr thumb;
            Dimensions source;
            if (DwmRegisterThumbnail(handle, item.Handle, out thumb) != 0) return;
            live.Add(thumb);
            if (DwmQueryThumbnailSourceSize(thumb, out source) != 0 || source.Width <= 0 || source.Height <= 0) return;
            Point origin = target.TranslatePoint(new Point(), this);
            var host = HwndSource.FromHwnd(handle);
            if (host == null || host.CompositionTarget == null) return;
            Matrix dpi = host.CompositionTarget.TransformToDevice;
            double scale = Math.Min(target.ActualWidth / source.Width, target.ActualHeight / source.Height);
            double w = source.Width * scale, h = source.Height * scale;
            double x = origin.X + (target.ActualWidth - w) / 2, y = origin.Y + (target.ActualHeight - h) / 2;
            var props = new Thumbnail { Flags = 0xD, Opacity = 255, Visible = 1,
                Destination = new Tasks.RectI { Left = (int)Math.Round(x * dpi.M11), Top = (int)Math.Round(y * dpi.M22),
                    Right = (int)Math.Round((x + w) * dpi.M11), Bottom = (int)Math.Round((y + h) * dpi.M22) } };
            if (DwmUpdateThumbnailProperties(thumb, ref props) == 0) target.Child.Visibility = Visibility.Hidden;
        }
    }
}

using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace LumaDock
{
    // Registration belongs to the HWND, not its visibility. Full-screen Hide/Show
    // leaves the reservation in place so maximized windows do not jump.
    internal sealed class TopReservation : IDisposable
    {
        const int ABM_NEW = 0, ABM_REMOVE = 1, ABM_QUERYPOS = 2, ABM_SETPOS = 3;
        const int ABE_TOP = 1, ABE_BOTTOM = 3, ABN_STATECHANGE = 0, ABN_POSCHANGED = 1, Callback = 0x8000 + 0x391;
        const int WM_DESTROY = 2, WM_DISPLAYCHANGE = 0x7E, WM_DPICHANGED = 0x2E0;
        [StructLayout(LayoutKind.Sequential)]
        struct Bounds { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct AppBarData
        {
            public int Size;
            public IntPtr Window;
            public int Message, Edge;
            public Bounds Rect;
            public IntPtr Param;
        }
        [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(int command, ref AppBarData data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);

        readonly Window bar;
        readonly HwndSource source;
        readonly int taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        readonly DispatcherTimer pending = new DispatcherTimer();
        AppBarData data;
        Bounds requested, reserved;
        double heightDip;
        bool registered, restart, updating, disposed, displayPending;

        public TopReservation(Window bar) : this(bar, ABE_TOP, 32) { }
        public TopReservation(Window dock, double bottomHeight) : this(dock, ABE_BOTTOM, bottomHeight) { }

        TopReservation(Window bar, int edge, double height)
        {
            this.bar = bar;
            heightDip = height;
            data = new AppBarData { Size = Marshal.SizeOf(typeof(AppBarData)),
                Window = new WindowInteropHelper(bar).Handle, Message = Callback, Edge = edge };
            source = HwndSource.FromHwnd(data.Window);
            source.AddHook(Hook);
            bar.Closed += Closed;
            pending.Tick += Update;
            Update(null, EventArgs.Empty);
        }

        internal void SetBottomHeight(double bottomHeight)
        {
            if (disposed || data.Edge != ABE_BOTTOM || heightDip == bottomHeight) return;
            heightDip = bottomHeight;
            Schedule(40);
        }

        void Schedule(int delay)
        {
            pending.Interval = TimeSpan.FromMilliseconds(delay);
            pending.Start();
        }
        internal void Reapply()
        {
            if(disposed)return;
            requested=new Bounds();
            Update(null,EventArgs.Empty);
        }

        internal void AlignTop()
        {
            if(disposed || !registered || data.Edge!=ABE_TOP || !bar.IsVisible ||
               bar.WindowState!=WindowState.Normal || pending.IsEnabled)return;
            // ABM_SETPOS has already returned physical coordinates. The Dock's
            // native window includes extra hover space and uses its own bounds.
            Display.Align(data.Window,reserved.Left,reserved.Top,
                reserved.Right-reserved.Left,reserved.Bottom-reserved.Top);
        }

        IntPtr Hook(IntPtr hwnd, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            if (message == WM_DESTROY) Dispose();
            else if (message == taskbarCreated && message != 0) { restart = true; Schedule(100); }
            else if (message == WM_DISPLAYCHANGE || message == WM_DPICHANGED) {
                // The main window reads the monitor once, then reapplies both
                // bars. Don't submit old geometry while Windows is resizing.
                requested=new Bounds();
                displayPending=true;
                Schedule(300);
            }
            else if (data.Edge==ABE_TOP && !updating && !displayPending && ((message==0x18 && w!=IntPtr.Zero) ||
                     (message==5 && w==IntPtr.Zero))) Schedule(65);
            else if (message == Callback && !updating && !displayPending && (w.ToInt64() == ABN_POSCHANGED ||
                    w.ToInt64() == ABN_STATECHANGE)) Schedule(40);
            return IntPtr.Zero;
        }

        void Update(object sender, EventArgs e)
        {
            pending.Stop();
            if (disposed || updating) return;
            displayPending=false;
            updating = true;
            try
            {
                if (restart) { restart = false; Remove(); }
                if (!registered) registered = SHAppBarMessage(ABM_NEW, ref data) != IntPtr.Zero;
                double scale = Display.Scale;
                bool bottom = data.Edge == ABE_BOTTOM;
                int height = (int)Math.Ceiling(heightDip * scale);
                int end = bottom ? Display.PixelHeight : height;
                data.Rect = new Bounds { Top = end - height, Right = Display.PixelWidth, Bottom = end };
                bool ok = registered && SHAppBarMessage(ABM_QUERYPOS, ref data) != IntPtr.Zero;
                // Keep the dock's top anchored to the monitor. The shell's adjusted
                // bottom already excludes any remaining native taskbar strip.
                if (bottom) data.Rect.Top = Math.Min(data.Rect.Bottom, end - height);
                else data.Rect.Bottom = data.Rect.Top + height;
                // SETPOS can post another ABN_POSCHANGED after this method returns.
                if (ok && !requested.Equals(data.Rect))
                {
                    var proposal = data.Rect;
                    ok = SHAppBarMessage(ABM_SETPOS, ref data) != IntPtr.Zero;
                    if (ok) { requested = proposal; reserved = data.Rect; }
                }
                if (!ok) { Schedule(1200); return; }
                if (bottom) return; // Dock includes extra transparent space for magnification.
                bar.Left = reserved.Left / scale;
                bar.Top = reserved.Top / scale;
                bar.Width = (reserved.Right - reserved.Left) / scale;
                bar.Height = (reserved.Bottom - reserved.Top) / scale;
                AlignTop();
            }
            finally { updating = false; }
        }

        void Remove()
        {
            if (registered) SHAppBarMessage(ABM_REMOVE, ref data);
            registered = false;
            requested = reserved = new Bounds();
        }

        void Closed(object sender, EventArgs e) { Dispose(); }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            pending.Stop();
            pending.Tick -= Update;
            bar.Closed -= Closed;
            if (!source.IsDisposed) source.RemoveHook(Hook);
            Remove();
        }
    }
}

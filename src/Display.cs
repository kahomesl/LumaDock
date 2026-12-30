using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace LumaDock
{
    // The shell's AppBar API uses physical pixels. All WPF layout uses DIPs.
    internal static class Display
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Monitor { public int Size; public Tasks.RectI Screen, Work; public int Flags; }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(long origin,int flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor,ref Monitor info);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor,int type,out uint x,out uint y);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Tasks.RectI rect);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int cx,int cy,uint flags);
        public static double Width,Height,Scale=1;
        internal static int PixelWidth { get {return Pixels(Width);} }
        internal static int PixelHeight { get {return Pixels(Height);} }
        internal static int Pixels(double dips) {return (int)Math.Round(dips*Scale);}
        public static Rect WorkArea;
        static Display(){Read();}

        // WPF can retain the requested DIP values after Windows changes the HWND.
        // Check the actual pixels. Don't activate, show or reorder either window.
        internal static void Align(IntPtr hwnd,int x,int y,int width,int height,int rounding=0)
        {
            Tasks.RectI r;
            if(hwnd==IntPtr.Zero || width<=0 || height<=0 || !GetWindowRect(hwnd,out r))return;
            if(Math.Abs(r.Left-x)<=rounding && Math.Abs(r.Top-y)<=rounding &&
               Math.Abs(r.Right-r.Left-width)<=rounding && Math.Abs(r.Bottom-r.Top-height)<=rounding)return;
            SetWindowPos(hwnd,IntPtr.Zero,x,y,width,height,0x214);
        }

        internal static bool Read()
        {
            var monitor=MonitorFromPoint(0,1);
            var info=new Monitor{Size=Marshal.SizeOf(typeof(Monitor))};
            if(!GetMonitorInfo(monitor,ref info)) {
                if(Width>0)return false;
                Width=SystemParameters.PrimaryScreenWidth;
                Height=SystemParameters.PrimaryScreenHeight;
                WorkArea=SystemParameters.WorkArea;
                return true;
            }
            uint x,y;
            double scale=GetDpiForMonitor(monitor,0,out x,out y)==0 && x>0 ? x/96.0 : 1.0;
            double w=(info.Screen.Right-info.Screen.Left)/scale,h=(info.Screen.Bottom-info.Screen.Top)/scale;
            if(w<1 || h<1)return false;
            var area=info.Work;
            bool changed=Width!=w || Height!=h || Scale!=scale;
            Scale=scale;Width=w;Height=h;
            WorkArea=area.Right>area.Left && area.Bottom>area.Top ?
                new Rect(area.Left/scale,area.Top/scale,(area.Right-area.Left)/scale,(area.Bottom-area.Top)/scale) : new Rect(0,0,w,h);
            return changed;
        }
    }

    internal sealed partial class DockWindow
    {
        readonly DispatcherTimer displayDelay=new DispatcherTimer(DispatcherPriority.Loaded);
        int displayPass;
        IntPtr dockHwnd;
        void WatchDisplay()
        {
            dockHwnd=new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(dockHwnd).AddHook(DisplayMessage);
            WatchReminders();
            displayDelay.Tick+=CheckDisplay;
        }
        void QueueDisplay(int pass,int delay)
        {
            if(closed)return;
            displayDelay.Stop();
            displayPass=pass;
            displayDelay.Interval=TimeSpan.FromMilliseconds(delay);
            displayDelay.Start();
        }
        void CheckDisplay(object sender,EventArgs args)
        {
            displayDelay.Stop();
            if(closed || !IsLoaded)return;
            int pass=displayPass;
            if(Display.Read() || pass==0){Relayout();return;}
            // Explorer may move desktop tool windows after WPF has finished
            // scaling. Recheck actual pixels without registering appbars again.
            AlignDock();
            if(menuBar!=null)menuBar.AlignAfterChange();
            if(board!=null)board.Tick(true);
            RefreshWidgets();
            if(pass==1 && !displayDelay.IsEnabled)QueueDisplay(2,520);
        }
        IntPtr DisplayMessage(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled)
        {
            if(msg==shellMessage && msg!=0 && w.ToInt64()==0x8006)AppFlash(l); // HSHELL_FLASH
            else if(msg==explorerReady && msg!=0)WatchReminders();
            // Coalesce monitor, DPI and scaling changes; WPF completes its own DPI
            // transaction before we move or measure the surfaces again.
            if(msg==0x7E || msg==0x2E0 || (msg==0x1A && w.ToInt64()==0x9F) ||
               (msg==0x218 && (w.ToInt64()==7 || w.ToInt64()==18))) {
                QueueDisplay(0,75);
            } else if(msg==0x1A && w.ToInt64()==0x2F && !displayDelay.IsEnabled)
                QueueDisplay(2,85); // SPI_SETWORKAREA can follow our own ABM_SETPOS.
            return IntPtr.Zero;
        }
        void AlignDock()
        {
            if(!IsVisible || WindowState!=WindowState.Normal || (displayDelay.IsEnabled && displayPass==0))return;
            var area=Display.WorkArea;
            int w=Display.Pixels(strip.Width),h=Display.Pixels(strip.Height);
            int x=Display.Pixels(area.Left+(area.Width-strip.Width)*.5);
            Display.Align(dockHwnd,x,Display.Pixels(BottomEdge())-h,w,h,1);
        }
        void Relayout()
        {
            if(closed || !IsLoaded)return;
            if(strip.Down!=null)CancelDrag();
            strip.External=false;strip.Insertion=-1;strip.Bounce=null;
            Dismiss();DismissAlert();
            if(menuBar!=null)menuBar.Relayout();
            Position();
            if(bottomSpace!=null)bottomSpace.Reapply();
            // Both reservations have now negotiated their new physical bounds.
            // Use the resulting work area for the shelf, including a same-DPI return.
            if(Display.Read()){QueueDisplay(0,75);return;}
            AlignDock();
            if(board!=null)board.Tick(true);
            RefreshWidgets();
            if(!displayDelay.IsEnabled || displayPass!=0)QueueDisplay(1,175);
        }
    }
}

using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace LumaDock
{
    // OLE owns the drag loop. A small separate window can follow the pointer
    // across flyouts and Explorer without becoming the target of the drop.
    internal sealed class StackDrag : IDisposable
    {
        readonly Preview preview;
        StackDrag(ImageSource image,double size){preview=new Preview(image,size);}
        internal static StackDrag Begin(ImageSource image,double size)
        {
            if(image==null || !(size>0 && size<=256))return null;
            StackDrag drag=null;
            try {
                drag=new StackDrag(image,size);
                drag.preview.Show();
                drag.Follow();
                return drag;
            }catch(Exception){
                if(drag!=null)drag.Dispose();
                return null;
            }
        }
        internal void Follow(){preview.Follow();}
        public void Dispose(){preview.Dismiss();}

        internal static DragDropEffects Run(FrameworkElement origin,ImageSource image,DataObject data,DragDropEffects allowed)
        {
            using(var drag=Begin(image,44)) {
                if(drag==null)return DragDrop.DoDragDrop(origin,data,allowed);
                GiveFeedbackEventHandler feedback=delegate{drag.Follow();};
                QueryContinueDragEventHandler motion=delegate{drag.Follow();};
                // OLE can send very few feedback events when the allowed
                // operation doesn't change. Poll just for this drag session.
                var follow=new DispatcherTimer(DispatcherPriority.Input){Interval=TimeSpan.FromMilliseconds(16)};
                follow.Tick+=delegate{drag.Follow();};
                try{
                    origin.AddHandler(DragDrop.GiveFeedbackEvent,feedback,true);
                    origin.AddHandler(DragDrop.QueryContinueDragEvent,motion,true);
                    follow.Start();
                    return DragDrop.DoDragDrop(origin,data,allowed);
                }finally{
                    follow.Stop();
                    origin.RemoveHandler(DragDrop.GiveFeedbackEvent,feedback);
                    origin.RemoveHandler(DragDrop.QueryContinueDragEvent,motion);
                }
            }
        }

        [StructLayout(LayoutKind.Sequential)] struct XY { internal int X,Y; }
        [StructLayout(LayoutKind.Sequential)] struct Bounds { internal int Left,Top,Right,Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct Monitor { internal int Size;internal Bounds Screen,Work;internal int Flags; }
        [DllImport("user32.dll")]static extern bool GetCursorPos(out XY cursor);
        [DllImport("user32.dll")]static extern IntPtr MonitorFromPoint(XY cursor,int flags);
        [DllImport("user32.dll")]static extern bool GetMonitorInfo(IntPtr monitor,ref Monitor info);
        [DllImport("shcore.dll")]static extern int GetDpiForMonitor(IntPtr monitor,int type,out uint x,out uint y);
        [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr hwnd,int index);
        [DllImport("user32.dll")]static extern int SetWindowLong(IntPtr hwnd,int index,int value);
        [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);

        sealed class Preview : Window
        {
            readonly double side;
            IntPtr hwnd,monitor;
            Bounds screen;
            int size,gap;
            XY last;
            bool positioned,closed;

            internal Preview(ImageSource image,double iconSize)
            {
                WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
                AllowsTransparency=true;ShowActivated=false;ShowInTaskbar=false;
                Focusable=false;IsHitTestVisible=false;AllowDrop=false;
                Background=Brushes.Transparent;Topmost=true;
                side=iconSize+12;
                Width=Height=side;Opacity=0;
                Content=new Image{Source=image,Width=iconSize,Height=iconSize,Stretch=Stretch.Uniform,
                    Effect=new DropShadowEffect{BlurRadius=6,ShadowDepth=3,Direction=270,Opacity=.48}};
                SourceInitialized+=delegate{
                    Glass.ToolWindow(this,true);
                    hwnd=new WindowInteropHelper(this).Handle;
                    // WS_EX_TRANSPARENT on a layered window also passes hits to
                    // windows in other processes, unlike HTTRANSPARENT alone.
                    SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20)|0x20);
                    HwndSource.FromHwnd(hwnd).AddHook(HitTest);
                };
                Closed+=delegate{closed=true;hwnd=IntPtr.Zero;};
            }
            static IntPtr HitTest(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled)
            {
                if(msg!=0x84)return IntPtr.Zero;
                handled=true;return new IntPtr(-1);
            }
            internal void Follow()
            {
                XY point;
                if(hwnd==IntPtr.Zero || !GetCursorPos(out point) ||
                   (positioned && point.X==last.X && point.Y==last.Y))return;
                var next=MonitorFromPoint(point,2);
                if(monitor!=next || !positioned) {
                    var info=new Monitor{Size=Marshal.SizeOf(typeof(Monitor))};
                    if(!GetMonitorInfo(next,ref info))return;
                    uint dpi,y;
                    if(GetDpiForMonitor(next,0,out dpi,out y)!=0 || dpi==0)dpi=96;
                    size=(int)Math.Round(side*dpi/96.0);
                    gap=(int)Math.Ceiling(9*dpi/96.0);
                    screen=info.Screen;monitor=next;
                }
                int left=point.X+gap,top=point.Y+gap;
                if(left+size>screen.Right)left=point.X-gap-size;
                if(top+size>screen.Bottom)top=point.Y-gap-size;
                // Coordinates are physical pixels, including negative virtual origins.
                if(!SetWindowPos(hwnd,IntPtr.Zero,left,top,size,size,0x214))return;
                last=point;
                if(!positioned){positioned=true;Opacity=.94;}
            }
            internal void Dismiss()
            {
                if(!closed)Close();
            }
        }
    }
}

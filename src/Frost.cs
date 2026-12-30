using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace LumaDock
{
    // A desktop composition visual placed on the layered WPF window would
    // obscure its contents. The presenter behind it has no backing bitmap:
    // its only pixels come from the compositor's rounded, clipped sprite.
    internal sealed class Frost : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Options { public int Size, Thread, Apartment; }

        [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDesktop
        {
            [PreserveSig] int CreateDesktopWindowTarget(IntPtr hwnd, int topmost, out IntPtr result);
        }
        [DllImport("CoreMessaging.dll")] static extern int CreateDispatcherQueueController(Options options,out IntPtr controller);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int key,ref int value,int size);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr CreateWindowEx(int ex,string cls,string name,uint style,int x,int y,int w,int h,IntPtr owner,IntPtr menu,IntPtr module,IntPtr param);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Tasks.RectI rect);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h,int cmd);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int l,int t,int r,int b,int w,int h);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr h,IntPtr region,bool redraw);

        static IntPtr queue;
        static Compositor compositor;
        readonly FrameworkElement element;
        readonly Border card;
        readonly bool desktopLayer;
        readonly System.Windows.Media.Brush original, tint;
        HwndSource source;
        IntPtr host, layer;
        DesktopWindowTarget target;
        CompositionRoundedRectangleGeometry geometry;
        CompositionGeometricClip clip;
        CompositionBrush brush;
        SpriteVisual visual;
        bool scheduled,visible;
        Rect bounds=Rect.Empty,regionBounds=Rect.Empty;
        int regionDiameter;
        double radius,opacity=1;
        Rect anchor=Rect.Empty;
        double openX=1,openY=1,openAlpha=1;
        bool anchored;
        public bool Active {get{return visual!=null;}}

        internal Frost(FrameworkElement element,System.Windows.Media.Brush tint=null,bool desktopLayer=false)
        {
            this.element=element;
            this.tint=tint;
            this.desktopLayer=desktopLayer;
            card=element as Border;
            if(card!=null)original=card.Background;
            element.Loaded+=delegate{Connect();};
            element.Unloaded+=delegate{Dispose();};
            element.IsVisibleChanged+=delegate{
                if(!element.IsVisible)Hide();
                else if(element.IsLoaded)Connect();
            };
            element.SizeChanged+=delegate{Schedule();};
            if(element.IsLoaded)Connect();
        }

        void Connect()
        {
            if(source!=null) {Schedule();return;}
            if(!element.IsVisible || SystemParameters.HighContrast)return;
            try {
                source=PresentationSource.FromVisual(element) as HwndSource;
                if(source==null)return;
                host=source.Handle;
                // NOACTIVATE | NOREDIRECTIONBITMAP | TOOLWINDOW | TRANSPARENT | TOPMOST
                layer=CreateWindowEx(desktopLayer?0x082000A0:0x082000A8,"STATIC","",0x88000000,0,0,1,1,
                    IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
                if(layer==IntPtr.Zero){Dispose();return;}
                int on=1;
                Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(layer,17,ref on,4));
                if(compositor==null) {
                    if(Windows.System.DispatcherQueue.GetForCurrentThread()==null)
                        Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new Options{Size=12,Thread=2,Apartment=0},out queue));
                    compositor=new Compositor();
                }
                IntPtr ptr;
                var desktop=(IDesktop)(object)compositor;
                Marshal.ThrowExceptionForHR(desktop.CreateDesktopWindowTarget(layer,0,out ptr));
                try {target=(DesktopWindowTarget)Marshal.GetObjectForIUnknown(ptr);}
                finally {Marshal.Release(ptr);}
                brush=compositor.CreateHostBackdropBrush();
                geometry=compositor.CreateRoundedRectangleGeometry();
                clip=compositor.CreateGeometricClip(geometry);
                visual=compositor.CreateSpriteVisual();
                visual.Clip=clip;
                visual.Brush=brush;
                target.Root=visual;
                source.AddHook(Message);
                if(card!=null)card.Background=tint;
                else element.InvalidateVisual();
                Sync();
            } catch(Exception) {Dispose();}
        }

        void Hide()
        {
            if(visible && layer!=IntPtr.Zero)ShowWindow(layer,0);
            visible=false;
        }
        IntPtr Message(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled)
        {
            if(msg==2)Dispose();
            else if(msg==0x18 && w==IntPtr.Zero)Hide();
            else if(msg==0x7E || msg==0x2E0){
                regionBounds=bounds=Rect.Empty;
                Schedule();
            } else if(msg==0x47 || msg==0x18)Schedule();
            return IntPtr.Zero;
        }
        void Schedule()
        {
            if(!Active || scheduled)return;
            scheduled=true;
            element.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate{scheduled=false;Sync();}));
        }
        void Sync()
        {
            if(!Active)return;
            if(!element.IsVisible || !IsWindowVisible(host) || IsIconic(host)) {Hide();return;}
            Tasks.RectI r;
            if(!GetWindowRect(host,out r) || r.Right<=r.Left || r.Bottom<=r.Top ||
                (card!=null && (card.ActualWidth<=0 || card.ActualHeight<=0))) {Hide();return;}
            try {
                if(anchored){
                    // The island fills a fixed HWND. Only the compositor sprite
                    // follows the top-centred reveal, never the native region.
                    anchor=new Rect(0,0,r.Right-r.Left,r.Bottom-r.Top);
                    SetRegion(anchor,card.CornerRadius.TopLeft*anchor.Width/card.ActualWidth);
                    Reveal(openX,openY,openAlpha);
                } else if(card!=null) {
                    var p=card.PointToScreen(new Point());
                    var q=card.PointToScreen(new Point(card.ActualWidth,card.ActualHeight));
                    var rect=new Rect(p.X-r.Left,p.Y-r.Top,q.X-p.X,q.Y-p.Y);
                    double rad=card.CornerRadius.TopLeft*rect.Width/card.ActualWidth;
                    SetRegion(rect,rad);
                    Apply(rect,rad,1);
                } else {
                    bounds=Rect.Empty;
                    element.InvalidateVisual();
                }
                if(!SetWindowPos(layer,host,r.Left,r.Top,r.Right-r.Left,r.Bottom-r.Top,0x250))
                    Dispose();
                else visible=true;
            } catch(Exception){Dispose();}
        }

        internal void Reveal(double x,double y,double alpha)
        {
            anchored=true;openX=x;openY=y;openAlpha=alpha;
            if(!Active || anchor.IsEmpty || card.ActualWidth<=0)return;
            double w=anchor.Width*x,h=anchor.Height*y;
            try {Apply(new Rect((anchor.Width-w)*.5,0,w,h),card.CornerRadius.TopLeft*anchor.Width/card.ActualWidth*Math.Min(x,y),alpha);}
            catch(Exception){Dispose();}
        }

        // Dock zoom only updates compositor geometry. The native window stays put.
        public void Fit(Rect box,double corner,double amount,bool moving)
        {
            if(!Active || source==null || source.IsDisposed)return;
            try {
                if(source.CompositionTarget==null)return;
                double scale=source.CompositionTarget.TransformToDevice.M11;
                box.Scale(scale,scale);
                if(moving) {
                    // A stable band leaves headroom for the zoom wave without
                    // invalidating the native region on every animation frame.
                    var strip=(Strip)element;
                    double height=strip.PlateHeight*scale;
                    SetRegion(new Rect(0,box.Bottom-height,strip.Width*scale,height),0);
                } else SetRegion(box,corner*scale);
                Apply(box,corner*scale,amount);
            }
            catch(Exception){Dispose();}
        }
        // WS_EX_TRANSPARENT alone does not exclude this HWND from another
        // thread's hit tests. Keep the empty part outside its window region.
        void SetRegion(Rect box,double corner)
        {
            int d=(int)Math.Round(corner*2);
            if(box.IsEmpty || (box==regionBounds && regionDiameter==d))return;
            var region=CreateRoundRectRgn((int)Math.Floor(box.Left),(int)Math.Floor(box.Top),
                (int)Math.Ceiling(box.Right)+1,(int)Math.Ceiling(box.Bottom)+1,d,d);
            if(region==IntPtr.Zero)return;
            if(SetWindowRgn(layer,region,false)==0)DeleteObject(region);
            else {regionBounds=box;regionDiameter=d;}
        }
        void Apply(Rect box,double corner,double amount)
        {
            if(box==bounds && radius==corner && opacity==amount)return;
            bool shape=box!=bounds || corner!=radius;
            bool alpha=amount!=opacity;
            bool wasHidden=opacity<.015;
            bounds=box;radius=corner;opacity=amount;
            box.Inflate(-.85,-.85);
            if(box.IsEmpty || amount<.015) {visual.IsVisible=false;opacity=0;return;}
            var size=new Vector2((float)box.Width,(float)box.Height);
            float rad=(float)Math.Max(0,Math.Min(corner-.85,Math.Min(box.Width,box.Height)*.5));
            if(shape || wasHidden) {
                geometry.Size=size;
                geometry.CornerRadius=new Vector2(rad,rad);
                visual.Offset=new Vector3((float)box.Left,(float)box.Top,0);
                visual.Size=size;
            }
            if(alpha)visual.Opacity=(float)amount;
            if(wasHidden)visual.IsVisible=true;
        }

        public void Dispose()
        {
            if(source==null)return;
            if(!source.IsDisposed)source.RemoveHook(Message);
            source=null;
            Hide();
            if(layer!=IntPtr.Zero) {DestroyWindow(layer);layer=IntPtr.Zero;}
            foreach(var obj in new IDisposable[]{target,visual,clip,geometry,brush})
                if(obj!=null)try{obj.Dispose();}catch(COMException){}
            target=null;visual=null;geometry=null;clip=null;brush=null;
            anchor=regionBounds=bounds=Rect.Empty;opacity=1;
            if(card!=null)card.Background=original;
            else element.InvalidateVisual();
        }
    }
}

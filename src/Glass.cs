using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace LumaDock
{
    internal class LiquidBorder : Border
    {
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            Glass.InnerEdge(dc,new Rect(RenderSize),CornerRadius.TopLeft);
        }
    }

    // Keep text and animated controls out of an offscreen shadow bitmap.
    internal sealed class GlassCard : LiquidBorder
    {
        protected override void OnRender(DrawingContext dc)
        {
            Glass.Shadow(dc,new Rect(RenderSize),CornerRadius.TopLeft,1.65);
            base.OnRender(dc);
        }
    }

    internal static class Glass
    {
        static readonly Brush[] Shades = {Icons.B("#08030B19"),Icons.B("#0B030B19"),Icons.B("#11030B19"),Icons.B("#14030B19")};
        public static void Shadow(DrawingContext dc,Rect box,double radius,double amount)
        {
            for(int i=0;i<Shades.Length;i++) {
                double spread=(Shades.Length-i)*amount;
                var area=box; area.Inflate(spread,spread); area.Offset(0,amount*2);
                dc.DrawRoundedRectangle(Shades[i],null,area,radius+spread,radius+spread);
            }
        }

        // Opposing highlights on the outside and inside of the rounded edge.
        // These use the same geometry as Frost, without another backdrop layer.
        public static readonly Brush LiquidRim=Polish(new Point(.02,0),new Point(.95,1),
            "#D9FFFFFF","#73EFF9FF","#39DDE8FF","#ACFBFCFF");
        public static readonly Brush Rim=LiquidRim;
        static readonly Pen ReturnLight=new Pen(Polish(new Point(0,0),new Point(0,1),
            "#51FAFEFF","#08E3EEFF","#05090F1D","#2FD4EEFF"),.95);
        static Glass(){ReturnLight.Freeze();}
        internal static void InnerEdge(DrawingContext dc,Rect bounds,double radius)
        {
            if(bounds.Height<12 || bounds.Width<12 || radius<2)return;
            bounds.Inflate(-1.45,-1.45);
            dc.DrawRoundedRectangle(null,ReturnLight,bounds,radius-1.45,radius-1.45);
        }

        // The stronger tints keep the UI legible if the compositor is unavailable.
        public static readonly Brush Pane=Polish(new Point(.05,0),new Point(.7,1),
            "#E4506480","#E5364863","#E4212F49","#EA19243A");
        public static readonly Brush DockTint=Lens("#C3616E80","#BF28303D","#BF111721","#BD404C5F");
        public static readonly Brush TopTint=Lens("#D055606E","#D5222834","#D41C222D","#CA404C5D");
        public static readonly Brush IslandTint=Lens("#E24C5260","#E5171923","#E3090C13","#E12F3441");
        public static readonly Brush Pill=Lens("#D2515161","#E61E1E29","#E307080D","#DC383944");
        public static readonly Brush FrostedIsland=Lens("#92748296","#98202732","#A3090D16","#9C40475B");
        public static readonly Brush FrostedDock=Lens("#80ABC3D9","#5A34404E","#6B111926","#6C76899F");
        public static readonly Brush FrostedCard=Lens("#988194AE","#9D283547","#A3111C2B","#97506078");
        public static readonly Brush FrostedTop=Lens("#8B8796A8","#941B2532","#96121923","#8D445469");

        // Restrict the reflected sky and floor to narrow bands. The centre
        // stays clear enough to see the live desktop through the dark tint.
        static Brush Lens(string sky,string upper,string lower,string floor)
        {
            return Polish(new Point(0,0),new Point(0,1),sky,upper,lower,floor,.09,.91);
        }
        static Brush Polish(Point start,Point end,string a,string b,string c,string d,double mid=.23,double endMid=.79)
        {
            var brush=new LinearGradientBrush { StartPoint=start,EndPoint=end };
            brush.GradientStops.Add(new GradientStop(Icons.ColorOf(a),0));
            brush.GradientStops.Add(new GradientStop(Icons.ColorOf(b),mid));
            brush.GradientStops.Add(new GradientStop(Icons.ColorOf(c),endMid));
            brush.GradientStops.Add(new GradientStop(Icons.ColorOf(d),1));
            brush.Freeze();return brush;
        }
        [StructLayout(LayoutKind.Sequential)] struct XY { public int X,Y; }
        [DllImport("user32.dll")] static extern bool GetCursorPos(out XY p);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd,int index,int value);

        public static Point Cursor(Window w)
        {
            // MouseLeave can run after WPF has detached the visual on shutdown.
            if(!w.IsVisible || PresentationSource.FromVisual(w)==null)return new Point(-1,-1);
            XY p;
            return GetCursorPos(out p) ? w.PointFromScreen(new Point(p.X,p.Y)) : new Point(-1,-1);
        }
        public static void ToolWindow(Window w,bool noActivate)
        {
            var hwnd=new WindowInteropHelper(w).Handle;
            SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20) | 0x80 | (noActivate ? 0x08000000 : 0));
            if(noActivate) HwndSource.FromHwnd(hwnd).AddHook(KeepFocus);
        }
        static IntPtr KeepFocus(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled)
        {
            if(msg!=0x21) return IntPtr.Zero;
            handled=true;
            return new IntPtr(3); // WM_MOUSEACTIVATE: leave the foreground app active.
        }
    }
}

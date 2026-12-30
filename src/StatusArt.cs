using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace LumaDock
{
    // A common 24-unit grid keeps optical weight consistent at fractional DPI.
    internal static class StatusArt
    {
        static readonly Brush Ink=Icons.Gradient("#FFFFFF","#EDF5FF");
        static DrawingImage Draw(Action<DrawingContext> paint)
        {
            var group=new DrawingGroup();
            using(var dc=group.Open()){
                dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,24,24));
                paint(dc);
            }
            var icon=new DrawingImage(group);icon.Freeze();return icon;
        }
        static Pen Line(double width)
        {
            return new Pen(Ink,width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
        }
        static DrawingImage Path(string outline,double weight=2.1,string solid=null)
        {
            return Draw(d=>{
                if(solid!=null)d.DrawGeometry(Ink,null,Geometry.Parse(solid));
                if(outline!=null)d.DrawGeometry(null,Line(weight),Geometry.Parse(outline));
            });
        }
        internal static Image View(DrawingImage source,double size=19)
        {
            return new Image{Width=size,Height=size,Source=source,VerticalAlignment=VerticalAlignment.Center};
        }
        internal static void Feedback(Border hit,FrameworkElement icon)
        {
            var light=new SolidColorBrush(Color.FromArgb(0,255,255,255));
            hit.Background=light;
            var scale=new ScaleTransform();
            if(icon!=null){icon.RenderTransformOrigin=new Point(.5,.5);icon.RenderTransform=scale;}
            var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
            ease.Freeze();
            Action<byte,double,int> set=(alpha,size,ms)=>{
                var tint=Color.FromArgb(alpha,255,255,255);
                bool motion=SystemParameters.ClientAreaAnimation;
                var time=TimeSpan.FromMilliseconds(ms);
                var before=light.Color;
                light.BeginAnimation(SolidColorBrush.ColorProperty,null);
                light.Color=tint;
                if(motion)light.BeginAnimation(SolidColorBrush.ColorProperty,
                    new ColorAnimation(before,tint,time){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
                if(icon==null)return;
                double start=scale.ScaleX;
                scale.BeginAnimation(ScaleTransform.ScaleXProperty,null);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
                scale.ScaleX=scale.ScaleY=motion?size:1;
                if(!motion || start==size)return;
                var travel=new DoubleAnimation(start,size,time){EasingFunction=ease,FillBehavior=FillBehavior.Stop};
                scale.BeginAnimation(ScaleTransform.ScaleXProperty,travel);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty,travel);
            };
            hit.MouseEnter+=delegate{set(42,1.065,105);};
            hit.MouseLeftButtonDown+=delegate{set(73,.925,58);};
            hit.MouseLeftButtonUp+=delegate{set(42,1.065,145);};
            hit.MouseLeave+=delegate{set(0,1,168);};
        }
        internal static readonly DrawingImage Logo=Draw(d=>{
            var box=new RectangleGeometry(new Rect(1,1,22,22),6.5,6.5);
            d.DrawGeometry(Icons.Gradient("#75E6FF","#285EF3"),null,box);
            d.PushClip(box);
            d.DrawGeometry(Icons.Gradient("#1A87F9","#30208C"),null,Geometry.Parse("M0,13 C7,4 14,16 25,5 L25,25 0,25Z"));
            d.DrawGeometry(Icons.Gradient("#CBFAFF","#6878FF"),null,Geometry.Parse("M0,13 Q12,23 25,10 V24 H0Z"));
            d.DrawGeometry(Icons.Gradient("#5D7BFF","#4543CD"),null,Geometry.Parse("M0,16 Q7,14 13,18 T25,17 V24 H0Z"));
            d.Pop();
            d.DrawGeometry(null,new Pen(Icons.B("#98E4F8FF"),.9),box);
        });
        internal static readonly DrawingImage Search=Draw(d=>{
            d.DrawEllipse(null,Line(2.5),new Point(10,10),7.1,7.1);
            d.DrawLine(Line(2.8),new Point(15.3,15.3),new Point(21,21));
        });
        internal static readonly DrawingImage Bluetooth=Path("M5.6 6.5 L18 16.8 11.5 22 V2 L18 7.2 5.6 17.5",2.2);
        internal static readonly DrawingImage Wifi=Path("M1.8 8.2 Q12 -1 22.2 8.2 M5.5 12.2 Q12 6.4 18.5 12.2 M9 16 Q12 13.3 15 16",2.8,
            "M10.3 19.4 A1.7 1.7 0 1 0 13.7 19.4 A1.7 1.7 0 1 0 10.3 19.4");
        internal static readonly DrawingImage Wired=Path("M8 20 H16 M12 16 V20 M4 4.5 H20 Q22 4.5 22 6.5 V14 Q22 16 20 16 H4 Q2 16 2 14 V6.5 Q2 4.5 4 4.5 Z",2);
        internal static readonly DrawingImage Offline=Path("M2.5 3 L21 21.5 M2 8 Q3 6.9 4.5 6 M9 4 Q16 2.6 22 8 M5.5 12 Q7.5 10.5 9 10 M15 10 Q17 10.6 18.5 12 M9 16 Q12 13.5 15 16 M12 19.5 v.1",2.3);
        internal static readonly DrawingImage Bell=Path("M9.8 20 Q12 22.8 14.2 20 M10.8 3.6 Q12 1.5 13.2 3.6 M12 3.7 C7.7 3.7 5.8 6.9 5.8 10.2 C5.8 14 3.1 14.4 3.1 16.3 Q3.1 17.5 5 17.5 H19 Q20.9 17.5 20.9 16.3 C20.9 14.4 18.2 14 18.2 10.2 C18.2 6.9 16.3 3.7 12 3.7 Z");
        internal static readonly DrawingImage Tray=Draw(d=>{
            d.DrawRoundedRectangle(null,Line(1.9),new Rect(1.8,5.3,20.4,13.4),5.4,5.4);
            for(int i=0;i<3;i++)d.DrawEllipse(Ink,null,new Point(7.1+i*4.9,12),1.32,1.32);
        });
        internal static readonly DrawingImage Switches=Draw(d=>{
            for(int i=0;i<2;i++){
                var slot=new RectangleGeometry(new Rect(1,2+i*11,22,8.4),4.2,4.2);
                var thumb=new EllipseGeometry(new Point(5.35+i*13.3,6.2+i*11),2.55,2.55);
                d.DrawGeometry(Ink,null,new CombinedGeometry(GeometryCombineMode.Exclude,slot,thumb));
            }
        });
        internal static readonly DrawingImage Cloud=Draw(d=>{
            d.DrawGeometry(null,new Pen(Icons.Gradient("#E5FAFF","#80DFFF"),2.15){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round},
                Geometry.Parse("M15.8 6.4 C12 2.7 6.4 4.9 6 10 C-.4 10.8 .1 19 6.2 19 H17.6 C22.3 19 24 14.3 20.7 11.1"));
            d.DrawGeometry(Ink,null,Geometry.Parse("M14.5 7.2 Q15.2 11.5 19.2 12 Q15.2 12.7 14.5 16.7 Q13.9 12.7 9.7 12 Q13.9 11.4 14.5 7.2Z M19.9 2.1 Q20.3 4.9 23 5.3 Q20.4 5.6 19.9 8.4 Q19.4 5.6 16.9 5.3 Q19.4 4.9 19.9 2.1Z"));
        });
        const string Speaker="M2 9.3 Q2 8.2 3.2 8.2 H6.1 L11 4 Q12 3.3 12 4.6 V19.4 Q12 20.7 11 20 L6.1 15.8 H3.2 Q2 15.8 2 14.7 Z";
        const string First="M15 9 Q17.2 12 15 15 ";
        const string Second="M18 6.4 Q22 12 18 17.6 ";
        internal static readonly DrawingImage[] Audio={
            Path("M16.2 9.3 L21.5 14.6 M21.5 9.3 L16.2 14.6",2,Speaker),Path(First,2,Speaker),
            Path(First+Second,1.9,Speaker),Path(First+Second+"M20.8 3.8 Q26.1 12 20.8 20.2",1.85,Speaker)};
        internal static DrawingImage Battery(int level,bool charging)
        {
            return Draw(d=>{
                d.DrawRoundedRectangle(null,Line(1.65),new Rect(1,6,19.5,12),3.1,3.1);
                d.DrawLine(Line(1.8),new Point(23,10.5),new Point(23,13.5));
                var color=charging?Icons.B("#77F1AE"):level<=15?Icons.B("#FF817E"):Ink;
                d.DrawRoundedRectangle(color,null,new Rect(3,8,15.5*level/100d,8),1.45,1.45);
            });
        }
    }
}

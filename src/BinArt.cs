using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LumaDock
{
    internal static class BinArt
    {
        static ImageSource empty,filled;
        internal static ImageSource Get(bool full)
        {
            if(full)return filled ?? (filled=Draw(true));
            return empty ?? (empty=Draw(false));
        }

        static void Shape(DrawingContext dc,Brush brush,string path)
        {
            dc.DrawGeometry(brush,null,Geometry.Parse(path));
        }

        static void Papers(DrawingContext dc)
        {
            // The folded sheets sit behind the front half of the rim.
            Shape(dc,Icons.Gradient("#8BDAFF","#358CCA"),"M13,22 L21,8 40,14 49,35 22,32 Z");
            Shape(dc,Icons.B("#C5F0FF"),"M13,22 L21,8 24,20 Z");
            Shape(dc,Icons.Gradient("#FDFEFF","#A5BBD5"),"M28,24 L33,6 52,1 63,9 65,30 47,39 Z");
            Shape(dc,Icons.B("#FFFFFF"),"M33,6 L52,1 46,15 Z");
            Shape(dc,Icons.B("#BBC9DC"),"M52,1 L63,9 46,15 Z");
            Shape(dc,Icons.B("#829AB6"),"M46,15 L63,9 52,29 Z");
            Shape(dc,Icons.Gradient("#FAFEFF","#A3C4DF"),"M46,25 L70,6 79,10 83,25 65,37 Z");
            Shape(dc,Icons.B("#E4F1FF"),"M70,6 L68,17 79,10 Z");
            Shape(dc,Icons.B("#8BAECE"),"M79,10 L68,17 83,25 Z");
            Shape(dc,Icons.B("#6E9FCF"),"M41,32 L63,16 74,22 64,36 Z");
            Shape(dc,Icons.B("#B2DCFF"),"M63,16 L74,22 61,24 Z");
            Shape(dc,Icons.Gradient("#FFFFFF","#C8D6E5"),"M17,28 L27,13 49,19 58,33 44,37 Z");
            Shape(dc,Icons.B("#AEC0D8"),"M17,28 L27,13 31,24 Z");
            Shape(dc,Icons.B("#FCFEFF"),"M31,24 L49,19 43,32 Z");
        }

        static ImageSource Draw(bool full)
        {
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen()) {
                dc.PushTransform(new ScaleTransform(2,2));
                var shade=new RadialGradientBrush(Icons.ColorOf("#9D0B1C32"),Icons.ColorOf("#000B1C32"));
                dc.DrawEllipse(shade,null,new Point(48,86),39,10);
                var mouth=new Point(48,21);
                dc.DrawEllipse(Icons.Gradient("#FFFFFF","#B4C2D2"),new Pen(Icons.B("#91647891"),1),mouth,40,13);
                dc.DrawEllipse(Icons.Gradient("#46576F","#BCCCDC"),new Pen(Icons.B("#DFEDF9FF"),1),mouth,37.5,10.6);
                Shape(dc,Icons.B("#48667E9A"),"M11,21 C14,8 82,8 85,21 C74,12 22,12 11,21 Z");
                if(full)Papers(dc);

                var shell=Geometry.Parse("M8,21 C8,38 88,38 88,21 L79,81 C77,94 19,94 17,81 Z");
                var glass=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,0)};
                var stops=new[]{"#EC91A6BE","#EBEFF8FF","#FBFFFFFF","#F1EBF3FB","#E5D3E2F1",
                    "#E3BFCEDF","#DDADBFD3","#EF93A9C3","#E6DFEEFF"};
                for(int i=0;i<stops.Length;i++)
                    glass.GradientStops.Add(new GradientStop(Icons.ColorOf(stops[i]),i/(stops.Length-1d)));
                dc.DrawGeometry(glass,new Pen(Icons.B("#A3526982"),1),shell);
                dc.PushClip(shell);
                if(full) {
                    Shape(dc,Icons.Gradient("#6474B6EF","#088CA9CA"),"M8,26 L66,30 51,62 28,69 Z");
                    Shape(dc,Icons.Gradient("#ACFFFFFF","#12FFFFFF"),"M25,51 L65,34 84,59 53,80 Z");
                }
                Shape(dc,Icons.Gradient("#00CEE5F5","#847994B2"),"M13,58 Q48,72 83,58 L80,96 16,96 Z");
                Shape(dc,Icons.B("#75FFFFFF"),"M15,30 L22,33 28,85 21,82 Z");
                Shape(dc,Icons.B("#42FFFFFF"),"M78,33 L81,31 74,83 71,85 Z");
                Shape(dc,Icons.Gradient("#51FFFFFF","#CBFFFFFF"),"M16,77 C22,90 74,90 80,77 L79,81 C74,94 22,94 17,81 Z");
                dc.Pop();
                dc.DrawGeometry(null,new Pen(Icons.B("#93F4FBFF"),1.3),Geometry.Parse(
                    "M9,23 L18,81 C20,93 76,93 78,81 L87,23"));
                Shape(dc,Icons.Gradient("#FAFFFFFF","#D9F5FBFF"),"M8,21 C8,36 88,36 88,21 L87.5,25 C84,40 12,40 8.5,25 Z");
                dc.Pop();
            }
            var image=new RenderTargetBitmap(192,192,96,96,PixelFormats.Pbgra32);
            image.Render(visual);
            image.Freeze();
            return image;
        }
    }
}

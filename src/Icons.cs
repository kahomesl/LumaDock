using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;

namespace LumaDock
{
    internal static class Icons
    {
        [StructLayout(LayoutKind.Sequential)]
        struct SizeI { public int W,H; }
        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IImageFactory {
            [PreserveSig] int GetImage(SizeI size, int flags, out IntPtr bitmap);
        }
        [DllImport("shell32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
        static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid, out IImageFactory factory);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);

        // BitmapSource.Create copies these pixels before the next icon is decoded.
        [ThreadStatic] static byte[] scratch;
        internal static byte[] Pixels(int w,int h)
        {
            int count=checked(4*w*h);
            if(count>144*144*4)return new byte[count];
            return scratch ?? (scratch=new byte[144*144*4]);
        }

        internal static BitmapSource Extract(string path,int edge=144,int flags=4)
        {
            var id = typeof(IImageFactory).GUID;
            IImageFactory factory = null;
            IntPtr hb = IntPtr.Zero;
            try {
                if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref id, out factory) < 0) return null;
                if (factory.GetImage(new SizeI { W=edge,H=edge }, flags, out hb) < 0 || hb == IntPtr.Zero) return null;
                var source = Imaging.CreateBitmapSourceFromHBitmap(hb,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                int w = source.PixelWidth, h = source.PixelHeight;
                if (source.Format.BitsPerPixel != 32) return source;
                var pixels = Pixels(w,h);
                source.CopyPixels(pixels,w*4,0);
                int l=w, r=-1, t=h, b=-1;
                for(int y=0; y<h; y++) for(int x=0; x<w; x++) {
                    if(pixels[(y*w+x)*4+3]<26) continue;
                    l=Math.Min(x,l); r=Math.Max(x,r); t=Math.Min(t,y); b=Math.Max(b,y);
                }
                if (l>r || t>b) return source;
                var alpha = BitmapSource.Create(w,h,96,96,PixelFormats.Pbgra32,null,pixels,w*4);
                return new CroppedBitmap(alpha, new Int32Rect(l,t,r-l+1,b-t+1));
            } catch (Exception) { return null; }
            finally {
                if(hb!=IntPtr.Zero) DeleteObject(hb);
                if(factory!=null) Marshal.ReleaseComObject(factory);
            }
        }

        // Limit retained bitmaps when browsing a large app library. Slots keep their
        // own references to anything they still display.
        const int Limit = 52;
        static readonly LinkedList<string> recent = new LinkedList<string>();
        sealed class CachedIcon { public BitmapSource Image; public LinkedListNode<string> Node; }
        static readonly Dictionary<string,CachedIcon> cache = new Dictionary<string,CachedIcon>(StringComparer.OrdinalIgnoreCase);
        internal static Color ColorOf(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        internal static SolidColorBrush B(string hex) { var b = new SolidColorBrush(ColorOf(hex)); b.Freeze(); return b; }
        internal static LinearGradientBrush Gradient(string a, string b) {
            var brush = new LinearGradientBrush(ColorOf(a),ColorOf(b),90);
            brush.Freeze(); return brush;
        }
        static void Square(DrawingContext dc, double x,double y,double s,double r,Brush brush)
        { dc.DrawRoundedRectangle(brush,null,new Rect(x,y,s,s),r,r); }

        public static ImageSource Get(Pin pin,bool small=false,int dockSize=0)
        {
            bool dock=dockSize>0;
            string cacheKey=dock?"\0"+pin.Path:pin.Path;
            double pixels=Display.Scale*(dock?dockSize*1.56:small?44:48);
            int edge=pixels<=64?64:pixels<=96?96:128;
            CachedIcon result;
            if (cache.TryGetValue(cacheKey, out result)) {
                if(result.Image.PixelWidth>=edge) {
                    if (recent.First != result.Node) { recent.Remove(result.Node); recent.AddFirst(result.Node); }
                    return result.Image;
                }
                recent.Remove(result.Node);
                cache.Remove(cacheKey);
            }
            var d = new DrawingGroup();
            using(var dc = d.Open()) {
                if(pin.Path=="@start" || pin.Path=="@logo") {
                    Square(dc,0,0,100,23,Gradient("#62CCFE","#1161DB"));
                    if(pin.Path=="@start") {
                        for(int i=0;i<4;i++) Square(dc,21+i%2*31,21+i/2*31,27,2.6,Brushes.White);
                    } else {
                        dc.PushClip(new RectangleGeometry(new Rect(0,0,100,100),23,23));
                        dc.DrawGeometry(Gradient("#192C7F","#150F4B"),null,Geometry.Parse("M-2 54 Q26 6 61 32 Q87 47 108 27 L108 108 -2 108 Z"));
                        dc.DrawGeometry(Gradient("#87FCFF","#5A58FF"),null,Geometry.Parse("M-3 65 C34 92 73 13 109 50 L109 109 -3 109 Z"));
                        dc.DrawGeometry(Gradient("#5756F3","#332488"),null,Geometry.Parse("M-3 87 Q30 66 61 78 T107 68 L107 107 -3 109 Z"));
                        dc.Pop();
                    }
                } else if(pin.Path=="@apps") {
                    Square(dc,0,0,100,23,Gradient("#FFFFFF","#CED6E7"));
                    string[] colors={"#0CB7F0","#41CF60","#F79323","#AD51E8","#F03D69","#4578F6","#5ACA77","#28304B","#7771FF"};
                    for(int i=0;i<9;i++) {
                        double x=11+i%3*27, y=11+i/3*27;
                        Square(dc,x,y,24,6,B(colors[i]));
                        Square(dc,x,y,24,6,Gradient("#52FFFFFF","#10000000"));
                    }
                } else {
                    string key=(pin.Name+" "+Pin.Key(pin.Path)).ToLowerInvariant();
                    bool folder=key.EndsWith(@"\explorer.exe");
                    bool wechat=key.Contains("weixin")||key.Contains("wechat")||pin.Name=="微信";
                    bool dark=key.Contains("terminal")||key.Contains("photoshop")||key.Contains("powershell");
                    bool gpt=key.Contains("chatgpt")||key.Contains("openai.codex");
                    bool shell=pin.Path.StartsWith(Pin.Shell);
                    var bmp=shell && pin.Path.Contains("!") ? PackageIcon.Get(pin.Path.Substring(Pin.Shell.Length)) : null;
                    if(bmp==null && !pin.Path.Contains("://")) bmp=Extract(pin.Path);
                    if(bmp==null && shell && Path.IsPathRooted(Pin.Key(pin.Path))) bmp=Extract(Pin.Key(pin.Path));
                    Square(dc,0,0,100,23, wechat ? Gradient("#36EF79","#00BA4F") :
                        dark || gpt ? Gradient("#394050","#121421") :
                        folder ? Gradient("#F5FAFF","#C8DEEE") : Gradient("#FFFFFF","#E9EDF7"));
                    dc.PushClip(new RectangleGeometry(new Rect(0,0,100,100),23,23));
                    if(bmp!=null) {
                        double side=folder?85 : wechat?98 : dark?96 : gpt?80 : key.Contains("claude")?100 : 86;
                        double ratio=side/Math.Max(bmp.PixelWidth,bmp.PixelHeight);
                        double w=ratio*bmp.PixelWidth,h=ratio*bmp.PixelHeight;
                        var dst=new Rect((100-w)/2,(100-h)/2,w,h);
                        if(gpt && shell) {
                            dc.PushOpacityMask(new ImageBrush(bmp));
                            dc.DrawRectangle(Brushes.White,null,dst);
                            dc.Pop();
                        } else dc.DrawImage(bmp,dst);
                    } else {
                        var ch = new StringInfo(pin.Name.Length>0?pin.Name:"?").SubstringByTextElements(0,1);
                        var label = new FormattedText(ch,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
                            new Typeface("Microsoft YaHei UI"),54,B("#26539C"),1);
                        dc.DrawText(label,new Point((100-label.Width)/2,(100-label.Height)/2));
                    }
                    dc.Pop();
                }
                dc.DrawRoundedRectangle(null,new Pen(Gradient("#80FFFFFF","#1F122043"),1.8),new Rect(.9,.9,98.2,98.2),22.5,22.5);
            }
            // Flatten the mask, rounded clip and artwork once. Animation then scales
            // a single premultiplied bitmap instead of replaying all the layers.
            var visual=new DrawingVisual();
            // Pack the Dock shadow in the same texture: 1/16 on each
            // horizontal side, 1/32 above and 3/32 below the icon.
            int pad=dock?edge/16:0;
            using(var draw=visual.RenderOpen()){
                var dest=new Rect(pad,pad/2,edge,edge);
                if(dock)Glass.Shadow(draw,dest,edge*.24,edge*.0155);
                draw.DrawImage(new DrawingImage(d),dest);
            }
            edge+=2*pad;
            var img=new RenderTargetBitmap(edge,edge,96,96,PixelFormats.Pbgra32);
            img.Render(visual);
            img.Freeze();
            if (cache.Count >= Limit) { cache.Remove(recent.Last.Value); recent.RemoveLast(); }
            cache[cacheKey] = new CachedIcon { Image = img, Node = recent.AddFirst(cacheKey) };
            return img;
        }
    }
}

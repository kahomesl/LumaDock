using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LumaDock
{
    // This measures WPF's offscreen layout and draw cost, not screen FPS.
    // Fixed synthetic slots keep installed software and the user's pins out of the test.
    internal static class DockRenderTests
    {
        [STAThread]static void Main()
        {
            const int width=1360,height=165,warm=144,frames=576;
            var bar=new Strip{Width=width,Height=height,AvailableWidth=width-44};
            var pins=new List<Pin>();
            for(int i=0;i<16;i++)pins.Add(new Pin("Sample"+i,i%2==0?"@start":"@apps"));
            bar.Populate(pins,new List<TaskItem>(),48);
            if(bar.Slots.Count!=19)throw new Exception("slot count");
            for(int i=1;i<17;i+=3)bar.Slots[i].Background=true;
            var target=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            var size=new Size(width,height);
            var rect=new Rect(size);
            var sample=new long[frames];
            for(int i=-warm;i<frames;i++){
                int step=(i+warm)%72;
                bar.Pointer=new Point(width*.5+548*(1-Math.Abs(2-step/18.0)),height-44);
                long start=Stopwatch.GetTimestamp();
                bar.ArrangeIcons(1000.0/120,true);
                bar.InvalidateVisual();
                bar.Measure(size);bar.Arrange(rect);bar.UpdateLayout();
                target.Clear();target.Render(bar);
                if(i>=0)sample[i]=Stopwatch.GetTimestamp()-start;
            }
            Array.Sort(sample);
            double ms=1000.0/Stopwatch.Frequency;
            Console.WriteLine("19 slots, 48 DIP, 576 frames: median {0:0.000} ms, p95 {1:0.000} ms",
                sample[frames/2]*ms,sample[(frames*95-1)/100]*ms);
        }
    }
}
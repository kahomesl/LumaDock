using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Collections.Generic;

namespace LumaDock
{
    internal sealed partial class DockWindow
    {
        internal void VerifyDragCancellation(Window host)
        {
            // Keep the real Dock hidden. No save, file operation, capture or real input.
            var pins=layout.Pins.ToArray();
            strip.Populate(new List<Pin>{new Pin("Sample","@start"),new Pin("Folder",@"C:\Fixture"){StackMode=1}},
                new List<TaskItem>(),48);
            var slot=strip.Slots.First(t=>t.Fixed);
            pressedButton=MouseButton.Left;
            strip.Down=strip.Drag=slot;
            dragging=strip.RemovePin=true;
            int count=0;
            Action<bool> check=ok=>{if(!ok)throw new Exception("Drag test "+count);count++;};
            var unrelated=new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Middle){RoutedEvent=Mouse.MouseUpEvent,Source=this};
            Release(this,unrelated);
            check(strip.Down==slot && strip.Drag==slot && dragging && strip.RemovePin);
            var escape=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(host),Environment.TickCount,Key.Escape){
                RoutedEvent=Keyboard.PreviewKeyDownEvent,Source=this};
            RaiseEvent(escape);
            check(escape.Handled && strip.Down==null && strip.Drag==null && !dragging && !strip.RemovePin);
            strip.Down=strip.Drag=slot;
            dragging=true;strip.Insertion=1;
            var right=new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Right){RoutedEvent=Mouse.MouseDownEvent,Source=this};
            Press(this,right);
            check(right.Handled && strip.Down==null && strip.Insertion==-1 && !dragging);
            strip.Down=slot;pressedButton=MouseButton.Middle;
            Motion(new Point(-90,-90));
            check(!dragging && strip.Drag==null);
            CancelDrag();StopFrames();
            check(layout.Pins.SequenceEqual(pins));
            // Only Dock textures carry padding. The same app in the library
            // must not inherit the reduced content area or the baked shadow.
            var standalone=Icons.Get(slot.App,true);
            check(slot.Icon!=standalone && slot.Icon==Icons.Get(slot.App,false,48));
            check(standalone.IsFrozen && slot.Icon.IsFrozen);
            check(slot.Icon.Width/1.125>=Math.Min(128,48*1.56*Display.Scale));
            var large=Icons.Get(slot.App,false,64);
            check(large.Width/1.125>=Math.Min(128,64*1.56*Display.Scale));
            check(standalone==Icons.Get(slot.App,true));
            var strip2=new Strip{Width=1000,Height=175};
            var samples=Enumerable.Range(0,10).Select(i=>new Pin("A"+i,"@start")).ToList();
            strip2.Populate(samples,new List<TaskItem>(),48);
            for(int j=0;j<200;j++){
                var first=j%2==0;
                strip2.Pointer=new Point(strip2.Width*.5+strip2.Slots[first?1:9].Rest,140);
                strip2.ArrangeIcons(j%3==0?6:16,true);
                check(strip2.Slots[first?1:9].Zoom>=strip2.Slots.Max(s=>s.Zoom));
                check(strip2.Slots.All(s=>s.Zoom>=0 && s.Zoom<=1.00001 && s.Side>0));
            }
            for(int i=0;i<60;i++)strip2.ArrangeIcons(10,false);
            check(strip2.Slots.All(s=>s.Zoom==0) && !strip2.ArrangeIcons(10,false));
            // Match the reference at 34 DIP and repeat at the larger user sizes.
            foreach(int size in new[]{34,48,64}){
                var wave=new Strip{Width=1600,AvailableWidth=1556,Height=Math.Ceiling(size*1.55+90)};
                wave.Populate(samples,new List<TaskItem>(),size);
                var peak=wave.Slots[5];
                double center=peak.Center, bottom=peak.Y+peak.Side, baseline=wave.Bar.Bottom;
                check(Math.Abs(wave.Bar.Height-size*1.35)<.6);
                check(Math.Abs(wave.Slots[6].Center-center-size*1.21)<.01);
                wave.Pointer=new Point(center,baseline-18);
                check(!wave.ArrangeIcons(1000,true));
                check(Math.Abs(peak.Center-center)<.01 && Math.Abs(peak.Side-size*1.56)<.01);
                check(Math.Abs(bottom-peak.Y-peak.Side-size*.235)<.01 && wave.Bar.Bottom==baseline);
                check(wave.Hit(new Point(center,peak.Y+1))==peak && wave.Hit(wave.Pointer)==peak);
                check(wave.Slots[4].Zoom>wave.Slots[3].Zoom && wave.Slots[3].Zoom>0 && wave.Slots[2].Zoom<.0001);
                double raised=peak.Y, width=wave.Bar.Width;
                peak.Lift=11;wave.Place();
                check(Math.Abs(peak.Y-raised+11)<.01 && peak.Y>0);
                peak.Lift=0;
                for(int step=1;step<=24;step++){
                    wave.Pointer=new Point(center+size*1.21*step/8,baseline-18);
                    wave.ArrangeIcons(1000.0/120,true);
                    check(Math.Abs(wave.Bar.Width-width)<.01 && wave.Bar.Bottom==baseline);
                    check(wave.Slots.Zip(wave.Slots.Skip(1),(a,b)=>a.Center+a.Side/2 < b.Center-b.Side/2).All(x=>x));
                }
                check(!wave.ArrangeIcons(1000,false) && Math.Abs(peak.Y+peak.Side-bottom)<.01);
                foreach(int i in new[]{0,1,wave.Slots.Count-2,wave.Slots.Count-1}){
                    var edge=wave.Slots[i];
                    wave.Pointer=new Point(wave.Width*.5+edge.Rest,baseline-18);
                    wave.ArrangeIcons(1000,true);
                    check(wave.Hit(wave.Pointer)==edge && edge.Zoom>.99);
                    double shift=(i<2?-1:1)*(i==0||i==wave.Slots.Count-1 ? .28 : .07);
                    wave.Pointer=new Point(wave.Width*.5+edge.Rest+size*shift,baseline-18);
                    check(!wave.ArrangeIcons(1000,true));
                    check(Math.Abs(wave.Pointer.X-edge.Center)<.001 && Math.Abs(edge.Zoom-1)<.001);
                    check(wave.Hit(wave.Pointer)==edge);
                }
                wave.Pointer=new Point(center,baseline-18);
                wave.ArrangeIcons(1000,true);
                wave.Down=peak;
                check(wave.ArrangeIcons(8,true) && peak.Pressure>0 && peak.Pressure<1);
                check(!wave.ArrangeIcons(1000,true) && peak.Pressure==1);
                wave.Down=null;
                check(wave.ArrangeIcons(90,true) && peak.Pressure<0 && peak.Pressure>-.08);
                check(Math.Abs(peak.Center-center)<.01 && wave.Hit(wave.Pointer)==peak);
                check(!wave.ArrangeIcons(65,true) && peak.Pressure==0);
                wave.Down=peak;
                wave.ArrangeIcons(16,true);
                wave.Drag=peak;
                wave.ArrangeIcons(16,false);
                check(peak.Pressure==0);
                wave.Down=wave.Drag=null;
                check(!wave.ArrangeIcons(1000,false));
            }
            Console.WriteLine("Drag and motion checks passed: "+count);
        }
    }

    static class MotionTests
    {
        [STAThread]static void Main()
        {
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var host=new Window{ShowActivated=false,ShowInTaskbar=false,Width=5,Height=5,
                WindowStyle=WindowStyle.None,Opacity=0};
            host.Show();
            new DockWindow().VerifyDragCancellation(host);
            host.Close();app.Shutdown();
        }
    }
}

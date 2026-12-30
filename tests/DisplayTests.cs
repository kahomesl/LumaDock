using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace LumaDock
{
    // Run this build alone. Distort only its own HWNDs, never change the display mode.
    internal sealed partial class DockWindow
    {
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Tasks.RectI rect);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
        static Tasks.RectI Actual(Window window)
        {
            Tasks.RectI r;
            if(!GetWindowRect(new WindowInteropHelper(window).Handle,out r))throw new Exception("Window not found");
            return r;
        }
        void VerifyBars(string stage)
        {
            Display.Read();
            var t=Actual(menuBar);
            var d=Actual(this);
            var dpi=PresentationSource.FromVisual(menuBar).CompositionTarget.TransformToDevice.M11;
            var dockScale=PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;
            Console.WriteLine("{0}: top [{1},{2}..{3},{4}], WPF {5}x{6} @ {7}, dock [{8},{9}..{10},{11}], area {12}",
                stage,t.Left,t.Top,t.Right,t.Bottom,menuBar.ActualWidth,menuBar.ActualHeight,dpi,d.Left,d.Top,d.Right,d.Bottom,Display.WorkArea);
            if(t.Left!=0 || t.Right!=Display.PixelWidth || t.Bottom-t.Top!=Display.Pixels(32) ||
               t.Bottom!=Display.Pixels(Display.WorkArea.Top) || Math.Abs(dpi-Display.Scale)>.001 ||
               Math.Abs(menuBar.ActualWidth*dpi-Display.PixelWidth)>1 || Math.Abs(menuBar.ActualHeight-32)>1 ||
               Math.Abs(dockScale-Display.Scale)>.001 || Math.Abs(ActualWidth*dockScale-Display.Pixels(strip.Width))>1 ||
               Math.Abs(ActualHeight*dockScale-Display.Pixels(strip.Height))>1 ||
               Math.Abs(d.Bottom-Display.Pixels(BottomEdge()))>1 ||
               Math.Abs(d.Right-d.Left-Display.Pixels(strip.Width))>1 ||
               Math.Abs(d.Bottom-d.Top-Display.Pixels(strip.Height))>1 ||
               Math.Abs(d.Left+d.Right-Display.Pixels(Display.WorkArea.Left+Display.WorkArea.Right))>3)
                throw new Exception(stage+" failed");
            foreach(var surface in Application.Current.Windows.OfType<DeskSurface>().Where(x=>x.IsVisible))
                CheckSurface(surface,stage);
        }
        internal static void CheckSurface(DeskSurface window,string stage)
        {
            var expected=window.Box;
            expected.Inflate(10,10);
            var r=Actual(window);
            var scale=PresentationSource.FromVisual(window).CompositionTarget.TransformToDevice.M11;
            if(Math.Abs(scale-Display.Scale)>.001 ||
                Math.Abs(r.Left-Display.Pixels(expected.Left))>1 || Math.Abs(r.Top-Display.Pixels(expected.Top))>1 ||
                Math.Abs(r.Right-r.Left-Display.Pixels(expected.Width))>1 ||
                Math.Abs(r.Bottom-r.Top-Display.Pixels(expected.Height))>1 ||
                Math.Abs(window.ActualWidth-expected.Width)*scale>1 ||
                Math.Abs(window.ActualHeight-expected.Height)*scale>1 ||
                (window is DeskShelf && Math.Abs(r.Right-Display.Pixels(Display.WorkArea.Right-4))>2))
                throw new Exception(stage+" desktop surface geometry");
        }
        internal static void SimulateDrift(DeskSurface surface)
        {
            var rect=Actual(surface);
            int width=(int)Math.Round(.8*(rect.Right-rect.Left));
            if(!SetWindowPos(new WindowInteropHelper(surface).Handle,IntPtr.Zero,rect.Left-15,rect.Top+6,
                 width,rect.Bottom-rect.Top+62,0x214))throw new Exception("Cannot inject desktop drift");
            var drift=Actual(surface);
            if(drift.Right-drift.Left!=width)throw new Exception("Missing desktop test condition");
        }
        internal async Task VerifyRecovery()
        {
            await Task.Delay(1500);
            if(menuBar==null || !menuBar.IsVisible || full)throw new Exception("Visible menu bar required");
            VerifyBars("Startup");
            var hwnd=new WindowInteropHelper(menuBar).Handle;
            var top=Actual(menuBar);
            int wrongWidth=(int)Math.Round(Display.PixelWidth*.8);
            if(!SetWindowPos(hwnd,IntPtr.Zero,0,top.Top,wrongWidth,(int)Math.Round(Display.Pixels(32)*.8),0x214))
                throw new Exception("Cannot simulate stale scale");
            var wrong=Actual(menuBar);
            Console.WriteLine("Injected top {0}x{1}",wrong.Right-wrong.Left,wrong.Bottom-wrong.Top);
            if(wrong.Right-wrong.Left!=wrongWidth)throw new Exception("Missing test condition");
            await Task.Delay(450);
            VerifyBars("Wrong scale");
            menuBar.Hide();
            SetWindowPos(hwnd,IntPtr.Zero,72,10,wrongWidth,32,0x214);
            menuBar.Show();
            await Task.Delay(500);
            VerifyBars("Hidden and restored");
            var dock=Actual(this);
            SetWindowPos(dockHwnd,IntPtr.Zero,dock.Left+33,dock.Top-24,dock.Right-dock.Left-60,dock.Bottom-dock.Top-40,0x214);
            await Task.Delay(2200);
            VerifyBars("Dock drift");
            foreach(var surface in Application.Current.Windows.OfType<DeskSurface>().Where(x=>x.IsVisible).ToArray())
                SimulateDrift(surface);
            await Task.Delay(2200);
            VerifyBars("Late shelf and zone drift");
            bool handled=false;
            DisplayMessage(dockHwnd,0x218,new IntPtr(18),IntPtr.Zero,ref handled);
            await Task.Delay(650);
            VerifyBars("Resume event");
            foreach(string lang in new[]{"en-US","zh-Hant-HK","zh-CN"}) {
                Ui.Use(lang);
                ReloadLanguage();
                await Task.Delay(610);
                string expected=lang=="en-US"?"Apps":lang=="zh-CN"?"应用库":"應用程式庫";
                if(strip.Slots.Find(s=>s.App.Path=="@apps").App.Name!=expected || !menuBar.IsVisible)throw new Exception("Language switch failed "+lang);
                VerifyBars(lang);
            }
        }
    }

    internal static class DisplayTests
    {
        [STAThread]static int Main(string[] args)
        {
            if(args.Length>0 && args[0]=="--taskbar-recovery"){ Taskbar.Recover(args);return 0; }
            AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges",false);
            bool created;
            using(var gate=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\LumaDock.Show.14B41B67",out created)) {
                if(!created)return 3;
                RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
                var app=new Application {ShutdownMode=ShutdownMode.OnMainWindowClose};
                var dock=new DockWindow(gate);
                int result=1;
                dock.Loaded+=async delegate {
                    try { await dock.VerifyRecovery();result=0; }
                    catch(Exception ex){Console.WriteLine(ex);}
                    finally{dock.Close();}
                };
                try{app.Run(dock);}finally{dock.RestoreTaskbar();}
                return result;
            }
        }
    }
}

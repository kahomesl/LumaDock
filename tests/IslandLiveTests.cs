using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace LumaDock
{
    // Execute when the normal app is closed. This exercises the real appbar and
    // composition windows. No input is sent to the user's programs.
    internal sealed partial class MenuBar
    {
        internal async Task VerifyIsland()
        {
            await Task.Delay(330);
            if(!pill.IsVisible || !left.IsVisible || !right.IsVisible || pill.ActualWidth<70)throw new Exception("pill");
            var start=Tasks.Foreground();
            OpenIsland();
            var panel=dashboard;
            await Task.Delay(325);
            if(panel==null || !panel.IsVisible || Math.Abs(panel.Left+panel.ActualWidth/2-Display.Width/2)>1 ||
                panel.Top<Top+ActualHeight || panel.ActualHeight<85 || Tasks.Foreground()!=start)throw new Exception("focus or expansion");
            if(!right.IsVisible || !left.IsVisible || !pill.IsVisible)throw new Exception("overlap");
            Console.WriteLine("Island centered, no focus change, y="+panel.Top+" width "+panel.ActualWidth+" height "+panel.ActualHeight+" backdrop="+panel.BackdropActive);
            for(int i=0;i<7;i++){
                panel.Retract();
                await Task.Delay(58);
                OpenIsland();
                await Task.Delay(67);
                if(panel!=dashboard || !panel.IsVisible || !pill.IsVisible || !left.IsVisible || !right.IsVisible)
                    throw new Exception("reversal");
            }
            await Task.Delay(290);
            if(((Border)panel.Content).Opacity<.99)throw new Exception("animation stalled");
            panel.Retract();
            await Task.Delay(260);
            if(panel.IsVisible)throw new Exception("animated close");
            OpenIsland();
            await Task.Delay(260);
            if(dashboard!=panel || !panel.IsVisible || !right.IsVisible)throw new Exception("reuse");
            ResetIsland();
            if(panel.IsVisible || !pill.IsVisible)throw new Exception("retract");
            MenuOpen=()=>true;
            OpenIsland();
            if(dashboard!=null)throw new Exception("flyout conflict");
            MenuOpen=null;
            OpenIsland();
            await Task.Delay(70);
            Hide();
            if(dashboard!=null || IsVisible)throw new Exception("fullscreen hide");
            Show();
            await Task.Delay(160);
            if(!pill.IsVisible || !left.IsVisible || !right.IsVisible)throw new Exception("restore");
            Console.WriteLine("Persistent toolbar, reversals, reuse, flyout exclusion and visibility transitions passed");
        }
    }
    internal static class IslandLiveTests
    {
        [STAThread]static int Main()
        {
            bool created;
            using(var gate=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\LumaDock.Show.14B41B67",out created)){
                if(!created)return 3;
                if(!ResidentMemory.Configure())return 4;
                System.Windows.Media.RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                var bar=new MenuBar(delegate{},true);
                int code=1;
                bar.ContentRendered+=async delegate{
                    if(code!=1)return;
                    code=2;
                    try{await bar.VerifyIsland();code=0;}
                    catch(Exception ex){Console.WriteLine("FAILED "+ex.Message+" in "+ex.TargetSite.Name);}
                    finally{bar.Close();app.Shutdown();}
                };
                app.Run(bar);
                return code;
            }
        }
    }
}

using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Windows.Devices.Radios;
using Windows.Foundation;
using HardwareRadio=Windows.Devices.Radios.Radio;

namespace LumaDock
{
    internal static class DeviceAsync
    {
        public static Task<T> Run<T>(IAsyncOperation<T> operation)
        {
            var result=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            operation.Completed=(op,status)=>{
                try {
                    if(status==AsyncStatus.Canceled)result.TrySetCanceled();
                    else result.TrySetResult(op.GetResults());
                } catch(Exception e) { result.TrySetException(e); }
                finally {
                    // Release WinRT operation state after extracting the result.
                    try{op.Close();}catch(Exception){}
                }
            };
            return result.Task;
        }
        sealed class Dialog : IDisposable
        {
            Flyout owner;
            internal Dialog(FrameworkElement child)
            {
                owner=Window.GetWindow(child) as Flyout;
                if(owner!=null)owner.SystemDialogs++;
            }
            public void Dispose()
            {
                if(owner!=null) {owner.SystemDialogs--;owner=null;}
            }
        }
        public static IDisposable KeepOpen(FrameworkElement child){return new Dialog(child);}
    }

    internal sealed partial class ControlCenter
    {
        static bool radioAccess;
        internal static FrameworkElement Radio(bool wifi, Action refresh)
        {
            var kind=wifi?RadioKind.WiFi:RadioKind.Bluetooth;
            var label=Label("…",12);
            label.TextAlignment=TextAlignment.Center;
            var host=new Grid();
            var switchTrack=new Border {Width=35,Height=20,Background=Tile,CornerRadius=new CornerRadius(10),
                HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,0,3,0)};
            var knob=new Border {Width=16,Height=16,Background=Brushes.White,CornerRadius=new CornerRadius(8),Margin=new Thickness(2)};
            switchTrack.Child=knob;
            host.Children.Add(label);host.Children.Add(switchTrack);
            HardwareRadio radio=null;
            var control=Button(wifi?Ui.T("Wi-Fi 开关", "Wi-Fi 開關", "Toggle Wi-Fi"):Ui.T("蓝牙开关", "藍牙開關", "Toggle Bluetooth"),host,delegate{},true);
            control.IsEnabled=false;
            DateTime confirm=DateTime.MinValue;
            Action<string> show=problem=>{
                RadioState state=RadioState.Unknown;
                try { if(radio!=null)state=radio.State; }
                catch(Exception) {radio=null;problem=Ui.T("状态未知", "狀態不明", "Unknown");}
                bool on=state==RadioState.On;
                bool available=on || state==RadioState.Off;
                label.Text=problem ?? (available ? (on ? Ui.T("开", "開", "On") : Ui.T("关", "關", "Off")) :
                    radio==null ? Ui.T("无适配器", "無介面卡", "No adapter") : Ui.T("不可用", "無法使用", "Unavailable"));
                bool display=available && problem==null;
                label.Margin=new Thickness(0,0,display?36:0,0);
                switchTrack.Visibility=display?Visibility.Visible:Visibility.Collapsed;
                switchTrack.Background=on?Accent:Tile;
                knob.HorizontalAlignment=on?HorizontalAlignment.Right:HorizontalAlignment.Left;
                control.IsEnabled=available;
            };
            control.Loaded+=async delegate {
                try {
                    var radios=await DeviceAsync.Run(HardwareRadio.GetRadiosAsync());
                    if(!control.IsLoaded)return;
                    radio=radios.Where(r=>r.Kind==kind).OrderByDescending(r=>r.State==RadioState.On).FirstOrDefault();
                    show(null);
                } catch(Exception) {show(Ui.T("状态未知", "狀態不明", "Unknown"));}
            };
            control.Click+=async delegate {
                if(radio==null)return;
                RadioState next;
                try {next=radio.State==RadioState.On?RadioState.Off:RadioState.On;}
                catch(Exception) {show(Ui.T("状态未知", "狀態不明", "Unknown"));return;}
                if(next==RadioState.Off && DateTime.UtcNow>confirm) {
                    confirm=DateTime.UtcNow.AddSeconds(3);
                    show(Ui.T("再点关闭", "再按一次關閉", "Turn off?"));
                    await Task.Delay(3050);
                    if(control.IsLoaded && confirm!=DateTime.MinValue)show(null);
                    return;
                }
                confirm=DateTime.MinValue;
                control.IsEnabled=false;
                try {
                    if(!radioAccess) {
                        using(DeviceAsync.KeepOpen(control))
                            radioAccess=await DeviceAsync.Run(HardwareRadio.RequestAccessAsync())==RadioAccessStatus.Allowed;
                    }
                    if(!control.IsLoaded)return;
                    if(!radioAccess) {show(Ui.T("无控制权限", "權限不足", "No access"));return;}
                    var state=await DeviceAsync.Run(radio.SetStateAsync(next));
                    for(int i=0;control.IsLoaded && i<12 && radio.State!=next;i++)await Task.Delay(150);
                    if(!control.IsLoaded)return;
                    show(state==RadioAccessStatus.Allowed && radio.State==next ? null : Ui.T("切换失败", "切換失敗", "Change failed"));
                    refresh();
                } catch(Exception) {show(Ui.T("切换失败", "切換失敗", "Change failed"));}
            };
            return control;
        }
    }
}

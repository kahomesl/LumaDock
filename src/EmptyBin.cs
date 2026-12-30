using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace LumaDock
{
    internal static class EmptyBin
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Info
        {
            public int Size;
            public long Bytes,Count;
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
        static extern int SHQueryRecycleBin(string root,ref Info info);
        [DllImport("shell32.dll",CharSet=CharSet.Unicode)]
        static extern int SHEmptyRecycleBin(IntPtr owner,string root,uint flags);
        [DllImport("user32.dll")]static extern uint GetDoubleClickTime();

        internal static string Label {get{return Ui.T("清空回收站","清空資源回收筒","Empty Recycle Bin");}}
        internal static bool Full {get;private set;}
        internal static event Action Changed;
        static bool reading,busy;
        static int generation;

        internal static Info Read()
        {
            var info=new Info {Size=Marshal.SizeOf(typeof(Info))};
            try {if(SHQueryRecycleBin(null,ref info)==0 && info.Bytes>=0)return info;}
            catch(ExternalException){}
            return new Info{Count=-1};
        }
        internal static async void Refresh(bool force=false)
        {
            if(busy || (reading && !force))return;
            reading=true;
            int id=++generation;
            var info=await Task.Run((Func<Info>)Read);
            if(id!=generation)return;
            reading=false;
            if(info.Count<0 || Full==(info.Count>0))return;
            Full=info.Count>0;
            if(Changed!=null)Changed();
        }

        internal static StackPanel Panel()
        {
            return Confirmation(Read,Start);
        }
        internal static StackPanel Confirmation(Func<Info> query,Action<Info> accept)
        {
            var panel=new StackPanel{Width=Ui.IsEnglish?356:312,Height=Ui.IsEnglish?138:125};
            var heading=new DockPanel{Height=46};
            var icon=new Image{Width=42,Height=42,Source=BinArt.Get(Full)};
            icon.Margin=new Thickness(0,0,12,0);
            heading.Children.Add(icon);
            var title=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            title.Children.Add(new TextBlock{Text=Label+Ui.T("？","？","?"),FontSize=15,FontWeight=FontWeights.SemiBold});
            var summary=new TextBlock{Text=Ui.T("正在检查…","正在檢查…","Checking…"),FontSize=12.5,
                Foreground=Icons.B("#D7DEEDFF"),Margin=new Thickness(0,3,0,0)};
            title.Children.Add(summary);
            heading.Children.Add(title);
            panel.Children.Add(heading);
            var detail=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=12.5,Height=Ui.IsEnglish?42:29,Margin=new Thickness(0,9,0,0)};
            panel.Children.Add(detail);
            Info shown=new Info{Count=-1};
            var button=StackActions.Choices(panel,Label,delegate{if(shown.Count>0)accept(shown);});
            button.IsEnabled=false;button.Opacity=.42;
            panel.Loaded+=async delegate{
                // The new button can appear directly under the menu click.
                var pause=Task.Delay((int)GetDoubleClickTime());
                var info=await Task.Run(query);
                if(!panel.IsLoaded)return;
                if(info.Count>=0)icon.Source=BinArt.Get(info.Count>0);
                if(busy || info.Count<=0){
                    summary.Text=busy?Ui.T("正在清空…","正在清空…","Emptying…"):
                        info.Count==0?Ui.T("回收站已空","資源回收筒已空","The Recycle Bin is empty"):
                        Ui.T("暂时无法读取回收站","暫時無法讀取資源回收筒","Could not read the Recycle Bin");
                    return;
                }
                summary.Text=Ui.F("所有驱动器，共 {0:N0} 项","所有磁碟機，共 {0:N0} 項",
                    info.Count==1?"1 item across all drives":"{0:N0} items across all drives",info.Count);
                detail.Text=Ui.T("所有项目将被永久删除，此操作无法撤销。",
                    "所有項目將永久刪除，此操作無法復原。",
                    "All items in the Recycle Bin will be permanently deleted. This cannot be undone.");
                await pause;
                if(!panel.IsLoaded || busy)return;
                shown=info;
                button.IsEnabled=true;button.Opacity=1;
            };
            return panel;
        }

        // Recheck the summary immediately before the confirmed, all-drive operation.
        internal static bool Matches(Info shown,Info now)
        {
            return shown.Count>0 && shown.Count==now.Count && shown.Bytes==now.Bytes;
        }
        static void Start(Info shown)
        {
            if(busy)return;
            busy=true;generation++;reading=false;
            var ui=Application.Current.Dispatcher;
            var thread=new Thread(new ThreadStart(delegate{
                bool changed=false,ok=false;
                try {
                    var now=Read();
                    changed=!Matches(shown,now);
                    const uint AlreadyConfirmed=1; // SHERB_NOCONFIRMATION. Keep Shell progress and cancellation.
                    ok=now.Count==0 || (!changed && SHEmptyRecycleBin(IntPtr.Zero,null,AlreadyConfirmed)==0 && Read().Count==0);
                } catch(ExternalException){}
                if(ui.HasShutdownStarted)return;
                ui.BeginInvoke(new Action(delegate{
                    busy=false;Refresh(true);
                    if(!ok)MessageBox.Show(changed?
                        Ui.T("回收站状态已变化，请重新确认。","資源回收筒狀態已變更，請重新確認。","The Recycle Bin changed. Please review it again."):
                        Ui.T("回收站未完全清空，请检查剩余项目。","資源回收筒未完全清空，請檢查剩餘項目。","The Recycle Bin was not fully emptied. Check the remaining items."),
                        "LumaDock",MessageBoxButton.OK,MessageBoxImage.Information);
                }));
            }));
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
    }
}

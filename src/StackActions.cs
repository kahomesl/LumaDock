using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LumaDock
{
    // A virtual Shell entry has no backing file. For a shortcut always pass
    // the path of the link itself, never the application used for its icon.
    internal static class StackActions
    {
        internal static void Show(Window owner,Point point,string path,Action open,Action<Commands> extra=null)
        {
            ShowPanel(owner,point,Menu(owner,point,path,open,extra),7);
        }
        internal static Commands Menu(Window owner,Point point,string path,Action open,Action<Commands> extra=null)
        {
            var menu=new Commands{Width=Ui.IsEnglish?202:177};
            menu.Add(Ui.T("打开","開啟","Open"),open);
            if(extra!=null)extra(menu);
            if(path==SystemTools.RecycleBin) {
                menu.Rule();
                menu.Add(EmptyBin.Label+"…",()=>ShowPanel(owner,point,EmptyBin.Panel(),17),false,true);
            } else if(!SystemTools.IsTool(path) && DeskZone.Local(path)){
                menu.Rule();
                menu.Add(Ui.T("移到回收站","移到資源回收筒","Move to Recycle Bin"),
                    ()=>Confirm(owner,point,path),false,true);
            }
            return menu;
        }
        static void ShowPanel(Window owner,Point position,FrameworkElement content,int padding)
        {
            if(!owner.IsVisible)return;
            var dock=owner as DockWindow;
            if(dock!=null){dock.BinPanel(content,padding);return;}
            var area=Display.WorkArea;
            double height=content.Height+2*padding+30;
            bool down=area.Bottom-position.Y>=height || position.Y<area.Top+area.Height*.5;
            double edge=down?Math.Max(area.Top,Math.Min(position.Y,area.Bottom-height)):
                Math.Min(area.Bottom,Math.Max(position.Y,area.Top+height));
            var popup=new Flyout(content,position.X,edge,padding,down);
            var stack=owner as FolderStack;
            if(stack!=null)stack.OwnPanel(popup);
            else popup.Owner=owner;
            popup.Show();popup.Activate();
        }

        static Button Choice(string title,bool danger,Action action)
        {
            var idle=Icons.B(danger?"#FFCB4148":"#36FFFFFF");
            var hover=Icons.B(danger?"#FFDE4C52":"#55FFFFFF");
            var b=ControlCenter.Button(title,new TextBlock{Text=title,Foreground=Brushes.White,FontSize=13,
                FontWeight=FontWeights.SemiBold,HorizontalAlignment=HorizontalAlignment.Center,
                VerticalAlignment=VerticalAlignment.Center},action);
            var face=(Border)b.Content;
            b.Height=34;b.ToolTip=null;face.CornerRadius=new CornerRadius(11);face.Background=idle;
            b.MouseEnter+=delegate{face.Background=hover;};
            b.MouseLeave+=delegate{face.Background=idle;};
            return b;
        }
        static string Stamp(string path)
        {
            try{
                if(!RecycleItem.CanOffer(path))return null;
                var attrs=File.GetAttributes(path);
                FileSystemInfo item=(attrs&FileAttributes.Directory)!=0?(FileSystemInfo)new DirectoryInfo(path):new FileInfo(path);
                return item.CreationTimeUtc.Ticks+"|"+item.LastWriteTimeUtc.Ticks+"|"+(item is FileInfo?((FileInfo)item).Length:-1);
            }catch(Exception){return null;}
        }
        static void Failed()
        {
            MessageBox.Show(Ui.T("无法安全地移到回收站。请检查项目是否已更改、正在使用或不支持回收。",
                "無法安全地移到資源回收筒。請確認項目是否已變更、正在使用或不支援回收。",
                "This item could not be recycled safely. It may have changed, be in use or not support recycling."),
                "LumaDock",MessageBoxButton.OK,MessageBoxImage.Information);
        }

        internal static void Confirm(Window owner,Point point,string path)
        {
            if(SystemTools.IsTool(path) || !DeskZone.Local(path))return;
            string stamp=Stamp(path);
            if(stamp==null){Failed();return;}
            string ext=Path.GetExtension(path).ToLowerInvariant();
            bool folder=Directory.Exists(path);
            bool link=!folder && (ext==".lnk" || ext==".url" || ext==".appref-ms" || ext==".website");
            string label=Ui.T("移到回收站","移到資源回收筒","Move to Recycle Bin");
            var panel=new StackPanel{Width=Ui.IsEnglish?356:320,Height=184};
            var heading=new DockPanel{Height=46};
            var icon=StackArt.Tile(path,40);
            icon.Margin=new Thickness(0,0,11,0);
            heading.Children.Add(icon);
            var title=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            title.Children.Add(new TextBlock{Text=label+Ui.T("？","？","?"),FontWeight=FontWeights.SemiBold,FontSize=15});
            title.Children.Add(new TextBlock{Text=Path.GetFileName(path),ToolTip=path,FontSize=13,Margin=new Thickness(0,3,0,0),
                TextTrimming=TextTrimming.CharacterEllipsis});
            heading.Children.Add(title);
            panel.Children.Add(heading);
            panel.Children.Add(new TextBlock{Text=Path.GetDirectoryName(path),ToolTip=path,Foreground=Icons.B("#D7DEEDFF"),
                Margin=new Thickness(0,7,0,0),FontSize=11.5,Height=36,TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis});
            string detail=link?Ui.T("只移除这个快捷方式，目标程序或文件会保留。","只移除此捷徑，保留目標程式或檔案。","Only this shortcut will be recycled. Its target will stay in place."):
                folder?Ui.T("原文件夹和其中的所有内容都将移到回收站。","原始資料夾和所有內容都將移到資源回收筒。","The original folder and everything inside it will be recycled."):
                Ui.T("这会从原位置移除文件。可在回收站还原。","這會移除原位置的檔案，可在資源回收筒還原。","The original file will leave this folder. You can restore it from the Recycle Bin.");
            panel.Children.Add(new TextBlock{Text=detail,TextWrapping=TextWrapping.Wrap,FontSize=12.5,Height=51});
            Choices(panel,label,delegate{
                if(Stamp(path)!=stamp){Failed();return;}
                Recycle(path);
            });
            ShowPanel(owner,point,panel,17);
        }

        internal static Button Choices(StackPanel panel,string label,Action confirmed)
        {
            var buttons=new Grid{Margin=new Thickness(0,6,0,0)};
            buttons.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(.7,GridUnitType.Star)});
            buttons.ColumnDefinitions.Add(new ColumnDefinition());
            var cancel=Choice(Ui.T("取消","取消","Cancel"),false,delegate{
                var w=Window.GetWindow(panel);
                if(w!=null && w.IsVisible)w.Close();
            });
            cancel.Margin=new Thickness(0,0,9,0);
            var accept=Choice(label,true,delegate{
                var w=Window.GetWindow(panel);
                if(w==null || !w.IsVisible)return;
                w.Close();
                confirmed();
            });
            Grid.SetColumn(accept,1);
            buttons.Children.Add(cancel);buttons.Children.Add(accept);
            panel.Children.Add(buttons);
            return accept;
        }

        static void Recycle(string path)
        {
            var app=Application.Current;
            var thread=new Thread(new ThreadStart(delegate{
                bool success=false;
                try {success=RecycleItem.TryRecycle(path);}catch(Exception){}
                if(app.Dispatcher.HasShutdownStarted)return;
                app.Dispatcher.BeginInvoke(new Action(delegate{
                    if(!success){Failed();return;}
                    EmptyBin.Refresh(true);
                    foreach(var window in app.Windows.OfType<ZoneWindow>().ToArray())window.Forget(path);
                    FolderStack.Forget(path);
                }));
            }));
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
    }
}

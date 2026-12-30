using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace LumaDock
{
    internal sealed partial class DockWindow
    {
        StackBoard board;
        internal Rect BoardArea {
            get {
                var work=Display.WorkArea;
                double top=Math.Max(work.Top,layout.ShowMenu?32:0)+14;
                double bottom=Math.Min(work.Bottom,BottomEdge()-strip.PlateHeight-Strip.Gap)-14;
                return new Rect(work.X+14,top,Math.Max(120,work.Width-28),Math.Max(120,bottom-top));
            }
        }
        internal void BoardWarning(bool save)
        {
            Alert(Ui.T("桌面整理","桌面整理","Desktop Stacks"),save?
                Ui.T("未能保存分区布局。","無法儲存分區佈局。","Couldn't save the desktop layout."):
                Ui.T("暂时无法接管桌面图标，已保留原桌面。","暫時無法接管桌面圖示，已保留原桌面。","The original desktop is still available. Stacks could not start."),true);
        }
        void StackSettings(double x,bool top)
        {
            var menu=new Commands{Width=Ui.IsEnglish?253:222};
            board.FillMenu(menu);
            Panel(menu,"stacks",x,8,top);
        }
    }

    internal sealed class StackBoard : IDisposable
    {
        readonly string config;
        internal readonly DockWindow Dock;
        internal readonly DeskPreferences Prefs;
        internal readonly List<ZoneWindow> Zones=new List<ZoneWindow>();
        internal Rect Work {get;private set;}
        internal Rect Free {get{
            var r=Work;
            if(shelf!=null)r.Width=Math.Max(100,r.Width-shelf.CardWidth-12);
            return r;
        }}
        double scale;
        DeskSource source;
        DeskShelf shelf;
        DeskGroup[] groups;
        DateTime day;
        bool disposed,failed;
        internal StackBoard(DockWindow dock,string settings=null)
        {
            Dock=dock;
            config=settings??Path.Combine(Layout.Folder,"desktop-stacks.json");
            Prefs=DeskPreferences.Read(config);
            Work=dock.BoardArea;scale=Display.Scale;
            day=DateTime.Today;
            Start();
        }
        internal void Save(){if(!Prefs.Write(config))Dock.BoardWarning(true);}
        internal static string DesktopPath {get{return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);}}
        void Start()
        {
            if(!Prefs.Enabled || disposed)return;
            foreach(var item in Prefs.Zones)ShowZone(item);
            if(Prefs.Stacks)Watch();
        }
        void Watch()
        {
            if(source!=null || disposed)return;
            var roots=new[]{DesktopPath,Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)}
                .Where(p=>!String.IsNullOrEmpty(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if(roots.Length==0 || roots.Any(path=>!DeskZone.Local(path))){Fail();return;}
            source=new DeskSource(roots,true,Apply);
        }
        void Fail()
        {
            StopShelf();
            failed=true;
            Dock.BoardWarning(false);
        }
        void Apply(DeskGroup[] data)
        {
            if(disposed || !Prefs.Enabled || !Prefs.Stacks)return;
            if(data==null){Fail();return;}
            groups=data;
            if(shelf==null)shelf=new DeskShelf(this);
            RefreshShelf();
            if(!shelf.IsVisible)shelf.Show();
            if(!IconGuard.Hide()){Fail();return;}
            failed=false;
        }
        void RefreshShelf(bool arrangeZones=true)
        {
            if(shelf==null)return;
            double previous=shelf.CardWidth;
            shelf.Fill(Prefs.View(groups));
            if(arrangeZones && previous!=shelf.CardWidth)foreach(var window in Zones)window.ArrangeZone();
        }
        // Only UI references change. Commit the rules before rebuilding the
        // shelf so an unwritable settings file never looks like a saved drop.
        bool ChangeRules(Func<bool> change)
        {
            if(disposed || groups==null || shelf==null)return false;
            var previous=new Dictionary<string,int>(Prefs.Overrides,StringComparer.OrdinalIgnoreCase);
            var hidden=new List<int>(Prefs.Hidden);
            bool recent=Prefs.Recent;
            if(!change())return false;
            if(!Prefs.Write(config)){
                Prefs.Overrides=previous;Prefs.Hidden=hidden;Prefs.Recent=recent;
                Dock.BoardWarning(true);
                return false;
            }
            RefreshShelf();
            return true;
        }
        internal bool Assign(string path,int kind){return ChangeRules(()=>Prefs.Assign(groups,path,kind));}
        internal bool ResetItem(string path){return ChangeRules(()=>Prefs.ResetItem(path));}
        internal bool HideGroup(int kind){return ChangeRules(()=>Prefs.HideGroup(kind));}
        internal void RestoreGroups(){ChangeRules(delegate{Prefs.RestoreGroups();return true;});}
        internal void RestoreCommand(Commands menu)
        {
            if(Prefs.Hidden.Count!=0)
                menu.Add(Ui.T("恢复已删除分类","復原已刪除的分類","Restore Removed Stacks"),RestoreGroups);
        }
        internal void Tick(bool realign=false)
        {
            if(disposed || !Prefs.Enabled)return;
            Rect current=Dock.BoardArea;
            bool changed=Work!=current || scale!=Display.Scale;
            if(changed) {
                scale=Display.Scale;Work=current;
                RefreshShelf(false);
                realign=true;
            }
            if(shelf!=null) {
                IconGuard.Ensure();
                shelf.KeepOnDesktop(realign);
                if(day!=DateTime.Today){day=DateTime.Today;source.Refresh();}
            }
            foreach(var z in Zones)z.CheckLayout(changed,realign);
        }
        internal void RefreshLanguage()
        {
            RefreshShelf();
            foreach(var z in Zones)z.RefreshTitle();
        }
        void StopShelf()
        {
            IconGuard.Restore();
            if(source!=null){source.Dispose();source=null;}
            if(shelf!=null){shelf.Close();shelf=null;}
            groups=null;
            foreach(var z in Zones)z.ArrangeZone();
        }
        void Stop()
        {
            FolderStack.CloseCurrent();
            StopShelf();
            foreach(var window in Zones)window.Close();
            Zones.Clear();
        }
        public void Dispose(){disposed=true;Stop();}
        void Stacks(bool enabled)
        {
            if(!Prefs.Enabled){Prefs.Enabled=true;Prefs.Stacks=enabled;Start();}
            else {
                Prefs.Stacks=enabled;
                if(enabled)Watch();else StopShelf();
            }
            Save();
        }
        internal void Native()
        {
            Prefs.Enabled=false;
            Stop();Save();
        }
        internal void FillMenu(Commands menu)
        {
            bool active=Prefs.Enabled && Prefs.Stacks && !failed;
            menu.Add(Ui.T("自动堆叠","自動堆疊","Use Stacks"),()=>Stacks(!active),active);
            if(active){
                menu.Add(Ui.T("显示最近 7 天新增","顯示最近 7 天新增","Show Recently Added"),()=>{
                    Prefs.Recent=!Prefs.Recent;Save();RefreshShelf();
                },Prefs.Recent);
                RestoreCommand(menu);
            }
            menu.Rule();
            menu.Add(Ui.T("新建自由分区…","新增自由分區…","New Desktop Zone…"),()=>Create(null));
            menu.Add(Ui.T("映射文件夹…","對應資料夾…","Show Folder on Desktop…"),PickFolder);
            menu.Add(Ui.T("将桌面固定到 Dock","將桌面釘選到 Dock","Pin Desktop to Dock"),()=>Dock.AddStackFolder(DesktopPath));
            if(Prefs.Enabled && Zones.Count!=0) {
                menu.Add(Ui.T("重新排列分区","重新排列分區","Arrange Zones"),Arrange);
            }
            if(Prefs.Enabled) {
                menu.Rule();
                menu.Add(Ui.T("恢复 Windows 桌面","還原 Windows 桌面","Restore Windows Desktop"),Native);
            }
            else if(Prefs.Zones.Count!=0) {
                menu.Add(Ui.T("显示上次的分区","顯示上次的分區","Restore Zones"),()=>Stacks(Prefs.Stacks));
            }
        }
        void PickFolder()
        {
            // Windows' Shell folder picker returns a path without changing any files.
            object shell=null,picked=null,item=null;
            try {
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                picked=shell.GetType().InvokeMember("BrowseForFolder",System.Reflection.BindingFlags.InvokeMethod,
                    null,shell,new object[]{0,Ui.T("选择要显示的文件夹","選擇要顯示的資料夾","Choose a folder to display"),0x51,0});
                if(picked==null)return;
                item=picked.GetType().InvokeMember("Self",System.Reflection.BindingFlags.GetProperty,null,picked,null);
                var path=item.GetType().InvokeMember("Path",System.Reflection.BindingFlags.GetProperty,null,item,null) as string;
                Map(path);
            }catch(Exception){Dock.BoardWarning(true);}
            finally{
                foreach(object o in new[]{item,picked,shell})if(o!=null && System.Runtime.InteropServices.Marshal.IsComObject(o))
                    System.Runtime.InteropServices.Marshal.ReleaseComObject(o);
            }
        }
        internal void Map(string path)
        {
            if(!DeskZone.Local(path) || !Directory.Exists(path))return;
            if(!Prefs.Enabled)Stacks(false);
            var existing=Zones.Find(w=>String.Equals(w.Zone.Folder,path,StringComparison.OrdinalIgnoreCase));
            if(existing!=null){existing.Reveal();return;}
            AddZone(new DeskZone{Name=new DirectoryInfo(path).Name,Folder=path});
        }
        internal void Create(string[] paths)
        {
            Prompt(Ui.T("新建自由分区","新增自由分區","New Desktop Zone"),
                Ui.T("我的收藏","我的收藏","Favorites"),delegate(string name){
                var zone=new DeskZone{Name=name};
                if(paths!=null)zone.Add(paths);
                AddZone(zone);
            });
        }
        internal void Prompt(string title,string initial,Action<string> commit)
        {
            var name=new TextBox{Text=initial,FontSize=14,Foreground=Brushes.White,CaretBrush=Brushes.White,
                Background=Brushes.Transparent,BorderThickness=new Thickness(0),VerticalContentAlignment=VerticalAlignment.Center,MaxLength=40};
            var box=new Border{Height=36,Background=Icons.B("#5009172D"),BorderBrush=Icons.B("#AA84D7FF"),
                BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(10,0,10,0),Child=name};
            var label=new TextBlock{Text=title,FontSize=15,FontWeight=FontWeights.SemiBold,Margin=new Thickness(1,0,0,11)};
            var ok=new Border{CornerRadius=new CornerRadius(13),Cursor=Cursors.Hand,Background=Icons.B("#FF177BEB"),
                Child=new TextBlock{Text=Ui.T("完成","完成","Done"),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center},
                HorizontalAlignment=HorizontalAlignment.Right,Width=78,Height=29};
            var cancel=new TextBlock{Text=Ui.T("取消","取消","Cancel"),Cursor=Cursors.Hand,Margin=new Thickness(0,0,94,0),
                HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
            var actions=new Grid{Margin=new Thickness(0,14,0,0),Children={ok,cancel}};
            var panel=new StackPanel{Width=280,Height=114,Children={label,box,actions}};
            var w=new Flyout(panel,Work.Left+Work.Width*.5,Work.Top+Work.Height*.4,17,true);
            Action done=delegate{
                string value=name.Text.Trim();
                if(value.Length==0 || !w.IsVisible || disposed)return;
                w.Close();commit(value);
            };
            ok.MouseLeftButtonUp+=delegate{done();};
            cancel.MouseLeftButtonUp+=delegate{w.Close();};
            name.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;done();}};
            w.Loaded+=delegate{name.Focus();name.SelectAll();};
            w.Show();w.Activate();
        }
        void AddZone(DeskZone item)
        {
            if(!Prefs.Enabled)Stacks(false);
            ArrangeAt(item,Zones.Count);
            Prefs.Zones.Add(item);
            ShowZone(item);
            Save();
        }
        void ShowZone(DeskZone item)
        {
            var window=new ZoneWindow(this,item);
            Zones.Add(window);
            window.Show();
        }
        void ArrangeAt(DeskZone item,int index)
        {
            var area=Free;
            double width=Math.Min(area.Width,334),height=Math.Min(area.Height,268);
            int cols=Math.Max(1,(int)((area.Width+12)/(width+12)));
            int rows=Math.Max(1,(int)((area.Height+12)/(height+12)));
            double shift=20*(index/(cols*rows)%5);
            item.Width=width;item.Height=height;
            item.Remember(area,new Rect(area.Left+(index%cols)*(width+12)+shift,area.Top+(index/cols%rows)*(height+12)+shift,width,height));
        }
        void Arrange()
        {
            for(int i=0;i<Zones.Count;i++) {ArrangeAt(Zones[i].Zone,i);Zones[i].ArrangeZone();}
            Save();
        }
        internal void Remove(ZoneWindow zone)
        {
            Prefs.Zones.Remove(zone.Zone);
            Zones.Remove(zone);zone.Close();Save();
        }
    }
}

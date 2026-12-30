using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using UI=LumaDock.ControlCenter;

namespace LumaDock
{
    [DataContract]
    internal sealed class WidgetLayout
    {
        static readonly string FileName=Path.Combine(Layout.Folder,"widgets.json");
        [DataMember]internal bool Island=true;
        // Location requests are opt-in for each installation.
        [DataMember]internal int Mask=11;
        [DataMember]internal string City="";
        [DataMember]internal double[] Positions;
        internal bool Enabled(int kind){return (Mask&(1<<kind))!=0;}
        internal void Reset(){Positions=null;}
        internal void Move(int kind,Point p)
        {
            if(Positions==null){Positions=new double[10];for(int i=0;i<10;i++)Positions[i]=-1;}
            Positions[kind*2]=Math.Max(0,Math.Min(1,p.X));
            Positions[kind*2+1]=Math.Max(0,Math.Min(1,p.Y));
        }
        internal Point? Anchor(int kind)
        {
            if(Positions==null)return null;
            double x=Positions[kind*2],y=Positions[kind*2+1];
            if(x>=0 && x<=1 && y>=0 && y<=1)return new Point(x,y);
            return null;
        }
        internal static WidgetLayout Read(string path=null)
        {
            try{
                path=path??FileName;
                if(File.Exists(path) && new FileInfo(path).Length<8192)
                    using(var file=File.OpenRead(path)){
                        var state=(WidgetLayout)new DataContractJsonSerializer(typeof(WidgetLayout)).ReadObject(file);
                        if(state!=null && state.City!=null && state.City.Length<=48 &&
                            (state.Positions==null || state.Positions.Length==10))return state;
                    }
            }catch(Exception){}
            return new WidgetLayout();
        }
        internal bool Write(string path=null)
        {
            try{
                path=path??FileName;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using(var file=File.Create(path+".tmp"))new DataContractJsonSerializer(typeof(WidgetLayout)).WriteObject(file,this);
                if(File.Exists(path))File.Replace(path+".tmp",path,null);else File.Move(path+".tmp",path);
                return true;
            }catch(Exception){return false;}
        }
    }

    internal sealed partial class DockWindow
    {
        readonly WidgetLayout widgets=WidgetLayout.Read();
        readonly WidgetSurface[] tiles=new WidgetSurface[5];
        void CloseWidgets()
        {
            for(int i=0;i<tiles.Length;i++)if(tiles[i]!=null){tiles[i].Close();tiles[i]=null;}
        }
        void ResetWidgets()
        {
            CloseWidgets();RefreshWidgets();
        }
        void RefreshWidgets()
        {
            if(board==null || closed)return;
            MediaTile.Watch(!full && (widgets.Enabled(3) || layout.ShowMenu && widgets.Island));
            if(full){
                foreach(var tile in tiles)if(tile!=null && tile.IsVisible)tile.Hide();
                return;
            }
            var area=BoardArea;
            double right=board.Free.Right;
            foreach(var zone in board.Zones){
                var box=zone.Box;
                if(box.Right>right-248 && box.Left>area.Left+520)right=Math.Min(right,box.Left-12);
            }
            if(right>area.Left+260 && right<area.Right)area.Width=right-area.Left;
            double height=(widgets.Enabled(1)?218:0)+(widgets.Enabled(2)?164:0)+(widgets.Enabled(3)?114:0)+(widgets.Enabled(4)?100:0);
            double scale=Math.Min(1,Math.Min(area.Width/520,area.Height/Math.Max(height,150)));
            // Default column sits immediately beside the desktop stacks. User
            // placements are fractions of the usable space, including after DPI changes.
            double y=area.Top;
            for(int i=0;i<tiles.Length;i++){
                if(!widgets.Enabled(i)){
                    if(tiles[i]!=null){tiles[i].Close();tiles[i]=null;}
                    continue;
                }
                if(tiles[i]==null){
                    int index=i;
                    tiles[i]=new WidgetSurface(board,i,widgets.City,
                        ()=>WidgetSettings(menuBar!=null?Display.Width/2:Width/2,menuBar!=null),
                        p=>{widgets.Move(index,p);SaveWidgets();});
                }
                y=tiles[i].ArrangeCard(area,widgets.Anchor(i),y,scale);
            }
        }
        void SaveWidgets()
        {
            if(!widgets.Write())Alert("LumaDock",Ui.T("无法保存小组件设置","無法儲存小工具設定","Could not save widget settings"),true);
        }
        void WidgetSettings(double x,bool top)
        {
            var panel=new WidgetPanel(widgets,layout.ShowMenu,delegate(int item){
                if(item<0){
                    if(!layout.ShowMenu){layout.ShowMenu=true;layout.Save();}
                    if(menuBar!=null){menuBar.Close();menuBar=null;}
                    UpdateDesktop();
                }else if(item==5){
                    if(tiles[2]!=null){tiles[2].Close();tiles[2]=null;}
                }
                SaveWidgets();RefreshWidgets();
            });
            Panel(panel,"widgets",x,14,top);
        }
    }

    internal sealed class WidgetPanel : Grid
    {
        readonly WidgetLayout layout;
        readonly Action<int> changed;
        internal WidgetPanel(WidgetLayout layout,bool menu,Action<int> changed)
        {
            this.layout=layout;this.changed=changed;
            Width=338;Height=429;
            var title=UI.Label(Ui.T("灵动岛与小组件","動態島與小工具","Island & Widgets"),18);
            title.FontWeight=FontWeights.SemiBold;
            UI.Place(this,title,8,0,246,31);
            var text=UI.Label(Ui.T("重排","重排","Reset"),12);text.TextAlignment=TextAlignment.Center;
            UI.Place(this,UI.Button(Ui.T("恢复默认位置","復原預設位置","Reset positions"),text,
                ()=>{layout.Reset();changed(6);},true),260,0,72,31);
            Switch(-1,menu && layout.Island,"\uE91B","#8A68EE",Ui.T("顶部灵动岛","頂端動態島","Dynamic Island"));
            Switch(0,layout.Enabled(0),"\uE823","#3387ED",Ui.T("桌面时钟","桌面時鐘","Clock"));
            Switch(1,layout.Enabled(1),"\uE787","#E05668",Ui.T("日历","日曆","Calendar"));
            Switch(2,layout.Enabled(2),"\uE706","#DF9022",Ui.T("天气","天氣","Weather"));
            Switch(3,layout.Enabled(3),"\uE8D6","#BC56AE",Ui.T("音乐播放","音樂播放","Now Playing"));
            Switch(4,layout.Enabled(4),"\uE9D9","#189C85",Ui.T("系统性能","系統效能","System Performance"));
            string hint=Ui.T("留空使用系统位置","留空使用系統位置","Leave blank for device location");
            var entry=new TextBox{Text=layout.City,MaxLength=48,FontSize=13,FontFamily=Ui.Font,Padding=new Thickness(5,0,0,0),
                BorderThickness=new Thickness(0),Background=Brushes.Transparent,Foreground=Brushes.White,
                CaretBrush=Brushes.White,VerticalContentAlignment=VerticalAlignment.Center};
            var empty=UI.Label(hint,12);empty.Opacity=.58;empty.IsHitTestVisible=false;
            empty.Margin=new Thickness(7,0,0,0);
            Action paint=()=>empty.Visibility=entry.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            paint();entry.TextChanged+=delegate{paint();};
            UI.Place(this,UI.Label(Ui.T("天气城市","天氣城市","Weather city"),12),8,313,260,22);
            UI.Place(this,new Border{Background=Icons.B("#40020710"),CornerRadius=new CornerRadius(10),
                Child=new Grid{Children={entry,empty}}},5,339,242,34);
            var apply=UI.Label(Ui.T("应用","套用","Apply"),12);
            apply.TextAlignment=TextAlignment.Center;
            Action confirm=()=>{
                layout.City=entry.Text.Trim();
                changed(5);
                apply.Text=Ui.T("已保存","已儲存","Saved");
            };
            entry.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;confirm();}};
            entry.TextChanged+=delegate{apply.Text=Ui.T("应用","套用","Apply");};
            UI.Place(this,UI.Button(hint,apply,confirm),254,339,79,34);
            var note=UI.Label(Ui.T("拖动组件可调整位置。开启天气后，每 30 分钟向 Open-Meteo 发送大致坐标或所填城市。",
                "拖曳小工具可調整位置。開啟天氣後，每 30 分鐘向 Open-Meteo 傳送概略座標或所填城市。",
                "Drag widgets to move. Weather sends rounded coordinates or your city to Open-Meteo every 30 minutes."),11.5);
            note.Opacity=.73;note.TextWrapping=TextWrapping.Wrap;
            UI.Place(this,note,8,367,321,60);
        }
        void Switch(int index,bool active,string glyph,string color,string name)
        {
            var line=new Grid{Width=326,Height=39};
            UI.Place(line,new Border{CornerRadius=new CornerRadius(7),Background=Icons.B(color),Child=UI.Icon(glyph,15)},7,6,27,27);
            UI.Place(line,UI.Label(name,13.5),46,3,211,33);
            var thumb=new TranslateTransform(active?17:0,0);
            var knob=new Border{Background=Brushes.White,CornerRadius=new CornerRadius(10),Width=17,Height=17,
                HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(2,0,0,0),RenderTransform=thumb};
            var track=new Border{CornerRadius=new CornerRadius(12),Child=knob};
            var enabled=Icons.B("#358BFF");var disabled=Icons.B("#52D1D7E3");
            track.Background=active?enabled:disabled;
            UI.Place(line,track,278,9,38,21);
            var item=UI.Button(name,line,delegate{
                active=!active;
                if(index<0)layout.Island=active;
                else if(active)layout.Mask|=1<<index;
                else layout.Mask&=~(1<<index);
                track.Background=active?enabled:disabled;
                double target=active?17:0,start=thumb.X;
                thumb.X=target;
                if(SystemParameters.ClientAreaAnimation)thumb.BeginAnimation(TranslateTransform.XProperty,
                    new DoubleAnimation(start,target,TimeSpan.FromMilliseconds(160)){FillBehavior=FillBehavior.Stop,EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
                changed(index);
            },true);
            UI.Place(this,new Border{CornerRadius=new CornerRadius(12),Background=Icons.B("#18FFFFFF"),Child=item},
                4,38+46*(index+1),330,41);
        }
    }
}

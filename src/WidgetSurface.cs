using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using UI=LumaDock.ControlCenter;

namespace LumaDock
{
    internal sealed class MonthTile : Grid
    {
        readonly bool small;
        DateTime displayed,today;
        internal MonthTile(bool small)
        {
            this.small=small;
            Width=small?74:220;Height=small?67:184;
            Refresh();
        }
        internal void Refresh()
        {
            if(today==DateTime.Today)return;
            today=DateTime.Today;Month(today);
        }
        void Month(DateTime date)
        {
            displayed=new DateTime(date.Year,date.Month,1);
            Children.Clear();
            var title=UI.Label(date.ToString(small?(Ui.IsEnglish?"MMM  dd":"M月d日"):(Ui.IsEnglish?"MMMM yyyy":"yyyy年 M月"),Ui.Culture),small?11:15);
            title.FontWeight=FontWeights.Bold;
            UI.Place(this,title,small?1:4,0,small?72:144,small?15:26);
            if(!small){
                UI.Place(this,UI.Button(Ui.T("上个月","上個月","Previous month"),UI.Icon("\uE76B",11),()=>Month(displayed.AddMonths(-1)),true),146,0,23,24);
                UI.Place(this,UI.Button(Ui.T("今天","今天","Today"),UI.Icon("\uE787",13),()=>Month(DateTime.Today),true),170,0,23,24);
                UI.Place(this,UI.Button(Ui.T("下个月","下個月","Next month"),UI.Icon("\uE76C",11),()=>Month(displayed.AddMonths(1)),true),194,0,23,24);
                string[] days=Ui.IsEnglish?new[]{"M","T","W","T","F","S","S"}:new[]{"一","二","三","四","五","六","日"};
                for(int i=0;i<7;i++){
                    var day=UI.Label(days[i],10);day.TextAlignment=TextAlignment.Center;day.Opacity=.62;
                    UI.Place(this,day,1+i*31,28,28,20);
                }
            }
            int offset=((int)displayed.DayOfWeek+6)%7;
            int count=DateTime.DaysInMonth(date.Year,date.Month);
            for(int i=0;i<count;i++){
                int n=i+offset,col=n%7,row=n/7;
                bool mark=displayed.AddDays(i)==today;
                if(small){
                    var dot=new Border{CornerRadius=new CornerRadius(4),Background=mark?Icons.B("#6CC6FF"):Icons.B("#62FFFFFF")};
                    int s=mark?7:4;
                    UI.Place(this,dot,6+col*10-s*.5,21+row*8-s*.5,s,s);
                }else{
                    var num=UI.Label((i+1).ToString(),11.5);
                    num.HorizontalAlignment=HorizontalAlignment.Center;
                    num.Opacity=!mark && col>=5?.62:1;
                    var cell=new Border{Child=num,CornerRadius=new CornerRadius(11),
                        Background=mark?Icons.Gradient("#4AA5FF","#176FFF"):null};
                    UI.Place(this,cell,4+col*31,49+row*22,22,22);
                }
            }
        }
    }

    internal sealed class WidgetSurface : DeskSurface
    {
        readonly int kind;
        readonly Action<Point> save;
        readonly FrameworkElement tile;
        readonly TextBlock day,time,date;
        readonly double w,h;
        Point start;
        Rect bounds,original;
        bool pressed,drag;
        string stamp;
        internal WidgetSurface(StackBoard board,int kind,string city,Action edit,Action<Point> save)
            :base(board,true,kind==0)
        {
            this.kind=kind;this.save=save;
            Title="LumaDock.Widget."+kind;
            w=248;
            if(kind==0){
                day=UI.Label("",22);time=UI.Label("",46);date=UI.Label("",14);
                day.FontFamily=new FontFamily("Georgia, KaiTi, Microsoft YaHei UI");
                day.FontWeight=FontWeights.Bold;day.FontStyle=FontStyles.Italic;
                time.FontFamily=new FontFamily("Segoe UI Variable Display, Segoe UI");time.FontWeight=FontWeights.Bold;
                System.Windows.Documents.Typography.SetNumeralAlignment(time,FontNumeralAlignment.Tabular);
                foreach(var line in new[]{day,time,date}){line.TextAlignment=TextAlignment.Center;line.HorizontalAlignment=HorizontalAlignment.Center;}
                time.Margin=new Thickness(0,-9,0,-5);
                tile=new StackPanel{Children={day,time,date},Width=224,Background=Icons.B("#01000000"),
                    Effect=new DropShadowEffect{BlurRadius=13,ShadowDepth=1.5,Opacity=.82,Color=Colors.Black}};
                h=114;
            } else if(kind==1){tile=new MonthTile(false);h=206;}
            else if(kind==2){tile=new WeatherTile(city,edit);h=152;}
            else if(kind==3){tile=new MediaTile(false);h=102;}
            else{tile=new PerformanceTile();h=88;}
            var box=new Viewbox{Child=tile,StretchDirection=StretchDirection.DownOnly,Margin=new Thickness(4)};
            content.Children.Add(box);
            MouseRightButtonUp+=(s,e)=>{e.Handled=true;edit();};
            PreviewMouseLeftButtonDown+=(s,e)=>{
                pressed=true;drag=false;
                start=PointToScreen(e.GetPosition(this));original=Box;
            };
            PreviewMouseMove+=MoveTile;
            PreviewMouseLeftButtonUp+=(s,e)=>{
                pressed=false;
                if(!drag)return;
                e.Handled=true;
                drag=false;ReleaseMouseCapture();
                save(new Point((Box.Left-bounds.Left)/Math.Max(1,bounds.Width-Box.Width),
                    (Box.Top-bounds.Top)/Math.Max(1,bounds.Height-Box.Height)));
            };
            LostMouseCapture+=delegate{if(drag){drag=false;pressed=false;Frame(original);}};
            MouseLeave+=delegate{if(!drag)pressed=false;};
        }
        void MoveTile(object sender,MouseEventArgs e)
        {
            if(!pressed || e.LeftButton!=MouseButtonState.Pressed)return;
            var diff=(PointToScreen(e.GetPosition(this))-start)/Display.Scale;
            if(!drag){
                if(diff.Length<6 || !CaptureMouse())return;
                drag=true;
            }
            e.Handled=true;
            Frame(new Rect(Math.Max(bounds.Left,Math.Min(bounds.Right-Box.Width,original.Left+diff.X)),
                Math.Max(bounds.Top,Math.Min(bounds.Bottom-Box.Height,original.Top+diff.Y)),Box.Width,Box.Height));
        }
        protected override void InterruptLayout()
        {
            if(IsMouseCaptured)ReleaseMouseCapture();
            pressed=drag=false;
        }
        internal double ArrangeCard(Rect area,Point? point,double y,double scale)
        {
            if(drag)return y;
            bounds=area;
            double width=w*scale,height=h*scale;
            double x=kind==0?Math.Min(area.Right-width,(Display.Width-width)*.5):area.Right-width;
            double top=kind==0?area.Bottom-height-10:kind==3?area.Bottom-height:y;
            if(point.HasValue){
                x=area.Left+(area.Width-width)*point.Value.X;
                top=area.Top+(area.Height-height)*point.Value.Y;
            }
            var rect=new Rect(Math.Round(Math.Max(area.Left,Math.Min(area.Right-width,x))),
                Math.Round(Math.Max(area.Top,Math.Min(area.Bottom-height,top))),Math.Round(width),Math.Round(height));
            if(rect!=Box)Frame(rect);
            if(!IsVisible)Show();
            KeepOnDesktop();
            if(kind==0){
                var now=DateTime.Now;string value=now.ToString("HH:mm");
                if(stamp!=value){
                    stamp=time.Text=value;day.Text=now.ToString("dddd",Ui.Culture);
                    date.Text=now.ToString(Ui.IsEnglish?"d MMMM":"M月d日",Ui.Culture);
                }
            }else if(kind==1)((MonthTile)tile).Refresh();
            else if(kind==2)((WeatherTile)tile).Refresh();
            else if(kind==3)((MediaTile)tile).Refresh();
            else ((PerformanceTile)tile).Refresh();
            return kind==0 || kind==3 || point.HasValue ? y:y+height+12*scale;
        }
    }
}
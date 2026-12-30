using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Windows.Devices.Geolocation;
using UI=LumaDock.ControlCenter;

namespace LumaDock
{
    internal sealed class WeatherTile : Grid
    {
#pragma warning disable 0649 // Forecast DTOs are populated by DataContractJsonSerializer.
        [DataContract] sealed class Cities { [DataMember] public Place[] results; }
        [DataContract] sealed class Place {
            [DataMember] public string name;
            [DataMember(IsRequired=true)] public double latitude,longitude;
        }
        [DataContract] sealed class Forecast {
            [DataMember] public int utc_offset_seconds;
            [DataMember] public Now current;
            [DataMember] public Hours hourly;
            public string city;
        }
        [DataContract] sealed class Now {
            [DataMember] public long time;
            [DataMember] public double? temperature_2m;
            [DataMember] public int? weather_code;
            [DataMember] public int is_day;
        }
        [DataContract] sealed class Hours {
            [DataMember] public long[] time;
            [DataMember] public double?[] temperature_2m;
            [DataMember] public int?[] weather_code;
            [DataMember] public int[] is_day;
        }
#pragma warning restore 0649
        static T Read<T>(string url)
        {
            if(ServicePointManager.SecurityProtocol!=SecurityProtocolType.SystemDefault)
                ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
            var request=WebRequest.CreateHttp(url);
            request.Proxy=NetworkStatus.SystemProxy;
            request.AllowAutoRedirect=false;
            request.UseDefaultCredentials=false;
            request.Timeout=7500;request.ReadWriteTimeout=5000;
            request.CachePolicy=new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
            HttpWebResponse response;
            try {response=(HttpWebResponse)request.GetResponse();}
            catch(WebException ex){if(ex.Response!=null)ex.Response.Close();throw new IOException("Weather request failed");}
            using(var r=response)
            using(var stream=r.GetResponseStream()){
                if(r.StatusCode!=HttpStatusCode.OK || r.ContentLength>32768)throw new InvalidDataException();
                var bytes=new byte[32769];
                int n,total=0;
                while(total<bytes.Length && (n=stream.Read(bytes,total,bytes.Length-total))>0)total+=n;
                if(total==bytes.Length)throw new InvalidDataException();
                using(var data=new MemoryStream(bytes,0,total,false))
                    return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(data);
            }
        }
        static async Task<Forecast> Fetch(string city,string lang)
        {
            double lat,lon;
            if(city.Length==0){
                try{
                    var location=await DeviceAsync.Run(new Geolocator().GetGeopositionAsync(
                        TimeSpan.FromHours(1),TimeSpan.FromSeconds(12)));
                    var point=location.Coordinate.Point.Position;
                    lat=point.Latitude;lon=point.Longitude;
                }catch(Exception){return null;}
            }else{
                var matches=Read<Cities>("https://geocoding-api.open-meteo.com/v1/search?count=1&language="+lang+
                    "&name="+Uri.EscapeDataString(city));
                if(matches==null || matches.results==null || matches.results.Length==0)return null;
                var place=matches.results[0];
                lat=place.latitude;lon=place.longitude;city=place.name;
            }
            // Send only a coarse grid cell. Never store the system position or infer it from a proxy.
            const string fields="temperature_2m,weather_code,is_day";
            string coords=String.Format(CultureInfo.InvariantCulture,"latitude={0:F1}&longitude={1:F1}",lat,lon);
            var data=Read<Forecast>("https://api.open-meteo.com/v1/forecast?"+coords+"&timezone=auto&forecast_days=2"+
                "&timeformat=unixtime&current="+fields+"&hourly="+fields);
            data.city=city;
            return data;
        }

        // Recreating a card (DPI, language, visibility) must not start another lookup.
        static DateTime next;
        static string requested;
        static Task<Forecast> lookup;
        Task<Forecast> shown;
        readonly string city;
        internal bool Ready {get;private set;}
        internal string Status {get;private set;}
        internal WeatherTile(string city,Action edit)
        {
            this.city=(city??"").Trim();
            Width=220;Height=130;
            Background=Brushes.Transparent;
            Cursor=Cursors.Hand;
            ToolTip=Ui.T("设置天气位置","設定天氣位置","Set weather location");
            MouseLeftButtonUp+=(s,e)=>{e.Handled=true;edit();};
            Message("pending",Ui.T("正在获取天气…","正在取得天氣…","Getting weather…"));
        }
        internal async void Refresh()
        {
            if(lookup==null || requested!=city || (lookup.IsCompleted && DateTime.UtcNow>=next)){
                requested=city;
                next=DateTime.UtcNow.AddMinutes(30);
                string lang=Ui.IsEnglish?"en":"zh";
                lookup=Task.Run(()=>Fetch(city,lang));
            }
            if(shown==lookup)return;
            var job=shown=lookup;
            try{
                var data=await job;
                if(job!=shown)return;
                if(data!=null){Draw(data);return;}
                Message("location",city.Length==0?Ui.T("暂时无法定位","暫時無法定位","Location unavailable"):
                    Ui.T("未找到城市","找不到城市","City not found"));
            }catch(Exception){
                if(job!=shown)return;
                Message("unavailable",Ui.T("暂时无法获取天气","暫時無法取得天氣","Weather unavailable"));
            }
            if(job==lookup)next=DateTime.UtcNow.AddMinutes(5);
        }
        void Text(string text,double size,double x,double y,double w,double h,double opacity=1,TextAlignment align=TextAlignment.Center)
        {
            var label=UI.Label(text,size);
            label.Opacity=opacity;label.TextAlignment=align;
            label.FontWeight=size>=13?FontWeights.SemiBold:FontWeights.Normal;
            UI.Place(this,label,x,y,w,h);
        }
        void Footer()
        {
            Text("Open-Meteo",9,0,116,220,14,.7,TextAlignment.Right);
        }
        void Message(string state,string title)
        {
            Ready=false;Status=state;Children.Clear();
            UI.Place(this,Symbol(2,true),89,7,42,42);
            Text(title,14,0,52,220,23);
            Text(Ui.T("点此设置城市","點此設定城市","Click to set a city"),12,0,79,220,20,.76);
            Footer();
        }
        static string Temperature(double value){return Math.Round(value,MidpointRounding.AwayFromZero).ToString("0",Ui.Culture)+"°";}
        void Draw(Forecast data)
        {
            var c=data.current;var h=data.hourly;
            if(c==null || h==null || h.time==null || c.time<=0 || !c.temperature_2m.HasValue || !c.weather_code.HasValue)
                throw new InvalidDataException();
            int start=Array.FindIndex(h.time,x=>x>c.time);
            if(start<0 || start+5>h.time.Length || start+5>h.temperature_2m.Length ||
               start+5>h.weather_code.Length || start+5>h.is_day.Length)throw new InvalidDataException();
            Children.Clear();
            UI.Place(this,Symbol(c.weather_code.Value,c.is_day==1),0,3,43,43);
            Text(Temperature(c.temperature_2m.Value),31,43,1,78,47,1,TextAlignment.Left);
            Text(String.IsNullOrEmpty(data.city)?Ui.T("我的位置","我的位置","My location"):data.city,
                13,121,4,99,21,1,TextAlignment.Right);
            Text(Condition(c.weather_code.Value),11.5,111,26,109,18,.79,TextAlignment.Right);
            UI.Place(this,new Border{Background=Icons.B("#30FFFFFF")},3,51,214,1);
            for(int i=0;i<5;i++){
                int j=start+i,x=i*44;
                var local=DateTimeOffset.FromUnixTimeSeconds(h.time[j]).AddSeconds(data.utc_offset_seconds);
                Text(local.ToString("HH:mm",CultureInfo.InvariantCulture),10.5,x,55,44,17,.77);
                if(h.weather_code[j].HasValue)UI.Place(this,Symbol(h.weather_code[j].Value,h.is_day[j]==1),x+11,72,22,22);
                Text(h.temperature_2m[j].HasValue?Temperature(h.temperature_2m[j].Value):"—",12,x,95,44,19);
            }
            Footer();Ready=true;Status="ready";
        }
        static string Condition(int code)
        {
            if(code==0)return Ui.T("晴","晴","Clear");
            if(code<=2)return Ui.T("多云","多雲","Partly cloudy");
            if(code==3)return Ui.T("阴","陰","Overcast");
            if(code<=48)return Ui.T("雾","霧","Fog");
            if(code<60)return Ui.T("毛毛雨","毛毛雨","Drizzle");
            if(code>=95)return Ui.T("雷雨","雷雨","Thunderstorms");
            if(Snow(code))return Ui.T("雪","雪","Snow");
            return code>=80?Ui.T("阵雨","陣雨","Showers"):Ui.T("雨","雨","Rain");
        }
        static bool Snow(int code){return (code>=71 && code<=77) || code==85 || code==86;}
        static Image Symbol(int code,bool day)
        {
            var drawing=new DrawingGroup();
            using(var dc=drawing.Open()){
                dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,48,48));
                if(code<3){
                    var center=code==0?new Point(24,24):new Point(30,16);
                    double radius=code==0?17:12;
                    if(day)dc.DrawEllipse(Icons.Gradient("#FFF773","#FFAF12"),null,center,radius,radius);
                    else dc.DrawGeometry(Icons.Gradient("#FFFCE2","#CCDFFF"),null,
                        new CombinedGeometry(GeometryCombineMode.Exclude,new EllipseGeometry(center,radius,radius),
                            new EllipseGeometry(new Point(center.X+radius*.55,center.Y-radius*.45),radius*.93,radius*.93)));
                }
                if(code>0){
                    dc.PushTransform(new TranslateTransform(0,code<=3?5:-3));
                    dc.DrawGeometry(Icons.Gradient("#FFFFFF","#B7CBE5"),null,Geometry.Parse(
                        "M12,34 C0,34 0,18 12,17 C15,3 35,4 36,18 C48,18 48,34 36,34 Z"));
                    dc.Pop();
                }
                if(code>=95)dc.DrawGeometry(Icons.B("#FFDD53"),null,Geometry.Parse("M23,27 L32,27 25,35 30,35 17,47 21,38 16,38 Z"));
                else if(code>3 && code<=48){
                    var pen=new Pen(Brushes.White,2.8);
                    dc.DrawLine(pen,new Point(9,36),new Point(39,36));
                    dc.DrawLine(pen,new Point(15,42),new Point(33,42));
                }else if(code>48){
                    var rain=new Pen(Icons.B("#62C4FF"),3.6){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                    for(int i=0;i<3;i++){
                        int x=14+i*10,y=i==1?39:35;
                        if(Snow(code))dc.DrawEllipse(Brushes.White,null,new Point(x,y+3),2.7,2.7);
                        else dc.DrawLine(rain,new Point(x+1,y),new Point(x-1,y+5));
                    }
                }
            }
            drawing.Freeze();
            return new Image{Source=new DrawingImage(drawing)};
        }
    }
}

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Windows.Controls;

namespace LumaDock
{
    // Fixture responses only. Never call Refresh, location services or the network.
    internal static class WeatherTileTests
    {
        const string sample=@"{
            ""utc_offset_seconds"":28800,
            ""current"":{""time"":54900,""temperature_2m"":-1.5,""weather_code"":0,""is_day"":0},
            ""hourly"":{""time"":[54000,57600,61200,64800,68400,72000],
              ""temperature_2m"":[99,0,1,2,null,4],""weather_code"":[3,1,95,51,71,48],""is_day"":[0,0,0,1,1,1]}}";
        static void Check(bool value){if(!value)throw new Exception("weather check failed");}
        [STAThread]static void Main()
        {
            var type=typeof(WeatherTile).GetNestedType("Forecast",BindingFlags.NonPublic);
            var draw=typeof(WeatherTile).GetMethod("Draw",BindingFlags.Instance|BindingFlags.NonPublic);
            foreach(var lang in new[]{"zh-CN","zh-TW","en-US"}){
                Ui.Use(lang);
                var w=new WeatherTile("",delegate{});
                Check(!w.Ready && w.Status=="pending");
                using(var data=new MemoryStream(Encoding.UTF8.GetBytes(sample))){
                    var response=new DataContractJsonSerializer(type).ReadObject(data);
                    draw.Invoke(w,new[]{response});
                    Check(w.Ready && w.Status=="ready" && w.Children.OfType<Image>().Count()==6);
                    string[] labels=w.Children.OfType<TextBlock>().Select(x=>x.Text).ToArray();
                    Check(labels.Contains("-2°") && !labels.Contains("99°") && labels.Contains("—"));
                    Check(labels.Contains("00:00") && labels.Contains("04:00") && !labels.Contains("23:00"));
                    Check(labels.Contains("Open-Meteo") && labels.Contains(lang=="en-US"?"My location":"我的位置"));
                    w.Measure(new System.Windows.Size(220,130));w.Arrange(new System.Windows.Rect(0,0,220,130));
                    Check(w.ActualWidth==220 && w.ActualHeight==130);
                }
            }
            Console.WriteLine("Weather tile offline checks passed in three languages.");
        }
    }
}

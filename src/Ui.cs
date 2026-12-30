using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Reflection;
using System.Windows.Media;

[assembly: AssemblyVersion("1.1.1.0")]
[assembly: AssemblyFileVersion("1.1.1.8")]
[assembly: AssemblyProduct("LumaDock")]

namespace LumaDock
{
    internal static class Ui
    {
        [DllImport("kernel32.dll")] static extern ushort GetUserDefaultUILanguage();
        static ushort lastId;
        internal static CultureInfo Culture {get;private set;}
        internal static FontFamily Font {get;private set;}
        internal static bool IsEnglish {get {return Culture.Name=="en-US";}}
        internal static bool IsTraditional {get {return Culture.Name=="zh-TW";}}
        static Ui(){Refresh();}

        // Use the Windows display language, independent of keyboard layout,
        // number formats, time zone and the language of the running application.
        internal static bool Refresh()
        {
            ushort id=GetUserDefaultUILanguage();
            if(id==lastId && Culture!=null)return false;
            lastId=id;
            string name;
            try {name=CultureInfo.GetCultureInfo(id).Name;}
            catch(CultureNotFoundException){name=CultureInfo.InstalledUICulture.Name;}
            return Use(name);
        }

        internal static bool Use(string name)
        {
            var tag=(name??"").Replace('_','-').ToLowerInvariant();
            var parts=tag.Split('-');
            bool chinese=parts[0]=="zh";
            bool traditional=chinese && Array.IndexOf(parts,"hans")<0 &&
                (Array.IndexOf(parts,"hant")>=0 || Array.IndexOf(parts,"tw")>=0 ||
                 Array.IndexOf(parts,"hk")>=0 || Array.IndexOf(parts,"mo")>=0 || tag=="zh-cht");
            var next=CultureInfo.GetCultureInfo(!chinese?"en-US":traditional?"zh-TW":"zh-CN");
            if(next.Equals(Culture))return false;
            Culture=next;
            Font=new FontFamily(T("Microsoft YaHei UI, Segoe UI","Microsoft JhengHei UI, Segoe UI","Segoe UI Variable Text, Segoe UI"));
            Thread.CurrentThread.CurrentUICulture=next;
            CultureInfo.DefaultThreadCurrentUICulture=next;
            return true;
        }

        internal static string T(string simplified,string traditional,string english)
        {
            return IsEnglish ? english : IsTraditional ? traditional : simplified;
        }
        internal static string F(string simplified,string traditional,string english,params object[] values)
        {
            return String.Format(Culture,T(simplified,traditional,english),values);
        }
    }
}

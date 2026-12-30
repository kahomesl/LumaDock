using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace LumaDock
{
    internal static class LanguageTests
    {
        static int checks;
        static void Check(bool result,string detail)
        {
            if(!result)throw new Exception(detail);
            checks++;
        }
        static IEnumerable<string> Labels(DependencyObject node)
        {
            var text=node as TextBlock;
            if(text!=null)yield return text.Text;
            var element=node as FrameworkElement;
            if(element!=null && element.ToolTip is string)yield return (string)element.ToolTip;
            foreach(var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
                foreach(var label in Labels(child))yield return label;
        }
        static void Locale(string name,string expected)
        {
            Ui.Use(name);
            Check(Ui.Culture.Name==expected,name);
            Check(CultureInfo.CurrentUICulture.Name==expected,"CurrentUICulture "+name);
            Check(!Ui.Use(name),"repeated "+name);
        }
        static void TestUi(string lang,string apps,string tray,string time,string control)
        {
            Ui.Use(lang);
            var strip=new Strip{Width=1100,AvailableWidth=1000,Height=165};
            strip.Populate(new List<Pin>(),new List<TaskItem>(),48);
            Check(strip.Slots.Single(s=>s.App.Path=="@apps").App.Name==apps,"Dock "+lang);
            Check(strip.Slots.Last().App.Name==Ui.T("回收站","資源回收筒","Recycle Bin"),"Dock bin "+lang);
            var menu=new MenuBar(delegate{});
            var surface=(FrameworkElement)menu.Content;
            surface.Measure(new Size(1100,32));surface.Arrange(new Rect(0,0,1100,32));
            Check(Labels(surface).Contains(apps),"menu "+lang);
            Check(Labels(new TrayPanel(delegate{},delegate{})).Contains(tray),"tray "+lang);
            var controls=new ControlCenter(new List<Pin>(),delegate{},delegate{});
            Check(Labels(controls).Contains(control),"control center "+lang);
            var card=new CornerAlert("Mina","Hello",new Pin("","@start"),delegate{});
            Check(Labels(card).Contains(time),"notification "+lang);
            Check(Labels(card).Contains("Mina"),"unchanged user content");
            Check(Ui.F("共 {0} 项","共 {0} 項","{0} items",12).Contains("12"),"format");
            card.Close();menu.Close();
        }
        [STAThread]static void Main()
        {
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var system=Ui.Culture.Name;
            var format=CultureInfo.CurrentCulture.Name;
            Console.WriteLine("Detected Windows UI = "+system);
            foreach(string s in new[]{"zh","zh-CN","zh-SG","zh-Hans","zh-Hans-HK","ZH_hans_CN"})Locale(s,"zh-CN");
            foreach(string s in new[]{"zh-TW","zh-HK","zh-MO","zh-Hant","zh-Hant-CN","zh-CHT","zh_Hant_HK"})Locale(s,"zh-TW");
            foreach(string s in new[]{"en-US","en-GB","de-DE","ja-JP","fr-FR","","zhx"})Locale(s,"en-US");
            TestUi("zh-CN","应用库","后台程序","刚刚","快速设置");
            TestUi("zh-HK","應用程式庫","背景應用程式","剛剛","快速設定");
            TestUi("en-GB","Apps","Tray Apps","Now","Quick Settings");
            Check(ChatReader.TotalFromTab("對話 15則未讀訊息")==15,"traditional total");
            Check(ChatPreview.Parse("session_item_test","示例\n[3則] 訊息\n訊息免打擾").Muted,"traditional muted");
            Check(BadgeCount.Read(new TaskItem{Name="Feishu",Title="飛書 (3)"})==3,"traditional badge");
            Check(BadgeCount.Read(new TaskItem{Name="Outlook",Title="7 封未讀郵件"})==7,"mail badge");
            Check(BadgeCount.Read(new TaskItem{Name="QQ",Title="(9) 下載"})==null,"task count");
            Check(CultureInfo.CurrentCulture.Name==format,"format culture changed");
            Ui.Use(system);app.Shutdown();
            Console.WriteLine(checks+" locale and UI checks passed");
        }
    }
}

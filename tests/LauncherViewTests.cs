using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace LumaDock
{
    // Standalone test only. Fake the shell catalogue, never show a window or launch an app.
    internal static class LauncherViewTests
    {
        static int checks;
        static void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
        static T Field<T>(Launcher ui,string name)
        {
            return (T)typeof(Launcher).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(ui);
        }
        static void Click(UIElement control){control.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
        static void Wheel(Launcher ui,int amount)
        {
            ui.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,amount){RoutedEvent=Mouse.PreviewMouseWheelEvent});
        }
        static void Test(Rect area,bool top)
        {
            Display.WorkArea=area;
            var pinned=new List<Pin>{new Pin("Pinned","fixture://pinned")};
            Pin launched=null,toggled=null;
            var ui=new Launcher(pinned,p=>launched=p,p=>toggled=p);
            var panel=new Flyout(ui,top?18:area.Width-18,top?40:area.Height-94,16,top);
            try{
                Check(Math.Abs(panel.Left+panel.Width*.5-area.Left-area.Width*.5)<=.5,"center x");
                Check(Math.Abs(panel.Top+panel.Height*.5-area.Top-area.Height*.5)<=.5,"center y");
                Check(area.Contains(new Rect(panel.Left,panel.Top,panel.Width,panel.Height)),"fits available space");
                var tiles=Field<UniformGrid>(ui,"tiles");
                Check(tiles.Rows==4 && tiles.Columns==5 && tiles.Children.Count==20,"5x4");
                Click(tiles.Children[0]);Check(launched==pinned[0],"first pin launches through callback");
                tiles.Children[0].RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Right){
                    RoutedEvent=UIElement.MouseRightButtonUpEvent});
                Check(toggled==pinned[0],"pin callback");
                var pager=Field<StackPanel>(ui,"pager");
                Check(pager.Children.Count==11 && !pager.Children[0].IsEnabled,"bounded pager");
                Click(pager.Children[3]);Check(Field<int>(ui,"page")==2,"third dot");
                Click(Field<UniformGrid>(ui,"tiles").Children[0]);Check(launched.Name=="App 039","jump to correct entry");
                Wheel(ui,-60);Wheel(ui,-60);Check(Field<int>(ui,"page")==3,"accumulated wheel");
                Wheel(ui,120);Check(Field<int>(ui,"page")==2,"reverse wheel");
                var search=Field<TextBox>(ui,"search");
                search.Text="App 172";
                Check(Field<int>(ui,"page")==0 && pager.Children.Count==0,"reset on search");
                Click(Field<UniformGrid>(ui,"tiles").Children[0]);Check(launched.Name=="App 172","search result");
                search.Text="no result";
                Check(Field<UniformGrid>(ui,"tiles").Children.Count==0,"no results");
                Click(Field<UniformGrid>(ui,"tabs").Children[0]);
                Check(search.Text.Length==0 && Field<UniformGrid>(ui,"tiles").Children.Count==1,"category clears search");
            }finally{panel.Close();}
        }
        [STAThread]static int Main()
        {
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            try{
                var samples=Enumerable.Range(0,205).Select(i=>new Pin("App "+i.ToString("000"),"fixture://"+i)).ToList();
                typeof(Pin).GetField("apps",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,samples);
                foreach(string language in new[]{"zh-CN","zh-TW","en-US"}){
                    Ui.Use(language);
                    Test(new Rect(0,32,2560,1317),false);
                    Test(new Rect(35,32,765,460),true);
                }
                Console.WriteLine(checks+" launcher checks passed");return 0;
            }catch(Exception e){Console.WriteLine(e);return 1;}
            finally{app.Shutdown();}
        }
    }
}

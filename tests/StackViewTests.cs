using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace LumaDock
{
    // Keep desktop takeover disabled. Exercise the actual view selector with a private layout.
    internal static class StackViewTests
    {
        static readonly Rect anchor=new Rect(700,120,100,80);
        static Border Find(DependencyObject node,string tip)
        {
            var b=node as Border;
            if(b!=null && Equals(b.ToolTip,tip))return b;
            foreach(var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>()){
                var result=Find(child,tip);
                if(result!=null)return result;
            }
            return null;
        }
        static void Verify(FolderStack popup,int mode,string test)
        {
            for(int m=0;m<3;m++){
                var button=Find(popup,FolderStack.ModeName(m));
                if(button==null || (((TextBlock)button.Child).Foreground==Brushes.White)!=(m==mode))
                    throw new Exception(test+" expected "+FolderStack.ModeName(mode));
            }
        }
        static void Select(FolderStack popup,int mode)
        {
            var button=Find(popup,FolderStack.ModeName(mode));
            button.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
                RoutedEvent=UIElement.MouseLeftButtonUpEvent,Source=button});
            Verify(popup,mode,"switch");
        }
        static FolderStack Show(DeskShelf shelf,int kind,int expected)
        {
            var group=new DeskGroup{Kind=kind,Paths=SystemTools.Paths};
            FolderStack.ShowGroup(shelf,anchor,group.Name,group.Paths,group,true);
            var window=Application.Current.Windows.OfType<FolderStack>().Single();
            Verify(window,expected,"open kind "+kind);
            return window;
        }
        static void Zone(StackBoard board,int index,int expected,bool change)
        {
            var z=new ZoneWindow(board,board.Prefs.Zones[index]);
            FolderStack.ShowGroup(z,anchor,z.Zone.Name,SystemTools.Paths,null,true);
            var window=Application.Current.Windows.OfType<FolderStack>().Single();
            Verify(window,expected,"zone "+index);
            if(change)Select(window,1);
            window.Close();z.Close();
        }
        static void Test(string file,bool reopened)
        {
            Ui.Use(reopened?"en-US":"zh-CN");
            var dock=new DockWindow();
            using(var board=new StackBoard(dock,file)){
                var shelf=new DeskShelf(board);
                if(!reopened){
                    var window=Show(shelf,DeskGroup.SystemGroup,0);
                    Select(window,2);
                    window.Close();
                    window=Show(shelf,DeskGroup.SystemGroup,2);
                    if(Show(shelf,0,0)!=window)throw new Exception("hover popup was not reused");
                    Select(window,1);
                    Show(shelf,DeskGroup.Unsorted,0);
                    Select(window,2);
                    Show(shelf,DeskGroup.SystemGroup,2);
                    Show(shelf,DeskGroup.Pdf,0).Close();
                    Zone(board,0,0,true);
                    Zone(board,1,0,false);
                }else{
                    Show(shelf,DeskGroup.SystemGroup,2);
                    Show(shelf,0,1);
                    Show(shelf,DeskGroup.Unsorted,2);
                    Show(shelf,DeskGroup.Pdf,0).Close();
                    Zone(board,0,1,false);
                    Zone(board,1,0,false);
                    var window=Show(shelf,DeskGroup.SystemGroup,2);
                    Select(window,0);window.Close();
                    Show(shelf,DeskGroup.SystemGroup,0).Close();
                    var saved=DeskPreferences.Read(file);
                    if(saved.StackModes.ContainsKey(DeskGroup.SystemGroup) || saved.StackModes[0]!=1 ||
                        saved.StackModes[DeskGroup.Unsorted]!=2 || saved.Zones[0].StackMode!=1)
                        throw new Exception("reset to grid must retain other preferences");
                }
                shelf.Close();
            }
            dock.Close();
        }
        [STAThread]static int Main(string[] args)
        {
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            bool reopen=args.Length==1;
            var id=reopen?Guid.Parse(args[0]):Guid.NewGuid();
            string file=Path.Combine(Path.GetTempPath(),"StackViews-"+id+".json");
            try{
                if(!reopen){
                    var p=new DeskPreferences{Enabled=false};
                    p.Zones.Add(new DeskZone{Name="Same"});
                    p.Zones.Add(new DeskZone{Name="Same"});
                    if(!p.Write(file))throw new Exception("create test layout");
                }
                Test(file,reopen);
                if(!reopen){
                    var self=System.Reflection.Assembly.GetExecutingAssembly().Location;
                    using(var child=Process.Start(new ProcessStartInfo(self,id.ToString()){UseShellExecute=false,CreateNoWindow=true})){
                        if(!child.WaitForExit(20000) || child.ExitCode!=0)throw new Exception("second process");
                    }
                    Console.WriteLine("Stack selectors, hover, re-open, zones and restart in another language passed");
                }
                return 0;
            }catch(Exception e){Console.WriteLine("Stack view failure: "+e.Message+" "+e.TargetSite.Name);return 1;}
            finally{
                app.Shutdown();
                if(!reopen){File.Delete(file);File.Delete(file+".new");}
            }
        }
    }
}

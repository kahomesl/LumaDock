using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace LumaDock
{
    internal sealed partial class DockWindow
    {
        internal void VerifyBinDrag()
        {
            var original=layout.Pins.ToArray();
            strip.Populate(new List<Pin>{new Pin("Fixture","@logo")},new List<TaskItem>(),48);
            var point=new Point(strip.Bin.Center,strip.Bar.Bottom-20);
            strip.Down=strip.Drag=strip.Slots.Single(s=>s.Fixed);
            pressedButton=MouseButton.Left;dragging=true;
            Motion(point);
            if(!strip.RemovePin || strip.Insertion!=-1 || strip.BinDrop)throw new Exception("pin drag");
            CancelDrag();
            // No file operation or pin edits. Exercise the WPF drag-over handler and leave.
            var make=typeof(DragEventArgs).GetConstructors(BindingFlags.NonPublic|BindingFlags.Instance).Single(c=>c.GetParameters().Length==5);
            string fixture=Assembly.GetExecutingAssembly().Location;
            foreach(int count in new[]{1,2}){
                var data=new DataObject(DataFormats.FileDrop,Enumerable.Repeat(fixture,count).ToArray());
                var args=(DragEventArgs)make.Invoke(new object[]{data,DragDropKeyStates.LeftMouseButton,
                    DragDropEffects.All,strip,point});
                args.RoutedEvent=DragDrop.DragOverEvent;
                OverFiles(this,args);
                if(strip.BinDrop!=(count==1) || strip.Insertion!=-1 || (args.Effects&DragDropEffects.Move)!=0)
                    throw new Exception("file drag");
                ClearFiles();
            }
            if(strip.BinDrop || strip.External || !layout.Pins.SequenceEqual(original))throw new Exception("drag cancellation");
            StopFrames();
        }
    }

    // Confirmations use synthetic summaries and a counting delegate. Never empty the user's bin.
    internal static class BinTests
    {
        static int checks;
        static void Check(bool ok,string reason){if(!ok)throw new Exception(reason);checks++;}
        static void Pump()
        {
            var frame=new DispatcherFrame();
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(20)};
            timer.Tick+=delegate{timer.Stop();frame.Continue=false;};
            timer.Start();Dispatcher.PushFrame(frame);
        }
        static void Dialog(int count,int choice)
        {
            int calls=0;
            var info=new EmptyBin.Info{Count=count,Bytes=3721};
            var panel=EmptyBin.Confirmation(()=>info,v=>{Check(EmptyBin.Matches(info,v),"requested snapshot");calls++;});
            var buttons=(Grid)panel.Children[panel.Children.Count-1];
            var cancel=(Button)buttons.Children[0];
            var confirm=(Button)buttons.Children[1];
            Check(!confirm.IsEnabled && !confirm.IsDefault,"default safety");
            var popup=new Flyout(panel,400,180,17,true){Left=-15000,Top=-15000,Topmost=false,ShowActivated=false};
            popup.Show();
            var summary=(TextBlock)((StackPanel)((DockPanel)panel.Children[0]).Children[1]).Children[1];
            string waiting=Ui.T("正在检查…","正在檢查…","Checking…");
            for(int i=0;i<160 && (summary.Text==waiting || (count>0 && !confirm.IsEnabled));i++)Pump();
            Check(summary.Text!=waiting && confirm.IsEnabled==(count>0),"validity");
            Check(summary.IsVisible && buttons.IsVisible && !confirm.IsDefault,"loaded");
            if(count>0)Check(summary.Text.Contains(count.ToString()),"count");
            if(choice==0)cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,cancel));
            else if(choice==1){
                var key=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(popup),Environment.TickCount,Key.Escape)
                    {RoutedEvent=Keyboard.PreviewKeyDownEvent};
                popup.RaiseEvent(key);
            }else if(choice==2)confirm.RaiseEvent(new RoutedEventArgs(Button.ClickEvent,confirm));
            else popup.Close();
            Check(!popup.IsVisible && calls==((choice==2 && count>0)?1:0),"confirmed only on explicit action");
        }
        static void Menu(string path,bool offer)
        {
            var menu=StackActions.Menu(null,new Point(),path,delegate{});
            var labels=menu.Children.OfType<Border>().Where(b=>b.Child is Grid)
                .Select(b=>((TextBlock)((Grid)b.Child).Children[0]).Text).ToArray();
            Check(labels.First()==Ui.T("打开","開啟","Open"),"open");
            Check(labels.Contains(EmptyBin.Label+"…")==offer,"exact virtual identity");
            if(offer)Check(labels.Length==2,"two actions");
        }
        [STAThread]static void Main()
        {
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var dock=new DockWindow();
            dock.VerifyBinDrag();
            dock.Close();
            var value=new EmptyBin.Info{Bytes=100,Count=3};
            Check(EmptyBin.Matches(value,value),"same summary");
            Check(!EmptyBin.Matches(value,new EmptyBin.Info{Bytes=101,Count=3}),"bytes changed");
            Check(!EmptyBin.Matches(value,new EmptyBin.Info{Bytes=100,Count=4}),"count changed");
            Check(!EmptyBin.Matches(new EmptyBin.Info(),new EmptyBin.Info()),"empty");
            Check(BinArt.Get(false).IsFrozen && BinArt.Get(true).IsFrozen && BinArt.Get(true)!=BinArt.Get(false),"distinct icons");
            foreach(var lang in new[]{"zh-CN","zh-TW","en-US"}){
                Ui.Use(lang);
                foreach(var path in SystemTools.Paths)Menu(path,path==SystemTools.RecycleBin);
                Menu(@"C:\Example\回收站.lnk",false);
                Menu(@"C:\Example\Recycle Bin",false);
                var pins=new List<Pin>{new Pin("Apps","@apps"),new Pin("Folder",@"C:\Example"){StackMode=0}};
                var strip=new Strip{Height=200};
                foreach(var w in new[]{360,760,1280,2048,3840}){
                    strip.Width=w;strip.AvailableWidth=w-44;
                    strip.Populate(pins,new List<TaskItem>(),64);
                    var bin=strip.Bin;
                    Check(bin.Utility && !bin.Fixed && bin.App.Path==SystemTools.RecycleBin,"end anchored");
                    Check(!bin.Divider && strip.Slots[strip.Slots.Count-2].Divider,"single folder group divider");
                    Check(strip.Slots.Count(s=>s.App.Path==SystemTools.RecycleBin)==1,"one bin");
                    Check(strip.Slots.Where(s=>s.Fixed).Select(s=>s.App).SequenceEqual(pins),"pin isolation");
                    strip.Pointer=new Point(bin.Center,strip.Bar.Bottom-20);
                    for(int i=0;i<40;i++)strip.ArrangeIcons(16,true);
                    Check(strip.Hit(strip.Pointer)==bin && bin.Zoom>.99 && bin.Center+bin.Side*.5<strip.Width,"hit and zoom");
                    Check(strip.Bar.Left>=0 && strip.Bar.Right<=strip.Width,"bounds");
                    strip.FolderDrop=true;Check(strip.IndexAt(w)==2,"folder insertion");
                    strip.FolderDrop=false;Check(strip.IndexAt(w)==1,"app insertion");
                }
                Dialog(0,0);Dialog(-1,0);Dialog(12,0);Dialog(1,1);Dialog(12,2);Dialog(12,3);
            }
            app.Shutdown();Console.WriteLine(checks+" bin checks passed");
        }
    }
}

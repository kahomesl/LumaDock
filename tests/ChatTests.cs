using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace LumaDock
{
    // Synthetic, local controls only. No WeChat installation or live message required.
    static class ChatTests
    {
        sealed class Tab : Button
        {
            protected override AutomationPeer OnCreateAutomationPeer(){return new TabPeer(this);}
        }
        sealed class TabPeer : ButtonAutomationPeer
        {
            public TabPeer(Tab t):base(t){}
            protected override string GetClassNameCore(){return "mmui::XTabBarItem";}
        }
        static void Expect(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("Pass "+name);}
        static ListBoxItem Row(string id,string label)
        {
            var content=new StackPanel{Orientation=Orientation.Horizontal};
            var avatar=new Image{Width=38,Height=38,Margin=new Thickness(2),
                Source=new DrawingImage(new GeometryDrawing(Brushes.DodgerBlue,null,new EllipseGeometry(new Point(20,20),20,20)))};
            AutomationProperties.SetName(avatar,"头像");content.Children.Add(avatar);
            content.Children.Add(new TextBlock{Text=label,Margin=new Thickness(6,0,0,0)});
            var row=new ListBoxItem{Content=content};
            AutomationProperties.SetName(row,label);
            AutomationProperties.SetAutomationId(row,"session_item_"+id);
            return row;
        }
        static async Task Verify()
        {
            Expect(ChatReader.TotalFromTab("微信 (12)")==12,"tab count");
            Expect(ChatReader.TotalFromTab("Chats, 3 unread messages")==3,"English count");
            Expect(ChatReader.TotalFromTab("99+")==null && ChatReader.TotalFromTab("Ctrl+1")==null,"reject non totals");
            var a=ChatPreview.Parse("session_item_a","阿青\n[3条] 小林: 湖边见\n周六");
            Expect(a.Unread==3 && a.Body=="小林: 湖边见","group preview");
            Expect(ChatPreview.Parse("session_item_b","Mina\n2 unread messages\nHello\n10:53").Body=="Hello","English preview");
            Expect(ChatPreview.Parse("session_item_b","Mina\n[12] OK\n消息免打扰").Muted,"muted");
            Expect(ChatPreview.Parse("session_item_b","Mina\n12:34\nHi","2 unread messages").Unread==2,"status count");
            Expect(ChatPreview.Parse("session_item_b","Mina\n12:34\nHi",null,"2則未讀訊息").Unread==2,"traditional metadata");
            Expect(ChatPreview.Parse("session_item_b","Mina\n[1条] Hi","2条未读消息").Muted,"inconsistent count");
            Expect(ChatPreview.Parse("session_item_b","Mina\n[1条] Hi",null,"Notifications muted").Muted,"mute in metadata");
            Expect(ChatPreview.Parse("session_item_b","Mina\n[草稿] Hi","1条未读消息").Muted,"never show draft");
            var prefixed=ChatPreview.Parse("session_item_Mina","1条未读消息\nMina\n10:53\nHello");
            Expect(prefixed.Name=="Mina" && prefixed.Body=="Hello" && prefixed.Unread==1,"verified leading count");
            Expect(ChatPreview.Parse("session_item_b","Mina\n"+new String('x',179)+"🌿").Body.Length==179,"safe emoji truncation");
            Expect(ChatPreview.Parse("other","Mina\n[3] test")==null,"unrelated list");
            var s=new ChatSnapshot();s.Rows.Add(a.Id,a);
            var history=new Dictionary<string,int>{{a.Id,2}};
            Expect(s.Changed(null,true)==null && s.Changed(history,false)==a,"no baseline replay");
            s.Rows.Add("session_item_b",ChatPreview.Parse("session_item_b","Blue\n[1] OK"));
            Expect(s.Changed(history,true)==null,"ambiguous updates");
            s.Rows["session_item_b"].Body="";
            Expect(s.Changed(history,true)==null,"ambiguous update with redacted content");
            var panel=new StackPanel();
            var tab=new Tab{Content="聊天"};AutomationProperties.SetName(tab,"微信");AutomationProperties.SetItemStatus(tab,"12条未读消息");
            panel.Children.Add(tab);
            var list=new ListBox();AutomationProperties.SetName(list,"会话");
            list.Items.Add(Row("same1","小林\n[1条] 明天见"));list.Items.Add(Row("same2","小林\n[3条] 下午四点在湖边见。"));
            list.SelectedIndex=0;panel.Children.Add(list);
            var w=new Window{Width=330,Height=205,WindowStartupLocation=WindowStartupLocation.CenterScreen,Topmost=true,
                Title="本地测试 · 虚构数据",Content=panel};
            w.Show();w.Activate();await Task.Delay(350);
            var item=new TaskItem{Handle=new WindowInteropHelper(w).Handle,Name="Weixin",Title="微信",ProcessId=(uint)Process.GetCurrentProcess().Id};
            ChatPreview change=null;
            var state=await Task.Run(()=>ChatReader.Read(item,new Dictionary<string,int>{{"session_item_same1",1},{"session_item_same2",2}},true,out change));
            Console.WriteLine("list={0}, rows={1}, total={2}, avatar={3}",state.HasList,state.Rows.Count,state.Total,change!=null && change.Avatar!=null);
            Expect(state.HasList && state.Total==12 && state.Rows.Count==2 && change!=null,"real UIA snapshot and total independent of visible counts");
            Expect(change.Body=="下午四点在湖边见。" && change.Name=="小林","preview body");
            Expect(change.Avatar!=null && change.Avatar.IsFrozen,"visible, verified session avatar");
            Expect(await Task.Run(()=>ChatReader.Select(change)) && list.SelectedIndex==1,"select unique ID with duplicate display names");
            list.SelectedIndex=0;AutomationProperties.SetName((ListBoxItem)list.Items[1],"新名称\n[3条] 新消息");
            Expect(!await Task.Run(()=>ChatReader.Select(change)) && list.SelectedIndex==0,"renamed chat rejected");
            list.Items.RemoveAt(1);
            Expect(!await Task.Run(()=>ChatReader.Select(change)),"missing chat rejected");
            w.Close();
        }
        [STAThread]static void Main()
        {
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.Startup+=async delegate{try{await Verify();}catch(Exception e){Console.WriteLine(e);Environment.ExitCode=1;}finally{app.Shutdown();}};
            app.Run();
        }
    }
}

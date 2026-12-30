using System;
using System.Collections.Generic;

namespace LumaDock
{
    // Compile with src\*.cs and /main:LumaDock.BadgeTests. No live accounts needed.
    internal static class BadgeTests
    {
        static int checks;
        static void Require(bool value,string scenario)
        {
            checks++;
            if(!value)throw new Exception(scenario);
        }
        static TaskItem Window(string name,string title)
        {
            return new TaskItem{Name=name,Title=title,Path=@"C:\Fixture\"+name+".exe"};
        }
        static void Check(string app,string title,int? expected)
        {
            Require(BadgeCount.Read(Window(app,title))==expected,app+" "+title);
        }
        [STAThread] static void Main()
        {
            Check("Telegram","Telegram (27)",27);
            Check("Discord","(5) #general | Discord",5);
            Check("ms-teams","(11) Chat | Microsoft Teams",11);
            Check("QQ","QQ（104）",104);
            Check("WXWork","企业微信 (68)",68);
            Check("Weixin","微信 (4)",4);
            Check("Slack","[18] Workspace | Slack",18);
            Check("DingTalk","钉钉 - 25 条未读消息",25);
            Check("Outlook","Inbox (6 unread) - Outlook",6);
            Check("Thunderbird","Unread: 12 - Inbox",12);
            Check("Foxmail","收件箱 - 未读邮件：0",0);
            Check("Feishu","飞书 (99+)",null);
            Check("Telegram","Telegram (5%)",null);
            Check("Discord","(7] Discord",null);
            Check("Signal","(8/15) Download",null);
            Check("Weixin","微信",null);
            Check("Weixin","微信 (999999999999)",null);
            Check("Teams","Tasks (27)",null);
            Check("Teams","(7) Tasks - Microsoft Teams",null);
            Check("Outlook","Re: Unread: 3",null);
            Check("Outlook","Inbox (3 unread tasks)",null);
            Check("QQ","(15) 文件传输",null);
            Check("chrome","(14) Inbox - Chrome",null);
            Check("msedge","(12 unread) Outlook",null);
            Check("Outlook","(45) Subject",null);
            Check("notepad","(21 unread) - notes",null);
            Check("Telegram",null,null);

            var a=Window("Weixin","微信 (3)");
            var b=Window("Weixin","微信 (3)");
            var windows=new List<TaskItem>{a,b,Window("Skype","Skype (7)")};
            Require(BadgeCount.ForApp(a.Path,windows)==3,"deduplicate windows");
            b.Title="微信 (2)";
            Require(BadgeCount.ForApp(a.Path,windows)==null,"conflicting windows");
            b.Title="微信 (3)";
            var strip=new Strip();
            var slot=new Slot(new Pin("微信",a.Path),true){Background=true};
            strip.Slots.Add(slot);
            strip.UpdateBadges(windows);
            Require(slot.Unread==3 && slot.NumberBadge.IsFrozen,"title badge");
            var image=slot.NumberBadge;
            strip.UpdateBadges(windows);
            Require(image==slot.NumberBadge,"reuse unchanged image");
            strip.ChatUnread=115;
            Require(slot.Unread==115 && slot.NumberBadge.Width>image.Width,"exact chat override");
            strip.ChatUnread=0;
            Require(slot.Unread==0 && slot.NumberBadge==null,"confirmed read");
            strip.ChatUnread=null;
            Require(slot.Unread==3,"inaccessible count falls back to title");
            windows.Clear();
            strip.UpdateBadges(windows);
            Require(slot.Unread==null && slot.NumberBadge==null,"no count from absent windows");
            strip.ChatUnread=14;
            Require(slot.Unread==14,"tray only");
            slot.Background=false;
            strip.UpdateBadges(windows);
            Require(slot.Unread==null,"clear on quit");
            Console.WriteLine("{0} badge checks passed",checks);
        }
    }
}

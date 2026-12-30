using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace LumaDock
{
    internal sealed partial class DockWindow
    {
        TaskItem chatOwner, pendingFlash;
        Dictionary<string,int> previousCounts;
        bool readingChat, chatConnected;
        long nextChat,lastSnapshot;
        int chatGeneration;

        void ResetChat()
        {
            chatGeneration++;
            previousCounts=null;chatOwner=pendingFlash=null;nextChat=lastSnapshot=0;
            chatConnected=false;
            strip.ChatUnread=null;
            foreach(var notice in strip.Reminders.Values)notice.Chat=null;
        }

        static bool PersonalChat(string path)
        {
            return path!=null && (path.EndsWith(@"\weixin.exe",StringComparison.OrdinalIgnoreCase) ||
                path.EndsWith(@"\wechat.exe",StringComparison.OrdinalIgnoreCase));
        }

        void FinishChatScan(int generation)
        {
            readingChat=false;
            if(closed || (pendingFlash==null && generation==chatGeneration))return;
            var queued=pendingFlash;pendingFlash=null;
            int expected=chatGeneration;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                new Action(()=>{if(expected==chatGeneration)ScanChat(queued);}));
        }

        async void ScanChat(TaskItem flash)
        {
            if(closed || !layout.TopAlerts || !layout.ChatPreviews)return;
            if(readingChat){
                // One follow-up per burst. A periodic scan may have read the
                // list just before the app signalled a new message.
                if(flash!=null)pendingFlash=flash;
                return;
            }
            var now=timer.ElapsedMilliseconds;
            var main=windows.Find(Tasks.Weixin);
            bool hidden=main==null;
            if(flash==null && now<nextChat && (main==null || chatOwner==main))return;
            nextChat=now+3400;
            if(main==null && Tasks.Alive(chatOwner))main=chatOwner;
            if(main==null) {
                var slot=strip.Slots.Find(s=>s.Running && !s.Utility && PersonalChat(Pin.Key(s.App.Path)));
                var app=flash!=null ? new Pin(Ui.T("微信","微信","WeChat"),flash.Path) : slot!=null ? slot.App : null;
                if(app!=null)main=Tasks.Hidden(app);
            }
            if(main==null || !Tasks.Weixin(main) || !Tasks.Alive(main)) {
                if(chatOwner!=null)ResetChat();
                return;
            }
            if(flash!=null && main.ProcessId!=flash.ProcessId)return;
            if(chatOwner==null || chatOwner.ProcessId!=main.ProcessId || chatOwner.Handle!=main.Handle) {
                ResetChat();
            }
            chatOwner=main;
            // Hidden clients without an accessible list still expose title counts.
            // Retry their UI Automation tree on a flash or when they become visible.
            if(hidden && flash==null && !chatConnected && previousCounts==null){
                strip.ChatUnread=Tasks.ChatWindowCount(main);
                nextChat=now+3400;
                return;
            }
            var baseline=now-lastSnapshot<=12000 && (chatConnected || flash!=null) ? previousCounts : null;
            var generation=chatGeneration;
            ChatPreview change=null;
            ChatSnapshot snapshot=null;
            readingChat=true;
            try {
                if(flash!=null)await Task.Delay(115);
                if(closed || generation!=chatGeneration)return;
                snapshot=await Task.Run(()=>ChatReader.Read(main,baseline,flash!=null,out change));
            } catch(Exception) { /* The client can withdraw its accessible tree at any time. */ }
            finally {FinishChatScan(generation);}
            if(closed || generation!=chatGeneration || !Tasks.Alive(main))return;
            long done=timer.ElapsedMilliseconds;
            chatConnected=snapshot!=null && snapshot.HasList;
            if(chatConnected) {
                previousCounts=snapshot.Rows.ToDictionary(p=>p.Key,p=>p.Value.Unread);
                lastSnapshot=done;
            } else {
                if(done-lastSnapshot>12000)previousCounts=null;
                nextChat=done+(previousCounts==null ? 14000 : 3400);
            }
            strip.ChatUnread=(snapshot==null ? null : snapshot.Total)??Tasks.ChatWindowCount(main);
            string key=AppKey(main);
            AppReminder notice;
            strip.Reminders.TryGetValue(key,out notice);
            if(notice!=null && notice.Chat!=null && chatConnected) {
                ChatPreview current;
                if(!snapshot.Rows.TryGetValue(notice.Chat.Id,out current) || current.Muted ||
                    current.Unread==0 || current.Name!=notice.Chat.Name || current.Body!=notice.Chat.Body) {
                    notice.Chat=null;notice.Due=0;
                }
            }
            if(change==null || full || done-now>2400 || !AllowsBanner() ||
               AppKey(Tasks.AttentionOwner(Tasks.Foreground()))==key)return;
            if(notice==null || notice.Due==0) {
                if(notice!=null && notice.FallbackAt>0 && now-notice.FallbackAt<1500)return;
                notice=new AppReminder{App=new Pin(Ui.T("微信","微信","WeChat"),main.Path),Source=main,LastFlash=done,Due=done+360};
                strip.Reminders[key]=notice;
                strip.InvalidateVisual();
            }
            notice.Due=Math.Min(notice.Due,Math.Max(now+350,done));
            notice.Chat=change;
        }

        async void OpenChat(ChatPreview chat)
        {
            if(!Tasks.Alive(chat.Owner))return;
            var win=Tasks.ListWindows().Find(w=>w.Handle==chat.Owner.Handle && w.ProcessId==chat.Owner.ProcessId);
            if(win!=null)Tasks.Activate(win,false);
            else if(!await Tasks.Restore(chat.Owner)) {
                if(!closed)Alert(Ui.T("微信","微信","WeChat"),Ui.T("请从后台程序打开微信。","請從背景應用程式開啟微信。","Open WeChat from Tray Apps."));
                return;
            }
            int generation=chatGeneration;
            for(int i=0;i<4;i++) {
                await Task.Delay(105+i*60);
                if(closed || generation!=chatGeneration || !layout.ChatPreviews || !Tasks.Alive(chat.Owner))return;
                if(Tasks.Foreground()!=chat.Owner.Handle)continue;
                try {if(await Task.Run(()=>ChatReader.Select(chat)))return;}catch(Exception){return;}
            }
        }
    }
}

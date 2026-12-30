using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Windows.UI.Notifications;

namespace LumaDock
{
    internal static partial class Tasks
    {
        // The flashing window can be a short-lived helper, not the main window.
        // Only use its owner, never its title or its contents.
        internal static TaskItem AttentionOwner(IntPtr window)
        {
            uint pid;
            if(window==IntPtr.Zero || GetWindowThreadProcessId(window,out pid)==0 || pid==OwnPid)return null;
            TaskItem item;
            if(known.TryGetValue(window,out item) && item.ProcessId==pid)return item;
            item=new TaskItem{Handle=window,ProcessId=pid};
            if(!Identify(pid,item))return null;
            switch(item.Name.ToLowerInvariant()) {
                case "shellexperiencehost": case "startmenuexperiencehost": case "searchhost":
                case "textinputhost": case "lockapp": case "shellhost": case "applicationframehost":
                case "dwm": case "sihost": case "runtimebroker": return null;
            }
            return item;
        }

        internal static bool StillRunning(TaskItem task)
        {
            if(Alive(task))return true;
            var current=new TaskItem();
            return Identify(task.ProcessId,current) && String.Equals(current.Path,task.Path,StringComparison.OrdinalIgnoreCase);
        }
    }

    internal sealed class AppReminder
    {
        public Pin App;
        public TaskItem Source;
        public ChatPreview Chat;
        public long LastFlash, Due, FallbackAt;
    }

    internal sealed partial class DockWindow
    {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern bool RegisterShellHookWindow(IntPtr handle);
        [DllImport("user32.dll")] static extern bool DeregisterShellHookWindow(IntPtr handle);
        readonly int shellMessage=RegisterWindowMessage("SHELLHOOK");
        readonly int explorerReady=RegisterWindowMessage("TaskbarCreated");
        IntPtr listening, lastForeground;
        string displayed;

        void WatchReminders()
        {
            if(listening!=IntPtr.Zero)DeregisterShellHookWindow(listening);
            listening=IntPtr.Zero;
            if(closed || !layout.TopAlerts || shellMessage==0) {
                strip.Reminders.Clear();strip.InvalidateVisual();return;
            }
            var handle=new WindowInteropHelper(this).Handle;
            if(handle!=IntPtr.Zero && RegisterShellHookWindow(handle))listening=handle;
        }

        static bool AllowsBanner()
        {
            int state;
            if(Tasks.SHQueryUserNotificationState(out state)!=0 || state!=5)return false;
            try {
                // NotificationMode isn't present on early Windows 11 builds.
                var manager=ToastNotificationManager.GetDefault();
                var mode=typeof(ToastNotificationManagerForUser).GetProperty("NotificationMode");
                return mode==null || Convert.ToInt32(mode.GetValue(manager,null))==0;
            } catch(Exception) { return true; }
        }

        string AppKey(TaskItem item)
        {
            if(item==null)return null;
            var slot=strip.Slots.Find(s=>!s.Utility && Tasks.Matches(item,Pin.Key(s.App.Path)));
            return slot==null ? Pin.Key(item.Path) : Pin.Key(slot.App.Path);
        }

        void AppFlash(IntPtr window)
        {
            if(closed || !layout.TopAlerts || listening==IntPtr.Zero)return;
            var source=Tasks.AttentionOwner(window);
            if(source==null || full)return;
            var key=AppKey(source);
            long now=timer.ElapsedMilliseconds;
            bool preview=layout.ChatPreviews && PersonalChat(source.Path);
            AppReminder existing;
            if(strip.Reminders.TryGetValue(key,out existing) && existing.Source.ProcessId==source.ProcessId &&
               now-existing.LastFlash<3500) {
                if(preview && now-existing.LastFlash>=400)ScanChat(source);
                existing.LastFlash=now;return;
            }
            if(!AllowsBanner() || AppKey(Tasks.AttentionOwner(Tasks.Foreground()))==key)return;
            var slot=strip.Slots.Find(s=>Pin.Key(s.App.Path)==key);
            var name=source.Name.ToLowerInvariant();
            var app=slot!=null ? slot.App : new Pin(name=="weixin" || name=="wechat" ? Ui.T("微信","微信","WeChat") : source.Name,source.Path);
            // Give the native, actionable Windows toast priority over the fallback.
            strip.Reminders[key]=new AppReminder{App=app,Source=source,LastFlash=now,Due=now+360};
            if(preview) {
                if(chatConnected || previousCounts!=null)strip.Reminders[key].Due=now+950;
                ScanChat(source);
            }
            strip.InvalidateVisual();
            lastForeground=IntPtr.Zero;
        }

        void CheckReminders(long now)
        {
            if(!layout.TopAlerts || strip.Reminders.Count==0)return;
            var active=Tasks.Foreground();
            if(active!=lastForeground) {
                lastForeground=active;
                var key=AppKey(Tasks.AttentionOwner(active));
                if(key!=null)ClearReminder(key);
            }
            if(displayed!=null && (full || banners.Showing(false)))DismissAlert();
            AppReminder next=null;
            foreach(var notice in strip.Reminders.Values) {
                if(notice.Due==0 || notice.Due>now)continue;
                if(full || now-notice.Due>14000 || banners.JustAppeared){
                    notice.Due=0;notice.Chat=null;notice.FallbackAt=now;continue;
                }
                if(next==null || notice.Due<next.Due)next=notice;
            }
            if(next==null || alert!=null || banners.Showing(false))return;
            next.Due=0;
            var chat=next.Chat;next.Chat=null;
            next.FallbackAt=now;
            if(banners.Showing(true) || !AllowsBanner() || !Tasks.StillRunning(next.Source) ||
                AppKey(Tasks.AttentionOwner(Tasks.Foreground()))==Pin.Key(next.App.Path))return;
            if(chat!=null && (!layout.ChatPreviews || !Tasks.Alive(chat.Owner) ||
                chat.Owner.ProcessId!=next.Source.ProcessId || !chatConnected))chat=null;
            if(chat!=null)next.FallbackAt=0;
            if(chat!=null)Alert(chat.Name,chat.Body,false,next.App,delegate{OpenChat(chat);},chat);
            else Alert(next.App.Name,Ui.T("你有一条新提醒","你有一則新提醒","You have a new notification."),false,next.App,delegate {OpenReminder(next);});
            displayed=Pin.Key(next.App.Path);
        }

        void OpenReminder(AppReminder notice)
        {
            var app=notice.App;
            var key=Pin.Key(app.Path);
            var live=Tasks.ListWindows();
            var exact=live.Find(w=>w.Handle==notice.Source.Handle && w.ProcessId==notice.Source.ProcessId && Tasks.Matches(w,key));
            if(exact!=null) {Tasks.Activate(exact,false);return;}
            if(AppQuit.Steam(app)) {
                var current=live.Find(w=>Tasks.Matches(w,key));
                if(current!=null){Tasks.Activate(current,false);return;}
            } else if(Reuse(app,null))return;
            Alert(app.Name,Ui.T("未找到原来的窗口，请从后台程序打开。","找不到原來的視窗，請從背景應用程式開啟。","Window unavailable. Open the app from Tray Apps."));
        }

        void ClearReminder(string key)
        {
            if(!strip.Reminders.Remove(key))return;
            strip.InvalidateVisual();
            if(displayed==key)DismissAlert();
        }
    }
}

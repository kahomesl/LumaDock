using System;
using System.IO;
using System.Linq;
using System.Windows;

namespace LumaDock
{
    internal sealed partial class DockWindow
    {
        readonly Taskbar taskbar=new Taskbar();
        readonly NativeBanners banners=new NativeBanners();
        TopReservation bottomSpace;
        MenuBar menuBar;
        CornerAlert alert;

        void ReserveDock()
        {
            if(layout.Mode==0 && layout.AutoHideTaskbar) {
                double height=Math.Ceiling(strip.PlateHeight+Strip.Gap+6);
                if(bottomSpace==null)bottomSpace=new TopReservation(this,height);
                else bottomSpace.SetBottomHeight(height);
            } else ReleaseDock();
        }
        void ReleaseDock()
        {
            if(bottomSpace!=null){bottomSpace.Dispose();bottomSpace=null;}
        }
        internal void RestoreTaskbar() { IconGuard.Restore(); ReleaseDock(); taskbar.Dispose(); }

        void CloseDesktop()
        {
            MediaTile.Watch(false);
            CloseWidgets();
            if(board!=null){board.Dispose();board=null;}
            WatchReminders();
            if(alert!=null)alert.Close();
            if(menuBar!=null)menuBar.Close();
            RestoreTaskbar();
            banners.Dispose();
        }
        void SyncTaskbar()
        {
            if(board!=null)board.Tick();
            if(!taskbar.Update(layout.AutoHideTaskbar))
                Alert(Ui.T("未能隐藏任务栏","無法隱藏工作列","Couldn’t hide the taskbar"),Ui.T("无法启动恢复保护，已保留系统任务栏。","無法啟動復原程序，已保留系統工作列。","Recovery could not start. The taskbar will stay visible."),true);
        }
        void UpdateDesktop()
        {
            SyncTaskbar();
            ReserveDock();
            if(board==null)board=new StackBoard(this);
            else board.RefreshLanguage();
            if(menuBar!=null && !layout.ShowMenu) {
                menuBar.Close(); menuBar=null;
            }
            if(layout.ShowMenu && menuBar==null) {
                menuBar=new MenuBar(TopMenu,widgets.Island);
                menuBar.MenuOpen=()=>flyout!=null;
                menuBar.CloseMenu=()=>{if(flyout!=null && flyout.SystemDialogs==0)Dismiss();};
                menuBar.UpdateAvailable=availableUpdate!=null;
                menuBar.Refresh(ActiveName());
                if(!full)menuBar.Show();
            }
            ResetWidgets();
        }
        void Alert(string title,string body,bool force=false,Pin app=null,Action open=null,ChatPreview chat=null)
        {
            if(!force && (!layout.TopAlerts || full))return;
            DismissAlert();
            var next=new CornerAlert(title,body,app,open,chat);
            next.Closed+=delegate{if(alert==next){alert=null;displayed=null;}};
            alert=next;
            next.Show();
        }
        void DismissAlert() { if(alert!=null)alert.Close(); }

        TaskItem Active()
        {
            var active=Tasks.Foreground();
            return windows.FirstOrDefault(w=>w.Handle==active);
        }
        string ActiveName()
        {
            var current=Active();
            if(current==null) return Ui.T("桌面","桌面","Desktop");
            var slot=strip.Slots.Find(s=>s.Windows.Contains(current));
            if(slot!=null)return slot.App.Name;
            return current.Name;
        }
        void ChangeLogin()
        {
            try {
                bool enabled=!Login.Enabled;
                Login.Change(enabled);
                Alert(enabled?Ui.T("已开启登录自启动","已開啟登入時自動啟動","Launch at sign-in enabled"):Ui.T("已关闭登录自启动","已關閉登入時自動啟動","Launch at sign-in disabled"),
                    enabled?Ui.T("下次登录 Windows 时自动打开 LumaDock。","下次登入 Windows 時自動開啟 LumaDock。","LumaDock will start the next time you sign in."):Ui.T("仍可双击 LumaDock.exe 启动。","仍可按兩下 LumaDock.exe 啟動。","Double-click LumaDock.exe to start it manually."),true);
            } catch(Exception e) { MessageBox.Show(Ui.T("无法修改启动项。\n","無法修改啟動項目。\n","Couldn’t update startup settings.\n")+e.Message,"LumaDock"); }
        }
        void DesktopMenu(double x,bool top,bool allowExit=true)
        {
            var menu=new Commands {Width=225};
            if(top)menu.Add(Ui.T("Dock 设置　›","Dock 設定　›","Dock Settings   ›"),()=>DockSettings(x,true));
            menu.Add(Ui.T("灵动岛与小组件　›","動態島與小工具　›","Island & Widgets   ›"),()=>WidgetSettings(x,top));
            menu.Add(Ui.T("桌面整理　›","桌面整理　›","Desktop Stacks   ›"),()=>StackSettings(x,top));
            menu.Add(Ui.T("登录时自动启动","登入時自動啟動","Launch at Sign-in"),ChangeLogin,Login.Enabled);
            menu.Add(Ui.T("隐藏 Windows 任务栏","隱藏 Windows 工作列","Hide Windows Taskbar"),()=>{
                layout.AutoHideTaskbar=!layout.AutoHideTaskbar;
                layout.Save();SyncTaskbar(); ReserveDock(); Position();
            },layout.AutoHideTaskbar);
            menu.Add(Ui.T("显示顶部菜单栏","顯示頂端選單列","Show Menu Bar"),()=>{
                layout.ShowMenu=!layout.ShowMenu;
                layout.Save();UpdateDesktop();
            },layout.ShowMenu);
            if(menuBar==null) {
                menu.Add(Ui.T("后台程序　›","背景應用程式　›","Tray Apps   ›"),()=>Panel(new TrayPanel(TrayAction,ShowTray),"tray",x,14));
                menu.Add(Ui.T("通知设置　›","通知設定　›","Notifications   ›"),()=>Notifications(x,false));
            }
            menu.Rule();
            menu.Add(Ui.T("Windows 任务栏设置","Windows 工作列設定","Taskbar Settings"),()=>Pin.Open(new Pin(Ui.T("任务栏设置","工作列設定","Taskbar Settings"),"ms-settings:taskbar")));
            menu.Add(Ui.T("Windows 设置","Windows 設定","Windows Settings"),()=>ControlCenter.WinKey(0x49));
            menu.Rule();
            UpdateEntry(menu,x,top);
            if(top && allowExit) {
                menu.Add(Ui.T("退出 LumaDock","結束 LumaDock","Quit LumaDock"),Close);
            }
            Panel(menu,"desktop",x,8,top);
        }
        void Notifications(double x,bool top)
        {
            var menu=new Commands{Width=Ui.IsEnglish?288:236};
            menu.Add(Ui.T("打开通知中心","開啟通知中心","Notification Center"),()=>ControlCenter.WinKey(0x4E));
            menu.Add(Ui.T("右上角通知","右上角通知","Top-Right Banners"),ToggleAlerts,layout.TopAlerts);
            string chatState=!layout.ChatPreviews ? "" : !layout.TopAlerts ? Ui.T(" · 已暂停"," · 已暫停"," · Paused") :
                chatConnected ? Ui.T(" · 已连接"," · 已連線"," · Connected") :
                chatOwner!=null && !readingChat ? Ui.T(" · 仅提醒"," · 僅提醒"," · Alerts Only") : Ui.T(" · 等待会话"," · 等待對話"," · Waiting for Chats");
            menu.Add(Ui.T("微信消息预览","微信訊息預覽","WeChat Previews")+chatState,delegate {
                layout.ChatPreviews=!layout.ChatPreviews;
                layout.Save();ResetChat();
                if(layout.ChatPreviews)ScanChat(null);
                Alert(Ui.T("微信消息预览","微信訊息預覽","WeChat Previews"),!layout.ChatPreviews ? Ui.T("已关闭消息详情。","已關閉訊息詳情。","Message previews are off.") :
                    layout.TopAlerts ? Ui.T("仅在本机显示微信提供的会话摘要。","只在本機顯示微信提供的對話摘要。","Chat previews are shown only on this PC."):Ui.T("请同时开启右上角通知。","請同時開啟右上角通知。","Turn on Top-Right Banners to see previews."),true);
            },layout.ChatPreviews);
            menu.Add(Ui.T("预览通知","預覽通知","Preview Banner"),PreviewAlert);
            menu.Rule();
            menu.Add(Ui.T("系统通知设置","系統通知設定","Windows Notifications"),()=>Pin.Open(new Pin(Ui.T("通知设置","通知設定","Notifications"),"ms-settings:notifications")));
            Panel(menu,"alerts",x,8,top);
        }
        void ToggleAlerts()
        {
            layout.TopAlerts=!layout.TopAlerts;
            layout.Save();
            ResetChat();
            WatchReminders();
            if(layout.TopAlerts)PreviewAlert();else DismissAlert();
        }
        void PreviewAlert()
        {
            if(layout.ChatPreviews) {
                var slot=strip.Slots.Find(s=>!s.Utility && PersonalChat(Pin.Key(s.App.Path)));
                if(slot!=null) {
                    var demo=new ChatPreview{Name=Ui.T("小林 · 预览示例","小林 · 預覽範例","Mina · Preview"),Body=Ui.T("下午四点在湖边见。","下午四點在湖邊見。","See you at the lake at four.")};
                    Alert(demo.Name,demo.Body,true,slot.App,delegate{},demo);return;
                }
            }
            Alert("LumaDock",Ui.T("通知会显示在这里，点击卡片即可收起。","通知會顯示在這裡，按一下即可收起。","Notifications appear here. Click to dismiss."),true);
        }
        void ShowTray()
        {
            Dismiss();
            taskbar.Peek();
            if(taskbar.Peeking) {
                Hide();
                Alert(Ui.T("Windows 系统托盘","Windows 系統匣","Windows System Tray"),Ui.T("原任务栏已临时显示，12 秒后自动切回 Dock。","暫時顯示工作列，12 秒後自動切回 Dock。","The taskbar is visible for 12 seconds. The Dock will return automatically."));
            }
        }
        void TrayAction(Tasks.TrayEntry icon,bool right)
        {
            Dismiss();
            if(!icon.Active()){Alert(Ui.T("图标已变化","圖示已變更","Tray icon changed"),Ui.T("请重新打开后台程序。","請重新開啟背景應用程式清單。","Reopen Tray Apps to refresh the list."));return;}
            if(icon.Invoke(right))return;
            if(!right && icon.Path!=null && !icon.Path.EndsWith(@"\explorer.exe",StringComparison.OrdinalIgnoreCase)
                && Reuse(new Pin(icon.Name,icon.Path),null))return;
            ShowTray();
        }
        static void Folder(Commands menu,string label,string path)
        {
            if(!String.IsNullOrEmpty(path))menu.Add(label,()=>Pin.Open(new Pin(label,path)));
        }
        void TopMenu(string key,double x)
        {
            if(menuBar!=null)menuBar.ResetIsland();
            bool same=openPage==key;
            var current=Active();
            Dismiss();DismissAlert();
            if(same)return;
            var menu=new Commands();
            switch(key) {
                case "widgets":WidgetSettings(x,true);return;
                case "islandSettings":DesktopMenu(x,true,false);return;
                case "desktop":DesktopMenu(x,true);return;
                case "preferences":DockSettings(x,true);return;
                case "tray":Panel(new TrayPanel(TrayAction,ShowTray),key,x,14,true);return;
                case "current":
                    if(current==null) {
                        menu.Add(Ui.T("显示桌面","顯示桌面","Show Desktop"),()=>ControlCenter.WinKey(0x44));
                        menu.Add(Ui.T("桌面整理　›","桌面整理　›","Desktop Stacks   ›"),()=>StackSettings(x,true));
                        menu.Add(Ui.T("个性化设置","個人化設定","Personalization"),()=>Pin.Open(new Pin(Ui.T("个性化","個人化","Personalization"),"ms-settings:personalization")));
                    } else {
                        menu.Add(Ui.T("最小化","最小化","Minimize"),()=>Tasks.Minimize(current));
                        menu.Add(Tasks.Maximized(current)?Ui.T("还原窗口","還原視窗","Restore"):Ui.T("最大化","最大化","Maximize"),()=>Tasks.Resize(current));
                        menu.Rule();
                        foreach(var item in windows.Where(w=>w.Path==current.Path).Take(10)) {
                            var choice=item;
                            menu.Add(item.Title,()=>Tasks.Activate(choice,false),item.Handle==current.Handle);
                        }
                    }
                    break;
                case "library":Panel(new Launcher(layout.Pins,Launch,Toggle),key,x,16,true);return;
                case "go":
                    Folder(menu,Ui.T("此电脑","本機","This PC"),"shell:MyComputerFolder");
                    Folder(menu,Ui.T("个人文件夹","個人資料夾","Home"),Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
                    menu.Rule();
                    Folder(menu,Ui.T("桌面","桌面","Desktop"),Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
                    Folder(menu,Ui.T("文档","文件","Documents"),Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
                    Folder(menu,Ui.T("下载","下載","Downloads"),"shell:Downloads");
                    Folder(menu,Ui.T("图片","圖片","Pictures"),Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
                    break;
                case "windows":
                    menu.Width=286;
                    menu.Add(Ui.T("任务视图","工作檢視","Task View"),()=>ControlCenter.WinKey(0x09));
                    menu.Add(Ui.T("显示桌面","顯示桌面","Show Desktop"),()=>ControlCenter.WinKey(0x44));
                    if(windows.Count>0)menu.Rule();
                    foreach(var item in windows.Take(12)) {
                        var choice=item;
                        menu.Add(item.Title,()=>Tasks.Activate(choice,false),item==current);
                    }
                    break;
                case "power":Pin.Open(new Pin(Ui.T("电源与电池","電源與電池","Power & Battery"),"ms-settings:powersleep"));return;
                case "network":
                case "bluetooth":
                case "volume":
                case "controls":
                    var controls=new ControlCenter(layout.Pins,Launch,Dismiss);
                    if(key=="volume")controls.Page(true);
                    if(key=="network" || key=="bluetooth")controls.Wireless(key=="network");
                    Panel(controls,key,x,16,true);
                    return;
                case "search":ControlCenter.WinKey(0x53);return;
                case "alerts":Notifications(x,true);return;
                default:return;
            }
            Panel(menu,key,x,8,true);
        }
    }
}

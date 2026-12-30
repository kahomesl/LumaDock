using System;
using System.IO;
using System.Threading.Tasks;

namespace LumaDock
{
    internal sealed partial class DockWindow
    {
        long nextUpdateCheck=45000;
        ReleaseFeed availableUpdate;
        bool checkingUpdate,installingUpdate;
        UpdatePanel updateCard;
        string updateFailure;
        int downloadedBytes;
        bool packageVerified;

        void UpdateEntry(Commands menu,double x,bool top)
        {
            var release=availableUpdate;
            string text=installingUpdate?Ui.T("更新进度","更新進度","Update Progress")+"  ·  "+(100L*downloadedBytes/release.Size)+"%":
                checkingUpdate?Ui.T("正在检查更新…","正在檢查更新…","Checking for updates…"):
                release!=null?Ui.T("查看更新","檢視更新","View Update")+"  ·  v"+release.Version.ToString(3):
                Ui.T("检查更新…","檢查更新…","Check for Updates…");
            menu.Add(text,delegate {
                if(availableUpdate==null)CheckUpdate(true);
                ShowUpdates(x,top);
            });
        }

        void ShowUpdates(double x,bool top)
        {
            Dismiss();
            var card=new UpdatePanel(Dismiss,()=>CheckUpdate(true),InstallUpdate);
            updateCard=card;
            DrawUpdate();
            Panel(card,"updates",x,18,top);
            if(flyout!=null)flyout.Closed+=delegate{if(updateCard==card)updateCard=null;};
        }

        void DrawUpdate()
        {
            if(updateCard==null)return;
            updateCard.ShowState(availableUpdate,checkingUpdate,updateFailure,installingUpdate,downloadedBytes,packageVerified);
            if(openPage=="updates" && flyout!=null)flyout.FitContent();
        }

        async void CheckUpdate(bool manual)
        {
            if(closed || checkingUpdate || installingUpdate || (!manual && updateCard!=null))return;
            checkingUpdate=true;updateFailure=null;
            nextUpdateCheck=long.MaxValue;
            DrawUpdate();
            var prior=availableUpdate;
            try {
                var latest=await Task.Run(()=>ReleaseFeed.Check(UpdateInstall.Current));
                if(closed)return;
                nextUpdateCheck=timer.ElapsedMilliseconds+12*3600000;
                availableUpdate=latest;
                if(menuBar!=null)menuBar.UpdateAvailable=latest!=null;
                if(!manual && latest!=null && (prior==null || prior.Version!=latest.Version) && alert==null && updateCard==null)
                    Alert("LumaDock v"+latest.Version.ToString(3),
                        Ui.T("发现新版本，点击查看更新内容。","發現新版本，按一下檢視更新內容。","An update is available. Click to see what’s new."),false,null,
                        ()=>ShowUpdates(menuBar!=null?24:Width/2,menuBar!=null));
            } catch(Exception) {
                nextUpdateCheck=timer.ElapsedMilliseconds+3600000;
                if(!manual && prior!=null)return;
                updateFailure=Ui.T("暂时无法检查更新。请检查 GitHub 连接或稍后重试。","暫時無法檢查更新。請檢查 GitHub 連線或稍後再試。","Couldn’t check for updates. Check your connection to GitHub or try again later.");
            } finally {checkingUpdate=false;if(!closed)DrawUpdate();}
        }

        async void InstallUpdate()
        {
            if(closed || checkingUpdate || installingUpdate || availableUpdate==null)return;
            installingUpdate=true;updateFailure=null;downloadedBytes=0;packageVerified=false;DrawUpdate();
            var release=availableUpdate;
            try {
                IProgress<int> progress=new Progress<int>(bytes=>{
                    if(closed || !installingUpdate || packageVerified || release!=availableUpdate || bytes<=downloadedBytes)return;
                    downloadedBytes=bytes;
                    if(updateCard!=null)updateCard.Progress(bytes,false);
                });
                using(var job=await Task.Run(()=>UpdateInstall.Prepare(release,progress.Report))) {
                    if(closed)return;
                    downloadedBytes=release.Size;
                    packageVerified=true;
                    if(updateCard!=null) {
                        updateCard.Progress(downloadedBytes,true);
                        await Task.Delay(490);
                        if(closed)return;
                    }
                    job.Commit();
                    Close();
                    return;
                }
            } catch(UnauthorizedAccessException) {
                updateFailure=Ui.T("无法写入程序目录。请将程序移到有写入权限的文件夹。","無法寫入程式目錄。請將程式移到可寫入的資料夾。","Move LumaDock to a folder you can write to, then try again.");
            } catch(InvalidDataException) {
                updateFailure=Ui.T("版本已变化或校验失败。本次更新已取消。","版本已變更或驗證失敗。本次更新已取消。","The release changed or verification failed. The update was cancelled.");
            } catch(Exception) {
                updateFailure=Ui.T("暂时无法下载或安装更新，当前版本未更改。","暫時無法下載或安裝更新，目前版本未變更。","Couldn’t download or install the update. Your current version is unchanged.");
            }
            installingUpdate=false;availableUpdate=null;
            if(closed)return;
            if(menuBar!=null)menuBar.UpdateAvailable=false;
            nextUpdateCheck=timer.ElapsedMilliseconds+3600000;
            if(updateCard!=null)DrawUpdate();
            else Alert("LumaDock",updateFailure,true);
        }

        internal async void UpdateStarted(string[] args)
        {
            if(!UpdateInstall.Acknowledge(args))return;
            // Let the startup display reconciliation finish before showing a banner.
            await Task.Delay(650);
            if(closed)return;
            Alert("LumaDock v"+UpdateInstall.Current.ToString(3),args[0]=="--updated"?
                Ui.T("更新完成，已保留固定图标和设置。","更新完成，已保留釘選圖示和設定。","Updated. Your pins and preferences are intact."):
                Ui.T("更新未完成，已恢复原版本。","更新未完成，已還原原版本。","The update failed. The previous version was restored."),true);
        }
    }
}

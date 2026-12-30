using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Linq;

namespace LumaDock
{
    internal sealed partial class DockWindow
    {
        internal void TestUpdateCard()
        {
            string text=@"## 简体中文\n- 简体说明\n## 繁體中文\n- 繁體說明\n## English\n- English notes";
            string json=@"{""tag_name"":""v34.5.6"",""body"":"""+text+@""",""draft"":false,""prerelease"":false,""assets"":[{""name"":""LumaDock-Win11-x64.zip"",""state"":""uploaded"",""size"":170001,""digest"":""sha256:"+new string('a',64)+@""",""browser_download_url"":""https://github.com/kahomesl/LumaDock/releases/download/v34.5.6/LumaDock-Win11-x64.zip""}]}";
            var offer=ReleaseFeed.Parse(json,UpdateInstall.Current);
            var longOffer=ReleaseFeed.Parse(json.Replace(text,String.Concat(Enumerable.Repeat(@"- Long content\n",54))),UpdateInstall.Current);
            var empty=ReleaseFeed.Parse(json.Replace(text,""),UpdateInstall.Current);
            if(offer.Size!=170001 || !offer.Body.Contains("繁體說明"))throw new Exception("Release metadata");
            foreach(var lang in new[]{"zh-CN","zh-Hant-HK","en-US"}) {
                Ui.Use(lang);
                updateCard=new UpdatePanel(delegate{},delegate{},delegate{});
                foreach(string situation in new[]{"check","current","new","busy","failed","empty","long"}) {
                    checkingUpdate=situation=="check";
                    installingUpdate=situation=="busy";
                    availableUpdate=situation=="long"?longOffer:situation=="empty"?empty:situation=="new" || installingUpdate?offer:null;
                    updateFailure=situation=="failed"?"Test":null;
                    var menu=new Commands{Width=225};
                    UpdateEntry(menu,24,true);
                    var row=(Border)menu.Children[0];
                    var caption=(TextBlock)((Grid)row.Child).Children[0];
                    caption.Measure(new Size(Double.PositiveInfinity,33));
                    if(caption.DesiredSize.Width>225)throw new Exception("Menu overflow: "+caption.Text);
                    DrawUpdate();
                    updateCard.Arrange(new Rect(0,0,updateCard.Width,updateCard.Height));
                    updateCard.UpdateLayout();
                    if(situation=="long")Console.WriteLine("card {0}, notes {1}, extent {2}, scroll {3}",updateCard.Height,updateCard.Notes.ActualHeight,updateCard.Notes.ExtentHeight,updateCard.Notes.ScrollableHeight);
                    if(updateCard.Height>407 || updateCard.Height<100)throw new Exception("Card height");
                    if(situation=="new" && (!caption.Text.Contains("34.5.6") || updateCard.Notes==null))throw new Exception("Offer missing");
                    if(situation=="empty" && updateCard.Notes!=null)throw new Exception("Empty notes");
                    if(situation=="long" && updateCard.Notes.ScrollableHeight<=0)throw new Exception("Notes cannot scroll");
                    if(installingUpdate) {
                        foreach(int bytes in new[]{0,100,81000,170000,170001}) {
                            updateCard.Progress(bytes,false);
                            if(!updateCard.ProgressText.EndsWith((100L*bytes/offer.Size)+"%"))throw new Exception("Actual bytes");
                        }
                        string verifying=updateCard.StateText;
                        updateCard.Progress(offer.Size,true);
                        if(updateCard.StateText==verifying)throw new Exception("Verification state");
                    }
                }
            }
            Console.WriteLine("21 card states, real-byte percentages, verification and note scrolling passed");
        }
    }
    internal static class UpdateUiTests
    {
        [STAThread]static void Main()
        {
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var dock=new DockWindow();
            try {dock.TestUpdateCard();} finally {dock.Close();app.Shutdown();}
        }
    }
}

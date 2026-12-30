using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace LumaDock
{
    // Window titles are hints only. Never infer unread mail from arbitrary
    // document names, browser tabs, percentages, "99+" or taskbar flashes.
    internal static class BadgeCount
    {
        static readonly HashSet<string> ChatApps=new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "Weixin","WeChat","WXWork","WeCom","QQ","TIM","QQNT","Feishu","Lark","DingTalk",
            "Telegram","Signal","WhatsApp","Discord","DiscordPTB","DiscordCanary","Slack",
            "Teams","ms-teams","Skype","Messenger","LINE","Viber"
        };
        static readonly HashSet<string> MailApps=new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "Outlook","olk","Thunderbird","Foxmail","MailMaster","HxOutlook"
        };
        const RegexOptions Flags=RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        const string Number=@"(?<n>[0-9]{1,7})";
        static readonly Regex Unread=new Regex(
            @"(?:^|[\[\(（【|·\-–—])\s*(?:"+Number+@"\s*(?:[条條則封]?未[读讀](?:消息|邮件|郵件|訊息)?|[条條則]新(?:消息|訊息)|unread(?: messages?| emails?)?)"+
            @"|(?:未[读讀](?:消息|邮件|郵件|訊息)?|unread)\s*[:：]\s*"+Number+@")(?=\s*(?:$|[\]\)）】|,，·\-–—]))",Flags);
        static readonly Regex ChatTitle=new Regex(
            @"^(?:(?:微信|企业微信|企業微信|钉钉|釘釘|飞书|飛書|WeChat|Weixin|WeCom|QQ|TIM|Feishu|Lark|DingTalk|Telegram|Signal|WhatsApp|Discord|Slack|Microsoft Teams|Teams|Skype|Messenger|LINE|Viber)\s*)?"+
            @"(?:\("+Number+@"\)|\["+Number+@"\]|（"+Number+@"）|【"+Number+@"】)(?=$|\s|[|·\-–—])"+
            @"(?!\s*(?:tasks?\b|downloads?\b|uploads?\b|files?\b|任务|任務|下载|下載|上传|上傳|文件|檔案))",Flags);

        internal static int? Read(TaskItem item)
        {
            if(String.IsNullOrEmpty(item.Title))return null;
            bool chat=ChatApps.Contains(item.Name);
            if(!chat && !MailApps.Contains(item.Name))return null;
            var match=Unread.Match(item.Title);
            if(!match.Success && chat)match=ChatTitle.Match(item.Title);
            if(!match.Success)return null;
            return Int32.Parse(match.Groups["n"].Value,CultureInfo.InvariantCulture);
        }

        internal static int? ForApp(string key,List<TaskItem> windows)
        {
            int? total=null;
            foreach(var item in windows) {
                if(!Tasks.Matches(item,key))continue;
                var n=Read(item);
                if(n==null)continue;
                // Multiple windows often repeat the same account-wide total.
                if(total!=null && total!=n)return null;
                total=n;
            }
            return total;
        }
    }
}

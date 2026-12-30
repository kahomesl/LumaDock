using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Automation;
using System.Windows.Media;

namespace LumaDock
{
    // Only the session list exposed by the desktop client is eligible.
    // A virtualized list cannot be summed to get the global unread total.
    internal sealed class ChatPreview
    {
        public string Id,Name,Body;
        public int Unread;
        public bool Muted;
        public ImageSource Avatar;
        public TaskItem Owner;
        static readonly Regex Count=new Regex(@"^(?:\[(?<n>[0-9]{1,7})(?:\s*[条條則]| messages?)?\]|【(?<n>[0-9]{1,7})[条條則]】|(?<n>[0-9]{1,7})\s*(?:[条條則](?:新|未[读讀])(?:消息|訊息)|unread messages?))\s*",RegexOptions.IgnoreCase);
        static readonly Regex Time=new Regex(@"^(?:(?:昨天|今天|上午|下午|Yesterday|Today)\s*)?\d{1,2}:\d{2}(?:\s*[AP]M)?$|^(?:昨天|已?置[顶頂]|Pinned|Yesterday|星期[一二三四五六日天])$",RegexOptions.IgnoreCase);
        static bool MutedText(string s)
        {
            return s=="消息免打扰" || s=="消息免打擾" || s=="訊息免打擾" || s=="免打扰" || s=="免打擾" ||
                s=="Mute notifications" || s=="Notifications muted" || s=="Muted";
        }
        void Metadata(string s)
        {
            if(String.IsNullOrWhiteSpace(s))return;
            s=s.Trim();
            if(MutedText(s)){Muted=true;return;}
            var m=Count.Match(s);
            if(m.Success && m.Length==s.Length) {
                int n=Int32.Parse(m.Groups["n"].Value);
                if(Unread!=0 && Unread!=n)Muted=true; // Recycled row, inconsistent snapshot.
                else Unread=n;
            }
        }
        internal static ChatPreview Parse(string id,string text,string status=null,string help=null)
        {
            const string prefix="session_item_";
            if(String.IsNullOrWhiteSpace(text) || String.IsNullOrEmpty(id) ||
               !id.StartsWith(prefix,StringComparison.Ordinal) || id.Length==prefix.Length)return null;
            var parts=text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
            if(parts.Length==0)return null;
            var row=new ChatPreview{Id=id,Name=parts[0].Trim(),Body=""};
            int start=1;
            var count=Count.Match(row.Name);
            if(count.Success && parts.Length>=3 && count.Length==row.Name.Length &&
                id.Substring(prefix.Length)==parts[1].Trim()) {
                row.Metadata(row.Name);row.Name=parts[1].Trim();start++;
            }
            if(row.Name.Length==0)return null;
            for(int i=start;i<parts.Length;i++) {
                var line=parts[i].Trim();
                if(MutedText(line)){row.Muted=true;continue;}
                if(line.Length==0 || Time.IsMatch(line))continue;
                var m=Count.Match(line);
                if(m.Success) {
                    row.Metadata(m.Value);
                    line=line.Substring(m.Length).Trim();
                }
                if(line.StartsWith("[草稿]",StringComparison.Ordinal) || line.StartsWith("[Draft]",StringComparison.OrdinalIgnoreCase))
                    row.Muted=true;
                if(row.Body.Length==0 && line.Length>0){
                    int length=Math.Min(180,line.Length);
                    if(Char.IsHighSurrogate(line[length-1]))length--;
                    row.Body=line.Substring(0,length);
                }
            }
            row.Metadata(status);row.Metadata(help);
            return row;
        }
    }

    internal sealed class ChatSnapshot
    {
        public int? Total;
        public bool HasList;
        public readonly Dictionary<string,ChatPreview> Rows=new Dictionary<string,ChatPreview>();
        public ChatPreview Changed(Dictionary<string,int> previous,bool flash)
        {
            if(previous==null)return null;
            ChatPreview match=null;
            foreach(var row in Rows.Values) {
                int old;
                if(row.Muted || row.Unread<=0 ||
                   (!previous.TryGetValue(row.Id,out old) && !flash) || old>=row.Unread)continue;
                // A flash identifies an app, never a particular conversation.
                if(match!=null)return null;
                match=row;
            }
            return match!=null && match.Body.Length>0 ? match : null;
        }
    }

    internal static class ChatReader
    {
        static readonly Regex Total=new Regex(@"^(?:(?:微信|聊天|對話|Weixin|Chats|WeChat)\s*[,，:：]?\s*)?(?:\((?<n>[0-9]{1,7})\)|（(?<n>[0-9]{1,7})）|(?<n>[0-9]{1,7})\s*(?:[条條則](?:未[读讀](?:消息|訊息)?|新(?:消息|訊息))|unread(?: messages?)?)?)$",RegexOptions.IgnoreCase);
        internal static int? TotalFromTab(string text)
        {
            var m=Total.Match((text??"").Trim());
            return m.Success ? (int?)Int32.Parse(m.Groups["n"].Value) : null;
        }
        static Condition Property(AutomationProperty p,object value){return new PropertyCondition(p,value);}
        static AutomationElement Sessions(AutomationElement root)
        {
            var list=root.FindFirst(TreeScope.Descendants,new AndCondition(
                new OrCondition(Property(AutomationElement.ControlTypeProperty,ControlType.List),
                  Property(AutomationElement.ClassNameProperty,"mmui::XTableView")),
                new OrCondition(new[]{"会话","會話","對話","聊天列表","Chats","Chat list"}.Select(n=>Property(AutomationElement.NameProperty,n)).ToArray())));
            if(list!=null)return list;
            // Some Qt builds omit the accessible name on the list itself.
            foreach(AutomationElement table in root.FindAll(TreeScope.Descendants,
                Property(AutomationElement.ClassNameProperty,"mmui::XTableView"))) {
                var row=table.FindFirst(TreeScope.Children,Property(AutomationElement.ControlTypeProperty,ControlType.ListItem));
                if(row!=null && (row.Current.AutomationId??"").StartsWith("session_item_",StringComparison.Ordinal))return table;
            }
            return null;
        }
        static int? ReadTotal(AutomationElement root)
        {
            var tabs=root.FindAll(TreeScope.Descendants,Property(AutomationElement.ClassNameProperty,"mmui::XTabBarItem"));
            foreach(AutomationElement tab in tabs) {
                string name=tab.Current.Name??"";
                if(!Regex.IsMatch(name,@"^(微信|聊天|對話|Weixin|Chats|WeChat)(?:$|[\s,，:：(（0-9])"))continue;
                int? value=TotalFromTab(name)??TotalFromTab(tab.Current.ItemStatus)??TotalFromTab(tab.Current.HelpText);
                if(value.HasValue)return value;
                var description=AutomationProperty.LookupById(30159);
                if(description!=null)return TotalFromTab(tab.GetCurrentPropertyValue(description) as string);
            }
            return null;
        }
        static AutomationElement Root(TaskItem owner)
        {
            if(!Tasks.Weixin(owner) || !Tasks.Alive(owner))return null;
            var root=AutomationElement.FromHandle(owner.Handle);
            return root!=null && root.Current.ProcessId==owner.ProcessId ? root : null;
        }
        internal static ChatSnapshot Read(TaskItem owner,Dictionary<string,int> previous,bool flash,out ChatPreview change)
        {
            change=null;
            var root=Root(owner);
            if(root==null)return null;
            var result=new ChatSnapshot();
            try {result.Total=ReadTotal(root);}catch(InvalidOperationException){}
            var list=Sessions(root);
            if(list==null)return result;
            var elements=new Dictionary<string,AutomationElement>();
            {
                var cache=new CacheRequest();
                cache.Add(AutomationElement.AutomationIdProperty);
                cache.Add(AutomationElement.NameProperty);
                cache.Add(AutomationElement.ItemStatusProperty);
                cache.Add(AutomationElement.HelpTextProperty);
                cache.Add(AutomationElement.ProcessIdProperty);
                using(cache.Activate()) {
                    foreach(AutomationElement element in list.FindAll(TreeScope.Children,Condition.TrueCondition)) {
                        if(element.Cached.ProcessId!=owner.ProcessId)continue;
                        var row=ChatPreview.Parse(element.Cached.AutomationId,element.Cached.Name,
                            element.Cached.ItemStatus,element.Cached.HelpText);
                        if(row==null)continue;
                        if(result.Rows.ContainsKey(row.Id))return new ChatSnapshot{Total=result.Total};
                        row.Owner=owner;
                        result.Rows[row.Id]=row;elements[row.Id]=element;
                    }
                }
            }
            result.HasList=result.Rows.Count>0;
            change=result.Changed(previous,flash);
            if(change!=null) {
                try {change.Avatar=ChatAvatar.Read(owner,elements[change.Id],change.Id);}catch(Exception){}
            }
            return result;
        }

        // Resolve again after the user's click. Never select by screen position,
        // row order, display name alone, or a potentially stale UIA element.
        internal static bool Select(ChatPreview target)
        {
            var owner=target.Owner;
            var root=Root(owner);
            var list=root==null ? null : Sessions(root);
            if(list==null)return false;
            var rows=list.FindAll(TreeScope.Children,Property(AutomationElement.AutomationIdProperty,target.Id));
            if(rows.Count!=1)return false;
            var row=rows[0];
            var current=ChatPreview.Parse(row.Current.AutomationId,row.Current.Name);
            if(current==null || current.Name!=target.Name || row.Current.ProcessId!=owner.ProcessId ||
               !Tasks.Alive(owner) || Tasks.Foreground()!=owner.Handle)return false;
            object pattern;
            if(row.TryGetCurrentPattern(SelectionItemPattern.Pattern,out pattern))
                ((SelectionItemPattern)pattern).Select();
            else if(row.TryGetCurrentPattern(InvokePattern.Pattern,out pattern))
                ((InvokePattern)pattern).Invoke();
            else return false;
            return true;
        }
    }
}

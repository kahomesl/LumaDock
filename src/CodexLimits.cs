using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace LumaDock
{
    internal sealed class CodexWindow
    {
        public double Remaining;
        public int Minutes;
        public DateTime Reset;
        public bool Valid, Expired;

        internal CodexWindow At(DateTime now)
        {
            if(Reset==DateTime.MinValue || Expired==(Reset<=now))return this;
            var copy=(CodexWindow)MemberwiseClone();
            copy.Expired=Reset<=now;
            copy.Valid=!copy.Expired;
            return copy;
        }
    }

    internal sealed class CodexLimits
    {
        public string Plan="";
        public DateTime Updated;
        public CodexWindow Short=new CodexWindow(), Weekly=new CodexWindow();
    }

    internal sealed partial class TokenReader
    {
        CodexLimits limits=new CodexLimits();
        ulong quotaSource,latestSource;
        bool probed;
        long latestTicks;

        CodexLimits CurrentLimits()
        {
            DateTime now=DateTime.Now;
            var brief=limits.Short.At(now);
            var week=limits.Weekly.At(now);
            if(brief!=limits.Short || week!=limits.Weekly)
                limits=new CodexLimits {Plan=limits.Plan,Updated=limits.Updated,Short=brief,Weekly=week};
            return limits;
        }

        // The existing count index stores no quota history. Bootstrap from just the
        // latest file tails, then take updates from the ordinary incremental scan.
        void ProbeLimits(string projects)
        {
            if(probed) {
                if(latestSource==0)return;
                var origin=queue.Find(f=>Fingerprint(f.FullName)==latestSource);
                Log before;
                if(origin!=null && (!index.TryGetValue(latestSource,out before) || origin.Length>before.Length ||
                    (origin.Length==before.Length && origin.LastWriteTimeUtc.Ticks==before.Stamp)))return;
                limits=new CodexLimits(); latestTicks=0; latestSource=0;
            }
            probed=true;
            int left=16;
            foreach(var file in queue) {
                if(file.FullName.StartsWith(projects+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))continue;
                if(left--==0)break;
                try {
                    using(var stream=new FileStream(file.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                        quotaSource=Fingerprint(file.FullName);
                        long offset=stream.Position=Math.Max(0,stream.Length-block.Length);
                        int size=stream.Read(block,0,block.Length);
                        int at=offset==0?0:Array.IndexOf(block,(byte)10,0,size)+1;
                        if(offset!=0 && at==0)continue;
                        while(at<size) {
                            int end=Array.IndexOf(block,(byte)10,at,size-at);
                            if(end<0)end=size;
                            int head=Math.Min(end,at+1024);
                            if(Is(block,Field(block,at,head,"type"),head,"event_msg")) {
                                int p=Field(block,at,head,"payload");
                                if(Is(block,Field(block,p,head,"type"),head,"token_count")) LimitEvent(block,at,p,end);
                            }
                            at=end+1;
                        }
                    }
                } catch(IOException) { }
                  catch(UnauthorizedAccessException) { }
            }
            Array.Clear(block,0,block.Length);
        }

        // Only a single general Codex snapshot supplies all displayed fields.
        // A model bucket or a previous session cannot fill in its missing windows.
        void LimitEvent(byte[] b,int start,int payload,int end)
        {
            while(end>start && b[end-1]<=32)end--;
            if(end<=start || b[end-1]!='}')return;
            int p=Field(b,payload,Math.Min(end,payload+8192),"rate_limits");
            if(p<0 || b[p]!='{')return;
            end=ObjectEnd(b,p,Math.Min(end,p+4096));
            if(end<0)return;
            int id=Field(b,p,end,"limit_id");
            if(id>=0 && b[id]!='n' && !Is(b,id,end,"codex"))return;
            if(id<0 || b[id]=='n') {
                int name=Field(b,p,end,"limit_name");
                if(name>=0 && b[name]!='n' && !Is(b,name,end,"codex") && !Is(b,name,end,"Codex"))return;
            }
            int t=Field(b,start,end,"timestamp");
            if(t<0 || b[t++]!='"')return;
            int stop=Array.IndexOf(b,(byte)'"',t,Math.Min(end-t,48));
            DateTimeOffset time;
            if(stop<=t || !DateTimeOffset.TryParse(Encoding.ASCII.GetString(b,t,stop-t),CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,out time) || time.UtcTicks<latestTicks)return;
            var next=new CodexLimits {Updated=time.LocalDateTime};
            int plan=Field(b,p,end,"plan_type");
            if(Is(b,plan,end,"plus"))next.Plan="Plus";
            else if(Is(b,plan,end,"pro"))next.Plan="Pro";
            else if(Is(b,plan,end,"prolite") || Is(b,plan,end,"pro_lite"))next.Plan="Pro Lite";
            else if(Is(b,plan,end,"promax"))next.Plan="Pro Max";
            else if(Is(b,plan,end,"free"))next.Plan="Free";
            else if(Is(b,plan,end,"go"))next.Plan="Go";
            else if(Is(b,plan,end,"team"))next.Plan="Team";
            else if(Is(b,plan,end,"business") || Is(b,plan,end,"business_cbp_usage_based"))next.Plan="Business";
            else if(Is(b,plan,end,"enterprise") || Is(b,plan,end,"enterprise_cbp_usage_based"))next.Plan="Enterprise";
            else if(Is(b,plan,end,"edu") || Is(b,plan,end,"education"))next.Plan="Edu";
            Window(next,b,Field(b,p,end,"primary"),end);
            Window(next,b,Field(b,p,end,"secondary"),end);
            latestTicks=time.UtcTicks; latestSource=quotaSource;
            limits=next;
        }

        static int ObjectEnd(byte[] b,int at,int end)
        {
            bool quoted=false;
            int depth=0;
            for(int i=at;i<end;i++) {
                if(quoted && b[i]=='\\') { i++; continue; }
                if(b[i]=='"')quoted=!quoted;
                else if(!quoted && b[i]=='{')depth++;
                else if(!quoted && b[i]=='}' && --depth==0)return i+1;
            }
            return -1;
        }

        static void Window(CodexLimits next,byte[] b,int p,int end)
        {
            if(p<0 || b[p]!='{')return;
            int stop=Array.IndexOf(b,(byte)'}',p,end-p);
            if(stop<0)return;
            long minutes=Number(b,p,stop,"window_minutes");
            if(minutes<=0 || (minutes>=1440 && minutes!=10080))return;
            long unix=Number(b,p,stop,"resets_at");
            int used=Field(b,p,stop,"used_percent");
            if(unix<=0 || unix>253402300799L || used<0 || b[used]<'0' || b[used]>'9')return;
            int n=used;
            while(n<stop && (b[n]=='.' || b[n]>='0' && b[n]<='9'))n++;
            double percent;
            if(n-used>24 || (n<stop && b[n]!=',' && b[n]>32) || !double.TryParse(Encoding.ASCII.GetString(b,used,n-used),
                NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out percent) || percent>100)return;
            var slot=minutes==10080?next.Weekly:next.Short;
            slot.Minutes=(int)minutes;
            slot.Remaining=100-percent;
            slot.Reset=DateTimeOffset.FromUnixTimeSeconds(unix).LocalDateTime;
            slot.Valid=slot.Reset>DateTime.Now;
            slot.Expired=!slot.Valid;
        }
    }
}

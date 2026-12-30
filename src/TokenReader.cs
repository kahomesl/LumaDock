using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace LumaDock
{
    internal struct TokenCounts
    {
        // Cached and CacheWrite are subsets of Input. Reasoning is a subset of Output.
        public long Input, Output, Cached, CacheWrite, Reasoning;
        public long Total { get { return Input + Output; } }
        public static TokenCounts operator +(TokenCounts a, TokenCounts b)
        {
            return new TokenCounts { Input=a.Input+b.Input, Output=a.Output+b.Output, Cached=a.Cached+b.Cached,
                CacheWrite=a.CacheWrite+b.CacheWrite, Reasoning=a.Reasoning+b.Reasoning };
        }
        internal TokenCounts Since(TokenCounts before)
        {
            if (Input<before.Input || Output<before.Output) return this;
            return new TokenCounts { Input=Input-before.Input, Output=Output-before.Output,
                Cached=Math.Max(0,Cached-before.Cached), CacheWrite=Math.Max(0,CacheWrite-before.CacheWrite),
                Reasoning=Math.Max(0,Reasoning-before.Reasoning) };
        }
    }

    internal sealed class TokenReport
    {
        public TokenCounts Today, Month, All, Latest, Codex, Claude, CodexToday, ClaudeToday;
        public DateTime LastUpdate;
        public string LatestProvider="";
        public bool Partial, Loading;
        public CodexLimits Limits=new CodexLimits();
        internal TokenReport WithLimits(CodexLimits current)
        {
            if(Limits==current)return this;
            var copy=(TokenReport)MemberwiseClone();
            copy.Limits=current;
            return copy;
        }
    }

    // One background reader, called serially. The index contains only counters, times,
    // byte offsets and numeric fingerprints. No log lines, names or paths are persisted.
    internal sealed partial class TokenReader
    {
        const int MiB=1024*1024, Magic=0x4C544B02;
        readonly string codex,claude,cache;
        readonly byte[] block=new byte[256*1024], fragment=new byte[16384];
        readonly Dictionary<ulong,Log> index=new Dictionary<ulong,Log>();
        readonly List<FileInfo> queue=new List<FileInfo>();
        readonly HashSet<ulong> seen=new HashSet<ulong>();
        readonly Dictionary<ulong,Log> sessions=new Dictionary<ulong,Log>();
        readonly Dictionary<ulong,MessageRef> messages=new Dictionary<ulong,MessageRef>();
        readonly Dictionary<ulong,TokenCounts> totals=new Dictionary<ulong,TokenCounts>();
        bool loaded,dirty,scanError;
        int cursor;
        DateTime lastSave,lastDay;
        TokenReport previousReport;

        struct Sample
        {
            public long Ticks;
            public ulong Key;
            public TokenCounts Count;
        }
        // Rows do not change during aggregation. Keep only the winning row's
        // location instead of copying each 56-byte sample into a second index.
        struct MessageRef
        {
            public Log File;
            public int Index;
            public Sample Row {get{return File.Rows[Index];}}
        }
        sealed class Log
        {
            public ulong Session,Parent;
            public long Offset,Length,Stamp;
            public bool Claude;
            public TokenCounts FirstLast;
            public List<Sample> Rows=new List<Sample>();
            bool monotonic=true;
            public void Add(Sample row)
            {
                if(Rows.Count!=0 && row.Count.Total<Rows[Rows.Count-1].Count.Total) monotonic=false;
                Rows.Add(row);
            }
            // Normal Codex counters increase monotonically. Search in place rather
            // than building a second index containing every parent snapshot.
            public bool Contains(TokenCounts value)
            {
                if(!monotonic) {
                    foreach(var row in Rows) if(Signature(row.Count)==Signature(value))return true;
                    return false;
                }
                int lo=0,hi=Rows.Count-1;
                while(lo<=hi) {
                    int mid=(lo+hi)/2;
                    var current=Rows[mid].Count;
                    if(current.Total==value.Total)return Signature(current)==Signature(value);
                    if(current.Total<value.Total)lo=mid+1;else hi=mid-1;
                }
                return false;
            }
        }

        public TokenReader() : this(Home("CODEX_HOME",".codex"),Home("CLAUDE_CONFIG_DIR",".claude"),
            Path.Combine(Layout.Folder,"token-usage.bin")) { }
        internal TokenReader(string codexHome,string claudeHome,string cacheFile)
        { codex=codexHome; claude=claudeHome; cache=cacheFile; }
        static string Home(string variable,string name)
        {
            string path=Environment.GetEnvironmentVariable(variable);
            return String.IsNullOrWhiteSpace(path) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),name) : path;
        }

        // Discover new, moved or deleted files without following directory junctions.
        static void Files(string folder,List<FileInfo> files,TokenReport result)
        {
            try {
                if (folder.StartsWith(@"\\") || !Directory.Exists(folder)) return;
                var dir=new DirectoryInfo(folder);
                if ((dir.Attributes&FileAttributes.ReparsePoint)!=0) return;
                foreach(var file in dir.EnumerateFiles("*.jsonl"))
                    if ((file.Attributes&FileAttributes.ReparsePoint)==0) files.Add(file);
                foreach(var child in dir.EnumerateDirectories()) Files(child.FullName,files,result);
            } catch(IOException) { result.Partial=true; }
              catch(UnauthorizedAccessException) { result.Partial=true; }
        }

        public TokenReport Read()
        {
            if (!loaded) { Load(); loaded=true; }
            var r=new TokenReport {Partial=scanError};
            string projects=Path.Combine(claude,"projects");
            bool continuing=queue.Count>0;
            if(!continuing) {
                Files(Path.Combine(codex,"sessions"),queue,r);
                Files(Path.Combine(codex,"archived_sessions"),queue,r);
                Files(projects,queue,r);
                queue.Sort((a,b)=>b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
                ProbeLimits(projects);
                seen.Clear();
                cursor=0;
            }
            long budget=192L*MiB;
            bool changed=continuing;
            for(;cursor<queue.Count;cursor++) {
                var f=queue[cursor];
                ulong key=Fingerprint(f.FullName);
                seen.Add(key);
                try {
                    Log log;
                    long stamp=f.LastWriteTimeUtc.Ticks, length=f.Length;
                    if (!index.TryGetValue(key,out log) || length<log.Length ||
                        (length==log.Length && stamp!=log.Stamp)) {
                        log=new Log {Session=key, Claude=f.FullName.StartsWith(projects+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)};
                        index[key]=log;
                        changed=dirty=true;
                    }
                    if (log.Offset>=length) continue;
                    if (budget<=0) break;
                    log.Length=length; log.Stamp=stamp;
                    quotaSource=key;
                    long before=log.Offset;
                    int oldCount=log.Rows.Count;
                    bool done=Scan(f.FullName,log,budget);
                    budget-=log.Offset-before;
                    dirty=true;
                    if(log.Rows.Count!=oldCount)changed=true;
                    if(!done)break;
                } catch(IOException) { r.Partial=true; }
                  catch(UnauthorizedAccessException) { r.Partial=true; }
            }
            if(budget<192L*MiB) { Array.Clear(block,0,block.Length); Array.Clear(fragment,0,fragment.Length); }
            // Keep one discovery pass across all cold-read slices and summarize only
            // at the end, when the parent and archived files are available too.
            if(cursor<queue.Count) { scanError=r.Partial; r.Loading=true; r.Limits=CurrentLimits(); return r; }
            queue.Clear(); scanError=false;
            if (!r.Partial) foreach(ulong key in index.Keys.Where(k=>!seen.Contains(k)).ToArray()) {
                index.Remove(key); changed=dirty=true;
            }
            if(!changed && !r.Partial && lastDay==DateTime.Today &&
                previousReport!=null && !previousReport.Partial)r=previousReport;
            else Aggregate(r);
            r=r.WithLimits(CurrentLimits());
            lastDay=DateTime.Today; previousReport=r;
            if (dirty && (continuing || DateTime.UtcNow-lastSave>TimeSpan.FromMinutes(2))) Save();
            return r;
        }

        // Commit only complete lines, so an append in progress is retried. No allocation
        // depends on the physical line length, even for multi-megabyte tool responses.
        bool Scan(string path,Log log,long budget)
        {
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,
                4096,FileOptions.SequentialScan)) {
                long start=stream.Position=log.Offset;
                int used=0;
                while(stream.Position<log.Length) {
                    long pos=stream.Position;
                    int size=stream.Read(block,0,(int)Math.Min(block.Length,log.Length-pos));
                    if(size==0) break;
                    int at=0;
                    while(at<size) {
                        int end=Array.IndexOf(block,(byte)10,at,size-at);
                        if(end<0) { Append(ref used,at,size-at); break; }
                        if(used==0) Parse(log,block,at,end);
                        else { Append(ref used,at,end-at); Parse(log,fragment,0,used); used=0; }
                        at=end+1;
                        log.Offset=pos+at;
                    }
                    if(log.Offset>start && stream.Position-start>=budget && stream.Position<log.Length) return false;
                }
                if(used>0 && fragment[used-1]=='}') {
                    Parse(log,fragment,0,used);
                    log.Offset=stream.Position;
                }
                return true;
            }
        }
        void Append(ref int used,int at,int count)
        {
            int half=fragment.Length/2;
            if(used+count>fragment.Length) {
                if(used<half) Buffer.BlockCopy(block,at,fragment,used,half-used);
                int keep=Math.Min(half,count);
                if(keep<half) Buffer.BlockCopy(fragment,used-half+keep,fragment,half,half-keep);
                at+=count-keep; count=keep; used=fragment.Length-keep;
            }
            Buffer.BlockCopy(block,at,fragment,used,count);
            used+=count;
        }

        static ulong Fingerprint(string value)
        {
            ulong h=14695981039346656037UL;
            foreach(char c in value) h=unchecked((h^c)*1099511628211UL);
            return h;
        }
        // Match unescaped JSON keys without decoding messages or identifiers.
        static int Field(byte[] b,int at,int end,string key)
        {
            if(at<0)return -1;
            for(int i=at;i+key.Length+2<end;i++) {
                if(b[i]!='"' || b[i+1]!=key[0] || (i>at && b[i-1]=='\\')) continue;
                int n=1;
                while(n<key.Length && b[i+1+n]==key[n]) n++;
                if(n!=key.Length || b[i+1+n]!='"')continue;
                int p=i+2+n;
                while(p<end && b[p]<=32)p++;
                if(p>=end || b[p++]!=':')continue;
                while(p<end && b[p]<=32)p++;
                if(p<end)return p;
            }
            return -1;
        }
        static bool Is(byte[] b,int at,int end,string text)
        {
            if(at<0 || at+text.Length+1>=end || b[at]!='"')return false;
            for(int i=0;i<text.Length;i++) if(b[at+1+i]!=text[i])return false;
            return b[at+text.Length+1]=='"';
        }
        static ulong Id(byte[] b,int at,int end,string key)
        {
            int p=Field(b,at,end,key);
            if(p<0 || b[p]!='"') return 0;
            ulong h=14695981039346656037UL;
            for(int i=p+1;i<Math.Min(end,p+256);i++) {
                if(b[i]=='"')return i>p+1?h:0;
                h=unchecked((h^b[i])*1099511628211UL);
            }
            return 0;
        }
        static long Number(byte[] b,int at,int end,string key)
        {
            int p=Field(b,at,end,key);
            long value=0;
            if(p>=0)while(p<end && b[p]>='0' && b[p]<='9') {
                value=value*10+b[p++]-'0';
                if(value>10000000000000L)return 0;
            }
            return value;
        }
        static TokenCounts Usage(byte[] b,int p,int end,bool claude)
        {
            if(p<0 || b[p]!='{')return new TokenCounts();
            int limit=Math.Min(p+2048,end);
            if(!claude) {
                limit=Array.IndexOf(b,(byte)'}',p,limit-p);
                if(limit<0)return new TokenCounts();
            }
            var c=new TokenCounts { Input=Number(b,p,limit,"input_tokens"), Output=Number(b,p,limit,"output_tokens"),
                Cached=Number(b,p,limit,claude?"cache_read_input_tokens":"cached_input_tokens"),
                CacheWrite=Number(b,p,limit,claude?"cache_creation_input_tokens":"cache_write_input_tokens"),
                Reasoning=Number(b,p,limit,"reasoning_output_tokens") };
            if(claude)c.Input+=c.Cached+c.CacheWrite;
            return c;
        }
        void Parse(Log log,byte[] b,int start,int end)
        {
            int head=Math.Min(end,start+1024);
            int kind=Field(b,start,head,"type");
            TokenCounts count;
            ulong key;
            if(log.Claude) {
                int message=Field(b,start,head,"message");
                if(message<0)return;
                if(!Is(b,kind,head,"assistant") && !Is(b,Field(b,message,head,"role"),head,"assistant"))return;
                count=Usage(b,Field(b,message,end,"usage"),end,true);
                key=Id(b,message,end,"id");
                if(key==0)key=Id(b,start,end,"requestId");
                ulong session=Id(b,start,end,"sessionId");
                if(session!=0)log.Session=session;
            } else {
                if(kind<0)return;
                int p=Field(b,start,head,"payload");
                if(p<0)return;
                if(Is(b,kind,head,"session_meta")) {
                    if(log.Rows.Count>0 || log.Parent!=0)return;
                    ulong session=Id(b,p,head,"id");
                    if(session!=0)log.Session=session;
                    log.Parent=Id(b,p,head,"forked_from_id");
                    if(log.Parent==0)log.Parent=Id(b,p,head,"parent_thread_id");
                    return;
                }
                if(!Is(b,kind,head,"event_msg") || !Is(b,Field(b,p,head,"type"),head,"token_count"))return;
                // Quotas can change even when info is null or the total has not advanced.
                LimitEvent(b,start,p,end);
                int info=Field(b,p,head,"info");
                if(info<0 || b[info]!='{')return;
                end=Math.Min(end,start+4096);
                count=Usage(b,Field(b,info,end,"total_token_usage"),end,false);
                if(count.Total==0) {
                    count=Usage(b,Field(b,info,end,"last_token_usage"),end,false);
                    if(count.Total==0)return;
                    if(log.Rows.Count>0)count+=log.Rows[log.Rows.Count-1].Count;
                } else if(log.Rows.Count==0)log.FirstLast=Usage(b,Field(b,info,end,"last_token_usage"),end,false);
                else if(count.Total==log.Rows[log.Rows.Count-1].Count.Total)return;
                key=Id(b,start,end,"thread_id");
            }
            if(count.Total==0)return;
            int stamp=Field(b,start,end,"timestamp");
            if(stamp<0 || b[stamp++]!='"')return;
            int stop=Array.IndexOf(b,(byte)'"',stamp,Math.Min(48,end-stamp));
            DateTimeOffset time;
            if(stop<=stamp || !DateTimeOffset.TryParse(Encoding.ASCII.GetString(b,stamp,stop-stamp),
                CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out time))return;
            log.Add(new Sample {Ticks=time.UtcTicks,Count=count,Key=key});
        }

        static ulong Signature(TokenCounts c)
        {
            return unchecked((ulong)((((c.Input*1000003+c.Output)*1000003+c.Cached)*1000003+c.Reasoning)*1000003+c.CacheWrite));
        }
        void Aggregate(TokenReport report)
        {
            sessions.Clear(); messages.Clear(); totals.Clear();
            foreach(var log in index.Values) {
                if(log.Rows.Count==0)continue;
                if(!log.Claude) {
                    Log existing;
                    if(!sessions.TryGetValue(log.Session,out existing)) sessions[log.Session]=log;
                    else {
                        // One thread can span multiple rollouts. Merge continuations as
                        // well as archived copies before computing cumulative differences.
                        var first=existing.Rows[0].Ticks<=log.Rows[0].Ticks?existing:log;
                        var merged=new Log {Session=first.Session,Parent=first.Parent,FirstLast=first.FirstLast};
                        merged.Rows.Capacity=Math.Max(existing.Rows.Count,log.Rows.Count);
                        var fingerprints=new HashSet<ulong>();
                        int a=0,b=0;
                        while(a<existing.Rows.Count || b<log.Rows.Count) {
                            var row=b>=log.Rows.Count || a<existing.Rows.Count && existing.Rows[a].Ticks<=log.Rows[b].Ticks?
                                existing.Rows[a++]:log.Rows[b++];
                            if(fingerprints.Add(Signature(row.Count)))merged.Add(row);
                        }
                        sessions[log.Session]=merged;
                    }
                } else for(int i=0;i<log.Rows.Count;i++) {
                    var row=log.Rows[i];
                    ulong key=row.Key!=0?row.Key:(ulong)row.Ticks^Signature(row.Count);
                    MessageRef prev;
                    if(messages.TryGetValue(key,out prev) && prev.Row.Count.Total>=row.Count.Total) continue;
                    messages[key]=new MessageRef{File=log,Index=i};
                }
            }
            DateTime day=DateTime.Today;
            ulong latest=0;
            Action<ulong,bool,long,TokenCounts> add=delegate(ulong id,bool isClaude,long ticks,TokenCounts delta) {
                if(delta.Total<=0)return;
                DateTime local=new DateTime(ticks,DateTimeKind.Utc).ToLocalTime();
                if(local.Date==day) {
                    if(isClaude) report.ClaudeToday+=delta; else report.CodexToday+=delta;
                }
                if(local.Year==day.Year && local.Month==day.Month)report.Month+=delta;
                if(isClaude)report.Claude+=delta; else report.Codex+=delta;
                TokenCounts sum;
                totals.TryGetValue(id,out sum); totals[id]=sum+delta;
                if(local>report.LastUpdate) {
                    latest=id; report.LastUpdate=local; report.LatestProvider=isClaude?"Claude Code":"Codex";
                }
            };
            foreach(var item in messages.Values){
                var row=item.Row;
                add(item.File.Session,true,row.Ticks,row.Count);
            }
            messages.Clear();
            foreach(var log in sessions.Values) {
                Log inherited;
                sessions.TryGetValue(log.Parent,out inherited);
                bool prefix=log.Parent!=0;
                TokenCounts previous=new TokenCounts();
                foreach(var row in log.Rows) {
                    var count=row.Count;
                    var delta=count.Since(previous);
                    bool copied=(log.Parent!=0 && row.Key!=0 && row.Key!=log.Session) ||
                        (prefix && row.Key==0 && inherited!=null && inherited.Contains(count));
                    if(!copied && prefix && previous.Total==0 && log.FirstLast.Total>0 &&
                        count.Total>log.FirstLast.Total) {
                        var prior=count.Since(log.FirstLast);
                        if(inherited==null || inherited.Contains(prior))delta=log.FirstLast;
                    }
                    previous=count;
                    if(copied)continue;
                    if(prefix && inherited==null && row.Key==0 && !report.Loading)report.Partial=true;
                    prefix=false;
                    add(log.Session,false,row.Ticks,delta);
                }
            }
            // Merged rollouts are temporary. Only the original rows in index
            // are needed between refreshes, including for future fork checks.
            sessions.Clear();
            report.Today=report.ClaudeToday+report.CodexToday;
            report.All=report.Claude+report.Codex;
            totals.TryGetValue(latest,out report.Latest);
        }

        static TokenCounts Get(BinaryReader reader)
        {
            return new TokenCounts { Input=reader.ReadInt64(),Output=reader.ReadInt64(),Cached=reader.ReadInt64(),
                CacheWrite=reader.ReadInt64(),Reasoning=reader.ReadInt64() };
        }
        static void Put(BinaryWriter writer,TokenCounts c)
        { writer.Write(c.Input); writer.Write(c.Output); writer.Write(c.Cached); writer.Write(c.CacheWrite); writer.Write(c.Reasoning); }
        void Load()
        {
            if(!File.Exists(cache)) return;
            try {
                using(var reader=new BinaryReader(File.OpenRead(cache))) {
                    if(reader.BaseStream.Length>32L*MiB || reader.ReadInt32()!=Magic)return;
                    while(reader.BaseStream.Position<reader.BaseStream.Length) {
                        ulong key=reader.ReadUInt64();
                        var log=new Log {Session=reader.ReadUInt64(),Parent=reader.ReadUInt64(),
                            Offset=reader.ReadInt64(),Length=reader.ReadInt64(),Stamp=reader.ReadInt64(),
                            Claude=reader.ReadBoolean(),FirstLast=Get(reader)};
                        int rows=reader.ReadInt32();
                        if(rows<0 || rows>500000 || log.Offset<0 || log.Offset>log.Length || index.Count>50000)throw new IOException();
                        log.Rows.Capacity=rows;
                        for(int i=0;i<rows;i++) {
                            long ticks=reader.ReadInt64();
                            if(ticks<0 || ticks>DateTime.MaxValue.Ticks)throw new IOException();
                            log.Add(new Sample {Ticks=ticks,Key=reader.ReadUInt64(),Count=Get(reader)});
                        }
                        index[key]=log;
                    }
                    lastSave=DateTime.UtcNow;
                }
            } catch(IOException) { index.Clear(); }
              catch(UnauthorizedAccessException) { index.Clear(); }
        }
        void Save()
        {
            lastSave=DateTime.UtcNow;
            if(index.Count>50000 || index.Values.Sum(x=>93L+56L*x.Rows.Count)>32L*MiB-4)return;
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(cache));
                string tmp=cache+".tmp";
                using(var writer=new BinaryWriter(File.Create(tmp))) {
                    writer.Write(Magic);
                    foreach(var pair in index) {
                        Log log=pair.Value;
                        writer.Write(pair.Key); writer.Write(log.Session); writer.Write(log.Parent);
                        writer.Write(log.Offset); writer.Write(log.Length); writer.Write(log.Stamp);
                        writer.Write(log.Claude); Put(writer,log.FirstLast); writer.Write(log.Rows.Count);
                        foreach(var row in log.Rows) { writer.Write(row.Ticks); writer.Write(row.Key); Put(writer,row.Count); }
                    }
                }
                if(File.Exists(cache)) File.Replace(tmp,cache,null); else File.Move(tmp,cache);
                dirty=false;
            } catch(IOException) { }
              catch(UnauthorizedAccessException) { }
        }
    }
}

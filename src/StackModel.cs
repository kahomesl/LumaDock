using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace LumaDock
{
    // Locations are relative to the free work area, including the Dock reserve.
    // Only references dropped by the user are persisted. Never serialize scans.
    [DataContract]
    internal sealed class DeskZone
    {
        [DataMember] internal string Name;
        [DataMember] internal double X,Y,Width=334,Height=268;
        [DataMember] internal bool Rolled;
        [DataMember(EmitDefaultValue=false)] internal int StackMode;
        [DataMember] internal string Folder;
        [DataMember] internal List<string> Links=new List<string>();
        internal bool Mapped {get{return !String.IsNullOrEmpty(Folder);}}

        internal Rect Place(Rect area)
        {
            double width=Math.Min(area.Width,Math.Max(228,Width));
            double height=Math.Min(area.Height,Rolled?44:Math.Max(156,Height));
            return new Rect(Math.Round(area.Left+(area.Width-width)*X),Math.Round(area.Top+(area.Height-height)*Y),width,height);
        }

        internal void Remember(Rect area,Rect box)
        {
            if(area.Width>box.Width)X=Math.Max(0,Math.Min(1,(box.Left-area.Left)/(area.Width-box.Width)));
            if(area.Height>box.Height)Y=Math.Max(0,Math.Min(1,(box.Top-area.Top)/(area.Height-box.Height)));
        }

        internal static bool Local(string path)
        {
            return !String.IsNullOrEmpty(path) && path.Length>2 && Char.IsLetter(path[0]) &&
                path[1]==':' && path[2]=='\\' && path.IndexOf(':',2)<0 && path.IndexOfAny(Path.GetInvalidPathChars())<0;
        }
        internal void Add(IEnumerable<string> paths)
        {
            if(Mapped)return;
            var known=new HashSet<string>(Links,StringComparer.OrdinalIgnoreCase);
            foreach(string path in paths)if(Local(path) && known.Add(path))Links.Add(path);
        }
    }

    [DataContract]
    internal sealed class DeskPreferences
    {
        [DataMember] internal bool Enabled=true;
        [DataMember] internal bool Stacks=true;
        [DataMember] internal bool Recent=true;
        [DataMember] internal List<DeskZone> Zones=new List<DeskZone>();
        [DataMember] internal Dictionary<string,int> Overrides=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        [DataMember] internal List<int> Hidden=new List<int>();
        // Saved by kind even when a group is hidden or temporarily empty. Grid is the default.
        [DataMember] internal Dictionary<int,int> StackModes=new Dictionary<int,int>();

        static bool Category(int kind)
        {
            return kind!=0 && kind!=DeskGroup.Unsorted && Array.IndexOf(DeskGroup.Order,kind)>=0;
        }
        int Destination(string path,int original)
        {
            int kind;
            if(!Overrides.TryGetValue(path,out kind))kind=original;
            return Hidden.Contains(kind)?DeskGroup.Unsorted:kind;
        }
        internal DeskGroup[] View(DeskGroup[] original)
        {
            if(original==null)return new DeskGroup[0];
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var buckets=new Dictionary<int,List<string>>();
            foreach(var group in original) {
                if(group.Kind==0)continue;
                foreach(string path in group.Paths) {
                    if(!seen.Add(path))continue;
                    int kind=Destination(path,group.Kind);
                    List<string> paths;
                    if(!buckets.TryGetValue(kind,out paths))buckets[kind]=paths=new List<string>();
                    paths.Add(path);
                }
            }
            // A saved rule can only redirect an existing item, never introduce a path.
            if(Overrides.Count>0)foreach(var key in Overrides.Keys.Where(k=>!seen.Contains(k)).ToArray())
                Overrides.Remove(key);
            var result=new List<DeskGroup>();
            foreach(int kind in DeskGroup.Order) {
                if(kind==0 && Recent) {
                    var recent=original.FirstOrDefault(g=>g.Kind==0 && g.Paths.Length!=0);
                    if(recent!=null)result.Add(recent);
                }
                List<string> paths;
                if(buckets.TryGetValue(kind,out paths))result.Add(new DeskGroup{Kind=kind,Paths=paths.ToArray()});
            }
            return result.ToArray();
        }
        internal bool Assign(DeskGroup[] original,string path,int kind)
        {
            if(original==null || (!DeskZone.Local(path) && !SystemTools.IsTool(path)) ||
                (!Category(kind) && kind!=DeskGroup.Unsorted))return false;
            int source=0;
            bool visible=false;
            foreach(var group in original) {
                if(group.Kind==0)continue;
                foreach(string item in group.Paths) {
                    if(String.Equals(path,item,StringComparison.OrdinalIgnoreCase))source=group.Kind;
                    if(!visible && Destination(item,group.Kind)==kind)visible=true;
                }
                if(visible && source!=0)break;
            }
            if(!visible || source==0 || Destination(path,source)==kind)return false;
            if(source==kind)return ResetItem(path);
            Overrides[path]=kind;
            return true;
        }
        internal bool HideGroup(int kind)
        {
            if(kind==0 && Recent){Recent=false;return true;}
            if(!Category(kind) || Hidden.Contains(kind))return false;
            Hidden.Add(kind);
            return true;
        }
        internal bool ResetItem(string path){return path!=null && Overrides.Remove(path);}
        internal void RestoreGroups()
        {
            Hidden.Clear();
            foreach(var pair in Overrides.Where(p=>p.Value==DeskGroup.Unsorted).ToArray())Overrides.Remove(pair.Key);
        }
        internal static DeskPreferences Read(string file)
        {
            if(!File.Exists(file))return new DeskPreferences();
            try {
                using(var input=File.OpenRead(file)) {
                    var prefs=(DeskPreferences)new DataContractJsonSerializer(typeof(DeskPreferences)).ReadObject(input);
                    // Old layouts may lack newer fields. The serializer also drops the key comparer.
                    var rules=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
                    if(prefs.Overrides!=null)foreach(var pair in prefs.Overrides)
                        if((Category(pair.Value) || pair.Value==DeskGroup.Unsorted) &&
                           (DeskZone.Local(pair.Key) || SystemTools.IsTool(pair.Key)))rules[pair.Key]=pair.Value;
                    prefs.Overrides=rules;
                    prefs.Hidden=(prefs.Hidden??new List<int>()).Where(Category).Distinct().ToList();
                    prefs.StackModes=(prefs.StackModes??new Dictionary<int,int>())
                        .Where(p=>DeskGroup.Order.Contains(p.Key) && (p.Value==1 || p.Value==2))
                        .ToDictionary(p=>p.Key,p=>p.Value);
                    foreach(var z in prefs.Zones) {
                        if(z==null || String.IsNullOrWhiteSpace(z.Name) || z.Links==null ||
                            z.Mapped && !DeskZone.Local(z.Folder) || !z.Links.All(DeskZone.Local) ||
                            !(z.X>=0 && z.X<=1 && z.Y>=0 && z.Y<=1 && z.Width>=1 && z.Width<=100000 &&
                            z.Height>=1 && z.Height<=100000))throw new InvalidDataException();
                        if(z.StackMode<0 || z.StackMode>2)z.StackMode=0;
                    }
                    return prefs;
                }
            } catch(Exception){return new DeskPreferences{Enabled=false};}
        }
        internal bool Write(string file)
        {
            string tmp=file+".new";
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                using(var output=File.Create(tmp))new DataContractJsonSerializer(typeof(DeskPreferences)).WriteObject(output,this);
                if(File.Exists(file))File.Replace(tmp,file,null);
                else File.Move(tmp,file);
                return true;
            }catch(Exception){return false;}
        }
    }

    internal sealed class DeskGroup
    {
        internal const int SystemGroup=-1, Pdf=11, Slides=12, Notes=13, Shots=14, Design=15,
            Models=16, Code=17, Disks=18, Fonts=19, Web=20, Chat=21, Office=22, Dev=23,
            Creative=24, Games=25, AI=26, Media=27, Apps=28, WebLinks=29, Tools=30,
            Transfers=31, Engineering=32, Unsorted=33;
        internal int Kind;
        internal string[] Paths;
        // Kind 0 is a time filter. Every physical item still belongs to one type.
        internal static readonly int[] Order={SystemGroup,0,1,2,Pdf,3,Slides,Notes,4,Shots,Design,Models,5,6,Code,Fonts,7,Disks,8,
            Web,Chat,Office,Dev,Creative,Engineering,AI,Games,Media,Transfers,Tools,Apps,WebLinks,9,10,Unsorted};
        internal string Name {
            get {
                switch(Kind) {
                    case SystemGroup:return Ui.T("系统工具","系統工具","System");
                    case Unsorted:return Ui.T("未分类","未分類","Unsorted");
                    case Pdf:return "PDF";
                    case Slides:return Ui.T("演示文稿","簡報","Slides");
                    case Notes:return Ui.T("文本笔记","文字筆記","Notes");
                    case Shots:return Ui.T("截图","螢幕擷取","Screenshots");
                    case Design:return Ui.T("设计素材","設計素材","Design");
                    case Models:return Ui.T("图纸模型","圖面模型","CAD & 3D");
                    case Code:return Ui.T("代码脚本","程式碼","Code");
                    case Disks:return Ui.T("磁盘映像","磁碟映像","Disk Images");
                    case Fonts:return Ui.T("字体","字型","Fonts");
                    case Web:return Ui.T("浏览器","瀏覽器","Browsers");
                    case WebLinks:return Ui.T("网页收藏","網頁收藏","Web Links");
                    case Chat:return Ui.T("通讯协作","通訊協作","Chat");
                    case Office:return Ui.T("办公应用","辦公應用","Office");
                    case Dev:return Ui.T("开发工具","開發工具","Dev Tools");
                    case Creative:return Ui.T("创意应用","創作應用","Creative");
                    case Games:return Ui.T("游戏","遊戲","Games");
                    case AI:return Ui.T("AI 工具","AI 工具","AI Tools");
                    case Media:return Ui.T("影音应用","影音應用","Players");
                    case Apps:return Ui.T("其他应用","其他應用","Other Apps");
                    case Tools:return Ui.T("实用工具","實用工具","Utilities");
                    case Transfers:return Ui.T("云盘下载","雲端與下載","Downloads");
                    case Engineering:return Ui.T("工程设计","工程設計","Engineering");
                    case 0:return Ui.T("最近添加","最近加入","Recent");
                    case 1:return Ui.T("文件夹","資料夾","Folders");
                    case 2:return Ui.T("文档","文件","Documents");
                    case 3:return Ui.T("表格","試算表","Sheets");
                    case 4:return Ui.T("图片","圖片","Images");
                    case 5:return Ui.T("视频","影片","Videos");
                    case 6:return Ui.T("音乐","音樂","Audio");
                    case 7:return Ui.T("压缩包","壓縮檔","Archives");
                    case 8:return Ui.T("安装包","安裝檔","Installers");
                    case 9:return Ui.T("快捷方式","捷徑","Shortcuts");
                    default:return Ui.T("其他","其他","Other");
                }
            }
        }
        internal static int TypeOf(string path,bool dir)
        {
            if(dir)return 1;
            string ext=Path.GetExtension(path).ToLowerInvariant();
            switch(ext) {
                case ".doc":case ".docx":case ".docm":case ".rtf":case ".odt":case ".wps":case ".pages":return 2;
                case ".pdf":return Pdf;
                case ".ppt":case ".pptx":case ".pptm":case ".dps":case ".odp":case ".key":return Slides;
                case ".txt":case ".md":case ".markdown":case ".log":case ".mdx":return Notes;
                case ".psd":case ".psb":case ".ai":case ".sketch":case ".fig":case ".cdr":case ".eps":case ".indd":case ".xd":return Design;
                case ".dwg":case ".dxf":case ".skp":case ".step":case ".stp":case ".obj":case ".blend":
                case ".sldprt":case ".sldasm":case ".stl":case ".fbx":case ".glb":case ".3mf":return Models;
                case ".py":case ".js":case ".ts":case ".jsx":case ".tsx":case ".cs":case ".java":case ".go":case ".rs":
                case ".c":case ".h":case ".cpp":case ".css":case ".html":case ".ps1":case ".cmd":case ".bat":case ".sh":
                case ".sql":case ".json":case ".yml":case ".yaml":case ".xml":case ".sln":case ".csproj":return Code;
                case ".iso":case ".img":case ".vhd":case ".vhdx":case ".dmg":return Disks;
                case ".ttf":case ".otf":case ".ttc":case ".woff":case ".woff2":return Fonts;
                case ".xls":case ".xlsx":case ".xlsm":case ".xlsb":case ".csv":case ".et":case ".ods":return 3;
                case ".png":case ".jpg":case ".jpeg":case ".heic":case ".heif":case ".webp":case ".avif":
                case ".svg":case ".gif":case ".bmp":case ".tif":case ".tiff":case ".ico":{
                    var n=Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                    return n.StartsWith("截图") || n.StartsWith("屏幕截图") || n.StartsWith("屏幕快照") ||
                        n.StartsWith("螢幕截") || n.StartsWith("螢幕擷取") || n.StartsWith("微信图片_截图") ||
                        n.StartsWith("screenshot") || n.StartsWith("screen shot") || n.StartsWith("snipaste") ||
                        n.StartsWith("微信截图") || n.StartsWith("qq截图") ? Shots:4;
                }
                case ".mp4":case ".mkv":case ".mov":case ".avi":case ".wmv":case ".m4v":case ".webm":case ".flv":return 5;
                case ".wav":case ".mp3":case ".flac":case ".m4a":case ".ogg":case ".aac":return 6;
                case ".zip":case ".7z":case ".rar":case ".tar":case ".gz":case ".bz2":case ".xz":return 7;
                case ".exe":{
                    var n=Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                    if(n.Contains("setup") || n.Contains("install") || n.Contains("安装") || n.Contains("安裝"))return 8;
                    return LinkType(path,path);
                }
                case ".msi":case ".msix":case ".appx":case ".msixbundle":case ".appxbundle":return 8;
                case ".url":case ".website":return WebLinks;
                case ".lnk":case ".appref-ms":return 9;
                default:return 10;
            }
        }
        // Match the target name, never the command line. A renamed .lnk still
        // opens its original target. Unknown launchers remain available as links.
        internal static int LinkType(string name,string target)
        {
            string key=Path.GetFileNameWithoutExtension(target??"").ToLowerInvariant();
            switch(key){
                case "chrome":case "msedge":case "firefox":case "brave":case "vivaldi":
                case "opera":case "360chrome":case "360se":case "qqbrowser":case "arc":
                case "iexplore":case "waterfox":case "librewolf":case "zen":case "chromium":return Web;
                case "chrome_proxy":case "msedge_proxy":return WebLinks;
                case "weixin":case "wechat":case "wechatappex":case "wxwork":case "qq":case "tim":
                case "telegram":case "discord":case "teams":case "ms-teams":case "slack":case "dingtalk":
                case "lark":case "feishu":case "zoom":case "whatsapp":case "wemeetapp":
                case "wemeet":case "foxmail":case "wecom":case "signal":case "skype":return Chat;
                case "wps":case "wpscenter":case "wpsoffice":case "et":case "wpp":case "winword":
                case "excel":case "powerpnt":case "onenote":case "outlook":case "notion":case "obsidian":
                case "acrobat":case "acrord32":case "soffice":case "typora":case "foxitpdfreader":
                case "xmind":case "visio":case "pdfxedit":case "draw.io":case "zotero":return Office;
                case "code":case "devenv":case "studio64":case "idea64":case "pycharm64":case "cursor":
                case "sublime_text":case "notepad++":case "webstorm64":case "git-bash":case "rider64":
                case "docker desktop":case "trae":case "postman":case "windsurf":case "githubdesktop":
                case "sourcetree":case "datagrip64":case "clion64":case "goland64":case "putty":return Dev;
                case "photoshop":case "illustrator":case "figma":case "afterfx":case "adobe premiere pro":
                case "blender":case "resolve":case "capcut":case "jianyingpro":case "coreldrw":
                case "indesign":case "inkscape":case "krita":case "obs64":case "audition":return Creative;
                case "acad":case "sketchup":case "sldworks":case "sldworks_fs":case "sldim":
                case "swvisualize":case "ugraf":case "cnext":case "parametric":case "xtop":
                case "revit":case "inventor":case "fusion360":case "freecad":case "rhino":
                case "bambu-studio":case "orcaslicer":case "dwgviewr":case "zwcad":return Engineering;
                case "steam":case "epicgameslauncher":case "battle.net":case "wegame":case "riotclientservices":
                case "galaxyclient":case "eadesktop":case "ubisoftconnect":case "playnite.desktopapp":
                case "battle.net launcher":case "battlenet":case "hd-player":case "dnplayer":
                case "mumuplayer":case "uplay":case "upc":case "rockstargameslauncher":case "nox":return Games;
                case "claude":case "codex":case "chatgpt":case "ollama":case "lm studio":case "cherry studio":
                case "doubao":case "deepseek":case "openclaw":case "chatbox":case "kimi":
                case "kimi code":case "kimicode":case "kimi-code":case "jan":case "lmstudio":return AI;
                case "vlc":case "potplayermini64":case "potplayermini":case "cloudmusic":case "qqmusic":
                case "spotify":case "foobar2000":case "kugou":case "mpv":case "bilibili":
                case "douyin":case "qqlive":case "iqiyi":case "youku":case "neteasecloudmusic":return Media;
                case "baidunetdisk":case "quarkclouddrive":case "quarkpan":case "thunder":case "thunderstart":
                case "xmpdownload":case "idman":case "fdm":case "qbittorrent":case "motrix":case "bitcomet":
                case "aliyundrive":case "alipan":case "onedrive":case "dropbox":case "googledrivefs":
                case "weiyun":case "localsend_app":case "synologydrive":case "pikpak":return Transfers;
                case "7zfm":case "winrar":case "bandizip":case "everything":case "flclash":case "snipaste":
                case "powertoys":case "clash-verge":case "sharex":case "v2rayn":case "nekoray":case "todesk":
                case "sunloginclient":case "anydesk":case "rustdesk":case "teamviewer":case "nvidia app":
                case "lghub":case "lghub_system_tray":case "logioptionsplus":case "msiafterburner":
                case "wallpaper32":case "wallpaper64":case "trafficmonitor":case "geek":return Tools;
            }
            // Packaged apps and update wrappers often expose no useful target.
            string title=Path.GetFileNameWithoutExtension(name).Trim().ToLowerInvariant();
            foreach(string suffix in new[]{" - 快捷方式"," - 捷徑"," - shortcut"})
                if(title.EndsWith(suffix,StringComparison.Ordinal))title=title.Substring(0,title.Length-suffix.Length).TrimEnd();
            if(title.StartsWith("solidworks ") || title.StartsWith("autodesk ") || title.StartsWith("autocad ") ||
                title.StartsWith("catia ") || title.StartsWith("creo ") || title.StartsWith("siemens nx "))return Engineering;
            if(title.Contains("网盘") || title.Contains("雲端硬碟") || title.EndsWith("下载器") ||
                title.Contains("downloader") || title.StartsWith("迅雷"))return Transfers;
            if(title.Contains("games launcher") || title.Contains("battle.net") || title.Contains("battlegrounds") ||
                title.Contains("对战平台") || title.Contains("游戏平台") || title.Contains("游戏启动器") ||
                title.StartsWith("bluestacks") || title.Contains("游戏加速器") || title.Contains("网易游戏"))return Games;
            if(title.StartsWith("kimi code") || key.StartsWith("kimi-code"))return AI;
            switch(title){
                case "google chrome":case "microsoft edge":case "firefox":case "谷歌浏览器":return Web;
                case "微信":case "企业微信":case "wechat":case "weixin":case "qq":case "钉钉":case "飞书":
                case "telegram":case "discord":case "slack":case "microsoft teams":return Chat;
                case "chatgpt":case "claude":case "codex":case "豆包":case "元宝":case "deepseek":case "kimi":return AI;
                case "wps office":case "word":case "powerpoint":case "excel":case "notion":case "obsidian":return Office;
                case "visual studio code":case "cursor":case "github desktop":case "trae":return Dev;
                case "figma":case "剪映专业版":case "blender":return Creative;
                case "网易云音乐":case "qq音乐":case "spotify":return Media;
                case "steam":case "wegame":case "完美平台":case "完美世界竞技平台":case "网易uu":
                case "网易uu加速器":case "战网":case "暴雪战网":case "rockstar games":case "xbox":return Games;
                case "nvidia app":case "logitech g hub":case "v2rayn":case "flclash":case "snipaste":return Tools;
                default:return !String.IsNullOrEmpty(target) && target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?Apps:9;
            }
        }
        static int Category(FileSystemInfo item)
        {
            int kind=TypeOf(item.Name,(item.Attributes&FileAttributes.Directory)!=0);
            if(kind!=9 || !item.Extension.Equals(".lnk",StringComparison.OrdinalIgnoreCase))return kind;
            string target;
            if(SystemTools.IsSystemShortcut(item.FullName,out target))return SystemGroup;
            return LinkType(item.Name,target);
        }
        internal static List<FileSystemInfo> Scan(string[] roots)
        {
            var result=new List<FileSystemInfo>();
            foreach(string root in roots) {
                foreach(var item in new DirectoryInfo(root).EnumerateFileSystemInfos()) {
                    if((item.Attributes&FileAttributes.Hidden)!=0 || item.Name.Equals("desktop.ini",StringComparison.OrdinalIgnoreCase))continue;
                    result.Add(item);
                }
            }
            return result;
        }
        internal static DeskGroup[] Classify(List<FileSystemInfo> list,DateTime now)
        {
            var groups=list.OrderByDescending(f=>f.LastWriteTimeUtc).ThenBy(f=>f.Name,StringComparer.CurrentCultureIgnoreCase)
                .GroupBy(Category).OrderBy(g=>Array.IndexOf(Order,g.Key))
                .Select(g=>new DeskGroup{Kind=g.Key,Paths=g.Select(f=>f.FullName).ToArray()}).ToList();
            var recent=list.Where(f=>f.CreationTimeUtc>=now.AddDays(-7)).OrderByDescending(f=>f.CreationTimeUtc)
                .Select(f=>f.FullName).ToArray();
            if(recent.Length!=0)groups.Insert(0,new DeskGroup{Kind=0,Paths=recent});
            var system=groups.Find(g=>g.Kind==SystemGroup);
            if(system!=null)groups.Remove(system);
            groups.Insert(0,new DeskGroup{Kind=SystemGroup,Paths=system==null?SystemTools.Paths:SystemTools.Paths.Concat(system.Paths).ToArray()});
            return groups.ToArray();
        }
    }

    // One subscription per directory, bounded event coalescing, no periodic enumeration.
    internal sealed class DeskSource : IDisposable
    {
        readonly string[] roots;
        readonly List<FileSystemWatcher> watchers=new List<FileSystemWatcher>();
        readonly Dispatcher dispatcher=Dispatcher.CurrentDispatcher;
        readonly DispatcherTimer debounce=new DispatcherTimer(DispatcherPriority.Background);
        readonly Action<DeskGroup[]> update;
        readonly bool classify;
        int queued;
        bool stopped,busy,again;
        internal DeskSource(string[] roots,bool classify,Action<DeskGroup[]> update)
        {
            this.roots=roots;
            this.update=update;this.classify=classify;
            debounce.Interval=TimeSpan.FromMilliseconds(215);
            debounce.Tick+=delegate{debounce.Stop();Refresh();};
            foreach(var path in roots) {
                try {
                    var watcher=new FileSystemWatcher(path){NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite};
                    watchers.Add(watcher);
                    watcher.Created+=Changed;watcher.Deleted+=Changed;watcher.Renamed+=Changed;
                    watcher.Changed+=Changed;
                    watcher.Error+=delegate{Queue();};
                    watcher.EnableRaisingEvents=true;
                }catch(Exception){}
            }
            Refresh();
        }
        void Changed(object sender,FileSystemEventArgs e){Queue();}
        void Queue()
        {
            if(Interlocked.Exchange(ref queued,1)!=0 || dispatcher.HasShutdownStarted)return;
            dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                Interlocked.Exchange(ref queued,0);
                if(!stopped)debounce.Start();
            }));
        }
        internal async void Refresh()
        {
            if(stopped)return;
            if(busy){again=true;return;}
            busy=true;
            DeskGroup[] value=null;
            try {
                value=await Task.Run(delegate{
                    var list=DeskGroup.Scan(roots);
                    return classify?DeskGroup.Classify(list,DateTime.UtcNow):
                        new[]{new DeskGroup{Paths=list.OrderBy(f=>f.Name,StringComparer.CurrentCultureIgnoreCase).Select(f=>f.FullName).ToArray()}};
                }).ConfigureAwait(false);
            }catch(Exception){}
            if(dispatcher.HasShutdownStarted)return;
            try{await dispatcher.InvokeAsync(()=>Deliver(value),DispatcherPriority.Background);}
            catch(TaskCanceledException){}
        }
        void Deliver(DeskGroup[] value)
        {
            busy=false;
            if(stopped)return;
            update(value);
            if(again && !stopped){again=false;debounce.Start();}
        }
        public void Dispose()
        {
            stopped=true;debounce.Stop();
            foreach(var watcher in watchers)watcher.Dispose();
            watchers.Clear();
        }
    }
}

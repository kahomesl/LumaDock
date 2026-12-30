using System;
using System.IO;
using System.Linq;
using System.Windows;

namespace LumaDock
{
    internal static class DesktopStackTests
    {
        static int count;
        static void Check(bool ok,string message){count++;if(!ok)throw new Exception(message);}
        [STAThread]static void Main()
        {
            var extensions=new[]{"","sample.docx","test.XLSX","file.PNG","file.mkv","sample.flac","sample.7z","run.msi","app.lnk","other.q"};
            for(int i=0;i<extensions.Length;i++)
                Check(DeskGroup.TypeOf(extensions[i],i==0)==i+1,"group "+i);
            var kinds=new[]{"read.Pdf","demo.pptx","draft.md","屏幕截图.png","a.psd","b.dwg","c.py","os.iso","a.ttf"};
            for(int i=0;i<kinds.Length;i++)Check(DeskGroup.TypeOf(kinds[i],false)==DeskGroup.Pdf+i,"document group "+i);
            var apps=new[]{"msedge","Weixin","WPS","Code","Photoshop","Steam","Codex","Spotify","unknown"};
            for(int i=0;i<apps.Length;i++)Check(DeskGroup.LinkType("alias.lnk",apps[i]+".exe")==DeskGroup.Web+i,"app group "+i);
            Check(DeskGroup.LinkType("微信.lnk","update.exe")==DeskGroup.Chat,"named app");
            Check(DeskGroup.LinkType("微信 - 快捷方式.lnk","update.exe")==DeskGroup.Chat,"link suffix");
            Check(DeskGroup.LinkType("Alias.lnk","SLDWORKS.exe")==DeskGroup.Engineering,"CAD program");
            Check(DeskGroup.LinkType("云网盘.lnk","launcher.exe")==DeskGroup.Transfers,"storage");
            Check(DeskGroup.LinkType("Rockstar Games Launcher.lnk","Launcher.exe")==DeskGroup.Games,"game launcher");
            Check(DeskGroup.LinkType("Alias.lnk","chrome_proxy.exe")==DeskGroup.WebLinks,"web app");
            Check(DeskGroup.LinkType("此电脑.lnk",null)==9,"not a virtual item");
            Check(DeskGroup.TypeOf("ChromeSetup.exe",false)==8 && DeskGroup.TypeOf("Chrome.exe",false)==DeskGroup.Web,"installer");
            Check(DeskGroup.TypeOf("link.url",false)==DeskGroup.WebLinks && DeskGroup.TypeOf("Everything.exe",false)==DeskGroup.Tools,"tools");
            var empty=DeskGroup.Classify(new System.Collections.Generic.List<FileSystemInfo>(),DateTime.UtcNow);
            Check(empty.Length==1 && empty[0].Kind==DeskGroup.SystemGroup && empty[0].Paths.Length==7,"default system stack");
            Check(empty[0].Paths.All(p=>SystemTools.IsTool(p) && !DeskZone.Local(p) && !RecycleItem.CanOffer(p)),"virtual isolation");
            Check(!DeskZone.Local(@"\\host\path") && !DeskZone.Local("relative") && !DeskZone.Local(@"C:\x:y"),"nonlocal");
            var dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"LumaDock-StackTest-"+Guid.NewGuid().ToString("N")));
            try {
                var file=Path.Combine(dir.FullName,"draft.docx");
                File.WriteAllText(file,"fixture");
                var original=File.GetLastWriteTimeUtc(file);
                var path=dir.CreateSubdirectory("photo.jpg").FullName;
                File.WriteAllText(Path.Combine(path,"nested.txt"),"not indexed");
                File.WriteAllText(Path.Combine(dir.FullName,"desktop.ini"),"hidden");
                var items=DeskGroup.Scan(new[]{dir.FullName});
                Check(items.Count==2,"non-recursive");
                var groups=DeskGroup.Classify(items,DateTime.UtcNow);
                Check(groups[0].Kind==DeskGroup.SystemGroup && groups[1].Kind==0 && groups[1].Paths.Length==2 &&
                    groups[2].Paths.Single()==path && groups[3].Paths.Single()==file,"classify");
                Check(DeskGroup.Classify(items,DateTime.UtcNow.AddDays(8)).Length==3,"recent expiry");
                Check(groups.Where(g=>g.Kind!=0).SelectMany(g=>g.Paths).Count(p=>!SystemTools.IsTool(p))==items.Count,"all physical items");
                var prefs=new DeskPreferences();
                var zone=new DeskZone{Name="收纳",X=.8,Y=.7};
                prefs.Zones.Add(zone);
                zone.Add(new[]{file,file.ToUpperInvariant(),path});
                Check(zone.Links.Count==2,"deduplicate");
                var config=Path.Combine(dir.FullName,"layout.json");
                Check(prefs.Write(config),"write");
                var read=DeskPreferences.Read(config);
                Check(read.Enabled && read.Zones[0].Name==zone.Name && read.Zones[0].Links.SequenceEqual(zone.Links),"load");
                read.Enabled=false;read.Zones.Clear();
                Check(read.Write(config) && !DeskPreferences.Read(config).Enabled,"restore");
                Check(File.ReadAllText(file)=="fixture" && File.GetLastWriteTimeUtc(file)==original && Directory.Exists(path),"original files");
                foreach(double dpi in new[]{1.0,1.25,1.5,1.75,2.0})foreach(int h in new[]{720,768,900,1080,1440,2160}) {
                    var area=new Rect(14,46,Math.Round(h*1.6/dpi)-230,Math.Round(h/dpi)-162);
                    int columns=DeskShelf.Columns(34,area.Height,area.Width+202,99);
                    Check(columns>0 && columns<=34,"shelf capacity");
                    Check(columns*99+14<=h*1.6/dpi-28,"shelf width");
                    foreach(bool rolled in new[]{false,true}){
                        zone.Rolled=rolled;
                        var prior=zone.Place(area);
                        Check(area.Contains(prior),"fit");
                        foreach(bool resize in new[]{false,true})foreach(int delta in new[]{-5000,12,5000})
                            Check(area.Contains(ZoneWindow.Adjust(prior,new Vector(delta,delta),resize,area,new Rect[0])),"resize");
                    }
                }
                File.WriteAllText(config,"invalid");
                Check(!DeskPreferences.Read(config).Enabled,"bad configuration fallback");
                Console.WriteLine("Stack model and layout checks: "+count);
            } finally {dir.Delete(true);}
        }
    }
}

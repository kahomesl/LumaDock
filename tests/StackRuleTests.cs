using System;
using System.IO;
using System.Linq;

namespace LumaDock
{
    internal static class StackRuleTests
    {
        const string a=@"C:\Fixture\a.pdf", b=@"C:\Fixture\b.pdf", c=@"C:\Fixture\c.jpg";
        const int pdf=DeskGroup.Pdf, images=4, system=DeskGroup.SystemGroup, unsorted=DeskGroup.Unsorted;
        static readonly string tool=SystemTools.Paths.First();
        static readonly DeskGroup[] original={
            new DeskGroup{Kind=system,Paths=new[]{tool}},
            new DeskGroup{Kind=0,Paths=new[]{a,c}},
            new DeskGroup{Kind=pdf,Paths=new[]{a,b}},
            new DeskGroup{Kind=images,Paths=new[]{c}}
        };
        static int checks;
        static void Check(bool ok,string name){checks++;if(!ok)throw new Exception(name);}
        static DeskGroup[] View(DeskPreferences prefs,params int[] order)
        {
            var groups=prefs.View(original);
            Check(groups.Select(g=>g.Kind).SequenceEqual(order),"group order");
            var paths=groups.Where(g=>g.Kind!=0).SelectMany(g=>g.Paths).OrderBy(p=>p);
            Check(paths.SequenceEqual(new[]{tool,a,b,c}.OrderBy(p=>p)),"each main item appears once");
            if(prefs.Recent)Check(groups.Single(g=>g.Kind==0).Paths.SequenceEqual(new[]{a,c}),"recent independent");
            return groups;
        }
        [STAThread]static void Main()
        {
            string config=Path.Combine(Path.GetTempPath(),"StackRuleTests-"+Guid.NewGuid().ToString("N")+".json");
            try {
                File.WriteAllText(config,"{\"Enabled\":true,\"Stacks\":true,\"Recent\":true,\"Zones\":[]}");
                var p=DeskPreferences.Read(config);
                Check(p.Enabled && p.Stacks && p.Recent && p.Overrides.Count==0 && p.Hidden.Count==0 && p.StackModes.Count==0,"old layout");
                View(p,system,0,pdf,images);
                Check(!p.Assign(original,a,pdf) && !p.Assign(original,a,0) && !p.Assign(original,a,7) &&
                    !p.Assign(original,a,unsorted) && !p.Assign(original,a,-2),"same, recent, absent or invalid target");
                Check(!p.Assign(original,@"C:\Elsewhere\a.pdf",images) && !p.Assign(original,"@system:unknown",images) &&
                    !p.Assign(new[]{original[1],original[3]},a,images),"external, unknown or recent-only source");
                Check(p.Assign(original,a.ToUpperInvariant(),images) && p.Overrides[a]==images,"case insensitive");
                Check(!p.Assign(original,a,images) && p.Assign(original,a,pdf) && p.Overrides.Count==0,"back to original");
                Check(p.Assign(original,tool,pdf) && !p.Assign(original,a,system),"cannot target an emptied group");
                View(p,0,pdf,images);
                Check(p.ResetItem(tool) && !p.ResetItem(tool),"reset single item");
                Check(!p.HideGroup(-2) && !p.HideGroup(34) && !p.HideGroup(unsorted),"protected target");
                Check(p.Assign(original,a,images) && p.HideGroup(pdf) && !p.HideGroup(pdf),"hide source");
                Check(View(p,system,0,images,unsorted).Last().Paths.Single()==b,"manual rule first");
                Check(!p.Assign(original,a,pdf) && p.Assign(original,tool,unsorted),"hidden and unsorted targets");
                Check(p.HideGroup(images) && p.HideGroup(system),"hide destinations");
                View(p,0,unsorted);
                Check(p.HideGroup(0) && !p.HideGroup(0) && !p.Hidden.Contains(0),"recent switch only");
                View(p,unsorted);
                p.Hidden.AddRange(new[]{-2,0,pdf,unsorted,34});
                p.Overrides[b]=0;
                p.Overrides[c]=34;
                p.Overrides["@system:unknown"]=images;
                p.Overrides[@"\\host\share"]=pdf;
                p.Overrides[@"C:\Fixture\gone.pdf"]=images;
                p.StackModes[system]=2;
                p.StackModes[0]=1;
                p.StackModes[unsorted]=2;
                p.StackModes[images]=1;
                p.StackModes[pdf]=3;
                p.StackModes[-2]=2;
                p.Zones.Add(new DeskZone{Name="Old zone",StackMode=-1});
                Check(p.Write(config),"save fixture");
                p=DeskPreferences.Read(config);
                Check(p.StackModes.Count==4 && p.StackModes[system]==2 && p.StackModes[0]==1 &&
                    p.StackModes[unsorted]==2 && p.StackModes[images]==1 && p.Zones.Single().StackMode==0,"validate saved views");
                Check(p.Enabled && !p.Recent && p.Hidden.Count==3 && p.Overrides.Count==3 && p.Overrides[a]==images,"validate saved rules");
                View(p,unsorted);
                Check(p.Overrides.Count==2,"discard stale paths");
                p.RestoreGroups();
                Check(p.StackModes[system]==2 && p.StackModes[images]==1,"hidden group views retained");
                Check(!p.Recent && p.Hidden.Count==0 && p.Overrides.Count==1 && p.Overrides[a]==images,"preserve manual rule");
                View(p,system,pdf,images);
                Check(p.ResetItem(a) && original[2].Paths.SequenceEqual(new[]{a,b}),"immutable source");
                Console.WriteLine("Stack rules checks: "+checks);
            } finally {File.Delete(config);File.Delete(config+".new");}
        }
    }
}

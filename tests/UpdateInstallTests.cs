using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;

namespace LumaDock
{
    // Standalone test executable with a lower version than the release under test.
    internal static class UpdateInstallTests
    {
        static readonly string[] Files={"使用说明.txt","LumaDock.Recovery.exe","LumaDock.exe"};
        static int count;
        static void Check(bool ok,string message)
        {
            if(!ok)throw new Exception(message);
            count++;
        }
        static byte[] Package(params string[] names)
        {
            using(var buffer=new MemoryStream()) {
                using(var archive=new ZipArchive(buffer,ZipArchiveMode.Create,true))
                    foreach(var name in names)using(var entry=archive.CreateEntry(name).Open())entry.WriteByte(42);
                return buffer.ToArray();
            }
        }
        static void Reject(string folder,byte[] data,Version version)
        {
            string stage=Directory.CreateDirectory(Path.Combine(folder,Guid.NewGuid().ToString("N"))).FullName;
            try {UpdateInstall.Extract(data,stage,version);}
            catch(InvalidDataException){count++;return;}
            throw new Exception("Invalid archive accepted");
        }
        static void Main(string[] args)
        {
            string temp=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"LumaDock 测试 "+Guid.NewGuid().ToString("N"))).FullName;
            try {
                byte[] zip=File.ReadAllBytes(args[0]);
                var version=new Version(args[1]);
                Reject(temp,zip,UpdateInstall.Current);
                Reject(temp,zip,new Version(9,9,9,0));
                Reject(temp,new byte[]{1,2,3},version);
                Reject(temp,Package(Files[0],Files[1],Files[2],"other.txt"),version);
                Reject(temp,Package("../layout.txt",Files[1],Files[2]),version);
                Reject(temp,Package(Files[0],Files[0],Files[2]),version);
                Check(!File.Exists(Path.Combine(temp,"layout.txt")),"path traversal");
                foreach(var scenario in new[]{"ok","missing guard","locked guard","cannot start","exited","slow"}) {
                    string root=Directory.CreateDirectory(Path.Combine(temp,scenario)).FullName;
                    string stage=Directory.CreateDirectory(Path.Combine(root,"incoming")).FullName;
                    UpdateInstall.Extract(zip,stage,version);
                    foreach(string file in Files)
                        if(scenario!="missing guard" || file!=Files[1])File.WriteAllText(Path.Combine(root,file),"old");
                    string layout=Path.Combine(root,"layout.txt");
                    File.WriteAllText(layout,"42\t1\t1\t0\nsecond\nfirst");
                    bool launched=false;
                    bool result;
                    using(var held=scenario=="locked guard"?File.Open(Path.Combine(root,Files[1]),FileMode.Open,FileAccess.Read,FileShare.None):null)
                        result=UpdateInstall.Replace(stage,root,delegate {
                            launched=true;
                            if(scenario=="cannot start")throw new IOException();
                            return scenario=="slow"?(bool?)null:scenario!="exited";
                        });
                    bool installed=scenario=="ok" || scenario=="missing guard" || scenario=="slow";
                    Check(result==installed,scenario+" state");
                    Check(launched==(scenario!="locked guard"),scenario+" start");
                    Check(File.ReadAllText(layout)=="42\t1\t1\t0\nsecond\nfirst","pins");
                    Check(!installed || AssemblyName.GetAssemblyName(Path.Combine(root,Files[2])).Version==version,"version");
                    foreach(string file in Files) {
                        string dest=Path.Combine(root,file);
                        Check(installed?new FileInfo(dest).Length>3:File.ReadAllText(dest)=="old",scenario+" "+file);
                        Check(File.Exists(Path.Combine(stage,file+".old"))==(scenario=="slow"),scenario+" backup");
                    }
                }
                Console.WriteLine(count+" archive, rollback and preservation checks passed");
            } finally {Directory.Delete(temp,true);}
        }
    }
}

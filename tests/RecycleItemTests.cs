using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace LumaDock
{
    // The live case is opt-in and creates its own empty fixture in a unique
    // folder. It never accepts a user-supplied path or empties the bin.
    internal static class RecycleItemTests
    {
        static int checks;
        static void Check(bool condition,string name)
        {
            if(!condition)throw new Exception(name);
            checks++;
        }
        [STAThread]static void Main(string[] args)
        {
            foreach(var path in new string[]{null,"",@"C:\","relative.txt",@"\\server\file",
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                @"C:\temp\..\hidden","shell:RecycleBinFolder",@"C:\temp\x:stream",
                @"C:\temp\.",@"C:\$Recycle.Bin",Path.Combine(Environment.CurrentDirectory,Guid.NewGuid().ToString("N"))})
                Check(!RecycleItem.CanOffer(path),"rejected unsafe or absent entry");
            var guard=typeof(RecycleItem).GetNestedType("Guard",BindingFlags.NonPublic);
            var sink=Activator.CreateInstance(guard,true);
            var before=guard.GetMethod("PreDeleteItem");
            foreach(var flags in new uint[]{0,1,0x100,0xFFFFFF7F,0x80})
                Check((int)before.Invoke(sink,new object[]{flags,null})<0,"abort nonrecyclable or unresolved item");
            if(args.Length==1 && args[0]=="--live-fixture") {
                var folder=Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                var dir=Directory.CreateDirectory(Path.Combine(folder,"fixture-"+Guid.NewGuid().ToString("N")));
                try {
                    var name="LumaDock-Test-"+Guid.NewGuid().ToString("N")+".txt";
                    var path=Path.Combine(dir.FullName,name);
                    using(File.Open(path,FileMode.CreateNew,FileAccess.Write)){}
                    Check(RecycleItem.CanOffer(path),"local file");
                    Check(RecycleItem.TryRecycle(path),"file recycled");
                    Check(!File.Exists(path),"source no longer present");
                    Check(!RecycleItem.TryRecycle(path),"cannot repeat deletion");
                    // Only compare the original path. Never print bin contents.
                    dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                    dynamic bin=shell.NameSpace(10);
                    bool matched=false;
                    foreach(dynamic item in bin.Items()) {
                        if(String.Equals((string)item.ExtendedProperty("System.Recycle.DeletedFrom"),dir.FullName,StringComparison.OrdinalIgnoreCase)) {
                            matched=true;
                            break;
                        }
                    }
                    Check(matched,"fixture present in shell recycle bin");
                    Marshal.ReleaseComObject(bin);Marshal.ReleaseComObject(shell);
                }finally{if(dir.GetFileSystemInfos().Length==0)dir.Delete();}
            }
            Console.WriteLine("Recycle checks passed: "+checks);
        }
    }
}

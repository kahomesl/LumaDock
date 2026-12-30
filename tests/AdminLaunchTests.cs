using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace LumaDock
{
    // No target is launched. Only the test shortcut is written, then removed.
    internal static class AdminLaunchTests
    {
        static int checks;
        static void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
        static void Shortcut(string file,string target,string args,string dir)
        {
            var shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            object link=null;
            try {
                link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new[]{file});
                Action<string,string> set=(key,value)=>link.GetType().InvokeMember(key,BindingFlags.SetProperty,null,link,new[]{value});
                set("TargetPath",target);set("Arguments",args);set("WorkingDirectory",dir);
                link.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
            } finally {
                if(link!=null)Marshal.ReleaseComObject(link);
                Marshal.ReleaseComObject(shell);
            }
        }
        [STAThread]static int Main()
        {
            string file=Path.Combine(Path.GetTempPath(),"Luma test "+Guid.NewGuid().ToString("N")+".lnk");
            string exe=Assembly.GetExecutingAssembly().Location;
            string work=Environment.SystemDirectory;
            try {
                var direct=AdminLaunch.Prepare(new Pin("Sample",exe));
                Check(direct!=null && direct.FileName==exe && direct.UseShellExecute && direct.Verb=="runas","direct exe");
                Check(direct.WorkingDirectory==Path.GetDirectoryName(exe) && direct.Arguments=="","defaults");
                Check(AdminLaunch.Prepare(new Pin("Folder",exe){StackMode=0})==null,"folder");
                foreach(string path in new[]{"@start","@apps",SystemTools.RecycleBin,"ms-settings:",@"\\example\path.exe",
                    "relative.exe","https://example.com/file.exe",file,file+".exe",file+".url",file+".appref-ms",
                    Pin.Shell+"Test_123!App",Pin.Shell+"Microsoft.Windows.Explorer",
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")})
                    Check(AdminLaunch.Prepare(new Pin("Item",path))==null,"non-application");
                const string args="--name \"two words\"";
                Shortcut(file,exe,args,work);
                var link=AdminLaunch.Prepare(new Pin("Shortcut",file));
                Check(link!=null && link.UseShellExecute && link.Verb=="runas" &&
                    String.Equals(link.FileName,exe,StringComparison.OrdinalIgnoreCase),"shortcut");
                Check(link.Arguments==args && link.WorkingDirectory==work,"shortcut parameters");
                Shortcut(file,work,"",work);
                Check(AdminLaunch.Prepare(new Pin("Folder link",file))==null,"folder shortcut");
                int calls=0;
                Func<ProcessStartInfo,Process> cancel=delegate{calls++;throw new Win32Exception(1223);};
                Check(AdminLaunch.Start(direct,cancel)==null && calls==1,"UAC cancellation without retries");
                Check(AdminLaunch.Start(direct,delegate{throw new Win32Exception(5);})!=null,"access denied");
                Check(AdminLaunch.Start(direct,delegate{return null;})==null,"no process handle");
                Ui.Use("zh-CN");Check(AdminLaunch.Label=="以管理员身份运行","zh-CN");
                Ui.Use("zh-TW");Check(AdminLaunch.Label=="以系統管理員身分執行","zh-TW");
                Ui.Use("en-US");Check(AdminLaunch.Label=="Run as administrator","en-US");
                Console.WriteLine(checks+" admin launch checks passed. No elevation requested.");
                return 0;
            }catch(Exception e){Console.WriteLine(e.GetType().Name+": "+e.Message);return 1;}
            finally{if(File.Exists(file))File.Delete(file);}
        }
    }
}

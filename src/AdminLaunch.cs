using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace LumaDock
{
    internal static class AdminLaunch
    {
        internal static string Label {get{return Ui.T("以管理员身份运行","以系統管理員身分執行","Run as administrator");}}

        static object Get(object item,string name,params object[] args)
        {
            return item.GetType().InvokeMember(name,BindingFlags.GetProperty|BindingFlags.InvokeMethod,null,item,args);
        }

        // Resolve only desktop executables. Pin.Key is a matching key and can
        // lose a shortcut's arguments, so never use it as an elevated command.
        internal static ProcessStartInfo Prepare(Pin pin)
        {
            if(pin==null || pin.IsFolder || String.IsNullOrEmpty(pin.Path))return null;
            string path=pin.Path,args="",dir=null;
            object shell=null,folder=null,item=null;
            try {
                if(path.StartsWith(Pin.Shell,StringComparison.OrdinalIgnoreCase)) {
                    string id=path.Substring(Pin.Shell.Length);
                    if(id.Length==0 || id.Contains("!"))return null;
                    shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                    folder=Get(shell,"NameSpace","shell:AppsFolder");
                    item=Get(folder,"ParseName",id);
                    if(item==null)return null;
                    path=Get(item,"ExtendedProperty","System.Link.TargetParsingPath") as string;
                    args=Get(item,"ExtendedProperty","System.Link.Arguments") as string;
                } else if(DeskZone.Local(path) && path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase) && File.Exists(path)) {
                    shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                    item=Get(shell,"CreateShortcut",path);
                    path=Get(item,"TargetPath") as string;
                    args=Get(item,"Arguments") as string;
                    dir=Get(item,"WorkingDirectory") as string;
                }
                if(!DeskZone.Local(path) || !path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return null;
                path=Path.GetFullPath(path);
                if(path.IndexOf(@"\WindowsApps\",StringComparison.OrdinalIgnoreCase)>=0 ||
                    String.Equals(path,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),StringComparison.OrdinalIgnoreCase) ||
                    !File.Exists(path))return null;
                return new ProcessStartInfo(path,args??""){UseShellExecute=true,Verb="runas",
                    WorkingDirectory=DeskZone.Local(dir) && Directory.Exists(dir)?dir:Path.GetDirectoryName(path)};
            } catch(Exception) {return null;}
            finally {
                if(item!=null)Marshal.ReleaseComObject(item);
                if(folder!=null)Marshal.ReleaseComObject(folder);
                if(shell!=null)Marshal.ReleaseComObject(shell);
            }
        }

        // Only the explicit menu command calls this. Never fall back to a
        // normal launch or try to elevate the existing running instance.
        internal static string Start(ProcessStartInfo info,Func<ProcessStartInfo,Process> launch)
        {
            try {using(launch(info)){}return null;}
            catch(Win32Exception e){return e.NativeErrorCode==1223?null:e.Message;}
            catch(Exception e){return e.Message;}
        }
    }
}

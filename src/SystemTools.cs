using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;

namespace LumaDock
{
    // Synthetic identifiers never enter a filesystem operation. Only this table
    // can turn a built-in item into a Shell target.
    internal static class SystemTools
    {
        internal const string RecycleBin="@system:recycle";
        static readonly string[] keys={"@system:computer",RecycleBin,"@system:network",
            "@system:control","@system:settings","@system:home","@system:tools"};
        static readonly string[] targets={"shell:MyComputerFolder","shell:RecycleBinFolder","shell:NetworkPlacesFolder",
            "shell:ControlPanelFolder","ms-settings:","shell:UsersFilesFolder",
            @"shell:ControlPanelFolder\::{D20EA4E1-3957-11D2-A40B-0C5020524153}"};
        static readonly string windows=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        static readonly string settings=Path.Combine(windows,@"ImmersiveControlPanel\SystemSettings.exe");
        static readonly string system=Path.Combine(windows,"System32");
        static readonly string wow=Path.Combine(windows,"SysWOW64");
        internal static string[] Paths { get {return (string[])keys.Clone();} }
        internal static bool IsTool(string path){return Array.IndexOf(keys,path)>=0;}
        internal static string Name(string path)
        {
            switch(Array.IndexOf(keys,path)) {
                case 0:return Ui.T("此电脑","本機","This PC");
                case 1:return Ui.T("回收站","資源回收筒","Recycle Bin");
                case 2:return Ui.T("网络","網路","Network");
                case 3:return Ui.T("控制面板","控制台","Control Panel");
                case 4:return Ui.T("设置","設定","Settings");
                case 5:return Ui.T("用户文件夹","使用者資料夾","Home");
                case 6:return Ui.T("Windows 工具","Windows 工具","Windows Tools");
                default:return "";
            }
        }
        internal static ImageSource Icon(string path)
        {
            int i=Array.IndexOf(keys,path);
            if(i<0)return null;
            // Let the Shell choose the current empty/full recycle bin icon.
            var image=Icons.Extract(i==4?settings:targets[i],96);
            if(image!=null)image.Freeze();
            return image;
        }
        internal static void Open(string path)
        {
            int i=Array.IndexOf(keys,path);
            if(i>=0)Pin.Open(new Pin(Name(path),targets[i]));
        }

        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern uint GetDriveType(string root);
        [DllImport("shell32.dll")]static extern int SHGetNameFromIDList(IntPtr item,uint kind,out IntPtr name);
        [ComImport,Guid("00021401-0000-0000-C000-000000000046")]class ShellLink {}
        [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLink
        {
            [PreserveSig]int GetPath([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder path,int size,IntPtr info,int flags);
            [PreserveSig]int GetIDList(out IntPtr pidl);
            void SetIDList(); void GetDescription(); void SetDescription();
            void GetWorkingDirectory();void SetWorkingDirectory();
            [PreserveSig]int GetArguments([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder args,int size);
        }
        static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        static bool KnownRoot(IntPtr pidl)
        {
            // Do not mistake an ordinary folder beneath This PC for This PC.
            if(pidl==IntPtr.Zero)return false;
            int length=(ushort)Marshal.ReadInt16(pidl);
            if(length<20 || Marshal.ReadByte(pidl,2)!=0x1f)return false;
            var root=(Guid)Marshal.PtrToStructure(IntPtr.Add(pidl,4),typeof(Guid));
            switch(root.ToString("D")) {
                case "4234d49b-0245-4df3-b780-3893943456e1": // Packaged Settings, not every AppsFolder item.
                    IntPtr app;
                    if(SHGetNameFromIDList(pidl,0x80018001,out app)!=0)return false;
                    try{return Same(Marshal.PtrToStringUni(app),
                        "windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel");}
                    finally{Marshal.FreeCoTaskMem(app);}
                case "26ee0668-a00a-44d7-9371-beb064c98683": // Control Panel and its pages
                case "21ec2020-3aea-1069-a2dd-08002b30309d":return true;
                case "20d04fe0-3aea-1069-a2d8-08002b30309d": // This PC
                case "645ff040-5081-101b-9f08-00aa002f954e": // Recycle Bin
                case "f02c1a0d-be21-4350-88b0-7367fc96ef3c": // Network
                case "59031a47-3f72-44a7-89c5-5595fe6b30ee": // User files
                case "d20ea4e1-3957-11d2-a40b-0c5020524153":
                    return Marshal.ReadInt16(pidl,length)==0;
                default:return false;
            }
        }
        internal static bool IsSystemShortcut(string path)
        {
            string ignored;
            return IsSystemShortcut(path,out ignored);
        }
        internal static bool IsSystemShortcut(string path,out string targetName)
        {
            targetName=null;
            IShellLink link=null;
            IntPtr pidl=IntPtr.Zero;
            try {
                if(String.IsNullOrEmpty(path) || path.Length<7 || !path.EndsWith(".lnk",StringComparison.OrdinalIgnoreCase)
                    || path[1]!=':' || path[2]!='\\' || GetDriveType(path.Substring(0,3))!=3)return false;
                const FileAttributes skip=FileAttributes.Offline|FileAttributes.ReparsePoint|(FileAttributes)0x440000;
                for(int i=3;(i=path.IndexOf('\\',i))>=0;i++)
                    if((File.GetAttributes(path.Substring(0,i))&skip)!=0)return false;
                if((File.GetAttributes(path)&(skip|FileAttributes.Directory))!=0)return false;
                // STGM_READ and SLGP_RAWPATH. No Resolve, shell execution, target
                // probing or link repair. Never trust a shortcut's visible name.
                link=(IShellLink)new ShellLink();
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Load(path,0);
                if(link.GetIDList(out pidl)==0 && KnownRoot(pidl))return true;
                var buffer=new StringBuilder(2048);
                if(link.GetPath(buffer,buffer.Capacity,IntPtr.Zero,4)==0 && buffer.Length!=0) {
                    var target=Environment.ExpandEnvironmentVariables(buffer.ToString().Trim('"'));
                    if(target.Length<3 || target[1]!=':' || target[2]!='\\')return false;
                    string folder=Path.GetDirectoryName(target);
                    targetName=Path.GetFileName(target);
                    if(Same(target,settings))return true;
                    if(Same(folder,windows)) {
                        if(Same(targetName,"regedit.exe"))return true;
                        if(!Same(targetName,"explorer.exe"))return false;
                        buffer.Clear();
                        if(link.GetArguments(buffer,buffer.Capacity)!=0)return false;
                        string arg=buffer.ToString().Trim().Trim('"');
                        return arg.Length==0 || Array.Exists(targets,t=>Same(t,arg));
                    }
                    if(!Same(folder,system) && !Same(folder,wow))return false;
                    switch(targetName.ToLowerInvariant()) {
                        case "taskmgr.exe":case "control.exe":case "msinfo32.exe":case "perfmon.exe":
                        case "cleanmgr.exe":case "dfrgui.exe":case "mmc.exe":case "eventvwr.exe":
                        case "appwiz.cpl":case "devmgmt.msc":case "services.msc":case "eventvwr.msc":
                        case "compmgmt.msc":case "diskmgmt.msc":case "taskschd.msc":return true;
                    }
                }
                return false;
            }catch(Exception){targetName=null;return false;}
            finally {
                Marshal.FreeCoTaskMem(pidl);
                if(link!=null)Marshal.ReleaseComObject(link);
            }
        }
    }
}

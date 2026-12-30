using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace LumaDock
{
    // One user-confirmed filesystem item. Never ask the shell to follow a
    // shortcut, resolve a virtual namespace entry or fall back to deletion.
    internal static class RecycleItem
    {
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern uint GetDriveType(string root);

        // A zone can contain references to entire known folders. Removing
        // their references is fine, recycling the folder itself is not.
        static readonly Environment.SpecialFolder[] roots={
            Environment.SpecialFolder.UserProfile,Environment.SpecialFolder.DesktopDirectory,
            Environment.SpecialFolder.CommonDesktopDirectory,Environment.SpecialFolder.MyDocuments,
            Environment.SpecialFolder.MyPictures,Environment.SpecialFolder.MyMusic,Environment.SpecialFolder.MyVideos,
            Environment.SpecialFolder.ApplicationData,Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolder.CommonApplicationData,Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.Windows,Environment.SpecialFolder.System
        };
        internal static bool CanOffer(string path)
        {
            try {
                if(String.IsNullOrWhiteSpace(path) || path.Length<=3 || path[1]!=':' || path[2]!='\\' ||
                   !Char.IsLetter(path[0]) || path.IndexOf(':',2)>=0 || path.IndexOf('/')>=0 ||
                   path.EndsWith("\\",StringComparison.Ordinal) || path!=Path.GetFullPath(path) ||
                   GetDriveType(path.Substring(0,3))!=3)return false;
                if((File.GetAttributes(path)&FileAttributes.Directory)!=0) {
                    foreach(var id in roots) {
                        string root=Environment.GetFolderPath(id,Environment.SpecialFolderOption.DoNotVerify);
                        if(String.Equals(root,path,StringComparison.OrdinalIgnoreCase) ||
                           root.StartsWith(path+"\\",StringComparison.OrdinalIgnoreCase))return false;
                    }
                }
                // Guard against local paths redirected to a share by a junction.
                for(string p=path;p.Length>3;p=Path.GetDirectoryName(p)) {
                    var attrs=File.GetAttributes(p);
                    if((attrs&(FileAttributes.ReparsePoint|FileAttributes.Offline|(FileAttributes)0x440000))!=0 ||
                        (p==path && (attrs&FileAttributes.System)!=0) ||
                        String.Equals(Path.GetFileName(p),"$Recycle.Bin",StringComparison.OrdinalIgnoreCase))return false;
                }
                return true;
            }catch(Exception){return false;}
        }

        [ComImport, Guid("3AD05575-8857-4850-9277-11B85BDB8E09")]
        class FileOperation {}
        [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOperation
        {
            void Advise(IProgress sink,out uint cookie);
            void Unadvise(uint cookie);
            void SetOperationFlags(uint flags);
            void SetProgressMessage();void SetProgressDialog();void SetProperties();void SetOwnerWindow();
            void ApplyPropertiesToItem();void ApplyPropertiesToItems();void RenameItem();void RenameItems();
            void MoveItem();void MoveItems();void CopyItem();void CopyItems();
            void DeleteItem(IShellItem item,IntPtr sink);
            void DeleteItems();void NewItem();
            [PreserveSig]int PerformOperations();
            void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)]out bool aborted);
        }
        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler();void GetParent();
            void GetDisplayName(uint type,[MarshalAs(UnmanagedType.LPWStr)]out string name);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int SHCreateItemFromParsingName(string path,IntPtr context,ref Guid id,out IShellItem item);

        [ComVisible(true),Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IProgress
        {
            [PreserveSig]int StartOperations();
            [PreserveSig]int FinishOperations(int hr);
            [PreserveSig]int PreRenameItem(uint flags,IntPtr item,IntPtr name);
            [PreserveSig]int PostRenameItem(uint flags,IntPtr item,IntPtr name,int hr,IntPtr result);
            [PreserveSig]int PreMoveItem(uint flags,IntPtr item,IntPtr dest,IntPtr name);
            [PreserveSig]int PostMoveItem(uint flags,IntPtr item,IntPtr dest,IntPtr name,int hr,IntPtr result);
            [PreserveSig]int PreCopyItem(uint flags,IntPtr item,IntPtr dest,IntPtr name);
            [PreserveSig]int PostCopyItem(uint flags,IntPtr item,IntPtr dest,IntPtr name,int hr,IntPtr result);
            [PreserveSig]int PreDeleteItem(uint flags,IShellItem item);
            [PreserveSig]int PostDeleteItem(uint flags,IntPtr item,int hr,IntPtr result);
            [PreserveSig]int PreNewItem(uint flags,IntPtr dest,IntPtr name);
            [PreserveSig]int PostNewItem(uint flags,IntPtr dest,IntPtr name,IntPtr template,uint attrs,int hr,IntPtr result);
            [PreserveSig]int UpdateProgress(uint total,uint current);
            [PreserveSig]int ResetTimer();
            [PreserveSig]int PauseTimer();
            [PreserveSig]int ResumeTimer();
        }
        [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
        sealed class Guard : IProgress
        {
            const int Abort=unchecked((int)0x80004004);
            const uint RecycleIfPossible=0x80,FileSystemPath=0x80058000;
            internal string Path;
            internal bool Completed;
            bool allowed;
            public int PreDeleteItem(uint flags,IShellItem item)
            {
                // TSF_DELETE_RECYCLE_IF_POSSIBLE is omitted if Explorer would
                // bypass the bin. Veto the whole operation, including retries.
                allowed=false;
                if((flags&RecycleIfPossible)==0)return Abort;
                try {
                    string target;
                    item.GetDisplayName(FileSystemPath,out target);
                    if(!String.Equals(Path,target,StringComparison.OrdinalIgnoreCase))return Abort;
                    allowed=true;
                    return 0;
                }catch(Exception){return Abort;}
            }
            public int PostDeleteItem(uint flags,IntPtr item,int hr,IntPtr result)
            {
                // Explorer can return a positive success HRESULT (0x00270008).
                // A new Shell item must also have been produced in the bin.
                Completed=allowed && hr>=0 && result!=IntPtr.Zero;
                return 0;
            }
            public int StartOperations(){return 0;}
            public int FinishOperations(int hr){return 0;}
            public int PreRenameItem(uint f,IntPtr i,IntPtr n){return Abort;}
            public int PostRenameItem(uint f,IntPtr i,IntPtr n,int h,IntPtr r){return 0;}
            public int PreMoveItem(uint f,IntPtr i,IntPtr d,IntPtr n){return Abort;}
            public int PostMoveItem(uint f,IntPtr i,IntPtr d,IntPtr n,int h,IntPtr r){return 0;}
            public int PreCopyItem(uint f,IntPtr i,IntPtr d,IntPtr n){return Abort;}
            public int PostCopyItem(uint f,IntPtr i,IntPtr d,IntPtr n,int h,IntPtr r){return 0;}
            public int PreNewItem(uint f,IntPtr d,IntPtr n){return Abort;}
            public int PostNewItem(uint f,IntPtr d,IntPtr n,IntPtr t,uint a,int h,IntPtr r){return 0;}
            public int UpdateProgress(uint total,uint current){return 0;}
            public int ResetTimer(){return 0;}
            public int PauseTimer(){return 0;}
            public int ResumeTimer(){return 0;}
        }
        internal static bool TryRecycle(string path)
        {
            if(!CanOffer(path) || Thread.CurrentThread.GetApartmentState()!=ApartmentState.STA)return false;
            IShellItem item=null;
            IFileOperation op=null;
            try {
                var iid=typeof(IShellItem).GUID;
                if(SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out item)!=0 || item==null)return false;
                op=(IFileOperation)new FileOperation();
                const uint RecycleOnDelete=0x80000,AddUndoRecord=0x20000000,EarlyFailure=0x100000;
                const uint NoConnectedElements=0x2000,NoErrorUI=0x400,NoConfirmation=0x10,Silent=4;
                op.SetOperationFlags(RecycleOnDelete|AddUndoRecord|EarlyFailure|NoConnectedElements|NoErrorUI|NoConfirmation|Silent);
                var guard=new Guard{Path=path};
                uint token;
                op.Advise(guard,out token);
                try {
                    op.DeleteItem(item,IntPtr.Zero);
                    int hr=op.PerformOperations();
                    bool aborted;
                    op.GetAnyOperationsAborted(out aborted);
                    return hr==0 && !aborted && guard.Completed;
                }finally{op.Unadvise(token);}
            }catch(Exception){return false;}
            finally {
                if(op!=null)Marshal.ReleaseComObject(op);
                if(item!=null)Marshal.ReleaseComObject(item);
            }
        }
    }
}

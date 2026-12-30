using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LumaDock
{
    // One decoder for desktop piles, folder popovers and floating groups. No
    // per-window bitmap cache, full-resolution image loads or private disk cache.
    internal static class StackArt
    {
        const int Edge=96, CacheLimit=48;
        const int Icon=4, MemoryIcon=6, Thumb=8, CachedThumb=24;
        const FileAttributes Skip=(FileAttributes)(0x40000|0x400000) |
            FileAttributes.Offline | FileAttributes.ReparsePoint;
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
        static extern uint GetDriveType(string root);
        [ComImport,Guid("00021401-0000-0000-C000-000000000046")]
        class ShellLink { }
        [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),
         InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLink
        {
            [PreserveSig] int GetPath([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int size,IntPtr info,int flags);
            [PreserveSig] int GetIDList(out IntPtr pidl);
            void SetIDList(); void GetDescription(); void SetDescription();
            void GetWorkingDirectory(); void SetWorkingDirectory(); void GetArguments(); void SetArguments();
            void GetHotkey(); void SetHotkey(); void GetShowCmd(); void SetShowCmd();
            [PreserveSig] int GetIconLocation([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder path,int size,out int index);
        }

        sealed class Work
        {
            internal string Path;
            internal WeakReference Image;
            internal Dispatcher UI;
            internal LinkedListNode<Work> Waiting;
            internal volatile bool Cancel;
        }
        sealed class Entry
        {
            internal string Path;
            internal long Stamp,Length;
            internal ImageSource Art;
        }
        static readonly DependencyProperty Ticket=DependencyProperty.RegisterAttached(
            "Ticket",typeof(Work),typeof(StackArt),new PropertyMetadata(null));
        static readonly LinkedList<Work> queue=new LinkedList<Work>();
        static readonly LinkedList<Entry> cache=new LinkedList<Entry>();
        static readonly ImageSource folder=Symbol(true),file=Symbol(false);
        static bool running;

        internal static Image Tile(string path,double size)
        {
            var image=new Image {Width=size,Height=size,Stretch=Stretch.Uniform,IsHitTestVisible=false};
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            if(path==SystemTools.RecycleBin) {
                Action refresh=()=>image.Source=BinArt.Get(EmptyBin.Full);
                image.Loaded+=delegate{refresh();EmptyBin.Changed+=refresh;};
                image.Unloaded+=delegate{EmptyBin.Changed-=refresh;};
                refresh();
                return image;
            }
            Request(path,image);
            return image;
        }
        internal static void Request(string path,Image target)
        {
            Cancel(target,null);
            target.Source=file;
            if(String.IsNullOrEmpty(path))return;
            var work=new Work { Path=path,Image=new WeakReference(target),UI=target.Dispatcher };
            target.SetValue(Ticket,work);
            target.Unloaded+=Cancel;
            lock(queue) {
                work.Waiting=queue.AddLast(work);
                if(running){Monitor.Pulse(queue);return;}
                var t=new Thread(Drain){IsBackground=true,Name="LumaDock thumbnails",Priority=ThreadPriority.BelowNormal};
                t.SetApartmentState(ApartmentState.STA);
                running=true;
                t.Start();
            }
        }
        // Drop stale pages immediately without cutting off visible items on a
        // large display. Queue entries never own an image or its parent window.
        static void Cancel(object sender,RoutedEventArgs e)
        {
            var image=(Image)sender;
            var w=image.GetValue(Ticket) as Work;
            if(w==null)return;
            image.Unloaded-=Cancel;
            image.ClearValue(Ticket);
            w.Cancel=true;
            lock(queue)if(w.Waiting!=null)queue.Remove(w.Waiting);
        }
        static void Drain()
        {
            for(;;) {
                Work w;
                lock(queue) {
                    if(queue.Count==0)Monitor.Wait(queue,1800);
                    if(queue.Count==0){running=false;break;}
                    w=queue.First.Value;
                    queue.RemoveFirst();
                    w.Waiting=null;
                }
                if(w.Cancel || !w.Image.IsAlive || w.UI.HasShutdownStarted)continue;
                ImageSource art=file;
                try {art=Read(w.Path);}
                catch(Exception) { } // A disappearing file keeps its placeholder.
                if(w.Cancel || w.UI.HasShutdownStarted)continue;
                try {
                    w.UI.BeginInvoke(DispatcherPriority.Background,new Action(delegate {
                        var image=w.Image.Target as Image;
                        if(image==null || w.Cancel || image.GetValue(Ticket)!=w)return;
                        image.Unloaded-=Cancel;
                        image.ClearValue(Ticket);
                        image.Source=art;
                    }));
                } catch(InvalidOperationException) { }
            }
            var dispatcher=Dispatcher.FromThread(Thread.CurrentThread);
            if(dispatcher!=null)dispatcher.InvokeShutdown();
        }

        // Reject UNC, mapped drives, junctions and cloud recall points before
        // passing an item to the Shell. Only inspect the top-level path.
        static FileInfo Local(string path)
        {
            if(path.Length<3 || !Char.IsLetter(path[0]) || path[1]!=':' || path[2]!='\\' ||
                path.IndexOf(':',2)>=0 || path.IndexOf('/')>=0)return null;
            uint drive=GetDriveType(path.Substring(0,3));
            if(drive!=2 && drive!=3)return null;
            for(int i=3;(i=path.IndexOf('\\',i))>=0;i++)
                if((File.GetAttributes(path.Substring(0,i))&Skip)!=0)return null;
            var info=new FileInfo(path);
            return (info.Attributes&Skip)==0?info:null;
        }
        // IPersistFile.Load(STGM_READ) + SLGP_RAWPATH only, with no Resolve,
        // target validation by Explorer, repair dialog or link write-back.
        static ImageSource Shortcut(string path)
        {
            var link=(IShellLink)new ShellLink();
            IntPtr pidl=IntPtr.Zero;
            try {
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Load(path,0);
                var buffer=new StringBuilder(1024);
                int index;
                bool named=false;
                for(int i=0;i<2;++i) {
                    buffer.Clear();
                    int hr=i==0?link.GetIconLocation(buffer,buffer.Capacity,out index):
                        link.GetPath(buffer,buffer.Capacity,IntPtr.Zero,4);
                    if(hr!=0 || buffer.Length==0)continue;
                    named=true;
                    var dest=Local(Environment.ExpandEnvironmentVariables(buffer.ToString().Trim('"')));
                    if(dest==null)continue;
                    if((dest.Attributes&FileAttributes.Directory)!=0)return folder;
                    if(!In(dest.Extension.ToLowerInvariant(),".exe .ico"))continue;
                    var icon=Icons.Extract(dest.FullName,Edge,Icon);
                    if(icon!=null)return icon;
                }
                // Packaged apps have no executable path in the link. Allow only
                // the known AppsFolder shell root item. Unknown PIDLs fall back.
                if(!named && link.GetIDList(out pidl)==0 && pidl!=IntPtr.Zero &&
                    Marshal.ReadInt16(pidl)==20 && Marshal.ReadByte(pidl,2)==0x1f &&
                    (Guid)Marshal.PtrToStructure(IntPtr.Add(pidl,4),typeof(Guid))==
                    new Guid("4234d49b-0245-4df3-b780-3893943456e1"))
                    return Icons.Extract(path,Edge,Icon);
                return null;
            } finally { Marshal.FreeCoTaskMem(pidl); Marshal.ReleaseComObject(link); }
        }
        static ImageSource Read(string path)
        {
            if(SystemTools.IsTool(path))return SystemTools.Icon(path)??file;
            var info=Local(path);
            if(info==null)return file;
            if((info.Attributes&FileAttributes.Directory)!=0)return folder;
            long stamp=info.LastWriteTimeUtc.Ticks,length=info.Length;
            for(var p=cache.First;p!=null;p=p.Next) {
                var entry=p.Value;
                if(!String.Equals(entry.Path,path,StringComparison.OrdinalIgnoreCase))continue;
                cache.Remove(p);
                if(entry.Stamp!=stamp || entry.Length!=length)break;
                cache.AddFirst(p);
                return entry.Art;
            }
            string ext=info.Extension.ToLowerInvariant();
            bool picture=In(ext,".jpg .jpeg .png .webp .bmp .gif .tif .tiff .heic .avif");
            bool video=In(ext,".mp4 .mov .avi .mkv .webm .wmv .m4v");
            ImageSource result=null;
            if(picture || video) {
                var thumb=Icons.Extract(path,Edge,picture && length<=32*1024*1024?Thumb:CachedThumb);
                if(thumb!=null)result=Photo(thumb);
            }
            if(result==null) {
                bool link=In(ext,".lnk .url .website .pif .scf .appref-ms");
                result=Icons.Extract(path,Edge,link?MemoryIcon:Icon);
                if(result==null && ext==".lnk")result=Shortcut(path);
            }
            if(result==null)return file;
            result.Freeze();
            if(cache.Count>=CacheLimit)cache.RemoveLast();
            cache.AddFirst(new Entry {Path=path,Stamp=stamp,Length=length,Art=result});
            return result;
        }
        static bool In(string ext,string types)
        {
            return ext.Length>1 && (" "+types+" ").IndexOf(" "+ext+" ",StringComparison.Ordinal)>=0;
        }

        static ImageSource Photo(BitmapSource image)
        {
            var d=new DrawingGroup();
            using(var dc=d.Open()) {
                dc.DrawRoundedRectangle(Icons.B("#20001739"),null,new Rect(1,4,94,92),10,10);
                dc.DrawRoundedRectangle(Icons.B("#41001739"),null,new Rect(2,3,92,91),9,9);
                dc.DrawRoundedRectangle(Icons.Gradient("#FFFFFF","#E3E8F1"),null,new Rect(2,1,92,90),8,8);
                dc.DrawRoundedRectangle(new ImageBrush(image){Stretch=Stretch.UniformToFill},
                    new Pen(Icons.B("#25000000"),.8),new Rect(5,4,86,84),5.5,5.5);
            }
            return new DrawingImage(d);
        }

        static ImageSource Symbol(bool isFolder)
        {
            var d=new DrawingGroup();
            using(var dc=d.Open()) {
                if(isFolder) {
                    dc.DrawGeometry(Icons.Gradient("#62C6FF","#2386DE"),null,Geometry.Parse(
                        "M2 11 Q2 3 10 3 H33 C40 3 41 11 48 11 H86 Q94 11 94 19 V67 Q94 76 86 76 H10 Q2 76 2 67 Z"));
                    dc.DrawRoundedRectangle(Icons.Gradient("#F9FFFF","#C3E8FF"),null,new Rect(6,16,84,47),5,5);
                    dc.DrawRoundedRectangle(Icons.Gradient("#B2EDFF","#4FAAF9"),new Pen(Icons.B("#BEF3FFFF"),1.2),
                        new Rect(1,21,94,56),8,8);
                } else {
                    dc.DrawGeometry(Icons.Gradient("#FFFFFF","#DCE5F5"),null,Geometry.Parse(
                        "M0 7 Q0 0 7 0 H48 L72 24 V89 Q72 96 65 96 H7 Q0 96 0 89 Z"));
                    dc.DrawGeometry(Icons.Gradient("#B8C7E0","#CEDAF0"),null,Geometry.Parse("M48 0 L72 24 H54 Q48 24 48 18 Z"));
                    for(int y=40;y<=68;y+=14)dc.DrawRoundedRectangle(Icons.B("#A3B5D2"),null,new Rect(13,y,y==68?30:46,4),2,2);
                }
            }
            var image=new DrawingImage(d);
            image.Freeze();
            return image;
        }

        internal static FrameworkElement Pile(string[] paths,double size)
        {
            var root=new Canvas {Width=size,Height=size,IsHitTestVisible=false};
            int count=Math.Min(3,paths==null?0:paths.Length);
            if(count==0)root.Children.Add(new Image {Source=folder,Width=size,Height=size,Stretch=Stretch.Uniform});
            for(int i=count-1;i>=0;i--) {
                double side=size*(count==1?.9:.76-.035*i);
                var layer=Tile(paths[i],side);
                double position=(count-1)*.5-i;
                Canvas.SetLeft(layer,(size-side)*.5+size*.065*position);
                Canvas.SetTop(layer,(size-side)*.5+size*.075*position);
                if(count>1) {
                    layer.RenderTransformOrigin=new Point(.5,.75);
                    layer.RenderTransform=new RotateTransform(i==0?2:i==1?-8:10);
                }
                root.Children.Add(layer);
            }
            return root;
        }
    }
}

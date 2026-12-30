using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.IO.MemoryMappedFiles;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace LumaDock
{
    // Only the temporary copy downloads and stages files. The running Dock can
    // stay open until it receives a ready signal and explicitly hands over.
    internal sealed class UpdateInstall : IDisposable
    {
        const string MainFile="LumaDock.exe", Helper="Update.exe", Prefix=".LumaDock-";
        static readonly string[] Files={"使用说明.txt","LumaDock.Recovery.exe",MainFile};
        static readonly string Self=Assembly.GetExecutingAssembly().Location;
        static readonly string Root=Path.GetDirectoryName(Self);
        internal static readonly Version Current=Assembly.GetExecutingAssembly().GetName().Version;
        static string Channel(string key) { return @"Local\LumaDock.Update."+key; }
        readonly string key=Guid.NewGuid().ToString("N");
        EventWaitHandle go;
        Process worker;
        bool committed;

        static bool Regular(string path)
        {
            return (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;
        }

        // One session-local, page-backed integer per job. It is only a display
        // hint; the ready event and package verification still gate installation.
        sealed class Transfer : IDisposable
        {
            readonly MemoryMappedFile map;
            readonly MemoryMappedViewAccessor view;
            int last=-1;
            internal Transfer(string key,bool create)
            {
                try {
                    string name=Channel(key)+".bytes";
                    map=create?MemoryMappedFile.CreateNew(name,sizeof(int)):MemoryMappedFile.OpenExisting(name);
                    view=map.CreateViewAccessor(0,sizeof(int));
                } catch(Exception) { } // Progress is optional if sharing is unavailable.
            }
            internal void Write(int bytes) { if(view!=null)view.Write(0,bytes); }
            internal void Sample(Action<int> report,int total,bool ready=false)
            {
                if(report==null)return;
                try {
                    int bytes=ready?total:view==null?0:view.ReadInt32(0);
                    if(bytes<=last || bytes>total)return;
                    last=bytes;
                    report(bytes);
                } catch(Exception) { }
            }
            public void Dispose()
            {
                try { if(view!=null)view.Dispose(); }
                catch(IOException) { } // A final progress flush is not required.
                finally { if(map!=null)map.Dispose(); }
            }
        }

        internal static UpdateInstall Prepare(ReleaseFeed release,Action<int> report=null)
        {
            var job=new UpdateInstall();
            try { job.Start(release,report);return job; }
            catch { job.Dispose();throw; }
        }

        void Start(ReleaseFeed release,Action<int> report)
        {
            if(release.Version<=Current || !String.Equals(Path.GetFileName(Self),MainFile,StringComparison.OrdinalIgnoreCase) ||
                !Regular(Self))throw new InvalidDataException();
            string dir=Path.Combine(Root,Prefix+key);
            Directory.CreateDirectory(dir);
            if(!Regular(dir))throw new IOException();
            string app=Path.Combine(dir,Helper);
            File.Copy(Self,app);
            go=new EventWaitHandle(false,EventResetMode.AutoReset,Channel(key)+".go");
            using(var ready=new EventWaitHandle(false,EventResetMode.AutoReset,Channel(key)+".ready"))
            using(var transfer=new Transfer(key,true))
            using(var parent=Process.GetCurrentProcess()) {
                transfer.Sample(report,release.Size);
                worker=Launch(app,"--install-update "+parent.Id+" "+release.Version+" "+release.Hash);
                if(Wait(ready,worker,120000,()=>transfer.Sample(report,release.Size))) {
                    transfer.Sample(report,release.Size,true);
                    return;
                }
                if(worker.HasExited && worker.ExitCode==2)throw new InvalidDataException();
                if(worker.HasExited && worker.ExitCode==3)throw new UnauthorizedAccessException();
                throw new IOException();
            }
        }

        static Process Launch(string file,string args)
        {
            return Process.Start(new ProcessStartInfo(file,args){
                UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(file)});
        }

        static bool Wait(EventWaitHandle signal,Process process,int timeout,Action sample=null)
        {
            var clock=Stopwatch.StartNew();
            do {
                if(signal.WaitOne(sample==null?100:50))return !process.HasExited;
                if(sample!=null)sample();
            } while(!process.HasExited && clock.ElapsedMilliseconds<timeout);
            return false;
        }

        internal void Commit()
        {
            if(worker.HasExited || !go.Set())throw new IOException();
            committed=true;
        }

        public void Dispose()
        {
            if(go!=null)go.Dispose();
            if(committed)worker.Dispose();
            else CleanAfter(worker,Path.Combine(Root,Prefix+key));
        }

        // Never recursively delete a directory. Backups survive incomplete recovery.
        static void CleanAfter(Process process,string dir)
        {
            Task.Run(delegate {
                try {
                    using(process)if(process!=null && !process.WaitForExit(150000))return;
                    if(!Directory.Exists(dir) || !Regular(dir))return;
                    foreach(var name in Files)File.Delete(Path.Combine(dir,name));
                    File.Delete(Path.Combine(dir,Helper));
                    Directory.Delete(dir);
                } catch(Exception) { }
            });
        }

        internal static void Extract(byte[] data,string dir,Version version)
        {
            if(version<=Current)throw new InvalidDataException();
            using(var stream=new MemoryStream(data,false))
            using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)) {
                if(zip.Entries.Count!=Files.Length)throw new InvalidDataException();
                var buffer=new byte[32768];
                foreach(string name in Files) {
                    var entry=zip.GetEntry(name);
                    if(entry==null || entry.Length<=0 || entry.Length>32*1024*1024)throw new InvalidDataException();
                    using(var output=new FileStream(Path.Combine(dir,name),FileMode.CreateNew,FileAccess.Write))
                    using(var input=entry.Open()) {
                        int n;
                        while((n=input.Read(buffer,0,buffer.Length))!=0) {
                            if(output.Length+n>entry.Length)throw new InvalidDataException();
                            output.Write(buffer,0,n);
                        }
                        if(output.Length!=entry.Length)throw new InvalidDataException();
                    }
                }
            }
            var assembly=AssemblyName.GetAssemblyName(Path.Combine(dir,MainFile));
            if(assembly.Name!="LumaDock" || assembly.Version!=version ||
                assembly.ProcessorArchitecture!=ProcessorArchitecture.Amd64)throw new InvalidDataException();
        }

        // The guard may still be releasing its image just after the parent exits.
        static void Retry(Action operation)
        {
            for(int n=0;;n++) {
                try { operation();return; }
                catch(IOException) { if(n==29)throw; }
                catch(UnauthorizedAccessException) { if(n==29)throw; }
                Thread.Sleep(100);
            }
        }

        // All files are on the same volume. Commit the executable last and keep
        // the originals until the replacement has opened its main window.
        internal static bool Replace(string dir,string root,Func<bool?> start)
        {
            int count=0;
            var existed=new bool[Files.Length];
            try {
                foreach(string name in Files) {
                    string src=Path.Combine(dir,name),dest=Path.Combine(root,name);
                    existed[count]=File.Exists(dest);
                    if(!Regular(src) || existed[count] && !Regular(dest))throw new IOException();
                    if(existed[count])Retry(()=>File.Replace(src,dest,src+".old"));
                    else File.Move(src,dest);
                    count++;
                }
                var started=start();
                if(!started.HasValue)return true; // A slow, live process still owns the image. Retain its backups.
                if(!started.Value)throw new IOException();
            } catch {
                while(count>0) {
                    string name=Files[--count];
                    string backup=Path.Combine(dir,name+".old"),dest=Path.Combine(root,name);
                    if(!existed[count])File.Delete(dest);
                    else if(File.Exists(backup))Retry(()=>File.Replace(backup,dest,null));
                }
                return false;
            }
            foreach(string name in Files) {
                try { File.Delete(Path.Combine(dir,name+".old")); } catch(Exception) { }
            }
            return true;
        }

        internal static int Run(string[] args)
        {
            try {
                Version requested;
                int pid;
                var folder=new DirectoryInfo(Root);
                Guid token;
                if(args.Length!=4 || !int.TryParse(args[1],out pid) || !Version.TryParse(args[2],out requested) ||
                   requested<=Current || Path.GetFileName(Self)!=Helper || !Regular(Root) ||
                   !folder.Name.StartsWith(Prefix,StringComparison.Ordinal) ||
                   !Guid.TryParseExact(folder.Name.Substring(Prefix.Length),"N",out token))return 2;
                string key=token.ToString("N"),root=folder.Parent.FullName,app=Path.Combine(root,MainFile);
                using(var parent=Process.GetProcessById(pid))
                using(var ready=EventWaitHandle.OpenExisting(Channel(key)+".ready"))
                using(var commit=EventWaitHandle.OpenExisting(Channel(key)+".go")) {
                    if(!String.Equals(parent.MainModule.FileName,app,StringComparison.OrdinalIgnoreCase))return 2;
                    // Require both the original offer and a fresh response from the fixed GitHub endpoint.
                    var release=ReleaseFeed.Check(Current);
                    if(release==null || release.Version!=requested || release.Hash!=args[3])return 2;
                    byte[] bytes;
                    using(var transfer=new Transfer(key,false))bytes=release.Download(transfer.Write);
                    try { Extract(bytes,Root,requested); }
                    catch(IOException){return 3;}
                    foreach(string name in Files) {
                        string target=Path.Combine(root,name);
                        if(Directory.Exists(target) || File.Exists(target) && (!Regular(target) ||
                            (File.GetAttributes(target)&FileAttributes.ReadOnly)!=0))return 3;
                    }
                    ready.Set();
                    if(!commit.WaitOne(15000) || !parent.WaitForExit(30000))return 1;
                }
                using(var self=Process.GetCurrentProcess())
                using(var started=new EventWaitHandle(false,EventResetMode.AutoReset,Channel(key)+".started")) {
                    string suffix=" "+key+" "+self.Id;
                    if(!Replace(Root,root,delegate {
                        using(var next=Launch(app,"--updated"+suffix)) {
                            if(Wait(started,next,30000))return true;
                            return next.HasExited?(bool?)false:null;
                        }
                    }))using(var old=Launch(app,"--rolled-back"+suffix))Wait(started,old,30000);
                }
                return 0;
            } catch(InvalidDataException){return 2;}
              catch(BadImageFormatException){return 2;}
              catch(UnauthorizedAccessException){return 3;}
              catch(Exception){return 1;}
        }

        internal static bool Acknowledge(string[] args)
        {
            Guid id;int pid;
            if(args.Length!=3 || (args[0]!="--updated" && args[0]!="--rolled-back") ||
               !Guid.TryParseExact(args[1],"N",out id) || !int.TryParse(args[2],out pid))return false;
            try {
                string dir=Path.Combine(Root,Prefix+id.ToString("N"));
                var helper=Process.GetProcessById(pid);
                if(!String.Equals(helper.MainModule.FileName,Path.Combine(dir,Helper),StringComparison.OrdinalIgnoreCase)){
                    helper.Dispose();return false;
                }
                using(var started=EventWaitHandle.OpenExisting(Channel(args[1])+".started"))started.Set();
                CleanAfter(helper,dir);
                return true;
            } catch(Exception){return false;}
        }
    }
}

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Storage.Streams;
using Imaging=Windows.Graphics.Imaging;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;
using UI = LumaDock.ControlCenter;

namespace LumaDock
{
    // The desktop player and the island share one read-only snapshot. Only a
    // button click sends a transport command, always to the displayed player.
    internal sealed class MediaTile : Grid
    {
        sealed class Track
        {
            internal Session Session;
            internal string Title="",Artist="",Source="";
            internal bool Playing,Previous,Toggle,Next;
            internal BitmapSource Cover;
            internal double Position,Duration,Speed;
            internal DateTimeOffset Updated;
        }
        static Manager manager;
        static readonly Track empty=new Track();
        static Track current=empty;
        static bool busy,command,watching,changedWhileBusy;
        static Manager observedManager;
        static Session observedPlayer;
        static DateTime retry,refreshAt;
        static int queued;
        internal static string NowPlaying {get{return current.Title;}}
        internal static bool Playing {get{return current.Playing;}}
        internal static BitmapSource Artwork {get{return current.Cover;}}
        internal static event Action Changed;

        static async Task<BitmapSource> Cover(IRandomAccessStreamReference art)
        {
            if(art==null)return null;
            try {
                using(var source=await DeviceAsync.Run(art.OpenReadAsync())){
                    if(source.Size==0 || source.Size>8*1024*1024)return null;
                    // Decode from the seekable WinRT stream on the worker thread.
                    // Avoid two full-size compressed copies on each track change.
                    var decoder=await DeviceAsync.Run(Imaging.BitmapDecoder.CreateAsync(source));
                    double scale=Math.Min(1,136.0/Math.Max(decoder.PixelWidth,decoder.PixelHeight));
                    int w=Math.Max(1,(int)Math.Round(decoder.PixelWidth*scale));
                    int h=Math.Max(1,(int)Math.Round(decoder.PixelHeight*scale));
                    var resize=new Imaging.BitmapTransform{ScaledWidth=(uint)w,ScaledHeight=(uint)h,
                        InterpolationMode=Imaging.BitmapInterpolationMode.Fant};
                    var pixels=await DeviceAsync.Run(decoder.GetPixelDataAsync(Imaging.BitmapPixelFormat.Bgra8,
                        Imaging.BitmapAlphaMode.Premultiplied,resize,Imaging.ExifOrientationMode.IgnoreExifOrientation,
                        Imaging.ColorManagementMode.ColorManageToSRgb));
                    var small=BitmapSource.Create(w,h,96,96,PixelFormats.Pbgra32,null,pixels.DetachPixelData(),4*w);
                    small.Freeze();
                    return small;
                }
            } catch(Exception){return null;}
        }

        static async Task<Track> Read(Track old)
        {
            if(manager==null)manager=await DeviceAsync.Run(Manager.RequestAsync());
            var player=manager.GetCurrentSession();
            if(player==null)return empty;
            var info=player.GetPlaybackInfo();
            if(info==null || info.PlaybackStatus==Status.Closed)return empty;
            var buttons=info.Controls;
            var t=new Track{Session=player,Source=player.SourceAppUserModelId,Playing=info.PlaybackStatus==Status.Playing,
                Previous=buttons.IsPreviousEnabled,Next=buttons.IsNextEnabled,Toggle=buttons.IsPlayPauseToggleEnabled ||
                (info.PlaybackStatus==Status.Playing?buttons.IsPauseEnabled:buttons.IsPlayEnabled)};
            // Some players publish controls without metadata or a seekable timeline.
            try {
                var meta=await DeviceAsync.Run(player.TryGetMediaPropertiesAsync());
                if(meta!=null){
                    t.Title=meta.Title??"";
                    t.Artist=String.IsNullOrWhiteSpace(meta.Artist)?meta.AlbumArtist??"":meta.Artist;
                    if(meta.Thumbnail!=null)
                        t.Cover=old.Title==t.Title && old.Artist==t.Artist && old.Source==t.Source && old.Cover!=null?
                            old.Cover:await Cover(meta.Thumbnail);
                }
            }catch(COMException){}catch(UnauthorizedAccessException){}
            try {
                var time=player.GetTimelineProperties();
                if(time!=null && time.EndTime>time.StartTime){
                    t.Position=(time.Position-time.StartTime).TotalSeconds;
                    t.Duration=(time.EndTime-time.StartTime).TotalSeconds;
                    t.Updated=time.LastUpdatedTime;
                    t.Speed=t.Playing?info.PlaybackRate.GetValueOrDefault(1):0;
                }
            }catch(COMException){}catch(UnauthorizedAccessException){}
            return t;
        }

        static void Signal(object sender,object args)
        {
            var app=Application.Current;
            if(app==null || app.Dispatcher.HasShutdownStarted ||
                System.Threading.Interlocked.Exchange(ref queued,1)!=0)return;
            app.Dispatcher.BeginInvoke(new Action(delegate{
                System.Threading.Interlocked.Exchange(ref queued,0);
                if(!watching)return;
                if(busy)changedWhileBusy=true;
                else Poll(true);
            }));
        }
        static void Observe(Manager next,Session player)
        {
            if(observedPlayer!=player){
                if(observedPlayer!=null){
                    try{observedPlayer.PlaybackInfoChanged-=Signal;}catch(Exception){}
                    try{observedPlayer.MediaPropertiesChanged-=Signal;}catch(Exception){}
                }
                observedPlayer=player;
                if(player!=null){
                    try{player.PlaybackInfoChanged+=Signal;player.MediaPropertiesChanged+=Signal;}
                    catch(Exception){Observe(next,null);}
                }
            }
            if(observedManager==next)return;
            if(observedManager!=null)try{observedManager.CurrentSessionChanged-=Signal;}catch(Exception){}
            observedManager=null;
            if(next!=null)try{next.CurrentSessionChanged+=Signal;observedManager=next;}catch(Exception){}
        }
        internal static void Watch(bool active)
        {
            if(!active){
                if(!watching)return;
                watching=false;
                Observe(null,null);
                current=empty;
                return;
            }
            bool resume=!watching;
            watching=true;
            Poll(resume);
        }
        static async void Poll(bool force)
        {
            if(!force && DateTime.UtcNow<refreshAt)return;
            await Sync();
        }
        static async Task Sync()
        {
            if(busy || DateTime.UtcNow<retry)return;
            busy=true;
            var before=current;
            try {current=await Task.Run(()=>Read(current));}
            catch(Exception){
                current=empty;
                retry=DateTime.UtcNow.AddSeconds(manager==null?60:4);
                manager=null;
            } finally{busy=false;}
            if(!watching){current=empty;return;}
            Observe(manager,current.Session);
            // Events wake a sleeping player immediately. Keep a poll for
            // players with incomplete metadata or missing session events.
            bool listening=observedManager!=null && observedPlayer==current.Session;
            refreshAt=DateTime.UtcNow.AddSeconds(!listening || current.Playing && current.Cover==null?1.5:current==empty?12:5);
            var listener=Changed;
            if(listener!=null && (before.Title!=current.Title || before.Artist!=current.Artist ||
                before.Playing!=current.Playing || before.Cover!=current.Cover || before.Source!=current.Source))listener();
            if(changedWhileBusy){changedWhileBusy=false;Poll(true);}
        }

        Track shown;
        readonly Border art,fill;
        readonly TextBlock play,title,artist,note;
        readonly Button prev,toggle,next;
        readonly double length;
        internal readonly MusicWave Wave;
        static readonly Brush placeholder=Icons.Gradient("#956A55A0","#704A638F");

        internal MediaTile(bool compact)
        {
            Width=compact?176:218;Height=compact?66:82;
            double size=compact?46:62,x=compact?56:75;
            length=Width-x;
            note=UI.Icon("\uE8D6",compact?18:24);
            art=new Border{CornerRadius=new CornerRadius(compact?9:12),Child=note,Background=placeholder};
            UI.Place(this,art,0,(Height-size)/2,size,size);
            title=UI.Label("",compact?12:14);title.FontWeight=FontWeights.SemiBold;
            artist=UI.Label("",compact?10:11.5);artist.Opacity=.73;
            UI.Place(this,title,x,0,length,compact?17:22);
            UI.Place(this,artist,x,compact?17:22,length,compact?15:18);
            if(compact){
                Wave=new MusicWave(11);
                UI.Place(this,Wave,x,17,46,15);
            }
            fill=new Border{Height=3,HorizontalAlignment=HorizontalAlignment.Left,CornerRadius=new CornerRadius(2),Background=Brushes.White};
            UI.Place(this,new Border{Background=Icons.B("#42FFFFFF"),CornerRadius=new CornerRadius(2),Child=fill},
                x,compact?36:46,length,3);
            play=UI.Icon("\uE768",compact?13:15);
            prev=UI.Button(Ui.T("上一首","上一首","Previous"),UI.Icon("\uE892",12),()=>Send(-1),true);
            toggle=UI.Button(Ui.T("播放或暂停","播放或暫停","Play or pause"),play,()=>Send(0),true);
            next=UI.Button(Ui.T("下一首","下一首","Next"),UI.Icon("\uE893",12),()=>Send(1),true);
            double w=compact?33:39,h=compact?24:29,left=x+(length-w*3)/2;
            UI.Place(this,prev,left,Height-h,w,h);
            UI.Place(this,toggle,left+w,Height-h,w,h);
            UI.Place(this,next,left+2*w,Height-h,w,h);
            Refresh();
        }
        async void Send(int direction)
        {
            var t=shown;
            if(command || t.Session==null || current.Source!=t.Source)return;
            command=true;
            try {
                await Task.Run(async delegate {
                    var s=t.Session;
                    var op=direction<0?s.TrySkipPreviousAsync():direction>0?s.TrySkipNextAsync():
                        s.GetPlaybackInfo().Controls.IsPlayPauseToggleEnabled?s.TryTogglePlayPauseAsync():
                        t.Playing?s.TryPauseAsync():s.TryPlayAsync();
                    await DeviceAsync.Run(op);
                });
                await Task.Delay(140);
            } catch(Exception){} // A session can end between pointer down and release.
            finally {command=false;}
            await Sync();
            if(IsVisible)Refresh();
        }
        static void Enable(Button b,bool enabled)
        {
            if(b.IsEnabled==enabled)return;
            b.IsEnabled=enabled;b.Opacity=enabled?1:.35;
        }
        internal void Refresh()
        {
            var t=current;
            if(shown==t && !t.Playing)return;
            if(Wave!=null){
                Wave.Visibility=t.Playing?Visibility.Visible:Visibility.Collapsed;
                double inset=t.Playing?52:0;
                artist.Margin=new Thickness(56+inset,17,0,0);
                artist.Width=length-inset;
            }
            if(shown==null || shown.Cover!=t.Cover){
                art.Background=t.Cover==null?placeholder:new ImageBrush(t.Cover){Stretch=Stretch.UniformToFill};
                note.Visibility=t.Cover==null?Visibility.Visible:Visibility.Collapsed;
            }
            shown=t;
            title.Text=t==empty?Ui.T("暂无播放","目前沒有播放","Not playing"):
                String.IsNullOrWhiteSpace(t.Title)?Ui.T("媒体","媒體","Media"):t.Title;
            artist.Text=t==empty?Ui.T("等待播放器","等待播放器","Waiting for player"):
                String.IsNullOrWhiteSpace(t.Artist)?(t.Playing?Ui.T("播放中","播放中","Playing"):Ui.T("未播放","未播放","Not playing")):t.Artist;
            play.Text=t.Playing?"\uE769":"\uE768";
            Enable(prev,t.Previous);Enable(toggle,t.Toggle);Enable(next,t.Next);
            double elapsed=(DateTimeOffset.UtcNow-t.Updated).TotalSeconds;
            var seconds=t.Position+(elapsed>0 && elapsed<86400?elapsed*t.Speed:0);
            fill.Width=t.Duration>0 && !Double.IsNaN(seconds)?length*Math.Max(0,Math.Min(1,seconds/t.Duration)):0;
        }
    }

    internal sealed class PerformanceTile : Grid
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Memory { public uint Size,Load; public ulong Total,Available,Page,FreePage,Virtual,FreeVirtual,Extended; }
        [DllImport("kernel32")]static extern bool GlobalMemoryStatusEx(ref Memory status);
        [DllImport("kernel32")]static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
        long lastIdle,lastTotal;
        readonly Gauge cpu,ram,disk;
        readonly DriveInfo systemDrive=new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
        DateTime nextVolume;
        sealed class Gauge : Grid
        {
            readonly System.Windows.Shapes.Path arc;
            readonly TextBlock percent;
            int last=-2;
            internal Gauge(string name,Brush color)
            {
                UI.Place(this,new System.Windows.Shapes.Ellipse{Stroke=Icons.B("#33FFFFFF"),StrokeThickness=3},4,1,44,44);
                arc=new System.Windows.Shapes.Path{Stroke=color,StrokeThickness=3,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
                Children.Add(arc);
                percent=UI.Label("",11);percent.TextAlignment=TextAlignment.Center;percent.FontWeight=FontWeights.SemiBold;
                UI.Place(this,percent,0,12,52,21);
                var label=UI.Label(name,10);label.TextAlignment=TextAlignment.Center;label.Opacity=.8;
                UI.Place(this,label,0,47,52,16);
                Set(-1);
            }
            internal void Set(int value)
            {
                if(last==value)return;
                last=value;
                percent.Text=value<0?"—":value+"%";
                if(value<=0){arc.Data=null;return;}
                double a=Math.Min(.99999,value/100.0)*2*Math.PI;
                var shape=new StreamGeometry();
                using(var p=shape.Open()){
                    p.BeginFigure(new Point(26,2.5),false,false);
                    p.ArcTo(new Point(26+20.5*Math.Sin(a),23-20.5*Math.Cos(a)),new Size(20.5,20.5),0,
                        a>Math.PI,SweepDirection.Clockwise,true,false);
                }
                shape.Freeze();arc.Data=shape;
            }
        }
        internal PerformanceTile()
        {
            Width=170;Height=64;
            cpu=new Gauge("CPU",Icons.Gradient("#74D7FF","#438FFF"));
            ram=new Gauge("RAM",Icons.Gradient("#61F9C8","#20A588"));
            disk=new Gauge(systemDrive.Name.TrimEnd('\\'),Icons.Gradient("#D6A9FF","#955FE5"));
            disk.ToolTip=Ui.T("系统盘已用空间","系統碟已用空間","System drive space used");
            UI.Place(this,cpu,1,0,52,64);UI.Place(this,ram,59,0,52,64);UI.Place(this,disk,117,0,52,64);
            Refresh();
        }
        internal void Refresh()
        {
            var mem=new Memory{Size=(uint)Marshal.SizeOf(typeof(Memory))};
            ram.Set(GlobalMemoryStatusEx(ref mem)?(int)mem.Load:-1);
            if(DateTime.UtcNow>=nextVolume){
                nextVolume=DateTime.UtcNow.AddMinutes(1);
                try {
                    long totalBytes=systemDrive.TotalSize;
                    disk.Set(totalBytes>0?(int)Math.Round(100-100.0*systemDrive.TotalFreeSpace/totalBytes):-1);
                }catch(IOException){disk.Set(-1);}catch(UnauthorizedAccessException){disk.Set(-1);}
            }
            long idle,kernel,user;
            if(!GetSystemTimes(out idle,out kernel,out user)){cpu.Set(-1);return;}
            long total=kernel+user,delta=total-lastTotal;
            if(lastTotal!=0 && delta>0)
                cpu.Set((int)Math.Round(Math.Max(0,Math.Min(100,100-100.0*(idle-lastIdle)/delta))));
            lastTotal=total;lastIdle=idle;
        }
    }
}

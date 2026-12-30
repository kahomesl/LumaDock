using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using Windows.Media;
using Windows.Media.Playback;
using Windows.Storage.Streams;
using Manager=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Status=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace LumaDock
{
    // Manual SMTC metadata only. Do not take over an active media session.
    internal static class MediaSessionTests
    {
        static async Task Wait(Func<bool> ready,string message)
        {
            var watch=Stopwatch.StartNew();
            while(!ready() && watch.ElapsedMilliseconds<3500)await Task.Delay(40);
            if(!ready())throw new Exception(message);
            Console.WriteLine(message+" passed after "+watch.ElapsedMilliseconds+" ms");
        }
        static async Task Verify()
        {
            var manager=await DeviceAsync.Run(Manager.RequestAsync());
            foreach(var session in manager.GetSessions()){
                var state=session.GetPlaybackInfo();
                if(state!=null && state.PlaybackStatus==Status.Playing){
                    Console.WriteLine("Active playback detected. No test player started.");return;
                }
            }
            MediaTile.Watch(true);
            await Task.Delay(480);
            using(var source=new InMemoryRandomAccessStream())
            using(var demo=new MediaPlayer()){
                using(var output=source.GetOutputStreamAt(0))
                using(var writer=new DataWriter(output)){
                    // Reuse a bundled test image. No dependency on captured screens or preview files.
                    using(var image=typeof(MediaSessionTests).Assembly.GetManifestResourceStream("Flags"))
                    using(var reader=new BinaryReader(image))
                        writer.WriteBytes(reader.ReadBytes((int)image.Length));
                    await DeviceAsync.Run(writer.StoreAsync());
                    await DeviceAsync.Run(writer.FlushAsync());
                    writer.DetachStream();
                }
                source.Seek(0);
                demo.CommandManager.IsEnabled=false;
                var controls=demo.SystemMediaTransportControls;
                try{
                    controls.IsEnabled=true;
                    controls.IsPlayEnabled=controls.IsPauseEnabled=true;
                    var display=controls.DisplayUpdater;
                    display.Type=MediaPlaybackType.Music;
                    display.MusicProperties.Title="Luma Visual Test 01";
                    display.MusicProperties.Artist="Test";
                    display.Thumbnail=RandomAccessStreamReference.CreateFromStream(source);
                    display.Update();
                    controls.PlaybackStatus=MediaPlaybackStatus.Playing;
                    await Wait(()=>MediaTile.NowPlaying=="Luma Visual Test 01" && MediaTile.Playing,"SMTC playing event");
                    await Wait(()=>MediaTile.Artwork!=null,"SMTC art");
                    display.MusicProperties.Title="Luma Visual Test 02";
                    display.Update();
                    await Wait(()=>MediaTile.NowPlaying=="Luma Visual Test 02","title change");
                    controls.PlaybackStatus=MediaPlaybackStatus.Paused;
                    await Wait(()=>!MediaTile.Playing,"pause event");
                }finally{
                    controls.PlaybackStatus=MediaPlaybackStatus.Closed;
                    controls.DisplayUpdater.ClearAll();
                    controls.IsEnabled=false;
                }
            }
        }
        [STAThread]static int Main(){
            if(!ResidentMemory.Configure())return 2;
            int code=1;
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.Startup+=async delegate{
                // Match DockWindow.Scan. The OS may publish a new session
                // before its cover without a second properties notification.
                var scan=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(1750)};
                scan.Tick+=delegate{MediaTile.Watch(true);};
                scan.Start();
                try{await Verify();code=0;}
                catch(Exception e){Console.WriteLine("FAILED "+e.GetType().Name+" "+e.Message);}
                finally{scan.Stop();MediaTile.Watch(false);app.Shutdown();}
            };
            app.Run();return code;
        }
    }
}

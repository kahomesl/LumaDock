using System;
using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Threading;
using System.Threading.Tasks;

namespace LumaDock
{
    internal static class AudioPeakTests
    {
        // Three very quiet, tapered test pulses. No system volume changes.
        static MemoryStream Pulses()
        {
            int rate=44100;
            var stream=new MemoryStream();
            var wav=new BinaryWriter(stream);
            wav.Write(0x46464952);wav.Write(36+2*rate);wav.Write(0x45564157);wav.Write(0x20746d66);
            wav.Write(16);wav.Write((short)1);wav.Write((short)1);wav.Write(rate);
            wav.Write(rate*2);wav.Write((short)2);wav.Write((short)16);wav.Write(0x61746164);wav.Write(rate*2);
            for(int i=0;i<rate;i++){
                double u=(i*3.0/rate)%1;
                double gain=u<.55?Math.Sin(u*Math.PI/.55):0;
                wav.Write((short)(Math.Sin(2*Math.PI*330*i/rate)*gain*gain*400));
            }
            stream.Position=0;
            return stream;
        }
        static async Task Verify(Dispatcher dispatcher,bool sound)
        {
            int volume=ControlCenter.OutputVolume();
            if(volume<0)throw new Exception("no output device");
            int ticks=0,changes=0;float max=0,last=0;
            using(var feed=new ControlCenter.Audio.Peaks(dispatcher,level=>{
                if(Math.Abs(level-last)>.0003f)changes++;
                last=level;max=Math.Max(max,level);ticks++;
            })){
                await Task.Delay(420);
                if(ticks<3)throw new Exception("peak endpoint unavailable");
                if(sound && max<.001f){
                    using(var stream=Pulses())
                    using(var player=new SoundPlayer(stream)){
                        await Task.Run(()=>player.PlaySync());
                    }
                }
                await Task.Delay(490);
            }
            int previous=ticks;
            await Task.Delay(160);
            if(ticks!=previous || (sound && (max<=0 || changes<4)))throw new Exception("no live response or failed to stop");
            Console.WriteLine("Output level read, callbacks="+ticks+" changes="+changes+"; stopped on dispose");
        }
        [STAThread]static int Main(string[] args){
            int code=1;
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.Startup+=async delegate{
                try{await Verify(app.Dispatcher,Array.IndexOf(args,"--pulses")>=0);code=0;}
                catch(Exception e){Console.WriteLine("FAILED: "+e.Message);}
                finally{app.Shutdown();}
            };
            app.Run();return code;
        }
    }
}
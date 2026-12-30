using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace LumaDock
{
    internal sealed partial class ControlCenter
    {
        internal static partial class Audio
        {
            [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            interface IPeakMeter
            {
                [PreserveSig] int GetPeakValue(out float level);
            }

            // One worker for both island views. Only normalized output peaks cross
            // the interface. No microphone, playback capture or audio buffers.
            internal sealed class Peaks : IDisposable
            {
                readonly Timer timer;
                readonly Dispatcher dispatcher;
                readonly Action paint;
                IPeakMeter meter;
                string endpoint;
                volatile bool stopped;
                int queued;
                volatile float peak;
                DateTime check;
                internal Peaks(Dispatcher ui,Action<float> report)
                {
                    dispatcher=ui;
                    paint=delegate{
                        Interlocked.Exchange(ref queued,0);
                        if(!stopped)report(peak);
                    };
                    timer=new Timer(Read,null,Timeout.Infinite,Timeout.Infinite);
                    timer.Change(0,Timeout.Infinite);
                }
                void Release()
                {
                    if(meter!=null)Marshal.ReleaseComObject(meter);
                    meter=null;endpoint=null;
                }
                void Bind()
                {
                    IDevices devices=null;
                    IDevice device=null;
                    try{
                        devices=(IDevices)new Enumerator();
                        devices.GetDefaultAudioEndpoint(0,1,out device);
                        string id;device.GetId(out id);
                        if(meter!=null && id==endpoint)return;
                        Release();
                        object service;
                        var iid=typeof(IPeakMeter).GUID;
                        device.Activate(ref iid,23,IntPtr.Zero,out service);
                        meter=(IPeakMeter)service;
                        endpoint=id;
                    }finally{
                        if(device!=null)Marshal.ReleaseComObject(device);
                        if(devices!=null)Marshal.ReleaseComObject(devices);
                    }
                }
                void Read(object ignored)
                {
                    if(stopped || dispatcher.HasShutdownStarted){Release();timer.Dispose();return;}
                    float value=0;
                    try{
                        if(DateTime.UtcNow>=check){
                            check=DateTime.UtcNow.AddSeconds(2);
                            Bind();
                        }
                        if(meter!=null && meter.GetPeakValue(out value)<0){Release();value=0;}
                    }catch(Exception){Release();value=0;}
                    peak=value;
                    if(!stopped && Interlocked.Exchange(ref queued,1)==0)
                        dispatcher.BeginInvoke(DispatcherPriority.Background,paint);
                    // A one-shot timer cannot race two reads or release a meter mid-call.
                    timer.Change(meter==null?400:32,Timeout.Infinite);
                }
                public void Dispose(){stopped=true;}
            }
        }
    }

    // A short rolling history of actual peaks. It falls back to a quiet line
    // on silence; a steady input cannot produce a fabricated pulse.
    internal sealed class MusicWave : FrameworkElement
    {
        readonly double[] history;
        readonly Brush tint=Icons.Gradient("#FFF3E5FF","#FFA089FF");
        internal MusicWave(int bars)
        {
            history=new double[bars];
            IsHitTestVisible=false;
        }
        internal void Push(float sample)
        {
            double level=sample>.001f?Math.Min(1,Math.Sqrt(sample)*1.12):0;
            double y=history[0]+(level-history[0])*(level>history[0]?.86:.48);
            if(y<.01)y=0;
            bool changed=Math.Abs(y-history[0])>.002;
            for(int i=history.Length-1;i>0;i--){
                if(Math.Abs(history[i]-history[i-1])>.002)changed=true;
                history[i]=history[i-1];
            }
            history[0]=y;
            if(changed)InvalidateVisual();
        }
        internal void Reset()
        {
            Array.Clear(history,0,history.Length);InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc)
        {
            int n=history.Length;
            double step=ActualWidth/n,w=Math.Min(step*.62,2.55);
            for(int i=0;i<n;i++){
                double envelope=1-.55*Math.Abs(2.0*i/(n-1)-1);
                double h=w+(ActualHeight-w)*history[n-1-i]*envelope;
                dc.DrawRoundedRectangle(tint,null,new Rect((i+.5)*step-w/2,(ActualHeight-h)/2,w,h),w/2,w/2);
            }
        }
    }
}
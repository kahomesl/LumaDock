using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Windows.Storage.Streams;

namespace LumaDock
{
    internal static class MediaCoverTests
    {
        static async Task Check()
        {
            var bytes=File.ReadAllBytes(@"assets\flags.png");
            using(var stream=new InMemoryRandomAccessStream()){
                using(var output=stream.GetOutputStreamAt(0))
                using(var writer=new DataWriter(output)){
                    writer.WriteBytes(bytes);
                    await DeviceAsync.Run(writer.StoreAsync());
                    await DeviceAsync.Run(writer.FlushAsync());
                    writer.DetachStream();
                }
                stream.Seek(0);
                var art=RandomAccessStreamReference.CreateFromStream(stream);
                var method=typeof(MediaTile).GetMethod("Cover",BindingFlags.NonPublic|BindingFlags.Static);
                var small=await (Task<BitmapSource>)method.Invoke(null,new object[]{art});
                if(small==null || Math.Max(small.PixelWidth,small.PixelHeight)!=136 || !small.IsFrozen)
                    throw new Exception("media decode failed");
                Console.WriteLine("Media cover decoded and frozen "+small.PixelWidth+"x"+small.PixelHeight);
            }
        }
        [STAThread]static int Main(){
            try{Task.Run((Func<Task>)Check).GetAwaiter().GetResult();return 0;}
            catch(Exception e){Console.WriteLine(e);return 1;}
        }
    }
}
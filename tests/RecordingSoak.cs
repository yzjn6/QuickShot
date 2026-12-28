#if !RECORD_FIXTURE
#error The soak test only accepts generated input.
#endif
using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace QuickShot
{
    internal sealed partial class RecordingSession
    {
        [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr handle,int flags);
        static int Main(string[] args)
        {
            Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
            string root=args[1];
            var tool=new MediaTool(args[0]);
            int seconds=int.Parse(args[2]);
            using (var capture=new RecordingSession(tool,new Rectangle(0,0,1920,1080),30,false,root))
            using (var app=Process.GetCurrentProcess())
            using (var log=new StreamWriter(Path.Combine(root,"samples.csv")))
            {
                int dropped=0,duplicated=0;
                log.AutoFlush=true;
                log.WriteLine("ms,frames,drop,duplicate,cpuMs,privateBytes,gdi,handles,bytes");
                var watch=Stopwatch.StartNew();
                capture.Start();
                var encoder=capture.process;
                encoder.OutputDataReceived+=delegate(object sender,DataReceivedEventArgs e) {
                    int value;
                    if (e.Data==null) return;
                    if (e.Data.StartsWith("drop_frames=") && int.TryParse(e.Data.Substring(12),out value))
                        Volatile.Write(ref dropped,value);
                    if (e.Data.StartsWith("dup_frames=") && int.TryParse(e.Data.Substring(11),out value))
                        Volatile.Write(ref duplicated,value);
                };
                do
                {
                    Thread.Sleep(1000);
                    if(capture.LowSpace || capture.Failed) throw new IOException("capture interrupted");
                    encoder.Refresh();
                    app.Refresh();
                    var part=new FileInfo(capture.pending);
                    log.WriteLine("{0},{1},{2},{3},{4:F1},{5},{6},{7},{8}",watch.ElapsedMilliseconds,
                        Volatile.Read(ref capture.frames),Volatile.Read(ref dropped),Volatile.Read(ref duplicated),
                        (encoder.TotalProcessorTime+app.TotalProcessorTime).TotalMilliseconds,
                        encoder.PrivateMemorySize64+app.PrivateMemorySize64,
                        GetGuiResources(encoder.Handle,0)+GetGuiResources(app.Handle,0),
                        encoder.HandleCount+app.HandleCount,part.Exists?part.Length:0);
                    if (watch.Elapsed.TotalSeconds>seconds+60) throw new TimeoutException("Encoder fell behind");
                } while (watch.Elapsed.TotalSeconds<seconds || capture.Duration<seconds);
                long stop=watch.ElapsedMilliseconds;
                capture.Pause();
                Console.WriteLine("wallMs={0} duration={1} dropped={2} duplicate={3} stopMs={4}",stop,capture.Duration,
                    dropped,duplicated,watch.ElapsedMilliseconds-stop);
                using (var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(8)))
                    tool.Export(capture.Playlist,Path.Combine(root,"sample.mp4"),0,capture.Duration,30,128,80,false,false,timeout.Token);
                capture.Discard();
                return 0;
            }
        }
    }
}

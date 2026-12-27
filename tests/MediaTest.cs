using System;
using System.Threading;
using System.IO;

namespace QuickShot
{
    static class MediaTest
    {
        static void Main(string[] args)
        {
            var tool=new MediaTool(args[0]);
            var token=CancellationToken.None;
            string folder=args[1];
            using (var session=new RecordingSession(tool,new System.Drawing.Rectangle(0,0,1920,1080),30,false,folder))
            {
                for (int i=0;i<2;i++)
                {
                    session.Start();
                    Thread.Sleep(1250);
                    session.Pause();
                    if (session.Running || session.Duration<(i+1)*0.6) throw new Exception("recording duration");
                    double paused=session.Duration;
                    Thread.Sleep(150);
                    if (session.Duration!=paused) throw new Exception("paused clock");
                }
                Console.WriteLine("1080p30 synthetic pause/resume seconds "+session.Duration);
                tool.Export(session.Playlist,Path.Combine(folder,"1080.mp4"),0,session.Duration,30,256,80,false,false,token);
                session.Discard();
                if (Directory.Exists(session.Folder)) throw new Exception("cleanup");
            }
            var parts=new string[2];
            for (int i=0; i<2; i++)
            {
                parts[i]=Path.Combine(folder,"part"+i+".mkv");
                tool.Run("-f lavfi -i testsrc2=size=640x360:rate=30 -t 1 -c:v libx264 -preset ultrafast "+MediaTool.Quote(parts[i]),token);
            }
            string list=MediaTool.Playlist(folder,parts);
            foreach (string ext in new[] {".mp4",".gif",".webp"})
            {
                string path=Path.Combine(folder,"裁剪"+ext);
                tool.Export(list,path,0.4,1.6,15,128,80,false,false,token);
                Console.WriteLine(ext+" "+new FileInfo(path).Length);
                var before=File.ReadAllBytes(path);
                try { tool.Export(list,path,0,1,15,128,80,false,true,new CancellationToken(true)); throw new Exception("cancel"); }
                catch (OperationCanceledException) { }
                if (!System.Linq.Enumerable.SequenceEqual(before,File.ReadAllBytes(path))) throw new Exception("changed destination");
            }
        }
    }
}

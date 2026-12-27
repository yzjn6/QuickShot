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

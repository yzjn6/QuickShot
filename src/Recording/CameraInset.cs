using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;

namespace QuickShot
{
    internal sealed class CameraInset
    {
        internal readonly string Name;
        readonly string device;
        internal int Corner;
        internal int Percent=25;

        internal CameraInset(string name,string identifier)
        {
            Name=name;
            device=identifier;
        }

        internal static List<CameraInset> Parse(string listing)
        {
            var devices=new List<CameraInset>();
            string name=null;
            using (var lines=new StringReader(listing))
            {
                string line;
                while ((line=lines.ReadLine())!=null)
                {
                    int first=line.IndexOf('"'),last=line.LastIndexOf('"');
                    if (first<0 || last<=first+1) continue;
                    string value=line.Substring(first+1,last-first-1);
                    if (value.Contains("\"")) continue;
                    if (line.EndsWith("(video)",StringComparison.Ordinal))
                        name=value;
                    else if (line.EndsWith("(audio)",StringComparison.Ordinal)) name=null;
                    else if (name!=null && line.Contains("Alternative name") && value.StartsWith("@device_",StringComparison.Ordinal))
                    {
                        devices.Add(new CameraInset(name,value));
                        name=null;
                    }
                }
            }
            return devices;
        }

        internal static List<CameraInset> List(MediaTool tool,CancellationToken token)
        {
            using (var timeout=CancellationTokenSource.CreateLinkedTokenSource(token))
            using (var process=tool.Start("-nostdin -loglevel info -list_devices true -f dshow -i dummy",false))
            using (timeout.Token.Register(delegate { MediaTool.Kill(process); }))
            using (var reader=new StreamReader(process.StandardError.BaseStream,Encoding.UTF8))
            {
                timeout.CancelAfter(6000);
                string listing=reader.ReadToEnd();
                process.WaitForExit();
                token.ThrowIfCancellationRequested();
                if (timeout.IsCancellationRequested) throw new TimeoutException("获取摄像头列表超时");
                return Parse(listing);
            }
        }

        internal string Arguments(Rectangle area)
        {
            if (Percent<15 || Percent>45 || Corner<0 || Corner>3 ||
                string.IsNullOrWhiteSpace(device)) throw new InvalidDataException("画中画设置无效");
            int width=Math.Max(4,area.Width*Percent/200*2);
            int height=Math.Max(4,area.Height*Percent/200*2);
            int margin=Math.Min(12,Math.Min(area.Width,area.Height)/10);
            string x=(Corner%2==0 ? "W-w-" : "")+margin;
            string y=(Corner<2 ? "H-h-" : "")+margin;
#if RECORD_FIXTURE
            string input=" -re -f lavfi -i color=c=0x27e4c3:size=160x90:rate=30";
#else
            string input=" -thread_queue_size 32 -f dshow -i "+MediaTool.Quote("video="+device);
#endif
            return input+" -filter_complex "+MediaTool.Quote(
                "[1:v]setpts=PTS-STARTPTS,scale="+width+":"+height+
                ":force_original_aspect_ratio=decrease:force_divisible_by=2,setsar=1[cam];"+
                "[0:v]setpts=PTS-STARTPTS[screen];[screen][cam]overlay=x="+x+":y="+y+
                ":shortest=1:format=yuv444[v]")+" -map \"[v]\"";
        }
    }
}

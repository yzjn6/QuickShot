using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed class MediaTool
    {
        internal readonly string PathName;
        internal MediaTool(string path)
        {
            if (string.IsNullOrEmpty(path) || !Path.IsPathRooted(path) || !File.Exists(path) ||
                !string.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase))
                throw new FileNotFoundException("请指定本机 FFmpeg 程序。");
            PathName=path;
        }

        internal static MediaTool Choose(Form owner,string folder)
        {
            string config=Path.Combine(folder,"ffmpeg-path.txt");
            string path=File.Exists(config) ? File.ReadAllText(config) : Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tools","ffmpeg.exe");
            if (!File.Exists(path))
            {
                using (var picker=new OpenFileDialog { Title="选择受信任的 FFmpeg 程序（录屏或 WebP 贴图需要）",Filter="FFmpeg|ffmpeg*.exe",RestoreDirectory=true })
                {
                    if (picker.ShowDialog(owner)!=DialogResult.OK) return null;
                    path=picker.FileName;
                    Directory.CreateDirectory(folder);
                    File.WriteAllText(config,path);
                }
            }
            return new MediaTool(path);
        }

        internal static string Quote(string path)
        {
            if (path.IndexOfAny(new[] { '"','\r','\n' })>=0) throw new ArgumentException("无效路径");
            return "\""+path+"\"";
        }

        internal static string Seconds(double value) { return value.ToString("0.######",CultureInfo.InvariantCulture); }

        internal Process Start(string arguments, bool stdout)
        {
            var start=new ProcessStartInfo(PathName,"-hide_banner -loglevel error -nostats "+arguments) {
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardError=true,RedirectStandardOutput=stdout
            };
            return Process.Start(start);
        }

        internal static void Kill(Process process)
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
        }

        internal void Run(string arguments,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            using (var process=Start("-nostdin "+arguments,false))
            using (token.Register(delegate { Kill(process); }))
            {
                string error=process.StandardError.ReadToEnd();
                process.WaitForExit();
                token.ThrowIfCancellationRequested();
                if (process.ExitCode!=0) throw new IOException("编码失败。"+error.Trim());
            }
        }

        internal void Export(string playlist, string destination, double start, double end, int fps,
            int colors, int quality, bool audio, bool replace, CancellationToken token)
        {
            if (!(start>=0 && end>start && end<86400) || fps<1 || fps>60 || colors<4 || colors>256 ||
                quality<1 || quality>100) throw new ArgumentOutOfRangeException();
            string ext=Path.GetExtension(destination).ToLowerInvariant();
            string options;
            switch (ext)
            {
                case ".mp4":
                    options="-vf pad=ceil(iw/2)*2:ceil(ih/2)*2 -c:v libx264 -preset veryfast -crf "+
                        (36-quality*20/100)+" -pix_fmt yuv420p -movflags +faststart "+(audio?"-c:a aac -b:a 160k":"-an");
                    break;
                case ".gif":
                    options="-an -vf \"fps="+fps+",split[a][b];[a]palettegen=stats_mode=single:max_colors="+colors+
                        "[p];[b][p]paletteuse=new=1:dither=bayer\" -loop 0";
                    break;
                case ".webp":
                    options="-an -vf fps="+fps+" -c:v libwebp_anim -quality "+quality+" -loop 0";
                    break;
                default: throw new NotSupportedException("仅支持 MP4、GIF 和 WebP。");
            }
            string temp=Path.Combine(Path.GetDirectoryName(destination),".qs-"+Guid.NewGuid().ToString("N")+ext);
            try
            {
                Run("-n -f concat -safe 1 -i "+Quote(playlist)+" -ss "+Seconds(start)+" -t "+Seconds(end-start)+
                    " "+options+" "+Quote(temp),token);
                token.ThrowIfCancellationRequested();
                if (new FileInfo(temp).Length<64) throw new IOException("没有生成有效录制内容。");
                if (replace) File.Replace(temp,destination,null);
                else File.Move(temp,destination);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal static string Playlist(string directory, IList<string> parts)
        {
            var lines=new List<string>();
            foreach (var part in parts)
            {
                if (!string.Equals(Path.GetFullPath(Path.GetDirectoryName(part)),Path.GetFullPath(directory),StringComparison.OrdinalIgnoreCase) ||
                    !System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(part),@"^part[0-9]+\.mkv$"))
                    throw new InvalidDataException("无效录制片段。");
                lines.Add("file "+Path.GetFileName(part));
            }
            string path=Path.Combine(directory,"session.ffconcat");
            File.WriteAllLines(path,lines,new UTF8Encoding(false));
            return path;
        }
    }
}

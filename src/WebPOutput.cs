using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace QuickShot
{
    internal static class WebPOutput
    {
        internal static MediaTool Configured(string folder)
        {
            string config=Path.Combine(folder,"ffmpeg-path.txt");
            string path=File.Exists(config)?File.ReadAllText(config):Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tools","ffmpeg.exe");
            if(!File.Exists(path))throw new FileNotFoundException("WebP 需要本机 FFmpeg，请先通过保存为选择工具，或改用 PNG。");
            return new MediaTool(path);
        }

        internal static void Write(Bitmap image,Stream destination,MediaTool tool,int quality)
        {
            if(image.Width>16383 || image.Height>16383)throw new InvalidDataException("WebP 单边不能超过 16383 像素，请选择 PNG。");
            string args="-nostdin -f image2pipe -vcodec png -i pipe:0 -frames:v 1 -c:v libwebp -quality "+
                quality+" -lossless "+(quality==100?"1":"0")+" -f webp pipe:1";
            using(var process=tool.Start(args,true))
            using(var timeout=new CancellationTokenSource(30000))
            using(timeout.Token.Register(delegate { MediaTool.Kill(process); }))
            {
                process.BeginErrorReadLine();
                var drain=Task.Run(delegate { process.StandardOutput.BaseStream.CopyTo(destination); });
                try
                {
                    using(var input=process.StandardInput.BaseStream)
                    using(var png=new MemoryStream())
                    {
                        image.Save(png,ImageFormat.Png);
                        png.WriteTo(input);
                    }
                    drain.GetAwaiter().GetResult();
                    process.WaitForExit();
                    if(process.ExitCode!=0 || destination.Position<20)throw new IOException("WebP 编码失败，未保存。");
                }
                catch
                {
                    MediaTool.Kill(process);
                    try { drain.Wait(); } catch(AggregateException) {}
                    throw;
                }
            }
        }
    }
}

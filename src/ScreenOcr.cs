using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;

namespace QuickShot
{
    internal static class ScreenOcr
    {
        static readonly object gate=new object();
        static Process worker;
        static readonly string python=Path.Combine(AppStorage.Base,"tools","ocr","runtime","Scripts","python.exe");
        static readonly string script=Path.Combine(AppStorage.Base,"tools","text-ocr.py");
        static readonly Timer idle=new Timer(delegate {
            lock(gate) if (DateTime.UtcNow-lastRun>TimeSpan.FromSeconds(85)) Stop();
        },null,Timeout.Infinite,Timeout.Infinite);
        static DateTime lastRun;
        internal const string Auto="自动 · 中英文";
        internal static bool Available { get { return File.Exists(python) && File.Exists(script); } }

        static void Stop()
        {
            if (worker==null) return;
            try { if (!worker.HasExited) worker.Kill(); } catch (InvalidOperationException) { }
            finally { worker.Dispose(); worker=null; }
        }

        internal static List<RecognizedLine> Read(Bitmap image,string language,CancellationToken token)
        {
            if (language!=Auto) return LocalOcr.Read(image,language,token);
            if (Available)
            {
                while (!Monitor.TryEnter(gate,60)) token.ThrowIfCancellationRequested();
                try
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        var lines=OcrTiles.Read(image,token,ReadModel);
                        if (lines.Count!=0) return lines;
                    }
                    catch (Exception ex) { Stop(); Debug.WriteLine(ex.Message); token.ThrowIfCancellationRequested(); }
                    finally { lastRun=DateTime.UtcNow; idle.Change(90000,Timeout.Infinite); }
                }
                finally { Monitor.Exit(gate); }
            }
            var tags=LocalOcr.Languages();
            if (tags.Count==0) throw new InvalidOperationException("没有可用的文字识别组件");
            return LocalOcr.Read(image,tags[0],token);
        }

        static List<RecognizedLine> ReadModel(Bitmap image,CancellationToken token)
        {
            bool cold=worker==null || worker.HasExited;
            if (cold)
            {
                Stop();
                worker=Process.Start(new ProcessStartInfo(python,"-I "+MediaTool.Quote(script)) {
                    WorkingDirectory=Path.GetDirectoryName(script),UseShellExecute=false,CreateNoWindow=true,
                    RedirectStandardInput=true,RedirectStandardOutput=true
                });
            }
            var process=worker;
            var lines=new List<RecognizedLine>();
            using (var timeout=CancellationTokenSource.CreateLinkedTokenSource(token))
            using (timeout.Token.Register(delegate { try { process.Kill(); } catch (Exception) { } }))
            using (var data=new MemoryStream())
            {
                // The first request also pays for loading the embedded interpreter and model.
                timeout.CancelAfter(cold ? 60000 : 20000);
                image.Save(data,ImageFormat.Png);
                var stream=process.StandardInput.BaseStream;
                var size=BitConverter.GetBytes((int)data.Length);
                stream.Write(size,0,size.Length);
                data.WriteTo(stream);
                stream.Flush();
                for (;;)
                {
                    string line=process.StandardOutput.ReadLine();
                    if (line==null) throw new EndOfStreamException();
                    if (line==".") break;
                    var f=line.Split(' ');
                    if (f.Length!=6 && f.Length!=7) throw new InvalidDataException();
                    var item=new RecognizedLine {
                        Confidence=f.Length==7 ? (double?)(int.Parse(f[6])/1000.0) : null,
                        Text=Encoding.UTF8.GetString(Convert.FromBase64String(f[5])),
                        Bounds=Rectangle.Intersect(new Rectangle(Point.Empty,image.Size),
                            Rectangle.FromLTRB(int.Parse(f[1]),int.Parse(f[2]),int.Parse(f[3]),int.Parse(f[4])))
                    };
                    if (f[0]=="L") lines.Add(item);
                    else if (f[0]=="W" && lines.Count>0)
                    {
                        var parent=lines[lines.Count-1];
                        if (parent.Words==null) parent.Words=new List<RecognizedLine>();
                        parent.Words.Add(item);
                    }
                }
                token.ThrowIfCancellationRequested();
            }
            foreach (var line in lines)
                if (line.Words!=null && string.Concat(line.Words.ConvertAll(w=>w.Text))!=line.Text.Replace(" ",""))
                    line.Words=null;
            return lines;
        }
    }
}

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace QuickShot
{
    internal sealed class FormulaEngine
    {
        readonly string python,worker;
        internal FormulaEngine() : this(Path.Combine(AppStorage.Base,"tools","formula"),
            Path.Combine(AppStorage.Base,"tools","formula.py")) {}

        internal FormulaEngine(string folder,string script)
        {
            python=Path.Combine(folder,"runtime","Scripts","python.exe");
            worker=script;
        }

        internal bool Available { get { return File.Exists(python) && File.Exists(worker); } }

        byte[] Run(bool recognize,byte[] bytes,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if(!Available)throw new FileNotFoundException("未安装本地公式组件，请先运行 install-formula.ps1。");
            var start=new ProcessStartInfo(python,"-I "+MediaTool.Quote(worker)+(recognize?" read":" render")) {
                WorkingDirectory=Path.GetDirectoryName(worker),UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true
            };
            using(var process=Process.Start(start))
            using(var job=new CaptureJob(process))
            using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(token))
            using(timeout.Token.Register(delegate { job.Dispose(); }))
            {
                timeout.CancelAfter(recognize?90000:20000);
                process.BeginErrorReadLine();
                var write=Task.Run(delegate {
                    using(var input=process.StandardInput.BaseStream)input.Write(bytes,0,bytes.Length);
                });
                try
                {
                    using(var buffer=new MemoryStream())
                    {
                        var output=process.StandardOutput.BaseStream;
                        var chunk=new byte[8192];
                        int n;
                        while((n=output.Read(chunk,0,chunk.Length))>0)
                        {
                            if(buffer.Length+n>(recognize?32768:16000000))throw new InvalidDataException("公式输出过大。");
                            buffer.Write(chunk,0,n);
                        }
                        write.GetAwaiter().GetResult();
                        process.WaitForExit();
                        token.ThrowIfCancellationRequested();
                        if(timeout.IsCancellationRequested)throw new TimeoutException("公式处理超时，请重试。");
                        if(process.ExitCode!=0 || buffer.Length==0)throw new InvalidDataException(recognize?
                            "识别失败，请检查模型并仅框选清晰的单条公式。":"无法预览，请检查语法或改用支持的数学命令。");
                        return buffer.ToArray();
                    }
                }
                catch
                {
                    job.Dispose();
                    try { write.Wait(); } catch(AggregateException) {}
                    token.ThrowIfCancellationRequested();
                    if(timeout.IsCancellationRequested)throw new TimeoutException("公式处理超时，请重试。");
                    throw;
                }
            }
        }

        internal string Read(Bitmap source,CancellationToken token)
        {
            if((long)source.Width*source.Height>16000000)throw new InvalidDataException("请缩小公式选区。");
            using(var data=new MemoryStream())
            {
                source.Save(data,ImageFormat.Png);
                if(data.Length>32000000)throw new InvalidDataException("公式图片过大。");
                return Encoding.UTF8.GetString(Run(true,data.ToArray(),token));
            }
        }

        internal Bitmap Render(string text,CancellationToken token)
        {
            if(string.IsNullOrWhiteSpace(text) || text.Length>2048)throw new ArgumentException("请输入 1 至 2048 个字符的公式。");
            using(var data=new MemoryStream(Run(false,Encoding.UTF8.GetBytes(text),token)))
            using(var image=new Bitmap(data))return new Bitmap(image);
        }
    }
}

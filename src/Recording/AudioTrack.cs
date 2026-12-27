using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace QuickShot
{
    internal static class AudioDependencies
    {
        internal static void Initialize()
        {
            var modules=new Dictionary<string,Assembly>();
            AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender,ResolveEventArgs args) {
                var name=new AssemblyName(args.Name).Name;
                if (name!="NAudio.Core" && name!="NAudio.Wasapi") return null;
                lock (modules)
                {
                    Assembly module;
                    if (modules.TryGetValue(name,out module)) return module;
                    using (var stream=typeof(AudioDependencies).Assembly.GetManifestResourceStream("QuickShot."+name+".dll"))
                    using (var data=new MemoryStream())
                    {
                        stream.CopyTo(data);
                        module=Assembly.Load(data.ToArray());
                        modules.Add(name,module);
                        return module;
                    }
                }
            };
        }
    }

    internal sealed class AudioTrack : IDisposable
    {
        readonly WasapiCapture capture;
        readonly WaveFileWriter writer;
        readonly ManualResetEventSlim stopped=new ManualResetEventSlim(false);
        readonly Stopwatch clock=new Stopwatch();
        readonly object gate=new object();
        readonly byte[] silence=new byte[16384];
        volatile bool stopping;
        internal volatile Exception Failure;
        internal readonly string PathName;

        internal AudioTrack(bool loopback,string file)
        {
            PathName=file;
            capture=loopback ? new WasapiLoopbackCapture() : new WasapiCapture();
            try
            {
                writer=new WaveFileWriter(file,capture.WaveFormat);
                capture.DataAvailable+=Write;
                capture.RecordingStopped+=delegate(object sender,StoppedEventArgs e) {
                    if (e.Exception!=null || !stopping) Failure=e.Exception ?? new IOException("音频设备已断开");
                    stopped.Set();
                };
                clock.Start();
                capture.StartRecording();
            }
            catch { if (writer!=null) writer.Dispose(); capture.Dispose(); throw; }
        }

        void Write(object sender,WaveInEventArgs data)
        {
            lock (gate)
            {
                if (stopping || Failure!=null) return;
                try
                {
                    var format=writer.WaveFormat;
                    long expected=(long)(clock.Elapsed.TotalSeconds*format.SampleRate)*format.BlockAlign;
                    long gap=expected-writer.Length-data.BytesRecorded;
                    // Loopback emits no packets during silent intervals.
                    if (gap>format.AverageBytesPerSecond/8)
                        while (gap>0)
                        {
                            int count=(int)Math.Min(gap,silence.Length);
                            writer.Write(silence,0,count);
                            gap-=count;
                        }
                    writer.Write(data.Buffer,0,data.BytesRecorded);
                }
                catch (Exception ex) { Failure=ex; }
            }
        }

        public void Dispose()
        {
            if (stopping) return;
            stopping=true;
            try
            {
                capture.StopRecording();
                if (!stopped.Wait(3000)) Failure=new TimeoutException("音频设备未及时停止");
            }
            finally
            {
                capture.Dispose();
                lock (gate)
                {
                    if (writer.Length==0) writer.Write(silence,0,writer.WaveFormat.BlockAlign);
                    writer.Dispose();
                }
                if (stopped.IsSet) stopped.Dispose();
            }
        }
    }

    internal static class AudioMux
    {
        internal static void Mix(MediaTool tool,string movie,IList<string> tracks,double seconds)
        {
            if (tracks.Count==0) return;
            string output=movie+".mix.mkv";
            string inputs="-i "+MediaTool.Quote(movie);
            string labels="";
            for (int i=0;i<tracks.Count;i++)
            {
                inputs+=" -i "+MediaTool.Quote(tracks[i]);
                labels+="["+(i+1)+":a]";
            }
            string filter=labels+(tracks.Count==1?"":"amix=inputs="+tracks.Count+":duration=longest,")+
                "aresample=48000:async=1:first_pts=0,apad[a]";
            try
            {
                tool.Run("-n "+inputs+" -filter_complex \""+filter+"\" -map 0:v -map \"[a]\" -c:v copy -c:a pcm_s16le -ac 2 -t "+
                    MediaTool.Seconds(seconds)+" "+MediaTool.Quote(output),CancellationToken.None);
                File.Replace(output,movie,null);
            }
            finally { if (File.Exists(output)) File.Delete(output); }
        }
    }
}

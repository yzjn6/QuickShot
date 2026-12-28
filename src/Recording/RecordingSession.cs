using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace QuickShot
{
    // An unexpected host exit must not leave a capture process running.
    internal sealed class CaptureJob : SafeHandleZeroOrMinusOneIsInvalid
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Limits
        {
            internal long ProcessTime,JobTime;
            internal uint Flags;
            internal UIntPtr MinWorking,MaxWorking;
            internal uint Active;
            internal UIntPtr Affinity;
            internal uint Priority,Scheduling;
            internal ulong ReadOps,WriteOps,OtherOps,ReadBytes,WriteBytes,OtherBytes;
            internal UIntPtr ProcessMemory,JobMemory,PeakProcess,PeakJob;
        }

        [DllImport("kernel32",SetLastError=true)] static extern IntPtr CreateJobObject(IntPtr security,string name);
        [DllImport("kernel32",SetLastError=true)] static extern bool SetInformationJobObject(IntPtr job,int type,ref Limits limits,int length);
        [DllImport("kernel32",SetLastError=true)] static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
        [DllImport("kernel32")] static extern bool CloseHandle(IntPtr value);
        internal CaptureJob(Process process) : base(true)
        {
            SetHandle(CreateJobObject(IntPtr.Zero,null));
            var limits=new Limits { Flags=0x2000 };
            if (IsInvalid || !SetInformationJobObject(handle,9,ref limits,Marshal.SizeOf(typeof(Limits))) ||
                !AssignProcessToJobObject(handle,process.Handle)) throw new Win32Exception();
        }
        protected override bool ReleaseHandle() { return CloseHandle(handle); }
    }

    internal sealed partial class RecordingSession : IDisposable
    {
        readonly List<string> parts=new List<string>();
        readonly MediaTool tool;
        readonly Rectangle area;
        readonly int rate;
        readonly bool pointer, mic, system;
        readonly CameraInset camera;
        readonly List<AudioTrack> tracks=new List<AudioTrack>();
        internal bool HasAudio { get { return mic || system; } }
        readonly string folder;
        Process process;
        CaptureJob job;
        Task<string> errors;
        int frames,number;
        string pending;
        long completed;
        internal string Folder { get { return folder; } }
        internal bool Running { get { return process!=null; } }
        internal bool Failed { get { return process!=null && (process.HasExited || tracks.Exists(t=>t.Failure!=null)); } }
        internal double Duration { get { return (completed+Volatile.Read(ref frames))/(double)rate; } }
        internal string Playlist { get; private set; }
        internal bool LowSpace { get { return new DriveInfo(Path.GetPathRoot(folder)).AvailableFreeSpace<128L*1024*1024; } }

        internal RecordingSession(MediaTool tool, Rectangle area, int rate, bool pointer,string root,bool microphone=false,bool loopback=false,CameraInset camera=null)
        {
            if ((rate!=15 && rate!=30 && rate!=60) || area.Width<16 || area.Height<16 || (long)area.Width*area.Height>9000000)
                throw new ArgumentException("请选择至少 16 × 16、不超过 900 万像素的区域及 15/30/60 fps。");
            this.tool=tool;
            mic=microphone;
            system=loopback;
            this.area=area;
            this.rate=rate;
            this.pointer=pointer;
            this.camera=camera;
            folder=Path.Combine(root,"recordings",Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
        }

        internal void Start()
        {
            if (Running) throw new InvalidOperationException();
            if (LowSpace) throw new IOException("临时目录剩余空间不足 128 MB。");
            pending=Path.Combine(folder,"part"+(++number).ToString("D5")+".mkv");
            string input="-f gdigrab -framerate "+rate+" -draw_mouse "+(pointer?1:0)+
                " -offset_x "+area.X+" -offset_y "+area.Y+" -video_size "+area.Width+"x"+area.Height+" -i desktop";
#if RECORD_FIXTURE
            input="-re -readrate_initial_burst 0.001 -f lavfi -i testsrc2=size="+area.Width+"x"+area.Height+":rate="+rate;
#endif
            if (camera!=null) input+=camera.Arguments(area);
            string options="-n -stats_period 0.2 -progress pipe:1 "+input+
                " -an -c:v libx264 -preset ultrafast -tune zerolatency -crf 16 -pix_fmt yuv444p -g "+rate+
                " -r "+rate+" -fps_mode cfr -cluster_time_limit 1000 "+MediaTool.Quote(pending);
            try
            {
                if (system) tracks.Add(new AudioTrack(true,pending+".system.wav"));
                if (mic) tracks.Add(new AudioTrack(false,pending+".mic.wav"));
                process=tool.Start(options,true);
                job=new CaptureJob(process);
                errors=process.StandardError.ReadToEndAsync();
                process.OutputDataReceived+=delegate(object sender,DataReceivedEventArgs e) {
                    int count;
                    if (e.Data!=null && e.Data.StartsWith("frame=",StringComparison.Ordinal) && int.TryParse(e.Data.Substring(6),out count))
                        Volatile.Write(ref frames,count);
                };
                process.BeginOutputReadLine();
            }
            catch
            {
                if (process!=null) MediaTool.Kill(process);
                foreach (var track in tracks) { track.Dispose(); File.Delete(track.PathName); }
                tracks.Clear();
                Release();
                throw;
            }
        }

        internal void Pause()
        {
            if (process==null) return;
            try
            {
                if (!process.HasExited)
                {
                    try { process.StandardInput.WriteLine("q"); process.StandardInput.Flush(); }
                    catch (IOException) { }
                }
                Exception audioError=null;
                foreach (var track in tracks)
                {
                    try { track.Dispose(); if (track.Failure!=null) audioError=track.Failure; }
                    catch (Exception ex) { audioError=ex; }
                }
                if (!process.WaitForExit(8000))
                {
                    MediaTool.Kill(process);
                    throw new TimeoutException("录制停止超时，已终止采集。");
                }
                process.WaitForExit();
                if (process.ExitCode!=0 || frames<=0 || !File.Exists(pending))
                    throw new IOException("录制未正常完成。"+errors.Result.Trim());
                if (HasAudio)
                {
                    var paths=tracks.ConvertAll(t=>t.PathName);
                    AudioMux.Mix(tool,pending,paths,frames/(double)rate);
                    foreach (var path in paths) File.Delete(path);
                }
                parts.Add(pending);
                completed+=frames;
                Playlist=MediaTool.Playlist(folder,parts);
                RecordingDraft.Save(folder,parts,completed/(double)rate,HasAudio);
                if (audioError!=null) throw new IOException("音频采集已中断，已保留可用部分。"+audioError.Message);
            }
            finally
            {
                foreach (var track in tracks) try { track.Dispose(); } catch { }
                tracks.Clear();
                Release();
            }
        }

        void Release()
        {
            if (job!=null) { job.Dispose(); job=null; }
            if (process!=null) { process.Dispose(); process=null; }
            Volatile.Write(ref frames,0);
        }

        internal void Discard()
        {
            if (Running) throw new InvalidOperationException();
            foreach (string file in parts) File.Delete(file);
            if (pending!=null && File.Exists(pending) && new FileInfo(pending).Length==0) File.Delete(pending);
            if (Playlist!=null) File.Delete(Playlist);
            File.Delete(Path.Combine(folder,"draft.json"));
            if (Directory.GetFileSystemEntries(folder).Length==0) Directory.Delete(folder);
        }

        public void Dispose()
        {
            if (Running)
            {
                try { Pause(); }
                catch { Release(); }
            }
        }
    }
}

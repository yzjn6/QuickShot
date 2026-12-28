using System;
using System.Threading;
using System.IO;

namespace QuickShot
{
    static class MediaTest
    {
        static void Preview(MediaTool tool,string list,string folder)
        {
            File.WriteAllText(Path.Combine(folder,"quick-directory.txt"),folder);
            using (var window=new RecordingPreview(tool,list,2,folder))
            using (var timer=new System.Windows.Forms.Timer { Interval=150 })
            {
                var history=window.History=new HistoryStore(folder);
                var view=(System.Windows.Forms.PictureBox)window.Controls[0];
                var timeline=(System.Windows.Forms.TrackBar)window.Controls[1];
                var actions=window.Controls[3];
                Action<string> click=label=>{
                    foreach (System.Windows.Forms.Control button in actions.Controls)
                        if (button is System.Windows.Forms.Button && button.Text==label)
                        { ((System.Windows.Forms.Button)button).PerformClick(); return; }
                };
                int step=0,ticks=0;
                timer.Tick+=delegate {
                    if (++ticks>100)
                    {
                        Console.Error.WriteLine("preview timeout: "+window.Controls[2].Text);
                        Environment.Exit(1);
                    }
                    if (step==0 && view.Image!=null)
                    {
                        click("播放");
                        step++;
                    }
                    else if (step==1 && timeline.Value>=250)
                    {
                        click("暂停");
                        click("设为起点");
                        timeline.Value=1500;
                        click("设为终点");
                        click("快速保存");
                        step++;
                    }
                    else if (step==2 && window.Saved && history.Entries().Count==1) { timer.Stop(); window.Close(); }
                };
                timer.Start();
                window.ShowDialog();
                if (!window.Saved || Directory.GetFiles(folder,"QuickShot_*.mp4").Length!=1) throw new Exception("preview");
                var entry=history.Entries()[0];
                if (!entry.IsRecording || !File.Exists(entry.ExportPath) || entry.Width>640 || entry.Height>360) throw new Exception("history");
                history.Delete(new[]{entry.Id});
                if (!File.Exists(entry.ExportPath)) throw new Exception("deleted video");
                Console.WriteLine("recording history cover and independent deletion ok");
                Console.WriteLine("live preview, play, pause, trim, quick export ok");
            }
        }

        [STAThread]
        static void Main(string[] args)
        {
            AudioDependencies.Initialize();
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
                var saved=RecordingDraft.Find(folder);
                if (saved.Count!=1 || saved[0].Names.Count!=2 || saved[0].Seconds!=session.Duration) throw new Exception("recovery");
                File.Delete(session.Playlist);
                if (!File.Exists(saved[0].Playlist())) throw new Exception("rebuild");
                session.Discard();
                if (RecordingDraft.Find(folder).Count!=0) throw new Exception("discard");
                if (Directory.Exists(session.Folder)) throw new Exception("cleanup");
            }
            using (var fast=new RecordingSession(tool,new System.Drawing.Rectangle(0,0,640,360),60,false,folder))
            {
                fast.Start();
                Thread.Sleep(1200);
                fast.Pause();
                tool.Export(fast.Playlist,Path.Combine(folder,"fast.mp4"),0,fast.Duration,60,256,80,false,false,token);
                fast.Discard();
            }
            var cams=CameraInset.Parse("[dshow] \"测试摄像头\" (video)\n[dshow] Alternative name \"@device_pnp_test\"\n"+
                "[dshow] \"test mic\" (audio)\n[dshow] Alternative name \"@device_audio\"");
            if (cams.Count!=1 || cams[0].Name!="测试摄像头") throw new Exception("camera list");
            foreach(int corner in new[]{0,3})
            {
                cams[0].Corner=corner;
                using(var session=new RecordingSession(tool,new System.Drawing.Rectangle(20,20,640,360),30,false,folder,false,false,cams[0]))
                {
                    for(int n=0;n<2;n++)
                    {
                        session.Start();
                        Thread.Sleep(900);
                        session.Pause();
                        if(session.Running || session.HasAudio || session.Duration<=0) throw new Exception("camera pause");
                    }
                    tool.Export(session.Playlist,Path.Combine(folder,"inset"+corner+".mp4"),0,session.Duration,30,128,90,false,false,token);
                    session.Discard();
                }
            }
            Console.WriteLine("camera fixture, separate audio, pause, resume and cleanup ok");
            var parts=new string[2];
            for (int i=0; i<2; i++)
            {
                parts[i]=Path.Combine(folder,"part"+i+".mkv");
                tool.Run("-f lavfi -i testsrc2=size=640x360:rate=30 -t 1 -c:v libx264 -preset ultrafast "+MediaTool.Quote(parts[i]),token);
            }
            string list=MediaTool.Playlist(folder,parts);
            string dir=Path.Combine(folder,"recordings",Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var tail=Path.Combine(dir,"part2.mkv");
            File.Copy(parts[1],tail);
            using (var stream=File.OpenWrite(tail)) stream.SetLength(stream.Length*9/10);
            var orphan=RecordingDraft.Find(folder).Find(d=>d.Interrupted);
            if (orphan==null || orphan.Probe(tool)<.5) throw new Exception("missing interrupted recording");
            File.Copy(parts[0],Path.Combine(dir,"part1.mkv"));
            RecordingDraft.Save(dir,new System.Collections.Generic.List<string>{"part1.mkv"},1,false);
            var drafts=RecordingDraft.Find(folder);
            if (drafts.Count!=2) throw new Exception("mixed recovery");
            var good=drafts.Find(d=>!d.Interrupted).Playlist();
            var recovered=orphan.Playlist();
            tool.Export(recovered,Path.Combine(folder,"rescued.mp4"),0,orphan.Probe(tool),30,128,80,false,false,token);
            File.Delete(recovered);
            orphan.Remove();
            if (!File.ReadAllText(good).Contains("part1.mkv") || RecordingDraft.Find(folder).Count!=1)
                throw new Exception("draft damaged");
            drafts.Find(d=>!d.Interrupted).Remove();
            Preview(tool,list,folder);
            string noise=Path.Combine(folder,"one.wav"), silence=Path.Combine(folder,"two.wav");
            tool.Run("-f lavfi -i anoisesrc=duration=0.5:amplitude=0.1 -ar 44100 "+MediaTool.Quote(noise),token);
            tool.Run("-f lavfi -i anullsrc=r=48000:cl=stereo -t 1 "+MediaTool.Quote(silence),token);
            foreach (var part in parts) AudioMux.Mix(tool,part,new[] {noise,silence},1);
            tool.Export(list,Path.Combine(folder,"audio.mp4"),0,2,30,128,80,true,false,token);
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

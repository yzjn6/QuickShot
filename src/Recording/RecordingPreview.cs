using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed class RecordingPreview : Form
    {
        readonly MediaTool tool;
        readonly string playlist, settingsFolder;
        readonly double duration;
        readonly bool hasAudio;
        readonly PictureBox preview=new PictureBox { Dock=DockStyle.Fill,BackColor=Color.Black,SizeMode=PictureBoxSizeMode.Zoom };
        readonly TrackBar timeline=new TrackBar { Dock=DockStyle.Bottom,Minimum=0,TickStyle=TickStyle.None,Height=36 };
        readonly FlowLayoutPanel actions=new FlowLayoutPanel { Dock=DockStyle.Bottom,AutoSize=true,Padding=new Padding(6) };
        readonly Label status=new Label { Dock=DockStyle.Bottom,Height=32,TextAlign=ContentAlignment.MiddleLeft };
        readonly ComboBox format=new ComboBox { Width=76,DropDownStyle=ComboBoxStyle.DropDownList };
        readonly NumericUpDown rate=new NumericUpDown { Width=48,Minimum=1,Maximum=30,Value=15 };
        readonly NumericUpDown colors=new NumericUpDown { Width=60,Minimum=4,Maximum=256,Value=128 };
        readonly NumericUpDown quality=new NumericUpDown { Width=48,Minimum=1,Maximum=100,Value=80 };
        readonly Button play, cancel;
        CancellationTokenSource playback, export;
        double from,to;
        bool closing;
        internal HistoryStore History;
        internal bool Saved { get; private set; }
        internal bool Discarded { get; private set; }

        internal RecordingPreview(MediaTool tool, string list, double seconds,string settingsFolder,bool audio=false)
        {
            this.tool=tool;
            hasAudio=audio;
            playlist=list;
            this.settingsFolder=settingsFolder;
            duration=to=seconds;
            StartPosition=FormStartPosition.CenterScreen;
            Text="QuickShot · 录制预览";
            Size=new Size(960,640);
            MinimumSize=new Size(640,430);
            timeline.Maximum=Math.Max(1,(int)Math.Round(seconds*1000));
            timeline.Scroll+=delegate { Seek(false); };
            Controls.Add(preview);
            Controls.Add(timeline);
            Controls.Add(status);
            Controls.Add(actions);
            play=Add("播放",delegate {
                if (playback!=null) { playback.Cancel(); return; }
                if (Position<from || Position>=to-0.01) Position=from;
                Seek(true);
            });
            Add("设为起点",delegate { if (Position<to-0.03) from=Position; Describe(); });
            Add("设为终点",delegate { if (Position>from+0.03) to=Position; Describe(); });
            Add("重置",delegate { from=0; to=duration; Describe(); });
            format.Items.AddRange(new object[]{"MP4","GIF","WebP"});
            format.SelectedIndexChanged+=delegate {
                colors.Enabled=format.SelectedIndex==1;
                rate.Enabled=format.SelectedIndex!=0;
                quality.Enabled=format.SelectedIndex!=1;
                Describe();
            };
            actions.Controls.Add(format);
            Field("帧率",rate); Field("颜色",colors); Field("质量",quality);
            format.SelectedIndex=0;
            Add("保存为…",delegate { Save(false); });
            Add("快速保存",delegate { Save(true); });
            cancel=Add("取消导出",delegate { if (export!=null) export.Cancel(); });
            cancel.Visible=false;
            Add("丢弃",delegate {
                if (MessageBox.Show(this,"删除本次录制的临时片段？已导出的文件会保留。",Text,
                    MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes)
                { Discarded=true; Close(); }
            });
            Shown+=delegate { Seek(false); };
            FormClosing+=delegate(object sender,FormClosingEventArgs e) {
                if (export!=null) { e.Cancel=true; export.Cancel(); return; }
                if (playback!=null) { closing=true; e.Cancel=true; playback.Cancel(); return; }
                if (!Saved && !Discarded)
                    e.Cancel=MessageBox.Show(this,"保留分段文件并关闭预览？\n"+Path.GetDirectoryName(playlist),
                        Text,MessageBoxButtons.YesNo)!=DialogResult.Yes;
            };
        }

        double Position
        {
            get { return timeline.Value/1000.0; }
            set { timeline.Value=Math.Max(0,Math.Min(timeline.Maximum,(int)Math.Round(value*1000))); }
        }

        void Describe()
        {
            status.Text=string.Format("  {0:0.00} / {1:0.00} 秒     导出区间 {2:0.00} – {3:0.00} 秒     {4}",
                Position,duration,from,to,format.SelectedIndex==0?(hasAudio?"MP4 含声音 · 预览静音":"MP4 奇数尺寸补齐到偶数"):"动图不含音频");
        }

        void Field(string text,Control field)
        {
            actions.Controls.Add(new Label { Text=text,AutoSize=true,Margin=new Padding(4,8,0,0) });
            actions.Controls.Add(field);
        }

        Button Add(string text,Action action)
        {
            var button=new Button { Text=text,AutoSize=true,Width=68,Height=28 };
            button.Click+=delegate { action(); };
            actions.Controls.Add(button);
            return button;
        }

        async void Seek(bool playing)
        {
            if (closing || export!=null) return;
            if (playback!=null) playback.Cancel();
            var source=playback=new CancellationTokenSource();
            var token=source.Token;
            double start=Math.Min(Position,Math.Max(0,duration-0.08));
            play.Text=playing?"暂停":"播放";
            try
            {
                if (!playing) await Task.Delay(90,token);
                string arguments="-nostdin -f concat -safe 1 -i "+MediaTool.Quote(playlist)+" -ss "+MediaTool.Seconds(start)+
                    " -an -vf \"fps=12,scale=640:360:force_original_aspect_ratio=decrease,pad=640:360:(ow-iw)/2:(oh-ih)/2\" "+
                    (playing?"":"-frames:v 1 ")+"-f rawvideo -pix_fmt bgr24 pipe:1";
                using (var process=tool.Start(arguments,true))
                using (token.Register(delegate { MediaTool.Kill(process); }))
                {
                    var errors=process.StandardError.ReadToEndAsync();
                    try
                    {
                        byte[] bytes=new byte[640*360*3];
                        int index=0;
                        var clock=Stopwatch.StartNew();
                        do
                        {
                            int count=0;
                            while (count<bytes.Length)
                            {
                                int n=await process.StandardOutput.BaseStream.ReadAsync(bytes,count,bytes.Length-count,token);
                                if (n==0) break;
                                count+=n;
                            }
                            token.ThrowIfCancellationRequested();
                            if (count<bytes.Length)
                            {
                                if (index==0) throw new IOException("无法解码预览帧。"+await errors);
                                break;
                            }
                            double time=start+index/12.0;
                            if (playing && time>=to) { Position=to; break; }
                            if (index==0) clock.Restart();
                            int wait=(int)(index*1000.0/12-clock.ElapsedMilliseconds);
                            if (wait>0) await Task.Delay(wait,token);
                            var frame=new Bitmap(640,360,PixelFormat.Format24bppRgb);
                            var data=frame.LockBits(new Rectangle(0,0,640,360),ImageLockMode.WriteOnly,frame.PixelFormat);
                            try { Marshal.Copy(bytes,0,data.Scan0,bytes.Length); }
                            finally { frame.UnlockBits(data); }
                            var old=preview.Image;
                            preview.Image=frame;
                            if (old!=null) old.Dispose();
                            if (playing) Position=time;
                            Describe();
                            index++;
                        } while (playing);
                    }
                    finally { MediaTool.Kill(process); }
                }
            }
            catch (Exception ex) { if (!token.IsCancellationRequested) status.Text=ex.Message; }
            finally
            {
                if (playback==source)
                {
                    playback=null;
                    play.Text="播放";
                    if (closing) { closing=false; Close(); }
                }
                source.Dispose();
            }
        }

        internal static string QuickPath(string settingsFolder,string ext,DateTime now)
        {
            string directory=ImageFiles.QuickDirectory(settingsFolder);
            if (!Path.IsPathRooted(directory)) throw new IOException("请选择完整的快速保存路径。");
            Directory.CreateDirectory(directory);
            string stem="QuickShot_"+now.ToString("yyyyMMdd_HHmmss");
            for (int index=0;index<10000;index++)
            {
                string path=Path.Combine(directory,stem+(index==0?"":"_"+index)+ext);
                if (!File.Exists(path) && !Directory.Exists(path)) return path;
            }
            throw new IOException("重名文件过多，请更换快速保存目录。");
        }

        internal static async Task RecordExport(HistoryStore history,MediaTool tool,string path,double seconds)
        {
            if (history==null || !history.CanRecord) return;
            var cover=await Task.Run(delegate { return Cover(tool,path); });
            using (var doc=new PinDocument(cover,new Rectangle(Point.Empty,cover.Size),null,null))
                history.Record(doc,"录屏 · "+Path.GetExtension(path).TrimStart('.').ToUpperInvariant()+" · "+seconds.ToString("0.0")+" 秒",path);
        }

        static Bitmap Cover(MediaTool tool,string path)
        {
            // Decode from the trimmed export. The preview cursor can be outside the selected range.
            using (var timeout=new CancellationTokenSource(8000))
            using (var process=tool.Start("-nostdin -protocol_whitelist file,pipe -i "+MediaTool.Quote(path)+
                " -an -frames:v 1 -vf scale=640:360:force_original_aspect_ratio=decrease -f image2pipe -c:v png pipe:1",true))
            using (timeout.Token.Register(delegate { MediaTool.Kill(process); }))
            using (var buffer=new MemoryStream())
            {
                var errors=process.StandardError.ReadToEndAsync();
                process.StandardOutput.BaseStream.CopyTo(buffer);
                process.WaitForExit();
                errors.GetAwaiter().GetResult();
                if (process.ExitCode!=0 || buffer.Length==0) throw new IOException("无法生成封面");
                buffer.Position=0;
                using (var frame=new Bitmap(buffer)) return new Bitmap(frame);
            }
        }

        async void Save(bool quick)
        {
            if (export!=null) return;
            if (playback!=null) playback.Cancel();
            string ext="."+format.Text.ToLowerInvariant();
            string name="QuickShot_"+DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string path;
            bool replace=false;
            try
            {
                if (quick)
                {
                    path=QuickPath(settingsFolder,ext,DateTime.Now);
                }
                else
                {
                    using (var dialog=new SaveFileDialog { FileName=name,Filter=format.Text+"|*"+ext,RestoreDirectory=true })
                    {
                        if (dialog.ShowDialog(this)!=DialogResult.OK) return;
                        path=dialog.FileName;
                        if (!string.Equals(Path.GetExtension(path),ext,StringComparison.OrdinalIgnoreCase)) throw new IOException("扩展名应为 "+ext);
                        replace=File.Exists(path);
                    }
                }
                int fps=(int)rate.Value, palette=(int)colors.Value, q=(int)quality.Value;
                export=new CancellationTokenSource();
                status.Text="正在导出…";
                foreach (Control control in actions.Controls) control.Enabled=control==cancel;
                cancel.Visible=true;
                timeline.Enabled=false;
                await Task.Run(delegate { tool.Export(playlist,path,from,to,fps,palette,q,hasAudio,replace,export.Token); });
                Saved=true;
                status.Text="已保存到 "+path;
                if (History!=null && History.CanRecord)
                {
                    cancel.Visible=false;
                    try
                    {
                        await RecordExport(History,tool,path,to-from);
                    }
                    catch (Exception) { status.Text="文件已保存，未能写入历史记录  "+path; }
                }
            }
            catch (OperationCanceledException) { status.Text="已取消导出，录制仍可用"; }
            catch (Exception ex) { status.Text=ex.Message; }
            finally
            {
                if (export!=null)
                {
                    export.Dispose();
                    export=null;
                    foreach (Control control in actions.Controls) control.Enabled=true;
                    cancel.Visible=false;
                    timeline.Enabled=true;
                    colors.Enabled=format.SelectedIndex==1;
                    rate.Enabled=format.SelectedIndex!=0;
                    quality.Enabled=format.SelectedIndex!=1;
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && preview.Image!=null) { preview.Image.Dispose(); preview.Image=null; }
            base.Dispose(disposing);
        }
    }
}

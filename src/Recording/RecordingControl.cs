using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace QuickShot
{
    internal sealed partial class CaptureForm
    {
        RecordingControl recorder;
        internal bool Recording { get { return recorder!=null; } }

        void BeginRecording()
        {
            if (recorder!=null || GestureBusy || !_selected || _returnPng || applyEdit!=null) return;
            if (_sel.Width<16 || _sel.Height<16 || (long)_sel.Width*_sel.Height>9000000)
            {
                MessageBox.Show(this,"请选择至少 16 × 16 且不超过 900 万像素的区域。","录屏");
                return;
            }
            if (_shapes.Count>0 || _textBox!=null)
            {
                MessageBox.Show(this,"录制将采集原窗口，请先保存或撤销已有标注。","录屏");
                return;
            }
            try
            {
                string config=Path.Combine(_folder,"ffmpeg-path.txt");
                string path=File.Exists(config) ? File.ReadAllText(config) : Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tools","ffmpeg.exe");
                if (!File.Exists(path))
                {
                    using (var picker=new OpenFileDialog { Title="选择受信任的 FFmpeg 程序（仅录屏需要）",Filter="FFmpeg|ffmpeg*.exe",RestoreDirectory=true })
                    {
                        if (picker.ShowDialog(this)!=DialogResult.OK) return;
                        path=picker.FileName;
                        Directory.CreateDirectory(_folder);
                        File.WriteAllText(config,path);
                    }
                }
                recorder=new RecordingControl(new MediaTool(path),_sel,_folder);
                recorder.FormClosed+=delegate {
                    bool recorded=recorder.Recorded;
                    recorder=null;
                    if (IsDisposed || Disposing) return;
                    if (recorded) Quit();
                    else { Show(); Activate(); }
                };
                Hide();
                recorder.Show();
            }
            catch (Exception ex)
            {
                if (recorder!=null) { recorder.Dispose(); recorder=null; }
                Show();
                MessageBox.Show(this,ex.Message,"无法录屏");
            }
        }
    }

    internal sealed class RecordingControl : Form
    {
        readonly Rectangle area;
        readonly string folder;
        readonly MediaTool tool;
        readonly Timer timer=new Timer { Interval=200 };
        readonly Label status=new Label { Dock=DockStyle.Top,Height=26,Padding=new Padding(6,5,0,0) };
        readonly ComboBox fps=new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList,Width=80 };
        readonly CheckBox pointer=new CheckBox { Text="鼠标",Width=64,Checked=true };
        readonly CheckBox mic=new CheckBox { Text="麦克风",Width=86 };
        readonly CheckBox system=new CheckBox { Text="系统声音",Width=110 };
        readonly Button start=new Button { Text="开始",Width=72,Height=28 };
        readonly Button stop=new Button { Text="取消",Width=72,Height=28 };
        readonly Form border=new Form { ShowInTaskbar=false,TopMost=true,StartPosition=FormStartPosition.Manual,
            FormBorderStyle=FormBorderStyle.None,BackColor=Color.OrangeRed };
        readonly System.Diagnostics.Stopwatch countdown=new System.Diagnostics.Stopwatch();
        RecordingSession session;
        bool busy, done;
        internal bool Recorded { get { return session!=null && session.Duration>0; } }

        internal RecordingControl(MediaTool tool,Rectangle area,string folder)
        {
            this.tool=tool;
            this.area=area;
            this.folder=folder;
            Text="QuickShot · "+area.Width+" × "+area.Height;
            FormBorderStyle=FormBorderStyle.FixedToolWindow;
            StartPosition=FormStartPosition.Manual;
            TopMost=true;
            ShowInTaskbar=false;
            ClientSize=new Size(364,106);
            Location=ScrollWindow.FindSpace(area,Size);
            border.Bounds=Rectangle.Inflate(area,2,2);
            var ring=new Region(border.ClientRectangle);
            ring.Exclude(new Rectangle(2,2,area.Width,area.Height));
            border.Region=ring;
            var row=new FlowLayoutPanel { Dock=DockStyle.Bottom,Height=42,Padding=new Padding(4) };
            fps.Items.AddRange(new object[]{"15 fps","30 fps"});
            fps.SelectedIndex=1;
            row.Controls.AddRange(new Control[]{fps,pointer,start,stop});
            var audio=new FlowLayoutPanel { Dock=DockStyle.Bottom,Height=32,Padding=new Padding(4,0,4,0) };
            audio.Controls.AddRange(new Control[]{mic,system});
            EventHandler describe=delegate { status.Text=(mic.Checked || system.Checked) ? "仅 MP4 保留所选音频 · 预览静音" : "无声录制 · 受保护内容可能无法捕获"; };
            mic.CheckedChanged+=describe;
            system.CheckedChanged+=describe;
            Controls.Add(row);
            Controls.Add(audio);
            Controls.Add(status);
            status.Text="无声录制 · 受保护内容可能无法捕获";
            Shown+=delegate {
                border.Show();
                Activate();
                SystemEvents.SessionSwitch+=SessionChanged;
                SystemEvents.PowerModeChanged+=PowerChanged;
                SystemEvents.DisplaySettingsChanged+=LayoutChanged;
            };
            start.Click+=delegate {
                if (session==null)
                {
                    if (Bounds.IntersectsWith(area)) { status.Text="请将控制条移出选区"; return; }
                    start.Enabled=fps.Enabled=pointer.Enabled=mic.Enabled=system.Enabled=false;
                    countdown.Restart();
                    timer.Start();
                    status.Text="3 秒后开始";
                }
                else if (session.Running) FinishPart(false,null);
                else Resume();
            };
            stop.Click+=delegate { if (session==null) Close(); else FinishPart(true,null); };
            timer.Tick+=delegate {
                try
                {
                    if (busy) return;
                    if (countdown.IsRunning)
                    {
                        int left=3-(int)countdown.Elapsed.TotalSeconds;
                        if (left>0) { status.Text=left+" 秒后开始"; return; }
                        countdown.Stop();
                        session=new RecordingSession(tool,area,fps.SelectedIndex==0?15:30,pointer.Checked,folder,mic.Checked,system.Checked);
                        Resume();
                    }
                    else if (session!=null && session.Running)
                    {
                        if (session.Failed || session.LowSpace || Bounds.IntersectsWith(area))
                            FinishPart(false,session.Failed?"采集异常":session.LowSpace?"磁盘空间不足":"请移出选区");
                        else status.Text="● 录制中   "+TimeSpan.FromSeconds(session.Duration).ToString(@"hh\:mm\:ss");
                    }
                }
                catch (Exception ex) { timer.Stop(); status.Text=ex.Message; start.Enabled=true; }
            };
            FormClosing+=delegate(object sender,FormClosingEventArgs e) {
                if (done || session==null) return;
                e.Cancel=true;
                if (!busy) FinishPart(true,null);
            };
        }

        void Resume()
        {
            try
            {
                if (Bounds.IntersectsWith(area)) throw new InvalidOperationException("请将录制控制条移出选区。");
                session.Start();
                status.ForeColor=Color.Firebrick;
                status.Text="● 正在启动录制…";
                start.Text="暂停";
                stop.Text="停止";
                timer.Start();
            }
            catch (Exception ex)
            {
                timer.Stop();
                status.Text=ex.Message;
                start.Text="重试";
            }
            start.Enabled=true;
        }

        void Interrupt(string reason)
        {
            if (IsDisposed || !IsHandleCreated || done) return;
            BeginInvoke(new Action(delegate {
                if (countdown.IsRunning) { Close(); return; }
                if (!busy && session!=null && session.Running) FinishPart(false,reason);
            }));
        }
        void SessionChanged(object sender,SessionSwitchEventArgs e)
        {
            if (e.Reason==SessionSwitchReason.SessionLock || e.Reason==SessionSwitchReason.RemoteDisconnect)
                Interrupt("会话锁定或断开");
        }
        void PowerChanged(object sender,PowerModeChangedEventArgs e)
        {
            if (e.Mode==PowerModes.Suspend) Interrupt("系统休眠");
        }
        void LayoutChanged(object sender,EventArgs e) { Interrupt("屏幕布局已更改，请结束本次录制"); }

        async void FinishPart(bool final,string reason)
        {
            if (busy || done) return;
            busy=true;
            timer.Stop();
            start.Enabled=stop.Enabled=false;
            status.Text="正在写入片段…";
            try
            {
                try { await Task.Run(new Action(session.Pause)); }
                catch (Exception ex) { reason=ex.Message; }
                if (IsDisposed) return;
                status.ForeColor=SystemColors.ControlText;
                status.Text=reason ?? "已暂停";
                start.Text="继续";
                if (!final) return;
                if (reason!=null) MessageBox.Show(this,reason,"录制提示");
                border.Hide();
                if (session.Playlist!=null)
                {
                    Hide();
                    using (var preview=new RecordingPreview(tool,session.Playlist,session.Duration,folder,session.HasAudio))
                    {
                        preview.ShowDialog();
                        if (preview.Saved || preview.Discarded) session.Discard();
                    }
                }
                else session.Discard();
                done=true;
                Close();
            }
            catch (Exception ex)
            {
                Show();
                MessageBox.Show(this,ex.Message+"\n临时片段目录："+session.Folder,"录屏");
            }
            finally
            {
                busy=false;
                if (!IsDisposed) start.Enabled=stop.Enabled=true;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                SystemEvents.SessionSwitch-=SessionChanged;
                SystemEvents.PowerModeChanged-=PowerChanged;
                SystemEvents.DisplaySettingsChanged-=LayoutChanged;
                timer.Dispose();
                border.Dispose();
                if (session!=null) session.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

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
        internal Action<string> RecordingSaved;
        internal bool Recording { get { return recorder!=null; } }

        void BeginRecording(bool quick=false)
        {
            if (recorder!=null || GestureBusy || !_selected || _returnPng || applyEdit!=null) return;
            if (_sel.Width<16 || _sel.Height<16 || (long)_sel.Width*_sel.Height>9000000)
            {
                MessageBox.Show(this,"请选择至少 16 × 16 且不超过 900 万像素的区域。","录屏");
                return;
            }
            if (_textBox!=null) CommitText();
            try
            {
                var tool=MediaTool.Choose(this,_folder);
                if (tool==null) return;
                recorder=new RecordingControl(tool,_sel,_folder,quick) { History=History!=null && History.CanRecord ? History : null };
                recorder.FormClosed+=delegate {
                    bool recorded=recorder.Recorded;
                    if (recorder.SavedPath!=null && RecordingSaved!=null) RecordingSaved(recorder.SavedPath);
                    recorder=null;
                    if (IsDisposed || Disposing) return;
                    if (recorded && !HasAnnotationChanges) Quit();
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

    internal sealed partial class RecordingControl : Form
    {
        internal HistoryStore History;
        readonly Rectangle area;
        readonly string folder;
        readonly MediaTool tool;
        readonly Timer timer=new Timer { Interval=200 };
        readonly Label status=new Label { Dock=DockStyle.Top,Height=26,Padding=new Padding(6,5,0,0) };
        readonly ComboBox fps=new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList,Width=80 };
        internal readonly CheckBox Clicks=new CheckBox { Text="点击光圈",AutoSize=true };
        internal ClickPulse Pulse { get; private set; }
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
        readonly Button cameraButton=new Button { Text="画中画…",Width=86,Height=26 };
        CameraInset camera;
        System.Threading.CancellationTokenSource listing;
        readonly CheckBox direct=new CheckBox { Text="停止即存 MP4",AutoSize=true };
        System.Threading.CancellationTokenSource exporting;
        internal string SavedPath { get; private set; }
        internal bool Recorded { get { return session!=null && session.Duration>0; } }

        int FrameRate { get { return fps.SelectedIndex==2 ? 60 : fps.SelectedIndex==0 ? 15 : 30; } }

        internal RecordingControl(MediaTool tool,Rectangle area,string folder,bool quick=false)
        {
            this.tool=tool;
            this.area=area;
            this.folder=folder;
            Text="QuickShot · "+area.Width+" × "+area.Height;
            FormBorderStyle=FormBorderStyle.FixedToolWindow;
            StartPosition=FormStartPosition.Manual;
            TopMost=true;
            ShowInTaskbar=false;
            Font=new Font("Microsoft YaHei UI",9);
            BackColor=Color.White;
            ForeColor=Color.FromArgb(32,45,65);
            status.ForeColor=Color.FromArgb(70,87,112);
            foreach (var button in new[]{start,stop,cameraButton})
            {
                button.FlatStyle=FlatStyle.Flat;
                button.FlatAppearance.BorderSize=0;
                button.BackColor=button==start ? Color.FromArgb(30,99,220) : Color.FromArgb(235,241,250);
                button.ForeColor=button==start ? Color.White : ForeColor;
                button.Cursor=Cursors.Hand;
            }
            ClientSize=new Size(480,112);
            PlaceControls();
            border.Bounds=Rectangle.Inflate(area,2,2);
            var ring=new Region(border.ClientRectangle);
            ring.Exclude(new Rectangle(2,2,area.Width,area.Height));
            border.Region=ring;
            var row=new FlowLayoutPanel { Dock=DockStyle.Bottom,Height=42,Padding=new Padding(4) };
            fps.Items.AddRange(new object[]{"15 fps","30 fps","60 fps"});
            fps.SelectedIndex=1;
            row.Controls.AddRange(new Control[]{fps,pointer,start,stop,Clicks});
            Clicks.CheckedChanged+=delegate { UpdatePulse(); };
            var audio=new FlowLayoutPanel { Dock=DockStyle.Bottom,Height=32,Padding=new Padding(4,0,4,0) };
            audio.Controls.AddRange(new Control[]{mic,system,direct,cameraButton});
            cameraButton.Click+=delegate { ChooseCamera(); };
            direct.Checked=quick;
            direct.CheckedChanged+=delegate { Text=direct.Checked?"快速录制 · 停止后保存 MP4":"录屏 · 停止后预览"; };
            EventHandler describe=delegate { status.Text=(mic.Checked || system.Checked) ? "仅 MP4 保留所选音频 · 预览静音" : "无声录制 · 受保护内容可能无法捕获"; };
            mic.CheckedChanged+=describe;
            system.CheckedChanged+=describe;
            Controls.Add(row);
            Controls.Add(audio);
            Controls.Add(status);
            status.Text="无声录制 · 受保护内容可能无法捕获";
            Shown+=delegate {
                if (HideDuringCapture) PrepareTray();
                border.Show();
                Activate();
                SystemEvents.SessionSwitch+=SessionChanged;
                SystemEvents.PowerModeChanged+=PowerChanged;
                SystemEvents.DisplaySettingsChanged+=LayoutChanged;
                if (quick) BeginInvoke(new Action(delegate { if (!IsDisposed && session==null && !countdown.IsRunning) start.PerformClick(); }));
            };
            start.Click+=delegate {
                if (session==null)
                {
                    if (!HideDuringCapture && Bounds.IntersectsWith(area)) { HideDuringCapture=true; PrepareTray(); }
                    start.Enabled=fps.Enabled=pointer.Enabled=mic.Enabled=system.Enabled=cameraButton.Enabled=false;
                    Text=direct.Checked?"快速录制 · 停止后保存 MP4":"录屏 · 停止后预览";
                    countdown.Restart();
                    timer.Start();
                    status.Text="3 秒后开始   "+shortcuts;
                }
                else if (session.Running) FinishPart(false,null);
                else Resume();
            };
            stop.Click+=delegate {
                if (exporting!=null) exporting.Cancel();
                else if (session==null) Close();
                else FinishPart(true,null);
            };
            timer.Tick+=delegate {
                try
                {
                    if (busy) return;
                    if (countdown.IsRunning)
                    {
                        int left=3-(int)countdown.Elapsed.TotalSeconds;
                        if (left>0) { status.Text=left+" 秒后开始   "+shortcuts; return; }
                        countdown.Stop();
                        session=new RecordingSession(tool,area,FrameRate,pointer.Checked,folder,mic.Checked,system.Checked,camera);
                        Resume();
                    }
                    else if (session!=null && session.Running)
                    {
                        if (session.Failed || session.LowSpace || (Visible && Bounds.IntersectsWith(area)))
                            FinishPart(false,session.Failed?"采集异常":session.LowSpace?"磁盘空间不足":"请移出选区");
                        else status.Text=(camera==null?"● 录制中   ":"● 录制中 · 摄像头开启   ")+TimeSpan.FromSeconds(session.Duration).ToString(@"hh\:mm\:ss");
                    }
                }
                catch (Exception ex) { timer.Stop(); status.Text=ex.Message; start.Enabled=true; }
            };
            FormClosing+=delegate(object sender,FormClosingEventArgs e) {
                if (done || session==null) return;
                e.Cancel=true;
                if (exporting!=null) exporting.Cancel();
                else if (!busy) FinishPart(true,null);
            };
        }

        async void ChooseCamera()
        {
            if (session!=null || countdown.IsRunning || listing!=null) return;
            if (camera!=null)
            {
                camera=null;
                cameraButton.Text="画中画…";
                status.Text="摄像头已关闭";
                return;
            }
            listing=new System.Threading.CancellationTokenSource();
            var token=listing.Token;
            start.Enabled=cameraButton.Enabled=false;
            status.Text="正在查找摄像头…";
            try
            {
                var devices=await Task.Run(delegate { return CameraInset.List(tool,token); });
                if (IsDisposed || token.IsCancellationRequested) return;
                if (devices.Count==0) { status.Text="没有找到可用摄像头"; return; }
                using (var dialog=new Form { Text="录制摄像头画中画",ClientSize=new Size(410,210),
                    FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,
                    StartPosition=FormStartPosition.CenterParent,AutoScaleMode=AutoScaleMode.Dpi })
                {
                    ReaderStyle.Window(dialog);
                    var source=new ComboBox { Left=18,Top=18,Width=370,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="摄像头" };
                    foreach (var item in devices) source.Items.Add(item.Name);
                    source.SelectedIndex=0;
                    var corner=new ComboBox { Left=18,Top=65,Width=174,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="位置" };
                    corner.Items.AddRange(new object[]{"右下角","左下角","右上角","左上角"});
                    corner.SelectedIndex=0;
                    var scale=new ComboBox { Left=206,Top=65,Width=182,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="比例" };
                    scale.Items.AddRange(new object[]{"15%","25%","35%","45%"});
                    scale.SelectedIndex=1;
                    var apply=new Button { Text="本次启用",Left=270,Top=146,DialogResult=DialogResult.OK };
                    ReaderStyle.Action(apply,true);
                    dialog.Controls.AddRange(new Control[] { source,corner,scale,apply,
                        new Label { Left=18,Top=111,AutoSize=true,Text="开始录制时开启摄像头，暂停或停止后关闭。" } });
                    if (dialog.ShowDialog(this)!=DialogResult.OK) { status.Text="摄像头未启用"; return; }
                    camera=devices[source.SelectedIndex];
                    camera.Corner=corner.SelectedIndex;
                    camera.Percent=15+10*scale.SelectedIndex;
                    cameraButton.Text="关闭摄像";
                    status.Text="录制时启用摄像头 · "+camera.Name;
                }
            }
            catch (Exception ex) { if (!IsDisposed) status.Text=ex.Message; }
            finally
            {
                listing.Dispose();
                listing=null;
                if (!IsDisposed) start.Enabled=cameraButton.Enabled=true;
            }
        }

        void UpdatePulse()
        {
            if (!Clicks.Checked || session==null || !session.Running || busy)
            {
                if (Pulse!=null) Pulse.End();
                return;
            }
            if (Pulse==null) Pulse=new ClickPulse(area);
            Pulse.Begin();
        }

        [System.Runtime.InteropServices.DllImport("dwmapi.dll",EntryPoint="DwmFlush")]
        static extern int FlushDesktop();

        void Resume()
        {
            try
            {
                if (HideDuringCapture)
                {
                    Hide();
                    FlushDesktop();
                    recordingTray.Text="● 录制中 · "+shortcuts;
                }
                else if (Bounds.IntersectsWith(area)) throw new InvalidOperationException("请将录制控制条移出选区。");
                session.Start();
                UpdatePulse();
                status.ForeColor=Color.Firebrick;
                status.Text="● 正在启动录制…";
                start.Text="暂停";
                stop.Text="停止";
                timer.Start();
            }
            catch (Exception ex)
            {
                timer.Stop();
                if (HideDuringCapture) { Show(); recordingTray.Text="录制未启动"; }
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

        async Task<bool> SaveDirect()
        {
            status.Text="正在保存 MP4…";
            direct.Enabled=false;
            stop.Text="取消导出";
            stop.Enabled=true;
            exporting=new System.Threading.CancellationTokenSource();
            try
            {
                string path=RecordingPreview.QuickPath(folder,".mp4",DateTime.Now);
                int rate=FrameRate;
                var token=exporting.Token;
                await Task.Run(delegate { tool.Export(session.Playlist,path,0,session.Duration,rate,128,80,session.HasAudio,false,token); });
                SavedPath=path;
                stop.Enabled=false;
                status.Text="已保存到 "+path;
                try { await RecordingPreview.RecordExport(History,tool,path,session.Duration); }
                catch (Exception) { status.Text="文件已保存，未能写入历史记录"; }
                return true;
            }
            catch (OperationCanceledException) { return false; }
            catch (Exception ex)
            {
                MessageBox.Show(this,ex.Message+"\n录制片段已保留，请在预览中另存。","快速保存失败");
                return false;
            }
            finally
            {
                exporting.Dispose();
                exporting=null;
                stop.Enabled=false;
                direct.Enabled=true;
                stop.Text="停止";
            }
        }

        async void FinishPart(bool final,string reason)
        {
            if (busy || done) return;
            busy=true;
            UpdatePulse();
            timer.Stop();
            start.Enabled=stop.Enabled=false;
            status.Text="正在写入片段…";
            try
            {
                try { await Task.Run(new Action(session.Pause)); }
                catch (Exception ex) { reason=ex.Message; }
                if (IsDisposed) return;
                if (HideDuringCapture)
                {
                    recordingTray.Text="已暂停 · "+shortcuts;
                    Show();
                }
                status.ForeColor=SystemColors.ControlText;
                status.Text=reason ?? "已暂停";
                start.Text="继续";
                if (!final) return;
                if (reason!=null) MessageBox.Show(this,reason,"录制提示");
                border.Hide();
                if (session.Playlist!=null)
                {
                    if (direct.Checked && reason==null && await SaveDirect())
                    {
                        session.Discard();
                        done=true;
                        Close();
                        return;
                    }
                    Hide();
                    using (var preview=new RecordingPreview(tool,session.Playlist,session.Duration,folder,session.HasAudio))
                    {
                        preview.History=History;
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
                ReleaseTray();
                if (listing!=null) listing.Cancel();
                if (Pulse!=null) Pulse.Dispose();
                border.Dispose();
                if (session!=null) session.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class ScrollTarget
    {
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window, uint flag);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Edges rect);
        [DllImport("dwmapi.dll")] internal static extern int DwmFlush();
        [StructLayout(LayoutKind.Sequential)] struct Edges { public int Left,Top,Right,Bottom; }

        readonly IntPtr root;
        readonly Edges initial;
        internal readonly Rectangle Area;
        internal Point Center { get { return new Point(Area.Left+Area.Width/2,Area.Top+Area.Height/2); } }

        internal ScrollTarget(Rectangle area)
        {
            Area=area;
            root=GetAncestor(WindowFromPoint(Center),2);
            if (root==IntPtr.Zero || !GetWindowRect(root,out initial)) throw new InvalidOperationException("无法定位滚动窗口。");
        }

        internal bool Unchanged()
        {
            Edges now;
            return GetAncestor(WindowFromPoint(Center),2)==root && GetWindowRect(root,out now) && now.Equals(initial);
        }

        internal Bitmap Grab()
        {
            if (!Unchanged()) throw new InvalidOperationException("目标窗口已移动、缩放或被遮挡。请恢复原位置后继续。");
            var bitmap=new Bitmap(Area.Width,Area.Height);
            try
            {
                using (var g=Graphics.FromImage(bitmap)) g.CopyFromScreen(Area.Location,Point.Empty,Area.Size);
                return bitmap;
            }
            catch { bitmap.Dispose(); throw; }
        }

        internal Bitmap StableFrame()
        {
            using (var first=Grab())
            {
                Thread.Sleep(65);
                var second=Grab();
                int changed=0;
                for (int y=2; y<Area.Height; y+=Math.Max(1,Area.Height/48))
                    for (int x=2; x<Area.Width; x+=Math.Max(1,Area.Width/48))
                        if (first.GetPixel(x,y)!=second.GetPixel(x,y) && ++changed>36)
                        {
                            second.Dispose();
                            return null;
                        }
                return second;
            }
        }
    }

    internal sealed partial class ScrollWindow : Form
    {
        readonly ScrollTarget target;
        readonly ScrollBuffer buffer;
        readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer { Interval=300 };
        readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
        readonly PictureBox preview=new PictureBox { Dock=DockStyle.Fill, SizeMode=PictureBoxSizeMode.Zoom,BackColor=Color.FromArgb(39,41,45) };
        readonly Label info=new Label { Dock=DockStyle.Top, Height=55, Padding=new Padding(6,4,6,0) };
        readonly FlowLayoutPanel actions=new FlowLayoutPanel { Dock=DockStyle.Bottom, Height=85, Padding=new Padding(4) };
        readonly Button pause, undo, finish;
        readonly Action<Bitmap> completed;
        bool busy, closing, paused;
        Action pending;
        CancellationTokenSource saving;
        int moving;
        internal bool Finished { get; private set; }

        internal ScrollWindow(ScrollTarget target, bool horizontal, Bitmap initial, Action<Bitmap> completed)
        {
            ReaderStyle.Window(this);
            this.target=target;
            this.completed=completed;
            Text=horizontal ? "长截图 · 向右滚动" : "长截图 · 向下滚动";
            StartPosition=FormStartPosition.Manual;
            FormBorderStyle=FormBorderStyle.FixedToolWindow;
            ShowInTaskbar=false;
            TopMost=true;
            KeyPreview=true;
            ClientSize=new Size(246,405);
            Location=FindSpace(target.Area,Size);
            buffer=new ScrollBuffer(initial,horizontal);
            Controls.Add(preview);
            Controls.Add(info);
            Controls.Add(actions);
            pause=ButtonFor("暂停",delegate { Pause(!paused,paused?"继续滚动":"已暂停"); });
            undo=ButtonFor("撤回",delegate {
                Pause(true,"请滚回上次位置后继续");
                if (buffer.Undo()) RefreshPreview();
            });
            finish=ButtonFor("完成",Finish);
            ButtonFor("分段保存",SaveParts);
            ButtonFor("取消",Close);
            AttachAuto(horizontal);
            preview.Cursor=Cursors.Hand;
            preview.Click+=delegate {
                if(busy || closing)return;
                Pause(true,"已暂停");
                using(var inspect=new ScrollInspector(buffer))inspect.ShowDialog(this);
                RefreshPreview();
                Status(buffer.EditCount==0?"已暂停":"已标注，可保存或点预览撤销标注");
            };
            timer.Tick+=delegate { Sample(); };
            Shown+=delegate { RefreshPreview(); Pause(false,"滚动原窗口 · 点预览查看和标注"); };
            KeyDown+=delegate(object sender,KeyEventArgs e) {
                if (e.KeyCode==Keys.Escape)
                {
                    if(saving!=null)saving.Cancel(); else Pause(true,"已暂停");
                }
            };
            FormClosing+=delegate(object sender,FormClosingEventArgs e) {
                StopAuto();
                timer.Stop();
                closing=true;
                if(saving!=null)saving.Cancel();
                if (busy) e.Cancel=true;
            };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        internal static Point FindSpace(Rectangle area,Size size)
        {
            foreach (var monitor in Screen.AllScreens)
            {
                var work=monitor.WorkingArea;
                foreach (int x in new[] { work.Right-size.Width,work.Left })
                    foreach (int y in new[] { work.Top,work.Bottom-size.Height })
                    {
                        var box=new Rectangle(x,y,size.Width,size.Height);
                        if (work.Contains(box) && !box.IntersectsWith(area)) return box.Location;
                    }
            }
            throw new InvalidOperationException("请在选区外预留约 270 × 450 像素用于长截图控制栏。");
        }

        Button ButtonFor(string label,Action action)
        {
            var button=new Button { Text=label, Width=72,Height=32 };
            button.FlatStyle=FlatStyle.Flat;
            button.FlatAppearance.BorderSize=0;
            button.BackColor=label=="完成"?Theme.Primary:Theme.HoverBg;
            button.ForeColor=label=="完成"?Color.White:Theme.Icon;
            button.Cursor=Cursors.Hand;
            button.Click+=delegate {
                if (busy) { timer.Stop(); pending=action; return; }
                try { action(); }
                catch (Exception ex) { Pause(true,ex.Message); }
            };
            actions.Controls.Add(button);
            return button;
        }

        void Pause(bool stop,string message)
        {
            if (stop) StopAuto();
            paused=stop;
            pause.Text=stop ? "继续" : "暂停";
            timer.Enabled=!stop;
            moving=0;
            Status(message);
        }

        void Status(string message)
        {
            info.Text=buffer.Size.Width+" × "+buffer.Size.Height+"   ·   "+buffer.Count+" 次拼接"+Environment.NewLine+message;
        }

        void RefreshPreview()
        {
            var old=preview.Image;
            preview.Image=buffer.Preview();
            if (old!=null) old.Dispose();
            undo.Enabled=buffer.Count>0 && buffer.EditCount==0;
            pause.Enabled=autoButton.Enabled=buffer.EditCount==0;
            finish.Text=buffer.CanFlatten?"完成":"存长图";
        }

        async void Sample()
        {
            if (paused || busy || closing) return;
            if (!ReadyForSample()) return;
            if (Bounds.IntersectsWith(target.Area)) { Pause(true,"请将控制栏移出选区后继续"); return; }
            busy=true;

            try
            {
                var result=await Task.Run(delegate {
                    using (var frame=target.StableFrame())
                        return frame==null ? null : buffer.Append(frame,clock.ElapsedTicks);
                });
                if (closing) return;
                if (result==null)
                {
                    if (++moving>=15) Pause(true,"画面持续变化，请停稳再继续");
                    return;
                }
                moving=0;
                if (automatic && !ContinueAuto(result)) return;
                switch (result.Status)
                {
                    case ScrollStatus.Added:
                        RefreshPreview();
                        Status("追加 "+result.Shift+" 像素 · 匹配 "+result.Score.ToString("P0"));
                        break;
                    case ScrollStatus.Duplicate: Status("画面未变化，可继续滚动或完成"); break;
                    case ScrollStatus.Reverse: Pause(true,"检测到反向滚动，请返回后继续"); break;
                    case ScrollStatus.Limit: Pause(true,"达到缓存上限，请保存已有部分"); break;
                    default: Pause(true,"匹配不足，请往回滚动少许再继续"); break;
                }
            }
            catch (Exception ex) { Pause(true,ex.Message); }
            finally
            {
                busy=false;
                if (closing) Close();
                else if (pending!=null)
                {
                    var next=pending;
                    pending=null;
                    try { next(); } catch (Exception ex) { Pause(true,ex.Message); }
                }
            }
        }

        void Finish()
        {
            Pause(true,"已暂停");
            if(!buffer.CanFlatten) { SaveLong(); return; }
            using (var output=buffer.Flatten()) completed(output);
            Finished=true;
            Close();
        }

        void SaveLong()
        {
            using(var dialog=new SaveFileDialog { Filter="PNG|*.png",FileName="QuickShot_Long.png",RestoreDirectory=true })
                if(dialog.ShowDialog(this)==DialogResult.OK)Export(dialog.FileName,false);
        }

        void SaveParts()
        {
            Pause(true,"已暂停");
            using(var picker=new FolderBrowserDialog { Description="选择分段 PNG 输出目录" })
                if(picker.ShowDialog(this)==DialogResult.OK)Export(picker.SelectedPath,true);
        }

        async void Export(string path,bool split)
        {
            bool replace=!split && System.IO.File.Exists(path);
            busy=true;
            actions.Enabled=false;
            var job=saving=new CancellationTokenSource();
            Status("正在写入 PNG · Esc 取消");
            int count=0;
            try
            {
                IProgress<int> progress=new Progress<int>(delegate(int n) {
                    if(saving==job && !closing)Status((split?"已保存 "+n+" 张":"正在写入 "+n+"%")+" · Esc 取消");
                });
                await Task.Run(delegate {
                    if(split)buffer.SaveParts(path,job.Token,delegate(int n) { count=n; progress.Report(n); });
                    else buffer.SavePng(path,replace,job.Token,progress.Report);
                });
                Status("已保存 "+(split?count+" 张 PNG":System.IO.Path.GetFileName(path)));
            }
            catch(OperationCanceledException) { Status(count>0?"已取消，保留 "+count+" 张 PNG":"已取消保存，可重试"); }
            catch(Exception ex) { Status((count>0?"已保存 "+count+" 张，":"")+ex.Message); }
            finally
            {
                saving=null;
                job.Dispose();
                busy=false;
                actions.Enabled=true;
                if(closing)Close();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                StopAuto();
                timer.Dispose();
                if (preview.Image!=null) preview.Image.Dispose();
                buffer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

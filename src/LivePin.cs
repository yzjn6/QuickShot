using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class CaptureForm
    {
        internal Action<LiveSource,Rectangle> LivePin;

        void StartLivePin()
        {
            if (mask!=null || _shapes.Count!=0)
            {
                MessageBox.Show(this,"实时贴图只支持未标注的矩形区域。","实时贴图");
                return;
            }
            var center=new Point(_sel.Left+_sel.Width/2,_sel.Top+_sel.Height/2);
            var target=_windows.Find(t=>t.Area.Contains(center));
            if (target==null || !target.Area.Contains(_sel) ||
                _windows.GetRange(0,_windows.IndexOf(target)).Exists(t=>t.Area.IntersectsWith(_sel)))
            {
                MessageBox.Show(this,"请在同一个未遮挡窗口内框选区域。","实时贴图");
                return;
            }
            try { LivePin(new LiveSource(target.Handle,_sel),_sel); }
            catch(Exception ex) { MessageBox.Show(this,ex.Message,"实时贴图"); return; }
            Quit();
        }
    }

    internal sealed partial class PinWorkspace
    {
        readonly List<LivePinWindow> live=new List<LivePinWindow>();

        internal void AddLive(LiveSource source,Rectangle area)
        {
            var pin=new LivePinWindow(source,area,Add);
            pin.FormClosed+=delegate { live.Remove(pin); UpdateMenu(); };
            live.Add(pin);
            try { pin.Show(); UpdateMenu(); }
            catch { live.Remove(pin); pin.Dispose(); throw; }
        }
    }

    internal sealed class LivePinWindow : Form
    {
        sealed class Frame { internal Bitmap Pixels; internal string Status; }
        readonly Timer timer=new Timer { Interval=100 };
        readonly LiveSource source;
        readonly Rectangle area;
        readonly PictureBox view=new PictureBox { Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,BackColor=Color.Black };
        readonly ToolStripMenuItem pause=new ToolStripMenuItem("暂停刷新") { CheckOnClick=true };
        readonly ToolStripMenuItem remove=new ToolStripMenuItem("来源关闭时移除") { CheckOnClick=true };
        readonly ToolStripMenuItem snapshot=new ToolStripMenuItem("转为静态贴图") { Enabled=false };
        readonly ContextMenuStrip menu=new ContextMenuStrip();
        readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
        Task<Frame> pending;
        int interval=1000;
        long next,started;
        bool discard;
        protected override bool ShowWithoutActivation { get { return true; } }

        internal LivePinWindow(LiveSource input,Rectangle selection,Action<PinDocument> save)
        {
            source=input;
            area=selection;
            Text="实时贴图 · 等待采集";
            TopMost=true;
            ShowInTaskbar=false;
            FormBorderStyle=FormBorderStyle.SizableToolWindow;
            StartPosition=FormStartPosition.Manual;
            MinimumSize=new Size(230,100);
            var work=Screen.FromRectangle(area).WorkingArea;
            ClientSize=new Size(Math.Min(area.Width,work.Width*2/3),Math.Min(area.Height,work.Height*2/3));
            Location=new Point(Math.Max(work.Left,Math.Min(area.Left,work.Right-Width)),
                Math.Max(work.Top,Math.Min(area.Top,work.Bottom-Height)));
            Controls.Add(view);
            view.ContextMenuStrip=menu;
            menu.Items.Add(pause);
            pause.CheckedChanged+=delegate {
                discard=pending!=null;
                Text=pause.Checked ? "已暂停" : "等待采集";
                next=0;
            };
            var rates=new ToolStripMenuItem("刷新间隔");
            foreach(int delay in new[] { 500,1000,2000,5000 })
            {
                int ms=delay;
                var option=new ToolStripMenuItem((ms/1000.0)+" 秒") { Checked=ms==interval };
                option.Click+=delegate {
                    interval=ms;
                    foreach(ToolStripMenuItem item in rates.DropDownItems)item.Checked=item==option;
                    next=0;
                };
                rates.DropDownItems.Add(option);
            }
            menu.Items.Add(rates);
            menu.Items.Add(remove);
            menu.Items.Add(snapshot);
            snapshot.Click+=delegate {
                if(view.Image==null)return;
                var document=new PinDocument(new Bitmap(view.Image),area,null,null) { Sensitive=true };
                try { save(document); }
                catch { document.Dispose(); MessageBox.Show(this,"无法创建静态贴图。"); return; }
                Close();
            };
            menu.Items.Add("关闭",null,delegate { Close(); });
            timer.Tick+=delegate { Poll(); };
            VisibleChanged+=delegate {
                timer.Enabled=Visible;
                if(!Visible && pending!=null)discard=true;
                next=0;
            };
        }

        static Frame ReadFrame(LiveSource input)
        {
            var frame=new Frame();
            try { frame.Pixels=input.Read(out frame.Status); }
            catch { frame.Status="采集失败"; }
            return frame;
        }

        void Poll()
        {
            long now=clock.ElapsedMilliseconds;
            string status=source.Status();
            if(status==LiveSource.Gone && remove.Checked) { Close(); return; }
            if(status!=null || pause.Checked)
            {
                if(pending!=null)discard=true;
                Text=status==null ? "已暂停" : "已冻结 · "+status;
                return;
            }
            if(pending!=null)
            {
                if(!pending.IsCompleted)
                {
                    if(now-started>2000) { discard=true; Text="已冻结 · 来源响应超时"; }
                    return;
                }
                var frame=pending.Result;
                pending=null;
                if(discard)
                {
                    if(frame.Pixels!=null)frame.Pixels.Dispose();
                    discard=false;
                    return;
                }
                if(frame.Pixels==null) Text="已冻结 · "+frame.Status;
                else
                {
                    var old=view.Image;
                    view.Image=frame.Pixels;
                    if(old!=null)old.Dispose();
                    snapshot.Enabled=true;
                    Text="实时贴图 · "+(interval/1000.0)+" 秒";
                }
            }
            if(now<next)return;
            started=now;
            next=now+interval;
            var input=source;
            pending=Task.Run(()=>ReadFrame(input));
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing)
            {
                timer.Dispose();
                menu.Dispose();
                if(view.Image!=null) { view.Image.Dispose(); view.Image=null; }
                if(pending!=null)
                {
                    pending.ContinueWith(t=>{ if(t.Result.Pixels!=null)t.Result.Pixels.Dispose(); },TaskScheduler.Default);
                    pending=null;
                }
            }
            base.Dispose(disposing);
        }
    }
}

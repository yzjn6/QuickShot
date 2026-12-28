using System;
using System.Drawing;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed class DelayWindow : Form
    {
        readonly Timer timer = new Timer { Interval = 1000 };
        readonly Label text = new Label { Dock=DockStyle.Fill, TextAlign=ContentAlignment.MiddleCenter };
        int left;
        internal event Action Elapsed;

        internal DelayWindow(int seconds)
        {
            left = seconds;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            Text = "QuickShot";
            ClientSize = new Size(192,50);
            var work = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(work.Right - Width - 16, work.Top + 16);
            var cancel = new Button { Text="取消", Dock=DockStyle.Right, Width=70 };
            cancel.Click += delegate { Close(); };
            CancelButton = cancel;
            Controls.Add(text);
            Controls.Add(cancel);
            text.Text = left + " 秒后截图";
            timer.Tick += delegate {
                if (--left == 0)
                {
                    timer.Stop();
                    Hide();
                    try { if(Elapsed!=null)Elapsed(); }
                    finally { Close(); }
                }
                else text.Text = left + " 秒后截图";
            };
            Shown += delegate { timer.Start(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed partial class QuickShotContext
    {
        DelayWindow countdown;
        ToolStripMenuItem cancelDelay;
        void AttachDelay(ToolStripMenuItem more)
        {
            var delay = new ToolStripMenuItem("延时截图");
            foreach (int value in new[] { 0,3,5,10 })
            {
                int seconds = value;
                delay.DropDownItems.Add(seconds + " 秒", null, delegate { Schedule(seconds); });
            }
            delay.DropDownItems.Add("自定义…", null, delegate {
                using (var form = new Form { Text="延时截图（秒）", StartPosition=FormStartPosition.CenterScreen,
                    FormBorderStyle=FormBorderStyle.FixedDialog, MinimizeBox=false, MaximizeBox=false, ClientSize=new Size(240,75) })
                {
                    var seconds = new NumericUpDown { Left=16, Top=24, Width=100, Minimum=1, Maximum=3600, Value=5 };
                    var ok = new Button { Left=134, Top=20, Height=30, Text="开始", DialogResult=DialogResult.OK };
                    form.Controls.AddRange(new Control[] { seconds, ok });
                    form.AcceptButton = ok;
                    if (form.ShowDialog() == DialogResult.OK) Schedule((int)seconds.Value);
                }
            });
            more.DropDownItems.Add(delay);
            cancelDelay = new ToolStripMenuItem("取消延时截图") { Visible=false };
            cancelDelay.Click += delegate { if (countdown != null) countdown.Close(); };
            menu.Items.Add(cancelDelay);
        }

        internal void Schedule(int seconds)
        {
            if (active != null || stopping) return;
            if (countdown != null) countdown.Close();
            if (seconds == 0) { dispatcher.BeginInvoke(new Action(Capture)); return; }
            var window = countdown = new DelayWindow(seconds);
            cancelDelay.Visible = true;
            window.Elapsed+=delegate {
                countdown=null;
                cancelDelay.Visible=false;
                if(!stopping)Capture();
            };
            window.FormClosed += delegate {
                if(countdown!=window)return;
                countdown = null;
                cancelDelay.Visible = false;
            };
            window.Show();
        }
    }
}

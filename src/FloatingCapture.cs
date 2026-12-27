using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed class FloatingCapture : Form
    {
        readonly Icon logo;
        readonly Action trigger;
        readonly ToolTip hint=new ToolTip();
        readonly ContextMenuStrip options=new ContextMenuStrip();
        Point anchor,origin;
        bool pressed,moved;
        internal event Action MovedByUser;
        protected override bool ShowWithoutActivation { get { return true; } }

        internal FloatingCapture(Icon icon,Action capture,Action disable,Action clipboard)
        {
            logo=icon;
            trigger=capture;
            Text="QuickShot 悬浮截图";
            AccessibleName="单击截图，拖动调整位置";
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;
            ShowInTaskbar=false;
            TopMost=true;
            DoubleBuffered=true;
            BackColor=Color.White;
            Size=new Size(44,44);
            options.Items.Add("截图",null,delegate { trigger(); });
            options.Items.Add("剪贴板贴图",null,delegate { clipboard(); });
            options.Items.Add("关闭悬浮按钮",null,delegate { disable(); });
            ContextMenuStrip=options;
            hint.SetToolTip(this,"单击截图 · 拖动定位 · 右键更多");
        }

        internal void Place(Point p)
        {
            var work=Screen.FromPoint(p).WorkingArea;
            Location=new Point(Math.Max(work.Left,Math.Min(p.X,work.Right-Width)),
                Math.Max(work.Top,Math.Min(p.Y,work.Bottom-Height)));
        }

        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x21) { m.Result=new IntPtr(3); return; }
            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.DrawIcon(logo,Rectangle.Inflate(ClientRectangle,-6,-6));
            ControlPaint.DrawBorder(e.Graphics,ClientRectangle,Color.Silver,ButtonBorderStyle.Solid);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if(e.Button!=MouseButtons.Left)return;
            pressed=true;
            moved=false;
            anchor=Cursor.Position;
            origin=Location;
            Capture=true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if(!pressed)return;
            Point p=Cursor.Position;
            int dx=p.X-anchor.X,dy=p.Y-anchor.Y;
            if(!moved && Math.Abs(dx)+Math.Abs(dy)<5)return;
            moved=true;
            Place(new Point(origin.X+dx,origin.Y+dy));
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if(!Capture)pressed=false;
            base.OnMouseCaptureChanged(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if(!pressed || e.Button!=MouseButtons.Left)return;
            pressed=Capture=false;
            if(!moved)trigger();
            else if(MovedByUser!=null)MovedByUser();
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing) { hint.Dispose(); options.Dispose(); }
            base.Dispose(disposing);
        }
    }

    internal sealed partial class QuickShotContext
    {
        internal readonly ToolStripMenuItem FloatToggle=new ToolStripMenuItem("悬浮截图按钮");
        internal FloatingCapture Floating;

        void AttachFloating(string folder)
        {
            var edge=Screen.PrimaryScreen.WorkingArea;
            Point initial=new Point(edge.Right-65,edge.Top+edge.Height/2);
            try
            {
                var config=UserSettings.Read(folder);
                FloatToggle.Checked=config.Floating;
                if(config.HasPosition)initial=new Point(config.FloatX,config.FloatY);
            }
            catch(IOException) {}
            catch(UnauthorizedAccessException) {}
            Floating=new FloatingCapture(icon,delegate { dispatcher.BeginInvoke(new Action(Capture)); },
                delegate { FloatToggle.PerformClick(); },pins.ImportClipboard);
            Floating.Place(initial);
            Floating.MovedByUser+=delegate {
                try
                {
                    UserSettings.Update(folder,value=>{
                        value.FloatX=Floating.Left; value.FloatY=Floating.Top; value.HasPosition=true;
                    });
                }
                catch(Exception ex) { tray.ShowBalloonTip(3000,"无法保存悬浮按钮位置",ex.Message,ToolTipIcon.Warning); }
            };
            FloatToggle.Click+=delegate {
                try
                {
                    bool enabled=!FloatToggle.Checked;
                    UserSettings.Update(folder,s=>s.Floating=enabled);
                    FloatToggle.Checked=enabled;
                    Floating.Visible=enabled && active==null;
                }
                catch(Exception ex) { MessageBox.Show(ex.Message,"悬浮截图"); }
            };
            menu.Items.Add(FloatToggle);
            if(FloatToggle.Checked)Floating.Show();
        }

        void RestoreFloating()
        {
            if(!stopping && FloatToggle.Checked)Floating.Show();
        }
    }
}

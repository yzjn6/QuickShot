using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace QuickShot
{
    // A small click-through window, clipped to the requested recording area.
    internal sealed class ClickPulse : Form
    {
        readonly Rectangle area;
        readonly Timer clock=new Timer { Interval=16 };
        readonly Stopwatch elapsed=new Stopwatch();
        MouseButtons previous;
        Point center;
        Color color;

        internal ClickPulse(Rectangle area)
        {
            this.area=area;
            StartPosition=FormStartPosition.Manual;
            FormBorderStyle=FormBorderStyle.None;
            ShowInTaskbar=false;
            TopMost=true;
            BackColor=TransparencyKey=Color.Magenta;
            DoubleBuffered=true;
            clock.Tick+=delegate {
                Sample(MousePosition,MouseButtons);
                if (!Visible) return;
                if (elapsed.ElapsedMilliseconds>=440) Hide();
                else Invalidate();
            };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var p=base.CreateParams;
                p.ExStyle|=0x08000000 | 0x80000 | 0x20;
                return p;
            }
        }

        internal void Begin()
        {
            previous=MouseButtons;
            clock.Start();
        }

        internal void End()
        {
            clock.Stop();
            elapsed.Reset();
            Hide();
        }

        internal void Sample(Point point,MouseButtons pressed)
        {
            if (!clock.Enabled) return;
            var down=pressed & ~previous & (MouseButtons.Left|MouseButtons.Right|MouseButtons.Middle);
            previous=pressed;
            if (down==MouseButtons.None || !area.Contains(point)) return;
            color=(down&MouseButtons.Left)!=0 ? Color.Gold : (down&MouseButtons.Right)!=0 ? Color.OrangeRed : Color.Cyan;
            var rect=Rectangle.Intersect(area,new Rectangle(point.X-30,point.Y-30,61,61));
            center=new Point(point.X-rect.Left,point.Y-rect.Top);
            Bounds=rect;
            elapsed.Restart();
            if (!Visible) Show();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            int radius=9+(int)Math.Min(17,elapsed.ElapsedMilliseconds/24);
            var box=new Rectangle(center.X-radius,center.Y-radius,radius*2,radius*2);
            using (var edge=new Pen(Color.FromArgb(31,35,43),6))
            using (var glow=new Pen(color,4))
            {
                e.Graphics.DrawEllipse(edge,box);
                e.Graphics.DrawEllipse(glow,box);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) clock.Dispose();
            base.Dispose(disposing);
        }
    }
}

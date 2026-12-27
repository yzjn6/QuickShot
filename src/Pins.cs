using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed class PinDocument : IDisposable
    {
        internal readonly Bitmap Image;
        internal readonly Bitmap Original;
        internal readonly Rectangle Area;
        internal readonly List<ShapeBase> Layers = new List<ShapeBase>();

        internal PinDocument(Bitmap image, Rectangle area, Bitmap original, IEnumerable<ShapeBase> layers)
        {
            Image = image;
            Area = area;
            Original = original;
            if (layers != null)
                foreach (var layer in layers) Layers.Add(layer.Snapshot());
        }

        public void Dispose()
        {
            foreach (var layer in Layers) layer.DisposeResources();
            if (Original != null) Original.Dispose();
            Image.Dispose();
        }
    }

    internal sealed partial class CaptureForm
    {
        internal Action<PinDocument> Pin;

        void PinSelection()
        {
            if (Pin == null || !_selected || GestureBusy) return;
            if (_textBox != null) CommitText();
            Rectangle crop = _sel;
            crop.Offset(-_vs.X, -_vs.Y);
            Bitmap original = null, rendered = null;
            try
            {
                rendered = RenderResult();
                if (_shapes.Count != 0) original = _screen.Clone(crop, _screen.PixelFormat);
                Pin(new PinDocument(rendered, _sel, original, _shapes));
            }
            catch (Exception ex)
            {
                if (original != null) original.Dispose();
                if (rendered != null) rendered.Dispose();
                MessageBox.Show(this, ex.Message, "无法贴图");
                return;
            }
            Quit();
        }
    }

    internal sealed partial class PinWorkspace : IDisposable
    {
        readonly List<PinWindow> windows = new List<PinWindow>();
        internal int Count { get { return windows.Count; } }

        internal void Add(PinDocument document)
        {
            var window = new PinWindow(document);
            window.FormClosed += delegate { windows.Remove(window); };
            try
            {
                EnableDrop(window);
                window.Show();
                windows.Add(window);
            }
            catch { window.Dispose(); throw; }
        }

        public void Dispose()
        {
            foreach (var window in windows.ToArray()) window.Close();
        }
    }

    internal sealed class PinWindow : Form
    {
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        internal readonly PinDocument Document;
        internal double Zoom { get; private set; }
        Point drag;
        bool locked;

        internal PinWindow(PinDocument document)
        {
            Document = document;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            TopMost = true;
            Bounds = document.Area;
            Zoom = 1;
            var top = new ToolStripMenuItem("置顶") { Checked = true, CheckOnClick = true };
            top.CheckedChanged += delegate { TopMost = top.Checked; };
            var freeze = new ToolStripMenuItem("锁定位置") { CheckOnClick = true };
            freeze.CheckedChanged += delegate { locked = freeze.Checked; };
            menu.Items.Add("复制原尺寸图片", null, delegate {
                if (!ClipboardImage.Set(Document.Image, Handle)) MessageBox.Show("剪贴板暂时不可用");
            });
            menu.Items.Add("恢复原尺寸", null, delegate { ResizeAt(1, Point.Empty); });
            menu.Items.Add(top);
            menu.Items.Add(freeze);
            menu.Items.Add("关闭", null, delegate { Close(); });
            ContextMenuStrip = menu;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        internal void ResizeAt(double scale, Point anchor)
        {
            if (locked) return;
            scale = Math.Max(0.05, Math.Min(8, scale));
            var image = Document.Image;
            int w = Math.Max(1, (int)Math.Round(image.Width * scale));
            int h = Math.Max(1, (int)Math.Round(image.Height * scale));
            if (w > 32000 || h > 32000) return;
            Bounds = new Rectangle(Left + anchor.X - (int)Math.Round(anchor.X * (double)w / Width),
                Top + anchor.Y - (int)Math.Round(anchor.Y * (double)h / Height), w, h);
            Zoom = scale;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) drag = e.Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!locked && Capture && e.Button == MouseButtons.Left)
                Location = new Point(Left + e.X - drag.X, Top + e.Y - drag.Y);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if ((ModifierKeys & Keys.Control) != 0)
                Opacity = Math.Max(0.1, Math.Min(1, Opacity + e.Delta / 1200.0));
            else ResizeAt(Zoom * Math.Pow(1.12, e.Delta / 120.0), e.Location);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) ResizeAt(1, e.Location);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (ClientSize == Document.Image.Size) e.Graphics.DrawImageUnscaled(Document.Image, 0, 0);
            else
            {
                e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                e.Graphics.DrawImage(Document.Image, ClientRectangle);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                menu.Dispose();
                Document.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

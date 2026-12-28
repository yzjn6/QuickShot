using System;
using System.Drawing;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class CaptureForm
    {
        Action<PinDocument> applyEdit;

        internal static CaptureForm EditDocument(PinDocument document, Rectangle monitor,
            Action<PinDocument> apply, string settingsFolder)
        {
            var source = document.Original ?? document.Image;
            var area = new Rectangle(monitor.Left + Math.Max(0, (monitor.Width - source.Width) / 2),
                monitor.Top + Math.Max(0, (monitor.Height - source.Height) / 2), source.Width, source.Height);
            var bounds = Rectangle.Union(monitor, area);
            var canvas = new Bitmap(bounds.Width, bounds.Height);
            CaptureForm editor = null;
            try
            {
                using (Graphics graphics = Graphics.FromImage(canvas))
                {
                    graphics.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                    graphics.DrawImageUnscaled(source, area.X - bounds.X, area.Y - bounds.Y);
                }
                editor = new CaptureForm(canvas, bounds, false, settingsFolder);
                editor.applyEdit = apply;
                editor._selected = true;
                editor._sel = area;
                foreach (var layer in document.Layers)
                {
                    var copy = Translate(layer, new Size(area.X - document.Area.X, area.Y - document.Area.Y));
                    editor._shapes.Add(copy);
                    copy.Commit(editor._ctx);
                }
                editor.ShowToolbar();
                return editor;
            }
            catch
            {
                if (editor != null) editor.Dispose();
                else canvas.Dispose();
                throw;
            }
        }

        // Move the whole layer, including any leader endpoint, without resizing its stroke.
        internal static ShapeBase Translate(ShapeBase layer, Size offset)
        {
            var copy = layer.Snapshot();
            var lens=copy as ShapeMagnify;
            if (lens!=null && lens.Source.HasValue) lens.Source=lens.Source.Value+offset;
            var rect = copy as ShapeRect;
            if (rect != null) { rect.Start += offset; rect.End += offset; }
            var ellipse = copy as ShapeEllipse;
            if (ellipse != null) { ellipse.Start += offset; ellipse.End += offset; }
            var arrow = copy as ShapeArrow;
            if (arrow != null) { arrow.Start += offset; arrow.End += offset; }
            var text = copy as ShapeText;
            if (text != null) text.Position += offset;
            var number = copy as ShapeNumber;
            if (number != null)
            {
                number.Center += offset;
                if (number.Target.HasValue) number.Target = number.Target.Value + offset;
            }
            var brush = copy as ShapeBrushBase;
            if (brush != null)
                for (int i = 0; i < brush.Points.Count; i++) brush.Points[i] += offset;
            var mosaic = copy as ShapeMosaic;
            if (mosaic != null) { mosaic.RectStart += offset; mosaic.RectEnd += offset; }
            var eraser = copy as ShapeEraser;
            if (eraser != null) { eraser.RectStart += offset; eraser.RectEnd += offset; }
            return copy;
        }
    }

    internal sealed partial class PinWindow
    {
        internal void Edit()
        {
            if (Document.Animation!=null && MessageBox.Show(this,"应用标注后将保留当前帧并转为静态贴图。继续？","动图",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
            var monitor = Screen.FromRectangle(Bounds).Bounds;
            using (var editor = CaptureForm.EditDocument(Document, monitor, delegate(PinDocument next) {
                var old = Document;
                next.Id = old.Id;
                next.Group = old.Group;
                next.Sensitive = old.Sensitive;
                next.SourceText = old.SourceText;
                next.SourceFile = old.SourceFile;
                ResetPinSelection(true);
                Document = next;
                old.Dispose();
                Invalidate();
            }, null))
            {
                Hide();
                try { editor.ShowDialog(); }
                finally { if (!IsDisposed) Show(); }
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys==(Keys.Control|Keys.S)) { SavePin(false); return true; }
            if (keys==(Keys.Control|Keys.Shift|Keys.S)) { SavePin(true); return true; }
            if (keys == Keys.Space) { Edit(); return true; }
            return base.ProcessCmdKey(ref msg, keys);
        }
    }
}

using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class PinWindow
    {
        ImageText letters;
        CancellationTokenSource reading;
        int firstLetter=-1, lastLetter;
        bool selectingLetters, pressingCopy;
        string copyCaption="复制文字";
        readonly ToolStripMenuItem copySelected=new ToolStripMenuItem("复制选中文字");

        void AttachTextSelection()
        {
            copySelected.Click+=delegate { CopySelection(); };
            menu.Items.Add(copySelected);
            menu.Opening+=delegate { copySelected.Visible=firstLetter>=0; };
            VisibleChanged+=delegate { if (!Visible) ResetPinSelection(false); };
            MouseEnter+=delegate { ReadPin(); };
        }

        void ReadPin()
        {
            if (Document.Animation!=null || PassThrough || letters!=null || reading!=null || !Visible) return;
            if (Document.Recognized!=null)
            {
                letters=new ImageText(Document.Recognized);
                return;
            }
            var doc=Document;
            var source=reading=new CancellationTokenSource();
            var token=source.Token;
            Bitmap image;
            try { image=(Bitmap)doc.Image.Clone(); }
            catch (Exception) { source.Dispose(); reading=null; return; }
            Task.Run(delegate {
                using (image)
                {
                    try
                    {
                        var lines=ScreenOcr.Read(image,ScreenOcr.Auto,token);
                        var map=new ImageText(lines);
                        if (!token.IsCancellationRequested)
                            BeginInvoke(new Action(delegate {
                                if (IsDisposed || Document!=doc || reading!=source) return;
                                letters=map;
                                doc.Recognized=lines;
                                Cursor=PinHit(PointToClient(MousePosition),false)>=0 ? Cursors.IBeam : Cursors.Default;
                            }));
                    }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
                }
            });
        }

        void ResetPinSelection(bool changed)
        {
            if (reading!=null) { reading.Cancel(); reading.Dispose(); reading=null; }
            if (changed) letters=null;
            firstLetter=-1;
            selectingLetters=pressingCopy=false;
            Cursor=Cursors.Default;
            Invalidate();
        }

        int PinHit(Point point,bool nearest)
        {
            if (letters==null || PassThrough || ClientSize.Width==0 || ClientSize.Height==0) return -1;
            var size=Document.Image.Size;
            return letters.Hit(new Point((int)Math.Floor(point.X*(double)size.Width/ClientSize.Width),
                (int)Math.Floor(point.Y*(double)size.Height/ClientSize.Height)),nearest);
        }

        Rectangle CopyBounds()
        {
            int w=Math.Min(ClientSize.Width,TextRenderer.MeasureText("复制文字",Font).Width+20);
            int h=Math.Min(ClientSize.Height,Font.Height+12);
            return new Rectangle(ClientSize.Width-w,ClientSize.Height-h,w,h);
        }

        void PaintPinSelection(Graphics g)
        {
            if (firstLetter<0 || letters==null) return;
            var saved=g.Save();
            g.ScaleTransform((float)ClientSize.Width/Document.Image.Width,(float)ClientSize.Height/Document.Image.Height);
            letters.Highlight(g,Point.Empty,firstLetter,lastLetter);
            g.Restore(saved);
            if (selectingLetters) return;
            var bounds=CopyBounds();
            using (var fill=new SolidBrush(Theme.Primary)) g.FillRectangle(fill,bounds);
            TextRenderer.DrawText(g,copyCaption,Font,bounds,Color.White,TextFormatFlags.HorizontalCenter|
                TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPadding);
        }

        void CopySelection()
        {
            if (firstLetter<0 || letters==null) return;
            try { Clipboard.SetText(letters.Range(firstLetter,lastLetter)); copyCaption="已复制"; }
            catch { copyCaption="点击重试"; }
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button!=MouseButtons.Left) return;
            if (pressingCopy && CopyBounds().Contains(e.Location)) CopySelection();
            if (selectingLetters)
            {
                int end=PinHit(e.Location,true);
                if (end>=0) lastLetter=end;
            }
            pressingCopy=selectingLetters=false;
            Invalidate();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && (selectingLetters || pressingCopy))
            {
                selectingLetters=pressingCopy=false;
                firstLetter=-1;
                Invalidate();
            }
        }
    }
}

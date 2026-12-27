using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class CaptureForm
    {
        ScrollWindow scroll;
        void BeginScroll()
        {
            if (scroll!=null || GestureBusy || !_selected || _returnPng || applyEdit!=null) return;
            if (_shapes.Count>0 || _textBox!=null)
            {
                MessageBox.Show(this,"长截图会重新采集原窗口，请先保存标注或撤销后再开始。","长截图");
                return;
            }
            {
                bool? horizontal=null;
                using (var choice=new Form { Text="长截图",FormBorderStyle=FormBorderStyle.FixedDialog,
                    MaximizeBox=false,MinimizeBox=false,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(260,76) })
                {
                    foreach (bool axis in new[] { false,true })
                    {
                        bool selected=axis;
                        var button=new Button { Text=axis?"横向 →":"纵向 ↓",Left=axis?136:14,Top=18,Width=110,Height=38 };
                        button.Click+=delegate { horizontal=selected; choice.Close(); };
                        choice.Controls.Add(button);
                    }
                    choice.ShowDialog(this);
                }
                if (!horizontal.HasValue) return;
                StartScroll(horizontal.Value);
            }
        }

        internal void StartScroll(bool horizontal)
        {
            if (_sel.Width<32 || _sel.Height<32 || (long)_sel.Width*_sel.Height>16000000)
            {
                MessageBox.Show(this,"请选择至少 32 × 32 且不超过 1600 万像素的区域。","长截图");
                return;
            }
            Hide();
            try
            {
                ScrollTarget.DwmFlush();
                var target=new ScrollTarget(_sel);
                using (var initial=target.Grab())
                    scroll=new ScrollWindow(target,horizontal,initial,delegate(Bitmap output) {
                        using (var result=new ScrollResult(output,Pin,History))
                            result.ShowDialog(scroll);
                    });
                scroll.FormClosed+=delegate {
                    bool done=scroll.Finished;
                    scroll=null;
                    if (IsDisposed || Disposing) return;
                    if (done) Quit();
                    else { Show(); Activate(); }
                };
                scroll.Show();
            }
            catch (Exception ex)
            {
                if (scroll!=null) { scroll.Dispose(); scroll=null; }
                Show();
                MessageBox.Show(this,ex.Message,"长截图");
            }
        }
    }

    internal sealed class ScrollResult : Form
    {
        readonly Panel viewport=new Panel { Dock=DockStyle.Fill, AutoScroll=true, BackColor=Color.FromArgb(46,48,52) };
        readonly PictureBox picture=new PictureBox { Cursor=Cursors.Cross };
        readonly FlowLayoutPanel actions=new FlowLayoutPanel { Dock=DockStyle.Top, AutoSize=true, Padding=new Padding(4) };
        readonly HistoryStore history;
        readonly Action<PinDocument> pin;
        PinDocument doc;
        Rectangle crop;
        Point anchor;

        internal ScrollResult(Bitmap source, Action<PinDocument> pin, HistoryStore history)
        {
            this.history=history;
            this.pin=pin;
            StartPosition=FormStartPosition.CenterScreen;
            Size=new Size(940,720);
            MinimumSize=new Size(520,320);
            viewport.Controls.Add(picture);
            Controls.Add(viewport);
            Controls.Add(actions);
            Replace(new PinDocument((Bitmap)source.Clone(),new Rectangle(Point.Empty,source.Size),null,null));
            picture.MouseDown+=delegate(object sender,MouseEventArgs e) {
                anchor=e.Location; crop=Rectangle.Empty; picture.Invalidate();
            };
            picture.MouseMove+=delegate(object sender,MouseEventArgs e) {
                if (e.Button!=MouseButtons.Left) return;
                crop=Rectangle.Intersect(picture.ClientRectangle,Rectangle.FromLTRB(Math.Min(anchor.X,e.X),Math.Min(anchor.Y,e.Y),
                    Math.Max(anchor.X,e.X),Math.Max(anchor.Y,e.Y)));
                picture.Invalidate();
            };
            picture.Paint+=delegate(object sender,PaintEventArgs e) {
                if (!crop.IsEmpty) ControlPaint.DrawFocusRectangle(e.Graphics,crop);
            };
            Add("应用裁剪",delegate {
                if (crop.Width<4 || crop.Height<4) throw new InvalidOperationException("请先在图上拖选裁剪范围。");
                if (doc.Layers.Count>0 && MessageBox.Show(this,"裁剪将合并已有标注，继续吗？","裁剪",MessageBoxButtons.YesNo)!=DialogResult.Yes) return;
                Replace(new PinDocument(doc.Image.Clone(crop,PixelFormat.Format32bppArgb),new Rectangle(Point.Empty,crop.Size),null,null));
            });
            Add("编辑",delegate {
                using (var editor=CaptureForm.EditDocument(doc,Screen.FromControl(this).Bounds,Replace,null)) editor.ShowDialog(this);
            });
            Add("复制",delegate {
                if (!ClipboardImage.Set(doc.Image,Handle)) throw new InvalidOperationException("剪贴板暂时不可用");
                Record("复制",null);
            });
            Add("保存为…",SaveImage);
            if (pin!=null) Add("贴图",PinImage);
            Add("文字识别",delegate { OcrWindow.ShowResult(this,doc.Image,false); });
            Add("关闭",Close);
        }

        void Add(string text,Action action)
        {
            var button=new Button { Text=text,AutoSize=true,Height=30 };
            button.Click+=delegate {
                try { action(); }
                catch (Exception ex) { MessageBox.Show(this,ex.Message,"长截图"); }
            };
            actions.Controls.Add(button);
        }

        void Replace(PinDocument next)
        {
            var old=doc;
            doc=next;
            picture.Image=next.Image;
            picture.Size=next.Image.Size;
            crop=Rectangle.Empty;
            Text="长截图 · "+picture.Width+" × "+picture.Height;
            if (old!=null) old.Dispose();
        }

        void PinImage()
        {
            var area=new Rectangle(Screen.FromControl(this).WorkingArea.Location,doc.Image.Size);
            var layers=doc.Layers.ConvertAll(layer=>CaptureForm.Translate(layer,new Size(area.X-doc.Area.X,area.Y-doc.Area.Y)));
            pin(new PinDocument((Bitmap)doc.Image.Clone(),area,doc.Original==null?null:(Bitmap)doc.Original.Clone(),layers));
            Record("贴图",null);
        }

        void SaveImage()
        {
            using (var dialog=new SaveFileDialog { Filter="PNG 图片|*.png",RestoreDirectory=true,FileName="QuickShot_Long_"+DateTime.Now.ToString("yyyyMMdd_HHmmss") })
            {
                if (dialog.ShowDialog(this)!=DialogResult.OK) return;
                ImageFiles.Save(doc.Image,dialog.FileName,ImageFormat.Png,System.IO.File.Exists(dialog.FileName));
                Record("保存",dialog.FileName);
            }
        }

        void Record(string action,string path)
        {
            Text="长截图 · 已"+action;
            if (history!=null && history.CanRecord) history.Record(doc,"长图 · "+action,path);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && doc!=null) { doc.Dispose(); doc=null; }
            base.Dispose(disposing);
        }
    }
}

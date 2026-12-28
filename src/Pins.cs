using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed class PinDocument : IDisposable
    {
        internal Guid Id = Guid.NewGuid();
        internal bool Sensitive;
        internal string SourceText,SourceFile;
        internal List<RecognizedLine> Recognized;
        internal string Group="默认";
        Bitmap still;
        internal PinAnimation Animation;
        internal Bitmap Image { get { return Animation==null ? still : Animation.Current; } }
        internal void Freeze()
        {
            if(Animation==null)return;
            still=new Bitmap(Animation.Current);
            Animation.Dispose();
            Animation=null;
        }
        internal readonly Bitmap Original;
        internal readonly Rectangle Area;
        internal readonly List<ShapeBase> Layers = new List<ShapeBase>();

        internal PinDocument(Bitmap image, Rectangle area, Bitmap original, IEnumerable<ShapeBase> layers)
        {
            still = image;
            Area = area;
            Original = original;
            if (layers != null)
                foreach (var layer in layers) Layers.Add(layer.Snapshot());
        }

        public void Dispose()
        {
            foreach (var layer in Layers) layer.DisposeResources();
            if (Original != null) Original.Dispose();
            if(Animation!=null)Animation.Dispose(); else still.Dispose();
        }
    }

    internal sealed partial class CaptureForm
    {
        internal Action<PinDocument> Pin;

        void PinSelection()
        {
            var deliver = applyEdit ?? Pin;
            if (deliver == null || !_selected || GestureBusy) return;
            if (_textBox != null) CommitText();
            Rectangle crop = _sel;
            crop.Offset(-_vs.X, -_vs.Y);
            Bitmap original = null, rendered = null;
            try
            {
                rendered = RenderResult();
                if (_shapes.Count != 0) original = ApplyMask(_screen.Clone(crop, _screen.PixelFormat));
                deliver(new PinDocument(rendered, _sel, original, _shapes) { Recognized=ReadyText() });
                RecordOutput(rendered, "贴图", null);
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

        PinViewOptions pinView=new PinViewOptions();
        internal void Add(PinDocument document)
        {
            if (IsSensitive != null && IsSensitive()) document.Sensitive = true;
            if (activeGroup!=null && document.Group=="默认") document.Group=activeGroup;
            Open(document, null);
        }

        void Open(PinDocument document, ClosedPin previous, Placement placement = null)
        {
            var window = new PinWindow(document,storage==null ? null : System.IO.Path.GetDirectoryName(storage)) { ViewOptions=pinView };
            window.FormClosed += delegate {
                windows.Remove(window);
                if (!disposing && !window.DestroyPermanently) Remember(window);
                UpdateMenu();
            };
            try
            {
                EnableDrop(window);
                window.ContextMenuStrip.Items.Insert(0,new ToolStripMenuItem("管理与分组…",null,delegate { Manage(window); }));
                if (previous==null && placement==null && windows.Count>0)
                {
                    var bounds=window.Bounds;
                    var work=Screen.FromRectangle(bounds).WorkingArea;
                    if (windows.Exists(w=>Math.Abs(w.Left-bounds.X)<16 && Math.Abs(w.Top-bounds.Y)<16))
                        window.Location=Cascade(bounds,work,windows.ConvertAll(w=>w.Bounds));
                }
                if (previous != null) previous.Apply(window);
                if (placement != null) Position(window, placement);
                if (placement==null ? InGroup(document) : placement.Visible) window.Show();
                if (placement != null && placement.Transparent) window.PassThrough = true;
                windows.Add(window);
                UpdateMenu();
            }
            catch
            {
                window.Retained = previous != null;
                window.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            disposing = true;
            foreach(var pin in live.ToArray())pin.Close();
            foreach (var window in windows.ToArray()) { window.Close(); window.Dispose(); }
            foreach (var item in closed) item.Document.Dispose();
            closed.Clear();
        }
    }

    internal sealed partial class PinWindow : Form
    {
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        internal PinDocument Document;
        internal double Zoom { get; private set; }
        Point drag;
        readonly ToolStripMenuItem freeze = new ToolStripMenuItem("锁定位置") { CheckOnClick = true };
        readonly ToolStripMenuItem top = new ToolStripMenuItem("置顶") { Checked = true, CheckOnClick = true };
        internal bool Locked { get { return freeze.Checked; } set { freeze.Checked = value; } }
        internal bool Pinned { get { return top.Checked; } set { top.Checked = value; } }
        internal bool Retained;
        internal bool DestroyPermanently;

        readonly string saveFolder;
        readonly ToolTip saveHint=new ToolTip();

        internal string SavePinQuick()
        {
            return ImageFiles.QuickSave(Document.Image,saveFolder,DateTime.Now);
        }

        void SavePin(bool quick)
        {
            try
            {
                if (quick)
                {
                    string saved=SavePinQuick();
                    saveHint.Show("已保存到 "+saved,this,6,6,3000);
                }
                else
                {
                    // Snapshot before the file dialog so playback cannot change the exported frame.
                    using (var snapshot=(Bitmap)Document.Image.Clone())
                        ImageFiles.SaveAs(this,saveFolder,delegate { return (Bitmap)snapshot.Clone(); },null,null);
                }
            }
            catch (Exception ex) { MessageBox.Show(this,ex.Message,"贴图保存失败"); }
        }

        internal PinWindow(PinDocument document,string folder=null)
        {
            saveFolder=folder ?? AppStorage.Root;
            Document = document;
            AttachAnimation();
            AttachTextSelection();
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            DoubleBuffered = true;
            TopMost = true;
            Bounds = document.Area;
            Zoom = 1;

            top.CheckedChanged += delegate { TopMost = top.Checked; };


            if(document.SourceFile!=null)
            {
                menu.Items.Add("复制文件路径",null,delegate {
                    try { Clipboard.SetText(Document.SourceFile); }
                    catch { MessageBox.Show(this,"无法写入剪贴板。"); }
                });
                menu.Items.Add("在文件夹中定位",null,delegate {
                    if(!System.IO.File.Exists(Document.SourceFile))
                    { MessageBox.Show(this,"文件已移动、删除或无法访问。"); return; }
                    try
                    {
                        string explorer=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
                        System.Diagnostics.Process.Start(explorer,"/select,\""+Document.SourceFile+"\"");
                    }
                    catch { MessageBox.Show(this,"无法定位文件。"); }
                });
            }
            if(document.SourceText!=null)menu.Items.Add("复制原文",null,delegate {
                try { Clipboard.SetText(Document.SourceText); }
                catch { MessageBox.Show(this,"无法写入剪贴板。"); }
            });
            menu.Items.Add("识别二维码或条码", null, delegate { BarcodeWindow.Show(this, Document.Image); });
            menu.Items.Add("文字识别", null, delegate { OcrWindow.ShowResult(this, Document.Image, false); });
            menu.Items.Add("编辑标注 (Space)", null, delegate { Edit(); });
            menu.Items.Add("复制原尺寸图片", null, delegate {
                if (!ClipboardImage.Set(Document.Image, Handle)) MessageBox.Show("剪贴板暂时不可用");
            });
            string frame=document.Animation==null ? "" : "当前帧";
            menu.Items.Add("快速保存"+frame,null,delegate { SavePin(true); });
            menu.Items.Add("另存"+frame+"为…",null,delegate { SavePin(false); });
            menu.Items.Add("恢复原尺寸", null, delegate { ResizeAt(1, Point.Empty); });
            AttachViewMenu();
            menu.Items.Add(top);
            menu.Items.Add(freeze);
            menu.Items.Add("鼠标穿透（从托盘解除）", null, delegate { PassThrough = true; });
            menu.Items.Add("销毁…", null, delegate {
                if (MessageBox.Show(this, "销毁后无法从最近关闭中恢复。继续吗？", "销毁贴图",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                DestroyPermanently = true;
                Close();
            });
            menu.Items.Add("关闭", null, delegate { Close(); });
            ContextMenuStrip = menu;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint color, byte alpha, uint flags);

        bool passThrough;
        internal bool PassThrough
        {
            get { return passThrough; }
            set
            {
                if (passThrough == value) return;
                if (value) ResetPinSelection(false);
                passThrough = value;
                UpdateStyles();
                if (value && !SetLayeredWindowAttributes(Handle, 0, (byte)Math.Round(Opacity * 255), 2))
                {
                    passThrough = false;
                    UpdateStyles();
                    throw new InvalidOperationException("系统无法启用鼠标穿透。");
                }
                Invalidate();
            }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                if (passThrough) parameters.ExStyle |= 0x80000 | 0x20; // WS_EX_LAYERED | WS_EX_TRANSPARENT
                return parameters;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; } // WM_MOUSEACTIVATE / MA_NOACTIVATE
            base.WndProc(ref m);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        internal void ResizeAt(double scale, Point anchor,bool exact=false)
        {
            if (Locked) return;
            if (!exact) scale=Math.Max(ViewOptions.MinPercent/100.0,Math.Min(ViewOptions.MaxPercent/100.0,scale));
            scale=Math.Max(1.0/32000,Math.Min(8,scale));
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
            if (e.Button!=MouseButtons.Left) return;
            drag=e.Location;
            if (firstLetter>=0 && CopyBounds().Contains(e.Location)) { pressingCopy=true; return; }
            firstLetter=(ModifierKeys&Keys.Alt)!=0 ? -1 : PinHit(e.Location,false);
            lastLetter=firstLetter;
            selectingLetters=firstLetter>=0;
            copyCaption="复制文字";
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (pressingCopy) return;
            if (selectingLetters)
            {
                int end=PinHit(e.Location,true);
                if (end>=0 && lastLetter!=end) { lastLetter=end; Invalidate(); }
                return;
            }
            if (e.Button==MouseButtons.None)
                Cursor=firstLetter>=0 && CopyBounds().Contains(e.Location) ? Cursors.Hand :
                    PinHit(e.Location,false)>=0 && (ModifierKeys&Keys.Alt)==0 ? Cursors.IBeam : Cursors.Default;
            if (!Locked && Capture && e.Button == MouseButtons.Left)
                Location = new Point(Left + e.X - drag.X, Top + e.Y - drag.Y);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            AdjustWheel(e.Delta,e.Location,ModifierKeys);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (e.Button!=MouseButtons.Left || pressingCopy) return;
            if (ViewOptions.FitOnDoubleClick) FitPin(Screen.FromRectangle(Bounds).WorkingArea);
            else ResizeAt(1,e.Location);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (ClientSize == Document.Image.Size) e.Graphics.DrawImageUnscaled(Document.Image, 0, 0);
            else
            {
                e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                e.Graphics.DrawImage(Document.Image, ClientRectangle);
            }
            PaintPinSelection(e.Graphics);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                ResetPinSelection(true);
                if(animationClock!=null)animationClock.Dispose();
                saveHint.Dispose();
                menu.Dispose();
                if (!Retained) Document.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed class FormulaWindow : Form
    {
        readonly FormulaEngine engine;
        readonly Bitmap source;
        readonly Action<PinDocument> pin;
        readonly PictureBox preview=Picture();
        readonly Label status=new Label { Dock=DockStyle.Bottom,Height=32,TextAlign=ContentAlignment.MiddleLeft };
        internal readonly TextBox Latex=new TextBox { Dock=DockStyle.Fill,Multiline=true,ScrollBars=ScrollBars.Vertical,
            AcceptsReturn=true,MaxLength=8192,AccessibleName="LaTeX" };
        readonly Button read=new Button { Text="识别公式",AutoSize=true };
        internal readonly Button UpdatePreview=new Button { Text="更新预览",AutoSize=true };
        internal readonly Button PinResult=new Button { Text="贴图",AutoSize=true,Enabled=false };
        readonly Button copy=new Button { Text="复制 LaTeX",AutoSize=true };
        readonly Button copyImage=new Button { Text="复制图片",AutoSize=true,Enabled=false };
        readonly Button cancel=new Button { Text="取消处理",AutoSize=true,Enabled=false };
        CancellationTokenSource pending;
        bool closing,shown,allowClose;
        bool closeQueued;
        internal bool ClosingRequested { get { return closing; } }

        // WM_CLOSE can arrive inside creation of a child HWND. Wait for a later
        // UI turn, after Show and after the worker has released its input image.
        void RequestClose()
        {
            if(closing || IsDisposed || Disposing)return;
            closing=true;
            if(pending!=null)pending.Cancel();
            QueueClose();
        }

        void QueueClose()
        {
            if(!closing || !shown || Busy || closeQueued || !IsHandleCreated || IsDisposed || Disposing)return;
            closeQueued=true;
            BeginInvoke(new Action(delegate {
                if(IsDisposed || Disposing)return;
                allowClose=true;
                if(Modal)DialogResult=DialogResult.Cancel;
                else Close();
            }));
        }
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x10 && !allowClose) { RequestClose(); return; }
            base.WndProc(ref m);
        }
        internal bool Busy { get { return pending!=null; } }
        internal bool HasPreview { get { return preview.Image!=null; } }

        static PictureBox Picture()
        {
            return new PictureBox { Dock=DockStyle.Fill,BackColor=Color.White,SizeMode=PictureBoxSizeMode.Zoom };
        }

        internal FormulaWindow(Bitmap input,Action<PinDocument> deliver,FormulaEngine provider=null)
        {
            source=input;
            pin=deliver;
            engine=provider??new FormulaEngine();
            Text=source==null?"QuickShot · LaTeX 贴图":"QuickShot · 本地公式识别";
            Size=new Size(920,560);
            MinimumSize=new Size(520,360);
            StartPosition=FormStartPosition.CenterParent;
            Padding=new Padding(10);
            var layout=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=2 };
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,65));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,35));
            if(source!=null)
            {
                var split=new SplitContainer { Width=890,SplitterDistance=440,Dock=DockStyle.Fill };
                var original=Picture();
                original.Image=source;
                original.AccessibleName="原图";
                split.Panel1.Controls.Add(original);
                split.Panel2.Controls.Add(preview);
                layout.Controls.Add(split,0,0);
            }
            else layout.Controls.Add(preview,0,0);
            preview.AccessibleName="排版预览";
            layout.Controls.Add(Latex,0,1);
            var bar=new FlowLayoutPanel { Dock=DockStyle.Top,AutoSize=true };
            bar.Controls.AddRange(new Control[]{read,UpdatePreview,copy,copyImage,PinResult,cancel});
            Controls.Add(layout);
            Controls.Add(status);
            Controls.Add(bar);
            PinResult.Visible=pin!=null;
            read.Visible=source!=null;
            read.Click+=delegate {
                if(Latex.TextLength==0 || MessageBox.Show(this,"重新识别将替换当前公式，是否继续？","公式识别",
                    MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes)Run(true);
            };
            UpdatePreview.Click+=delegate { Run(false); };
            Latex.TextChanged+=delegate { ClearPreview(); status.Text="按 Ctrl+Enter 更新预览。"; };
            Latex.KeyDown+=delegate(object sender,KeyEventArgs e) {
                if(e.Control && e.KeyCode==Keys.Enter) { e.SuppressKeyPress=true; Run(false); }
            };
            copy.Click+=delegate {
                try { if(Latex.TextLength>0)Clipboard.SetText(Latex.Text); }
                catch { status.Text="无法写入剪贴板。"; }
            };
            copyImage.Click+=delegate {
                if(HasPreview && !ClipboardImage.Set((Bitmap)preview.Image,Handle))status.Text="无法写入剪贴板。";
            };
            PinResult.Click+=delegate {
                if(!HasPreview || pin==null)return;
                var image=new Bitmap(preview.Image);
                var work=Screen.FromControl(this).WorkingArea;
                var location=new Point(work.Left+Math.Max(0,(work.Width-image.Width)/2),
                    work.Top+Math.Max(0,(work.Height-image.Height)/2));
                var doc=new PinDocument(image,new Rectangle(location,image.Size),null,null) {
                    Sensitive=true,SourceText=Latex.Text };
                try { pin(doc); }
                catch { doc.Dispose(); status.Text="无法创建贴图。"; return; }
                Close();
            };
            cancel.Click+=delegate { if(pending!=null)pending.Cancel(); };
            FormClosing+=delegate(object sender,FormClosingEventArgs e) {
                if(!allowClose && (Busy || !shown)) { e.Cancel=true; RequestClose(); }
            };
            Shown+=delegate {
                shown=true;
                if(closing) { QueueClose(); return; }
                if(IsDisposed || Disposing)return;
                if(!engine.Available)status.Text="未安装公式组件。请在程序目录运行 install-formula.ps1。";
                else if(source!=null)Run(true);
                else { status.Text="输入 LaTeX，按 Ctrl+Enter 预览。"; Latex.Focus(); }
            };
        }

        void ClearPreview()
        {
            var old=preview.Image;
            preview.Image=null;
            if(old!=null)old.Dispose();
            PinResult.Enabled=copyImage.Enabled=false;
        }

        void Run(bool recognize)
        {
            if(Busy || closing || IsDisposed || Disposing)return;
            ClearPreview();
            Bitmap snapshot=null;
            if(recognize)
            {
                if((long)source.Width*source.Height>16000000) { status.Text="请缩小公式选区。"; return; }
                try { snapshot=(Bitmap)source.Clone(); }
                catch(Exception ex) { status.Text=ex.Message; return; }
            }
            var request=new CancellationTokenSource();
            pending=request;
            var token=request.Token;
            string expression=Latex.Text;
            read.Enabled=UpdatePreview.Enabled=false;
            Latex.ReadOnly=cancel.Enabled=true;
            status.Text=recognize?"正在本机识别公式…":"正在排版…";
            // Do not rely on an ambient SynchronizationContext. A host using
            // DoEvents may have no WinForms context when this command runs.
            Task.Run(delegate {
                Bitmap rendered=null;
                string recognized=null,error=null;
                try
                {
                    if(recognize)using(snapshot)recognized=engine.Read(snapshot,token);
                    token.ThrowIfCancellationRequested();
                    rendered=engine.Render(recognized??expression,token);
                }
                catch(OperationCanceledException) {}
                catch(Exception ex) { error=ex.Message; }
                try
                {
                    BeginInvoke(new Action(delegate {
                        try
                        {
                            if(closing || IsDisposed || Disposing || pending!=request)return;
                            if(token.IsCancellationRequested) { status.Text="已取消"; return; }
                            if(recognized!=null)Latex.Text=recognized;
                            if(error!=null) { status.Text=error; return; }
                            preview.Image=rendered;
                            rendered=null;
                            status.Text=recognize?"请对照原图核对符号和上下标。":"预览已更新。";
                        }
                        finally
                        {
                            if(rendered!=null)rendered.Dispose();
                            if(!closing && !IsDisposed && !Disposing)
                            {
                                read.Enabled=UpdatePreview.Enabled=true;
                                Latex.ReadOnly=cancel.Enabled=false;
                                PinResult.Enabled=copyImage.Enabled=HasPreview;
                            }
                            request.Dispose();
                            pending=null;
                            QueueClose();
                        }
                    }));
                }
                catch(InvalidOperationException)
                {
                    if(rendered!=null)rendered.Dispose();
                    request.Dispose();
                }
            });
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing && !IsDisposed)
            {
                closing=true;

                if(pending!=null)pending.Cancel();
                var old=preview.Image;
                if(old!=null)old.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

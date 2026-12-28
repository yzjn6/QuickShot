using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class OcrWindow : Form
    {
        readonly Bitmap image;
        readonly PictureBox preview = new PictureBox { Dock=DockStyle.Fill, SizeMode=PictureBoxSizeMode.Zoom, BackColor=Color.FromArgb(38,40,44) };
        readonly ComboBox language = new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList, Width=118 };
        readonly RichTextBox output = new RichTextBox { Dock=DockStyle.Fill, DetectUrls=false, HideSelection=false, WordWrap=false };
        readonly TextBox search = new TextBox { Width=128 };
        readonly Label status = new Label { Dock=DockStyle.Bottom, Height=26, TextAlign=ContentAlignment.MiddleLeft };
        readonly FlowLayoutPanel actions = new FlowLayoutPanel { Dock=DockStyle.Top, AutoSize=true, Padding=new Padding(5) };
        readonly Button run;
        List<RecognizedLine> lines = new List<RecognizedLine>();
        CancellationTokenSource cancel;
        List<RecognizedLine> displayed=new List<RecognizedLine>();
        Task<List<RecognizedLine>> initialScan;
        bool closing;
        readonly bool quick;
        internal Action<PinDocument> FormulaPin;

        internal OcrWindow(Bitmap source, bool quickCopy)
        {
            ReaderStyle.Window(this);
            image = source;
            output.Font=new Font("Microsoft YaHei UI",12f);
            output.BorderStyle=BorderStyle.None;
            output.BackColor=Theme.Bg;
            output.ForeColor=Theme.Icon;
            output.WordWrap=true;
            status.Height=36;
            status.Padding=new Padding(14,0,0,0);
            actions.Padding=new Padding(10,9,10,9);
            language.FlatStyle=FlatStyle.Flat;
            language.Width=145;
            language.Margin=new Padding(3,6,8,0);
            search.Margin=new Padding(12,6,3,0);
            search.AccessibleName="查找文字";
            search.KeyDown+=delegate(object sender,KeyEventArgs e) {
                if (e.KeyCode==Keys.Enter) { e.SuppressKeyPress=true; FindNext(); }
            };
            quick = quickCopy;
            Text = "QuickShot · 本地文字识别";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(1120,700);
            MinimumSize = new Size(590,360);
            var split = new SplitContainer { Dock=DockStyle.Fill, Width=980, SplitterDistance=490 };
            split.SplitterWidth=6;
            split.Panel2.Padding=new Padding(18,14,16,10);
            split.Panel1.Controls.Add(preview);
            split.Panel2.Controls.Add(output);
            Controls.Add(split);
            Controls.Add(status);
            Controls.Add(actions);
            preview.AccessibleDescription="滚轮缩放，按住右键平移，双击右键还原";
            var hint=new ToolTip();
            hint.SetToolTip(preview,preview.AccessibleDescription);
            Disposed+=delegate { hint.Dispose(); };
            preview.Paint+=delegate(object sender,PaintEventArgs e) {
                var area=Box(new Rectangle(Point.Empty,image.Size));
                if(area.Width>0 && area.Height>0)e.Graphics.DrawImage(image,area);
            };
            preview.MouseWheel+=PreviewWheel;
            preview.Resize+=delegate { ClampPan(); preview.Invalidate(); };
            preview.Paint += Highlight;
            preview.MouseDown+=PreviewDown;
            preview.MouseMove+=PreviewMove;
            preview.MouseUp+=PreviewUp;
            preview.MouseCaptureChanged+=delegate { if (!preview.Capture) { anchor=-1; panning=false; } };
            output.TextChanged+=TextEdited;
            actions.Controls.Add(language);
            run = Add("识别", delegate { if (cancel != null) cancel.Cancel(); else Start(); });
            var copy=Add("复制全部", delegate { Copy(output.SelectionLength>0 ? output.SelectedText : output.Text); });
            ReaderStyle.Action(copy,true);
            output.SelectionChanged+=delegate {
                copy.Text=output.SelectionLength>0?"复制选中":"复制全部";
                preview.Invalidate();
            };
            review=Add("核对",NextCandidate);
            review.ForeColor=Theme.Blue;
            review.Visible=false;
            Add("保存 TXT", Save);
            Add("公式",delegate {
                if(cancel!=null) { status.Text="请等待识别完成或先停止当前任务。"; return; }
                using(var dialog=new FormulaWindow(image,FormulaPin))dialog.ShowDialog(this);
            });
            Add("翻译",delegate {
                using(var dialog=new TranslationWindow(output.SelectionLength>0?output.SelectedText:output.Text))
                    dialog.ShowDialog(this);
            });
            Add("文档",delegate { Analyze(true); });
            Add("表格",delegate { Analyze(false); });
            actions.Controls.Add(search);
            Add("查找", FindNext);
            KeyPreview=true;
            KeyDown+=delegate(object sender,KeyEventArgs e) {
                if (e.KeyData==Keys.F8 && uncertain.Count>0) { e.SuppressKeyPress=true; NextCandidate(); }
                if (e.KeyCode==Keys.Escape) { e.SuppressKeyPress=true; Close(); }
                if (e.Control && e.KeyCode==Keys.F) { e.SuppressKeyPress=true; search.Focus(); search.SelectAll(); }
            };
            Shown += delegate {
                try
                {
                    if (ScreenOcr.Available) language.Items.Add(ScreenOcr.Auto);
                    foreach (var tag in LocalOcr.Languages()) language.Items.Add(tag);
                    if (language.Items.Count == 0) { status.Text="请在 Windows 语言设置中安装文字识别包。"; run.Enabled=false; return; }
                    language.SelectedIndex=0;
                    Start();
                }
                catch (Exception ex) { status.Text=ex.Message; }
            };
            FormClosing += delegate(object sender, FormClosingEventArgs e) {
                if (cancel != null) { closing=true; e.Cancel=true; cancel.Cancel(); }
            };
        }

        Button Add(string text, Action action)
        {
            var button = new Button { Text=text, AutoSize=true, Height=27, Width=64 };
            ReaderStyle.Action(button,false);
            button.Click += delegate { try { action(); } catch (Exception ex) { status.Text=ex.Message; } };
            actions.Controls.Add(button);
            return button;
        }

        internal static bool ShowResult(Form owner, Bitmap image, bool quick)
        {
            bool recognized;
            return ShowResult(owner,image,quick,out recognized);
        }

        internal static bool ShowResult(Form owner, Bitmap image, bool quick,out bool recognized,Action<string> index=null)
        {
            using (var window = new OcrWindow(image,quick))
            {
                var capture=owner as CaptureForm;
                if(capture!=null)
                {
                    window.FormulaPin=capture.Pin;
                    window.initialScan=capture.PendingText();
                }
                bool copied=window.ShowDialog(owner)==DialogResult.OK;
                recognized=window.lines.Count>0;
                if (recognized && index!=null) index(window.output.Text);
                return copied;
            }
        }

        async void Analyze(bool document)
        {
            if(cancel!=null)return;
            if((long)image.Width*image.Height>32000000) { status.Text="请框选较小的识别范围。"; return; }
            if(!synchronized && previousText!=recognizedText &&
                MessageBox.Show(this,"增删内容后无法逐字匹配原图。继续用原始识别结果分析版面吗？当前校对文字仍会保留。",
                    "版面分析",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
            var input=CorrectedLines();
            var previous=status.Text;
            cancel=new CancellationTokenSource();
            var token=cancel.Token;
            run.Text="取消";
            language.Enabled=false;
            status.Text=document?"正在分析文档…":"正在分析表格…";
            try
            {
                var pictures=new DocumentPictures();
                string markdown=null;
                List<TableLayout> grids=null;
                using(var snapshot=(Bitmap)image.Clone())
                    await Task.Run(delegate {
                        if(document)markdown=DocumentMarkdown.Read(snapshot,input,pictures,token);
                        else
                        {
                            grids=TableLayout.Grids(snapshot,input,null,token);
                            if(grids.Count==0)grids.Add(TableLayout.Read(snapshot,input,token));
                        }
                    },token);
                token.ThrowIfCancellationRequested();
                status.Text=previous;
                using(Form editor=document?(Form)new DocumentWindow(image,markdown,pictures):new TableWindow(image,grids))
                    editor.ShowDialog(this);
            }
            catch(OperationCanceledException) { status.Text="已取消版面分析"; }
            catch(Exception ex) { status.Text=ex.Message; }
            finally
            {
                cancel.Dispose();
                cancel=null;
                language.Enabled=true;
                run.Text="重新识别";
                if(closing)Close();
            }
        }

        async void Start()
        {
            if (cancel != null || language.SelectedIndex < 0) return;
            if(previousText!=recognizedText && MessageBox.Show(this,"重新识别将替换校对过的文字，继续吗？",
                "重新识别",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
            string tag = language.Text;
            cancel = new CancellationTokenSource();
            var token = cancel.Token;
            run.Text="取消";
            language.Enabled=false;
            output.ReadOnly=true;
            status.Text="正在本地识别…";
            bool copied=false;
            // The worker owns its copy so GDI+ never paints and decodes the same bitmap concurrently.
            try
            {
                var shared=initialScan;
                initialScan=null;
                List<RecognizedLine> ready=null;
                if (shared!=null)
                {
                    var stop=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    using (token.Register(delegate { stop.TrySetResult(true); }))
                        await Task.WhenAny(shared,stop.Task);
                    token.ThrowIfCancellationRequested();
                    ready=await shared;
                }
                if (ready!=null) lines=ready;
                else
                {
                    using (var input = (Bitmap)image.Clone())
                        lines = await Task.Run(delegate { return ScreenOcr.Read(input,tag,token); });
                }
                token.ThrowIfCancellationRequested();
                displayed=TextLayout.Rows(lines);
                output.Lines = displayed.ConvertAll(line => line.Text).ToArray();
                selectionMap=new ImageText(lines);
                synchronized=output.Text==string.Join("\n",displayed.ConvertAll(line=>line.Text));
                preview.Invalidate();
                FindCandidates();
                status.Text = lines.Count == 0 ? "没有识别到文字，可更换语言后重试。" : displayed.FindAll(row=>!row.Bounds.IsEmpty).Count + " 行"+(uncertain.Count>0?" · 可逐个核对低置信度文字":"");
                if (tag==ScreenOcr.Auto && lines.Count>0)
                    status.Text+=lines.Exists(line=>line.Confidence.HasValue)
                        ? " · 本地增强" : " · 已用系统识别，可重新识别";
                if (quick && lines.Count > 0) { Copy(output.Text); copied=true; }
            }
            catch (OperationCanceledException) { status.Text="已取消"; }
            catch (Exception ex) { status.Text="识别失败：" + ex.Message; }
            finally
            {
                cancel.Dispose();
                cancel=null;
                language.Enabled=true;
                output.ReadOnly=false;
                run.Text="重新识别";
            }
            if (copied) DialogResult=DialogResult.OK;
            if (closing || copied) Close();
        }

        float zoomFactor=1;
        PointF pan;
        Point previous;
        bool panning;

        void ClampPan()
        {
            var area=Box(new Rectangle(Point.Empty,image.Size));
            float x=Math.Max(0,(area.Width-preview.Width)/2);
            float y=Math.Max(0,(area.Height-preview.Height)/2);
            pan=new PointF(Math.Max(-x,Math.Min(x,pan.X)),Math.Max(-y,Math.Min(y,pan.Y)));
        }

        void PreviewWheel(object sender,MouseEventArgs e)
        {
            if(panning || anchor>=0)return;
            float next=Math.Max(1,Math.Min(16,zoomFactor*(float)Math.Pow(1.25,e.Delta/120.0)));
            float ratio=next/zoomFactor;
            pan.X=pan.X*ratio+(1-ratio)*(e.X-preview.Width/2f);
            pan.Y=pan.Y*ratio+(1-ratio)*(e.Y-preview.Height/2f);
            zoomFactor=next;
            ClampPan();
            preview.Invalidate();
            var wheel=e as HandledMouseEventArgs;
            if(wheel!=null)wheel.Handled=true;
        }

        RectangleF Box(Rectangle bounds)
        {
            float scale = zoomFactor*Math.Min((float)preview.ClientSize.Width/image.Width,(float)preview.ClientSize.Height/image.Height);
            return new RectangleF(pan.X+(preview.Width-image.Width*scale)/2 + bounds.X*scale,
                pan.Y+(preview.Height-image.Height*scale)/2 + bounds.Y*scale, bounds.Width*scale, bounds.Height*scale);
        }

        void Highlight(object sender, PaintEventArgs e)
        {
            if (output.SelectionLength==0 || HighlightCandidate(e.Graphics)) return;
            if (synchronized && selectionMap!=null)
            {
                selectionMap.HighlightOffsets(e.Graphics,output.SelectionStart,output.SelectionLength,Box);
                return;
            }
            if(!matchingRows)return;
            string text=output.Text;
            int first=0,last=0;
            for (int i=0;i<Math.Min(text.Length,output.SelectionStart+output.SelectionLength-1);i++)
                if (text[i]=='\n') { last++; if (i<output.SelectionStart) first++; }
            using (var fill = new SolidBrush(Color.FromArgb(48,50,145,255)))
            using (var pen = new Pen(Color.DodgerBlue))
                for (int i=Math.Max(0,first); i<=last && i<displayed.Count; i++)
                {
                    if (displayed[i].Bounds.IsEmpty) continue;
                    RectangleF box = Box(displayed[i].Bounds);
                    e.Graphics.FillRectangle(fill,box);
                    e.Graphics.DrawRectangle(pen,box.X,box.Y,box.Width,box.Height);
                }
        }

        ImageText selectionMap;
        int anchor=-1;
        bool synchronized;

        int Letter(Point point,bool nearest)
        {
            if (!synchronized || selectionMap==null || cancel!=null) return -1;
            var area=Box(new Rectangle(Point.Empty,image.Size));
            if (area.Width<=0 || area.Height<=0) return -1;
            return selectionMap.Hit(new Point((int)Math.Floor((point.X-area.X)*image.Width/area.Width),
                (int)Math.Floor((point.Y-area.Y)*image.Height/area.Height)),nearest);
        }

        void PreviewDown(object sender,MouseEventArgs e)
        {
            if(e.Button==MouseButtons.Right && anchor<0)
            {
                if(e.Clicks>1) { zoomFactor=1; pan=PointF.Empty; preview.Invalidate(); }
                else if(zoomFactor>1) { previous=e.Location; panning=true; preview.Capture=true; preview.Cursor=Cursors.SizeAll; }
                return;
            }
            if (panning || e.Button!=MouseButtons.Left || cancel!=null) return;
            anchor=e.Clicks>1 ? -1 : Letter(e.Location,false);
            if (anchor<0) { SelectLine(sender,e); return; }
            preview.Capture=true;
            PreviewMove(sender,e);
        }

        void PreviewMove(object sender,MouseEventArgs e)
        {
            if(panning)
            {
                pan.X+=e.X-previous.X;
                pan.Y+=e.Y-previous.Y;
                previous=e.Location;
                ClampPan();
                preview.Invalidate();
                return;
            }
            int end=Letter(e.Location,anchor>=0);
            preview.Cursor=end<0 ? Cursors.Default : Cursors.IBeam;
            if (end<0 || anchor<0) return;
            int start=selectionMap.StartOffset(Math.Min(anchor,end));
            int length=selectionMap.EndOffset(Math.Max(anchor,end))-start;
            if (output.SelectionStart==start && output.SelectionLength==length) return;
            output.Select(start,length);
            output.ScrollToCaret();
        }

        void PreviewUp(object sender,MouseEventArgs e)
        {
            if(panning && e.Button==MouseButtons.Right)
            {
                panning=false;
                preview.Capture=false;
                preview.Cursor=Cursors.Default;
                return;
            }
            if (anchor<0 || e.Button!=MouseButtons.Left) return;
            PreviewMove(sender,e);
            anchor=-1;
            preview.Capture=false;
            output.Focus();
        }

        void SelectLine(object sender, MouseEventArgs e)
        {
            if(!matchingRows)return;
            for (int i=0; i<displayed.Count; i++)
            {
                if (!Box(displayed[i].Bounds).Contains(e.Location)) continue;
                var rows=output.Lines;
                if (i>=rows.Length) return;
                int first=i,last=i;
                if (e.Clicks>1)
                {
                    while (first>0 && rows[first-1].Length!=0) first--;
                    while (last+1<rows.Length && rows[last+1].Length!=0) last++;
                }
                int start=0,length=0;
                for (int j=0;j<first;j++) start+=rows[j].Length+1;
                for (int j=first;j<=last;j++) length+=rows[j].Length+(j==last?0:1);
                output.Select(start,length);
                output.ScrollToCaret();
                output.Focus();
                return;
            }
        }

        void Copy(string text)
        {
            if (string.IsNullOrEmpty(text)) { status.Text="没有可复制的文字"; return; }
            Clipboard.SetText(text.Replace("\r\n","\n").Replace("\n","\r\n"));
            status.Text="已复制";
        }

        void FindNext()
        {
            if (search.Text.Length == 0) return;
            int start = output.SelectionStart + output.SelectionLength;
            if (output.Find(search.Text,start,RichTextBoxFinds.None) < 0 &&
                output.Find(search.Text,0,RichTextBoxFinds.None) < 0) status.Text="未找到";
            else output.ScrollToCaret();
        }

        void Save()
        {
            if (output.TextLength == 0) return;
            using (var dialog = new SaveFileDialog { Filter="文本文件|*.txt", RestoreDirectory=true, FileName="QuickShot.txt" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string temp=dialog.FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
                try
                {
                    File.WriteAllLines(temp,output.Lines,new UTF8Encoding(true));
                    if (File.Exists(dialog.FileName)) File.Replace(temp,dialog.FileName,null);
                    else File.Move(temp,dialog.FileName);
                    status.Text=dialog.FileName;
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
        }
    }
}

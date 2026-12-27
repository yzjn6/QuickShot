using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed class RedactionPlan
    {
        internal sealed class Candidate
        {
            internal Rectangle Area;
            internal string Category;
            internal int Group;
            internal bool Enabled=true;
        }
        readonly Dictionary<string,int> keys=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        readonly Rectangle bounds;
        internal readonly List<Candidate> Items=new List<Candidate>();
        static readonly Regex sensitive=new Regex(
            @"(?<mail>[\w.+-]{1,80}@[\w.-]{1,80}\.[A-Za-z]{2,15})|(?<phone>(?<!\d)(?:\+?86[- ]?)?1[3-9]\d[- ]?\d{4}[- ]?\d{4}(?!\d))|(?<account>(?:账号|帐号|账户|工号|account|user(?:name)?|id)\s*[:：=]?\s*[\w.-]{3,64})|(?<number>(?<!\d)\d{8,22}[Xx]?(?!\d))",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(300));

        internal RedactionPlan(Size size) { bounds=new Rectangle(Point.Empty,size); }

        void Add(Rectangle area,string category,string value)
        {
            area=Rectangle.Intersect(bounds,area);
            if (area.Width<1 || area.Height<1) return;
            int group;
            if (!keys.TryGetValue(value,out group)) keys.Add(value,group=keys.Count+1);
            Items.Add(new Candidate { Area=area,Category=category,Group=group });
        }

        internal void AddText(IEnumerable<RecognizedLine> lines)
        {
            foreach (var line in lines)
            {
                foreach (Match match in sensitive.Matches(line.Text))
                {
                    string category=match.Groups["mail"].Success?"邮箱":match.Groups["phone"].Success?"手机号":"账号或编号";
                    string value=Regex.Replace(match.Value,@"^(?:账号|帐号|账户|工号|account|user(?:name)?|id)\s*[:：=]?\s*","",RegexOptions.IgnoreCase);
                    if (category=="手机号") { value=Regex.Replace(value,@"[- ]",""); value=value.Substring(value.Length-11); }
                    // The available OCR box is line-level. Cover the full line rather than guessing glyph widths.
                    Add(Rectangle.Inflate(line.Bounds,5,4),category,"text:"+value);
                }
            }
        }

        internal void AddCodes(BarcodeWindow.Code[] codes)
        {
            foreach (var code in codes)
            {
                if (code.Bounds.IsEmpty) continue;
                Rectangle rect=Rectangle.Ceiling(code.Bounds);
                int margin=Math.Max(10,Math.Max(rect.Width,rect.Height)/3);
                // Linear decoders return only one scan line. Cover the entire
                // perpendicular axis so another scan line cannot reveal the value.
                Rectangle area=Rectangle.Inflate(rect,margin,margin);
                if (rect.Height==1) { area.Y=0; area.Height=bounds.Height; }
                if (rect.Width==1) { area.X=0; area.Width=bounds.Width; }
                Add(area,"条码","code:"+code.Text);
            }
        }

        internal void AddManual(Rectangle rect) { Add(rect,"手动",Guid.NewGuid().ToString("N")); }

        internal void Toggle(Candidate item,bool linked)
        {
            bool next=!item.Enabled;
            foreach (var candidate in Items)
                if (candidate==item || (linked && candidate.Group==item.Group)) candidate.Enabled=next;
        }

        internal Bitmap Flatten(Bitmap source)
        {
            var output=new Bitmap(source.Width,source.Height,PixelFormat.Format32bppArgb);
            using (var g=Graphics.FromImage(output))
            {
                g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                g.DrawImageUnscaled(source,0,0);
                foreach (var item in Items) if (item.Enabled) g.FillRectangle(Brushes.Black,item.Area);
            }
            return output;
        }
    }

    internal sealed class RedactionWindow : Form
    {
        readonly PictureBox picture=new PictureBox { Cursor=Cursors.Cross };
        readonly Label status=new Label { Height=30,Dock=DockStyle.Bottom,Padding=new Padding(6,5,0,0) };
        readonly CheckBox linked=new CheckBox { Text="相同值联动",Checked=true,AutoSize=true };
        readonly CheckBox reveal=new CheckBox { Text="查看原文",AutoSize=true };
        readonly Bitmap source;
        RedactionPlan plan;
        readonly Button copy,save;
        Point origin;
        Rectangle selection;
        CancellationTokenSource cancel;
        bool closing;

        Point ToSource(Point p)
        {
            return new Point(Math.Max(0,Math.Min(source.Width-1,(int)(p.X*(double)source.Width/picture.Width))),
                Math.Max(0,Math.Min(source.Height-1,(int)(p.Y*(double)source.Height/picture.Height))));
        }

        internal RedactionWindow(Bitmap image)
        {
            ReaderStyle.Window(this);
            source=image;
            plan=new RedactionPlan(source.Size);
            Size=new Size(1000,680);
            StartPosition=FormStartPosition.CenterScreen;
            Text="本地遮挡 · 单击切换候选，拖动补框";
            var viewport=new Panel { Dock=DockStyle.Fill,AutoScroll=true,BackColor=Color.FromArgb(45,48,52) };
            Action fit=delegate {
                float ratio=Math.Min(1f,Math.Min((float)viewport.ClientSize.Width/image.Width,
                    (float)viewport.ClientSize.Height/image.Height));
                picture.Size=new Size(Math.Max(1,(int)(image.Width*ratio)),Math.Max(1,(int)(image.Height*ratio)));
                picture.Location=new Point((viewport.Width-picture.Width)/2,(viewport.Height-picture.Height)/2);
                picture.Invalidate();
            };
            viewport.Resize+=delegate { fit(); };
            viewport.AutoScroll=false;
            fit();
            viewport.Controls.Add(picture);
            picture.Paint+=PaintResult;
            picture.MouseDown+=delegate(object sender,MouseEventArgs e) { origin=ToSource(e.Location); selection=Rectangle.Empty; };
            picture.MouseMove+=delegate(object sender,MouseEventArgs e) {
                if (cancel!=null || e.Button!=MouseButtons.Left) return;
                Point end=ToSource(e.Location);
                selection=Rectangle.FromLTRB(Math.Min(origin.X,end.X),Math.Min(origin.Y,end.Y),Math.Max(origin.X,end.X)+1,Math.Max(origin.Y,end.Y)+1);
                picture.Invalidate();
            };
            picture.MouseUp+=delegate(object sender,MouseEventArgs e) {
                if (cancel!=null || e.Button!=MouseButtons.Left) return;
                if (selection.Width>=3 && selection.Height>=3) plan.AddManual(selection);
                else
                {
                    var item=plan.Items.FindLast(c=>c.Area.Contains(ToSource(e.Location)));
                    if (item!=null) plan.Toggle(item,linked.Checked);
                }
                selection=Rectangle.Empty;
                picture.Invalidate();
            };
            var bar=new FlowLayoutPanel { Dock=DockStyle.Top,AutoSize=true,Padding=new Padding(6) };
            copy=new Button { Text="复制遮挡图",AutoSize=true,Enabled=false };
            save=new Button { Text="保存遮挡图…",AutoSize=true,Enabled=false };
            var close=new Button { Text="取消",AutoSize=true };
            ReaderStyle.Action(copy,true);
            ReaderStyle.Action(save,false);
            ReaderStyle.Action(close,false);
            linked.Margin=reveal.Margin=new Padding(10,9,12,0);
            close.Click+=delegate { Close(); };
            copy.Click+=delegate { Export(false); };
            save.Click+=delegate { Export(true); };
            reveal.CheckedChanged+=delegate { picture.Invalidate(); };
            bar.Controls.AddRange(new Control[] {linked,reveal,copy,save,close});
            Controls.Add(viewport); Controls.Add(status); Controls.Add(bar);
            Shown+=delegate { Detect(); };
            FormClosing+=delegate(object sender,FormClosingEventArgs e) {
                if (cancel!=null) { closing=true; cancel.Cancel(); e.Cancel=true; }
            };
        }

        async void Detect()
        {
            cancel=new CancellationTokenSource();
            var token=cancel.Token;
            status.Text="正在本地检测…";
            string warning="";
            try
            {
                RedactionPlan detected;
                using (var snapshot=(Bitmap)source.Clone())
                detected=await Task.Run(delegate {
                    var result=new RedactionPlan(snapshot.Size);
                    try
                    {
                        result.AddText(ScreenOcr.Read(snapshot,ScreenOcr.Auto,token));
                    }
                    catch (OperationCanceledException) { throw; }
                    catch { warning="文字识别失败。"; }
                    token.ThrowIfCancellationRequested();
                    try { result.AddCodes(BarcodeWindow.Decode(snapshot)); }
                    catch { warning+="条码检测失败。"; }
                    return result;
                });
                plan=detected;
                status.Text=warning+"检测到 "+plan.Items.Count+" 个候选，文字按整行遮挡。请核对并手动补漏。";
            }
            catch (OperationCanceledException) { }
            finally
            {
                cancel.Dispose(); cancel=null;
                copy.Enabled=save.Enabled=true;
                picture.Invalidate();
                if (closing) Close();
            }
        }

        void PaintResult(object sender,PaintEventArgs e)
        {
            e.Graphics.DrawImage(source,picture.ClientRectangle);
            if (cancel!=null) return;
            e.Graphics.ScaleTransform((float)picture.Width/source.Width,(float)picture.Height/source.Height);
            foreach (var item in plan.Items)
            {
                if (item.Enabled && !reveal.Checked) e.Graphics.FillRectangle(Brushes.Black,item.Area);
                e.Graphics.DrawRectangle(item.Enabled?Pens.OrangeRed:Pens.DimGray,item.Area);
            }
            if (!selection.IsEmpty) e.Graphics.DrawRectangle(Pens.DeepSkyBlue,selection);
        }

        void Export(bool disk)
        {
            if (!plan.Items.Exists(c=>c.Enabled)) { status.Text="请先选择要遮挡的区域。"; return; }
            try
            {
                using (var bitmap=plan.Flatten(source))
                {
                    if (disk)
                    {
                        using (var dialog=new SaveFileDialog { Filter="PNG 图片|*.png",FileName="QuickShot_Redacted.png",RestoreDirectory=true })
                        {
                            if (dialog.ShowDialog(this)!=DialogResult.OK) return;
                            ImageFiles.Save(bitmap,dialog.FileName,ImageFormat.Png,File.Exists(dialog.FileName));
                        }
                    }
                    else if (!ClipboardImage.Set(bitmap,Handle)) throw new IOException("剪贴板暂时不可用");
                }
                status.Text=disk?"已保存遮挡图":"已复制遮挡图";
            }
            catch (Exception ex) { status.Text=ex.Message; }
        }
    }
}

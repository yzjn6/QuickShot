using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed class ImageText
    {
        readonly List<int> offsets=new List<int>();
        readonly List<Rectangle> boxes = new List<Rectangle>();
        readonly List<string> chars = new List<string>(), gaps = new List<string>();
        internal ImageText(List<RecognizedLine> lines)
        {
            string prefix="";
            int lineStart=0;
            foreach (var line in TextLayout.Rows(lines))
            {
                prefix+=Environment.NewLine;
                int offset = 0;
                foreach (var word in line.Words ?? new List<RecognizedLine>{line})
                {
                    var box = word.Bounds;
                    var indices = StringInfo.ParseCombiningCharacters(word.Text);
                    int at = line.Text.IndexOf(word.Text, offset, StringComparison.Ordinal);
                    for (int i=0; i<indices.Length; i++)
                    {
                        int end = i+1<indices.Length ? indices[i+1] : word.Text.Length;
                        offsets.Add(lineStart+Math.Max(0,at)+indices[i]);
                        chars.Add(word.Text.Substring(indices[i],end-indices[i]));
                        gaps.Add(i!=0 ? "" : offset==0 ? prefix+line.Text.Substring(0,Math.Max(0,at)) :
                            at>offset ? line.Text.Substring(offset,at-offset) : "");
                        boxes.Add(Rectangle.FromLTRB(box.Left+box.Width*i/indices.Length,box.Top,
                            box.Left+box.Width*(i+1)/indices.Length,box.Bottom));
                    }
                    if (at>=0) offset = at+word.Text.Length;
                    prefix="";
                }
                lineStart+=line.Text.Length+1;
            }
        }

        internal int StartOffset(int index) { return offsets[index]; }
        internal int EndOffset(int index) { return offsets[index]+chars[index].Length; }

        internal void HighlightOffsets(Graphics g,int start,int length,Func<Rectangle,RectangleF> project)
        {
            using (var fill=new SolidBrush(Color.FromArgb(92,36,137,255)))
                for (int i=0;i<boxes.Count && offsets[i]<start+length;i++)
                    if (EndOffset(i)>start) g.FillRectangle(fill,project(boxes[i]));
        }

        internal int Hit(Point point, bool nearest)
        {
            int best=-1;
            double min=double.MaxValue;
            for (int i=0; i<boxes.Count; i++)
            {
                var b=boxes[i];
                if (b.Contains(point)) return i;
                if (!nearest) continue;
                double dx=Math.Max(0,Math.Max(b.Left-point.X,point.X-b.Right));
                double dy=Math.Max(0,Math.Max(b.Top-point.Y,point.Y-b.Bottom));
                double distance=dx*dx+16*dy*dy;
                if (distance<min) { best=i; min=distance; }
            }
            return best;
        }

        internal string Range(int a,int b)
        {
            var result=new StringBuilder();
            for (int i=Math.Min(a,b);i<=Math.Max(a,b);i++)
            {
                if (i!=Math.Min(a,b)) result.Append(gaps[i]);
                result.Append(chars[i]);
            }
            return result.ToString();
        }

        internal void Highlight(Graphics g,Point origin,int a,int b)
        {
            using (var fill=new SolidBrush(Color.FromArgb(96,36,137,255)))
                for (int i=Math.Min(a,b);i<=Math.Max(a,b);i++)
                {
                    var box=boxes[i];
                    box.Offset(origin);
                    g.FillRectangle(fill,box);
                }
        }
    }

    internal sealed partial class CaptureForm
    {
        List<RecognizedLine> scannedLines;
        TaskCompletionSource<List<RecognizedLine>> pendingScan;

        internal Task<List<RecognizedLine>> PendingText()
        {
            return pendingScan!=null && _selected && _sel==scannedArea && _shapes.Count==0 && mask==null &&
                _drawing==null && _textBox==null ? pendingScan.Task : null;
        }
        internal List<RecognizedLine> ReadyText()
        {
            return _selected && _sel==scannedArea && _shapes.Count==0 && mask==null &&
                _drawing==null && _textBox==null ? scannedLines : null;
        }

        ImageText imageText, pendingText;
        Rectangle scannedArea;
        CancellationTokenSource scan;
        int textStart=-1, textEnd;
        bool draggingText;
        IconButton textAction;

        void ClearImageSelection()
        {
            draggingText=false;
            if (textStart<0) return;
            textStart=-1;
            if (pendingText!=null) { imageText=pendingText; pendingText=null; }
            if (textAction!=null && !textAction.IsDisposed) textAction.Text=Recipe!=null?"执行":_returnPng?"插入":"复制";
            Invalidate();
        }

        void StopScan()
        {
            ClearImageSelection();
            if (pendingScan!=null) { pendingScan.TrySetResult(null); pendingScan=null; }
            if (scanDelay!=null) { scanDelay.Dispose(); scanDelay=null; }
            if (scan!=null) { scan.Cancel(); scan.Dispose(); scan=null; }
            imageText=null;
            scannedLines=null;
            scannedArea=Rectangle.Empty;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ScheduleRecipe();
            ScanSelection();
        }

        System.Windows.Forms.Timer scanDelay;

        void ScanSelection()
        {
            if ((Recipe!=null && !Recipe.Edit) || !Visible || !_selected || mask!=null || applyEdit!=null || _sel==scannedArea) return;
            StopScan();
            scannedArea=_sel;
            var completion=pendingScan=new TaskCompletionSource<List<RecognizedLine>>(TaskCreationOptions.RunContinuationsAsynchronously);
            scanDelay=new System.Windows.Forms.Timer { Interval=150 };
            scanDelay.Tick+=delegate {
                scanDelay.Dispose();
                scanDelay=null;
                if (_sel!=scannedArea || !IsHandleCreated) { StopScan(); return; }
                Rectangle crop=scannedArea;
                crop.Offset(-_vs.X,-_vs.Y);
                if (!new Rectangle(Point.Empty,_screen.Size).Contains(crop)) { StopScan(); return; }
                Bitmap bmp;
                try { bmp=_screen.Clone(crop,_screen.PixelFormat); }
                catch (Exception) { StopScan(); return; }
                var job=scan=new CancellationTokenSource();
                var token=job.Token;
                Task.Run(delegate {
                    using (bmp)
                    {
                        try
                        {
                            if (ScreenOcr.Available)
                            {
                                try
                                {
                                    var tags=LocalOcr.Languages();
                                    if (tags.Count>0)
                                    {
                                        var fast=new ImageText(LocalOcr.Read(bmp,tags[0],token));
                                        BeginInvoke(new Action(delegate {
                                            if (scan==job && _sel==scannedArea && !IsDisposed) imageText=fast;
                                        }));
                                    }
                                }
                                catch (Exception) { token.ThrowIfCancellationRequested(); }
                            }
                            var result=ScreenOcr.Read(bmp,ScreenOcr.Auto,token);
                            completion.TrySetResult(result);
                            var map=new ImageText(result);
                            if (!token.IsCancellationRequested)
                                BeginInvoke(new Action(delegate {
                                    if (scan==job && _sel==scannedArea && !IsDisposed)
                                    {
                                        scannedLines=result;
                                        if (textStart<0) imageText=map;
                                        else pendingText=map;
                                    }
                                }));
                        }
                        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
                        finally { completion.TrySetResult(null); }
                    }
                });
            };
            scanDelay.Start();
        }

        int ImageHit(Point pt,bool nearest)
        {
            if (imageText==null || _sel!=scannedArea || DrawingMode || _textBox!=null ||
                _shapes.Count!=0 || (!nearest && (ModifierKeys&Keys.Alt)!=0)) return -1;
            pt.Offset(-_sel.X,-_sel.Y);
            return imageText.Hit(pt,nearest);
        }

        void InlineHint(string text)
        {
            if(!Visible || IsDisposed)return;
            if(_tip==null)_tip=new ToolTip();
            Point where=_toolbar!=null && _toolbar.Visible
                ? new Point(_toolbar.Left+8,_toolbar.Top>48?_toolbar.Top-38:_toolbar.Bottom+4)
                : PointToClient(Cursor.Position);
            _tip.Show(text,this,Math.Max(0,Math.Min(Width-320,where.X)),Math.Max(0,Math.Min(Height-42,where.Y)),3000);
        }

        void CopyImageText()
        {
            try
            {
                Clipboard.SetText(imageText.Range(textStart,textEnd));
                InlineHint("已复制文字");
            }
            catch (Exception) { InlineHint("剪贴板正忙，请重试"); }
        }
    }
}

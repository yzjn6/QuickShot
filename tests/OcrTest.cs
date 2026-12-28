using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
namespace QuickShot
{
    internal sealed partial class CaptureForm
    {
        internal static bool CheckInline(Bitmap image)
        {
            var area=new Rectangle(0,0,840,300);
            using(var f=new CaptureForm(image.Clone(area,image.PixelFormat),area,false,
                System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"review-settings")))
            using(var timer=new System.Windows.Forms.Timer { Interval=80 })
            {
                bool ok=false;
                int ticks=0;
                f.SelectRegion(area);
                timer.Tick+=delegate {
                    if (++ticks>100) { f.Close(); return; }
                    if (f.imageText==null) return;
                    timer.Stop();
                    f.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,45,73,0));
                    f.OnMouseMove(new MouseEventArgs(MouseButtons.Left,1,199,73,0));
                    f.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,199,73,0));
                    ok=f.textStart>=0 && f.imageText.Range(f.textStart,f.textEnd)=="截图测试";
                    f.OnKeyDown(new KeyEventArgs(Keys.Escape));
                    ok=ok && f.textStart<0 && f._selected && f.ReadyText()!=null;
                    f._sel=new Rectangle(1,0,839,300);
                    ok=ok && f.ReadyText()==null;
                    f.Close();
                };
                timer.Start();
                f.ShowDialog();
                return ok;
            }
        }
    }

    internal sealed partial class OcrWindow
    {
        internal static bool CheckCancelLayout(Bitmap sample,bool document)
        {
            using(var view=new OcrWindow(sample,false))
            using(var timer=new System.Windows.Forms.Timer { Interval=50 })
            {
                view.initialScan=System.Threading.Tasks.Task.FromResult(new System.Collections.Generic.List<RecognizedLine>());
                int ticks=0;
                timer.Tick+=delegate {
                    if(++ticks>100)Environment.Exit(91);
                    if(view.cancel!=null)return;
                    timer.Stop();
                    view.Analyze(document);
                    view.Close();
                };
                timer.Start();
                view.ShowDialog();
                return view.closing && view.cancel==null && view.status.Text.Contains("已取消");
            }
        }

        internal static bool CheckShared(Bitmap sample,bool cancelWait)
        {
            var task=new System.Threading.Tasks.TaskCompletionSource<System.Collections.Generic.List<RecognizedLine>>(
                System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
            using(var view=new OcrWindow(sample,false))
            using(var timer=new System.Windows.Forms.Timer { Interval=60 })
            {
                view.initialScan=task.Task;
                int ticks=0;
                timer.Tick+=delegate {
                    if (++ticks>50) Environment.Exit(90);
                    if (ticks==1)
                    {
                        if (cancelWait) view.Close();
                        else task.SetResult(new System.Collections.Generic.List<RecognizedLine> {
                            new RecognizedLine { Text="shared result",Bounds=new Rectangle(0,0,100,15) }
                        });
                    }
                    else if (view.cancel==null) view.Close();
                };
                timer.Start();
                view.ShowDialog();
                return cancelWait ? !task.Task.IsCompleted && view.cancel==null : view.output.Text=="shared result" &&
                    (!ScreenOcr.Available || view.status.Text.Contains("系统识别"));
            }
        }

        internal static bool CheckReview(Bitmap sample)
        {
            using (var view=new OcrWindow(sample,false))
            {
                var row=new RecognizedLine { Text="甲乙丙丁", Bounds=new Rectangle(0,0,80,20),
                    Words=new System.Collections.Generic.List<RecognizedLine>() };
                for(int i=0;i<4;i++) row.Words.Add(new RecognizedLine { Text=row.Text.Substring(i,1),
                    Bounds=new Rectangle(i*20,0,20,20), Confidence=i%2==0 ? .99 : .51 });
                view.displayed=TextLayout.Rows(new System.Collections.Generic.List<RecognizedLine>{row});
                view.output.Text=row.Text;
                view.FindCandidates();
                if (view.uncertain.Count!=2) return false;
                var key=new KeyEventArgs(Keys.F8);
                view.OnKeyDown(key);
                if (!key.SuppressKeyPress) return false;
                view.preview.Dock=DockStyle.None; view.preview.Size=new Size(320,200);
                using(var canvas=new Bitmap(320,200))
                using(var graphics=Graphics.FromImage(canvas))
                {
                    if (!view.HighlightCandidate(graphics)) return false;
                    bool zoomed=false;
                    for(int y=100;y<200;y++)
                        for(int x=0;x<320;x++)
                            if (canvas.GetPixel(x,y).ToArgb()==Color.DarkOrange.ToArgb()) zoomed=true;
                    if (!zoomed) return false;
                }
                if (view.output.SelectedText!="乙") return false;
                view.output.SelectedText="corrected";
                view.NextCandidate();
                if (view.output.SelectedText!="丁" || view.uncertain.Count!=1) return false;
                view.output.SelectedText="";
                return view.uncertain.Count==0 && view.output.Text=="甲corrected丙";
            }
        }

        internal static bool CorrectedGrid()
        {
            using(var bitmap=new Bitmap(320,160))
            using(var view=new OcrWindow(bitmap,false))
            {
                using(var g=Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.White);
                    for(int i=0;i<=2;i++)
                    {
                        g.DrawLine(Pens.Black,10+i*140,10,10+i*140,130);
                        g.DrawLine(Pens.Black,10,10+i*60,290,10+i*60);
                    }
                }
                var line=new RecognizedLine { Text="O012",Bounds=new Rectangle(20,20,64,20),
                    Words=new System.Collections.Generic.List<RecognizedLine>() };
                for(int i=0;i<4;i++)line.Words.Add(new RecognizedLine {
                    Text=line.Text.Substring(i,1),Bounds=new Rectangle(20+i*16,20,16,20) });
                view.lines.Add(line);
                view.displayed=TextLayout.Rows(view.lines);
                view.selectionMap=new ImageText(view.lines);
                view.output.Text=line.Text;
                view.FindCandidates();
                view.output.Select(0,1);
                view.output.SelectedText="0";
                view.preview.Dock=DockStyle.None;
                view.preview.Size=new Size(320,160);
                view.PreviewWheel(null,new MouseEventArgs(MouseButtons.None,0,44,30,480));
                if(view.zoomFactor<=2 || view.Letter(new Point(44,30),false)!=1)return false;
                view.PreviewDown(null,new MouseEventArgs(MouseButtons.Right,1,44,30,0));
                var move=new MouseEventArgs(MouseButtons.Right,1,24,20,0);
                view.PreviewMove(null,move);
                view.PreviewUp(null,move);
                if(view.Letter(new Point(24,20),false)!=1)return false;
                var start=new MouseEventArgs(MouseButtons.Left,1,24,20,0);
                var end=new MouseEventArgs(MouseButtons.Left,1,102,20,0);
                view.PreviewDown(null,start);
                view.PreviewUp(null,end);
                if(view.output.SelectedText!="012")return false;
                view.PreviewDown(null,new MouseEventArgs(MouseButtons.Right,2,24,20,0));
                if(view.zoomFactor!=1 || view.pan!=PointF.Empty)return false;
                var fixedLines=view.CorrectedLines();
                return view.synchronized && line.Text=="O012" && line.Words[0].Text=="O" &&
                    TableLayout.Grids(bitmap,fixedLines)[0].Values[0,0]=="0012" &&
                    DocumentMarkdown.Read(bitmap,fixedLines).Contains("| 0012 |");
            }
        }

        internal bool VerifyPreview()
        {
            if (!synchronized || displayed.Count<2) return false;
            var box=Box(displayed[0].Bounds);
            int y=(int)(box.Top+box.Height/2);
            var left=new MouseEventArgs(MouseButtons.Left,1,(int)(box.Left+box.Width*.375),y,0);
            var right=new MouseEventArgs(MouseButtons.Left,1,(int)(box.Left+box.Width*.625),y,0);
            PreviewDown(preview,right);
            PreviewMove(preview,left);
            PreviewUp(preview,left);
            if (output.SelectedText!="图测") return false;
            output.SelectedText="屏验";
            PreviewDown(preview,left);
            PreviewUp(preview,right);
            if(!synchronized || output.SelectedText!="屏验" ||
               !CorrectedLines().Exists(line=>line.Text.Contains("屏验")) ||
               lines.Exists(line=>line.Text.Contains("屏验")))return false;
            output.SelectedText="图测";
            PreviewDown(preview,new MouseEventArgs(MouseButtons.Left,2,left.X,left.Y,0));
            if (output.SelectedText!="截图测试") return false;
            output.SelectedText="截图测试修改";
            PreviewDown(preview,left);
            if(output.SelectedText!="截图测试修改" || anchor>=0)return false;
            output.Select(0,0);
            output.SelectedText="新增行\n";
            output.Select(0,0);
            PreviewDown(preview,left);
            return output.SelectionLength==0 && !matchingRows;
        }
    }

    static class OcrTest
    {
        [STAThread]
        static int Main()
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException+=delegate(object sender,ThreadExceptionEventArgs e){
                Console.Error.WriteLine(e.Exception); Environment.Exit(91);
            };
            if(!OcrWindow.CorrectedGrid())return 13;
            Console.WriteLine("OCR correction flows into both table and document without modifying the shared result");
            using (var wide=new Bitmap(2400,160))
            {
                int part=0;
                string a=new string('A',100);
                string b=new string('B',100);
                string shared="0123456789ABCDEFGHIJKLMNOP";
                var rows=OcrTiles.Read(wide,CancellationToken.None,delegate(Bitmap tile,CancellationToken token) {
                    if(tile.Width!=1328) throw new Exception("tile width");
                    bool left=part++==0;
                    return new System.Collections.Generic.List<RecognizedLine>{
                        new RecognizedLine { Text=left?a+shared:shared+b,Bounds=new Rectangle(left?68:0,40,1260,20) }
                    };
                });
                if (part!=2 || rows.Count!=1 || rows[0].Text!=a+shared+b || rows[0].Bounds.Right!=2332) return 8;
                using(var source=new CancellationTokenSource())
                {
                    try
                    {
                        OcrTiles.Read(wide,source.Token,delegate(Bitmap tile,CancellationToken token) {
                            source.Cancel();
                            return new System.Collections.Generic.List<RecognizedLine>();
                        });
                        return 9;
                    }
                    catch(OperationCanceledException) {}
                }
                Console.WriteLine("horizontal seam merge and cancellation ok");
            }
            var pieces=new System.Collections.Generic.List<RecognizedLine> {
                new RecognizedLine { Text="Exception:",Bounds=new Rectangle(12,10,100,18) },
                new RecognizedLine { Text="Demo.Load()",Bounds=new Rectangle(82,38,110,18) },
                new RecognizedLine { Text="at",Bounds=new Rectangle(52,39,20,15) },
                new RecognizedLine { Text=@"C:\demo.txt",Bounds=new Rectangle(12,94,110,18) }
            };
            var layout=TextLayout.Rows(pieces);
            var drag=new ImageText(pieces);
            string expected="Exception:"+Environment.NewLine+"    at Demo.Load()"+Environment.NewLine+Environment.NewLine+@"C:\demo.txt";
            if (layout.Count!=4 || string.Join(Environment.NewLine,layout.ConvertAll(p=>p.Text))!=expected ||
                drag.Range(drag.Hit(new Point(121,102),false),0)!=expected || pieces[1].Text!="Demo.Load()") return 7;
            Console.WriteLine("split stack rows, indentation, empty line, reverse drag and source geometry ok");
            Console.WriteLine(string.Join(",",LocalOcr.Languages()));
            using (var image = new Bitmap(870,3300))
            using (var font = new Font("Microsoft YaHei",32))
            {
                using (var g = Graphics.FromImage(image))
                {
                    g.Clear(Color.White);
                    g.DrawString("截图测试",font,Brushes.Black,30,45);
                    g.DrawString("QuickShot 2026",font,Brushes.Black,30,2825);
                    g.DrawString("文件保存",font,Brushes.Black,30,3150);
                }
                if(!OcrWindow.CheckCancelLayout(image,true) || !OcrWindow.CheckCancelLayout(image,false))return 12;
                Console.WriteLine("cancel document and table layout on close ok");
                if (!OcrWindow.CheckReview(image))return 11;
                Console.WriteLine("uncertain word navigation and shifted correction offsets ok");
                if (!OcrWindow.CheckShared(image,false) || !OcrWindow.CheckShared(image,true)) return 10;
                Console.WriteLine("shared pending result, independent cancellation ok");
                if (!CaptureForm.CheckInline(image)) return 6;
                Console.WriteLine("Auto OCR, mouse drag and Esc ok");
                var lines = LocalOcr.Read(image,"zh-Hans-CN",CancellationToken.None);
                foreach (var line in lines) Console.WriteLine(line.Text + " " + line.Bounds);
                if (lines.Count != 3 || lines[0].Text != "截图测试" || lines[2].Text != "文件保存" ||
                    lines[2].Bounds.Top < 3100) return 1;
                var map=new ImageText(lines);
                var first=lines[0].Bounds;
                var last=lines[2].Bounds;
                int a=map.Hit(new Point(first.Left,first.Top),true);
                int b=map.Hit(new Point(last.Right,last.Bottom),true);
                string copied=map.Range(b,a);
                if (map.Hit(Point.Empty,false)!=-1 || !copied.StartsWith("截图测试"+Environment.NewLine) ||
                    !copied.EndsWith(Environment.NewLine+"文件保存") || map.Range(a+1,a+2)!="图测") return 5;
                Console.WriteLine("Image text reverse, multiline and partial range ok");
                var english = LocalOcr.Read(image,"en-US",CancellationToken.None);
                if (!english.Exists(line => line.Text.Contains("2026"))) return 2;
                try { LocalOcr.Read(image,"en-US",new CancellationToken(true)); return 3; }
                catch (OperationCanceledException) { }
                using (var view = new OcrWindow(image,false))
                using (var timer = new System.Windows.Forms.Timer { Interval=100 })
                {
                    var split = (System.Windows.Forms.SplitContainer)view.Controls[0];
                    var output = (System.Windows.Forms.RichTextBox)split.Panel2.Controls[0];
                    bool selectionOk=false;
                    int ticks = 0;
                    timer.Tick += delegate {
                        if (output.Text.Contains("文件保存"))
                        {
                            timer.Stop();
                            selectionOk=view.VerifyPreview();
                            view.Close();
                        }
                        else if (++ticks>100) view.Close();
                    };
                    timer.Start();
                    view.ShowDialog();
                    if (!output.Text.Contains("截图测试") || output.ReadOnly || !selectionOk) return 4;
                    Console.WriteLine("preview reverse selection, block and edited fallback ok");
                    Console.WriteLine("OCR dialog and editable text ok");
                }
            }
            return 0;
        }
    }
}

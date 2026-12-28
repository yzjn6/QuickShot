using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
namespace QuickShot
{
    static class ScrollTest
    {
        internal static Bitmap Page(int shift, int seed)
        {
            var image = new Bitmap(240,320,PixelFormat.Format32bppArgb);
            using (var g=Graphics.FromImage(image))
            {
                g.Clear(Color.White);
                for (int row=0; row<70; row++)
                {
                    int y=26+row*20-shift;
                    if (y < -20 || y>=320) continue;
                    g.DrawString("Log " + (seed+row*317) + "  ID " + row,SystemFonts.DefaultFont,Brushes.Black,5,y);
                    using (var brush=new SolidBrush(Color.FromArgb((row*79+seed)%255,row*29%255,row*13%255)))
                        g.FillRectangle(brush,158,y,54,14);
                }
                g.FillRectangle(Brushes.SteelBlue,0,0,240,26);
                g.FillRectangle(Brushes.DarkSlateGray,0,294,240,26);
            }
            return image;
        }

        static void Check(bool ok,string reason) { if (!ok) { Console.Error.WriteLine(reason); Environment.Exit(1); } }

        sealed class WheelTarget : Form
        {
            internal int Down, RightCount;
            protected override void WndProc(ref Message m)
            {
                if (m.Msg==0x20a && m.WParam.ToInt32()==(-120<<16)) { Down++; return; }
                if (m.Msg==0x20e && m.WParam.ToInt32()==(120<<16)) { RightCount++; return; }
                base.WndProc(ref m);
            }
        }

        static void Auto()
        {
            var mouse=new Point(165,165);
            var work=Screen.FromPoint(mouse).Bounds;
            using (var app=new WheelTarget { FormBorderStyle=FormBorderStyle.None, TopMost=true,
                ShowInTaskbar=false, StartPosition=FormStartPosition.Manual,
                Bounds=new Rectangle(Math.Max(work.Left,Math.Min(work.Right-230,mouse.X-115)),
                    Math.Max(work.Top,Math.Min(work.Bottom-210,mouse.Y-105)),230,210) })
            {
                app.Show();
                app.Refresh();
                app.TopMost=false;
                app.TopMost=true;
                app.BringToFront();
                Application.DoEvents();
                ScrollTarget.DwmFlush();
                var target=new ScrollTarget(app.Bounds);
                target.Foreground=delegate { return app.Handle; };
                target.Pointer=delegate { return target.Center; };
                Check(target.Arm(),"target activation");
                Console.WriteLine("buttons {0} keys {1} target {2} advance {3}", Control.MouseButtons,Control.ModifierKeys,target.Unchanged(),target.CanAdvance());
                Check(target.Advance(false) && target.Advance(true),"explicit scroll");
                Application.DoEvents();
                Check(app.Down==1 && app.RightCount==1,"wheel delivery");
                target.Pointer=delegate { return Point.Empty; };
                Check(!target.Advance(false),"mouse takeover");
                target.Pointer=delegate { return target.Center; };
                target.Foreground=delegate { return IntPtr.Zero; };
                Check(!target.Advance(false),"focus loss");
                target.Foreground=delegate { return app.Handle; };
                app.Width-=30;
                Check(!target.Advance(false) && !target.Unchanged(),"stop when resized");
                Console.WriteLine("auto scroll target, both axes, resize stop ok");
            }
        }

        static Color Marker(int index)
        {
            return Color.FromArgb(index*89%256,index/256%256,index*157%251);
        }

        static Bitmap Numbered(int shift)
        {
            var image=new Bitmap(92,1200);
            using (var g=Graphics.FromImage(image))
            {
                g.Clear(Color.White);
                for (int y=24;y<1176;y++)
                {
                    using (var pen=new Pen(Marker(shift+y))) g.DrawLine(pen,0,y,20,y);
                    if ((shift+y)%24==0) g.DrawString(((shift+y)/24).ToString("D6"),SystemFonts.DefaultFont,Brushes.Black,24,y);
                }
                g.FillRectangle(Brushes.SteelBlue,0,0,92,24);
                g.FillRectangle(Brushes.DarkSlateGray,0,1176,92,24);
            }
            return image;
        }

        static void Inspect(ScrollBuffer buffer,bool sideways)
        {
            using(var viewer=new ScrollInspector(buffer))
            {
                viewer.Show();
                viewer.Jump(sideways?34000:0,sideways?0:34000);
                Check((sideways?viewer.VisibleArea.X:viewer.VisibleArea.Y)==34000,"large scrollbar");
                viewer.Close();
            }
            var box=sideways?new Rectangle(32750,4,85,36):new Rectangle(4,32750,36,85);
            using(var patch=buffer.View(box))
            {
                using(var g=Graphics.FromImage(patch))g.Clear(Color.Magenta);
                buffer.Edit(box,patch);
            }
            Check(!buffer.Undo(),"cannot undo assembly under edit");
            using(var check=buffer.View(box))
                Check(check.GetPixel(0,0)==Color.FromArgb(255,0,255) &&
                    check.GetPixel(box.Width-1,box.Height-1)==Color.FromArgb(255,0,255),"edit edges");
            buffer.UndoEdit();
            using(var check=buffer.View(box))Check(check.GetPixel(0,0)==Marker(32750),"restore source");
            buffer.RedoEdit();
            buffer.SavePng("_local_/edited-"+sideways+".png",true,System.Threading.CancellationToken.None,null);
            buffer.UndoEdit();
            Console.WriteLine("viewport beyond 32767, patch across export boundary, undo, redo "+sideways);
        }

        static void LongRun()
        {
            using(var initial=Numbered(0))
            {
                initial.RotateFlip(RotateFlipType.Rotate90FlipX);
                using(var longRow=new ScrollBuffer(initial,true))
                {
                    for(int i=1;i<=46;i++)
                        using(var frame=Numbered(i*787))
                        {
                            frame.RotateFlip(RotateFlipType.Rotate90FlipX);
                            Check(longRow.Append(frame,i).Shift==787,"long horizontal shift");
                        }
                    Inspect(longRow,true);
                    longRow.SavePng("_local_/long-horizontal.png",true,System.Threading.CancellationToken.None,null);
                }
            }
            using (var first=Numbered(0))
            using (var buffer=new ScrollBuffer(first,false))
            {
                const int step=787, count=46;
                for (int i=1;i<=count;i++)
                    using (var frame=Numbered(i*step))
                    {
                        var match=buffer.Append(frame,i);
                        Check(match.Shift==step,"long sequence mismatch "+i+" "+match.Status);
                    }
                Check(!buffer.CanFlatten && buffer.Size.Height==1200+step*count,"long limit");
                string folder=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"QuickShot.Long."+Guid.NewGuid().ToString("N"));
                System.IO.Directory.CreateDirectory(folder);
                Inspect(buffer,false);
                buffer.SavePng("_local_/long-vertical.png",true,System.Threading.CancellationToken.None,null);
                string keep=System.IO.Path.Combine(folder,"keep.png");
                System.IO.File.WriteAllText(keep,"original");
                using(var stop=new System.Threading.CancellationTokenSource())
                {
                    try { buffer.SavePng(keep,true,stop.Token,delegate(int n){stop.Cancel();}); throw new Exception("missing cancel"); }
                    catch(OperationCanceledException) {}
                }
                Check(System.IO.File.ReadAllText(keep)=="original" && System.IO.Directory.GetFiles(folder).Length==1,"cancel safety");
                System.IO.File.Delete(keep);
                using(var stop=new System.Threading.CancellationTokenSource())
                {
                    try { buffer.SaveParts(folder,stop.Token,delegate(int n){stop.Cancel();}); throw new Exception("missing split cancel"); }
                    catch(OperationCanceledException) {}
                }
                var partial=System.IO.Directory.GetFiles(folder);
                Check(partial.Length==1,"one completed segment retained");
                using(var file=new Bitmap(partial[0]))Check(file.Height==8000,"cancel leaves valid segment");
                System.IO.File.Delete(partial[0]);
                int parts=buffer.SaveParts(folder);
                int row=0;
                var files=System.IO.Directory.GetFiles(folder,"*.png");
                Array.Sort(files,StringComparer.Ordinal);
                Check(files.Length==parts && parts==5,"segment count");
                foreach (var path in files)
                {
                    using (var image=new Bitmap(path))
                        for (int y=0;y<image.Height;y++,row++)
                        {
                            var expected=row<24 ? Color.SteelBlue : row>=buffer.Size.Height-24 ? Color.DarkSlateGray : Marker(row);
                            Check(image.GetPixel(5,y).ToArgb()==expected.ToArgb(),"wrong row "+row);
                        }
                    System.IO.File.Delete(path);
                }
                System.IO.Directory.Delete(folder);
                Check(row==buffer.Size.Height,"missing last rows");
                Console.WriteLine(row+" scanlines verified across "+parts+" PNGs");
            }
        }

        static void Live()
        {
            Native.SetProcessDpiAwarenessContext(-4);
            using (var a=Page(0,41))
            using (var b=Page(93,41))
            using (var app=new Form { StartPosition=FormStartPosition.Manual, FormBorderStyle=FormBorderStyle.None,
                Location=new Point(50,60),ClientSize=a.Size,TopMost=true,ShowInTaskbar=false })
            {
                app.BackgroundImageLayout=ImageLayout.None;
                app.BackgroundImage=a;
                app.Show();
                app.Refresh();
                Application.DoEvents();
                ScrollTarget.DwmFlush();
                var target=new ScrollTarget(app.Bounds);
                using (var initial=target.Grab())
                using (var timer=new Timer { Interval=120 })
                {
                    bool complete=false;
                    int ticks=0;
                    using (var controller=new ScrollWindow(target,false,initial,delegate(Bitmap image) {
                        complete=image.Size==new Size(240,413);
                        using (var result=new ScrollResult(image,null,null))
                        {
                            result.Show();
                            result.Refresh();
                            result.Close();
                        }
                    }))
                    {
                        controller.FormClosed+=delegate { Application.ExitThread(); };
                        controller.Show();
                        timer.Tick+=delegate {
                            if (++ticks==2) { app.BackgroundImage=b; app.Refresh(); }
                            if (controller.Controls[1].Text.Contains("413"))
                            {
                                timer.Stop();
                                foreach (Control button in controller.Controls[2].Controls)
                                    if (button.Text=="完成") { ((Button)button).PerformClick(); break; }
                            }
                            if (ticks>40) { Console.WriteLine(controller.Controls[1].Text); controller.Close(); }
                        };
                        timer.Start();
                        Application.Run();
                        Check(complete,"desktop capture and output");
                    }
                }
            }
            Console.WriteLine("desktop capture, live timer, append and result window ok");
        }

        [STAThread]
        static void Main()
        {
            Native.SetProcessDpiAwarenessContext(-4);
            Auto();
            Live();
            try { LongRun(); }
            catch(Exception ex)
            {
                Console.Error.WriteLine(ex.GetType().Name+" "+ex.Message);
                Console.Error.WriteLine(ex.StackTrace);
                Environment.Exit(21);
            }
            foreach (bool horizontal in new[] { false,true })
            using (var a=Page(0,41))
            using (var b=Page(93,41))
            using (var c=Page(175,41))
            {
                if (horizontal) foreach (var frame in new[] {a,b,c}) frame.RotateFlip(RotateFlipType.Rotate90FlipX);
                using (var buffer=new ScrollBuffer(a,horizontal))
                {
                    Check(buffer.Append(b,1).Status==ScrollStatus.Added,"append");
                    Check(buffer.Append(c,2).Status==ScrollStatus.Added,"append 2");
                    Check(buffer.Append(b,3).Status==ScrollStatus.Reverse,"reverse");
                    using (var output=buffer.Flatten())
                    using (var part=buffer.Render(100,290))
                    using (var preview=buffer.Preview())
                    {
                        string path="_local_/stream-"+horizontal+".png";
                        buffer.SavePng(path,true,System.Threading.CancellationToken.None,null);
                        using(var decoded=new Bitmap(path))
                        {
                            Check(decoded.Size==output.Size,"stream dimensions");
                            for(int j=0;j<decoded.Height;j++)
                                for(int i=0;i<decoded.Width;i++)
                                    Check(decoded.GetPixel(i,j)==output.GetPixel(i,j),"streamed pixel");
                        }
                        Check(output.Size==buffer.Size && (horizontal?output.Width:output.Height)==495,"dimensions");
                        for (int y=0;y<495;y++) for (int x=0;x<240;x++)
                        {
                            var frame=y<220 ? a : y<345 ? b : c;
                            int row=y-(frame==a ? 0 : frame==b ? 93 : 175);
                            Color expected=horizontal ? frame.GetPixel(row,x) : frame.GetPixel(x,row);
                            Check((horizontal ? output.GetPixel(y,x) : output.GetPixel(x,y))==expected,"seam "+x+","+y);
                            if (y>=100 && y<390)
                                Check((horizontal ? part.GetPixel(y-100,x) : part.GetPixel(x,y-100))==expected,"segment");
                        }
                    }
                    Check(buffer.Undo() && buffer.Undo() && !buffer.Undo() && buffer.Size==a.Size,"rollback");
                    Check(buffer.Append(b,4).Status==ScrollStatus.Added,"resume");
                }
                using (var limited=new ScrollBuffer(a,horizontal,100))
                    Check(limited.Append(b,1).Status==ScrollStatus.Limit && limited.Size==a.Size,"memory budget");
            }
            using (var a=Page(0,41))
            using (var b=Page(93,41))
            using (var c=Page(180,15))
            {
                var first=new ScrollSamples(a);
                var second=new ScrollSamples(b);
                var result=first.Match(second);
                Console.WriteLine("shift {0}, seam {1}, score {2}",result.Shift,result.Seam,result.Score);
                Check(result.Status==ScrollStatus.Added && result.Shift==93,"offset");
                Check(first.Match(first).Status==ScrollStatus.Duplicate,"duplicate");
                Check(second.Match(first).Status==ScrollStatus.Reverse,"reverse");
                Check(first.Match(new ScrollSamples(c)).Status==ScrollStatus.Uncertain,"unrelated");
                using (var g=Graphics.FromImage(b)) g.FillRectangle(Brushes.Red,183,110,30,25);
                Check(first.Match(new ScrollSamples(b)).Shift==93,"dynamic overlay");
            }
            using (var a=new Bitmap(240,320))
            using (var b=new Bitmap(240,320))
            {
                for (int y=0;y<320;y++)
                    for (int x=0;x<240;x++)
                    {
                        a.SetPixel(x,y,y%10<5 ? Color.Black : Color.White);
                        b.SetPixel(x,y,y%10<5 ? Color.White : Color.Black);
                    }
                Check(new ScrollSamples(a).Match(new ScrollSamples(b)).Status==ScrollStatus.Uncertain,"periodic false match");
            }
        }
    }
}

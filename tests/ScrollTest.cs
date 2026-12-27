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

        static void Check(bool ok,string reason) { if (!ok) throw new Exception(reason); }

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
            Live();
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

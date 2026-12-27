using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
namespace QuickShot
{
    internal sealed partial class CaptureForm
    {
        [STAThread]
        static int Main()
        {
            Native.SetProcessDpiAwarenessContext(-4);
            var bounds=new Rectangle(-120,-90,640,360);
            var image=new Bitmap(bounds.Width,bounds.Height);
            using (var g=Graphics.FromImage(image)) g.Clear(Color.Coral);
            string folder=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            using (var root=new Form { TopMost=true, ClientSize=new Size(400,260), StartPosition=FormStartPosition.CenterScreen })
            {
                var panel=new Panel { Bounds=new Rectangle(20,20,300,180) };
                var button=new Button { Bounds=new Rectangle(15,15,150,60) };
                var strip=new ToolStrip { Dock=DockStyle.Bottom };
                var item=strip.Items.Add("Virtual command");
                root.Controls.Add(strip);
                root.Controls.Add(panel);
                panel.Controls.Add(button);
                root.Show();
                root.TopMost=false; root.TopMost=true; root.BringToFront();
                root.Refresh();
                var point=button.PointToScreen(new Point(20,20));
                var desktop=SystemInformation.VirtualScreen;
                using(var picker=new CaptureForm(new Bitmap(desktop.Width,desktop.Height),desktop,false,folder))
                {
                    picker._curPt=point;
                    picker._candidate=picker.WindowAt(point);
                    var original=picker._candidate;

                    if(!picker.CycleLevel(1) || picker._candidate!=root.RectangleToScreen(panel.Bounds))return 8;
                    picker.OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,0,0,-120));
                    if(picker.WindowAt(point)!=panel.RectangleToScreen(button.Bounds))return 9;
                    if(!picker.CycleLevel(1) || picker._candidate!=original)return 10;
                    if(!picker.CycleLevel(-1) || picker._candidate!=panel.RectangleToScreen(button.Bounds))return 11;
                    var expected=strip.RectangleToScreen(item.Bounds);
                    var hit=new Point(expected.Left+8,expected.Top+8);
                    IntPtr leaf;
                    var native=picker.activeTarget.Levels(hit,out leaf);
                    if (leaf!=strip.Handle || native.Contains(expected))return 15;
                    var probe=ElementProbe.Start(leaf,native[native.Count-1],hit);
                    var elapsed=System.Diagnostics.Stopwatch.StartNew();
                    while(!probe.IsCompleted && elapsed.ElapsedMilliseconds<3000)
                    {
                        Application.DoEvents();
                        System.Threading.Thread.Sleep(5);
                    }
                    if(!probe.IsCompleted) return 13;
                    foreach(var rect in probe.Result)Console.WriteLine("UIA "+rect);
                    Console.WriteLine("tool strip item "+expected);
                    if(!probe.Result.Exists(r=>Math.Abs(r.Left-expected.Left)<3 && Math.Abs(r.Width-expected.Width)<4))return 14;
                    picker._selecting=true;
                    if(picker.CycleLevel(1))return 12;
                }
                Console.WriteLine("native window, panel, button, reverse, wrap and drag priority ok");
            }
            using (var f=new CaptureForm(image,bounds,false,folder))
            {
                f.Show();
                f.MaskKey(Keys.P);
                Action<int,int> down=(x,y)=>f.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,x,y,0));
                down(40,30); down(240,30); down(40,230);
                f.MaskKey(Keys.Enter);
                f.Refresh();
                if (!f._selected || f._sel!=new Rectangle(-80,-60,200,200)) return 1;
                using (var result=f.RenderResult())
                using (var data=new MemoryStream())
                {
                    result.Save(data,ImageFormat.Png);
                    data.Position=0;
                    using (var png=new Bitmap(data))
                    {
                        if (png.GetPixel(25,25).ToArgb()!=Color.Coral.ToArgb() || png.GetPixel(180,180).ToArgb()!=0) return 2;
                        bool edge=false;
                        for (int i=90;i<110;i++) { int a=png.GetPixel(100,i).A; if (a>0 && a<255) edge=true; }
                        if (!edge) return 3;
                    }
                    Directory.CreateDirectory(folder);
                    string jpeg=Path.Combine(folder,"mask.jpg");
                    ImageFiles.Save(result,jpeg,ImageFormat.Jpeg,false);
                    using (var flat=new Bitmap(jpeg)) if (flat.GetPixel(175,175).R<250) return 4;
                    File.Delete(jpeg);
                }
                f.BackToViewing();
                f.MaskKey(Keys.W);
                f._windows.Clear();
                f._windows.Add(new WindowTargets.Target { Area=new Rectangle(-80,-60,120,100) });
                f._windows.Add(new WindowTargets.Target { Area=new Rectangle(-20,0,120,100) });
                down(50,45); down(190,150);
                f.MaskKey(Keys.Enter);
                using (var result=f.RenderResult())
                    if (result.GetPixel(90,70).A!=255 || result.GetPixel(160,10).A!=0 || result.GetPixel(150,120).A!=255) return 5;
                f.BackToViewing();
                f.MaskKey(Keys.F);
                down(50,40);
                f.OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,230,40,0));
                f.OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,230,210,0));
                f.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,230,210,0));
                if (!f._selected) return 6;
                using (var result=f.RenderResult())
                    if (result.GetPixel(5,150).A!=0 || result.GetPixel(140,10).A!=255) return 7;
                f.Close();
            }
            Console.WriteLine("mask: negative origin, polygon AA, PNG alpha, JPEG white, overlapping windows, freehand ok");
            return 0;
        }
    }
}

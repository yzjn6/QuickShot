using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QuickShot
{
    static class LiveTest
    {
        static void Verify(LiveSource source,Color color)
        {
            var job=Task.Run(delegate {
                string status;
                using(var pixels=source.Read(out status))
                    if(status!=null || pixels==null || pixels.Size!=new Size(90,70) ||
                        pixels.GetPixel(20,30).ToArgb()!=color.ToArgb())
                        throw new Exception(status??"pixel mismatch");
            });
            while(!job.IsCompleted) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
            job.GetAwaiter().GetResult();
        }

        static void Wait(Func<bool> condition)
        {
            var clock=System.Diagnostics.Stopwatch.StartNew();
            while(!condition())
            {
                if(clock.ElapsedMilliseconds>5000)throw new Exception("live preview timeout");
                Application.DoEvents();
                System.Threading.Thread.Sleep(10);
            }
        }

        [STAThread]
        static int Main()
        {
            Native.SetProcessDpiAwarenessContext(-4);
            using(var form=new Form { FormBorderStyle=FormBorderStyle.None,BackColor=Color.Coral,
                StartPosition=FormStartPosition.Manual,Bounds=new Rectangle(50,70,320,240) })
            using(var cover=new Form { TopMost=true,BackColor=Color.Purple,StartPosition=FormStartPosition.Manual,
                Bounds=new Rectangle(20,30,480,380) })
            {
                form.Show();
                form.Refresh();
                var source=new LiveSource(form.Handle,new Rectangle(70,100,90,70));
                cover.Show();
                cover.Refresh();
                Verify(source,Color.Coral);
                form.Location=new Point(100,100);
                form.BackColor=Color.Gold;
                form.Refresh();
                Verify(source,Color.Gold);
                form.WindowState=FormWindowState.Minimized;
                if(source.Status()!="来源已最小化")return 1;
                form.WindowState=FormWindowState.Normal;
                form.Width+=40;
                if(source.Status()!="来源尺寸变化")return 2;
                form.Width-=40;
                cover.Hide();
                PinDocument snapshot=null;
                var area=new Rectangle(120,130,90,70);
                using(var pin=new LivePinWindow(source,area,d=>snapshot=d))
                using(var auto=new LivePinWindow(source,area,delegate {}))
                {
                    pin.Show();
                    var view=(PictureBox)pin.Controls[0];
                    var items=view.ContextMenuStrip.Items;
                    Wait(()=>view.Image!=null);
                    items[0].PerformClick();
                    form.BackColor=Color.Teal;
                    form.Refresh();
                    if(!pin.Text.Contains("暂停") || ((Bitmap)view.Image).GetPixel(20,30).ToArgb()!=Color.Gold.ToArgb())return 4;
                    items[0].PerformClick();
                    Wait(()=>((Bitmap)view.Image).GetPixel(20,30).ToArgb()==Color.Teal.ToArgb());
                    form.WindowState=FormWindowState.Minimized;
                    Wait(()=>pin.Text.Contains("最小化"));
                    form.WindowState=FormWindowState.Normal;
                    auto.Show();
                    auto.Controls[0].ContextMenuStrip.Items[2].PerformClick();
                    form.Close();
                    Wait(()=>pin.Text.Contains("来源已关闭") && auto.IsDisposed);
                    items[3].PerformClick();
                    using(snapshot)
                        if(snapshot==null || !snapshot.Sensitive || snapshot.Image.GetPixel(20,30).ToArgb()!=Color.Teal.ToArgb())return 5;
                    Console.WriteLine("preview pause, resume, source loss freeze / remove and static pixels ok");
                }
                if(source.Status()!=LiveSource.Gone)return 3;
                Console.WriteLine("bound window pixels, occlusion, movement, minimize, resize and close ok");
            }
            return 0;
        }
    }
}

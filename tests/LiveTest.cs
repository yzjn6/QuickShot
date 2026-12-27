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
                form.Close();
                if(source.Status()!=LiveSource.Gone)return 3;
                Console.WriteLine("bound window pixels, occlusion, movement, minimize, resize and close ok");
            }
            return 0;
        }
    }
}

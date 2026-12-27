using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class CaptureForm
    {
        [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process, int kind);
        static int MeasureHandles(Process process,string label)
        {
            process.Refresh();
            int count=GetGuiResources(process.Handle,0);
            Console.WriteLine("{0} privateKiB={1} GDI={2} USER={3} handles={4} cpuMs={5:0}",
                label,process.PrivateMemorySize64/1024,count,GetGuiResources(process.Handle,1),process.HandleCount,process.TotalProcessorTime.TotalMilliseconds);
            return count;
        }

        [STAThread]
        static int Main()
        {
            Native.SetProcessDpiAwarenessContext(-4);
            Application.EnableVisualStyles();
            string name="QuickShot.Stress."+Guid.NewGuid().ToString("N");
            string folder=Path.Combine(Path.GetTempPath(),name);
            var times=new List<double>();
            var watch=new Stopwatch();
            int step=0,baseline=0,result=1;
            var area=new Rectangle(0,0,1920,1080);
            CaptureForm form=null;
            using (var process=Process.GetCurrentProcess())
            using (var user=WindowsIdentity.GetCurrent())
            using (var host=new QuickShotContext(name,user.User,delegate {
                form=new CaptureForm(new Bitmap(area.Width,area.Height),area,false,folder);
                form.Shown+=delegate {
                    form.Update();
                    times.Add(watch.Elapsed.TotalMilliseconds);
                };
                return form;
            }))
            using (var pins=new PinWorkspace())
            using (var timer=new Timer {Interval=20})
            {
                timer.Tick+=delegate {
                    if (step==0)
                    {
                        MeasureHandles(process,"startup");
                        step++;
                        watch.Restart(); host.Schedule(0); return;
                    }
                    if (step<=100)
                    {
                        if (form==null || !form.Visible) return;
                        if (times.Count<step) return;
                        form.SelectRegion(new Rectangle(60,60,880,610));
                        if (step%2==0)
                        {
                            using (var image=form.RenderResult())
                            using (var stream=new MemoryStream()) image.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
                        }
                        form.Close();
                        form=null;
                        if (step%10==0)
                        {
                            int handles=MeasureHandles(process,"capture "+step);
                            if (step==10) baseline=handles;
                        }
                        step++;
                        if (step<=100) { watch.Restart(); host.Schedule(0); }
                        else
                        {
                            times.Sort();
                            Console.WriteLine("synthetic 1080p activation through Shown + Update: p50={0:F1} p95={1:F1} max={2:F1} ms",times[49],times[94],times[99]);
                            pins.Add(new PinDocument(new Bitmap(480,270),new Rectangle(40,40,480,270),null,null));
                        }
                        return;
                    }
                    if (step<=150)
                    {
                        var pin=(PinWindow)Application.OpenForms[0];
                        pin.Close();
                        pins.Restore();
                        if (step%10==0) MeasureHandles(process,"pin "+(step-100));
                        if (step==150) { pins.Dispose(); timer.Interval=5000; }
                        step++;
                        return;
                    }
                    int final=MeasureHandles(process,"idle "+((step-150)*5)+"s");
                    if (++step==157) { result=final<=baseline+10 ? 0 : 2; host.ExitThread(); }
                };
                timer.Start();
                Application.Run(host);
            }
            return result;
        }
    }
}

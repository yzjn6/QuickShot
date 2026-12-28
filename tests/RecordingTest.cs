using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace QuickShot
{
    static class RecordingTest
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr WindowFromPoint(Point point);

        static void CheckFixture(Form source, Rectangle area)
        {
            foreach (int x in new[] { area.Left, area.Left+area.Width/2, area.Right-1 })
                foreach (int y in new[] { area.Top, area.Top+area.Height/2, area.Bottom-1 })
                    if (WindowFromPoint(new Point(x,y)) != source.Handle)
                    {
                        var actual=WindowFromPoint(new Point(x,y));
                        var local=Control.FromHandle(actual);
                        Console.Error.WriteLine("Recording fixture occluded at {0},{1}, bounds={2}, hit={3}, local={4}",x,y,source.Bounds,actual,local==null?"external":local.GetType().Name);
                        Environment.Exit(4);
                    }
        }

        [STAThread]
        static void Main(string[] args)
        {
            AudioDependencies.Initialize();
            Native.SetProcessDpiAwarenessContext(-4);
            var tool=new MediaTool(args[0]);
            var folder=args[1];
            bool quick=args.Length>2 && args[2]=="quick";
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException+=delegate(object sender,System.Threading.ThreadExceptionEventArgs e) {
                Console.Error.WriteLine(e.Exception.Message+e.Exception.StackTrace); Environment.Exit(91);
            };
            File.WriteAllText(Path.Combine(folder,"quick-directory.txt"),folder);
            using (var fullscreen=new RecordingControl(tool,SystemInformation.VirtualScreen,folder))
                if (!fullscreen.HideDuringCapture) Environment.Exit(13);
            var screen=Screen.PrimaryScreen.WorkingArea;
            var size=new Size(401,251);
            var area=new Rectangle(screen.Left+(screen.Width-size.Width)/2,screen.Top+(screen.Height-size.Height)/2,size.Width,size.Height);
            using (var source=new Form { FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,
                Bounds=Rectangle.Inflate(area,10,10),ShowInTaskbar=false,TopMost=true,BackColor=Color.CornflowerBlue })
            using (var controls=new RecordingControl(tool,area,folder,quick))
            using (var timer=new Timer { Interval=150 })
            {
                controls.HideDuringCapture=quick;
                int stage=0,ticks=0;
                bool requested=false,pulsed=false;
                var row=controls.Controls[0];
                var start=(Button)row.Controls[2];
                var stop=(Button)row.Controls[3];
                var text=controls.Controls[2];
                for(int i=0;i<3;i++)
                    if (((CheckBox)controls.Controls[1].Controls[i]).Checked!=(quick && i==2)) Environment.Exit(3);
                controls.History=quick ? new HistoryStore(folder) : null;
                if (controls.Clicks.Checked) Environment.Exit(7);
                if (!quick) controls.Clicks.Checked=true;
                source.Show();
                source.Refresh();
                controls.Shown+=delegate {
                    source.TopMost=false;
                    source.TopMost=true;
                    source.BringToFront();
                    source.Refresh();
                    CheckFixture(source,area);
                    timer.Start();
                    if (!quick) start.PerformClick();
                };
                timer.Tick+=delegate {
                    if (stage<3) CheckFixture(source,area);
                    if (++ticks>170) { Console.Error.WriteLine("timeout "+stage+" "+text.Text); Environment.Exit(1); }
                    if (!quick && stage==0 && !pulsed && controls.Pulse!=null && text.Text.Contains("00:00:00"))
                    {
                        var marker=new Point(area.Left+100,area.Top+100);
                        controls.Pulse.Sample(marker,MouseButtons.None);
                        controls.Pulse.Sample(new Point(area.Left-1,area.Top),MouseButtons.Left);
                        if (controls.Pulse.Visible) Environment.Exit(8);
                        controls.Pulse.Sample(marker,MouseButtons.None);
                        controls.Pulse.Sample(marker,MouseButtons.Left);
                        if (!controls.Pulse.Visible || !area.Contains(controls.Pulse.Bounds) ||
                            WindowFromPoint(marker)!=source.Handle) Environment.Exit(9);
                        pulsed=true;
                    }
                    if (stage==0 && text.Text.Contains("00:00:01"))
                    {
                        if (quick)
                        {
                            if (controls.Visible) Environment.Exit(11);
                            controls.PauseFromTray();
                        }
                        else start.PerformClick();
                        stage++;
                    }
                    else if (stage==1 && start.Enabled && start.Text=="继续")
                    {
                        if (!quick && (!pulsed || controls.Pulse.Visible)) Environment.Exit(10);
                        if (!controls.Visible) Environment.Exit(12);
                        source.BackColor=Color.SeaGreen;
                        source.Refresh();
                        start.PerformClick();
                        stage++;
                    }
                    else if (stage==2 && text.Text.Contains("00:00:02"))
                    {
                        stage++;
                        if (quick) controls.StopFromTray(); else stop.PerformClick();
                    }
                    else if (stage==3)
                    {
                        foreach (Form form in Application.OpenForms)
                        {
                            var preview=form as RecordingPreview;
                            if (preview==null) continue;
                            if (quick) Environment.Exit(5);
                            if (preview.Saved) { stage++; timer.Stop(); preview.Close(); return; }
                            if (!requested && ((PictureBox)preview.Controls[0]).Image!=null)
                            {
                                requested=true;
                                foreach (Control button in preview.Controls[3].Controls)
                                    if (button.Text=="快速保存") { ((Button)button).PerformClick(); break; }
                            }
                            return;
                        }
                    }
                };
                Application.Run(controls);
                if (quick)
                {
                    if (stage!=3 || !File.Exists(controls.SavedPath) || controls.History.Entries().Count!=1 ||
                        RecordingDraft.Find(folder).Count!=0) Environment.Exit(6);
                    Console.WriteLine("direct MP4 without preview, history and cleanup ok");
                    return;
                }
                if (stage!=4 || controls.Pulse==null || !controls.Pulse.IsDisposed) Environment.Exit(2);
                Console.WriteLine("desktop recording: countdown, pause, resume, stop, preview, save ok");
            }
        }
    }
}

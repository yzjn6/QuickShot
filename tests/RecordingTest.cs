using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace QuickShot
{
    static class RecordingTest
    {
        [STAThread]
        static void Main(string[] args)
        {
            AudioDependencies.Initialize();
            Native.SetProcessDpiAwarenessContext(-4);
            var tool=new MediaTool(args[0]);
            var folder=args[1];
            File.WriteAllText(Path.Combine(folder,"quick-directory.txt"),folder);
            var screen=Screen.PrimaryScreen.WorkingArea;
            var size=new Size(401,251);
            var area=new Rectangle(screen.Left+43,screen.Top+43,size.Width,size.Height);
            using (var source=new Form { FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,
                Bounds=Rectangle.Inflate(area,10,10),ShowInTaskbar=false,TopMost=true,BackColor=Color.CornflowerBlue })
            using (var controls=new RecordingControl(tool,area,folder))
            using (var timer=new Timer { Interval=150 })
            {
                int stage=0,ticks=0;
                bool requested=false;
                var row=controls.Controls[0];
                var start=(Button)row.Controls[2];
                var stop=(Button)row.Controls[3];
                var text=controls.Controls[2];
                foreach (CheckBox audio in controls.Controls[1].Controls) if (audio.Checked) Environment.Exit(3);
                source.Show();
                source.Refresh();
                controls.Shown+=delegate { timer.Start(); start.PerformClick(); };
                timer.Tick+=delegate {
                    if (++ticks>170) { Console.Error.WriteLine("timeout "+stage+" "+text.Text); Environment.Exit(1); }
                    if (stage==0 && text.Text.Contains("00:00:01"))
                    {
                        start.PerformClick(); stage++;
                    }
                    else if (stage==1 && start.Enabled && start.Text=="继续")
                    {
                        source.BackColor=Color.SeaGreen;
                        source.Refresh();
                        start.PerformClick();
                        stage++;
                    }
                    else if (stage==2 && text.Text.Contains("00:00:02"))
                    {
                        stage++;
                        stop.PerformClick();
                    }
                    else if (stage==3)
                    {
                        foreach (Form form in Application.OpenForms)
                        {
                            var preview=form as RecordingPreview;
                            if (preview==null) continue;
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
                if (stage!=4) Environment.Exit(2);
                Console.WriteLine("desktop recording: countdown, pause, resume, stop, preview, save ok");
            }
        }
    }
}

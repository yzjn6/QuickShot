using System;
using System.IO;
using System.IO.Pipes;
using System.Drawing;
using System.Security.Principal;
using System.Windows.Forms;

namespace QuickShot
{
    static class HostTest
    {
        [STAThread]
        static int Main()
        {
            var failure = new IOException("private-ocr-result", new Exception("private-file-name"));
            failure.Data["source"] = "private-content";
            string summary = Program.ErrorSummary(failure);
            if (summary.Contains("private") || !summary.Contains("IOException") ||
                !summary.Contains(failure.HResult.ToString("X8"))) return 21;
            string name = "QuickShot.Test." + Guid.NewGuid().ToString("N");
            string folder = Path.Combine(Path.GetTempPath(), name);
            Keys combo = Keys.Control | Keys.Shift | Keys.Alt | Keys.F9;
            using (var other = new CaptureKey(folder, delegate {}))
            {
                using (var first = new CaptureKey(folder, delegate {}))
                {
                    if (first.Apply(combo, true) != null || other.Apply(combo, false) == null) return 2;
                    if (first.Apply(Keys.A, true) == null || first.Current != combo) return 3;
                    using (var pin=new CaptureKey(folder,delegate {}, "pin","剪贴板贴图", Keys.Control|Keys.D2))
                    using (var dialog=first.Settings(pin))
                    {
                        dialog.CreateControl();
                        if (pin.Load()!=null || pin.Current!=Keys.None) return 6;
                        if (pin.Apply(combo,true)==null || pin.Current!=Keys.None) return 7;
                        if (pin.Apply(Keys.Control|Keys.Shift|Keys.Alt|Keys.F8,true)!=null) return 8;
                        if (first.Current!=combo || pin.Apply(Keys.None,true)!=null) return 9;
                    }
                }
                if (other.Load() != null || other.Current != combo) return 4;
                if (other.Apply(Keys.None, true) != null || other.Current != Keys.None) return 5;
            }
            int created = 0;
            CaptureForm current = null;
            using (var identity = WindowsIdentity.GetCurrent())
            using (var host = new QuickShotContext(name, identity.User, delegate {
                created++;
                return current = new CaptureForm(new Bitmap(320, 180), new Rectangle(0,0,320,180), false, folder);
            }))
            using (var timer = new Timer { Interval = 300 })
            {
                Action<byte[]> send = bytes => {
                    using (var client = new NamedPipeClientStream(".", name, PipeDirection.Out))
                    {
                        client.Connect(1500);
                        client.Write(bytes, 0, bytes.Length);
                    }
                };
                if(host.Floating.Visible)return 23;
                host.FloatToggle.PerformClick();
                if(!host.Floating.Visible)return 24;
                int step = 0;
                int result = 1;
                timer.Tick += delegate {
                    try
                    {
                        switch (step++)
                        {
                            case 0: send(new byte[]{1,0}); break;
                            case 1: send(new byte[]{2}); break;
                            case 2: if (created != 0) throw new Exception("invalid command"); send(new byte[]{1}); break;
                            case 3: send(new byte[]{1}); break;
                            case 4:
                                if (host.Floating.Visible || created != 1 || !current.Visible) throw new Exception("duplicate or missing capture");
                                current.Close();
                                send(new byte[]{1});
                                break;
                            case 5:
                                if (created != 2 || !current.Visible) throw new Exception("restart");
                                current.Close();
                                host.Schedule(1);
                                break;
                            case 6:
                                foreach (Form form in Application.OpenForms)
                                    if (form is DelayWindow) { form.Close(); break; }
                                break;
                            case 10:
                                if (created != 2) throw new Exception("cancelled delay fired");
                                host.Schedule(1);
                                break;
                            case 15:
                                if (created != 3 || !current.Visible) throw new Exception("delayed capture missing");
                                current.Close();
                                if(!host.Floating.Visible)throw new Exception("floating button not restored");
                                host.FloatToggle.PerformClick();
                                if(host.Floating.Visible)throw new Exception("floating button not disabled");
                                result = 0;
                                host.ExitThread();
                                break;
                        }
                    }
                    catch (Exception error) { Console.Error.WriteLine(error); host.ExitThread(); }
                };
                timer.Start();
                Application.Run(host);
                Console.WriteLine("host exit={0} sessions={1}", result, created);
                return result;
            }
        }
    }
}

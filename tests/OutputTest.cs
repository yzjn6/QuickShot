using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
namespace QuickShot
{
    internal sealed partial class CaptureForm
    {
        [STAThread]
        static void Main(string[] args)
        {
            var area = new Rectangle(0, 0, 320, 180);
            var source = new Bitmap(area.Width, area.Height);
            using (var g = Graphics.FromImage(source)) g.Clear(Color.CornflowerBlue);
            string folder = Path.Combine(Path.GetTempPath(), "QuickShot.Test." + Guid.NewGuid().ToString("N"));
            using (var form = new CaptureForm(source, area, true, folder))
            {
                form.Shown += delegate {
                    form.BeginInvoke(new Action(delegate {
                        if (args.Length > 0) { form.Quit(); return; }
                        form._selected = true;
                        form._sel = new Rectangle(10, 10, 80, 50);
                        form.CopyAndQuit();
                    }));
                };
                Application.Run(form);
            }
        }
    }
}

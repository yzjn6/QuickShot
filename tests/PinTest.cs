using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;

namespace QuickShot
{
    internal sealed partial class CaptureForm
    {
        [STAThread]
        static int Main()
        {
            var area = new Rectangle(0,0,480,320);
            string folder = Path.Combine(Path.GetTempPath(), "QuickShot.Test." + Guid.NewGuid().ToString("N"));
            using (var workspace = new PinWorkspace())
            {
                var screen = new Bitmap(area.Width, area.Height);
                using (var g = Graphics.FromImage(screen)) g.Clear(Color.Gold);
                using (var form = new CaptureForm(screen, area, false, folder))
                {
                    form.Pin = workspace.Add;
                    form.Show();
                    form._sel = new Rectangle(80, 60, 200, 140);
                    form._selected = true;
                    form._shapes.Add(new ShapeRect { Start = new Point(100, 80), End = new Point(140, 120),
                        Color = Color.Blue, Filled = true });
                    form.ShowToolbar();
                    form.PinSelection();
                }
                if (workspace.Count != 1) return 1;
                var pin = (PinWindow)Application.OpenForms[0];
                if (pin.Document.Layers.Count != 1 || pin.Document.Original.GetPixel(30,30).ToArgb() != Color.Gold.ToArgb()
                    || pin.Document.Image.GetPixel(30,30).ToArgb() != Color.Blue.ToArgb()) return 2;
                pin.ResizeAt(2, new Point(50,40));
                if (pin.Bounds != new Rectangle(30,20,400,280)) return 3;
                pin.Close();
                if (workspace.Count != 0) return 4;
            }
            Console.WriteLine("pin crop/layers/zoom/lifetime ok");
            return 0;
        }
    }
}

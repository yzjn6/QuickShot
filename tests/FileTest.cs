using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
namespace QuickShot
{
    static class FileTest
    {
        static int Main()
        {
            string folder = Path.Combine(Path.GetTempPath(), "截图-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string target = Path.Combine(folder, "回归.png");
            using (var bmp = new Bitmap(40, 30))
            {
                bmp.SetPixel(0, 0, Color.Blue);
                ImageFiles.Save(bmp, target, ImageFormat.Png, false);
                bmp.SetPixel(0, 0, Color.Red);
                try { ImageFiles.Save(bmp, target, ImageFormat.Png, false); return 1; }
                catch (IOException) { }
                using (var check = new Bitmap(target))
                    if (check.GetPixel(0, 0).ToArgb() != Color.Blue.ToArgb()) return 2;
                ImageFiles.Save(bmp, target, ImageFormat.Png, true);
                using (var check = new Bitmap(target))
                    if (check.GetPixel(0, 0).ToArgb() != Color.Red.ToArgb()) return 3;
                string jpg = Path.Combine(folder, "图片.jpg");
                ImageFiles.Save(bmp, jpg, ImageFormat.Jpeg, false);
                using (var check = new Bitmap(jpg))
                    if (check.RawFormat.Guid != ImageFormat.Jpeg.Guid) return 4;
                string config = Path.Combine(folder, "quick-directory.txt");
                File.WriteAllText(config, folder);
                var now = DateTime.Now;
                string first = ImageFiles.QuickSave(bmp, folder, now);
                string next = ImageFiles.QuickSave(bmp, folder, now);
                if (!File.Exists(first) || !File.Exists(next) || !next.EndsWith("_1.png")) return 5;
                File.Delete(first);
                File.Delete(next);
                File.Delete(config);
                File.Delete(jpg);
                File.Delete(target);
            }
            Directory.Delete(folder);
            Console.WriteLine("file output ok");
            return 0;
        }
    }
}

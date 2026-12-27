using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace QuickShot
{
    internal static class ImageFiles
    {
        internal static string QuickDirectory(string folder)
        {
            string file = Path.Combine(folder, "quick-directory.txt");
            if (File.Exists(file)) return File.ReadAllText(file);
            string pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            if (string.IsNullOrEmpty(pictures)) throw new IOException("请先在托盘菜单设置快速保存目录。");
            return Path.Combine(pictures, "QuickShot");
        }

        internal static string QuickSave(Bitmap bitmap, string folder, DateTime now)
        {
            string directory = QuickDirectory(folder);
            if (!Path.IsPathRooted(directory)) throw new IOException("请选择完整的快速保存路径。");
            Directory.CreateDirectory(directory);
            string stem = "QuickShot_" + now.ToString("yyyyMMdd_HHmmss");
            for (int i = 0; i < 10000; i++)
            {
                string path = Path.Combine(directory, stem + (i == 0 ? "" : "_" + i) + ".png");
                if (File.Exists(path)) continue;
                try { Save(bitmap, path, ImageFormat.Png, false); return path; }
                catch (IOException) { if (!File.Exists(path)) throw; }
            }
            throw new IOException("同名文件过多，请更换保存目录。");
        }

        internal static void Save(Bitmap bitmap, string target, ImageFormat format, bool replace)
        {
            string temp = Path.Combine(Path.GetDirectoryName(target), ".qs-" + Guid.NewGuid().ToString("N") + ".tmp");
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                try
                {
                    if (format.Guid==ImageFormat.Jpeg.Guid)
                    {
                        using (var flat=new Bitmap(bitmap.Width,bitmap.Height,PixelFormat.Format24bppRgb))
                        {
                            using (var g=Graphics.FromImage(flat)) { g.Clear(Color.White); g.DrawImageUnscaled(bitmap,0,0); }
                            flat.Save(stream,format);
                        }
                    }
                    else bitmap.Save(stream, format);
                    stream.Flush(true);
                }
                catch
                {
                    stream.Dispose();
                    File.Delete(temp);
                    throw;
                }
            }
            try
            {
                if (replace) File.Replace(temp, target, null);
                else File.Move(temp, target);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}

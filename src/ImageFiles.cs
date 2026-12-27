using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace QuickShot
{
    internal static class ImageFiles
    {
        internal static void Save(Bitmap bitmap, string target, ImageFormat format, bool replace)
        {
            string temp = Path.Combine(Path.GetDirectoryName(target), ".qs-" + Guid.NewGuid().ToString("N") + ".tmp");
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                try
                {
                    bitmap.Save(stream, format);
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

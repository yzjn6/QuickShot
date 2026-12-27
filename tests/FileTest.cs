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
                int warnings=0;
                string root=Path.Combine(folder,"archive");
                using (var archive=new AutoArchive(folder,message=>warnings++))
                {
                    archive.Enqueue(bmp,"复制",false);
                    if (archive.Options.Enabled) return 6;
                    archive.Configure(new ArchiveOptions { Enabled=true,Copy=true,DirectoryName=root,Deduplicate=true });
                    archive.Enqueue(bmp,"复制",true);
                    archive.Enqueue(bmp,"贴图",false);
                    archive.Enqueue(bmp,"OCR",false);
                    archive.Enqueue(bmp,"保存为",false);
                }
                if (Directory.GetFiles(root).Length!=0) return 7;
                using (var archive=new AutoArchive(folder,message=>warnings++))
                {
                    archive.Enqueue(bmp,"复制",false);
                    archive.Enqueue(bmp,"复制",false);
                }
                var files=Directory.GetFiles(root,"*.png");
                if (files.Length!=1 || warnings!=0) return 8;
                File.WriteAllText(files[0],"user modified");
                var personal=Path.Combine(root,"user.png");
                File.WriteAllText(personal,"keep");
                using (var archive=new AutoArchive(folder,message=>warnings++)) archive.Enqueue(bmp,"复制",false);
                if (File.ReadAllText(files[0])!="user modified" || File.ReadAllText(personal)!="keep" || warnings!=0) return 9;
                foreach (var file in Directory.GetFiles(root)) File.Delete(file);
                Directory.Delete(root);
                File.Delete(Path.Combine(folder,"auto-save.json"));
                Console.WriteLine("T18 copy only, privacy, opt-out, deduplication, modified and unrelated file retention ok");
            }
            Directory.Delete(folder);
            Console.WriteLine("file output ok");
            return 0;
        }
    }
}

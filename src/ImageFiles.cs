using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace QuickShot
{
    internal static class ImageFiles
    {
        internal static void SaveAs(Form owner,string folder,Func<Bitmap> render,Action<Bitmap,string> saved,Action close)
        {
            using (var dlg = new SaveFileDialog())
            {
                dlg.Filter = "PNG 图片|*.png|JPEG 图片|*.jpg;*.jpeg|WebP 图片|*.webp";
                var options=SaveOptions.Read(folder);
                dlg.FilterIndex=options.Format+1;
                dlg.FileName=SaveOptions.Stem(options.Manual,DateTime.Now);
                dlg.OverwritePrompt = false;
                dlg.RestoreDirectory = true;
                string memory = Path.Combine(folder, "last-save-directory.txt");
                try
                {
                    if (!options.ForgetDirectory && File.Exists(memory)) dlg.InitialDirectory = File.ReadAllText(memory);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                while (dlg.ShowDialog(owner) == DialogResult.OK)
                {
                    string ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
                    if (ext != ".png" && ext != ".jpg" && ext != ".jpeg" && ext != ".webp")
                    {
                        MessageBox.Show(owner, "请使用 .png、.jpg、.jpeg 或 .webp 扩展名。", "QuickShot");
                        continue;
                    }
                    try
                    {
                        bool replace = File.Exists(dlg.FileName);
                        if (replace && MessageBox.Show(owner, "确认替换已有文件？\n" + dlg.FileName,
                            "保存为", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                            MessageBoxDefaultButton.Button2) != DialogResult.Yes) continue;
                        using (Bitmap bmp = render())
                        {
                            var webp=ext==".webp"?MediaTool.Choose(owner,folder):null;
                            if(ext==".webp" && webp==null)continue;
                            ImageFiles.Save(bmp,dlg.FileName,ext==".jpg" || ext==".jpeg" ? ImageFormat.Jpeg : ImageFormat.Png,replace,options,webp);
                            if (saved!=null) saved(bmp,dlg.FileName);
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(owner, "保存失败，请选择其他位置。\n" + ex.Message, "QuickShot");
                        continue;
                    }
                    try
                    {
                        Directory.CreateDirectory(folder);
                        if(!options.ForgetDirectory)File.WriteAllText(memory, Path.GetDirectoryName(dlg.FileName));
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    if (options.CloseOnSave && close!=null) close();
                    return;
                }
            }
        }

        internal static string QuickDirectory(string folder)
        {
            string file = Path.Combine(folder, "quick-directory.txt");
            if (File.Exists(file)) return File.ReadAllText(file);
            if(AppStorage.Portable && folder==AppStorage.Root)return Path.Combine(folder,"Pictures");
            string pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            if (string.IsNullOrEmpty(pictures)) throw new IOException("请先在托盘菜单设置快速保存目录。");
            return Path.Combine(pictures, "QuickShot");
        }

        internal static string QuickSave(Bitmap bitmap, string folder, DateTime now)
        {
            string directory = QuickDirectory(folder);
            if (!Path.IsPathRooted(directory)) throw new IOException("请选择完整的快速保存路径。");
            Directory.CreateDirectory(directory);
            var options=SaveOptions.Read(folder);
            string stem=SaveOptions.Stem(options.Quick,now);
            bool jpeg=options.Format==1;
            var webp=options.Format==2?WebPOutput.Configured(folder):null;
            for (int i = 0; i < 10000; i++)
            {
                string path = Path.Combine(directory, stem + (i == 0 ? "" : "_" + i) + (webp!=null?".webp":jpeg?".jpg":".png"));
                if (File.Exists(path)) {
                    if(options.StopOnConflict)throw new IOException("同名文件已存在，未覆盖。");
                    continue;
                }
                try { Save(bitmap, path, jpeg?ImageFormat.Jpeg:ImageFormat.Png, false,options,webp); return path; }
                catch (IOException) { if (options.StopOnConflict || !File.Exists(path)) throw; }
            }
            throw new IOException("同名文件过多，请更换保存目录。");
        }

        internal static void Save(Bitmap bitmap, string target, ImageFormat format, bool replace, SaveOptions options=null, MediaTool webp=null)
        {
            string temp = Path.Combine(Path.GetDirectoryName(target), ".qs-" + Guid.NewGuid().ToString("N") + ".tmp");
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                try
                {
                    if(webp!=null)WebPOutput.Write(bitmap,stream,webp,options.Quality);
                    else if (format.Guid==ImageFormat.Jpeg.Guid)
                    {
                        using (var flat=new Bitmap(bitmap.Width,bitmap.Height,PixelFormat.Format24bppRgb))
                        {
                            using (var g=Graphics.FromImage(flat)) { g.Clear(options!=null && options.DarkBackground ? Color.Black : Color.White); g.DrawImageUnscaled(bitmap,0,0); }
                            if(options==null)flat.Save(stream,format);
                            else using(var parameters=new EncoderParameters(1))
                            {
                                parameters.Param[0]=new EncoderParameter(Encoder.Quality,(long)options.Quality);
                                flat.Save(stream,Array.Find(ImageCodecInfo.GetImageEncoders(),c=>c.FormatID==format.Guid),parameters);
                            }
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

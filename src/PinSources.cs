using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class PinWorkspace
    {
        const string Filter = "图片|*.png;*.apng;*.jpg;*.jpeg;*.bmp;*.gif;*.webp;*.tif;*.tiff";

        internal MediaTool WebPDecoder { get; set; }
        internal void ImportClipboard()
        {
            try { Import(Clipboard.GetDataObject()); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "无法从剪贴板贴图"); }
        }

        internal void AttachSources(ToolStripItemCollection menu)
        {
            menu.Add("从剪贴板贴图", null, delegate { ImportClipboard(); });
            menu.Add("LaTeX 贴图…",null,delegate {
                using(var dialog=new FormulaWindow(null,Add))dialog.ShowDialog();
            });
            menu.Add("本地文件卡…",null,delegate {
                using(var dialog=new OpenFileDialog { Multiselect=true,RestoreDirectory=true,Filter="文件|*.*" })
                {
                    if(dialog.ShowDialog()!=DialogResult.OK)return;
                    try { OpenFiles(dialog.FileNames,true); }
                    catch(Exception ex) { MessageBox.Show(ex.Message,"无法创建文件卡"); }
                }
            });
            menu.Add("打开图片贴图…", null, delegate {
                using (var dialog = new OpenFileDialog { Filter = Filter, Multiselect = true, RestoreDirectory = true })
                {
                    if (dialog.ShowDialog() != DialogResult.OK) return;
                    try { OpenFiles(dialog.FileNames); }
                    catch (Exception ex) { MessageBox.Show(ex.Message, "无法打开图片"); }
                }
            });
        }

        void EnableDrop(PinWindow window)
        {
            window.AllowDrop = true;
            window.DragEnter += delegate(object sender, DragEventArgs e) {
                if (e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.Bitmap) ||
                    e.Data.GetDataPresent(DataFormats.UnicodeText) || e.Data.GetDataPresent(DataFormats.Text))
                    e.Effect = DragDropEffects.Copy;
            };
            window.DragDrop += delegate(object sender, DragEventArgs e) {
                try { Import(e.Data); }
                catch (Exception ex) { MessageBox.Show(ex.Message, "无法贴图"); }
            };
        }

        internal void Import(IDataObject data)
        {
            if (data != null)
            {
                var files = data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && OpenFiles(files)) return;
                var image = data.GetData(DataFormats.Bitmap) as Image;
                if (image != null)
                {
                    Place(new Bitmap(image));
                    return;
                }
                string text=data.GetData(DataFormats.UnicodeText) as string ?? data.GetData(DataFormats.Text) as string;
                if(text!=null) { Place(PinCards.Render(text),text); return; }
            }
            throw new InvalidDataException("未找到可贴图的图片、文件或文本。");
        }

        bool OpenFiles(string[] files,bool cards=false)
        {
            int opened = 0;
            foreach (string file in files)
            {
                if (string.IsNullOrEmpty(file) || file.Length < 3 || file[1] != ':' || file[2] != '\\') continue;
                switch (cards ? "" : Path.GetExtension(file).ToLowerInvariant())
                {
                    case ".webp":
                        var tool=WebPDecoder ?? MediaTool.Choose(null,AppStorage.Root);
                        if(tool==null)return true;
                        using(var stream=File.OpenRead(file))
                        {
                            var webp=new AnimatedWebP(stream).Decode(tool);
                            if(webp.Count>1)Place(webp.Current,null,null,webp);
                            else using(webp)Place(new Bitmap(webp.Current));
                        }
                        opened++;
                        continue;
                    case ".jpg": case ".jpeg": case ".bmp": case ".png": case ".apng":
                    case ".tif": case ".tiff": case ".gif": break;
                    default:
                        var info=new FileInfo(file);
                        if(!info.Exists)continue;
                        string caption=info.Name+"\r\n"+info.Length.ToString("N0")+" 字节\r\n"+
                            info.LastWriteTime.ToString("yyyy-MM-dd HH:mm");
                        Place(PinCards.Render(caption),null,info.FullName);
                        opened++;
                        continue;
                }
                using (var input = File.OpenRead(file))
                {
                    if(input.Length>=8 && input.ReadByte()==137)
                    {
                        input.Position=0;
                        var png=AnimatedPng.Read(input);
                        if(png!=null)
                        {
                            Place(png.Current,null,null,png);
                            opened++;
                            continue;
                        }
                    }
                    input.Position=0;
                    using (var image = Image.FromStream(input, false, true))
                    {
                        if ((long)image.Width * image.Height > 64000000)
                            throw new InvalidDataException("图片超过 6400 万像素，请先缩小图片。");
                        var animation=PinAnimation.Gif(image);
                        if(animation==null)Place(new Bitmap(image));
                        else Place(animation.Current,null,null,animation);
                        opened++;
                    }
                }
            }
            return opened != 0;
        }

        void Place(Bitmap bitmap,string text=null,string file=null,PinAnimation animation=null)
        {
            try
            {
                Rectangle work = Screen.FromPoint(Cursor.Position).WorkingArea;
                int offset = windows.Count % 8 * 22;
                int x = Math.Max(0, (work.Width - bitmap.Width) / 2 + offset);
                int y = Math.Max(0, (work.Height - bitmap.Height) / 2 + offset);
                var area = new Rectangle(work.Left + x, work.Top + y, bitmap.Width, bitmap.Height);
                Add(new PinDocument(animation==null?bitmap:null, area, null, null) { Animation=animation, SourceText=text, SourceFile=file, Sensitive=text!=null || file!=null });
            }
            catch { if(animation!=null)animation.Dispose(); else bitmap.Dispose(); throw; }
        }
    }
}

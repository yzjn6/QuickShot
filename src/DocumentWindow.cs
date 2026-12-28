using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed class DocumentPictures
    {
        internal readonly System.Collections.Generic.Dictionary<string,Rectangle> Boxes=
            new System.Collections.Generic.Dictionary<string,Rectangle>();
        internal bool Limited;
        internal readonly System.Collections.Generic.Dictionary<string,byte[]> pictures=
            new System.Collections.Generic.Dictionary<string,byte[]>();
        long pictureBytes;
        internal string Add(Bitmap source,Rectangle box)
        {
            box.Intersect(new Rectangle(Point.Empty,source.Size));
            if(box.Width<2 || box.Height<2 || (long)box.Width*box.Height>4000000)
                throw new InvalidDataException("请在图内选择不超过 400 万像素的区域。");
            using(var crop=source.Clone(box,PixelFormat.Format32bppArgb))
            using(var stream=new MemoryStream())
            {
                crop.Save(stream,ImageFormat.Png);
                string id="img-"+Guid.NewGuid().ToString("N").Substring(0,10);
                if(pictureBytes+stream.Length>32*1024*1024)
                    throw new InvalidDataException("本次编辑已达到 32 MiB 插图上限，请先导出。");
                pictures.Add(id,stream.ToArray());
                pictureBytes+=stream.Length;
                Boxes.Add(id,box);
                return "!["+id+"]["+id+"]";
            }
        }

    }

    internal sealed class DocumentWindow : Form
    {
        readonly Bitmap source;
        readonly PictureBox preview=new PictureBox { Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,
            BackColor=Color.FromArgb(38,40,44) };
        internal readonly RichTextBox Editor=new RichTextBox { Dock=DockStyle.Fill,DetectUrls=false,AcceptsTab=true };
        readonly Label status=new Label { Dock=DockStyle.Bottom,Height=26,Text="在原图拖选图片，可插入到光标处。导出前请核对识别结果。" };
        readonly DocumentPictures assets;
        Point start;
        Rectangle selection;

        internal DocumentWindow(Bitmap image,string markdown,DocumentPictures pictures=null)
        {
            ReaderStyle.Window(this);
            source=image;
            assets=pictures??new DocumentPictures();
            status.Height=36;
            status.Padding=new Padding(12,6,0,0);
            if(assets.Limited)status.Text="已达插图容量限制，部分图片未插入。";
            else if(assets.Boxes.Count>0)status.Text="已提取 "+assets.Boxes.Count+" 张插图，删除图片标记即可移除。";
            Editor.BorderStyle=BorderStyle.None;
            Editor.Font=new Font("Microsoft YaHei UI",11f);
            Editor.BackColor=Theme.Bg;
            Editor.ForeColor=Theme.Icon;
            Text="QuickShot · 文档校正";
            Size=new Size(1080,640);
            StartPosition=FormStartPosition.CenterParent;
            var split=new SplitContainer { Dock=DockStyle.Fill,Width=1040,SplitterDistance=500 };
            split.Panel1.Controls.Add(preview);
            split.Panel2.Padding=new Padding(14);
            split.Panel2.Controls.Add(Editor);
            Controls.Add(split);
            Controls.Add(status);
            var bar=new FlowLayoutPanel { Dock=DockStyle.Top,AutoSize=true };
            Controls.Add(bar);
            var save=new Button { AutoSize=true,Text="导出 Markdown" };
            var copy=new Button { AutoSize=true,Text="复制 Markdown" };
            var insert=new Button { AutoSize=true,Text="插入选区图片",Enabled=false };
            bar.Padding=new Padding(10,8,10,8);
            var word=new Button { Text="导出 Word" };
            ReaderStyle.Action(word,true);
            ReaderStyle.Action(save,false);
            ReaderStyle.Action(copy,false);
            ReaderStyle.Action(insert,false);
            bar.Controls.AddRange(new Control[]{insert,copy,save,word});
            Editor.Text=markdown;
            preview.Image=image;
            preview.MouseDown+=delegate(object sender,MouseEventArgs e) {
                if(e.Button==MouseButtons.Left) { start=e.Location; selection=Rectangle.Empty; insert.Enabled=false; preview.Invalidate(); }
            };
            preview.MouseMove+=delegate(object sender,MouseEventArgs e) {
                if(e.Button!=MouseButtons.Left)return;
                selection=Rectangle.FromLTRB(Math.Min(start.X,e.X),Math.Min(start.Y,e.Y),
                    Math.Max(start.X,e.X),Math.Max(start.Y,e.Y));
                insert.Enabled=selection.Width>2 && selection.Height>2;
                preview.Invalidate();
            };
            Editor.TextChanged+=delegate { preview.Invalidate(); };
            preview.Paint+=delegate(object sender,PaintEventArgs e) {
                float scale=Math.Min((float)preview.Width/image.Width,(float)preview.Height/image.Height);
                string body=Editor.Text;
                foreach(var pair in assets.Boxes)
                {
                    if(!body.Contains("]["+pair.Key+"]"))continue;
                    Rectangle box=pair.Value;
                    e.Graphics.DrawRectangle(Pens.DeepSkyBlue,(preview.Width-image.Width*scale)/2+box.X*scale,
                        (preview.Height-image.Height*scale)/2+box.Y*scale,box.Width*scale,box.Height*scale);
                }
                if(insert.Enabled)e.Graphics.DrawRectangle(Pens.OrangeRed,selection);
            };
            insert.Click+=delegate {
                try
                {
                    float scale=Math.Min((float)preview.Width/image.Width,(float)preview.Height/image.Height);
                    float x=(preview.Width-image.Width*scale)/2,y=(preview.Height-image.Height*scale)/2;
                    Insert(Rectangle.FromLTRB((int)Math.Floor((selection.Left-x)/scale),(int)Math.Floor((selection.Top-y)/scale),
                        (int)Math.Ceiling((selection.Right-x)/scale),(int)Math.Ceiling((selection.Bottom-y)/scale)));
                }
                catch(Exception ex) { status.Text=ex.Message; }
            };
            preview.Resize+=delegate { insert.Enabled=false; selection=Rectangle.Empty; };
            copy.Click+=delegate {
                try { Clipboard.SetText(Serialize()); status.Text="已复制"; }
                catch { status.Text="无法写入剪贴板。"; }
            };
            word.Click+=delegate { Save(true); };
            save.Click+=delegate { Save(false); };
        }

        void Save(bool word)
        {
                using(var dialog=new SaveFileDialog { Filter=word?"Word|*.docx":"Markdown|*.md",
                    RestoreDirectory=true,FileName=word?"QuickShot.docx":"QuickShot.md" })
                {
                    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                    try { Export(dialog.FileName); status.Text="已保存"; }
                    catch(Exception ex) { status.Text=ex.Message; }
                }
        }

        internal void Insert(Rectangle box)
        {
            Editor.SelectedText=assets.Add(source,box);
        }

        internal string Serialize()
        {
            string body=Editor.Text;
            var output=new StringBuilder(body);
            foreach(var item in assets.pictures)
            {
                string id=item.Key;
                if(!System.Text.RegularExpressions.Regex.IsMatch(body,@"!\[[^\]\r\n]*\]\["+id+@"\]"))continue;
                output.AppendLine().AppendLine().Append("[").Append(id).Append("]: data:image/png;base64,")
                    .AppendLine(Convert.ToBase64String(item.Value));
            }
            return output.ToString();
        }

        internal void Export(string path)
        {
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                if(string.Equals(Path.GetExtension(path),".docx",StringComparison.OrdinalIgnoreCase))
                    new WordDocument(assets).Save(temp,Editor.Text);
                else File.WriteAllText(temp,Serialize(),new UTF8Encoding(false));
                if(File.Exists(path))File.Replace(temp,path,null); else File.Move(temp,path);
            }
            finally { if(File.Exists(temp))File.Delete(temp); }
        }
    }
}

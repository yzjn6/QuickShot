using System;
using System.Drawing;
using System.Collections.Generic;
using System.IO;

namespace QuickShot
{
    static class DocumentTest
    {
        static RecognizedLine Line(string text,int y,int h)
        {
            return new RecognizedLine { Text=text,Bounds=new Rectangle(20,y,230,h) };
        }

        [STAThread]
        static int Main()
        {
            using(var image=new Bitmap(520,450))
            {
                using(var g=Graphics.FromImage(image))
                {
                    g.Clear(Color.White);
                    g.FillRectangle(Brushes.Coral,30,300,120,80);
                }
                var md=DocumentMarkdown.Read(image,new List<RecognizedLine> {
                    Line("文档标题",10,44),Line("这是第一段",80,20),Line("的第二行",110,20),
                    Line("• 条目",160,20),Line("2. 第二项",190,20),Line("<img src=x>",230,20)
                });
                if(!md.Contains("# 文档标题") || !md.Contains("这是第一段的第二行") ||
                    !md.Contains("- 条目") || !md.Contains("2. 第二项") || md.Contains("<img"))return 1;
                var columns=new List<RecognizedLine> {
                    new RecognizedLine { Text="跨栏标题",Bounds=new Rectangle(15,0,480,35) },
                    new RecognizedLine { Text="跨栏结尾",Bounds=new Rectangle(15,180,480,18) }
                };
                for(int i=0;i<3;i++)
                {
                    columns.Add(new RecognizedLine { Text="右"+i,Bounds=new Rectangle(290,50+i*25,190,19) });
                    columns.Add(new RecognizedLine { Text="左"+i,Bounds=new Rectangle(15,51+i*25,185,19) });
                }
                var ordered=DocumentMarkdown.Read(image,columns);
                if(!ordered.StartsWith("# 跨栏标题") || !ordered.Contains("左0左1左2"+Environment.NewLine+
                    Environment.NewLine+"右0右1右2") || !ordered.Trim().EndsWith("跨栏结尾"))return 6;
                Console.WriteLine("two columns with offset rows and spanning heading/footer ok");
                using(var grids=new Bitmap(500,700))
                {
                    using(var g=Graphics.FromImage(grids))
                    {
                        g.Clear(Color.White);
                        foreach(int top in new[]{30,480})
                        {
                            for(int i=0;i<3;i++)
                            {
                                g.DrawLine(Pens.Black,20+i*130,top,20+i*130,top+100);
                                g.DrawLine(Pens.Black,20,top+i*50,280,top+i*50);
                            }
                        }
                    }
                    var page=DocumentMarkdown.Read(grids,new List<RecognizedLine>{
                        Line("第一表",40,20),Line("表间说明",220,20),Line("第二表",490,20)});
                    if(page.Split(new[]{"| --- | --- |"},StringSplitOptions.None).Length!=3 ||
                        page.IndexOf("第一表")<0 || page.IndexOf("表间说明")<=page.IndexOf("第一表") ||
                        page.IndexOf("第二表")<=page.IndexOf("表间说明"))return 7;
                    Console.WriteLine("two isolated grids and intervening prose ok");
                }
                var assets=new DocumentPictures();
                var auto=DocumentMarkdown.Read(image,new List<RecognizedLine>{
                    Line("插图前",210,18),Line("图注",399,18)},assets);
                if(assets.Boxes.Count!=1 || !assets.Boxes.ContainsValue(new Rectangle(30,300,120,80)) ||
                   auto.IndexOf("![img-")<=auto.IndexOf("插图前") || auto.IndexOf("图注")<=auto.IndexOf("![img-"))return 8;
                using(var view=new DocumentWindow(image,auto,assets))
                {
                    view.Show();
                    view.Refresh();
                    if(!view.Serialize().Contains("base64,"))return 9;
                    view.Editor.Text="删除图片";
                    if(view.Serialize().Contains("base64,"))return 10;
                }
                var excluded=new DocumentPictures();
                DocumentMarkdown.Read(image,new List<RecognizedLine>{Line("已识别文字",315,18)},excluded);
                if(excluded.Boxes.Count!=0)return 11;
                Console.WriteLine("figure extraction, ordering, OCR exclusion and removal ok");
                using(var word=new DocumentWindow(image,"# 标题\n\n"+auto+"\n| 内容 | 数量 |\n| --- | --- |\n| A\\|B<br>第二行 | 0012 |\n",assets))
                {
                    word.Editor.AppendText("手动修订 &lt;tag&gt; &amp; =1+1");
                    word.Export("_local_/document-test.docx");
                }
                string path=Path.GetTempFileName();
                try
                {
                    using(var editor=new DocumentWindow(image,md))
                    {
                        editor.Show();
                        editor.Editor.AppendText("人工校正");
                        editor.Insert(new Rectangle(30,300,120,80));
                        if(editor.Editor.Text.Contains("base64,"))return 4;
                        editor.Export(path);
                        editor.Editor.Text=md;
                        if(editor.Serialize().Contains("base64,"))return 5;
                    }
                    string saved=File.ReadAllText(path);
                    if(!saved.Contains("人工校正") || !saved.Contains("![img-"))return 2;
                    int start=saved.IndexOf("base64,")+7;
                    using(var stream=new MemoryStream(Convert.FromBase64String(saved.Substring(start))))
                    using(var picture=new Bitmap(stream))
                        if(picture.Width!=120 || picture.Height!=80 || picture.GetPixel(10,10).ToArgb()!=Color.Coral.ToArgb())return 3;
                }
                finally { File.Delete(path); }
                Console.WriteLine("Markdown heading, paragraph, lists, HTML escaping, correction and PNG readback ok");
            }
            return 0;
        }
    }
}

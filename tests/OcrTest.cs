using System;
using System.Drawing;
using System.Threading;
namespace QuickShot
{
    static class OcrTest
    {
        [STAThread]
        static int Main()
        {
            Console.WriteLine(string.Join(",",LocalOcr.Languages()));
            using (var image = new Bitmap(870,3300))
            using (var font = new Font("Microsoft YaHei",32))
            {
                using (var g = Graphics.FromImage(image))
                {
                    g.Clear(Color.White);
                    g.DrawString("截图测试",font,Brushes.Black,30,45);
                    g.DrawString("QuickShot 2026",font,Brushes.Black,30,2825);
                    g.DrawString("文件保存",font,Brushes.Black,30,3150);
                }
                var lines = LocalOcr.Read(image,"zh-Hans-CN",CancellationToken.None);
                foreach (var line in lines) Console.WriteLine(line.Text + " " + line.Bounds);
                if (lines.Count != 3 || lines[0].Text != "截图测试" || lines[2].Text != "文件保存" ||
                    lines[2].Bounds.Top < 3100) return 1;
                var english = LocalOcr.Read(image,"en-US",CancellationToken.None);
                if (!english.Exists(line => line.Text.Contains("2026"))) return 2;
                try { LocalOcr.Read(image,"en-US",new CancellationToken(true)); return 3; }
                catch (OperationCanceledException) { }
                using (var view = new OcrWindow(image,false))
                using (var timer = new System.Windows.Forms.Timer { Interval=100 })
                {
                    var split = (System.Windows.Forms.SplitContainer)view.Controls[0];
                    var output = (System.Windows.Forms.RichTextBox)split.Panel2.Controls[0];
                    int ticks = 0;
                    timer.Tick += delegate {
                        if (output.Text.Contains("文件保存") || ++ticks > 100) view.Close();
                    };
                    timer.Start();
                    view.ShowDialog();
                    if (!output.Text.Contains("截图测试") || output.ReadOnly) return 4;
                    Console.WriteLine("OCR dialog and editable text ok");
                }
            }
            return 0;
        }
    }
}

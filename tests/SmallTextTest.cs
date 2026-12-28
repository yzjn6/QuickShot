using System;
using System.Drawing;
using System.Drawing.Text;
using System.Threading;
namespace QuickShot
{
    static class SmallTextTest
    {
        [STAThread] static int Main()
        {
            if (!ScreenOcr.Available) return 2;
            var labels=new[]{"复制图像","保存图像","向右旋转","向左旋转","水平翻转","垂直翻转","鼠标穿透","窗口阴影","设置标题","关闭"};
            using (var bmp=new Bitmap(270,300))
            using (var g=Graphics.FromImage(bmp))
            using (var font=new Font("Microsoft YaHei UI",13,GraphicsUnit.Pixel))
            {
                g.Clear(Color.White);
                g.TextRenderingHint=TextRenderingHint.ClearTypeGridFit;
                for (int i=0;i<labels.Length;i++) g.DrawString(labels[i],font,Brushes.Black,28,10+28*i);
                var tags=LocalOcr.Languages();
                if (tags.Count>0) Measure(bmp,labels,tags[0]);
                if (Measure(bmp,labels,ScreenOcr.Auto)<9) return 1;
                g.Clear(Color.White);
                using (var tiny=new Font("Microsoft YaHei UI",11,GraphicsUnit.Pixel))
                {
                    for (int i=0;i<labels.Length;i++)
                    {
                        g.DrawString(labels[i],tiny,i%2==0 ? Brushes.Black : Brushes.Blue,24,8+24*i);
                        g.DrawString(i.ToString(),tiny,Brushes.Black,165,8+24*i);
                    }
                    if (Measure(bmp,labels,ScreenOcr.Auto)<9) return 5;
                }
                using (var trace=new Bitmap(760,155))
                using (var draw=Graphics.FromImage(trace))
                using (var mono=new Font("Consolas",17,GraphicsUnit.Pixel))
                {
                    draw.Clear(Color.FromArgb(30,30,30));
                    draw.TextRenderingHint=TextRenderingHint.ClearTypeGridFit;
                    string[] stack={"System.InvalidOperationException: Cannot create handle",
                        "at QuickShot.Editor.Close()","at QuickShot.Program.Main(String[] args)"};
                    for (int i=0;i<stack.Length;i++)
                        draw.DrawString(stack[i],mono,Brushes.White,i==0?12:50,10+i*27);
                    draw.DrawString("无法创建窗口句柄",font,Brushes.White,12,114);
                    var raw=ScreenOcr.Read(trace,ScreenOcr.Auto,CancellationToken.None);
                    var rows=TextLayout.Rows(raw);
                    foreach (var row in rows) Console.WriteLine(">"+row.Text);
                    if (!raw.Exists(line=>line.Confidence.HasValue) || rows.Count!=5 ||
                        rows[0].Text!=stack[0] || rows[1].Text!="    "+stack[1] ||
                        rows[2].Text!="    "+stack[2] || rows[3].Text!="" ||
                        rows[4].Text!="无法创建窗口句柄") return 6;
                }
                using (var tall=new Bitmap(480,3600))
                using (var graphics=Graphics.FromImage(tall))
                using (var large=new Font("Microsoft YaHei UI",24,GraphicsUnit.Pixel))
                {
                    graphics.Clear(Color.White);
                    int[] positions={15,1100,1160,1280,2220,2400,3500};
                    for (int j=0;j<positions.Length;j++) graphics.DrawString(labels[j],large,Brushes.Black,18,positions[j]);
                    var detected=ScreenOcr.Read(tall,ScreenOcr.Auto,CancellationToken.None);
                    foreach(var line in detected) Console.WriteLine(line.Text+" @ "+line.Bounds.Top);
                    if (detected.Count!=positions.Length) return 3;
                    for (int j=0;j<positions.Length;j++)
                        if (detected[j].Text!=labels[j] || Math.Abs(detected[j].Bounds.Top-positions[j])>10 ||
                            detected[j].Words==null || Math.Abs(detected[j].Words[0].Bounds.Top-positions[j])>12) return 4;
                }
                return 0;
            }
        }
        static int Measure(Bitmap bmp,string[] labels,string language)
        {
            var lines=ScreenOcr.Read(bmp,language,CancellationToken.None);
            if (language==ScreenOcr.Auto && !lines.Exists(line=>line.Confidence.HasValue))
                throw new Exception("Enhanced model unavailable, system fallback detected");
            int count=0;
            foreach (var label in labels)
                if (lines.Exists(line=>line.Text==label)) count++;
            Console.WriteLine(language+" "+count+"/"+labels.Length+" "+string.Join(" ",lines.ConvertAll(line=>line.Text)));
            return count;
        }
    }
}

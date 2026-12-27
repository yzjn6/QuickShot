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
                return Measure(bmp,labels,ScreenOcr.Auto)>=9 ? 0 : 1;
            }
        }
        static int Measure(Bitmap bmp,string[] labels,string language)
        {
            var lines=ScreenOcr.Read(bmp,language,CancellationToken.None);
            int count=0;
            foreach (var label in labels)
                if (lines.Exists(line=>line.Text==label)) count++;
            Console.WriteLine(language+" "+count+"/"+labels.Length+" "+string.Join(" ",lines.ConvertAll(line=>line.Text)));
            return count;
        }
    }
}

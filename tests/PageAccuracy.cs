using System;
using System.Drawing;
using System.Threading;
namespace QuickShot
{
    internal static class PageAccuracy
    {
        [STAThread]
        static int Main()
        {
            using(var page=new Bitmap(1080,820))
            using(var font=new Font("Microsoft YaHei UI",26,GraphicsUnit.Pixel))
            using(var title=new Font("Microsoft YaHei UI",46,GraphicsUnit.Pixel))
            {
                string[] paragraphs={"春天的第一场雨","小路两旁都是花","今天是星期三","我们一起去公园","湖面倒映着白云","阳光穿过树叶"};
                string[] cells={"名称","数量","苹果","0012","香蕉","1024","城市","编号","杭州","0089","上海","2026"};
                using(var g=Graphics.FromImage(page))
                {
                    g.Clear(Color.White);
                    g.DrawString("本月统计报告",title,Brushes.Black,380,20);
                    for(int n=0;n<6;n++)g.DrawString(paragraphs[n],font,Brushes.Black,45+540*(n/3),110+44*(n%3));
                    for(int i=0;i<2;i++)
                    {
                        int x=25+i*540;
                        for(int j=0;j<3;j++)g.DrawLine(Pens.Black,x+235*j,300,x+235*j,570);
                        for(int j=0;j<=3;j++)g.DrawLine(Pens.Black,x,300+90*j,x+470,300+90*j);
                        for(int n=0;n<6;n++)
                            g.DrawString(cells[6*i+n],font,Brushes.Black,x+50+235*(n%2),325+90*(n/2));
                    }
                    g.FillRectangle(Brushes.SteelBlue,65,620,280,120);
                    g.FillEllipse(Brushes.Coral,110,650,60,60);
                }
                var lines=ScreenOcr.Read(page,ScreenOcr.Auto,CancellationToken.None);
                if(!lines.Exists(line=>line.Confidence.HasValue))return 1;
                var assets=new DocumentPictures();
                string md=DocumentMarkdown.Read(page,lines,assets);
                Console.WriteLine(md);
                int off=0,hits=0;
                foreach(string label in paragraphs)
                {
                    int at=md.IndexOf(label,off,StringComparison.Ordinal);
                    if(at>=0) { hits++; off=at+label.Length; }
                }
                var tables=TableLayout.Grids(page,lines);
                int correct=0;
                for(int i=0;i<Math.Min(tables.Count,2);i++)
                    for(int n=0;n<6;n++)
                        if(tables[i].Rows>n/2 && tables[i].Values[n/2,n%2]==cells[6*i+n])correct++;
                Console.WriteLine("ordered lines {0}/6, grids {1}, exact cells {2}/12, figures {3}",hits,tables.Count,correct,assets.Boxes.Count);
                return hits==6 && tables.Count==2 && correct==12 && assets.Boxes.Count==1 && (md.StartsWith("# 本月统计报告") || md.StartsWith("## 本月统计报告")) ? 0 : 2;
            }
        }
    }
}

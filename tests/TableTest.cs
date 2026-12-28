using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;

namespace QuickShot
{
    static class TableTest
    {
        static RecognizedLine Word(string text,int x,int y)
        {
            return new RecognizedLine { Text=text,Bounds=new Rectangle(x,y,55,30) };
        }
        [STAThread]
        static int Main(string[] args)
        {
            using(var image=new Bitmap(761,341))
            using(var font=new Font("Microsoft YaHei",23))
            {
                using(var g=Graphics.FromImage(image))
                {
                    g.Clear(Color.White);
                    foreach(int x in new[]{20,500,740})g.DrawLine(Pens.Black,x,20,x,320);
                    g.DrawLine(Pens.Black,260,120,260,320);
                    foreach(int y in new[]{20,120,320})g.DrawLine(Pens.Black,20,y,740,y);
                    g.DrawLine(Pens.Black,20,220,500,220);
                    g.DrawString("Sales",font,Brushes.Black,200,44);
                    g.DrawString("Total",font,Brushes.Black,550,44);
                    g.DrawString("1123",font,Brushes.Black,60,145);
                    g.DrawString("4567",font,Brushes.Black,310,145);
                    g.DrawString("8901",font,Brushes.Black,560,188);
                }
                var lines=LocalOcr.Read(image,"en-US",CancellationToken.None);
                string markdown=DocumentMarkdown.Read(image,lines);
                if(!markdown.Contains("| --- | --- | --- |") || !markdown.Contains("1123 | 4567 | 8901"))return 12;
                var table=TableLayout.Read(image,lines);
                if(!table.Ruled || table.Rows!=3 || table.Columns!=3 || table.Merges.Count!=2)return 1;
                if(table.Span(1,0).Width!=2 || table.Span(2,2).Height!=2)return 2;
                Console.WriteLine(string.Join("|",table.Values[0,0],table.Values[1,0],table.Values[1,1],table.Values[1,2]));
                if(table.Values[1,0]!="1123" || table.Values[1,1]!="4567" || table.Values[1,2]!="8901")return 3;
                using(var editor=new TableWindow(image,table))
                using(var stream=new System.IO.MemoryStream())
                {
                    editor.Show();
                    editor.Refresh();
                    if(!editor.Grid[1,0].ReadOnly || !editor.Grid[2,2].ReadOnly)return 5;
                    editor.Grid.CurrentCell=editor.Grid[0,0];
                    editor.Unmerge();
                    if(editor.Grid[1,0].ReadOnly)return 6;
                    editor.Grid[1,0].Value="金额";
                    editor.Grid[1,0].Selected=true;
                    editor.Merge();
                    if(!editor.Grid[1,0].ReadOnly || !editor.Grid[0,0].Value.ToString().Contains("金额"))return 7;
                    editor.Grid[0,2].Value="=1+1";
                    editor.Grid[1,2].Value="含逗号,和\"引号\"";
                    editor.Csv(stream);
                    string csv=System.Text.Encoding.UTF8.GetString(stream.ToArray());
                    if(!csv.Contains("\"'=1+1\"") || !csv.Contains("含逗号,和\"\"引号\"\""))return 8;
                    editor.Grid[0,1].Value="007";
                    using(var file=System.IO.File.Create(args[0]))editor.Xlsx(file);
                    Console.WriteLine("table editor, merge corrections, CSV quoting and formula safety ok");
                }
                using(var g=Graphics.FromImage(image))g.Clear(Color.White);
                var plain=TableLayout.Read(image,new List<RecognizedLine> {
                    Word("金额",420,45),Word("项目",40,42),Word("007",420,155),Word("测试",40,155) });
                if(plain.Ruled || plain.Rows!=2 || plain.Columns!=2 || plain.Values[1,1]!="007" ||
                    plain.Values[0,0]!="项目")return 4;
                using(var editor=new TableWindow(image,plain))
                {
                    editor.Show();
                    editor.Grid.CurrentCell=editor.Grid[0,0];
                    editor.ChangeAxis(true,true);
                    if(editor.Grid.ColumnCount!=3 || (string)editor.Grid[2,1].Value!="007")return 9;
                    editor.Grid[1,0].Value="详情";
                    editor.ChangeAxis(true,false);
                    if((string)editor.Grid[0,0].Value!="项目"+Environment.NewLine+"详情")return 10;
                    editor.ChangeAxis(false,true);
                    editor.ChangeAxis(false,false);
                    if(editor.Grid.RowCount!=2 || (string)editor.Grid[1,1].Value!="007")return 11;
                    Console.WriteLine("row and column correction retained edited content");
                }
                using(var g=Graphics.FromImage(image))
                {
                    g.Clear(Color.White);
                    foreach(int left in new[]{20,400})
                        for(int n=0;n<3;n++)
                        {
                            g.DrawLine(Pens.Black,left+n*140,30,left+n*140,250);
                            g.DrawLine(Pens.Black,left,30+n*110,left+280,30+n*110);
                        }
                }
                var grids=TableLayout.Grids(image,new List<RecognizedLine>{Word("一",40,65),Word("二",445,65)});
                if(grids.Count!=2)return 13;
                var joined=TableLayout.Grids(image,new List<RecognizedLine>{
                    new RecognizedLine { Text="AC 45 0012",Bounds=new Rectangle(40,65,235,30),
                        Words=new List<RecognizedLine> {Word("A",40,65),Word("C",53,65),Word("4",75,65),
                            Word("5",87,65),Word("0",186,65),Word("0",199,65),Word("1",211,65),Word("2",225,65)} } });
                if(joined[0].Values[0,0]!="AC 45" || joined[0].Values[0,1]!="0012")return 16;
                Console.WriteLine("glyphs across cell borders retain only original internal spaces");
                using(var editor=new TableWindow(image,grids))
                {
                    editor.Show();
                    editor.Grid[0,0].Value="甲";
                    editor.Sheet.SelectedIndex=1;
                    if((string)editor.Grid[0,0].Value!="二")return 14;
                    editor.Grid[0,0].Value="乙";
                    editor.Grid.CurrentCell=editor.Grid[0,0];
                    editor.ChangeAxis(true,true);
                    editor.Grid[2,1].Value="0012";
                    editor.Sheet.SelectedIndex=0;
                    if((string)editor.Grid[0,0].Value!="甲" || editor.Grid.ColumnCount!=2)return 15;
                    using(var stream=System.IO.File.Create(args[0]+".multi.xlsx"))editor.Xlsx(stream);
                }
                Console.WriteLine("local OCR, horizontal and vertical merges, borderless reading order ok");
            }
            return 0;
        }
    }
}

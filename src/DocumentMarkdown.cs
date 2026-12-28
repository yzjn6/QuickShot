using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Text.RegularExpressions;

namespace QuickShot
{
    internal static class DocumentMarkdown
    {
        static string Literal(string value)
        {
            return Regex.Replace((value??"").Replace("&","&amp;").Replace("<","&lt;").Replace(">","&gt;"),
                @"[\\`*_{}\[\]()#+.!|~-]",m=>"\\"+m.Value);
        }

        static string Table(TableLayout table)
        {
            var output=new StringBuilder();
            for(int r=0;r<table.Rows;r++)
            {
                output.Append("|");
                for(int c=0;c<table.Columns;c++)
                    output.Append(" "+Literal(table.Values[r,c]).Replace("\r\n","<br>").Replace("\n","<br>")+" |");
                output.AppendLine();
                if(r==0)
                {
                    output.Append("|");
                    for(int c=0;c<table.Columns;c++)output.Append(" --- |");
                    output.AppendLine();
                }
            }
            return output.ToString();
        }

        // Within each section, split only at persistent gutters between overlapping text columns.
        static void Columns(List<RecognizedLine> band,int normal,List<RecognizedLine> result,int depth)
        {
            if (band.Count>=6 && depth<4)
            {
                var spans=band.ConvertAll(line=>line.Bounds);
                spans.Sort((a,b)=>a.Left.CompareTo(b.Left));
                int edge=spans[0].Right, gap=normal, split=0;
                for(int i=1;i<spans.Count;i++)
                {
                    if(i>=3 && spans.Count-i>=3 && spans[i].Left-edge>gap)
                    {
                        gap=spans[i].Left-edge;
                        split=edge+gap/2;
                    }
                    edge=Math.Max(edge,spans[i].Right);
                }
                if(split>0)
                {
                    var left=band.FindAll(line=>line.Bounds.Right<=split);
                    var right=band.FindAll(line=>line.Bounds.Left>split);
                    int overlap=Math.Min(left[left.Count-1].Bounds.Bottom,right[right.Count-1].Bounds.Bottom)
                        -Math.Max(left[0].Bounds.Top,right[0].Bounds.Top);
                    if(overlap>=normal*2 && left.Exists(l=>l.Bounds.Width>=normal*4) &&
                        right.Exists(l=>l.Bounds.Width>=normal*4))
                    {
                        Columns(left,normal,result,depth+1);
                        Columns(right,normal,result,depth+1);
                        return;
                    }
                }
            }
            result.AddRange(band);
        }

        static List<RecognizedLine> ReadingOrder(List<RecognizedLine> lines,int normal,int width)
        {
            var ordered=new List<RecognizedLine>();
            var band=new List<RecognizedLine>();
            foreach(var line in lines)
            {
                if(line.Text==null || line.Bounds.Width>=width*.65 ||
                   (line.Bounds.Height>=normal*1.45 && line.Bounds.Left<width/2 && line.Bounds.Right>width/2))
                {
                    Columns(band,normal,ordered,0);
                    band.Clear();
                    ordered.Add(line);
                }
                else band.Add(line);
            }
            Columns(band,normal,ordered,0);
            return ordered;
        }

        internal static string Read(Bitmap image,List<RecognizedLine> source,DocumentPictures pictures=null,
            System.Threading.CancellationToken token=default(System.Threading.CancellationToken))
        {
            var lines=new List<RecognizedLine>(source);
            var blocks=new Dictionary<RecognizedLine,string>();
            var figures=pictures==null ? null : new List<Rectangle>();
            foreach(var table in TableLayout.Grids(image,source,figures,token))
            {
                var area=table.Bounds(new Rectangle(0,0,table.Columns,table.Rows));
                lines.RemoveAll(line=>area.Contains(line.Bounds.Left+line.Bounds.Width/2,line.Bounds.Top+line.Bounds.Height/2));
                var block=new RecognizedLine { Bounds=area,Text=null };
                blocks.Add(block,Table(table));
                lines.Add(block);
            }
            if(figures!=null)
                foreach(var figure in figures)
                {
                    token.ThrowIfCancellationRequested();
                    if(lines.Exists(line=>line.Bounds.IntersectsWith(figure)))continue;
                    var block=new RecognizedLine { Bounds=figure };
                    try { blocks.Add(block,pictures.Add(image,figure)); }
                    catch(System.IO.InvalidDataException) { pictures.Limited=true; break; }
                    lines.Add(block);
                }
            lines.Sort((a,b)=>a.Bounds.Top==b.Bounds.Top ? a.Bounds.Left.CompareTo(b.Bounds.Left) :
                a.Bounds.Top.CompareTo(b.Bounds.Top));
            var heights=new List<int>();
            foreach(var line in lines)if(line.Text!=null)heights.Add(line.Bounds.Height);
            heights.Sort();
            int normal=heights.Count==0?16:Math.Max(1,heights[(heights.Count-1)/2]);
            var output=new StringBuilder();
            Rectangle previous=Rectangle.Empty;
            bool paragraph=false,list=false;
            foreach(var line in ReadingOrder(lines,normal,image.Width))
            {
                if(line.Text==null)
                {
                    output.AppendLine().AppendLine().Append(blocks[line]);
                    paragraph=list=false;
                    continue;
                }
                string text=line.Text.Trim();
                if(text.Length==0)continue;
                var bullet=Regex.Match(text,@"^(?:[•●▪◦]|[-*+]\s+|([0-9]{1,5})[.、)]\s*)\s*(.+)$");
                bool heading=line.Bounds.Height>=normal*1.45 && text.Length<=100;
                if(bullet.Success)
                {
                    output.Append(list?Environment.NewLine:Environment.NewLine+Environment.NewLine);
                    output.Append(bullet.Groups[1].Success ? bullet.Groups[1].Value+". " : "- ");
                    output.Append(Literal(bullet.Groups[2].Value));
                }
                else if(heading)
                {
                    output.AppendLine().AppendLine().Append(line.Bounds.Height>=normal*1.8?"# ":"## ").Append(Literal(text));
                }
                else
                {
                    bool continuation=paragraph && line.Bounds.Top-previous.Bottom<normal &&
                        line.Bounds.Top>previous.Top+normal/2 && Math.Abs(line.Bounds.Left-previous.Left)<normal*2;
                    if(!continuation)output.AppendLine().AppendLine();
                    else if(output.Length>0 && output[output.Length-1]<128 && text[0]<128)output.Append(' ');
                    output.Append(Literal(text));
                }
                paragraph=!heading && !bullet.Success;
                list=bullet.Success;
                previous=line.Bounds;
            }
            return output.ToString().Trim()+Environment.NewLine;
        }
    }
}

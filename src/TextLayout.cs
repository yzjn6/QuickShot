using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;

namespace QuickShot
{
    // Presentation only. Keep original detector geometry for tables, documents and redaction.
    internal static class TextLayout
    {
        sealed class Row
        {
            internal Rectangle Bounds;
            internal readonly List<RecognizedLine> Parts=new List<RecognizedLine>();
            internal bool Matches(Rectangle box)
            {
                int overlap=Math.Min(Bounds.Bottom,box.Bottom)-Math.Max(Bounds.Top,box.Top);
                int shorter=Math.Min(box.Height,Bounds.Height);
                return shorter>0 && overlap*2>=shorter && Math.Max(box.Height,Bounds.Height)<=shorter*2;
            }
        }

        static int Median(List<int> values,int fallback)
        {
            if (values.Count==0) return fallback;
            values.Sort();
            return values[(values.Count-1)/2];
        }

        internal static List<RecognizedLine> Rows(List<RecognizedLine> source)
        {
            var parts=source.FindAll(p=>p.Bounds.Width>0 && p.Bounds.Height>0 && !string.IsNullOrWhiteSpace(p.Text));
            parts.Sort((a,b)=>a.Bounds.Top.CompareTo(b.Bounds.Top));
            var rows=new List<Row>();
            var widths=new List<int>();
            var heights=new List<int>();
            int margin=int.MaxValue;
            foreach (var p in parts)
            {
                margin=Math.Min(margin,p.Bounds.Left);
                heights.Add(p.Bounds.Height);
                if (p.Text.Length>=5 && !Array.Exists(p.Text.ToCharArray(),c=>c>127))
                    widths.Add(Math.Max(1,(int)Math.Round((double)p.Bounds.Width/p.Text.Length)));
                var row=rows.Count==0?null:rows[rows.Count-1];
                if (row==null || !row.Matches(p.Bounds))
                {
                    row=new Row { Bounds=p.Bounds };
                    rows.Add(row);
                }
                row.Parts.Add(p);
                row.Bounds=Rectangle.Union(row.Bounds,p.Bounds);
            }
            int height=Median(heights,16);
            int unit=Median(widths,Math.Max(1,height/2));
            var pitches=new List<int>();
            for (int i=1;i<rows.Count;i++)
            {
                int step=rows[i].Bounds.Top-rows[i-1].Bounds.Top;
                if (step>=height*0.75 && step<=height*2.1) pitches.Add(step);
            }
            int pitch=Median(pitches,Math.Max(1,height*3/2));
            var result=new List<RecognizedLine>();
            for (int i=0;i<rows.Count;i++)
            {
                Row row=rows[i];
                row.Parts.Sort((a,b)=>a.Bounds.Left.CompareTo(b.Bounds.Left));
                if (i>0)
                {
                    int delta=row.Bounds.Top-rows[i-1].Bounds.Top;
                    int empty=delta>=pitch*1.7 ? Math.Min(2,(int)Math.Round((double)delta/pitch)-1) : 0;
                    for (int n=0;n<empty;n++) result.Add(new RecognizedLine { Text="",Words=new List<RecognizedLine>() });
                }
                int indent=(int)Math.Round((row.Bounds.Left-margin)/(double)unit);
                var text=new StringBuilder();
                if (indent>=2 && indent<=32) text.Append(' ',indent);
                var words=new List<RecognizedLine>();
                int right=row.Bounds.Left;
                foreach (var p in row.Parts)
                {
                    if (words.Count>0)
                    {
                        int gap=(int)Math.Round((p.Bounds.Left-right)/(double)unit);
                        if (gap>12) text.Append('\t');
                        else text.Append(' ',Math.Max(1,gap));
                    }
                    text.Append(p.Text);
                    if (p.Words==null || p.Words.Count==0) words.Add(p);
                    else words.AddRange(p.Words);
                    right=p.Bounds.Right;
                }
                result.Add(new RecognizedLine { Text=text.ToString(),Bounds=row.Bounds,Words=words });
            }
            return result;
        }
    }
}

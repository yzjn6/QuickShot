using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;

namespace QuickShot
{
    internal static class OcrTiles
    {
        const int Side=1600, Overlap=256;

        static List<int> Starts(int length,out int size)
        {
            int count=Math.Max(1,(int)Math.Ceiling((length-Overlap)/(double)(Side-Overlap)));
            size=count==1 ? length : (int)Math.Ceiling((length-Overlap)/(double)count)+Overlap;
            var result=new List<int>();
            for (int i=0;i<count;i++)
                result.Add(count==1 ? 0 : (int)((long)i*(length-size)/(count-1)));
            return result;
        }

        internal static List<RecognizedLine> Read(Bitmap image,CancellationToken token,
            Func<Bitmap,CancellationToken,List<RecognizedLine>> recognize)
        {
            token.ThrowIfCancellationRequested();
            if (image.Width<=Side && image.Height<=Side) return recognize(image,token);
            var result=new List<RecognizedLine>();
            var edge=new HashSet<RecognizedLine>();
            int width,height;
            var xs=Starts(image.Width,out width);
            var ys=Starts(image.Height,out height);
            foreach (int y in ys)
            {
                foreach (int x in xs)
                {
                    token.ThrowIfCancellationRequested();
                    var tile=new Rectangle(x,y,width,height);
                    List<RecognizedLine> lines;
                    using (var input=image.Clone(tile,image.PixelFormat)) lines=recognize(input,token);
                    var previous=new List<int>();
                    for (int j=0;j<result.Count;j++)
                        if (tile.IntersectsWith(result[j].Bounds)) previous.Add(j);
                    foreach (var line in lines)
                    {
                        line.Bounds.Offset(x,y);
                        if (line.Words!=null)
                            foreach (var word in line.Words) word.Bounds.Offset(x,y);
                        int padding=Math.Max(4,line.Bounds.Height/3);
                        bool clipped=(x>0 && line.Bounds.Left-x<padding) ||
                            (y>0 && line.Bounds.Top-y<padding) ||
                            (tile.Right<image.Width && tile.Right-line.Bounds.Right<padding) ||
                            (tile.Bottom<image.Height && tile.Bottom-line.Bounds.Bottom<padding);
                        if (clipped) edge.Add(line);
                        bool duplicate=false;
                        foreach (int i in previous)
                        {
                            var old=result[i];
                            var a=old.Bounds;
                            var b=line.Bounds;
                            var common=Rectangle.Intersect(a,b);
                            if (common.Width<=0 || common.Height<=0) continue;
                            if (edge.Contains(old)!=clipped &&
                                common.Height*2>=Math.Min(a.Height,b.Height) &&
                                common.Width>=Math.Min(a.Width,b.Width)*.75)
                            {
                                if (!clipped) result[i]=line;
                                duplicate=true;
                                break;
                            }
                            if (common.Height*2<Math.Max(a.Height,b.Height)) continue;
                            if (common.Width>=Math.Min(a.Width,b.Width)*.8)
                            {
                                // Prefer the complete detection over a fragment cut by a tile boundary.
                                if (b.Width>a.Width+4 || (b.Width>=a.Width-4 && line.Text.Length>old.Text.Length))
                                    result[i]=line;
                                duplicate=true;
                                break;
                            }
                            if (common.Width<Math.Min(a.Height,b.Height) || a.Left>=b.Left || a.Right>=b.Right) continue;
                            var joined=Join(old,line,common);
                            if (joined==null) continue;
                            result[i]=joined;
                            duplicate=true;
                            break;
                        }
                        if (!duplicate) result.Add(line);
                    }
                }
            }
            result.Sort((a,b)=>a.Bounds.Top==b.Bounds.Top ? a.Bounds.Left.CompareTo(b.Bounds.Left) :
                a.Bounds.Top.CompareTo(b.Bounds.Top));
            return result;
        }

        static int WordOffset(RecognizedLine row,RecognizedLine word)
        {
            int index=0;
            foreach (var item in row.Words)
            {
                int start=row.Text.IndexOf(item.Text,index,StringComparison.Ordinal);
                if (start<0 || item==word) return start;
                index=start+item.Text.Length;
            }
            return -1;
        }

        static RecognizedLine Join(RecognizedLine a,RecognizedLine b,Rectangle overlap)
        {
            int expected=(int)Math.Round(overlap.Width*(double)b.Text.Length/b.Bounds.Width);
            int limit=Math.Min(a.Text.Length,b.Text.Length);
            int best=0;
            for (int n=Math.Max(2,expected-4);n<=Math.Min(limit,expected+4);n++)
                if (string.CompareOrdinal(a.Text,a.Text.Length-n,b.Text,0,n)==0 &&
                    (best==0 || Math.Abs(expected-n)<Math.Abs(expected-best))) best=n;
            var row=new RecognizedLine { Bounds=Rectangle.Union(a.Bounds,b.Bounds) };
            if (best>0)
            {
                row.Text=a.Text+b.Text.Substring(best);
                return row;
            }
            if (a.Words==null || b.Words==null) return null;
            int middle=overlap.Left+overlap.Width/2;
            var left=a.Words.FindAll(w=>w.Bounds.Left+w.Bounds.Width/2<middle);
            var right=b.Words.FindAll(w=>w.Bounds.Left+w.Bounds.Width/2>=middle);
            if (left.Count==0 || right.Count==0) return null;
            var last=left[left.Count-1];
            int end=WordOffset(a,last);
            int start=WordOffset(b,right[0]);
            if (end<0 || start<0) return null;
            row.Words=left;
            row.Words.AddRange(right);
            end+=last.Text.Length;
            bool space=(end<a.Text.Length && a.Text[end]==' ') || (start>0 && b.Text[start-1]==' ');
            row.Text=a.Text.Substring(0,end)+(space?" ":"")+b.Text.Substring(start);
            return row;
        }
    }
}

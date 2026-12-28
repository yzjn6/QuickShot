using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Runtime.InteropServices;

namespace QuickShot
{
    internal sealed class TableLayout
    {
        internal readonly List<int> X,Y;
        internal readonly string[,] Values;
        internal readonly List<Rectangle> Merges=new List<Rectangle>();
        internal bool Ruled;
        internal int Rows { get { return Y.Count-1; } }
        internal int Columns { get { return X.Count-1; } }

        internal TableLayout(List<int> x,List<int> y)
        {
            X=x; Y=y;
            if(Columns<1 || Rows<1 || Columns>256 || Rows>5000 || Columns*Rows>100000)
                throw new InvalidDataException("表格过大，请缩小识别范围。");
            Values=new string[Rows,Columns];
        }

        internal Rectangle Span(int col,int row)
        {
            foreach(var r in Merges)if(r.Contains(col,row))return r;
            return new Rectangle(col,row,1,1);
        }

        internal Rectangle Bounds(Rectangle span)
        {
            return Rectangle.FromLTRB(X[span.Left],Y[span.Top],X[span.Right],Y[span.Bottom]);
        }

        static byte[] Ink(Bitmap image,CancellationToken token)
        {
            int w=image.Width,h=image.Height;
            if((long)w*h>32000000)throw new InvalidDataException("请框选较小的表格。");
            var map=new byte[w*h];
            var data=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try
            {
                var row=new byte[w*4];
                for(int y=0;y<h;y++)
                {
                    token.ThrowIfCancellationRequested();
                    Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,row.Length);
                    for(int x=0;x<w;x++)
                    {
                        int i=4*x;
                        if(row[i+3]>128 && row[i]+row[i+1]+row[i+2]<675)map[y*w+x]=1;
                    }
                }
            }
            finally { image.UnlockBits(data); }
            return map;
        }

        static List<int> Lines(byte[] ink,int w,int h,bool vertical)
        {
            var lines=new List<int>();
            int length=vertical?h:w,limit=vertical?w:h,first=-1;
            for(int i=0;i<=limit;i++)
            {
                int run=0,best=0;
                if(i<limit)
                    for(int j=0;j<length;j++)
                    {
                        run=ink[vertical?j*w+i:i*w+j]!=0 ? run+1 : 0;
                        best=Math.Max(best,run);
                    }
                if(best>=Math.Max(24,length/4))
                {
                    if(first<0)first=i;
                }
                else if(first>=0)
                {
                    if(i-first<=8 && (lines.Count==0 || first-lines[lines.Count-1]>=8))
                        lines.Add((first+i-1)/2);
                    first=-1;
                }
            }
            return lines;
        }

        static bool Border(byte[] ink,int w,int x,int y,int step,int length)
        {
            int hits=0;
            for(int i=2;i<length-1;i++)hits+=ink[y*w+x+i*step];
            return hits*2>=length-3;
        }

        void DetectMerges(byte[] ink,int width)
        {
            var used=new bool[Rows,Columns];
            for(int y=0;y<Rows;y++)
                for(int x=0;x<Columns;x++)
                {
                    if(used[y,x])continue;
                    int right=x+1,bottom=y+1;
                    while(right<Columns && !used[y,right] &&
                        !Border(ink,width,X[right],Y[y],width,Y[y+1]-Y[y]))right++;
                    while(bottom<Rows)
                    {
                        bool open=true;
                        for(int c=x;c<right;c++)
                            if(used[bottom,c] || Border(ink,width,X[c],Y[bottom],1,X[c+1]-X[c]) ||
                                (c>x && Border(ink,width,X[c],Y[bottom],width,Y[bottom+1]-Y[bottom])))open=false;
                        if(!open)break;
                        bottom++;
                    }
                    if(right==x+1 && bottom==y+1)continue;
                    if(Merges.Count>=2000)throw new InvalidDataException("合并区域过多，请缩小选区。");
                    Merges.Add(Rectangle.FromLTRB(x,y,right,bottom));
                    for(int r=y;r<bottom;r++)for(int c=x;c<right;c++)used[r,c]=true;
                }
        }

        static int Index(List<int> edges,int value)
        {
            int index=edges.BinarySearch(value);
            return index>=0 ? index : ~index-1;
        }

        static List<int> Whitespace(List<RecognizedLine> words,int length,bool horizontal,int gap)
        {
            var edges=new List<int> { 0 };
            var spans=words.ConvertAll(a=>a.Bounds);
            spans.Sort((a,b)=>horizontal?a.Left.CompareTo(b.Left):a.Top.CompareTo(b.Top));
            int end=0;
            foreach(var box in spans)
            {
                int start=horizontal?box.Left:box.Top;
                if(end>0 && start-end>=gap)edges.Add((end+start)/2);
                end=Math.Max(end,horizontal?box.Right:box.Bottom);
            }
            edges.Add(length);
            return edges;
        }

        // Start at long horizontal strokes, then follow connected borders.
        // The temporary marks are removed before measuring merged cells.
        static List<Rectangle> Regions(byte[] ink,int w,int h,CancellationToken token)
        {
            var boxes=new List<Rectangle>();
            var queue=new Queue<int>();
            for(int y=0;y<h;y++)
            {
                token.ThrowIfCancellationRequested();
                int run=0;
                for(int x=0;x<w;x++)
                {
                    int seed=y*w+x;
                    run=ink[seed]==1 ? run+1 : 0;
                    if(run!=24)continue;
                    int l=x,t=y,r=x,b=y;
                    ink[seed]=2;
                    queue.Enqueue(seed);
                    while(queue.Count>0)
                    {
                        token.ThrowIfCancellationRequested();
                        int at=queue.Dequeue(),cx=at%w,cy=at/w;
                        l=Math.Min(l,cx); r=Math.Max(r,cx);
                        t=Math.Min(t,cy); b=Math.Max(b,cy);
                        if(cx>0) Visit(queue,ink,at-1);
                        if(cx+1<w) Visit(queue,ink,at+1);
                        if(cy>0) Visit(queue,ink,at-w);
                        if(cy+1<h) Visit(queue,ink,at+w);
                    }
                    if(r-l>=24 && b-t>=24)boxes.Add(Rectangle.FromLTRB(l,t,r+1,b+1));
                }
            }
            for(int i=0;i<ink.Length;i++)if(ink[i]==2)ink[i]=1;
            boxes.Sort((a,b)=>a.Top==b.Top?a.Left.CompareTo(b.Left):a.Top.CompareTo(b.Top));
            return boxes;
        }

        static void Visit(Queue<int> queue,byte[] ink,int at)
        {
            if(ink[at]!=1)return;
            ink[at]=2;
            queue.Enqueue(at);
        }

        internal static List<TableLayout> Grids(Bitmap image,List<RecognizedLine> lines,List<Rectangle> pictures=null,CancellationToken token=default(CancellationToken))
        {
            var result=new List<TableLayout>();
            var ink=Ink(image,token);
            long budget=ink.Length*2L;
            foreach(var box in Regions(ink,image.Width,image.Height,token))
            {
                token.ThrowIfCancellationRequested();
                if(result.Exists(prev=>prev.Bounds(new Rectangle(0,0,prev.Columns,prev.Rows)).IntersectsWith(box)))continue;
                budget-=(long)box.Width*box.Height;
                if(budget<0 || result.Count>=64)break;
                var crop=new byte[box.Width*box.Height];
                for(int i=0;i<box.Height;i++)
                    Buffer.BlockCopy(ink,(box.Top+i)*image.Width+box.Left,crop,i*box.Width,box.Width);
                var x=Lines(crop,box.Width,box.Height,true);
                var y=Lines(crop,box.Width,box.Height,false);
                if(x.Count<3 || y.Count<3)
                {
                    // Only isolated, fairly dense content on light paper. Avoid text and full-page backgrounds.
                    if(pictures!=null && pictures.Count<32 && box.Width>=64 && box.Height>=48 &&
                       crop.Length<=4000000 && crop.Length<ink.Length*.8 &&
                       !lines.Exists(line=>line.Bounds.IntersectsWith(box)) &&
                       !pictures.Exists(other=>other.IntersectsWith(box)))
                    {
                        int dark=0;
                        foreach(byte pixel in crop)dark+=pixel;
                        if(dark>crop.Length*.45)pictures.Add(box);
                    }
                    continue;
                }
                var grid=new TableLayout(x.ConvertAll(v=>v+box.X),y.ConvertAll(v=>v+box.Y)) { Ruled=true };
                grid.DetectMerges(ink,image.Width);
                grid.Fill(lines.FindAll(line=>line.Bounds.IntersectsWith(box)));
                result.Add(grid);
            }
            return result;
        }

        static List<RecognizedLine> Words(List<RecognizedLine> lines)
        {
            var words=new List<RecognizedLine>();
            foreach(var line in lines)
                if(line.Words!=null && line.Words.Count>0)words.AddRange(line.Words); else words.Add(line);
            return words;
        }

        internal static TableLayout Read(Bitmap image,List<RecognizedLine> lines,CancellationToken token=default(CancellationToken))
        {
            var words=Words(lines);
            var ink=Ink(image,token);
            var x=Lines(ink,image.Width,image.Height,true);
            var y=Lines(ink,image.Width,image.Height,false);
            bool ruled=x.Count>=2 && y.Count>=2;
            if(!ruled)
            {
                var heights=words.ConvertAll(word=>word.Bounds.Height);
                heights.Sort();
                x=Whitespace(words,image.Width,true,heights.Count==0?12:Math.Max(8,heights[heights.Count/2]));
                y=Whitespace(words,image.Height,false,1);
            }
            var table=new TableLayout(x,y) { Ruled=ruled };
            if(ruled)table.DetectMerges(ink,image.Width);
            table.Fill(lines);
            return table;
        }

        Point CellOf(Rectangle b)
        {
            int col=Index(X,b.Left+b.Width/2),row=Index(Y,b.Top+b.Height/2);
            if(col<0 || row<0 || col>=Columns || row>=Rows)return new Point(-1,-1);
            return Span(col,row).Location;
        }

        void Fill(List<RecognizedLine> lines)
        {
            var cells=new Dictionary<Point,List<RecognizedLine>>();
            foreach(var source in lines)
            {
                var words=source.Words;
                if(words==null || words.Count==0)words=new List<RecognizedLine>{source};
                // The enhanced recognizer returns individual glyphs. Keep the source substring
                // for each cell so identifiers and spaces survive without joining across borders.
                int cursor=0;
                for(int i=0;i<words.Count;)
                {
                    var key=CellOf(words[i].Bounds);
                    int first=i,start=-1,end=-1;
                    bool matched=true;
                    var box=words[i].Bounds;
                    do
                    {
                        var word=words[i++];
                        box=Rectangle.Union(box,word.Bounds);
                        int at=source.Text.IndexOf(word.Text,cursor,StringComparison.Ordinal);
                        if(at<0)matched=false;
                        else
                        {
                            if(start<0)start=at;
                            cursor=end=at+word.Text.Length;
                        }
                    } while(i<words.Count && CellOf(words[i].Bounds)==key);
                    if(key.X<0)continue;
                    string value=matched ? source.Text.Substring(start,end-start) :
                        LocalOcr.Join(words.GetRange(first,i-first).ConvertAll(part=>part.Text));
                    if(!cells.ContainsKey(key))cells[key]=new List<RecognizedLine>();
                    cells[key].Add(new RecognizedLine { Bounds=box,Text=value });
                }
            }
            foreach(var cell in cells)
            {
                var parts=new List<string>();
                var remaining=cell.Value;
                remaining.Sort((a,b)=>a.Bounds.Top.CompareTo(b.Bounds.Top));
                for(int i=0;i<remaining.Count;)
                {
                    int end=remaining[i].Bounds.Top+Math.Max(1,remaining[i].Bounds.Height/2);
                    var line=new List<RecognizedLine>();
                    while(i<remaining.Count && remaining[i].Bounds.Top<=end)line.Add(remaining[i++]);
                    line.Sort((a,b)=>a.Bounds.Left.CompareTo(b.Bounds.Left));
                    parts.Add(LocalOcr.Join(line.ConvertAll(a=>a.Text)));
                }
                Values[cell.Key.Y,cell.Key.X]=string.Join(Environment.NewLine,parts);
            }
        }
    }
}

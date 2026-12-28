using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace QuickShot
{
    // Completed strips are immutable. Only the last viewport is kept uncompressed.
    internal sealed partial class ScrollBuffer : IDisposable
    {
        sealed class Strip : IDisposable
        {
            internal ScrollMatch Match;
            internal long Time;
            internal int Start, Length;
            internal MemoryStream Frame;
            internal Bitmap Preview;
            public void Dispose() { Frame.Dispose(); Preview.Dispose(); }
        }

        readonly List<Strip> strips = new List<Strip>();
        readonly bool horizontal;
        readonly long budget;
        Bitmap current;
        ScrollSamples samples;
        int start, length;
        long used, timestamp;

        internal ScrollBuffer(Bitmap first, bool horizontal, long budget = 128L*1024*1024)
        {
            if (first.Width<32 || first.Height<32 || (long)first.Width*first.Height>16000000)
                throw new ArgumentException("请选择至少 32 × 32 且不超过 1600 万像素的区域。");
            this.horizontal=horizontal;
            this.budget=budget;
            current=Normalize(first);
            samples=new ScrollSamples(current);
            length=current.Height;
        }

        internal int Count { get { return strips.Count; } }
        internal Size Size { get { return horizontal ? new Size(length,current.Width) : new Size(current.Width,length); } }
        internal bool CanFlatten { get { return length<=30000 && (long)current.Width*length<=32000000; } }

        Bitmap Normalize(Bitmap frame)
        {
            var image=(Bitmap)frame.Clone();
            if (horizontal) image.RotateFlip(RotateFlipType.Rotate90FlipX);
            return image;
        }

        internal ScrollMatch Append(Bitmap frame,long time)
        {
            if (time<=timestamp) return new ScrollMatch { Status=ScrollStatus.Duplicate };
            timestamp=time;
            Bitmap next=Normalize(frame);
            try
            {
                if (next.Size!=current.Size) return new ScrollMatch { Status=ScrollStatus.SizeChanged };
                var candidate=new ScrollSamples(next);
                var match=samples.Match(candidate);
                if (match.Status!=ScrollStatus.Added) return match;
                int end=match.Seam+match.Shift;
                if (end<=start || end>=current.Height) return new ScrollMatch { Status=ScrollStatus.Uncertain };
                var stream=new MemoryStream();
                try
                {
                    current.Save(stream,ImageFormat.Png);
                    if (used+stream.Capacity>budget || strips.Count>=512)
                        return new ScrollMatch { Status=ScrollStatus.Limit };
                    var strip=new Strip { Match=match, Time=time, Start=start, Length=end-start, Frame=stream,
                        Preview=Thumbnail(current,start,end-start) };
                    ClearRedo();
                    strips.Add(strip);
                    used+=stream.Capacity;
                    stream=null;
                }
                finally { if (stream!=null) stream.Dispose(); }
                start=match.Seam;
                length+=match.Shift;
                current.Dispose();
                current=next;
                next=null;
                samples=candidate;
                return match;
            }
            finally { if (next!=null) next.Dispose(); }
        }

        internal bool Undo()
        {
            if (Count==0 || EditCount!=0) return false;
            var last=strips[Count-1];
            last.Frame.Position=0;
            using (var frame=new Bitmap(last.Frame))
            {
                var replacement=new Bitmap(frame);
                current.Dispose();
                current=replacement;
            }
            samples=new ScrollSamples(current);
            start=last.Start;
            length-=last.Match.Shift;
            used-=last.Frame.Capacity;
            ClearRedo();
            strips.RemoveAt(Count-1);
            last.Dispose();
            return true;
        }

        static Bitmap Thumbnail(Bitmap image,int y,int h)
        {
            double ratio=Math.Min(1,Math.Min(180.0/image.Width,360.0/h));
            var thumb=new Bitmap(Math.Max(1,(int)(image.Width*ratio)), Math.Max(1,(int)(h*ratio)));
            using (var g=Graphics.FromImage(thumb))
                g.DrawImage(image,new Rectangle(Point.Empty,thumb.Size),0,y,image.Width,h,GraphicsUnit.Pixel);
            return thumb;
        }

        internal Bitmap Preview()
        {
            double ratio=Math.Min(1,Math.Min(180.0/current.Width,480.0/length));
            var image=new Bitmap(Math.Max(1,(int)(current.Width*ratio)), Math.Max(1,(int)(length*ratio)));
            using (var g=Graphics.FromImage(image))
            {
                int y=0;
                foreach (var strip in strips)
                {
                    int top=(int)(y*ratio);
                    y+=strip.Length;
                    int bottom=(int)(y*ratio);
                    if (bottom>top) g.DrawImage(strip.Preview,new Rectangle(0,top,image.Width,bottom-top));
                }
                int offset=(int)(y*ratio);
                g.DrawImage(current,new Rectangle(0,offset,image.Width,image.Height-offset),0,start,current.Width,current.Height-start,GraphicsUnit.Pixel);
            }
            if (horizontal) image.RotateFlip(RotateFlipType.Rotate90FlipX);
            ApplyEdits(image,0,true);
            return image;
        }

        internal Bitmap Flatten()
        {
            if (!CanFlatten) throw new InvalidOperationException("长图超出单张导出上限，请分段保存。");
            return Render(0,length);
        }

        internal Bitmap Render(int offset,int amount)
        {
            if (offset<0 || amount<1 || amount>length-offset || amount>30000 || (long)amount*current.Width>32000000)
                throw new ArgumentOutOfRangeException();
            var image=new Bitmap(current.Width,amount);
            try
            {
                using (var g=Graphics.FromImage(image))
                {
                    g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                    g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
                    int y=0;
                    foreach (var strip in strips)
                    {
                        if (y>=offset+amount) break;
                        if (y+strip.Length>offset)
                        {
                            strip.Frame.Position=0;
                            using (var frame=new Bitmap(strip.Frame))
                                Draw(g,frame,strip.Start,strip.Length,y,offset,amount);
                        }
                        y+=strip.Length;
                    }
                    Draw(g,current,start,current.Height-start,y,offset,amount);
                }
                if (horizontal) image.RotateFlip(RotateFlipType.Rotate90FlipX);
                ApplyEdits(image,offset,false);
                return image;
            }
            catch { image.Dispose(); throw; }
        }

        static void Draw(Graphics g, Bitmap frame,int from,int count,int y,int offset,int amount)
        {
            int a=Math.Max(y,offset), b=Math.Min(y+count,offset+amount);
            if (b<=a) return;
            g.DrawImage(frame,new Rectangle(0,a-offset,frame.Width,b-a),0,from+a-y,frame.Width,b-a,GraphicsUnit.Pixel);
        }

        internal int SaveParts(string directory,System.Threading.CancellationToken token=default(System.Threading.CancellationToken),
            Action<int> progress=null)
        {
            int step=Math.Min(8000,16000000/current.Width);
            string prefix="QuickShot_"+DateTime.Now.ToString("yyyyMMdd_HHmmss")+"_"+Guid.NewGuid().ToString("N").Substring(0,6);
            int number=0;
            for (int y=0; y<length; y+=step)
            {
                token.ThrowIfCancellationRequested();
                using (var part=Render(y,Math.Min(step,length-y)))
                {
                    token.ThrowIfCancellationRequested();
                    ImageFiles.Save(part,Path.Combine(directory,prefix+"_"+(++number).ToString("D4")+".png"),ImageFormat.Png,false);
                }
                if(progress!=null)progress(number);
            }
            return number;
        }

        public void Dispose()
        {
            foreach (var strip in strips) strip.Dispose();
            strips.Clear();
            ClearRedo();
            foreach(var patch in patches)patch.Pixels.Dispose();
            patches.Clear();
            current.Dispose();
        }
    }
}

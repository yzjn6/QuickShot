using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace QuickShot
{
    internal enum ScrollStatus { Added, Duplicate, Reverse, Uncertain, SizeChanged, Limit }

    internal sealed class ScrollMatch
    {
        internal ScrollStatus Status;
        internal int Shift, Seam;
        internal double Score;
    }

    // Both axes use top-to-bottom coordinates. Candidates must explain actual
    // changes, so static headers and stretches of blank paper do not vote.
    internal sealed class ScrollSamples
    {
        readonly int width, height;
        readonly int[] pixels;
        internal ScrollSamples(Bitmap image)
        {
            width = Math.Min(image.Width, 160);
            height = image.Height;
            pixels = new int[width * height];
            var data = image.LockBits(new Rectangle(Point.Empty,image.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int[] row = new int[image.Width];
                for (int y=0; y<height; y++)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,row.Length);
                    for (int x=0; x<width; x++)
                        pixels[y*width+x] = row[(2*x+1)*row.Length/(2*width)];
                }
            }
            finally { image.UnlockBits(data); }
        }

        static bool Similar(int a, int b)
        {
            return Math.Abs((a&255)-(b&255)) <= 8 && Math.Abs(((a>>8)&255)-((b>>8)&255)) <= 8 &&
                Math.Abs(((a>>16)&255)-((b>>16)&255)) <= 8;
        }

        sealed class Candidate
        {
            internal int Shift, Seam, Votes;
            internal double Score;
        }

        Candidate Compare(ScrollSamples next, int shift, int stride, int step, int minimum)
        {
            int start = Math.Max(0,-shift), end = Math.Min(height,height-shift);
            int tested=0, matched=0, rows=0, first=-1, last=0;
            for (int y=start; y<end; y+=step)
            {
                int count=0, good=0;
                int offset=y*width;
                for (int x=0; x<width; x+=stride)
                {
                    int index=offset+x;
                    int current=next.pixels[index];
                    if (Similar(current,pixels[index])) continue;
                    count++;
                    if (Similar(current,pixels[index+shift*width])) good++;
                }
                tested+=count;
                matched+=good;
                if (good>0 && good*4>=count*3)
                {
                    if (first<0) first=y;
                    last=y;
                    rows++;
                }
            }
            var candidate=new Candidate { Shift=shift, Votes=matched, Seam=(first+last)/2 };
            if (tested>=minimum && rows>=3 && last-first>=Math.Max(6,height/18))
                candidate.Score=(double)matched/tested;
            return candidate;
        }

        internal ScrollMatch Match(ScrollSamples next)
        {
            if (next.width!=width || next.height!=height) return new ScrollMatch { Status=ScrollStatus.SizeChanged };
            int changed=0;
            for (int i=0; i<pixels.Length; i++) if (!Similar(pixels[i],next.pixels[i])) changed++;
            if (changed<=Math.Max(4,pixels.Length/1500)) return new ScrollMatch { Status=ScrollStatus.Duplicate };
            var candidates=new List<Candidate>();
            int max=height*3/4, step=Math.Max(1,height/220), stride=Math.Max(1,width/40);
            for (int delta=-max; delta<=max; delta++)
            {
                if (delta==0) continue;
                var c=Compare(next,delta,stride,step,8);
                if (c.Score>=0.55) candidates.Add(c);
            }
            candidates.Sort((a,b)=>b.Score.CompareTo(a.Score));
            Candidate best=null, second=null;
            for (int i=0; i<Math.Min(12,candidates.Count); i++)
            {
                var c=Compare(next,candidates[i].Shift,1,1,Math.Max(24,changed/9));
                if (best==null || c.Score>best.Score) { second=best; best=c; }
                else if (second==null || c.Score>second.Score) second=c;
            }
            if (best==null || best.Score<0.78 || (second!=null && second.Score>=best.Score-0.025))
                return new ScrollMatch { Status=ScrollStatus.Uncertain };
            return new ScrollMatch { Status=best.Shift<0 ? ScrollStatus.Reverse : ScrollStatus.Added,
                Shift=best.Shift, Seam=best.Seam, Score=best.Score };
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace QuickShot
{
    internal sealed class AnimatedWebP
    {
        sealed class Frame
        {
            internal Rectangle Area;
            internal int Delay,Flags;
        }

        readonly List<Frame> frames=new List<Frame>();
        readonly byte[] data;
        int width,height;
        Color background=Color.Transparent;

        internal AnimatedWebP(Stream input)
        {
            if(input.Length<20 || input.Length>64*1024*1024)throw Bad();
            data=new BinaryReader(input,Encoding.ASCII,true).ReadBytes((int)input.Length);
            if(Tag(0)!="RIFF" || BitConverter.ToInt32(data,4)!=data.Length-8 || Tag(8)!="WEBP")throw Bad();
        }

        static InvalidDataException Bad() { return new InvalidDataException("WebP 帧数据无效或超过限制。"); }
        string Tag(int i) { return Encoding.ASCII.GetString(data,i,4); }
        int U24(int i) { return data[i] | data[i+1]<<8 | data[i+2]<<16; }
        int Length(int i,int end)
        {
            if(i>end-8)throw Bad();
            int n=BitConverter.ToInt32(data,i+4);
            if(n<0 || n>end-i-8 || n+(n&1)>end-i-8)throw Bad();
            return n+(n&1);
        }

        void CheckPixels(int offset,int end,ref int w,ref int h)
        {
            if(Tag(offset)=="ALPH")offset+=8+Length(offset,end);
            int n=Length(offset,end);
            if(offset+8+n!=end)throw Bad();
            int p=offset+8;
            int x,y;
            if(Tag(offset)=="VP8L" && n>=5 && data[p]==47)
            {
                int bits=BitConverter.ToInt32(data,p+1);
                x=1+(bits&16383);
                y=1+((bits>>14)&16383);
            }
            else if(Tag(offset)=="VP8 " && n>=10)
            {
                x=BitConverter.ToUInt16(data,p+6)&16383;
                y=BitConverter.ToUInt16(data,p+8)&16383;
            }
            else throw Bad();
            if(w!=0 && (x!=w || y!=h))throw Bad();
            w=x; h=y;
        }

        void Parse(BinaryWriter output)
        {
            bool animated=false;
            for(int i=12;i<data.Length;)
            {
                int n=Length(i,data.Length),p=i+8;
                string kind=Tag(i);
                if(kind=="VP8X")
                {
                    if(n!=10 || i!=12)throw Bad();
                    width=1+U24(p+4); height=1+U24(p+7);
                    animated=(data[p]&2)!=0;
                }
                if(kind=="ANIM")
                {
                    if(!animated || n!=6)throw Bad();
                    background=Color.FromArgb(BitConverter.ToInt32(data,p));
                }
                if(kind=="ANMF")
                {
                    if(!animated || n<24)throw Bad();
                    int x=2*U24(p),y=2*U24(p+3),w=1+U24(p+6),h=1+U24(p+9);
                    if(x>width-w || y>height-h)throw Bad();
                    PinAnimation.CheckSize(width,height,frames.Count+1);
                    CheckPixels(p+16,p+n,ref w,ref h);
                    frames.Add(new Frame { Area=new Rectangle(x,y,w,h),Delay=U24(p+12),Flags=data[p+15] });
                    bool alpha=Tag(p+16)=="ALPH";
                    output.Write(Encoding.ASCII.GetBytes("RIFF"));
                    output.Write(n-12+(alpha?18:0));
                    output.Write(Encoding.ASCII.GetBytes("WEBP"));
                    if(alpha)
                    {
                        output.Write(Encoding.ASCII.GetBytes("VP8X"));
                        output.Write(10);
                        output.Write(16);
                        for(int shift=0;shift<24;shift+=8)output.Write((byte)((w-1)>>shift));
                        for(int shift=0;shift<24;shift+=8)output.Write((byte)((h-1)>>shift));
                    }
                    output.Write(data,p+16,n-16);
                }
                if(!animated && (kind=="VP8L" || kind=="VP8 "))
                {
                    CheckPixels(i,p+n,ref width,ref height);
                    PinAnimation.CheckSize(width,height,1);
                    frames.Add(new Frame { Area=new Rectangle(0,0,width,height),Flags=2,Delay=100 });
                }
                i=p+n;
            }
            if(frames.Count==0 || (!animated && frames.Count!=1))throw Bad();
            if(!animated)output.Write(data);
        }

        void Composite(Stream input,PinAnimation result)
        {
            using(var canvas=new Bitmap(width,height))
            using(var brush=new SolidBrush(background))
            {
                using(var g=Graphics.FromImage(canvas))g.Clear(background);
                foreach(var frame in frames)
                {
                    var r=frame.Area;
                    using(var patch=new Bitmap(r.Width,r.Height,PixelFormat.Format32bppArgb))
                    {
                        var pixels=patch.LockBits(new Rectangle(Point.Empty,r.Size),ImageLockMode.WriteOnly,patch.PixelFormat);
                        try
                        {
                            byte[] row=new byte[4*r.Width];
                            for(int y=0;y<r.Height;y++)
                            {
                                for(int pos=0;pos<row.Length;)
                                {
                                    int read=input.Read(row,pos,row.Length-pos);
                                    if(read==0)throw Bad();
                                    pos+=read;
                                }
                                Marshal.Copy(row,0,IntPtr.Add(pixels.Scan0,y*pixels.Stride),row.Length);
                            }
                        }
                        finally { patch.UnlockBits(pixels); }
                        using(var g=Graphics.FromImage(canvas))
                        {
                            g.CompositingMode=(frame.Flags&2)!=0?CompositingMode.SourceCopy:CompositingMode.SourceOver;
                            g.DrawImageUnscaled(patch,r.Location);
                        }
                    }
                    result.Add(canvas,frame.Delay);
                    if((frame.Flags&1)!=0)
                        using(var g=Graphics.FromImage(canvas))
                        {
                            g.CompositingMode=CompositingMode.SourceCopy;
                            g.FillRectangle(brush,r);
                        }
                }
                if(input.ReadByte()!=-1)throw Bad();
            }
        }

        internal PinAnimation Decode(MediaTool tool)
        {
            var result=new PinAnimation();
            using(var packet=new MemoryStream())
            using(var output=new BinaryWriter(packet))
            {
                Parse(output);
                using(var process=tool.Start("-nostdin -f webp_pipe -protocol_whitelist pipe -i pipe:0 -noautoscale -fps_mode passthrough -pix_fmt bgra -f rawvideo pipe:1",true))
                using(var timeout=new CancellationTokenSource(15000))
                using(timeout.Token.Register(delegate { MediaTool.Kill(process); }))
                {
                    process.BeginErrorReadLine();
                    var writer=Task.Run(delegate {
                        using(var pipe=process.StandardInput.BaseStream)packet.WriteTo(pipe);
                    });
                    try
                    {
                        Composite(process.StandardOutput.BaseStream,result);
                        writer.GetAwaiter().GetResult();
                        process.WaitForExit();
                        if(process.ExitCode!=0)throw Bad();
                        return result;
                    }
                    catch
                    {
                        MediaTool.Kill(process);
                        try { writer.Wait(); } catch(AggregateException) {}
                        result.Dispose();
                        throw;
                    }
                }
            }
        }
    }
}

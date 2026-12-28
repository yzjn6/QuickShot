using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;

namespace QuickShot
{
    internal static class AnimatedPng
    {
        static readonly byte[] signature={137,80,78,71,13,10,26,10};
        static readonly uint[] crcTable=BuildTable();
        static uint[] BuildTable()
        {
            var table=new uint[256];
            for(uint i=0;i<256;i++)
            {
                uint c=i;
                for(int bit=0;bit<8;bit++) c=(c>>1)^((c&1)==0 ? 0 : 0xedb88320u);
                table[i]=c;
            }
            return table;
        }

        static int Number(byte[] b,int i)
        {
            return b[i]<<24 | b[i+1]<<16 | b[i+2]<<8 | b[i+3];
        }

        internal static void Header(Stream output,Size size)
        {
            output.Write(signature,0,signature.Length);
            using(var data=new MemoryStream())
            {
                WriteNumber(data,size.Width);
                WriteNumber(data,size.Height);
                data.Write(new byte[]{8,6,0,0,0},0,5);
                Chunk(output,"IHDR",data.ToArray(),0);
            }
        }

        internal static void WriteNumber(Stream output,int value)
        {
            for(int shift=24;shift>=0;shift-=8)output.WriteByte((byte)(value>>shift));
        }

        static uint Crc(uint c,byte[] data,int offset,int length)
        {
            for(int i=offset;i<offset+length;i++)c=(c>>8)^crcTable[(c^data[i])&255];
            return c;
        }

        internal static void Chunk(Stream output,string kind,byte[] data,int offset)
        {
            var tag=Encoding.ASCII.GetBytes(kind);
            int length=data.Length-offset;
            WriteNumber(output,length);
            output.Write(tag,0,4);
            output.Write(data,offset,length);
            WriteNumber(output,(int)~Crc(Crc(uint.MaxValue,tag,0,4),data,offset,length));
        }

        static InvalidDataException Bad() { return new InvalidDataException("PNG 动画帧或校验码无效。"); }

        static void Compose(PinAnimation clip,Bitmap canvas,MemoryStream frame,byte[] control)
        {
            Chunk(frame,"IEND",new byte[0],0);
            frame.Position=0;
            var rect=new Rectangle(Number(control,12),Number(control,16),Number(control,4),Number(control,8));
            int denominator=control[22]*256+control[23];
            int delay=(int)Math.Round(1000.0*(control[20]*256+control[21])/(denominator==0?100:denominator));
            using(var patch=Image.FromStream(frame,false,true))
            using(var previous=control[24]==2 ? canvas.Clone(rect,canvas.PixelFormat) : null)
            {
                using(var g=Graphics.FromImage(canvas))
                {
                    g.CompositingMode=control[25]==0 ? CompositingMode.SourceCopy : CompositingMode.SourceOver;
                    g.DrawImageUnscaled(patch,rect.Location);
                }
                clip.Add(canvas,delay);
                using(var g=Graphics.FromImage(canvas))
                {
                    g.CompositingMode=CompositingMode.SourceCopy;
                    if(control[24]==1)g.FillRectangle(Brushes.Transparent,rect);
                    if(previous!=null)g.DrawImageUnscaled(previous,rect.Location);
                }
            }
        }

        internal static PinAnimation Read(Stream input)
        {
            try { return Decode(input); }
            finally { input.Position=0; }
        }

        static PinAnimation Decode(Stream input)
        {
            var reader=new BinaryReader(input,Encoding.ASCII,true);
            foreach(byte b in signature) if(reader.ReadByte()!=b)return null;
            var result=new PinAnimation();
            Bitmap canvas=null;
            byte[] header=null,control=null,palette=null,alpha=null;
            int count=0,sequence=0;
            using(var frame=new MemoryStream())
            try
            {
                for(int chunks=0;chunks<20000;chunks++)
                {
                    byte[] prefix=reader.ReadBytes(8);
                    if(prefix.Length!=8)throw Bad();
                    int n=Number(prefix,0);
                    string kind=Encoding.ASCII.GetString(prefix,4,4);
                    if(kind=="IDAT" && canvas==null)return null;
                    if(n<0 || n>64*1024*1024 || input.Position+n+4>input.Length)throw Bad();
                    var bytes=reader.ReadBytes(n);
                    var sum=reader.ReadBytes(4);
                    if(sum.Length!=4 || Number(sum,0)!=(int)~Crc(Crc(uint.MaxValue,prefix,4,4),bytes,0,n))throw Bad();
                    switch(kind)
                    {
                        case "IHDR":
                            if(n!=13 || header!=null)throw Bad();
                            header=bytes;
                            break;
                        case "acTL":
                            if(n!=8 || header==null || canvas!=null || input.Length>64*1024*1024)throw Bad();
                            count=Number(bytes,0);
                            int width=Number(header,0),height=Number(header,4);
                            PinAnimation.CheckSize(width,height,count);
                            canvas=new Bitmap(width,height);
                            break;
                        case "PLTE": palette=bytes; break;
                        case "tRNS": alpha=bytes; break;
                        case "fcTL":
                            if(canvas==null || n!=26 || Number(bytes,0)!=sequence++ || bytes[24]>2 || bytes[25]>1)throw Bad();
                            if(control!=null)Compose(result,canvas,frame,control);
                            int w=Number(bytes,4),h=Number(bytes,8),x=Number(bytes,12),y=Number(bytes,16);
                            if(result.Count>=count || w<1 || h<1 || x<0 || y<0 || x>canvas.Width-w || y>canvas.Height-h)throw Bad();
                            control=bytes;
                            frame.SetLength(0);
                            frame.Write(signature,0,8);
                            Array.Copy(control,4,header,0,8);
                            Chunk(frame,"IHDR",header,0);
                            if(palette!=null)Chunk(frame,"PLTE",palette,0);
                            if(alpha!=null)Chunk(frame,"tRNS",alpha,0);
                            break;
                        case "IDAT":
                            if(control!=null)Chunk(frame,"IDAT",bytes,0);
                            break;
                        case "fdAT":
                            if(n<4 || control==null || Number(bytes,0)!=sequence++)throw Bad();
                            Chunk(frame,"IDAT",bytes,4);
                            break;
                        case "IEND":
                            if(control==null || result.Count+1!=count)throw Bad();
                            Compose(result,canvas,frame,control);
                            return result;
                    }
                }
                throw Bad();
            }
            catch { result.Dispose(); throw; }
            finally { if(canvas!=null)canvas.Dispose(); }
        }
    }
}

using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Threading;

namespace QuickShot
{
    internal sealed partial class ScrollBuffer
    {
        internal void SavePng(string path,bool replace,CancellationToken token,Action<int> progress)
        {
            var size=Size;
            if(size.Width>4000000 || (long)size.Width*size.Height>500000000)
                throw new IOException("超出单张 PNG 预算，请分段保存。");
            string temp=Path.Combine(Path.GetDirectoryName(path),".qs-"+Guid.NewGuid().ToString("N")+".tmp");
            token.ThrowIfCancellationRequested();
            try
            {
                using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var packed=new MemoryStream())
                {
                    AnimatedPng.Header(output,size);
                    packed.WriteByte(0x78);
                    packed.WriteByte(0x01);
                    uint a=1,b=0;
                    using(var compressor=new DeflateStream(packed,CompressionLevel.Fastest,true))
                    {
                        int written=0;
                        Rows(token,delegate(byte[] row) {
                            token.ThrowIfCancellationRequested();
                            // Adler-32 covers the original RGBA scanline including its PNG filter byte.
                            for(int p=0;p<row.Length;)
                            {
                                int end=Math.Min(p+5552,row.Length);
                                while(p<end) { a+=row[p++]; b+=a; }
                                a%=65521;
                                b%=65521;
                            }
                            compressor.Write(row,0,row.Length);
                            if(packed.Length>=65536)
                            {
                                AnimatedPng.Chunk(output,"IDAT",packed.ToArray(),0);
                                packed.SetLength(0);
                            }
                            if(++written%256==0 && progress!=null)progress((int)(written*100L/size.Height));
                        });
                        if(written!=size.Height)throw new IOException("导出行数不完整。");
                    }
                    AnimatedPng.WriteNumber(packed,unchecked((int)((b<<16)|a)));
                    AnimatedPng.Chunk(output,"IDAT",packed.ToArray(),0);
                    AnimatedPng.Chunk(output,"IEND",new byte[0],0);
                    output.Flush(true);
                }
                token.ThrowIfCancellationRequested();
                if(replace && File.Exists(path))File.Replace(temp,path,null);
                else File.Move(temp,path);
            }
            finally { if(File.Exists(temp))File.Delete(temp); }
        }

        void Rows(CancellationToken token,Action<byte[]> write)
        {
            // Vertical strips already follow PNG order. For horizontal scroll, transpose into a
            // private, delete-on-close scratch file instead of holding the entire raster in memory.
            int step=Math.Min(8192,4000000/current.Width);
            int stride=checked(Size.Width*4);
            using(var scratch=horizontal ? new FileStream(Path.Combine(Path.GetTempPath(),Path.GetRandomFileName()),
                FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,FileOptions.DeleteOnClose) : null)
            {
                var row=new byte[stride+1];
                for(int offset=0;offset<length;offset+=step)
                {
                    token.ThrowIfCancellationRequested();
                    using(var tile=Render(offset,Math.Min(step,length-offset)))
                    {
                        var data=tile.LockBits(new Rectangle(Point.Empty,tile.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                        try
                        {
                            int bytes=tile.Width*4;
                            for(int y=0;y<tile.Height;y++)
                            {
                                token.ThrowIfCancellationRequested();
                                Marshal.Copy(IntPtr.Add(data.Scan0,data.Stride*y),row,1,bytes);
                                for(int i=1;i<bytes;i+=4)
                                {
                                    byte blue=row[i]; row[i]=row[i+2]; row[i+2]=blue;
                                }
                                if(!horizontal)write(row);
                                else
                                {
                                    scratch.Position=(long)y*stride+offset*4L;
                                    scratch.Write(row,1,bytes);
                                }
                            }
                        }
                        finally { tile.UnlockBits(data); }
                    }
                }
                if(!horizontal)return;
                scratch.Position=0;
                for(int y=0;y<Size.Height;y++)
                {
                    int read=0;
                    while(read<stride)
                    {
                        int n=scratch.Read(row,1+read,stride-read);
                        if(n==0)throw new EndOfStreamException();
                        read+=n;
                    }
                    write(row);
                }
            }
        }
    }
}

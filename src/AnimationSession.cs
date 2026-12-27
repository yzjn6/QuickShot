using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace QuickShot
{
    internal sealed partial class PinAnimation
    {
        static void Transfer(Bitmap bitmap,Stream stream,bool saving)
        {
            int bytes=bitmap.Width*4;
            var row=new byte[bytes];
            var bits=bitmap.LockBits(new Rectangle(Point.Empty,bitmap.Size),
                saving ? ImageLockMode.ReadOnly : ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
            try
            {
                for(int y=0;y<bitmap.Height;y++)
                {
                    var address=IntPtr.Add(bits.Scan0,y*bits.Stride);
                    if(saving)
                    {
                        Marshal.Copy(address,row,0,bytes);
                        stream.Write(row,0,bytes);
                    }
                    else
                    {
                        for(int n=0;n<bytes;)
                        {
                            int read=stream.Read(row,n,bytes-n);
                            if(read==0)throw new EndOfStreamException();
                            n+=read;
                        }
                        Marshal.Copy(row,0,address,bytes);
                    }
                }
            }
            finally { bitmap.UnlockBits(bits); }
        }

        internal void Save(string path)
        {
            using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write))
            using(var compressed=new DeflateStream(file,CompressionLevel.Fastest))
            using(var writer=new BinaryWriter(compressed))
            {
                writer.Write(0x31415351);
                writer.Write(Current.Width);
                writer.Write(Current.Height);
                writer.Write(Count);
                writer.Write(index);
                writer.Write(Paused);
                for(int i=0;i<Count;i++)
                {
                    writer.Write(delays[i]);
                    Transfer(frames[i],compressed,true);
                }
                writer.Write(0x444e45);
            }
        }

        internal static PinAnimation Load(string path,Size expected)
        {
            var result=new PinAnimation();
            try
            {
                using(var file=File.OpenRead(path))
                using(var compressed=new DeflateStream(file,CompressionMode.Decompress))
                using(var reader=new BinaryReader(compressed))
                {
                    if(reader.ReadInt32()!=0x31415351 || reader.ReadInt32()!=expected.Width ||
                        reader.ReadInt32()!=expected.Height)throw new InvalidDataException();
                    int count=reader.ReadInt32();
                    CheckSize(expected.Width,expected.Height,count);
                    result.index=reader.ReadInt32();
                    if(result.index<0 || result.index>=count)throw new InvalidDataException();
                    result.Paused=reader.ReadBoolean();
                    for(int i=0;i<count;i++)
                    {
                        int delay=reader.ReadInt32();
                        if(delay<20 || delay>60000)throw new InvalidDataException();
                        var bitmap=new Bitmap(expected.Width,expected.Height,PixelFormat.Format32bppArgb);
                        result.frames.Add(bitmap);
                        result.delays.Add(delay);
                        Transfer(bitmap,compressed,false);
                    }
                    if(reader.ReadInt32()!=0x444e45 || compressed.ReadByte()!=-1)throw new InvalidDataException();
                }
                return result;
            }
            catch { result.Dispose(); throw; }
        }
    }
}

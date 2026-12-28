using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace QuickShot
{
    internal static class ClipboardImage
    {
        internal static bool Set(Bitmap bmp,IntPtr owner)
        {
            if(owner==IntPtr.Zero)return false;
            IntPtr v5=IntPtr.Zero,dib=IntPtr.Zero,png=IntPtr.Zero;
            try
            {
                var pixels=GetBgraPixels(bmp);
                v5=Prepare(BuildDibV5(bmp.Width,bmp.Height,pixels.Length),pixels,pixels.Length);
                dib=Prepare(BuildDib(bmp.Width,bmp.Height,pixels.Length),pixels,pixels.Length);
                if(v5==IntPtr.Zero || dib==IntPtr.Zero)return false;
                uint cfPng=Native.RegisterClipboardFormat("PNG");
                if(cfPng!=0)
                    using(var encoded=new MemoryStream())
                    {
                        bmp.Save(encoded,ImageFormat.Png);
                        png=Prepare(null,encoded.GetBuffer(),checked((int)encoded.Length));
                        if(png==IntPtr.Zero)return false;
                    }

                // Prepare all transferable handles before replacing the user's clipboard.
                for(int attempt=1;!Native.OpenClipboard(owner);attempt++)
                {
                    if(attempt>=5)return false;
                    System.Threading.Thread.Sleep(20);
                }
                try
                {
                    if(!Native.EmptyClipboard())return false;
                    bool ok=Transfer(Native.CF_DIBV5,ref v5);
                    ok|=Transfer(Native.CF_DIB,ref dib);
                    if(cfPng!=0)ok|=Transfer(cfPng,ref png);
                    return ok;
                }
                finally { Native.CloseClipboard(); }
            }
            catch(Exception ex)
            {
                if(ex is OutOfMemoryException || ex is OverflowException || ex is ExternalException ||
                   ex is ArgumentException || ex is InvalidOperationException)return false;
                throw;
            }
            finally
            {
                if(v5!=IntPtr.Zero)Native.GlobalFree(v5);
                if(dib!=IntPtr.Zero)Native.GlobalFree(dib);
                if(png!=IntPtr.Zero)Native.GlobalFree(png);
            }
        }

        static IntPtr Prepare(byte[] header,byte[] data,int count)
        {
            int offset=header==null?0:header.Length;
            int bytes=checked(offset+count);
            var handle=Native.GlobalAlloc(Native.GMEM_MOVEABLE,new UIntPtr((uint)bytes));
            if(handle==IntPtr.Zero)return IntPtr.Zero;
            try
            {
                var target=Native.GlobalLock(handle);
                if(target==IntPtr.Zero)return IntPtr.Zero;
                try
                {
                    if(offset>0)Marshal.Copy(header,0,target,offset);
                    Marshal.Copy(data,0,IntPtr.Add(target,offset),count);
                }
                finally { Native.GlobalUnlock(handle); }
                var ready=handle;
                handle=IntPtr.Zero;
                return ready;
            }
            finally { if(handle!=IntPtr.Zero)Native.GlobalFree(handle); }
        }

        static bool Transfer(uint format,ref IntPtr handle)
        {
            if(Native.SetClipboardData(format,handle)==IntPtr.Zero)return false;
            handle=IntPtr.Zero;
            return true;
        }

        internal static byte[] GetBgraPixels(Bitmap bmp)
        {
            int width=bmp.Width,height=bmp.Height;
            int row=checked(width*4);
            var data=new byte[checked(row*height)];
            var bd=bmp.LockBits(new Rectangle(0,0,width,height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try
            {
                if(Math.Abs((long)bd.Stride)<row)throw new ArgumentException("Invalid bitmap stride");
                for(int y=0;y<height;y++)
                    Marshal.Copy(IntPtr.Add(bd.Scan0,checked(y*bd.Stride)),data,y*row,row);
                return data;
            }
            finally { bmp.UnlockBits(bd); }
        }

        internal static byte[] BuildDibV5(int w, int h, int bytes)
        {
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                bw.Write((uint)124);
                bw.Write(w);
                bw.Write(-h);
                bw.Write((ushort)1);
                bw.Write((ushort)32);
                bw.Write((uint)3);
                bw.Write((uint)bytes);
                bw.Write(0);
                bw.Write(0);
                bw.Write((uint)0);
                bw.Write((uint)0);
                bw.Write((uint)0x00FF0000);
                bw.Write((uint)0x0000FF00);
                bw.Write((uint)0x000000FF);
                bw.Write((uint)0xFF000000);
                bw.Write((uint)0x73524742);
                for (int i = 0; i < 12; i++) bw.Write((uint)0);
                bw.Write((uint)2);
                bw.Write((uint)0);
                bw.Write((uint)0);
                bw.Write((uint)0);
                bw.Flush();
                return ms.ToArray();
            }
        }

        internal static byte[] BuildDib(int w, int h, int bytes)
        {
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                bw.Write((uint)40);
                bw.Write(w);
                bw.Write(-h);
                bw.Write((ushort)1);
                bw.Write((ushort)32);
                bw.Write((uint)0);
                bw.Write((uint)bytes);
                bw.Write(0);
                bw.Write(0);
                bw.Write((uint)0);
                bw.Write((uint)0);
                bw.Flush();
                return ms.ToArray();
            }
        }
    }
}

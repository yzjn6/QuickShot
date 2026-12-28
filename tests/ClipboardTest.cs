using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class CaptureForm
    {
        [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();

        static void CheckStride()
        {
            var address=Marshal.AllocHGlobal(32);
            try
            {
                byte[] pixels={1,2,3,255,4,5,6,128,7,8,9,0,90,91,92,93,
                    11,12,13,255,14,15,16,128,17,18,19,0,94,95,96,97};
                Marshal.Copy(pixels,0,address,32);
                foreach(int stride in new[]{16,-16})
                using(var b=new Bitmap(3,2,stride,PixelFormat.Format32bppArgb,IntPtr.Add(address,stride<0?16:0)))
                {
                    var raw=ClipboardImage.GetBgraPixels(b);
                    if(raw.Length!=24)throw new Exception("padding");
                    for(int i=0;i<24;i++)
                        if(raw[i]!=pixels[(stride<0?1-i/12:i/12)*16+i%12])throw new Exception("stride "+stride+" byte "+i);
                    var v5=ClipboardImage.BuildDibV5(3,2,24);
                    var dib=ClipboardImage.BuildDib(3,2,24);
                    foreach(var header in new[]{v5,dib})
                        if(BitConverter.ToInt32(header,0)!=header.Length || BitConverter.ToInt32(header,4)!=3 ||
                           BitConverter.ToInt32(header,8)!=-2 || BitConverter.ToInt16(header,14)!=32 ||
                           BitConverter.ToInt32(header,20)!=24)throw new Exception("DIB size");
                    if(dib.Length!=40 || v5.Length!=124 || BitConverter.ToUInt32(v5,52)!=0xff000000 ||
                       BitConverter.ToUInt32(v5,40)!=0xff0000)throw new Exception("DIB masks");
                }
            }
            finally { Marshal.FreeHGlobal(address); }
            Console.WriteLine("DIB and DIBV5 headers, padded positive and negative stride, BGRA and alpha verified");
        }

        [STAThread]
        static int Main()
        {
            CheckStride();
            string folder=Path.Combine(Path.GetTempPath(),"QuickShot.Clipboard."+Guid.NewGuid().ToString("N"));
            using(var view=new CaptureForm(new Bitmap(720,480),new Rectangle(0,0,720,480),false,folder))
            using(var ready=new ManualResetEvent(false))
            using(var release=new ManualResetEvent(false))
            {
                bool locked=false;
                var locker=new Thread(new ThreadStart(delegate {
                    locked=Native.OpenClipboard(IntPtr.Zero);
                    ready.Set();
                    if(!locked)return;
                    try { release.WaitOne(); }
                    finally { Native.CloseClipboard(); }
                })) { IsBackground=true };
                view.Show();
                view._sel=new Rectangle(50,40,400,200);
                view._selected=true;
                var expected=view._sel;
                locker.Start();
                try
                {
                    if(!ready.WaitOne(3000) || !locked)return 2;
                    uint before=GetClipboardSequenceNumber();
                    view.CopyAndQuit();
                    if(!view.Visible || view.IsDisposed || view._sel!=expected || !view._selected ||
                        view._tip==null || GetClipboardSequenceNumber()!=before)return 3;
                    view._selected=false;
                    view._curPt=new Point(100,100);
                    foreach(var key in new[]{Keys.H,Keys.R,Keys.K,Keys.P})
                    {
                        view.OnKeyDown(new KeyEventArgs(Keys.Control|key));
                        if(!view.Visible || view.IsDisposed || GetClipboardSequenceNumber()!=before)return 4;
                    }
                    Console.WriteLine("T16 locked HEX, RGB, CMYK and coordinate copy retain the picker");
                }
                finally { release.Set(); locker.Join(); }
                view.Close();
            }
            Console.WriteLine("T16 locked Windows clipboard preserved, selection available for retry");
            return 0;
        }
    }
}

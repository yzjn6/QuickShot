using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

namespace QuickShot
{
    internal sealed class LiveSource
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Box { internal int Left,Top,Right,Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Box box);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint process);
        [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr hwnd,out uint affinity);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd,IntPtr dc,uint flags);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int key,out int value,int length);
        static readonly SemaphoreSlim slots=new SemaphoreSlim(2);
        readonly IntPtr handle;
        readonly uint pid,thread;
        readonly Size size;
        readonly Rectangle crop;
        internal const string Gone="来源已关闭";
        internal const string Busy="等待采集";

        internal LiveSource(IntPtr window,Rectangle selection)
        {
            handle=window;
            thread=GetWindowThreadProcessId(window,out pid);
            Box box;
            if (thread==0 || !GetWindowRect(window,out box)) throw new InvalidOperationException(Gone);
            size=new Size(box.Right-box.Left,box.Bottom-box.Top);
            crop=selection;
            crop.Offset(-box.Left,-box.Top);
            if (!new Rectangle(Point.Empty,size).Contains(crop) || crop.Width<2 || crop.Height<2 ||
                (long)size.Width*size.Height>16000000)
                throw new InvalidOperationException("请选择单个窗口内的区域，来源窗口最多 1600 万像素。");
        }

        internal string Status()
        {
            uint current,affinity;
            int cloaked;
            Box box;
            if (GetWindowThreadProcessId(handle,out current)!=thread || current!=pid) return Gone;
            if (IsIconic(handle)) return "来源已最小化";
            if (!IsWindowVisible(handle) || (DwmGetWindowAttribute(handle,14,out cloaked,4)==0 && cloaked!=0))
                return "来源不可见";
            if (GetWindowDisplayAffinity(handle,out affinity) && affinity!=0) return "来源受保护";
            if (!GetWindowRect(handle,out box) || box.Right-box.Left!=size.Width || box.Bottom-box.Top!=size.Height)
                return "来源尺寸变化";
            return null;
        }

        // Run on a worker. Never fall back to copying desktop pixels.
        internal Bitmap Read(out string status)
        {
            status=Status();
            if (status!=null) return null;
            if (!slots.Wait(0)) { status=Busy; return null; }
            try
            {
                using (var frame=new Bitmap(size.Width,size.Height,PixelFormat.Format32bppRgb))
                {
                    using (var g=Graphics.FromImage(frame))
                    {
                        IntPtr dc=g.GetHdc();
                        try
                        {
                            if (!PrintWindow(handle,dc,2)) { status="来源不支持采集"; return null; }
                        }
                        finally { g.ReleaseHdc(dc); }
                    }
                    status=Status();
                    if (status!=null) return null;
                    for(int y=crop.Top;y<crop.Bottom;y+=Math.Max(1,crop.Height/32))
                        for(int x=crop.Left;x<crop.Right;x+=Math.Max(1,crop.Width/32))
                            if ((frame.GetPixel(x,y).ToArgb()&0xffffff)!=0)
                                return frame.Clone(crop,PixelFormat.Format32bppRgb);
                    status="黑屏或受保护";
                    return null;
                }
            }
            finally { slots.Release(); }
        }
    }
}

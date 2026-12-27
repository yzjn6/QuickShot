using System;
using System.Runtime.InteropServices;

namespace QuickShot
{
    internal static class Native
    {
        [DllImport("user32.dll")]
        internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        internal static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")]
        static extern IntPtr MonitorFromPoint(System.Drawing.Point p, uint flags);
        [DllImport("shcore.dll")]
        static extern int GetDpiForMonitor(IntPtr monitor,int type,out uint x,out uint y);
        internal static float ToolbarDpi(System.Drawing.Rectangle monitor)
        {
            try {
                uint x,y;
                if(GetDpiForMonitor(MonitorFromPoint(new System.Drawing.Point(monitor.Left+monitor.Width/2,monitor.Top+monitor.Height/2),2),0,out x,out y)==0)
                    return Math.Max(1f,x/96f);
            } catch(DllNotFoundException){} catch(EntryPointNotFoundException){}
            return IconFont.Scale;
        }

        [DllImport("user32.dll")]
        internal static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        internal static extern bool SetProcessDpiAwarenessContext(int ctx);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool OpenClipboard(IntPtr hWndNewOwner);

        [DllImport("user32.dll")]
        internal static extern bool EmptyClipboard();

        [DllImport("user32.dll")]
        internal static extern bool CloseClipboard();

        [DllImport("user32.dll")]
        internal static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

        [DllImport("user32.dll")]
        internal static extern uint RegisterClipboardFormat(string lpszFormat);

        [DllImport("kernel32.dll")]
        internal static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

        [DllImport("kernel32.dll")]
        internal static extern IntPtr GlobalLock(IntPtr hMem);

        [DllImport("kernel32.dll")]
        internal static extern bool GlobalUnlock(IntPtr hMem);

        [DllImport("kernel32.dll")]
        internal static extern IntPtr GlobalFree(IntPtr hMem);

        internal const uint GMEM_MOVEABLE = 0x0002;
        internal const uint CF_DIB = 8;
        internal const uint CF_DIBV5 = 17;
    }
}

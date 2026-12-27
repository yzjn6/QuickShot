using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;

namespace QuickShot
{
    // Snapshot Z order before the overlay becomes visible.
    internal static class WindowTargets
    {
        delegate bool Visitor(IntPtr window, IntPtr data);
        [StructLayout(LayoutKind.Sequential)]
        struct Bounds { internal int Left,Top,Right,Bottom; }
        [DllImport("user32.dll")] static extern bool EnumWindows(Visitor visitor,IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w,out Bounds rect);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr w,int key,out Bounds rect,int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr w,int key,out int flag,int size);

        internal static Rectangle ForegroundArea()
        {
            IntPtr window=Native.GetForegroundWindow();
            Bounds b;
            if (window==IntPtr.Zero || window==GetShellWindow() || IsIconic(window) ||
                (DwmGetWindowAttribute(window,9,out b,16)!=0 && !GetWindowRect(window,out b))) return Rectangle.Empty;
            return Rectangle.Intersect(System.Windows.Forms.SystemInformation.VirtualScreen,Rectangle.FromLTRB(b.Left,b.Top,b.Right,b.Bottom));
        }

        internal static List<Rectangle> Snapshot(Rectangle desktop)
        {
            var result=new List<Rectangle>();
            IntPtr shell=GetShellWindow();
            EnumWindows(delegate(IntPtr w,IntPtr data){
                if(w==shell||!IsWindowVisible(w)||IsIconic(w))return true;
                int cloaked;
                if(DwmGetWindowAttribute(w,14,out cloaked,4)==0&&cloaked!=0)return true;
                Bounds b;
                if(DwmGetWindowAttribute(w,9,out b,16)!=0&&!GetWindowRect(w,out b))return true;
                Rectangle r=Rectangle.Intersect(desktop,Rectangle.FromLTRB(b.Left,b.Top,b.Right,b.Bottom));
                if(r.Width>=32&&r.Height>=24)result.Add(r);
                return true;
            },IntPtr.Zero);
            return result;
        }
    }
}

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
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window,int index);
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

        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr window,ref Point point);
        [DllImport("user32.dll")] static extern IntPtr ChildWindowFromPointEx(IntPtr window,Point point,uint flags);

        internal sealed class Target
        {
            internal IntPtr Handle;
            internal Rectangle Area;

            internal List<Rectangle> Levels(Point screen)
            {
                IntPtr deepest;
                return Levels(screen,out deepest);
            }

            internal List<Rectangle> Levels(Point screen,out IntPtr deepest)
            {
                var levels=new List<Rectangle> { Area };
                IntPtr parent=Handle;
                Rectangle clip=Area;
                for(int depth=0;depth<32;depth++)
                {
                    Point local=screen;
                    if(!ScreenToClient(parent,ref local))break;
                    IntPtr child=ChildWindowFromPointEx(parent,local,5);
                    Bounds b;
                    if(child==IntPtr.Zero || child==parent || !GetWindowRect(child,out b))break;
                    clip=Rectangle.Intersect(clip,Rectangle.FromLTRB(b.Left,b.Top,b.Right,b.Bottom));
                    if(!clip.Contains(screen) || clip.Width<3 || clip.Height<3)break;
                    if(clip!=levels[levels.Count-1])levels.Add(clip);
                    parent=child;
                }
                deepest=parent;
                return levels;
            }
        }

        internal static List<Target> Snapshot(Rectangle desktop)
        {
            var result=new List<Target>();
            IntPtr shell=GetShellWindow();
            EnumWindows(delegate(IntPtr w,IntPtr data){
                if(w==shell||!IsWindowVisible(w)||IsIconic(w))return true;
                const int layeredTransparent=0x80000|0x20;
                if((GetWindowLong(w,-20)&layeredTransparent)==layeredTransparent)return true;
                int cloaked;
                if(DwmGetWindowAttribute(w,14,out cloaked,4)==0&&cloaked!=0)return true;
                Bounds b;
                if(DwmGetWindowAttribute(w,9,out b,16)!=0&&!GetWindowRect(w,out b))return true;
                Rectangle r=Rectangle.Intersect(desktop,Rectangle.FromLTRB(b.Left,b.Top,b.Right,b.Bottom));
                if(r.Width>=32&&r.Height>=24)result.Add(new Target { Handle=w,Area=r });
                return true;
            },IntPtr.Zero);
            return result;
        }
    }
}

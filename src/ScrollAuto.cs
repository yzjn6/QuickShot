using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class ScrollTarget
    {
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,uint message,IntPtr wParam,IntPtr lParam);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
#if SCROLL_FIXTURE
        internal Func<IntPtr> Foreground = Native.GetForegroundWindow;
        internal Func<Point> Pointer = delegate { return Cursor.Position; };
#else
        static IntPtr Foreground() { return Native.GetForegroundWindow(); }
        static Point Pointer() { return Cursor.Position; }
#endif
        IntPtr child;
        Point mouse;

        internal bool Arm()
        {
            if (Foreground()!=root || !Unchanged() || !Area.Contains(Pointer())) return false;
            mouse=Pointer();
            child=WindowFromPoint(mouse);
            return child!=IntPtr.Zero && GetAncestor(child,2)==root;
        }

        internal bool CanAdvance()
        {
            return child!=IntPtr.Zero && Foreground()==root && Unchanged() &&
                Pointer()==mouse && WindowFromPoint(mouse)==child && Control.MouseButtons==MouseButtons.None &&
                Control.ModifierKeys==Keys.None && GetAsyncKeyState(0x1B)>=0;
        }

        internal bool Advance(bool horizontal)
        {
            if (!CanAdvance()) return false;
            int coords=(mouse.X&0xffff) | (mouse.Y<<16);
            return PostMessage(child,horizontal?0x020Eu:0x020Au,new IntPtr((horizontal?120:-120)<<16),new IntPtr(coords));
        }
    }

    internal sealed partial class ScrollWindow
    {
        bool automatic, armed, right;
        int unchanged;
        long expires;
        Button autoButton;
        readonly Timer guard=new Timer { Interval=60 };

        void AttachAuto(bool horizontal)
        {
            right=horizontal;
            autoButton=ButtonFor("自动",delegate {
                if (automatic) { Pause(true,"已停止自动滚动"); return; }
                Pause(false,"请在 10 秒内激活目标并将鼠标停在选区内");
                automatic=true;
                expires=clock.ElapsedMilliseconds+10000;
                autoButton.Text="停止";
                guard.Start();
            });
            guard.Tick+=delegate {
                if (armed && !target.CanAdvance()) Pause(true,"已停止：鼠标接管、窗口变化或按键");
            };
            Disposed+=delegate { guard.Dispose(); };
        }

        void StopAuto()
        {
            guard.Stop();
            armed=automatic=false;
            unchanged=0;
            if (autoButton!=null) autoButton.Text="自动";
        }

        bool ReadyForSample()
        {
            if (!automatic) return true;
            if (!armed)
            {
                if (clock.ElapsedMilliseconds>expires) { Pause(true,"等待目标窗口超时"); return false; }
                if (!target.Arm()) return false;
                armed=true;
                Status("自动滚动中，移动鼠标或按 Esc 停止");
                return false;
            }
            if (target.CanAdvance()) return true;
            Pause(true,"已停止自动滚动");
            return false;
        }

        bool ContinueAuto(ScrollMatch match)
        {
            if (match.Status!=ScrollStatus.Added && match.Status!=ScrollStatus.Duplicate) return true;
            if (match.Status==ScrollStatus.Added) unchanged=0;
            else if (++unchanged>3) { Pause(true,"已到末尾或窗口未响应滚动"); return false; }
            if (!target.Advance(right)) { Pause(true,"已停止：目标不可用"); return false; }
            return true;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Windows.Forms;

namespace QuickShot
{
    [DataContract]
    internal sealed class CaptureRegion
    {
        [DataMember] internal int X,Y,Width,Height;
        [DataMember] internal string Layout;

        internal static CaptureRegion Create(Rectangle area)
        {
            return new CaptureRegion { X=area.X, Y=area.Y, Width=area.Width, Height=area.Height, Layout=CurrentLayout() };
        }

        internal static string CurrentLayout()
        {
            var monitors = new List<string>();
            foreach (var screen in Screen.AllScreens)
            {
                var bounds = screen.Bounds;
                monitors.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "{0}:{1},{2},{3},{4}@{5}", screen.DeviceName, bounds.Left, bounds.Top,
                    bounds.Width, bounds.Height, Math.Round(Native.ToolbarDpi(bounds)*96)));
            }
            monitors.Sort(StringComparer.Ordinal);
            return string.Join("|",monitors);
        }

        internal Rectangle Resolve()
        {
            var desktop = SystemInformation.VirtualScreen;
            if (Width < 4 || Height < 4 || Width > desktop.Width || Height > desktop.Height ||
                X < desktop.Left || Y < desktop.Top || X > desktop.Right - Width || Y > desktop.Bottom - Height ||
                Layout != CurrentLayout()) return Rectangle.Empty;
            var area = new Rectangle(X,Y,Width,Height);
            foreach (var screen in Screen.AllScreens)
                if (screen.Bounds.IntersectsWith(area)) return area;
            return Rectangle.Empty;
        }
    }

    internal sealed partial class CaptureForm
    {
        internal void SelectRegion(Rectangle area)
        {
            if (area.Width < 4 || area.Height < 4 || !_vs.Contains(area)) return;
            _sel = area;
            _selected = true;
            ShowToolbar();
            Invalidate();
        }
    }

    internal sealed partial class QuickShotContext
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmFlush();

        void Recapture(CaptureRegion saved)
        {
            Rectangle area = saved == null ? Rectangle.Empty : saved.Resolve();
            if (area.IsEmpty)
                MessageBox.Show("显示器布局已变化或没有有效区域，请重新框选。", "QuickShot");
            dispatcher.BeginInvoke(new Action(delegate { CaptureArea(area); }));
        }

        void AttachRegions()
        {
            var more = new ToolStripMenuItem("更多截图");
            more.DropDownItems.Add("上次区域", null, delegate { Recapture(history.LastRegion()); });
            more.DropDownItems.Add("鼠标所在屏幕", null, delegate {
                Rectangle area = Screen.FromPoint(Cursor.Position).Bounds;
                dispatcher.BeginInvoke(new Action(delegate { CaptureArea(area); }));
            });
            more.DropDownItems.Add("主屏幕", null, delegate {
                dispatcher.BeginInvoke(new Action(delegate { CaptureArea(Screen.PrimaryScreen.Bounds); }));
            });
            more.DropDownItems.Add("全部屏幕", null, delegate {
                dispatcher.BeginInvoke(new Action(delegate { CaptureArea(SystemInformation.VirtualScreen); }));
            });
            AttachDelay(more);
            menu.Items.Add(more);
        }
    }
}

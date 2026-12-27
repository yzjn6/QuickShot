using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class PinWorkspace
    {
        sealed class ClosedPin
        {
            internal readonly PinDocument Document;
            readonly Rectangle bounds;
            readonly double zoom, opacity;
            readonly bool locked, top;

            internal ClosedPin(PinWindow window)
            {
                Document = window.Document;
                bounds = window.Bounds;
                zoom = window.Zoom;
                opacity = window.Opacity;
                locked = window.Locked;
                top = window.Pinned;
            }

            internal void Apply(PinWindow window)
            {
                window.ResizeAt(zoom, Point.Empty);
                var work = Screen.FromRectangle(bounds).WorkingArea;
                window.Location = new Point(Math.Max(work.Left, Math.Min(bounds.Left, work.Right - window.Width)),
                    Math.Max(work.Top, Math.Min(bounds.Top, work.Bottom - window.Height)));
                window.Opacity = opacity;
                window.Pinned = top;
                window.Locked = locked;
            }

            internal long Bytes
            {
                get { return (long)Document.Image.Width * Document.Image.Height * (Document.Animation!=null ? 4*Document.Animation.Count : Document.Original == null ? 4 : 8); }
            }
        }

        readonly List<ClosedPin> closed = new List<ClosedPin>();
        bool disposing;
        ToolStripItem restore, toggle;

        internal void AttachManagement(ContextMenuStrip menu)
        {
            menu.Items.Add("贴图管理…",null,delegate { Manage(null); });
            menu.Items.Add("关闭全部贴图穿透", null, delegate { DisablePassThrough(); });
            restore = menu.Items.Add("恢复最近关闭的贴图", null, delegate { Restore(); });
            toggle = menu.Items.Add("隐藏全部贴图", null, delegate { Toggle(); });
            UpdateMenu();
        }

        void UpdateMenu()
        {
            if (disposing || restore == null) return;
            restore.Enabled = closed.Count > 0;
            toggle.Enabled = windows.Count+live.Count > 0;
            toggle.Text = windows.Exists(w => w.Visible) || live.Exists(w=>w.Visible) ? "隐藏全部贴图" : "显示全部贴图";
        }

        void Remember(PinWindow window)
        {
            closed.Add(new ClosedPin(window));
            window.Retained = true;
            long bytes = 0;
            foreach (var item in closed) bytes += item.Bytes;
            while (closed.Count > 1 && (closed.Count > 12 || bytes > 128L * 1024 * 1024))
            {
                bytes -= closed[0].Bytes;
                closed[0].Document.Dispose();
                closed.RemoveAt(0);
            }
        }

        internal void Restore()
        {
            if (closed.Count == 0) return;
            var item = closed[closed.Count - 1];
            Open(item.Document, item);
            closed.RemoveAt(closed.Count - 1);
            UpdateMenu();
        }

        internal Action HideForCapture()
        {
            var visible = new List<Form>(windows.FindAll(window => window.Visible));
            visible.AddRange(live.FindAll(window=>window.Visible));
            foreach (var window in visible) window.Hide();
            return delegate {
                foreach (var window in visible)
                    if (!window.IsDisposed && !disposing) window.Show();
                UpdateMenu();
            };
        }

        internal void DisablePassThrough()
        {
            foreach (var window in windows) window.PassThrough = false;
        }

        internal void Toggle()
        {
            bool show = !windows.Exists(w => w.Visible) && !live.Exists(w=>w.Visible);
            foreach(var pin in live)pin.Visible=show;
            foreach (var window in windows) window.Visible = show;
            UpdateMenu();
        }
    }
}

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
                window.ResizeAt(zoom, Point.Empty,true);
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
        string activeGroup;
        bool InGroup(PinDocument doc) { return activeGroup==null || doc.Group==activeGroup; }

        internal void SwitchGroup(string name)
        {
            activeGroup=name;
            foreach (var window in windows) window.Visible=InGroup(window.Document);
            UpdateMenu();
        }

        void PopulateGroups(ToolStripMenuItem groups)
        {
            while (groups.DropDownItems.Count>0)
            {
                var old=groups.DropDownItems[0];
                groups.DropDownItems.RemoveAt(0);
                old.Dispose();
            }
            var names=new SortedSet<string>();
            if (activeGroup!=null) names.Add(activeGroup);
            foreach (var window in windows) names.Add(window.Document.Group);
            foreach (var item in closed) names.Add(item.Document.Group);
            groups.DropDownItems.Add(new ToolStripMenuItem("所有分组",null,delegate { SwitchGroup(null); }) { Checked=activeGroup==null });
            foreach (var name in names)
            {
                string group=name;
                if (string.IsNullOrWhiteSpace(group)) continue;
                groups.DropDownItems.Add(new ToolStripMenuItem(group.Replace("&","&&"),null,delegate { SwitchGroup(group); })
                    { Checked=group==activeGroup });
            }
        }

        internal void AttachManagement(ToolStripItemCollection menu)
        {
            var groups=new ToolStripMenuItem("切换贴图分组");
            groups.DropDownItems.Add("所有分组");
            groups.DropDownOpening+=delegate { PopulateGroups(groups); };
            menu.Add(groups);
            menu.Add("贴图管理…",null,delegate { Manage(null); });
            menu.Add("关闭全部贴图穿透", null, delegate { DisablePassThrough(); });
            restore = menu.Add("恢复最近关闭的贴图", null, delegate { Restore(); });
            toggle = menu.Add("隐藏全部贴图", null, delegate { Toggle(); });
            UpdateMenu();
        }

        void UpdateMenu()
        {
            if (disposing || restore == null) return;
            restore.Enabled = closed.Exists(item=>InGroup(item.Document));
            restore.Text=activeGroup==null ? "恢复最近关闭的贴图" : "恢复本组最近贴图";
            toggle.Text=activeGroup==null ? "隐藏全部贴图" : "隐藏本组贴图";
            toggle.Enabled = windows.Exists(w=>InGroup(w.Document)) || (activeGroup==null && live.Count>0);
            if (!windows.Exists(w=>w.Visible && InGroup(w.Document)) && (activeGroup!=null || !live.Exists(w=>w.Visible)))
                toggle.Text=activeGroup==null ? "显示全部贴图" : "显示本组贴图";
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
            int index=closed.FindLastIndex(pin=>InGroup(pin.Document));
            if (index<0) return;
            var item=closed[index];
            Open(item.Document,item);
            closed.RemoveAt(index);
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
            bool show=!windows.Exists(w=>w.Visible && InGroup(w.Document)) && (activeGroup!=null || !live.Exists(w=>w.Visible));
            if (activeGroup==null) foreach(var pin in live)pin.Visible=show;
            foreach (var window in windows) if (InGroup(window.Document)) window.Visible=show;
            UpdateMenu();
        }
    }
}

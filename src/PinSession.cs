using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.Serialization;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class PinWorkspace
    {
        [DataContract]
        sealed class Session
        {
            [DataMember] internal int Version = 1;
            [DataMember] internal bool Enabled;
            [DataMember] internal List<Placement> Active = new List<Placement>();
        }

        [DataContract]
        sealed class Placement
        {
            [DataMember] internal Guid Id, Source;
            [DataMember] internal bool Animated;
            [DataMember] internal int X, Y;
            [DataMember] internal double Zoom, Opacity;
            [DataMember] internal bool Top, Locked, Visible, Transparent;
            [DataMember] internal string Monitor, Group;
        }

        internal Func<bool> IsSensitive;
        internal bool RestoreEnabled { get; private set; }
        string storage;
        string Index { get { return Path.Combine(storage, "session.json"); } }
        string SourceFile(Guid id) { return Path.Combine(storage, id.ToString("N") + ".qsp"); }

        internal int LoadSession(string folder)
        {
            pinView=PinViewOptions.Load(folder);
            storage = Path.Combine(folder, "pins");
            if (!File.Exists(Index)) return 0;
            var state = JsonFile.Read<Session>(Index);
            if (state == null || state.Version != 1 || state.Active == null) throw new InvalidDataException();
            RestoreEnabled = state.Enabled;
            if (!RestoreEnabled) return 0;
            int failed = 0;
            foreach (var item in state.Active)
            {
                try
                {
                    if (item == null || item.Id == Guid.Empty || item.Source == Guid.Empty ||
                        !(item.Zoom >= 1.0/32000 && item.Zoom <= 8 && item.Opacity >= 0.1 && item.Opacity <= 1))
                        throw new InvalidDataException();
                    var doc = ProjectFile.Read(SourceFile(item.Source));
                    if(item.Animated)
                    {
                        try
                        {
                            var clip=PinAnimation.Load(SourceFile(item.Source)+".frames",doc.Image.Size);
                            doc.Image.Dispose();
                            doc.Animation=clip;
                        }
                        catch { failed++; }
                    }
                    doc.Id = item.Id;
                    if (!string.IsNullOrWhiteSpace(item.Group)) doc.Group=item.Group;
                    Open(doc, null, item);
                }
                catch { failed++; }
            }
            return failed;
        }

        internal void SetRestore(bool enabled)
        {
            Directory.CreateDirectory(storage);
            var previous = File.Exists(Index) ? JsonFile.Read<Session>(Index) : new Session();
            if (previous == null || previous.Version != 1 || previous.Active == null) throw new InvalidDataException();
            var session = new Session { Enabled=enabled };
            var created = new List<Guid>();
            try
            {
                if (enabled)
                {
                    foreach (var window in windows)
                    {
                        if (window.Document.Sensitive) continue;
                        var item = new Placement { Group=window.Document.Group, Id=window.Document.Id, Source=Guid.NewGuid(), X=window.Left, Y=window.Top,
                            Zoom=window.Zoom, Opacity=window.Opacity, Top=window.Pinned, Locked=window.Locked,
                            Visible=window.Visible, Transparent=window.PassThrough, Monitor=Screen.FromRectangle(window.Bounds).DeviceName };
                        ProjectFile.Write(SourceFile(item.Source), window.Document, true);
                        created.Add(item.Source);
                        if(window.Document.Animation!=null)
                        {
                            window.Document.Animation.Save(SourceFile(item.Source)+".frames");
                            item.Animated=true;
                        }
                        session.Active.Add(item);
                    }
                }
                JsonFile.Write(Index,session);
            }
            catch
            {
                foreach (var id in created) DeleteSource(id);
                throw;
            }
            RestoreEnabled = enabled;
            foreach (var item in previous.Active)
                if (item != null && !created.Contains(item.Source)) DeleteSource(item.Source);
        }

        void DeleteSource(Guid id)
        {
            File.Delete(SourceFile(id)+".frames");
            File.Delete(SourceFile(id));
        }

        static void Position(PinWindow window, Placement item)
        {
            window.ResizeAt(item.Zoom, Point.Empty,true);
            var screen = Screen.FromPoint(new Point(item.X, item.Y));
            foreach (var monitor in Screen.AllScreens)
                if (monitor.DeviceName == item.Monitor) screen = monitor;
            var work = screen.WorkingArea;
            window.Location = new Point(Math.Max(work.Left, Math.Min(work.Right-window.Width, item.X)),
                Math.Max(work.Top, Math.Min(work.Bottom-window.Height, item.Y)));
            window.Opacity = item.Opacity;
            window.Pinned = item.Top;
            window.Locked = item.Locked;
        }

        internal void AttachSession(ToolStripItemCollection menu, string folder, NotifyIcon tray)
        {
            try
            {
                int failed = LoadSession(folder);
                if (failed > 0) tray.ShowBalloonTip(3000, "贴图恢复", failed + " 项贴图或动画数据无法读取，已尽量恢复静态画面。", ToolTipIcon.Warning);
            }
            catch { tray.ShowBalloonTip(3000, "贴图恢复", "无法读取上次的贴图列表。", ToolTipIcon.Warning); }
            var toggle = new ToolStripMenuItem("启动恢复未关闭贴图") { Checked=RestoreEnabled };
            toggle.Click += delegate {
                if (!RestoreEnabled && MessageBox.Show("本机将保存未关闭贴图及其原图（包括遮挡前内容）。是否开启？",
                    "启动恢复贴图", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                try { SetRestore(!RestoreEnabled); }
                catch (Exception ex) { MessageBox.Show(ex.Message, "无法保存贴图设置"); }
                toggle.Checked = RestoreEnabled;
            };
            menu.Add(toggle);
            menu.Add("贴图操作…",null,delegate {
                try { pinView.Edit(folder); }
                catch(Exception ex) { MessageBox.Show(ex.Message,"无法保存贴图设置"); }
            });
        }
    }
}

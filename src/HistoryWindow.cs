using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed class HistoryWindow : Form
    {
        readonly HistoryStore store;
        readonly PinWorkspace pins;
        readonly ComboBox kind=new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList,Width=88,AccessibleName="历史类型" };
        readonly TextBox search = new TextBox { Width = 170 };
        readonly PreviewList list = new PreviewList { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true,
            HideSelection = false, MultiSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable };
        readonly ImageList thumbs = new ImageList { ImageSize = new Size(112,70), ColorDepth = ColorDepth.Depth32Bit };
        readonly FlowLayoutPanel bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6) };
        List<HistoryEntry> items;

        internal HistoryWindow(HistoryStore store, PinWorkspace pins, Action<CaptureRegion> recapture = null)
        {
            ReaderStyle.Window(this);
            list.BorderStyle=BorderStyle.None;
            list.BackColor=Theme.Bg;
            list.ForeColor=Theme.Icon;
            this.store = store;
            this.pins = pins;
            Text = "QuickShot · 历史记录";
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(1120,650);
            MinimumSize = new Size(580,360);
            list.Columns.Add("预览",128);
            list.Columns.Add("时间 / 尺寸 / 操作",390);
            list.Columns.Add("版本",168);
            list.Columns.Add("标签",160);
            list.Columns.Add("文件",220);
            list.SmallImageList = thumbs;
            list.DoubleClick += delegate { Run(Edit); };
            list.Scrolled = LoadPreviews;
            bar.Controls.Add(new Label { Text="搜索", AutoSize=true, Margin=new Padding(4,8,0,0) });
            bar.Controls.Add(search);
            kind.Items.AddRange(new object[]{"全部","截图","贴图","长图","录屏"});
            kind.SelectedIndex=0;
            kind.SelectedIndexChanged+=delegate { Filter(); };
            bar.Controls.Add(kind);
            search.TextChanged += delegate { Filter(); };
            ButtonFor("复制", delegate(HistoryEntry item) {
                if (item.IsRecording)
                {
                    if (!File.Exists(item.ExportPath)) throw new IOException("录屏文件已被移动或删除。");
                    Clipboard.SetFileDropList(new System.Collections.Specialized.StringCollection { item.ExportPath });
                    return;
                }
                using (var doc = store.Load(item.Id))
                    if (!ClipboardImage.Set(doc.Image, Handle)) throw new IOException("剪贴板暂时不可用。");
            });
            ButtonFor("保存为…", delegate(HistoryEntry item) {
                if (item.IsRecording)
                {
                    if (!File.Exists(item.ExportPath)) throw new IOException("录屏文件已被移动或删除。");
                    string ext=Path.GetExtension(item.ExportPath);
                    using (var picker=new SaveFileDialog { FileName=Path.GetFileName(item.ExportPath),Filter="录屏文件|*"+ext,RestoreDirectory=true })
                        if (picker.ShowDialog(this)==DialogResult.OK)
                        {
                            if (!string.Equals(Path.GetExtension(picker.FileName),ext,StringComparison.OrdinalIgnoreCase))
                                throw new IOException("请选择相同格式 "+ext);
                            File.Copy(item.ExportPath,picker.FileName,true);
                        }
                    return;
                }
                using (var doc = store.Load(item.Id))
                using (var dialog = new SaveFileDialog { Filter="PNG 图片|*.png", FileName="QuickShot_" + item.Created.ToLocalTime().ToString("yyyyMMdd_HHmmss"), RestoreDirectory=true })
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                        ImageFiles.Save(doc.Image, dialog.FileName, System.Drawing.Imaging.ImageFormat.Png, File.Exists(dialog.FileName));
            });
            ButtonFor("贴图", delegate(HistoryEntry item) { pins.Add(store.Load(item.Id)); });
            ButtonFor("二维码", delegate(HistoryEntry item) {
                using (var doc = store.Load(item.Id)) BarcodeWindow.Show(this, doc.Image);
            });
            ButtonFor("文字识别", delegate(HistoryEntry item) {
                bool recognized;
                using (var doc = store.Load(item.Id))
                    OcrWindow.ShowResult(this,doc.Image,false,out recognized,text=>store.IndexRecognized(item.Id,text));
            });
            ButtonFor("编辑", Edit);
            ButtonFor("上一版", SelectParent);
            if (recapture != null) ButtonFor("重截", delegate(HistoryEntry item) {
                if (item.Region == null) throw new InvalidOperationException("这条记录没有屏幕区域。");
                Hide();
                recapture(item.Region);
            });
            ButtonFor("打开目录", delegate(HistoryEntry item) {
                if (string.IsNullOrEmpty(item.ExportPath) || !File.Exists(item.ExportPath)) throw new IOException("没有可用的导出文件。");
                System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + item.ExportPath.Replace("\"","") + "\"");
            });
            AddButton("删除", delegate { Remove(false); });
            AddButton("清空", delegate { Remove(true); });
            AddButton("保留设置", Configure);
            Controls.Add(list);
            Controls.Add(bar);
            var footer=new FlowLayoutPanel { Dock=DockStyle.Bottom,AutoSize=true,Padding=new Padding(8) };
            var tags=new TextBox { Width=300,MaxLength=400,AccessibleName="标签，逗号分隔",Margin=new Padding(6,6,6,0) };
            var apply=new Button { Text="保存标签",Enabled=false };
            ReaderStyle.Action(apply,false);
            footer.Controls.Add(new Label { Text="标签",AutoSize=true,Margin=new Padding(4,9,0,0) });
            footer.Controls.Add(tags);
            footer.Controls.Add(apply);
            Controls.Add(footer);
            tags.Enabled=false;
            list.SelectedIndexChanged+=delegate {
                bool single=list.SelectedItems.Count==1;
                tags.Enabled=apply.Enabled=single && store.CanRecord;
                tags.Text=single ? ((HistoryEntry)list.SelectedItems[0].Tag).Tags : "";
            };
            apply.Click+=delegate { Run(delegate(HistoryEntry entry) {
                store.SetTags(entry.Id,tags.Text);
                foreach (ListViewItem row in list.Items)
                    if (((HistoryEntry)row.Tag).Id==entry.Id) { row.Selected=true; row.EnsureVisible(); break; }
            }); };
            tags.KeyDown+=delegate(object sender,KeyEventArgs e) {
                if (e.KeyCode==Keys.Enter) { e.SuppressKeyPress=true; apply.PerformClick(); }
            };
            store.Changed += Reload;
            Shown += delegate { Reload(); };
            list.Resize += delegate { LoadPreviews(); };
        }

        void AddButton(string text, Action action)
        {
            var button = new Button { Text=text, AutoSize=true, MinimumSize=new Size(52,28), Width=56 };
            ReaderStyle.Action(button,text=="复制");
            button.Click += delegate { try { action(); } catch (Exception ex) { MessageBox.Show(this, ex.Message, "历史记录"); } };
            bar.Controls.Add(button);
        }

        void ButtonFor(string text, Action<HistoryEntry> action)
        {
            AddButton(text, delegate { Run(action); });
        }

        void Run(Action<HistoryEntry> action)
        {
            if (list.SelectedItems.Count != 1) return;
            try { action((HistoryEntry)list.SelectedItems[0].Tag); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "无法操作该记录"); }
        }

        void Edit(HistoryEntry item)
        {
            if (item.IsRecording)
            {
                if (!File.Exists(item.ExportPath)) throw new IOException("录屏文件已被移动或删除。");
                System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + item.ExportPath.Replace("\"","") + "\"");
                return;
            }
            using (var doc = store.Load(item.Id))
            using (var editor = CaptureForm.EditDocument(doc, Screen.FromControl(this).Bounds, pins.Add, null))
            {
                editor.History=store;
                editor.HistoryParent=item;
                editor.HistoryFailed=delegate { MessageBox.Show(editor,"操作已完成，但新版本写入历史失败。"); };
                editor.ShowDialog(this);
            }
        }

        void SelectParent(HistoryEntry item)
        {
            if (item.ParentId==Guid.Empty) throw new InvalidOperationException("这是原始版本。");
            kind.SelectedIndex=0;
            search.Clear();
            foreach (ListViewItem row in list.Items)
            {
                if (((HistoryEntry)row.Tag).Id!=item.ParentId) continue;
                list.SelectedItems.Clear();
                row.Selected=row.Focused=true;
                row.EnsureVisible();
                list.Focus();
                return;
            }
            throw new InvalidOperationException("上一版已被清理，当前版本仍可单独使用。");
        }

        void Reload()
        {
            items = store.Entries();
            Filter();
        }

        void Filter()
        {
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                thumbs.Images.Clear();
                if (items == null) return;
                foreach (var item in items)
                {
                    if (kind.SelectedIndex>0 && item.Kind!=kind.Text) continue;
                    string name = string.IsNullOrEmpty(item.ExportPath) ? "" : Path.GetFileName(item.ExportPath);
                    if ((item.Label + " " + name + " " + item.Tags + " " + item.VersionLabel + " " + item.Family.ToString("N") + " " + (store.Sensitive ? "" : item.SearchText)).IndexOf(search.Text.Trim(), StringComparison.OrdinalIgnoreCase) < 0) continue;
                    list.Items.Add(new ListViewItem(new[] { "", item.Label, item.VersionLabel, item.Tags, name }) { Tag=item });
                }
            }
            finally { list.EndUpdate(); }
            LoadPreviews();
        }

        void LoadPreviews()
        {
            if (!list.IsHandleCreated || list.Items.Count == 0 || list.TopItem == null) return;
            int start = list.TopItem.Index;
            int end = Math.Min(list.Items.Count, start + list.Height / 70 + 3);
            for (int i=start; i<end; i++)
            {
                var row = list.Items[i];
                if (row.ImageIndex >= 0) continue;
                var item = (HistoryEntry)row.Tag;
                try
                {
                    using (var image = new Bitmap(store.Preview(item.Id)))
                    using (var preview = new Bitmap(112,70))
                    {
                        using (var g = Graphics.FromImage(preview))
                        {
                            float scale = Math.Min(112f/image.Width,70f/image.Height);
                            int w = Math.Max(1,(int)(image.Width*scale)), h = Math.Max(1,(int)(image.Height*scale));
                            g.DrawImage(image,(112-w)/2,(70-h)/2,w,h);
                        }
                        var handle = thumbs.Handle;
                        thumbs.Images.Add(preview);
                        row.ImageIndex = thumbs.Images.Count - 1;
                    }
                }
                catch (Exception) { row.Text = "无预览"; }
            }
        }

        void Remove(bool all)
        {
            var ids = new List<Guid>();
            if (all) { foreach (var item in items) ids.Add(item.Id); }
            else foreach (ListViewItem row in list.SelectedItems) ids.Add(((HistoryEntry)row.Tag).Id);
            if (ids.Count == 0) return;
            if (MessageBox.Show(this, "删除 " + ids.Count + " 条历史记录？已导出的文件将保留。", "历史记录",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                store.Delete(ids);
        }

        void Configure()
        {
            var options = store.Options;
            using (var dialog = new Form { Text="历史保留设置", ClientSize=new Size(420,304), StartPosition=FormStartPosition.CenterParent,
                FormBorderStyle=FormBorderStyle.FixedDialog, MaximizeBox=false, MinimizeBox=false })
            {
                var enabled = new CheckBox { Text="记录截图历史", Checked=options.Enabled, Left=18, Top=15, Width=350 };
                var editable = new CheckBox { Text="保留可编辑原图（包含遮挡前的内容）", Checked=options.Editable, Left=18, Top=45, Width=360 };
                var count = new NumericUpDown { Left=170, Top=84, Minimum=1, Maximum=2000, Value=options.Count };
                var size = new NumericUpDown { Left=170, Top=118, Minimum=1, Maximum=16384, Value=options.Megabytes };
                var days=new NumericUpDown { Left=170,Top=152,Minimum=0,Maximum=3650,Value=options.Days };
                var index=new CheckBox { Text="本地保存识别文字用于搜索（关闭后清除）",
                    Left=18,Top=189,Width=385,Checked=options.IndexText };
                var ok = new Button { Left=270, Top=246, Text="保存", DialogResult=DialogResult.OK };
                dialog.Controls.AddRange(new Control[] { enabled, editable, count, size, days, index, ok,
                    new Label { Left=18,Top=154,Text="保留天数（0 不限）",AutoSize=true },
                    new Label { Left=18, Top=86, Text="最多保留条数", AutoSize=true },
                    new Label { Left=18, Top=120, Text="容量上限 (MB)", AutoSize=true } });
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if ((count.Value < options.Count || size.Value < options.Megabytes ||
                    (days.Value>0 && (options.Days==0 || days.Value<options.Days))) &&
                    MessageBox.Show(this, "降低上限可能立即删除较早记录，继续吗？", Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                if (options.IndexText && !index.Checked &&
                    MessageBox.Show(this,"清除已保存的文字索引？截图和标签会保留。",Text,MessageBoxButtons.YesNo)!=DialogResult.Yes) return;
                store.Configure(new HistoryOptions { IndexText=index.Checked, Enabled=enabled.Checked, Editable=editable.Checked, Count=(int)count.Value, Days=(int)days.Value, Megabytes=(int)size.Value });
            }
        }

        internal sealed class PreviewList : ListView
        {
            internal Action Scrolled;
            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                if ((m.Msg == 0x115 || m.Msg == 0x20A || m.Msg == 0x101) && Scrolled != null) Scrolled();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                store.Changed -= Reload;
                thumbs.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

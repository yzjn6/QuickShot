using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed class SettingsWindow : Form
    {
        sealed class Entry
        {
            internal string Title,Terms;
            internal Action Activate;
            public override string ToString() { return Title; }
        }

        readonly List<Entry> entries=new List<Entry>();
        internal readonly TextBox Search=new TextBox { Dock=DockStyle.Top,AccessibleName="搜索设置" };
        internal readonly ListBox Results=new ListBox { Dock=DockStyle.Fill,IntegralHeight=false,ItemHeight=34,
            DrawMode=DrawMode.OwnerDrawFixed,BorderStyle=BorderStyle.None };
        readonly Label message=new Label { Dock=DockStyle.Bottom,Height=32,TextAlign=ContentAlignment.MiddleLeft };
        readonly string folder;

        internal SettingsWindow(string directory,CaptureKey primary,CaptureKey[] others,ContextMenuStrip menu)
        {
            folder=directory;
            Text="QuickShot · 设置";
            AutoScaleMode=AutoScaleMode.Dpi;
            StartPosition=FormStartPosition.CenterScreen;
            ClientSize=new Size(520,468);
            MinimumSize=new Size(360,300);
            Padding=new Padding(16);
            var header=new Label { Text="搜索设置",Dock=DockStyle.Top,Height=28 };
            var open=new Button { Text="打开",Dock=DockStyle.Bottom,Height=32 };
            Controls.Add(Results);
            Controls.Add(message);
            Controls.Add(open);
            Controls.Add(Search);
            Controls.Add(header);
            AcceptButton=open;
            Add("保存设置","主按钮 快速保存 保存为 文件名 模板 PNG JPEG WebP 质量 背景 默认",delegate {
                using(var dialog=new SaveSettings(folder))dialog.ShowDialog(this);
            });
            Add("全局快捷键","热键 截图 快速键 贴图 窗口 上次区域 全屏 冲突 清空",delegate {
                using(var dialog=primary.Settings(others))dialog.ShowDialog(this);
            });
            Add("编号设置","起始数字 空号 自动补位",delegate {
                var settings=UserSettings.Read(folder);
                using(var dialog=new NumberSettings(settings.FirstNumber??1,settings.ReuseNumbers))
                    if(dialog.ShowDialog(this)==DialogResult.OK)dialog.Save(folder);
            });
            Add("恢复工具样式","默认 颜色 粗细 字号 画笔 箭头 形状 编号 马赛克 文字",ResetStyles);
            foreach(ToolStripItem item in Commands(menu.Items))
            {
                var command=item;
                string terms;
                switch(command.Text)
                {
                    case "悬浮截图按钮": terms="浮窗 快捷入口"; break;
                    case "鼠标手势…": terms="全局 修饰键 中键 侧键 动作"; break;
                    case "截图自动保存…": terms="自动保存 留档 触发 保留 容量 目录"; break;
                    case "快速保存目录…": terms="快存 路径 文件夹"; break;
                    case "截图包含贴图": terms="捕获 显示 隐藏"; break;
                    case "启动恢复未关闭贴图": terms="会话 隐私 开机"; break;
                    case "敏感模式（本次运行不记录历史）": terms="隐私 禁用历史"; break;
                    case "贴图操作…": terms="缩放 范围 双击 透明度 滚轮 适应屏幕"; break;
                    case "贴图管理…": terms="分组 排列 对齐"; break;
                    case "历史记录": terms="隐私 清理 原图 保存"; break;
                    default: continue;
                }
                Add(command.Text,terms,delegate {
                    command.PerformClick();
                    var check=command as ToolStripMenuItem;
                    if(check!=null && (check.CheckOnClick || command.Text.Contains("悬浮") || command.Text.Contains("包含贴图") ||
                        command.Text.StartsWith("启动恢复")))message.Text=command.Text+(check.Checked?" · 已开启":" · 已关闭");
                });
            }
            Results.DrawItem+=delegate(object sender,DrawItemEventArgs e) {
                if(e.Index<0)return;
                e.DrawBackground();
                var rect=Rectangle.Inflate(e.Bounds,-8,0);
                TextRenderer.DrawText(e.Graphics,Results.Items[e.Index].ToString(),e.Font,rect,e.ForeColor,
                    TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
                e.DrawFocusRectangle();
            };
            Search.TextChanged+=delegate { Filter(); };
            Search.KeyDown+=delegate(object sender,KeyEventArgs e) {
                if(e.KeyCode==Keys.Down && Results.Items.Count>0) { Results.Focus(); e.SuppressKeyPress=true; }
            };
            open.Click+=delegate { ActivateEntry(); };
            Results.DoubleClick+=delegate { ActivateEntry(); };
            Filter();
            Shown+=delegate { Search.Focus(); };
        }

        static IEnumerable<ToolStripItem> Commands(ToolStripItemCollection items)
        {
            foreach(ToolStripItem item in items)
            {
                yield return item;
                var parent=item as ToolStripMenuItem;
                if(parent!=null && parent.HasDropDownItems)
                    foreach(var child in Commands(parent.DropDownItems))yield return child;
            }
        }

        void Add(string title,string terms,Action activate)
        {
            entries.Add(new Entry { Title=title,Terms=terms,Activate=activate });
        }

        void Filter()
        {
            string query=Search.Text.Trim();
            Results.Items.Clear();
            foreach(var entry in entries)
                if((entry.Title+" "+entry.Terms).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)
                    Results.Items.Add(entry);
            if(Results.Items.Count!=0)Results.SelectedIndex=0;
            message.Text=Results.Items.Count==0?"未找到匹配项":"";
        }

        void ActivateEntry()
        {
            var entry=Results.SelectedItem as Entry;
            if(entry==null)return;
            try { entry.Activate(); }
            catch(Exception ex) { message.Text=ex.Message; }
        }

        void ResetStyles()
        {
            using(var dialog=new Form { Text="恢复默认样式",StartPosition=FormStartPosition.CenterParent,
                ClientSize=new Size(360,122),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false })
            {
                var choice=new ComboBox { Left=16,Top=15,Width=328,DropDownStyle=ComboBoxStyle.DropDownList };
                choice.Items.AddRange(new object[]{"全部工具","拖动","矩形","椭圆","箭头","编号","画笔","文字","马赛克","荧光笔","聚光灯","局部放大","橡皮擦"});
                choice.SelectedIndex=0;
                var apply=new Button { Text="恢复默认",Left=150,Top=68,Width=94,DialogResult=DialogResult.OK };
                var close=new Button { Text="取消",Left=254,Top=68,Width=90,DialogResult=DialogResult.Cancel };
                dialog.Controls.AddRange(new Control[]{choice,apply,close});
                dialog.CancelButton=close;
                if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                UserSettings.Update(folder,s=>{
                    if(choice.SelectedIndex==0)s.Styles.Clear();
                    else s.Styles.Remove(((ToolKind)(choice.SelectedIndex-1)).ToString());
                });
                message.Text=choice.Text+" · 已恢复默认样式，下次截图生效。";
            }
        }
    }
}

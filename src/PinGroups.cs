using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class PinWorkspace
    {
        internal static Point Cascade(Rectangle desired,Rectangle work,List<Rectangle> existing)
        {
            int right=Math.Max(work.Left,work.Right-desired.Width);
            int bottom=Math.Max(work.Top,work.Bottom-desired.Height);
            var start=new Point(Math.Max(work.Left,Math.Min(right,desired.Left)),
                Math.Max(work.Top,Math.Min(bottom,desired.Top)));
            int step=Math.Max(16,Math.Min(36,Math.Min(desired.Width,desired.Height)/3));
            for (int ring=0;ring<=Math.Min(64,existing.Count+1);ring++)
            {
                foreach (int dx in new[]{ring,-ring,0})
                    foreach (int dy in new[]{ring,-ring,0})
                    {
                        if (ring>0 && dx==0 && dy==0) continue;
                        var p=new Point(start.X+dx*step,start.Y+dy*step);
                        if (p.X<work.Left || p.X>right || p.Y<work.Top || p.Y>bottom) continue;
                        if (!existing.Exists(r=>Math.Abs(r.X-p.X)<step/2 && Math.Abs(r.Y-p.Y)<step/2))
                            return p;
                    }
            }
            return start;
        }

        internal enum Arrangement { Left,Right,Top,Bottom,Horizontal,Vertical,Width,Height,Grid,Hide,Show }

        internal List<string> Arrange(List<PinWindow> targets,Arrangement mode)
        {
            var errors=new List<string>();
            var movable=new List<PinWindow>();
            foreach (var pin in targets)
            {
                if (pin.IsDisposed || !windows.Contains(pin)) { errors.Add("贴图已关闭"); continue; }
                if (mode==Arrangement.Hide || mode==Arrangement.Show) { pin.Visible=mode==Arrangement.Show; continue; }
                if (pin.Locked) { errors.Add(pin.Document.Id.ToString("N").Substring(0,6)+" 已锁定"); continue; }
                movable.Add(pin);
            }
            UpdateMenu();
            if (movable.Count==0) return errors;
            var reference=movable[0];
            var work=Screen.FromRectangle(reference.Bounds).WorkingArea;
            int left=movable.Min(p=>p.Left), top=movable.Min(p=>p.Top);
            int right=movable.Max(p=>p.Right), bottom=movable.Max(p=>p.Bottom);
            bool across=mode==Arrangement.Horizontal;
            if (across || mode==Arrangement.Vertical)
                movable.Sort((a,b)=>across ? a.Left.CompareTo(b.Left) : a.Top.CompareTo(b.Top));
            int span=across?right-left:bottom-top;
            int sum=movable.Sum(p=>across?p.Width:p.Height);
            double gap=(span-sum)/(double)Math.Max(1,movable.Count-1);
            if ((across || mode==Arrangement.Vertical) && gap<0)
            {
                errors.Add("首尾之间空间不足，请先拉开距离或使用平铺。");
                return errors;
            }
            int columns=Math.Max(1,(int)Math.Ceiling(Math.Sqrt(movable.Count*work.Width/(double)work.Height)));
            int rows=(movable.Count+columns-1)/columns;
            int cellW=work.Width/columns,cellH=work.Height/rows;
            double position=across?left:top;
            for (int i=0;i<movable.Count;i++)
            {
                var p=movable[i];
                try
                {
                    switch (mode)
                    {
                        case Arrangement.Left: p.Left=left; break;
                        case Arrangement.Right: p.Left=right-p.Width; break;
                        case Arrangement.Top: p.Top=top; break;
                        case Arrangement.Bottom: p.Top=bottom-p.Height; break;
                        case Arrangement.Horizontal: p.Left=(int)Math.Round(position); position+=p.Width+gap; break;
                        case Arrangement.Vertical: p.Top=(int)Math.Round(position); position+=p.Height+gap; break;
                        case Arrangement.Width: p.ResizeAt(reference.Width/(double)p.Document.Image.Width,Point.Empty); break;
                        case Arrangement.Height: p.ResizeAt(reference.Height/(double)p.Document.Image.Height,Point.Empty); break;
                        case Arrangement.Grid:
                            double scale=Math.Min((cellW-10)/(double)p.Document.Image.Width,(cellH-10)/(double)p.Document.Image.Height);
                            p.ResizeAt(Math.Min(1,scale),Point.Empty,true);
                            p.Location=new Point(work.Left+i%columns*cellW+(cellW-p.Width)/2,work.Top+i/columns*cellH+(cellH-p.Height)/2);
                            break;
                    }
                    if ((mode==Arrangement.Width && p.Width!=reference.Width) ||
                        (mode==Arrangement.Height && p.Height!=reference.Height) ||
                        (mode==Arrangement.Grid && (p.Width>cellW || p.Height>cellH)))
                        errors.Add(p.Document.Id.ToString("N").Substring(0,6)+" 达到缩放限制");
                }
                catch (Exception ex) { errors.Add(p.Document.Id.ToString("N").Substring(0,6)+" "+ex.Message); }
            }
            return errors;
        }

        internal void Manage(PinWindow selected)
        {
            using (var dialog=new Form { Text="贴图管理",StartPosition=FormStartPosition.CenterScreen,TopMost=true,
                Size=new Size(790,490),MinimumSize=new Size(620,380) })
            {
                var bar=new FlowLayoutPanel { Dock=DockStyle.Top,AutoSize=true,Padding=new Padding(5) };
                var footer=new FlowLayoutPanel { Dock=DockStyle.Bottom,AutoSize=true,Padding=new Padding(5) };
                var filter=new ComboBox { DropDownStyle=ComboBoxStyle.DropDownList,Width=126 };
                var group=new ComboBox { Width=128,MaxLength=32 };
                var list=new ListView { View=View.Details,MultiSelect=true,HideSelection=false,FullRowSelect=true,Dock=DockStyle.Fill };
                list.Columns.Add("编号",84);
                list.Columns.Add("分组",145);
                list.Columns.Add("尺寸",130);
                list.Columns.Add("位置",130);
                list.Columns.Add("状态",190);
                var assign=new Button { Text="移入组",Width=78,Height=28 };
                var all=new Button { Text="全选",Width=66,Height=28 };
                bar.Controls.AddRange(new Control[] {filter,all,group,assign});
                dialog.Controls.Add(list); dialog.Controls.Add(bar); dialog.Controls.Add(footer);
                Func<List<PinWindow>> chosen=()=>list.SelectedItems.Cast<ListViewItem>().Select(row=>(PinWindow)row.Tag).ToList();
                Action refresh=delegate {
                    var keep=chosen();
                    list.Items.Clear();
                    foreach (var p in windows)
                    {
                        if (filter.SelectedIndex>0 && p.Document.Group!=filter.Text) continue;
                        var row=new ListViewItem(new[] { p.Document.Id.ToString("N").Substring(0,6),p.Document.Group,
                            p.Width+" × "+p.Height,p.Left+", "+p.Top,(p.Visible?"显示":"隐藏")+(p.Locked?" · 锁定":"")+(p.PassThrough?" · 穿透":"") }) { Tag=p };
                        list.Items.Add(row);
                        row.Selected=keep.Contains(p) || p==selected;
                    }
                    selected=null;
                };
                Action groups=delegate {
                    filter.Items.Clear(); group.Items.Clear();
                    filter.Items.Add("所有分组");
                    foreach (string name in windows.Select(p=>p.Document.Group).Distinct())
                    {
                        filter.Items.Add(name);
                        group.Items.Add(name);
                    }
                    filter.SelectedIndex=0;
                };
                filter.SelectedIndexChanged+=delegate { refresh(); };
                all.Click+=delegate { foreach (ListViewItem row in list.Items) row.Selected=true; };
                assign.Click+=delegate {
                    string name=group.Text.Trim();
                    if (name.Length==0 || name=="所有分组") return;
                    foreach (var p in chosen()) if (!p.IsDisposed) p.Document.Group=name;
                    if (activeGroup!=null) SwitchGroup(activeGroup);
                    groups();
                    filter.SelectedItem=name;
                };
                string[] labels={"左对齐","右对齐","顶对齐","底对齐","水平等距","垂直等距","同宽","同高","平铺","隐藏","显示"};
                for (int i=0;i<labels.Length;i++)
                {
                    Arrangement action=(Arrangement)i;
                    var button=new Button { Text=labels[i],AutoSize=true,Width=60,Height=30 };
                    button.Click+=delegate {
                        var errors=Arrange(chosen(),action);
                        refresh();
                        dialog.BringToFront();
                        if (errors.Count>0) MessageBox.Show(dialog,string.Join(Environment.NewLine,errors),"部分贴图未处理");
                    };
                    footer.Controls.Add(button);
                }
                dialog.Shown+=delegate { groups(); };
                dialog.ShowDialog();
            }
        }
    }
}

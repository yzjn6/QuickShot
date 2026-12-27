using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class RecipeEditor : Form
    {
        readonly TextBox name=new TextBox { Width=245,MaxLength=32,AccessibleName="动作名称" };
        readonly ComboBox scope=new ComboBox { Width=160,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="截图范围" };
        readonly CheckBox edit=new CheckBox { Text="先编辑，再确认执行",AutoSize=true };
        readonly ListBox steps=new ListBox { Width=338,Height=154,IntegralHeight=false,AccessibleName="执行顺序",
            BorderStyle=BorderStyle.None,BackColor=Theme.HoverBg,ForeColor=Theme.Icon };
        readonly Label error=new Label { AutoSize=true,MaximumSize=new Size(500,0),ForeColor=Theme.Danger };
        readonly CaptureRecipe draft;
        readonly Dictionary<OutputStep,Button> choices=new Dictionary<OutputStep,Button>();
        readonly Button up,down,remove;

        static FlowLayoutPanel Row()
        {
            return new FlowLayoutPanel { AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=false,
                Margin=new Padding(0,4,0,4) };
        }

        static Button Add(Control parent,string title,Action handler,bool primary=false)
        {
            var button=new Button { Text=title };
            ReaderStyle.Action(button,primary);
            button.Click+=delegate { handler(); };
            parent.Controls.Add(button);
            return button;
        }

        internal RecipeEditor(CaptureRecipe current,Action<CaptureRecipe> save,Action delete)
        {
            ReaderStyle.Window(this);
            Text=current==null?"新建组合动作":"编辑组合动作";
            AutoScaleMode=AutoScaleMode.Dpi;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MinimizeBox=MaximizeBox=false;
            StartPosition=FormStartPosition.CenterScreen;
            AutoSize=true;
            AutoSizeMode=AutoSizeMode.GrowAndShrink;
            draft=current==null ? new CaptureRecipe { Name="保存并复制",Steps={OutputStep.QuickSave,OutputStep.Copy} } : current.Snapshot();
            var panel=Row();
            panel.FlowDirection=FlowDirection.TopDown;
            panel.Padding=new Padding(18);
            Controls.Add(panel);
            panel.Controls.Add(new Label { Text="动作名称与截图范围",AutoSize=true });
            var fields=Row();
            name.Text=draft.Name;
            scope.Items.AddRange(new object[] {"框选区域","全部屏幕","鼠标所在屏幕","活动窗口","上次区域"});
            scope.SelectedIndex=(int)draft.Scope;
            edit.Checked=draft.Edit;
            fields.Controls.AddRange(new Control[] { name,scope });
            panel.Controls.Add(fields);
            panel.Controls.Add(edit);
            panel.Controls.Add(new Label { Text="添加步骤",AutoSize=true,Margin=new Padding(3,14,0,4) });
            var row=Row();
            panel.Controls.Add(row);
            foreach (OutputStep step in Enum.GetValues(typeof(OutputStep)))
            {
                var selected=step;
                choices.Add(step,Add(row,CaptureRecipe.Label(step),delegate {
                    draft.Steps.Add(selected);
                    RefreshSteps(draft.Steps.Count-1);
                }));
            }
            var sequence=Row();
            panel.Controls.Add(sequence);
            sequence.Controls.Add(steps);
            var buttons=Row();
            buttons.FlowDirection=FlowDirection.TopDown;
            sequence.Controls.Add(buttons);
            up=Add(buttons,"上移",delegate { MoveStep(-1); });
            down=Add(buttons,"下移",delegate { MoveStep(1); });
            remove=Add(buttons,"移除",delegate { MoveStep(0); });
            steps.SelectedIndexChanged+=delegate { UpdateButtons(); };
            steps.KeyDown+=delegate(object sender,KeyEventArgs e) {
                if (e.KeyCode==Keys.Delete) MoveStep(0);
            };
            panel.Controls.Add(error);
            var footer=Row();
            panel.Controls.Add(footer);
            AcceptButton=Add(footer,"保存动作",delegate {
                draft.Name=name.Text.Trim();
                draft.Scope=(CaptureScope)scope.SelectedIndex;
                draft.Edit=edit.Checked;
                try { save(draft.Snapshot()); DialogResult=DialogResult.OK; }
                catch (Exception ex) { error.Text=ex.Message; }
            },true);
            CancelButton=Add(footer,"取消",delegate { Close(); });
            if (delete!=null) Add(footer,"删除动作",delegate {
                if (MessageBox.Show(this,"删除“"+current.Name+"”？",Text,MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
                try { delete(); DialogResult=DialogResult.OK; }
                catch (Exception ex) { error.Text=ex.Message; }
            }).ForeColor=Theme.Danger;
            RefreshSteps(0);
        }

        void RefreshSteps(int index)
        {
            error.Text="";
            steps.Items.Clear();
            foreach (var step in draft.Steps)
                steps.Items.Add("  "+(steps.Items.Count+1)+"    "+CaptureRecipe.Label(step));
            steps.SelectedIndex=Math.Min(index,steps.Items.Count-1);
            foreach (var pair in choices) pair.Value.Enabled=!draft.Steps.Contains(pair.Key);
            UpdateButtons();
        }

        void UpdateButtons()
        {
            int i=steps.SelectedIndex;
            up.Enabled=i>0;
            down.Enabled=i>=0 && i+1<steps.Items.Count;
            remove.Enabled=i>=0;
        }

        void MoveStep(int delta)
        {
            int index=steps.SelectedIndex;
            if (index<0 || index+delta<0 || index+delta>=draft.Steps.Count) return;
            var step=draft.Steps[index];
            draft.Steps.RemoveAt(index);
            if (delta!=0) draft.Steps.Insert(index+delta,step);
            RefreshSteps(index+delta);
        }
    }
}

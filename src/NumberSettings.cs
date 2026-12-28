using System;
using System.Drawing;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed class NumberSettings : Form
    {
        internal readonly NumericUpDown First=new NumericUpDown { Minimum=0,Maximum=9999,Width=110,Left=160,Top=18 };
        internal readonly CheckBox Reuse=new CheckBox { AutoSize=true,Left=20,Top=64,Text="添加编号时优先使用空号" };
        internal NumberSettings(int start,bool reuse)
        {
            ReaderStyle.Window(this);
            Text="编号设置";
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MinimizeBox=MaximizeBox=false;
            ShowInTaskbar=false;
            StartPosition=FormStartPosition.CenterParent;
            ClientSize=new Size(345,184);
            First.Value=Math.Max(0,Math.Min(start,9999));
            Reuse.Checked=reuse;
            var ok=new Button { Text="保存",Left=236,Top=128,DialogResult=DialogResult.OK };
            var cancel=new Button { Text="取消",Left=146,Top=128,DialogResult=DialogResult.Cancel };
            ReaderStyle.Action(ok,true);
            ReaderStyle.Action(cancel,false);
            Controls.AddRange(new Control[]{new Label { Text="起始编号",AutoSize=true,Left=20,Top=20 },
                First,Reuse,new Label { Text="删除不会改变其他编号",AutoSize=true,Left=20,Top=94 },cancel,ok});
            AcceptButton=ok;
            CancelButton=cancel;
        }

        internal void Save(string folder)
        {
            UserSettings.Update(folder,s=>{
                s.FirstNumber=(int)First.Value;
                s.ReuseNumbers=Reuse.Checked;
            });
        }
    }

    internal sealed partial class CaptureForm
    {
        int firstNumber=1,numberCursor=1;
        bool reuseNumbers;

        int NextNumber()
        {
            int next=reuseNumbers ? firstNumber : Math.Max(numberCursor,firstNumber);
            var occupied=new System.Collections.Generic.HashSet<int>();
            foreach(var shape in _shapes)
            {
                var badge=shape as ShapeNumber;
                if(badge==null)continue;
                occupied.Add(badge.Value);
                if(!reuseNumbers && badge.Value>=next && badge.Value<int.MaxValue)next=badge.Value+1;
            }
            if(next==int.MaxValue)next=firstNumber;
            while(occupied.Contains(next))next++;
            return next;
        }

        void ConfigureNumbers()
        {
            using(var dialog=new NumberSettings(firstNumber,reuseNumbers))
            {
                if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                try
                {
                    dialog.Save(_folder);
                    firstNumber=numberCursor=(int)dialog.First.Value;
                    reuseNumbers=dialog.Reuse.Checked;
                    InlineHint("下一个编号 "+NextNumber());
                }
                catch(Exception ex) { InlineHint(ex.Message); }
            }
        }
    }
}

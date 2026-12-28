using System;
using System.Drawing;
using System.Runtime.Serialization;
using System.Windows.Forms;

namespace QuickShot
{
    [DataContract]
    internal sealed class PinViewOptions
    {
        [DataMember] internal int MinPercent=5;
        [DataMember] internal int MaxPercent=800;
        [DataMember] internal bool FitOnDoubleClick;
        [DataMember] internal bool ShiftOpacity;

        internal static PinViewOptions Load(string folder)
        {
            try
            {
                if (!System.IO.File.Exists(System.IO.Path.Combine(folder,"settings.json"))) return new PinViewOptions();
                var view=UserSettings.Read(folder).PinView;
                if (view!=null && view.MinPercent>=5 && view.MinPercent<=100 &&
                    view.MaxPercent>=100 && view.MaxPercent<=800) return view;
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
            return new PinViewOptions();
        }

        internal bool Edit(string folder)
        {
            using (var form=new Form { Text="贴图操作",ClientSize=new Size(386,258),
                FormBorderStyle=FormBorderStyle.FixedDialog,AutoScaleMode=AutoScaleMode.Dpi,
                MaximizeBox=false,MinimizeBox=false,StartPosition=FormStartPosition.CenterScreen })
            {
                ReaderStyle.Window(form);
                var min=new NumericUpDown { Minimum=5,Maximum=100,Value=MinPercent,Left=156,Top=24,Width=80 };
                var max=new NumericUpDown { Minimum=100,Maximum=800,Value=MaxPercent,Left=260,Top=24,Width=84 };
                var click=new ComboBox { Left=156,Top=72,Width=188,DropDownStyle=ComboBoxStyle.DropDownList };
                click.Items.AddRange(new object[] { "恢复原尺寸","适应当前屏幕" });
                click.SelectedIndex=FitOnDoubleClick?1:0;
                var opacity=new ComboBox { Left=156,Top=120,Width=188,DropDownStyle=ComboBoxStyle.DropDownList };
                opacity.Items.AddRange(new object[] { "Ctrl + 滚轮","Shift + 滚轮" });
                opacity.SelectedIndex=ShiftOpacity?1:0;
                var save=new Button { Left=257,Top=191,Text="保存",DialogResult=DialogResult.OK };
                var cancel=new Button { Left=168,Top=191,Text="取消",DialogResult=DialogResult.Cancel };
                ReaderStyle.Action(save,true);
                ReaderStyle.Action(cancel,false);
                form.AcceptButton=save;
                form.CancelButton=cancel;
                form.Controls.AddRange(new Control[] { min,max,click,opacity,save,cancel,
                    new Label { Left=20,Top=27,AutoSize=true,Text="缩放范围 (%)" },
                    new Label { Left=238,Top=27,AutoSize=true,Text="至" },
                    new Label { Left=20,Top=75,AutoSize=true,Text="双击贴图" },
                    new Label { Left=20,Top=123,AutoSize=true,Text="调整不透明度" } });
                if (form.ShowDialog()!=DialogResult.OK) return false;
                var next=new PinViewOptions { MinPercent=(int)min.Value, MaxPercent=(int)max.Value,
                    FitOnDoubleClick=click.SelectedIndex==1,ShiftOpacity=opacity.SelectedIndex==1 };
                UserSettings.Update(folder,s=>s.PinView=next);
                MinPercent=next.MinPercent;
                MaxPercent=next.MaxPercent;
                ShiftOpacity=next.ShiftOpacity;
                FitOnDoubleClick=next.FitOnDoubleClick;
                return true;
            }
        }
    }

    internal sealed partial class PinWindow
    {
        internal PinViewOptions ViewOptions=new PinViewOptions();

        internal void FitPin(Rectangle work)
        {
            if (Locked || work.Width<1 || work.Height<1) return;
            double scale=Math.Min(work.Width/(double)Document.Image.Width,work.Height/(double)Document.Image.Height);
            ResizeAt(Math.Min(scale,ViewOptions.MaxPercent/100.0),Point.Empty,true);
            Location=new Point(work.Left+(work.Width-Width)/2,work.Top+(work.Height-Height)/2);
        }

        internal void AdjustWheel(int delta,Point point,Keys modifiers)
        {
            if ((modifiers & (ViewOptions.ShiftOpacity ? Keys.Shift : Keys.Control))!=0)
                Opacity=Math.Max(0.1,Math.Min(1,Opacity+delta/1200.0));
            else ResizeAt(Zoom*Math.Pow(1.12,delta/120.0),point);
        }

        void AttachViewMenu()
        {
            menu.Items.Add("适应当前屏幕",null,delegate { FitPin(Screen.FromRectangle(Bounds).WorkingArea); });
            var opacity=new ToolStripMenuItem("不透明度");
            foreach (int percent in new[]{100,90,75,50,25,10})
            {
                int value=percent;
                var option=new ToolStripMenuItem(value+"%",null,delegate { Opacity=value/100.0; });
                opacity.DropDownOpening+=delegate { option.Checked=(int)Math.Round(Opacity*100)==value; };
                opacity.DropDownItems.Add(option);
            }
            menu.Items.Add(opacity);
        }
    }
}

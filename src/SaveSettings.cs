using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace QuickShot
{
    [DataContract]
    internal sealed class SaveOptions
    {
        internal const string DefaultPattern="QuickShot_{date}_{time}";
        [DataMember] internal string Manual=DefaultPattern;
        [DataMember] internal string Quick=DefaultPattern;
        [DataMember] internal bool PrimaryQuick,ForgetDirectory,CloseOnSave,StopOnConflict,DarkBackground;
        [DataMember] internal int Format,Quality=90;

        internal static string Stem(string pattern,DateTime now)
        {
            string value=(pattern??"").Trim().Replace("{date}",now.ToString("yyyyMMdd",CultureInfo.InvariantCulture))
                .Replace("{time}",now.ToString("HHmmss",CultureInfo.InvariantCulture))
                .Replace("{ms}",now.ToString("fff",CultureInfo.InvariantCulture));
            if(value.Length==0 || value.Length>120 || value.EndsWith(".") || value.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
                value.Contains("{") || value.Contains("}") || Regex.IsMatch(value,@"^(CON|AUX|PRN|NUL|COM[1-9]|LPT[1-9])(\.|$)",RegexOptions.IgnoreCase))
                throw new ArgumentException("请检查文件名模板，不能包含路径、保留名称或未知变量。");
            return value;
        }

        internal static SaveOptions Read(string folder)
        {
            try
            {
                if(!File.Exists(Path.Combine(folder,"settings.json")))return new SaveOptions();
                var value=UserSettings.Read(folder).Save??new SaveOptions();
                if(value.Format<0 || value.Format>2)value.Format=0;
                if(value.Quality<1 || value.Quality>100)value.Quality=90;
                try { Stem(value.Manual,DateTime.Now); } catch(ArgumentException) { value.Manual=DefaultPattern; }
                try { Stem(value.Quick,DateTime.Now); } catch(ArgumentException) { value.Quick=DefaultPattern; }
                return value;
            }
            catch(IOException) { return new SaveOptions(); }
            catch(UnauthorizedAccessException) { return new SaveOptions(); }
        }
    }

    internal sealed class SaveSettings : Form
    {
        readonly ComboBox primary=Choice("保存为…","快速保存");
        readonly ComboBox format=Choice("PNG","JPEG","WebP（需 FFmpeg）");
        readonly NumericUpDown quality=new NumericUpDown { Minimum=1,Maximum=100,Width=90 };
        readonly CheckBox remember=new CheckBox { Text="记住上次手动保存目录",AutoSize=true };
        readonly CheckBox keep=new CheckBox { Text="手动保存后继续编辑",AutoSize=true };
        readonly CheckBox dark=new CheckBox { Text="JPEG 透明区域使用黑底",AutoSize=true };
        readonly CheckBox stop=new CheckBox { Text="快速保存遇到重名时停止，默认追加序号",AutoSize=true };
        readonly TextBox manual=new TextBox { Width=305 };
        readonly TextBox quick=new TextBox { Width=305 };
        readonly Label status=new Label { Dock=DockStyle.Fill,AutoSize=true,ForeColor=Color.Firebrick };

        static ComboBox Choice(params string[] labels)
        {
            var c=new ComboBox { Width=180,DropDownStyle=ComboBoxStyle.DropDownList };
            c.Items.AddRange(labels);
            return c;
        }

        internal SaveSettings(string folder)
        {
            Text="QuickShot · 保存设置";
            StartPosition=FormStartPosition.CenterParent;
            AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new Size(530,492);
            var panel=new TableLayoutPanel { Dock=DockStyle.Fill,Padding=new Padding(16),
                ColumnCount=2,AutoScroll=true,AutoSize=false };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,140));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            Controls.Add(panel);
            Action<string,Control> row=delegate(string title,Control control) {
                panel.Controls.Add(new Label { Text=title,AutoSize=true,Margin=new Padding(2,7,2,7) });
                panel.Controls.Add(control);
            };
            row("保存按钮",primary);
            row("默认图片格式",format);
            row("JPEG / WebP 质量",quality);
            row("",dark);
            row("手动保存名称",manual);
            row("",remember);
            row("",keep);
            row("快速保存名称",quick);
            row("",stop);
            row("可用变量",new Label { AutoSize=true,Text="{date} 日期   {time} 时间   {ms} 毫秒" });
            var buttons=new FlowLayoutPanel { AutoSize=true };
            var reset=new Button { Text="恢复默认",AutoSize=true };
            var apply=new Button { Text="应用",AutoSize=true };
            var cancel=new Button { Text="取消",DialogResult=DialogResult.Cancel };
            buttons.Controls.AddRange(new Control[]{reset,apply,cancel});
            row("",buttons);
            panel.Controls.Add(status);
            panel.SetColumnSpan(status,2);
            CancelButton=cancel;
            reset.Click+=delegate { LoadOptions(new SaveOptions()); };
            apply.Click+=delegate {
                try { ApplyTo(folder); DialogResult=DialogResult.OK; }
                catch(Exception ex) { status.Text=ex.Message; }
            };
            LoadOptions(SaveOptions.Read(folder));
        }

        internal void LoadOptions(SaveOptions value)
        {
            primary.SelectedIndex=value.PrimaryQuick?1:0;
            format.SelectedIndex=value.Format;
            quality.Value=value.Quality;
            dark.Checked=value.DarkBackground;
            manual.Text=value.Manual;
            quick.Text=value.Quick;
            keep.Checked=!value.CloseOnSave;
            remember.Checked=!value.ForgetDirectory;
            stop.Checked=value.StopOnConflict;
            status.Text="";
        }

        internal void ApplyTo(string folder)
        {
            SaveOptions.Stem(manual.Text,DateTime.Now);
            SaveOptions.Stem(quick.Text,DateTime.Now);
            var value=new SaveOptions { Manual=manual.Text.Trim(),Quick=quick.Text.Trim(),
                PrimaryQuick=primary.SelectedIndex==1,Format=format.SelectedIndex,Quality=(int)quality.Value,
                DarkBackground=dark.Checked,CloseOnSave=!keep.Checked,ForgetDirectory=!remember.Checked,
                StopOnConflict=stop.Checked };
            UserSettings.Update(folder,s=>s.Save=value);
        }
    }
}

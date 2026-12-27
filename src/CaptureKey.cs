using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed class CaptureKey : NativeWindow, IDisposable
    {
        [DllImport("user32.dll", SetLastError=true)]
        static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr hwnd, int id);

        readonly string file;
        readonly Action capture;
        int id;
        internal Keys Current { get; private set; }

        readonly string title;
        readonly Keys preset;
        internal CaptureKey(string folder, Action action, string name="capture", string title="截图", Keys preset=Keys.Control|Keys.D1)
        {
            this.title=title;
            this.preset=preset;
            file = Path.Combine(folder, name+"-key.v1");
            capture = action;
            CreateHandle(new CreateParams { Parent = new IntPtr(-3) });
        }

        internal string Load()
        {
            try
            {
                if (!File.Exists(file)) return null;
                int value;
                if (!int.TryParse(File.ReadAllText(file), out value)) return "快捷键配置无效";
                return Apply((Keys)value, false);
            }
            catch (IOException) { return "无法读取快捷键"; }
            catch (UnauthorizedAccessException) { return "无法读取快捷键"; }
        }

        internal string Apply(Keys keys, bool save)
        {
            Keys key = keys & Keys.KeyCode;
            int next = id == 1 ? 2 : 1;
            bool register = keys != Keys.None && keys != Current;
            if (register)
            {
                if ((keys & ~(Keys.Control | Keys.Alt | Keys.Shift | Keys.KeyCode)) != 0 ||
                    (keys & (Keys.Control | Keys.Alt | Keys.Shift)) == 0 ||
                    !((key >= Keys.A && key <= Keys.Z) || (key >= Keys.D0 && key <= Keys.D9) ||
                      (key >= Keys.F1 && key <= Keys.F11) || key == Keys.PrintScreen))
                    return "请用 Ctrl、Alt 或 Shift 搭配字母、数字、F1–F11 或 PrintScreen";
                uint mods = 0x4000;
                if ((keys & Keys.Control) != 0) mods |= 2;
                if ((keys & Keys.Alt) != 0) mods |= 1;
                if ((keys & Keys.Shift) != 0) mods |= 4;
                if (!RegisterHotKey(Handle, next, mods, (uint)key)) return "快捷键已被占用或系统不支持";
            }
            try
            {
                if (save)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    string temp = file + "." + Guid.NewGuid().ToString("N");
                    try
                    {
                        File.WriteAllText(temp, ((int)keys).ToString());
                        if (File.Exists(file)) File.Replace(temp, file, null);
                        else File.Move(temp, file);
                    }
                    finally { if (File.Exists(temp)) File.Delete(temp); }
                }
            }
            catch (Exception ex)
            {
                if (register) UnregisterHotKey(Handle, next);
                if (!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                return "无法保存快捷键，请检查目录权限";
            }
            if (keys != Current)
            {
                if (id != 0) UnregisterHotKey(Handle, id);
                id = register ? next : 0;
                Current = keys;
            }
            return null;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x312 && id != 0 && m.WParam.ToInt32() == id) capture();
            else base.WndProc(ref m);
        }

        internal Form Settings(params CaptureKey[] others)
        {
            var form=new Form { Text="QuickShot 设置 · 全局快捷键", StartPosition=FormStartPosition.CenterScreen,
                AutoScaleMode=AutoScaleMode.Dpi, FormBorderStyle=FormBorderStyle.FixedDialog, MaximizeBox=false,
                MinimizeBox=false, ClientSize=new System.Drawing.Size(610,90+others.Length*52) };
            var status=new Label { Left=16,Top=62+others.Length*52,Width=580,Height=24 };
            form.Controls.Add(status);
            AddRow(form,status,15);
            for (int i=0;i<others.Length;i++) others[i].AddRow(form,status,15+(i+1)*52);
            return form;
        }

        void AddRow(Form form,Label status,int y)
        {
            var field=new TextBox { Left=144,Top=y+3,Width=194,ReadOnly=true };
            var suggest=new Button { Left=346,Top=y,Width=96,Height=30,Text=preset==Keys.None?"无预设":"Ctrl+"+((int)(preset&Keys.KeyCode)-(int)Keys.D0),Enabled=preset!=Keys.None };
            var clear=new Button { Left=448,Top=y,Width=65,Height=30,Text="清空" };
            var save=new Button { Left=520,Top=y,Width=72,Height=30,Text="应用" };
            Keys pending=Current;
            Action<Keys> set=value=>{
                pending=value;
                field.Text=value==Keys.None ? "未设置" : new KeysConverter().ConvertToString(value);
                status.Text="";
                save.Enabled=pending!=Current;
            };
            field.KeyDown+=delegate(object sender,KeyEventArgs e) {
                if (e.KeyCode==Keys.Tab || e.KeyCode==Keys.Escape) return;
                e.SuppressKeyPress=true;
                if (e.KeyCode==Keys.Delete || e.KeyCode==Keys.Back) set(Keys.None);
                else if (e.KeyCode!=Keys.ControlKey && e.KeyCode!=Keys.Menu && e.KeyCode!=Keys.ShiftKey) set(e.KeyData);
            };
            suggest.Click+=delegate { set(preset); };
            clear.Click+=delegate { set(Keys.None); };
            save.Click+=delegate {
                string error=Apply(pending,true);
                status.ForeColor=error==null?System.Drawing.Color.DarkGreen:System.Drawing.Color.Firebrick;
                status.Text=title+" · "+(error??"已应用");
                save.Enabled=error!=null;
            };
            set(Current);
            form.Controls.AddRange(new Control[] { new Label { Left=16,Top=y+6,Width=124,Text=title }, field,suggest,clear,save });
        }

        public void Dispose()
        {
            if (id != 0) UnregisterHotKey(Handle, id);
            DestroyHandle();
        }
    }
}

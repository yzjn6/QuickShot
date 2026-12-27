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

        internal CaptureKey(string folder, Action action)
        {
            file = Path.Combine(folder, "capture-key.v1");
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

        internal Form Settings()
        {
            var form = new Form { Text = "QuickShot 设置", StartPosition = FormStartPosition.CenterScreen,
                FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
                ClientSize = new System.Drawing.Size(460, 154), AutoScaleMode = AutoScaleMode.Dpi };
            var input = new TextBox { Left = 132, Top = 18, Width = 300, ReadOnly = true };
            var error = new Label { Left = 20, Top = 56, Width = 424, Height = 40, ForeColor = System.Drawing.Color.Firebrick };
            Keys pending = Current;
            Action<Keys> set = value => {
                pending = value;
                input.Text = value == Keys.None ? "未设置（按下组合键）" : new KeysConverter().ConvertToString(value);
                error.Text = "";
            };
            set(Current);
            input.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.KeyCode == Keys.Tab || e.KeyCode == Keys.Escape) return;
                e.SuppressKeyPress = true;
                if (e.KeyCode != Keys.ControlKey && e.KeyCode != Keys.Menu && e.KeyCode != Keys.ShiftKey)
                    set(e.KeyData);
            };
            var preset = new Button { Left = 20, Top = 102, Width = 110, Height = 30, Text = "预设 Ctrl+1" };
            var clear = new Button { Left = 140, Top = 102, Width = 118, Height = 30, Text = "清空并恢复默认" };
            var save = new Button { Left = 352, Top = 102, Width = 80, Height = 30, Text = "保存" };
            preset.Click += delegate { set(Keys.Control | Keys.D1); };
            clear.Click += delegate { set(Keys.None); };
            save.Click += delegate { error.Text = Apply(pending, true); if (error.Text.Length == 0) form.Close(); };
            form.Controls.AddRange(new Control[] { input, new Label { Text = "截图（全局）", Left = 20, Top = 21 }, error, preset, clear, save });
            return form;
        }

        public void Dispose()
        {
            if (id != 0) UnregisterHotKey(Handle, id);
            DestroyHandle();
        }
    }
}

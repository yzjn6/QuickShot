using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
namespace QuickShot
{
    internal sealed partial class CaptureForm
    {
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);

        [STAThread]
        static int Main()
        {
            var area=new Rectangle(0,0,700,420);
            string folder=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"QuickShot.Text."+Guid.NewGuid().ToString("N"));
            using (var form=new CaptureForm(new Bitmap(700,420),area,false,folder))
            {
                form.Show();
                form.SelectRegion(new Rectangle(10,10,600,300));
                var old=new ShapeText { Text="原文字", Position=new Point(80,80), Color=Color.Blue };
                form._shapes.Add(old);
                form.BeginEditText(old);
                form._textBox.Text="未提交";
                form.Focus();
                if (form._textBox==null || form._past.Count!=0) return 1;
                form._textBox.Focus();
                SendMessage(form._textBox.Handle,0x10D,IntPtr.Zero,IntPtr.Zero);
                form.TextBoxKeyDown(form._textBox,new KeyEventArgs(Keys.Enter));
                form.TextBoxKeyDown(form._textBox,new KeyEventArgs(Keys.Escape));
                if (form._textBox==null || form._past.Count!=0) return 2;
                SendMessage(form._textBox.Handle,0x10E,IntPtr.Zero,IntPtr.Zero);
                form.TextBoxKeyDown(form._textBox,new KeyEventArgs(Keys.Escape));
                if (form._textBox!=null || form._shapes.Count!=1 || form._shapes[0]!=old || old.Text!="原文字" || form._past.Count!=0) return 3;
                form.StartTextInput(new Point(100,100));
                form._textBox.Text="取消";
                form.TextBoxKeyDown(form._textBox,new KeyEventArgs(Keys.Escape));
                if (form._shapes.Count!=1 || form._past.Count!=0) return 4;
                form.BeginEditText(old);
                form._textBox.Text="修改后";
                var shift=new KeyEventArgs(Keys.Shift|Keys.Enter);
                form.TextBoxKeyDown(form._textBox,shift);
                if (shift.Handled || form._textBox==null) return 5;
                var copy=new KeyEventArgs(Keys.Control|Keys.C);
                form.TextBoxKeyDown(form._textBox,copy);
                if (copy.Handled || !form.Visible) return 6;
                form.TextBoxKeyDown(form._textBox,new KeyEventArgs(Keys.Enter));
                if (form._textBox!=null || form._shapes[0].Id!=old.Id || form._past.Count!=1) return 7;
                form.Undo();
                if (((ShapeText)form._shapes[0]).Text!="原文字") return 8;
                form.Redo();
                if (((ShapeText)form._shapes[0]).Text!="修改后") return 9;
                form.Close();
            }
            Console.WriteLine("text edit cancel, focus, composition messages, shortcuts and undo ok");
            return 0;
        }
    }
}

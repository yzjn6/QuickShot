using System.Drawing;
using System.Windows.Forms;

namespace QuickShot
{
    internal static class ReaderStyle
    {
        internal static void Window(Form form)
        {
            form.Font=new Font("Microsoft YaHei UI",10f);
            form.BackColor=Theme.Bg;
            form.ForeColor=Theme.Icon;
        }

        internal static void Action(Button button,bool primary)
        {
            button.FlatStyle=FlatStyle.Flat;
            button.FlatAppearance.BorderSize=0;
            button.FlatAppearance.MouseOverBackColor=primary?Theme.PrimaryHover:Theme.SelectBg;
            button.BackColor=primary?Theme.Primary:Theme.HoverBg;
            button.ForeColor=primary?Color.White:Theme.Icon;
            button.AutoSize=true;
            button.AutoSizeMode=AutoSizeMode.GrowAndShrink;
            button.Padding=new Padding(9,3,9,3);
            button.Margin=new Padding(3,1,3,1);
            button.Cursor=Cursors.Hand;
        }
    }
}

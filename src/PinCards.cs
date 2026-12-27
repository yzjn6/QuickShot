using System;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace QuickShot
{
    internal static class PinCards
    {
        static Color Swatch(string text)
        {
            if (Regex.IsMatch(text,@"^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6})$"))
                return ColorTranslator.FromHtml(text);
            var m=Regex.Match(text,@"^rgb\(\s*([0-9]{1,3})\s*,\s*([0-9]{1,3})\s*,\s*([0-9]{1,3})\s*\)$",RegexOptions.IgnoreCase);
            if (!m.Success)return Color.Empty;
            int r=int.Parse(m.Groups[1].Value),g=int.Parse(m.Groups[2].Value),b=int.Parse(m.Groups[3].Value);
            return Math.Max(r,Math.Max(g,b))>255 ? Color.Empty : Color.FromArgb(r,g,b);
        }

        internal static Bitmap Render(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length>32000)
                throw new InvalidDataException("请提供 1 至 32000 个字符的文本。");
            Color color=Swatch(text.Trim());
            if (!color.IsEmpty)
            {
                var card=new Bitmap(280,152);
                using(var g=Graphics.FromImage(card))
                using(var font=new Font("Consolas",14))
                {
                    g.Clear(color);
                    g.FillRectangle(Brushes.White,0,90,280,62);
                    g.DrawString(string.Format("#{0:X2}{1:X2}{2:X2}\nrgb({0}, {1}, {2})",
                        color.R,color.G,color.B),font,Brushes.Black,12,96);
                }
                return card;
            }
            bool code=text.Contains("\t") || text.Contains("    ") || text.Contains("=>") ||
                text.Contains("();") || text.Contains(" {");
            string display=text.Replace("\t","    ");
            const TextFormatFlags flags=TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix |
                TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding;
            using (var font=new Font(code?"Consolas":"Microsoft YaHei UI",12))
            {
                Size size=TextRenderer.MeasureText(display,font,new Size(760,int.MaxValue),flags);
                if(size.Height>6000 || size.Width>4096 || (long)size.Height*size.Width>8000000)
                    throw new InvalidDataException("文字排版过大，请分段贴图。");
                var card=new Bitmap(Math.Max(120,size.Width+40),Math.Max(60,size.Height+36));
                using(var g=Graphics.FromImage(card))
                {
                    g.Clear(code?Color.FromArgb(31,38,50):Color.FromArgb(255,249,214));
                    TextRenderer.DrawText(g,display,font,new Rectangle(20,18,size.Width,size.Height),
                        code?Color.White:Color.FromArgb(39,42,50),flags);
                }
                return card;
            }
        }
    }
}

using System.Drawing;

namespace QuickShot
{
    internal static class Theme
    {
        static bool DarkMode(){
            try{return (int)Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1)==0;}
            catch{return false;}
        }
#if REVIEW_THEME
        static readonly bool Dark=System.Environment.GetEnvironmentVariable("QUICKSHOT_REVIEW_DARK")=="1";
#else
        static readonly bool Dark=DarkMode();
#endif
        internal static readonly Color Bg=Dark?Color.FromArgb(34,38,46):Color.FromArgb(249,250,252);
        internal static readonly Color Icon = Dark?Color.FromArgb(225,230,240):Color.FromArgb(0x29, 0x38, 0x50);
        internal static readonly Color DisabledIcon=Dark?Color.FromArgb(104,116,134):Color.FromArgb(163,174,190);
        internal static readonly Color HoverBg=Dark?Color.FromArgb(52,59,71):Color.FromArgb(234,238,244);
        internal static readonly Color Danger=Dark?Color.Salmon:Color.FromArgb(202,53,67);
        internal static readonly Color Primary=Color.FromArgb(37,99,222);
        internal static readonly Color PrimaryHover=Color.FromArgb(25,82,193);
        internal static readonly Color Blue = Dark?Color.FromArgb(135,190,255):Color.FromArgb(0x23, 0x69, 0xDE);
        internal static readonly Color SelectBg = Dark?Color.FromArgb(49,65,86):Color.FromArgb(0xE6, 0xF4, 0xFF);
        internal static readonly Color Splitter = Dark?Color.FromArgb(90,99,115):Color.FromArgb(0xCE, 0xD7, 0xE4);
        internal static readonly Color Hover = Color.FromArgb(0x00, 0xA0, 0xFF);
        internal static readonly Color Placeholder = Color.FromArgb(96, 0xF0, 0x0F, 0xF0);
        internal static readonly Color TextSelBg = Color.FromArgb(153, 0x99, 0xC9, 0xEF);
    }
}

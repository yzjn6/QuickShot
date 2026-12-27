using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace QuickShot
{
    internal static class IconFont
    {
        internal static readonly StringFormat Center=new StringFormat {
            Alignment=StringAlignment.Center, LineAlignment=StringAlignment.Center
        };
        internal static float Scale = 1f, ToolbarScale = 1f;

        internal static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = radius * 2f;
            p.AddArc(r.X, r.Y, d, d, 180f, 90f);
            p.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            p.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            p.CloseFigure();
            return p;
        }
    }
}

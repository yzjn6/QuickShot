using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace QuickShot
{
    internal sealed class ShapeMagnify : ShapeRect
    {
        internal int Factor=2;
        internal Point? Source;
        internal bool Connector=true, IncludeLayers=true;

        internal Rectangle SampleBox(Rectangle selection)
        {
            var dest=GetBounds();
            var center=Source ?? new Point(dest.Left+dest.Width/2,dest.Top+dest.Height/2);
            int width=Math.Min(selection.Width,Math.Max(1,dest.Width/Factor));
            int height=Math.Min(selection.Height,Math.Max(1,dest.Height/Factor));
            return new Rectangle(Math.Max(selection.Left,Math.Min(center.X-width/2,selection.Right-width)),
                Math.Max(selection.Top,Math.Min(center.Y-height/2,selection.Bottom-height)),width,height);
        }

        internal override bool HitTest(Point p) { return GetBounds().Contains(p); }

        internal override void Paint(Graphics g,PaintContext ctx)
        {
            Rectangle dest=GetBounds();
            if (dest.Width<2 || dest.Height<2) return;
            Rectangle source=SampleBox(ctx.Selection.IsEmpty ? ctx.Vs : ctx.Selection);
            var saved=g.Save();
            using (var border=new Pen(Color,Math.Max(1f,StrokeWidth*ctx.Scale)))
            using (var patch=new Bitmap(source.Width,source.Height))
            {
                using (var surface=Graphics.FromImage(patch))
                {
                    surface.TranslateTransform(-source.X,-source.Y);
                    if (ctx.Mask!=null) surface.SetClip(ctx.Mask,CombineMode.Intersect);
                    surface.DrawImage(ctx.Screen,source,ToImage(source,ctx.Vs),GraphicsUnit.Pixel);
                    if (IncludeLayers && ctx.Shapes!=null)
                    {
                        surface.SmoothingMode=SmoothingMode.AntiAlias;
                        foreach (var layer in ctx.Shapes)
                        {
                            if (layer.Id==Id) break;
                            if (layer is ShapeMagnify || layer is ShapeSpotlight) continue;
                            if (layer.GetBounds().IntersectsWith(source)) layer.Paint(surface,ctx);
                        }
                    }
                }
                if (!dest.Contains(source))
                {
                    if (Connector) g.DrawLine(border,source.Left+source.Width/2,source.Top+source.Height/2,
                        dest.Left+dest.Width/2,dest.Top+dest.Height/2);
                    g.DrawRectangle(border,source);
                }
                g.InterpolationMode=InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                g.DrawImage(patch,dest,new Rectangle(Point.Empty,patch.Size),GraphicsUnit.Pixel);
                g.DrawRectangle(border,dest);
            }
            g.Restore(saved);
        }
    }
}

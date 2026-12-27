using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class CaptureForm
    {
        enum SelectionMode { Rectangle, Polygon, Freehand, Windows }
        SelectionMode selectingMask;
        readonly List<Point> vertices=new List<Point>();
        readonly List<Rectangle> rectangles=new List<Rectangle>();
        GraphicsPath mask;
        bool tracing, completeOnRelease;

        bool MaskKey(Keys key)
        {
            if (_selected || _selecting || _textBox!=null || applyEdit!=null) return false;
            if (key==Keys.P || key==Keys.F || key==Keys.W)
            {
                ResetMask();
                selectingMask=key==Keys.P ? SelectionMode.Polygon : key==Keys.F ? SelectionMode.Freehand : SelectionMode.Windows;
                Invalidate();
                return true;
            }
            if (selectingMask==SelectionMode.Rectangle) return false;
            if (key==Keys.Enter) CompleteMask();
            else if (key==Keys.Escape) ResetMask();
            else if (key==Keys.Back) UndoVertex();
            else return false;
            Invalidate();
            return true;
        }

        void ResetMask()
        {
            if (mask!=null) { mask.Dispose(); mask=null; }
            vertices.Clear();
            rectangles.Clear();
            selectingMask=SelectionMode.Rectangle;
            tracing=completeOnRelease=false;
            Capture=false;
        }

        void UndoVertex()
        {
            if (tracing) { ResetMask(); return; }
            if (vertices.Count>0) vertices.RemoveAt(vertices.Count-1);
            else if (rectangles.Count>0) rectangles.RemoveAt(rectangles.Count-1);
            else ResetMask();
        }

        void MaskDown(MouseEventArgs e)
        {
            var point=new Point(e.X+_vs.Left,e.Y+_vs.Top);
            if (e.Button==MouseButtons.Right) UndoVertex();
            else if (e.Button==MouseButtons.Left)
            {
                if (selectingMask==SelectionMode.Windows)
                {
                    var rect=WindowAt(point);
                    if (!rect.IsEmpty && !rectangles.Remove(rect)) rectangles.Add(rect);
                }
                else if (selectingMask==SelectionMode.Freehand)
                {
                    vertices.Clear();
                    tracing=Capture=true;
                    vertices.Add(point);
                }
                else if (e.Clicks>1 || (vertices.Count>=3 && Rectangle.Inflate(new Rectangle(vertices[0],Size.Empty),6,6).Contains(point)))
                    completeOnRelease=true;
                else vertices.Add(point);
            }
            Invalidate();
        }

        GraphicsPath Outline()
        {
            var path=new GraphicsPath(FillMode.Winding);
            foreach (var rect in rectangles) path.AddRectangle(rect);
            if (vertices.Count>=3) path.AddPolygon(vertices.ToArray());
            return path;
        }

        void CompleteMask()
        {
            var path=Outline();
            if (path.PointCount==0) { path.Dispose(); return; }
            var area=Rectangle.Intersect(_vs,Rectangle.Ceiling(path.GetBounds()));
            if (area.Width<4 || area.Height<4) { path.Dispose(); return; }
            ResetMask();
            mask=path;
            SelectRegion(area);
        }

        void DrawMaskSelection(Graphics g)
        {
            var state=g.Save();
            g.TranslateTransform(-_vs.X,-_vs.Y);
            using (var path=Outline())
            using (var dim=new SolidBrush(Color.FromArgb(125,10,18,34)))
            using (var stroke=new Pen(Theme.Blue,2))
            {
                var clipped=g.Save();
                if (path.PointCount>0) g.SetClip(path,CombineMode.Exclude);
                g.FillRectangle(dim,_vs);
                g.Restore(clipped);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                if (path.PointCount>0) g.DrawPath(stroke,path);
                if (selectingMask==SelectionMode.Windows) g.DrawRectangle(stroke,WindowAt(_curPt));
                if (vertices.Count>1) g.DrawLines(stroke,vertices.ToArray());
                if (vertices.Count>0 && selectingMask==SelectionMode.Polygon)
                {
                    g.DrawLine(stroke,vertices[vertices.Count-1],_curPt);
                    foreach (var p in vertices) g.FillEllipse(Brushes.White,p.X-3,p.Y-3,6,6);
                }
            }
            g.Restore(state);
            string hint=selectingMask==SelectionMode.Windows ? "单击增减窗口 · Enter 完成" :
                selectingMask==SelectionMode.Freehand ? "按住左键勾勒轮廓 · 松开完成" : "单击添加顶点 · 右键撤回 · 双击完成";
            var size=TextRenderer.MeasureText(hint,Font);
            var at=ToLocal(_curPt);
            var box=ClampToolbar(new Rectangle(Point.Empty,ClientSize),new Rectangle(at.X+15,at.Y+18,size.Width+16,size.Height+12));
            g.FillRectangle(Brushes.Black,box);
            TextRenderer.DrawText(g,hint,Font,box,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        }

        Bitmap ApplyMask(Bitmap source)
        {
            if (mask==null) return source;
            using (source)
            using (var path=(GraphicsPath)mask.Clone())
            using (var transform=new Matrix())
            using (var texture=new TextureBrush(source,WrapMode.Clamp))
            {
                transform.Translate(-_sel.X,-_sel.Y);
                path.Transform(transform);
                var result=new Bitmap(source.Width,source.Height,PixelFormat.Format32bppArgb);
                using (var g=Graphics.FromImage(result))
                {
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.FillPath(texture,path);
                }
                return result;
            }
        }
    }
}

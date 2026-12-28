using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed class ShapeSpotlight : ShapeRect
    {
        internal override bool HitTest(Point point) { return GetBounds().Contains(point); }
        internal override void Paint(Graphics g,PaintContext ctx)
        {
            // Spotlight cutouts form a union in the shared layer renderer.
            if (StrokeWidth<=0) return;
            using (var pen=new Pen(Color,Math.Max(1f,StrokeWidth*ctx.Scale)))
                g.DrawRectangle(pen,GetBounds());
        }
    }

    internal class ShapeRect : ShapeBase
    {
        internal Point Start, End;
        internal int StrokeWidth = 3;
        internal bool Filled;

        Rectangle R { get { return NormRect(Start, End); } }

        internal override void Paint(Graphics g, PaintContext ctx)
        {
            Rectangle r = R;
            if (r.Width <= 0 || r.Height <= 0) return;
            if (Filled)
            {
                using (SolidBrush b = new SolidBrush(Color)) g.FillRectangle(b, r);
            }
            else
            {
                using (Pen p = new Pen(Color, Math.Max(1f, StrokeWidth * ctx.Scale))) g.DrawRectangle(p, r);
            }
        }

        internal override Rectangle GetBounds() { return R; }

        internal override bool HitTest(Point p)
        {
            Rectangle r = R;
            int half = (int)(StrokeWidth / 2f + IconFont.Scale);
            return RectRingHit(r, p, half);
        }

        internal override bool IsEmpty() { return R.Width < 3 && R.Height < 3; }

        Point _start0, _end0;

        internal override void BeginTransform() { _start0 = Start; _end0 = End; }

        internal override void Transform(Frame from, Frame to, PaintContext ctx)
        {
            Start = ShapeDragger.Map(_start0, from, to);
            End = ShapeDragger.Map(_end0, from, to);
        }
    }

    internal sealed class ShapeEllipse : ShapeBase
    {
        internal Point Start, End;
        internal int StrokeWidth = 3;
        internal bool Filled;

        Rectangle R { get { return NormRect(Start, End); } }

        internal override void Paint(Graphics g, PaintContext ctx)
        {
            Rectangle r = R;
            if (r.Width <= 0 || r.Height <= 0) return;
            if (Filled)
            {
                using (SolidBrush b = new SolidBrush(Color)) g.FillEllipse(b, r);
            }
            else
            {
                using (Pen p = new Pen(Color, Math.Max(1f, StrokeWidth * ctx.Scale))) g.DrawEllipse(p, r);
            }
        }

        internal override Rectangle GetBounds() { return R; }

        internal override bool HitTest(Point p)
        {
            Rectangle r = R;
            if (r.Width <= 0 || r.Height <= 0) return false;
            float cx = (r.Left + r.Right) / 2f, cy = (r.Top + r.Bottom) / 2f;
            float rx = (r.Right - r.Left) / 2f, ry = (r.Bottom - r.Top) / 2f;
            float half = StrokeWidth / 2f + IconFont.Scale;
            float dx = p.X - cx, dy = p.Y - cy;
            float outerRx = rx + half, outerRy = ry + half;
            float innerRx = rx - half, innerRy = ry - half;
            bool insideOuter = (dx / outerRx) * (dx / outerRx) + (dy / outerRy) * (dy / outerRy) <= 1f;
            bool insideInner = innerRx > 0 && innerRy > 0 &&
                (dx / innerRx) * (dx / innerRx) + (dy / innerRy) * (dy / innerRy) <= 1f;
            return insideOuter && !insideInner;
        }

        internal override bool IsEmpty() { return R.Width < 3 && R.Height < 3; }

        Point _start0, _end0;

        internal override void BeginTransform() { _start0 = Start; _end0 = End; }

        internal override void Transform(Frame from, Frame to, PaintContext ctx)
        {
            Start = ShapeDragger.Map(_start0, from, to);
            End = ShapeDragger.Map(_end0, from, to);
        }
    }

    internal enum ArrowMode { Single, Double, Line, Dimension, Curve }

    internal sealed class ShapeArrow : ShapeBase
    {
        internal Point Start, End;
        internal int ArrowSize = 18;
        internal ArrowMode Mode;
        internal Point? BendOffset;
        internal string Caption="";
        internal bool HasLabel { get { return Mode==ArrowMode.Dimension || !string.IsNullOrEmpty(Caption); } }
        string Label
        {
            get
            {
                if(Mode!=ArrowMode.Dimension)return Caption;
                return string.IsNullOrEmpty(Caption)?Measurement:Caption+" · "+Measurement;
            }
        }

        internal RectangleF LabelBox(float scale,Rectangle area)
        {
            if(!HasLabel)return RectangleF.Empty;
            Size size;
            using(var font=new Font("Microsoft YaHei UI",14*scale,FontStyle.Bold,GraphicsUnit.Pixel))
                size=TextRenderer.MeasureText(Label,font,Size.Empty,TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine);
            float width=size.Width+8*scale,height=size.Height+4*scale;
            var center=Mode==ArrowMode.Curve ? Bend : Middle;
            float x=center.X-width/2,y=center.Y-height/2;
            if(Mode!=ArrowMode.Dimension)y-=height/2+Math.Max(8*scale,ArrowSize*scale/4f);
            else if(Math.Abs(Start.X-End.X)<width+16*scale)x=Math.Max(Start.X,End.X)+8*scale;
            if(!area.IsEmpty)
            {
                x=Math.Max(area.Left,Math.Min(x,area.Right-width));
                y=Math.Max(area.Top,Math.Min(y,area.Bottom-height));
            }
            return new RectangleF(x,y,width,height);
        }

        Point Middle { get { return new Point((Start.X+End.X)/2,(Start.Y+End.Y)/2); } }
        internal Point Bend
        {
            get
            {
                var middle=Middle;
                if(BendOffset.HasValue)return middle+new Size(BendOffset.Value);
                double factor=Math.Min(.22,90/Math.Max(1,Dist(Start,End)));
                return new Point(middle.X+(int)Math.Round((End.Y-Start.Y)*factor),
                    middle.Y-(int)Math.Round((End.X-Start.X)*factor));
            }
            set { BendOffset=new Point(value.X-Middle.X,value.Y-Middle.Y); }
        }

        PointF[] CurvePoints()
        {
            var points=new PointF[49];
            var mid=Bend;
            float cx=2*mid.X-(Start.X+End.X)*.5f,cy=2*mid.Y-(Start.Y+End.Y)*.5f;
            for(int i=0;i<points.Length;i++)
            {
                float t=i/48f,u=1-t;
                points[i]=new PointF(u*u*Start.X+2*u*t*cx+t*t*End.X,u*u*Start.Y+2*u*t*cy+t*t*End.Y);
            }
            return points;
        }

        GraphicsPath CurvePath(float scale)
        {
            var path=new GraphicsPath(FillMode.Winding);
            double length=Dist(Start,End);
            if(length<1)return path;
            var points=CurvePoints();
            float head=(float)Math.Min(ArrowSize*scale,length*.45);
            int near=points.Length-2;
            while(near>0 && Dist(Point.Round(points[near]),End)<head)near--;
            float dx=End.X-points[near].X,dy=End.Y-points[near].Y;
            double distance=Math.Max(.01,Math.Sqrt(dx*dx+dy*dy));
            float ux=(float)(dx/distance),uy=(float)(dy/distance);
            float x=End.X-head*ux,y=End.Y-head*uy;
            var shaft=new PointF[near+2];
            Array.Copy(points,shaft,near+1);
            shaft[near+1]=new PointF(x,y);
            path.AddLines(shaft);
            using(var stroke=new Pen(Color,Math.Max(1,head/3)))
            {
                stroke.LineJoin=LineJoin.Round;
                path.Widen(stroke);
            }
            path.AddPolygon(new[]{new PointF(x-uy*head/2,y+ux*head/2),new PointF(x+uy*head/2,y-ux*head/2),(PointF)End});
            return path;
        }

        internal string Measurement
        {
            get { return Math.Round(Dist(Start,End),1).ToString("0.#")+" px"; }
        }
        internal bool Filled = true;

        internal int Endpoint(Point point,float scale)
        {
            double first=Dist(Start,point),last=Dist(End,point);
            double radius=Math.Min(Dist(Start,End)*.36,7*scale);
            if(Mode==ArrowMode.Curve && Dist(Bend,point)<=7*scale && Dist(Bend,point)<Math.Min(first,last))return 104;
            if(Math.Min(first,last)>radius)return ShapeDragger.None;
            return first<last?100:101;
        }

        internal bool NearShaft(Point point,float scale)
        {
            if(Mode!=ArrowMode.Curve)return DistToSegment(point,Start,End)<=Math.Max(3,4*scale);
            var points=CurvePoints();
            for(int i=1;i<points.Length;i++)
                if(DistToSegment(point,Point.Round(points[i-1]),Point.Round(points[i]))<=Math.Max(3,4*scale))return true;
            return false;
        }

        internal void PaintEndpoints(Graphics g,float scale)
        {
            float radius=(float)Math.Min(4*scale,Math.Max(2,Dist(Start,End)*.22));
            using(var outline=new Pen(Theme.Blue,Math.Max(1,scale)))
                foreach(var point in Mode==ArrowMode.Curve?new[]{Start,End,Bend}:new[]{Start,End})
                {
                    g.FillEllipse(Brushes.White,point.X-radius,point.Y-radius,2*radius,2*radius);
                    g.DrawEllipse(outline,point.X-radius,point.Y-radius,2*radius,2*radius);
                }
        }

        GraphicsPath BuildPath(float scale)
        {
            if(Mode==ArrowMode.Curve)return CurvePath(scale);
            float size = ArrowSize * scale;
            float sx = Start.X, sy = Start.Y, ex = End.X, ey = End.Y;
            double dx = ex - sx, dy = ey - sy;
            double len = Math.Sqrt(dx * dx + dy * dy);
            GraphicsPath path = new GraphicsPath(FillMode.Winding);
            if (len < 1f) return path;

            // Work in shaft coordinates. Only shrink the head on very short arrows.
            float length=(float)len;
            float head=Math.Min(size,length*(Mode==ArrowMode.Double?.39f:.62f));
            float neck=length-head;
            float half=Math.Max(.5f,head/6f);
            if(Mode==ArrowMode.Line || Mode==ArrowMode.Dimension)
            {
                half=Math.Max(.5f,size/6f);
                path.AddRectangle(new RectangleF(0,-half,length,2*half));
                if(Mode==ArrowMode.Dimension)
                {
                    float tick=Math.Max(4*scale,size*.55f);
                    path.AddRectangle(new RectangleF(-half,-tick,2*half,2*tick));
                    path.AddRectangle(new RectangleF(length-half,-tick,2*half,2*tick));
                }
            }
            else if(Mode==ArrowMode.Double)
            {
                path.AddPolygon(new[]{
                    new PointF(0,0),new PointF(head,-head/2),new PointF(head,-half),
                    new PointF(neck,-half),new PointF(neck,-head/2),new PointF(length,0),
                    new PointF(neck,head/2),new PointF(neck,half),new PointF(head,half),new PointF(head,head/2)
                });
            }
            else if(Filled){
                path.AddPolygon(new[]{
                    new PointF(0,-half),new PointF(neck,-half),new PointF(neck,-head/2),
                    new PointF(length,0),new PointF(neck,head/2),new PointF(neck,half),new PointF(0,half)
                });
            }else{
                float wing=head*.58f;
                path.AddLine(0,0,length,0);
                path.StartFigure();
                path.AddLines(new[]{new PointF(length-wing,-wing),new PointF(length,0),new PointF(length-wing,wing)});
                using(var stroke=new Pen(Color,Math.Max(1f,head*.2f))){
                    stroke.StartCap=stroke.EndCap=LineCap.Round;
                    stroke.LineJoin=LineJoin.Round;
                    path.Widen(stroke);
                }
            }
            float ux=(float)(dx/len),uy=(float)(dy/len);
            using(var transform=new Matrix(ux,uy,-uy,ux,sx,sy))path.Transform(transform);
            return path;
        }

        internal override void Paint(Graphics g, PaintContext ctx)
        {
            using (GraphicsPath path = BuildPath(ctx.Scale))
            {
                if (path.PointCount == 0) return;
                using (SolidBrush b = new SolidBrush(Color)) g.FillPath(b, path);
                if(HasLabel)
                {
                    var box=LabelBox(ctx.Scale,ctx.Selection);
                    g.FillRectangle(Brushes.White,box);
                    using(var font=new Font("Microsoft YaHei UI",14*ctx.Scale,FontStyle.Bold,GraphicsUnit.Pixel))
                        g.DrawString(Label,font,Brushes.Black,box,IconFont.Center);
                }
            }
        }

        internal override Rectangle GetBounds()
        {
            Rectangle r = NormRect(Start, End);
            if(Mode==ArrowMode.Curve)
                foreach(var point in CurvePoints())r=Rectangle.Union(r,new Rectangle(Point.Round(point),new Size(1,1)));
            r.Inflate(ArrowSize, ArrowSize);
            if(HasLabel)r=Rectangle.Union(r,Rectangle.Ceiling(LabelBox(IconFont.Scale,Rectangle.Empty)));
            return r;
        }

        internal override bool HitTest(Point p)
        {
            using (GraphicsPath path = BuildPath(IconFont.Scale)) return path.IsVisible(p);
        }

        internal override bool IsEmpty() { return Dist(Start, End) < 2; }

        internal override Rectangle GetFrame()
        {
            Rectangle r = NormRect(Start, End);
            return r.Width < 1 || r.Height < 1 ? Rectangle.Inflate(r, 1, 1) : r;
        }

        Point _start0, _end0;

        internal override void BeginTransform() { _start0 = Start; _end0 = End; }

        internal override void Transform(Frame from, Frame to, PaintContext ctx)
        {
            Start = ShapeDragger.Map(_start0, from, to);
            End = ShapeDragger.Map(_end0, from, to);
        }
    }

    internal sealed class ShapeNumber : ShapeBase
    {
        internal Point Center;
        internal float Radius = 16;
        internal int Value = 1;
        internal bool Filled = true;

        internal Point? Target;
        internal bool HasLeader(float scale)
        {
            return Target.HasValue && Dist(Center,Target.Value)>Radius*scale+5*scale;
        }

        internal override void Paint(Graphics g, PaintContext ctx)
        {
            float r=Radius*ctx.Scale;
            if(HasLeader(ctx.Scale)){
                Point end=Target.Value;
                double d=Dist(Center,end);
                float ux=(float)((end.X-Center.X)/d),uy=(float)((end.Y-Center.Y)/d);
                float wing=Math.Min(r*.38f,(float)(d-r)*.53f);
                using(var pen=new Pen(Color,Math.Max(1.5f*ctx.Scale,r*.15f))){
                    pen.StartCap=pen.EndCap=LineCap.Round;
                    pen.LineJoin=LineJoin.Round;
                    g.DrawLine(pen,Center.X+r*ux,Center.Y+r*uy,end.X,end.Y);
                    g.DrawLines(pen,new[]{
                        new PointF(end.X-wing*(ux-uy*.65f),end.Y-wing*(uy+ux*.65f)),
                        (PointF)end,
                        new PointF(end.X-wing*(ux+uy*.65f),end.Y-wing*(uy-ux*.65f))});
                }
            }
            RectangleF box=new RectangleF(Center.X-r,Center.Y-r,2*r,2*r);
            using(var b=new SolidBrush(Filled?Color:Color.White))g.FillEllipse(b,box);
            if(!Filled)using(var pen=new Pen(Color,Math.Max(1f,ctx.Scale)))g.DrawEllipse(pen,box);
            string label=Value.ToString();
            using(var font=new Font("Microsoft YaHei",r*Math.Min(1.08f,2.45f/label.Length),FontStyle.Bold,GraphicsUnit.Pixel))
            using(var ink=new SolidBrush(Filled?(Color.GetBrightness()>.8f?Color.Black:Color.White):Color))
                g.DrawString(label,font,ink,box,IconFont.Center);
        }

        internal override Rectangle GetFrame()
        {
            int r=(int)Math.Ceiling(Radius*IconFont.Scale);
            return new Rectangle(Center.X-r,Center.Y-r,r*2,r*2);
        }

        internal override Rectangle GetBounds()
        {
            var frame=GetFrame();
            if(!HasLeader(IconFont.Scale))return frame;
            int pad=frame.Width/4+2;
            var tip=Target.Value;
            return Rectangle.Union(frame,new Rectangle(tip.X-pad,tip.Y-pad,2*pad,2*pad));
        }

        internal override bool HitTest(Point p)
        {
            return Dist(Center,p)<=Radius*IconFont.Scale ||
                (HasLeader(IconFont.Scale) && DistToSegment(p,Center,Target.Value)<=Math.Max(5,Radius*.1)*IconFont.Scale);
        }

        Point _center0;
        float _radius0;

        internal override void BeginTransform() { _center0 = Center; _radius0 = Radius; }

        internal override void Transform(Frame from, Frame to, PaintContext ctx)
        {
            Center = ShapeDragger.Map(_center0, from, to);
            Radius = Math.Max(6f, _radius0 * ShapeDragger.ScaleFactor(from, to));
        }
    }

    internal sealed class ShapeText : ShapeBase
    {
        internal Point Position;
        internal string Text = "";
        internal float FontSize = 26;
        internal bool Bold;
        internal bool Italic;
        internal Size SizeCache;

        Font MakeFont(float scale)
        {
            FontStyle style = FontStyle.Regular;
            if (Bold) style |= FontStyle.Bold;
            if (Italic) style |= FontStyle.Italic;
            return new Font("Microsoft YaHei", Math.Max(1f, FontSize * scale), style, GraphicsUnit.Pixel);
        }

        internal override void Paint(Graphics g, PaintContext ctx)
        {
            if (string.IsNullOrEmpty(Text)) return;
            using (Font f = MakeFont(ctx.Scale))
            using (SolidBrush b = new SolidBrush(Color))
            {
                g.DrawString(Text, f, b, Position);
            }
        }

        internal override void Commit(PaintContext ctx)
        {
            using (Bitmap tmp = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(tmp))
            using (Font f = MakeFont(ctx.Scale))
            {
                Size sz = TextRenderer.MeasureText(g, Text, f);
                SizeCache = new Size(sz.Width, sz.Height);
            }
        }

        internal override Rectangle GetBounds()
        {
            Size s = SizeCache.IsEmpty ? new Size((int)(FontSize * 2), (int)(FontSize * 2)) : SizeCache;
            int pad = (int)Math.Round(10f * IconFont.Scale);
            return new Rectangle(Position.X - pad, Position.Y - pad, s.Width + pad * 2, s.Height + pad * 2);
        }

        internal override bool HitTest(Point p)
        {
            return GetBounds().Contains(p);
        }

        internal override bool IsEmpty() { return string.IsNullOrEmpty(Text); }

        internal override Rectangle GetFrame()
        {
            Size s = SizeCache.IsEmpty ? new Size((int)(FontSize * 2), (int)(FontSize * 2)) : SizeCache;
            return new Rectangle(Position, s);
        }

        float _fontSize0;

        internal override void BeginTransform() { _fontSize0 = FontSize; }

        internal override void Transform(Frame from, Frame to, PaintContext ctx)
        {
            float sx = from.Width == 0 ? 1f : Math.Abs((float)to.Width / from.Width);
            float sy = from.Height == 0 ? 1f : Math.Abs((float)to.Height / from.Height);
            float scale;
            if (to.Width == from.Width) scale = sy;
            else if (to.Height == from.Height) scale = sx;
            else scale = Math.Min(sx, sy);
            FontSize = Math.Max(1f, _fontSize0 * scale);

            Commit(ctx);

            Position = new Point(
                to.Width >= 0 ? to.Left : to.Right,
                to.Height >= 0 ? to.Top : to.Bottom);
        }
    }

    internal sealed class ShapeHighlight : ShapeBrushBase
    {
        internal override void Paint(Graphics g, PaintContext ctx)
        {
            if (Points.Count==0) return;
            float width=Math.Max(1f,BrushWidth*ctx.Scale);
            using (var pen=new Pen(Color.FromArgb(98,Color),width))
            using (var path=MakePath())
            {
                pen.StartCap=pen.EndCap=LineCap.Square;
                pen.LineJoin=LineJoin.Round;
                if (Points.Count==1) { using (var brush=pen.Brush) g.FillRectangle(brush,Points[0].X-width/2,Points[0].Y-width/2,width,width); }
                else g.DrawPath(pen,path);
            }
        }
    }

    internal sealed class ShapeLine : ShapeBrushBase
    {
        internal bool SemiTransparent;

        internal override void Paint(Graphics g, PaintContext ctx)
        {
            if (Points.Count == 0) return;
            Color c = SemiTransparent ? Color.FromArgb(128, Color) : Color;
            using (Pen p = new Pen(c, Math.Max(1f, BrushWidth * ctx.Scale)))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                using (GraphicsPath path = MakePath()) g.DrawPath(p, path);
            }
        }
    }

    internal sealed class ShapeMosaic : ShapeBrushBase
    {
        internal bool RectMode = true;
        internal Point RectStart, RectEnd;
        internal override ShapeBase Snapshot()
        {
            var copy=(ShapeMosaic)base.Snapshot();
            copy._mosaic=null;
            return copy;
        }
        Bitmap _mosaic;
        Point _mosaicOrigin;

        internal override void Paint(Graphics g, PaintContext ctx)
        {
            if (_mosaic == null)
            {
                float w = Math.Max(1f, BrushWidth * ctx.Scale);
                if (RectMode)
                {
                    Rectangle r = NormRect(RectStart, RectEnd);
                    using (SolidBrush b = new SolidBrush(Theme.Placeholder)) g.FillRectangle(b, r);
                }
                else
                {
                    using (Pen p = new Pen(Theme.Placeholder, w))
                    {
                        p.StartCap = LineCap.Round;
                        p.EndCap = LineCap.Round;
                        p.LineJoin = LineJoin.Round;
                        using (GraphicsPath path = MakePath()) g.DrawPath(p, path);
                    }
                }
                return;
            }
            if (RectMode)
            {
                Rectangle r = NormRect(RectStart, RectEnd);
                Rectangle src = new Rectangle(r.X - _mosaicOrigin.X, r.Y - _mosaicOrigin.Y, r.Width, r.Height);
                if (src.Width <= 0 || src.Height <= 0) return;
                g.DrawImage(_mosaic, r, src, GraphicsUnit.Pixel);
            }
            else
            {
                FillStrokeWithBitmap(g, ctx, _mosaic, _mosaicOrigin);
            }
        }

        internal override void Commit(PaintContext ctx)
        {
            Rectangle b = RectMode ? NormRect(RectStart, RectEnd) : GetBounds();
            if (b.Width <= 0 || b.Height <= 0) return;
            int block = MosaicUtil.BlockSize(BrushWidth);
            int pad=block+(int)Math.Ceiling(BrushWidth*Math.Max(0,ctx.Scale-1)/2);
            b.Inflate(pad,pad);
            Bitmap made = MosaicUtil.Make(ctx, b, block);
            ReleaseMosaic();
            _mosaicOrigin = Rectangle.Intersect(ctx.Vs,b).Location;
            _mosaic = made;
        }

        void ReleaseMosaic()
        {
            if (_mosaic!=null) _mosaic.Dispose();
            _mosaic=null;
        }

        internal override void DisposeResources() { ReleaseMosaic(); }

        internal override Rectangle GetBounds()
        {
            return RectMode ? NormRect(RectStart, RectEnd) : base.GetBounds();
        }

        internal override Rectangle GetFrame()
        {
            return RectMode ? NormRect(RectStart, RectEnd) : base.GetFrame();
        }

        Point _rs0, _re0;


        internal override void BeginTransform()
        {
            base.BeginTransform();
            _rs0 = RectStart;
            _re0 = RectEnd;

        }

        internal override void Transform(Frame from, Frame to, PaintContext ctx)
        {

            if (RectMode)
            {
                RectStart = ShapeDragger.Map(_rs0, from, to);
                RectEnd = ShapeDragger.Map(_re0, from, to);
            }
            else
            {
                base.Transform(from, to, ctx);
            }
            Commit(ctx);
        }

        internal override bool HitTest(Point p)
        {
            if (!RectMode) return base.HitTest(p);
            return GetBounds().Contains(p);
        }

        internal override bool IsEmpty()
        {
            if (RectMode)
            {
                Rectangle r = NormRect(RectStart, RectEnd);
                return r.Width < 3 && r.Height < 3;
            }
            return base.IsEmpty();
        }
    }

    internal sealed class ShapeEraser : ShapeBrushBase
    {
        internal bool RectMode = true;
        internal Point RectStart, RectEnd;
        internal override void Paint(Graphics g, PaintContext ctx)
        {
            if (RectMode)
            {
                Rectangle r = NormRect(RectStart, RectEnd);
                if (r.Width <= 0 || r.Height <= 0) return;
                g.DrawImage(ctx.Screen, r, ToImage(r, ctx.Vs), GraphicsUnit.Pixel);
            }
            else
            {
                FillStrokeWithBitmap(g, ctx, ctx.Screen, ctx.Vs.Location);
            }
        }

        internal override Rectangle GetBounds()
        {
            return RectMode ? NormRect(RectStart, RectEnd) : base.GetBounds();
        }

        internal override Rectangle GetFrame()
        {
            return RectMode ? NormRect(RectStart, RectEnd) : base.GetFrame();
        }

        internal override bool HitTest(Point p)
        {
            if (!RectMode) return base.HitTest(p);
            int half = (int)(BrushWidth / 2f + IconFont.Scale);
            return RectRingHit(GetBounds(), p, half);
        }

        internal override bool IsEmpty()
        {
            if (RectMode)
            {
                Rectangle r = NormRect(RectStart, RectEnd);
                return r.Width <= 0 || r.Height <= 0;
            }
            return base.IsEmpty();
        }

        Point _rs0, _re0;

        internal override void BeginTransform()
        {
            base.BeginTransform();
            _rs0 = RectStart;
            _re0 = RectEnd;
        }

        internal override void Transform(Frame from, Frame to, PaintContext ctx)
        {
            if (RectMode)
            {
                RectStart = ShapeDragger.Map(_rs0, from, to);
                RectEnd = ShapeDragger.Map(_re0, from, to);
            }
            else
            {
                base.Transform(from, to, ctx);
            }
        }
    }
}

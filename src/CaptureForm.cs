using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed class ToolbarPanel : Panel
    {
        internal ToolbarPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
        }
    }

    internal sealed partial class CaptureForm : Form
    {
        readonly Bitmap _screen;
        readonly Rectangle _vs;
        readonly List<ShapeBase> _shapes = new List<ShapeBase>();
        readonly PaintContext _ctx;

        bool _selecting;
        int _cropGrip;
        Rectangle _cropStart;
        Point _cropPointer;
        bool CanAdjust { get { return _selected && _textBox == null &&
            _drawing == null && (!_toolActive || IsDragMode); } }
        bool _selected;
        readonly List<WindowTargets.Target> _windows;
        WindowTargets.Target activeTarget;
        Rectangle chosenLevel;
        bool CycleLevel(int step)
        {
            if (_selected || _selecting || GestureBusy || selectingMask!=SelectionMode.Rectangle ||
                activeTarget==null || !activeTarget.Area.Contains(_curPt) || (ModifierKeys&Keys.Alt)!=0) return false;
            levelPicked=true;
            var levels=probeTarget==activeTarget && probePoint==_curPt && elementLevels.Count>0
                ? elementLevels : activeTarget.Levels(_curPt);
            int index=Math.Max(0,levels.IndexOf(_candidate));
            chosenLevel=_candidate=levels[(index+step+levels.Count)%levels.Count];
            Invalidate();
            return true;
        }
        Rectangle _candidate;
        Rectangle WindowAt(Point p)
        {
            if((ModifierKeys&Keys.Alt)==0)
                foreach(var target in _windows)
                    if(target.Area.Contains(p))
                    {
                        if(target!=activeTarget || !chosenLevel.Contains(p) || selectingMask!=SelectionMode.Rectangle)
                        {
                            chosenLevel=target.Area;
                            levelPicked=false;
                        }
                        activeTarget=target;
                        return chosenLevel;
                    }
            activeTarget=null;
            return Rectangle.Empty;
        }
        Point SnapWindow(Point p)
        {
            if((ModifierKeys&Keys.Alt)!=0)return p;
            Rectangle r=WindowAt(_startPt);
            if(r.IsEmpty)return p;
            if(Math.Abs(p.X-r.Left)<=3)p.X=r.Left;
            if(Math.Abs(p.X-r.Right)<=3)p.X=r.Right;
            if(Math.Abs(p.Y-r.Top)<=3)p.Y=r.Top;
            if(Math.Abs(p.Y-r.Bottom)<=3)p.Y=r.Bottom;
            return p;
        }
        Point _startPt;
        Point _curPt;
        Rectangle _sel;

        ToolKind _tool = ToolKind.Arrow;
        Color _color = Color.FromArgb(0xF4, 0x43, 0x43);
        int _strokeWidth = 3;
        int _arrowSize = 18;
        int _brushWidth = 3;
        int _fontSize = 26;
        int _mosaicBrush = 32;
        int _eraseWidth = 18;
        bool _objectErase, _overCanvas;
        bool BrushErasing { get { return DrawingMode && _pointerTool==ToolKind.Eraser && !_objectErase && !_rectMode; } }
        bool _filled;
        bool _semiTransparent;
        bool _bold;
        bool _italic;
        bool _rectMode;
        bool _toolActive;

        static float _numberRadius = 16f;

        ShapeBase _drawing;
        ShapeBase _hover;
        ShapeBase _active;
        int _dragHandle = ShapeDragger.None;
        Rectangle _dragFrame0;
        Rectangle _dragFramePaint;
        Point _dragStart;
        Panel _toolbar;
        FlowLayoutPanel _mainBar;
        FlowLayoutPanel _subBar;

        ToolTip _tip;
        sealed class AnnotationInput : TextBox
        {
            internal bool Composing { get; private set; }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg==0x10D) Composing=true; // WM_IME_STARTCOMPOSITION
                base.WndProc(ref m);
                if (m.Msg==0x10E || m.Msg==0x8) Composing=false; // end or focus loss
            }
            protected override bool IsInputKey(Keys key)
            {
                if ((key & Keys.KeyCode)==Keys.Escape && !Composing) return true;
                return base.IsInputKey(key);
            }
        }

        AnnotationInput _textBox;
        bool _committingText;
        List<IconButton> _toolBtns;
        List<ColorCell> _colorCells;

        SolidBrush _brushDim, _brushSizeBg, _brushSizeFg;
        SolidBrush _brushPixBg, _brushPixFg, _brushCross;
        Pen _penPixBorder;
        Font _fontSizeInfo, _fontPix;
        Font _textFont;



        bool _rightPending;

        readonly bool _returnPng;

        internal CaptureForm(Bitmap screen, Rectangle virtualScreen, bool returnPng = false, string settingsFolder = null)
        {
            _returnPng = returnPng;
            if(settingsFolder!=null)_folder=settingsFolder;
            LoadTools();
            FormClosed += delegate { SaveTools(); };
            _screen = screen;
            _vs = virtualScreen;
            foreach(var monitor in Screen.AllScreens){
                var bounds=Rectangle.Intersect(monitor.Bounds,_vs);
                if(!bounds.IsEmpty)_pickerScreens.Add(new PickerScreen {Bounds=bounds,Scale=Native.ToolbarDpi(monitor.Bounds)});
            }
            _ctx = new PaintContext
            {
                Screen = screen,
                Vs = virtualScreen,
                Scale = IconFont.Scale,
                Shapes = _shapes
            };

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = virtualScreen;
            TopMost = true;
            ShowInTaskbar = false;
            KeyPreview = true;
            Cursor = Cursors.Cross;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            _curPt = Control.MousePosition;
            _windows=WindowTargets.Snapshot(_vs);
            probeTimer.Tick+=delegate { PollElements(); };
            Shown+=delegate {
                if(Bounds!=_vs)Bounds=_vs;
                probeTimer.Start();
                Activate();
            };
            _candidate=WindowAt(_curPt);
        }

        Point ToLocal(Point screenPt)
        {
            return new Point(screenPt.X - _vs.Left, screenPt.Y - _vs.Top);
        }

        Point ClampBadge(Point pt,ShapeNumber number)
        {
            int r=(int)Math.Ceiling(number.Radius*_ctx.Scale)+1;
            int x=Math.Min(_sel.Width/2,r),y=Math.Min(_sel.Height/2,r);
            return new Point(Math.Max(_sel.Left+x,Math.Min(_sel.Right-x,pt.X)),
                             Math.Max(_sel.Top+y,Math.Min(_sel.Bottom-y,pt.Y)));
        }

        bool AtTip(ShapeNumber n,Point pt)
        {
            if(n==null || !n.HasLeader(_ctx.Scale))return false;
            Point tip=n.Target.Value;
            return Math.Abs(pt.X-tip.X)<=7*_ctx.Scale && Math.Abs(pt.Y-tip.Y)<=7*_ctx.Scale;
        }

        void Renumber()
        {
            var changes=new List<Change>();
            int value=firstNumber-1;
            for(int i=0;i<_shapes.Count;i++){
                var n=_shapes[i] as ShapeNumber;
                if(n==null || n.Value==++value)continue;
                var before=n.Snapshot();
                n.Value=value;
                changes.Add(new Change{Index=i,Before=before,After=n.Snapshot()});
            }
            if(changes.Count>0 || numberCursor!=value+1)
            {
                PushChange(new Change{Batch=changes,CursorBefore=numberCursor,CursorAfter=value+1});
                numberCursor=value+1;
            }
            Invalidate();
        }

        ContextMenuStrip NumberMenu(ShapeNumber n,Point local)
        {
            var menu=new ContextMenuStrip{ShowImageMargin=false,BackColor=Theme.Bg,ForeColor=Theme.Icon};
            var input=new NumericUpDown{Minimum=0,Maximum=Math.Max(9999,n.Value),Value=Math.Max(0,n.Value),Width=84,
                BackColor=Theme.Bg,ForeColor=Theme.Icon};
            menu.Items.Add(new ToolStripControlHost(input));
            Action apply=delegate{
                int v=(int)input.Value;
                if(v!=n.Value){
                    if(_shapes.Exists(s=>s!=n && s is ShapeNumber && ((ShapeNumber)s).Value==v) &&
                        MessageBox.Show(this,"编号 "+v+" 已使用，仍要重复使用吗？","编号",MessageBoxButtons.YesNo,
                            MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                    var before=n.Snapshot();n.Value=v;
                    Record(_shapes.IndexOf(n),before,n);Invalidate();
                }
                menu.Close();
            };
            input.KeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;apply();}
            };
            menu.Items.Add("修改编号",null,delegate{apply();});
            menu.Items.Add("按创建顺序重新编号",null,delegate{Renumber();});
            if(n.Target.HasValue)menu.Items.Add("取消指向",null,delegate{
                var before=n.Snapshot();n.Target=null;
                Record(_shapes.IndexOf(n),before,n);Invalidate();
            });
            menu.Items.Add("编号设置…",null,delegate{ConfigureNumbers();});
            menu.Closed+=delegate{BeginInvoke(new Action(menu.Dispose));};
            menu.Show(this,local);
            input.Focus();input.Select(0,input.Text.Length);
            return menu;
        }

        ShapeBase CreateShape(Point pt)
        {
            if (!_toolActive) return null;
            switch (_tool)
            {
                case ToolKind.Rect:
                    return new ShapeRect { Start = pt, End = pt, Color = _color, StrokeWidth = _strokeWidth, Filled = _filled };
                case ToolKind.Ellipse:
                    return new ShapeEllipse { Start = pt, End = pt, Color = _color, StrokeWidth = _strokeWidth, Filled = _filled };
                case ToolKind.Arrow:
                    return new ShapeArrow { Start = pt, End = pt, Color = _color, ArrowSize = _arrowSize, Filled = _filled,Mode=arrowMode };
                case ToolKind.Magnify:
                    return new ShapeMagnify { Start=pt,End=pt,Color=_color,StrokeWidth=_strokeWidth,Factor=magnification,
                        IncludeLayers=lensLayers,Connector=connectLens };
                case ToolKind.Spotlight:
                    return new ShapeSpotlight { Start=pt,End=pt,Color=_color,StrokeWidth=_strokeWidth };
                case ToolKind.Highlight:
                    return NewBrush(new ShapeHighlight { Color=_color, BrushWidth=_brushWidth },pt);
                case ToolKind.Number:
                    return new ShapeNumber { Center = pt, Target=pt, Radius = _numberRadius, Value = NextNumber(), Color = _color, Filled = _filled };
                case ToolKind.Line:
                    return NewBrush(new ShapeLine { Color = _color, BrushWidth = _brushWidth, SemiTransparent = _semiTransparent }, pt);
                case ToolKind.Mosaic:
                    {
                        if (_rectMode) return new ShapeMosaic { RectMode = true, BrushWidth = _mosaicBrush, RectStart = pt, RectEnd = pt };
                        return NewBrush(new ShapeMosaic { RectMode = false, BrushWidth = _mosaicBrush }, pt);
                    }
                case ToolKind.Eraser:
                    {
                        if (_rectMode) return new ShapeEraser { RectMode = true, RectStart = pt, RectEnd = pt };
                        return NewBrush(new ShapeEraser { RectMode = false, BrushWidth = _eraseWidth }, pt);
                    }
                case ToolKind.Drag:
                    return null;
            }
            return null;
        }

        static ShapeBase NewBrush(ShapeBrushBase brush, Point pt)
        {
            brush.AddPoint(pt);
            if ((Control.ModifierKeys & Keys.Shift) != 0) brush.AddPoint(pt);
            return brush;
        }

        Point SnapEdges(Point pt)
        {
            if((ModifierKeys&Keys.Alt)!=0)return pt;
            Point best=pt;
            int dx=4,dy=4;
            for(int i=-1;i<_shapes.Count;i++){
                Rectangle r=i<0?_sel:_shapes[i].GetFrame();
                int x=Math.Abs(pt.X-r.Left)<=Math.Abs(pt.X-r.Right)?r.Left:r.Right;
                int y=Math.Abs(pt.Y-r.Top)<=Math.Abs(pt.Y-r.Bottom)?r.Top:r.Bottom;
                if(Math.Abs(pt.X-x)<dx){best.X=x;dx=Math.Abs(pt.X-x);}
                if(Math.Abs(pt.Y-y)<dy){best.Y=y;dy=Math.Abs(pt.Y-y);}
            }
            return best;
        }

        void UpdateDrawing(Point pt, bool shift)
        {
            if (_drawing == null) return;
            if(!shift && !(_drawing is ShapeNumber) && !(_drawing is ShapeBrushBase))pt=SnapEdges(pt);

            ShapeRect rect = _drawing as ShapeRect;
            if (rect != null) { rect.End = shift ? Square(rect.Start, pt) : pt; return; }

            ShapeEllipse ellipse = _drawing as ShapeEllipse;
            if (ellipse != null) { ellipse.End = shift ? Square(ellipse.Start, pt) : pt; return; }

            var number=_drawing as ShapeNumber;
            if(number!=null){number.Center=ClampBadge(pt,number);return;}
            ShapeArrow arrow = _drawing as ShapeArrow;
            if (arrow != null) { arrow.End = shift ? Snap45(arrow.Start, pt) : pt; return; }

            ShapeMosaic mosaic = _drawing as ShapeMosaic;
            if (mosaic != null && mosaic.RectMode) { mosaic.RectEnd = shift ? Square(mosaic.RectStart, pt) : pt; return; }

            ShapeEraser eraser = _drawing as ShapeEraser;
            if (eraser != null && eraser.RectMode) { eraser.RectEnd = shift ? Square(eraser.RectStart, pt) : pt; return; }

            ShapeBrushBase brush = _drawing as ShapeBrushBase;
            if (brush != null)
            {
                if (shift && brush.Points.Count > 1) brush.Points[brush.Points.Count - 1] = pt;
                else brush.AddPoint(pt);
            }
        }

        static Point Square(Point anchor, Point pt)
        {
            int dx = pt.X - anchor.X, dy = pt.Y - anchor.Y;
            int adx = Math.Abs(dx), ady = Math.Abs(dy);
            if (adx > ady) dy = dy < 0 ? -adx : adx;
            else dx = dx < 0 ? -ady : ady;
            return new Point(anchor.X + dx, anchor.Y + dy);
        }

        static Point Snap45(Point anchor, Point pt)
        {
            return ArrowGeometry.ConstrainToEightDirections(anchor, pt);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if(Disposing || IsDisposed)return;
            Graphics g = e.Graphics;
            Rectangle dirty=Rectangle.Intersect(ClientRectangle,e.ClipRectangle);
            if(dirty.IsEmpty)return;
            Rectangle sel = _selected ? _sel : (_selecting ? NormRect(_startPt, _curPt) : _candidate);
            Rectangle dst = new Rectangle(ToLocal(sel.Location), sel.Size);
            g.DrawImage(_screen,dirty,dirty,GraphicsUnit.Pixel);
            if (selectingMask!=SelectionMode.Rectangle) { DrawMaskSelection(g); return; }
            if (_brushDim == null) _brushDim = new SolidBrush(Color.FromArgb(110, 10, 18, 34));
            if(!dst.Contains(dirty)){
                var state=g.Save();
                g.ExcludeClip(dst);
                g.FillRectangle(_brushDim,dirty);
                g.Restore(state);
            }
            if (sel.Width <= 0 || sel.Height <= 0)
            {
                DrawMagnifier(g, _curPt);
                return;
            }

            g.SetClip(dst,CombineMode.Intersect);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TranslateTransform(-_vs.Left, -_vs.Top);
            PaintLayers(g,true);
            if (textStart>=0 && imageText!=null) imageText.Highlight(g,_sel.Location,textStart,textEnd);
            if (_cropGrip==0 && _active != null){
                var selectedArrow=_active as ShapeArrow;
                if(selectedArrow!=null)selectedArrow.PaintEndpoints(g,IconFont.Scale);
                else ShapeDragger.Paint(g, FrameForPaint(_active), IconFont.Scale);
                var badge=_active as ShapeNumber;
                if(badge!=null && badge.HasLeader(_ctx.Scale)){
                    Point tip=badge.Target.Value;
                    float h=4*_ctx.Scale;
                    g.FillEllipse(Brushes.White,tip.X-h,tip.Y-h,h*2,h*2);
                    using(var outline=new Pen(Theme.Blue,_ctx.Scale))g.DrawEllipse(outline,tip.X-h,tip.Y-h,h*2,h*2);
                }
            }
            else if (_cropGrip==0 && _hover != null) DrawHoverMark(g, _hover);
            if (_textBox != null) DrawTextEditingBox(g);
            if (_overCanvas && BrushErasing && _sel.Contains(_curPt)){
                float d=_eraseWidth*_ctx.Scale;
                var circle=new RectangleF(_curPt.X-d/2,_curPt.Y-d/2,d,d);
                using(var edge=new Pen(Color.FromArgb(155,Color.Black),3))g.DrawEllipse(edge,circle);
                g.DrawEllipse(Pens.White,circle);
            }
            if (mask!=null)
            {
                var state=g.Save();
                g.SetClip(mask,CombineMode.Exclude);
                g.FillRectangle(_brushDim,_sel);
                g.Restore(state);
                using (var stroke=new Pen(Theme.Blue,2)) g.DrawPath(stroke,mask);
            }
            g.ResetTransform();
            g.ResetClip();

            using (Pen border = new Pen(Theme.Blue, 2f * IconFont.Scale))
            {
                g.DrawRectangle(border, dst.X, dst.Y, dst.Width - 1, dst.Height - 1);
            }

            if (_selected && mask==null && !DrawingMode && !GestureBusy)
            {
                float r = 3 * IconFont.Scale;
                for (int i = 0; i < 9; i++)
                {
                    if (i == 4) continue;
                    float x = dst.Left + (i % 3) * dst.Width / 2f;
                    float y = dst.Top + (i / 3) * dst.Height / 2f;
                    g.FillEllipse(Brushes.White, x-r, y-r, r*2, r*2);
                    using (Pen outline = new Pen(Theme.Blue, IconFont.Scale))
                        g.DrawEllipse(outline, x-r, y-r, r*2, r*2);
                }
            }
            DrawSizeInfo(g, dst);
            if(!_selected)DrawMagnifier(g,_curPt);
        }

        void DrawSizeInfo(Graphics g, Rectangle dst)
        {
            string info = string.Format("{0} × {1} px", dst.Width, dst.Height);
            if (_fontSizeInfo == null) _fontSizeInfo = new Font("Microsoft YaHei UI", 12f * IconFont.Scale, GraphicsUnit.Pixel);
            if (_brushSizeBg == null) _brushSizeBg = new SolidBrush(Color.FromArgb(232, 22, 32, 51));
            if (_brushSizeFg == null) _brushSizeFg = new SolidBrush(Color.White);
            SizeF sz = g.MeasureString(info, _fontSizeInfo);
            int margin = (int)Math.Round(5f * IconFont.Scale);
            int pad = (int)Math.Round(3f * IconFont.Scale);
            float tx = dst.X;
            float ty = dst.Y - margin - sz.Height - pad * 2;
            if(_toolbar!=null && _toolbar.Visible && _toolbar.Bounds.IntersectsWith(
                Rectangle.Ceiling(new RectangleF(tx-pad*2,ty-pad,sz.Width+pad*4,sz.Height+pad*2))))
                ty=_toolbar.Top-sz.Height-pad*3-margin;
            if (ty < 0) { ty = dst.Y + margin; tx = dst.X + margin*2; }
            tx = Math.Max(pad * 2, Math.Min(tx, ClientSize.Width - sz.Width - pad * 2));
            using (GraphicsPath path = IconFont.RoundedRect(new RectangleF(tx - pad * 2, ty - pad, sz.Width + pad * 4, sz.Height + pad * 2), 5 * IconFont.Scale))
                g.FillPath(_brushSizeBg, path);
            g.DrawString(info, _fontSizeInfo, _brushSizeFg, tx, ty);
        }

        void DrawTextEditingBox(Graphics g)
        {
            Size sz = MeasureTextSize(_textBox.Text, _textBox.Font);
            DrawTextDashBox(g, new Point(_textBox.Location.X + _vs.Left, _textBox.Location.Y + _vs.Top), sz, _color);
        }

        void DrawTextDashBox(Graphics g, Point pos, Size textSize, Color color)
        {
            int pad = (int)Math.Round(6f * IconFont.Scale);
            Rectangle r = new Rectangle(pos.X - pad, pos.Y - pad, textSize.Width + pad * 2, textSize.Height + pad * 2);
            float w = Math.Max(1f, IconFont.Scale);
            using (Pen p = new Pen(color, w))
            {
                p.DashStyle = DashStyle.Dash;
                p.DashPattern = new float[] { 2f * IconFont.Scale / w, 2f * IconFont.Scale / w };
                g.DrawRectangle(p, r);
            }
        }

        void DrawHoverMark(Graphics g, ShapeBase s)
        {
            ShapeText t = s as ShapeText;
            if (t != null)
            {
                Size sz = t.SizeCache.IsEmpty ? new Size((int)(t.FontSize * 2), (int)(t.FontSize * 2)) : t.SizeCache;
                DrawTextDashBox(g, t.Position, sz, t.Color);
                return;
            }

            Rectangle r = s.GetBounds();
            r.Inflate(6, 6);
            using (Pen p = new Pen(Theme.Hover, 1f))
            {
                p.DashStyle = DashStyle.Dash;
                g.DrawRectangle(p, r);
            }
        }

        // Odd source dimensions put the sampled pixel at the exact centre.
        const int PixSrcW=63, PixSrcH=31;
        readonly List<PickerScreen> _pickerScreens=new List<PickerScreen>();
        struct PickerScreen {
            internal Rectangle Bounds;
            internal float Scale;
        }
        PickerScreen PickerAt(Point pt)
        {
            foreach(var monitor in _pickerScreens)
                if(monitor.Bounds.Contains(pt))return monitor;
            return new PickerScreen {Bounds=_vs,Scale=IconFont.Scale};
        }
        static Rectangle PlacePicker(Rectangle bounds, Point pt, float scale)
        {
            int zoom=Math.Max(3,(int)Math.Round(3*scale));
            int w=PixSrcW*zoom,h=PixSrcH*zoom+(int)Math.Round(84*scale);
            int gap=(int)Math.Round(14*scale);
            int x=pt.X+gap,y=pt.Y+gap;
            if(x+w>=bounds.Right)x=pt.X-gap-w;
            if(y+h>=bounds.Bottom)y=pt.Y-gap-h;
            x=Math.Max(bounds.Left+1,Math.Min(bounds.Right-w-1,x));
            y=Math.Max(bounds.Top+1,Math.Min(bounds.Bottom-h-1,y));
            return new Rectangle(x,y,w,h);
        }
        Rectangle MagnifierRect(Point pt)
        {
            var monitor=PickerAt(pt);
            var r=PlacePicker(monitor.Bounds,pt,monitor.Scale);
            r.Offset(-_vs.X,-_vs.Y);
            return r;
        }
        void DrawMagnifier(Graphics g, Point pt)
        {
            Rectangle panel=MagnifierRect(pt);
            if(!g.IsVisible(Rectangle.Inflate(panel,2,2)))return;
            float scale=PickerAt(pt).Scale;
            int zoom=panel.Width/PixSrcW;
            int imgW=panel.Width,imgH=PixSrcH*zoom,winH=panel.Height;
            int px=panel.X,py=panel.Y;
            var sample=new Rectangle(pt.X-PixSrcW/2,pt.Y-PixSrcH/2,PixSrcW,PixSrcH);
            Rectangle visible=Rectangle.Intersect(sample,_vs);
            if(visible.Width<=0||visible.Height<=0)return;
            var dest=new Rectangle(px+(visible.Left-sample.Left)*zoom,py+(visible.Top-sample.Top)*zoom,visible.Width*zoom,visible.Height*zoom);
            visible.Offset(-_vs.X,-_vs.Y);

            if (_brushPixBg == null) _brushPixBg = new SolidBrush(Color.FromArgb(153, 0, 0, 0));
            g.FillRectangle(_brushPixBg, px, py, imgW, winH);
            var state=g.Save();
            g.InterpolationMode=InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode=PixelOffsetMode.Half;
            g.DrawImage(_screen,dest,visible,GraphicsUnit.Pixel);
            g.Restore(state);

            if (_penPixBorder == null) _penPixBorder = new Pen(Color.Black, 2f);
            g.DrawRectangle(_penPixBorder, px, py, imgW, winH);

            int c = (int)Math.Round(5f * scale);
            if (_brushCross == null) _brushCross = new SolidBrush(Color.FromArgb(128, 26, 128, 255));
            {
                int cx = px + imgW / 2, cy = py + imgH / 2;
                g.FillRectangle(_brushCross, px, cy - c, cx - px - c, c * 2);
                g.FillRectangle(_brushCross, cx + c, cy - c, px + imgW - cx - c, c * 2);
                g.FillRectangle(_brushCross, cx - c, py, c * 2, cy - py - c);
                g.FillRectangle(_brushCross, cx - c, cy + c, c * 2, py + imgH - cy - c);
            }

            Color col = GetPixelAt(pt);
            int centreX=px+(PixSrcW/2)*zoom,centreY=py+(PixSrcH/2)*zoom;
            g.DrawRectangle(Pens.Black,centreX-2,centreY-2,zoom+3,zoom+3);
            g.DrawRectangle(Pens.White,centreX-1,centreY-1,zoom+1,zoom+1);
            int chip=(int)(12*scale);
            using(var sampleBrush=new SolidBrush(col))
                g.FillRectangle(sampleBrush,panel.Right-chip-8,py+imgH+7,chip,chip);
            g.DrawRectangle(Pens.White,panel.Right-chip-8,py+imgH+7,chip,chip);
            float fs = 12f * scale;
            int pad = (int)Math.Round(6f * scale);
            if (_fontPix!=null && Math.Abs(_fontPix.Size-fs)>.01f){_fontPix.Dispose();_fontPix=null;}
            if (_fontPix == null) _fontPix = new Font("Microsoft YaHei", fs, GraphicsUnit.Pixel);
            if (_brushPixFg == null) _brushPixFg = new SolidBrush(Color.White);
            {
                string[] lines = new string[]
                {
                    "HEX  #" + col.R.ToString("X2") + col.G.ToString("X2") + col.B.ToString("X2"),
                    "RGB  " + col.R + "," + col.G + "," + col.B,
                    "CMYK  " + CmykText(col),
                    "POS  X:" + pt.X + " Y:" + pt.Y
                };
                float ty = py + imgH + pad;
                foreach (string line in lines)
                {
                    g.DrawString(line, _fontPix, _brushPixFg, px + pad, ty);
                    ty += fs + pad;
                }
            }


        }

        Color GetPixelAt(Point screenPt)
        {
            int x = screenPt.X - _vs.Left;
            int y = screenPt.Y - _vs.Top;
            if (x < 0) x = 0;
            if (y < 0) y = 0;
            if (x >= _screen.Width) x = _screen.Width - 1;
            if (y >= _screen.Height) y = _screen.Height - 1;
            return _screen.GetPixel(x, y);
        }

        static Rectangle NormRect(Point a, Point b)
        {
            return new Rectangle(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y),
                Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        }

        // Bits 1/2 are the horizontal edges, 4/8 the vertical edges, 16 moves the box.
        int ActiveHandle(Point pt)
        {
            var arrow=_active as ShapeArrow;
            if(arrow!=null)return arrow.Endpoint(pt,IconFont.Scale);
            return ShapeDragger.HitHandle(_active.GetFrame(),pt,IconFont.Scale);
        }

        int CropGrip(Point pt)
        {
            if (applyEdit != null || mask!=null) return 0;
            if (!_selected || DrawingMode || _textBox!=null || GestureBusy) return 0;
            if (_active!=null && (ActiveHandle(pt)!=ShapeDragger.None || AtTip(_active as ShapeNumber,pt)))return 0;
            int pad = (int)Math.Ceiling(5 * IconFont.Scale);
            if (!Rectangle.Inflate(_sel, pad, pad).Contains(pt)) return 0;
            int h = Math.Abs(pt.X-_sel.Left)<=pad ? 1 : Math.Abs(pt.X-_sel.Right)<=pad ? 2 : 0;
            int v = Math.Abs(pt.Y-_sel.Top)<=pad ? 4 : Math.Abs(pt.Y-_sel.Bottom)<=pad ? 8 : 0;
            if(h+v!=0)return h+v;
            return CanAdjust && (!IsDragMode || HitTest(pt)==null) ? 16 : 0;
        }

        internal static Rectangle AdjustCrop(Rectangle box, Rectangle bounds, int grip, int dx, int dy)
        {
            if (grip == 16)
            {
                box.Offset(Math.Max(bounds.Left-box.Left, Math.Min(bounds.Right-box.Right,dx)),
                           Math.Max(bounds.Top-box.Top, Math.Min(bounds.Bottom-box.Bottom,dy)));
                return box;
            }
            return Rectangle.FromLTRB(
                (grip&1)==0 ? box.Left : Math.Max(bounds.Left, Math.Min(box.Right-4,box.Left+dx)),
                (grip&4)==0 ? box.Top : Math.Max(bounds.Top, Math.Min(box.Bottom-4,box.Top+dy)),
                (grip&2)==0 ? box.Right : Math.Min(bounds.Right, Math.Max(box.Left+4,box.Right+dx)),
                (grip&8)==0 ? box.Bottom : Math.Min(bounds.Bottom, Math.Max(box.Top+4,box.Bottom+dy)));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (selectingMask!=SelectionMode.Rectangle) { MaskDown(e); return; }
            if(GestureBusy)return;
            if(!DrawingMode && e.Clicks>1 && _selected && e.Button==MouseButtons.Left)return;
            Point pt = new Point(e.X + _vs.Left, e.Y + _vs.Top);
            if (e.Button == MouseButtons.Right)
            {
                _rightPending = true;
                return;
            }

            if (e.Button != MouseButtons.Left) return;
            ClearImageSelection();
            _cropGrip = CropGrip(pt);
            int letter=ImageHit(pt,false);
            if (letter>=0 && (_cropGrip==0 || _cropGrip==16))
            {
                _cropGrip=0;
                draggingText=true;
                textStart=textEnd=letter;
                textAction.Text="文字";
                Capture=true;
                Invalidate();
                return;
            }
            if (_cropGrip != 0)
            {
                if(_cropGrip==16 && _active!=null)ClearSelection();
                _cropStart = _sel;
                _cropPointer = pt;
                Capture = true;
                _toolbar.Hide();
                Invalidate();
                return;
            }
            if (!_selected)
            {
                _selecting = true;
                _candidate=WindowAt(pt);
                _startPt = pt;
                _curPt = pt;
                Invalidate();
                return;
            }

            if (_textBox != null)
            {
                if (new Rectangle(_textBox.Location, _textBox.Size).Contains(ToLocal(pt)))
                {
                    _textBox.Focus();
                    return;
                }
                CommitText();
            }

            if(IsDragMode)
            {
                if(_active!=null){
                    var lens=_active as ShapeMagnify;
                    if (lens!=null && (((ModifierKeys&Keys.Control)!=0 && _sel.Contains(pt)) ||
                        (!lens.GetBounds().Contains(pt) && lens.SampleBox(_sel).Contains(pt))))
                    { BeginDrag(lens,103,pt); return; }
                    if(AtTip(_active as ShapeNumber,pt)){BeginDrag(_active,102,pt);return;}
                    int handle=ActiveHandle(pt);
                    if(handle!=ShapeDragger.None){BeginDrag(_active,handle,pt);return;}
                }
                ShapeBase hit=HitTest(pt);
                if(hit!=null){BeginDrag(hit,AtTip(hit as ShapeNumber,pt)?102:ShapeDragger.Body,pt);return;}
                ClearSelection();
                return;
            }
            if(!DrawingMode || !_sel.Contains(pt))return;
            if(_pointerTool==ToolKind.Text){StartTextInput(pt);return;}
            if(_pointerTool==ToolKind.Eraser){
                _curPt=pt;
                if(_objectErase){
                    int index=EraseTarget(pt);
                    if(index>=0){
                        ShapeBase target=_shapes[index];
                        Record(index,target.Snapshot(),null);
                        _shapes.RemoveAt(index);
                        target.DisposeResources();
                        Invalidate();
                    }
                    return;
                }
                if(_shapes.Count==0)return;
            }
            _drawing = CreateShape(pt);
            Invalidate();
        }

        int EraseTarget(Point pt)
        {
            for(int i=_shapes.Count-1;i>=0;i--){
                var mask=_shapes[i] as ShapeEraser;
                if(mask!=null){
                    // Do not click through a previously cleared patch.
                    if(mask.RectMode ? mask.GetBounds().Contains(pt) : mask.HitTest(pt))return -1;
                }else{
                    var mosaic=_shapes[i] as ShapeMosaic;
                    if(mosaic!=null && mosaic.RectMode ? mosaic.GetBounds().Contains(pt) : _shapes[i].HitTest(pt))return i;
                }
            }
            return -1;
        }

        void RefreshRing(Point pt)
        {
            int r=(int)Math.Ceiling(_eraseWidth*_ctx.Scale/2)+4;
            Point p=ToLocal(pt);
            Invalidate(new Rectangle(p.X-r,p.Y-r,2*r,2*r));
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _overCanvas=false;
            if(BrushErasing)RefreshRing(_curPt);
            base.OnMouseLeave(e);
        }

        void MovePicker(Point pt)
        {
            if(pt==_curPt)return;
            Point old=_curPt;
            _curPt=pt;
            Rectangle next=WindowAt(pt);
            if(next!=_candidate){_candidate=next;Invalidate();return;}
            Invalidate(Rectangle.Inflate(MagnifierRect(old),3,3));
            Invalidate(Rectangle.Inflate(MagnifierRect(pt),3,3));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (selectingMask!=SelectionMode.Rectangle)
            {
                _curPt=new Point(e.X+_vs.Left,e.Y+_vs.Top);
                if (tracing && vertices.Count>0 && vertices.Count<50000 && _curPt!=vertices[vertices.Count-1]) vertices.Add(_curPt);
                Invalidate();
                return;
            }
            Point pt = new Point(e.X + _vs.Left, e.Y + _vs.Top);
            if (_cropGrip != 0)
            {
                _sel = AdjustCrop(_cropStart,_vs,_cropGrip,pt.X-_cropPointer.X,pt.Y-_cropPointer.Y);
                Invalidate();
                return;
            }
            if (draggingText)
            {
                int next=ImageHit(pt,true);
                if (next>=0 && next!=textEnd) { textEnd=next; Invalidate(); }
                return;
            }
            int grip = CropGrip(pt);
            if ((grip==0 || grip==16) && !GestureBusy && ImageHit(pt,false)>=0)
            { Cursor=Cursors.IBeam; return; }
            if (grip != 0)
            {
                Cursor = grip==16 ? Cursors.SizeAll : grip<4 ? Cursors.SizeWE :
                    grip==4 || grip==8 ? Cursors.SizeNS : grip==5 || grip==10 ? Cursors.SizeNWSE : Cursors.SizeNESW;
                return;
            }
            if(!_selected&&!_selecting){MovePicker(pt);return;}
            Point old = _curPt;
            _curPt = pt;

            if (_selecting)
            {
                _curPt=SnapWindow(pt);
                Rectangle box=Rectangle.Union(NormRect(_startPt,old),NormRect(_startPt,_curPt));
                box.Offset(-_vs.X,-_vs.Y);
                box.Inflate((int)(160*IconFont.Scale),(int)(45*IconFont.Scale));
                Invalidate(box);
                Invalidate(Rectangle.Inflate(MagnifierRect(old),3,3));
                Invalidate(Rectangle.Inflate(MagnifierRect(_curPt),3,3));
                return;
            }

            if (_drawing != null)
            {
                var line=_drawing as ShapeLine;
                Point previous=line==null?old:line.Points[line.Points.Count-1];
                UpdateDrawing(pt, (Control.ModifierKeys & Keys.Shift) != 0);
                if(line==null)Invalidate();
                else {
                    Rectangle patch=NormRect(ToLocal(previous),ToLocal(pt));
                    // Moving a straight segment changes the entire line, not just its tip.
                    if((ModifierKeys&Keys.Shift)!=0 && line.Points.Count>1)
                        patch=Rectangle.Union(patch,NormRect(ToLocal(line.Points[line.Points.Count-2]),ToLocal(pt)));
                    int pad=(int)Math.Ceiling(line.BrushWidth*IconFont.Scale)+5;
                    patch.Inflate(pad,pad);
                    Invalidate(patch);
                }
                return;
            }

            if (_dragHandle >= 0 && _active != null)
            {
                if(pt==_dragStart && _beforeDrag==null)return;
                if(_beforeDrag==null)_beforeDrag=_active.Snapshot();
                if (_dragHandle==103)
                {
                    ((ShapeMagnify)_active).Source=pt;
                    Invalidate();
                    return;
                }
                if(_dragHandle==102){
                    ((ShapeNumber)_active).Target=new Point(Math.Max(_sel.Left,Math.Min(_sel.Right-1,pt.X)),Math.Max(_sel.Top,Math.Min(_sel.Bottom-1,pt.Y)));
                    Invalidate();return;
                }
                ShapeArrow arrow=_active as ShapeArrow;
                if(arrow!=null && _dragHandle==104)
                {
                    arrow.Bend=pt;
                    Invalidate();
                    return;
                }
                if(arrow!=null&&(_dragHandle==100||_dragHandle==101)){
                    bool shift=(ModifierKeys&Keys.Shift)!=0;
                    Point fixedPoint=_dragHandle==100 ? arrow.End : arrow.Start;
                    Point proposed=shift?Snap45(fixedPoint,pt):pt;
                    if(Math.Abs(fixedPoint.X-proposed.X)>=2 || Math.Abs(fixedPoint.Y-proposed.Y)>=2)
                    {
                        if(_dragHandle==100)arrow.Start=proposed;
                        else arrow.End=proposed;
                    }
                    _dragFramePaint=arrow.GetFrame();
                    Invalidate();
                    return;
                }
                Frame baseFrame = Frame.FromRect(_dragFrame0);
                Frame to;
                if (_dragHandle == ShapeDragger.Body)
                {
                    to = baseFrame.Offset(pt.X - _dragStart.X, pt.Y - _dragStart.Y);
                }
                else
                {
                    to = ShapeDragger.ResizeFrame(_dragFrame0, _dragHandle, pt);
                }
                _active.Transform(baseFrame, to, _ctx);
                _dragFramePaint = to.Bounds;
                Invalidate();
                return;
            }

            if(DrawingMode && _pointerTool==ToolKind.Eraser){
                _overCanvas=true;
                if(BrushErasing){RefreshRing(old);RefreshRing(pt);}
                Cursor=_objectErase && _sel.Contains(pt) && EraseTarget(pt)>=0?Cursors.Hand:Cursors.Cross;
                return;
            }
            if(!IsDragMode){Cursor=DrawingMode?Cursors.Cross:Cursors.Default;return;}
            if(AtTip(_active as ShapeNumber,pt)){Cursor=Cursors.Cross;return;}
            int hoverHandle = _active == null
                ? ShapeDragger.None
                : ActiveHandle(pt);
            ShapeBase hit = hoverHandle == ShapeDragger.None ? HitTest(pt) : null;
            Cursor desired;
            if (hoverHandle != ShapeDragger.None) desired = ShapeDragger.CursorFor(hoverHandle);
            else if (hit != null) desired = hit == _active ? Cursors.SizeAll : Cursors.Hand;
            else desired = IsDragMode ? Cursors.Default : Cursors.Cross;
            if (Cursor != desired) Cursor = desired;
            if(hit is ShapeMosaic)hit=null;
            if (hit != _hover)
            {
                _hover = hit;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (selectingMask!=SelectionMode.Rectangle)
            {
                if ((tracing || completeOnRelease) && e.Button==MouseButtons.Left) { tracing=completeOnRelease=false; Capture=false; CompleteMask(); }
                return;
            }
            if (draggingText && e.Button==MouseButtons.Left)
            {
                draggingText=false;
                Capture=false;
                InlineHint("Ctrl+C 复制文字");
                return;
            }
            if(e.Button!=MouseButtons.Left && GestureBusy)return;
            if (_cropGrip != 0)
            {
                _sel = AdjustCrop(_cropStart, _vs, _cropGrip, e.X + _vs.Left - _cropPointer.X, e.Y + _vs.Top - _cropPointer.Y);
                _cropGrip = 0;
                Capture = false;
                RecordCrop(_cropStart);
                LayoutToolbar();
                _toolbar.Show();
                Invalidate();
                return;
            }
            if (e.Button == MouseButtons.Right && _rightPending)
            {
                _rightPending = false;
                if (textStart>=0) { ClearImageSelection(); return; }
                Point at=new Point(e.X+_vs.Left,e.Y+_vs.Top);
                if(_selected && _textBox==null && _sel.Contains(at) && (IsDragMode || _pointerTool==ToolKind.Number)){
                    var badge=HitTest(at) as ShapeNumber;
                    if(badge!=null){NumberMenu(badge,e.Location);return;}
                }
                if (_active!=null) { ClearSelection(); return; }
                if (CanFallBackToDrag()) { EnterDragMode(); Invalidate(); return; }
                if (_selected) { RequestDiscard(false); return; }
                Quit();
                return;
            }
            if (e.Button != MouseButtons.Left) return;

            if (_dragHandle >= 0)
            {
                _dragHandle = ShapeDragger.None;
                _dragFramePaint = Rectangle.Empty;
                if (_active != null && _beforeDrag!=null) {
                    _active.Commit(_ctx);
                    Record(_shapes.IndexOf(_active),_beforeDrag,_active);
                    _beforeDrag=null;
                    SelectShape(_active);
                }
                Invalidate();
                return;
            }

            if (_selecting)
            {
                _selecting = false;
                Point end=new Point(e.X+_vs.Left,e.Y+_vs.Top);
                bool click=Math.Abs(end.X-_startPt.X)<4&&Math.Abs(end.Y-_startPt.Y)<4;
                _sel=click?_candidate:NormRect(_startPt,SnapWindow(end));
                if (_sel.Width < 4 || _sel.Height < 4) { Invalidate(); return; }
                _selected = true;
                ShowToolbar();
                Invalidate();
                return;
            }

            if (_drawing != null)
            {
                if(_drawing is ShapeLine && ((ShapeLine)_drawing).Points.Count==1){
                    _drawing.DisposeResources();_drawing=null;Invalidate();return;
                }
                var badge=_drawing as ShapeNumber;
                if(badge!=null){
                    Point end=new Point(e.X+_vs.Left,e.Y+_vs.Top);
                    Point start=badge.Target.Value;
                    badge.Center=ClampBadge(end,badge);
                    if(Math.Abs(end.X-start.X)+Math.Abs(end.Y-start.Y)<5*_ctx.Scale || !badge.HasLeader(_ctx.Scale))badge.Target=null;
                }
                _drawing.Commit(_ctx);
                if (_drawing.IsEmpty())
                {
                    _drawing.DisposeResources();
                    _drawing = null;
                }
                else
                {
                    Record(_shapes.Count,null,_drawing);
                    _shapes.Add(_drawing);
                    _active = null;
                    _drawing = null;
                }
                Invalidate();
            }
        }

        void BeginDrag(ShapeBase s, int handle, Point pt)
        {
            SelectShape(s);
            _beforeDrag=null;
            _hover = s;
            _dragHandle = handle;
            Rectangle f = s.GetFrame();
            if (f.Width < 2 || f.Height < 2)
                f = new Rectangle(f.X, f.Y, Math.Max(2, f.Width), Math.Max(2, f.Height));
            _dragFrame0 = f;
            _dragFramePaint = f;
            _dragStart = pt;
            s.BeginTransform();
            Cursor = ShapeDragger.CursorFor(handle);
            Invalidate();
        }

        Rectangle FrameForPaint(ShapeBase s)
        {
            if (_dragHandle >= 0 && s is ShapeText && _dragFramePaint != Rectangle.Empty) return _dragFramePaint;
            return s.GetFrame();
        }

        void BeginEditText(ShapeText t)
        {
            _dragHandle=ShapeDragger.None;
            _beforeText=t;
            _textIndex=_shapes.IndexOf(t);
            _shapes.Remove(t);
            _active = null;
            _hover = null;
            _color = t.Color;
            _fontSize = Math.Max(16, Math.Min(66, (int)Math.Round(t.FontSize)));
            _bold = t.Bold;
            _italic = t.Italic;
            StartTextInput(t.Position);
            _textBox.Text = t.Text;
            LayoutTextBox();
            _textBox.SelectionStart = _textBox.TextLength;
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if(e.Delta!=0 && CycleLevel(-Math.Sign(e.Delta)))return;
            if(BrushErasing && !GestureBusy && _subBar!=null && _sel.Contains(e.X+_vs.Left,e.Y+_vs.Top)){
                foreach(Control c in _subBar.Controls){
                    var slider=c as ToolSlider;
                    if(slider!=null){slider.Step(Math.Sign(e.Delta)*2);return;}
                }
            }
            ShapeNumber n = _hover as ShapeNumber;
            if (IsDragMode && _selected && n != null && _dragHandle<0 && _drawing==null && _textBox==null)
            {
                float minR = 6f;
                ShapeBase old=n.Snapshot();
                if (e.Delta < 0)
                {
                    if (n.Radius <= minR) return;
                    n.Radius = Math.Max(minR,n.Radius-1);
                }
                else
                {
                    if(n.Radius>=96)return;
                    n.Radius = Math.Min(96,n.Radius+1);
                }
                Record(_shapes.IndexOf(n),old,n);
                SelectShape(n);
                RememberTool();
                Invalidate();
                return;
            }
            base.OnMouseWheel(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            if (!_selected || DrawingMode || e.Button != MouseButtons.Left || _drawing!=null || _textBox!=null)return;
            Point pt = new Point(e.X + _vs.Left, e.Y + _vs.Top);
            if (textStart>=0 || ImageHit(pt,false)>=0) return;
            var arrow=IsDragMode?HitTest(pt) as ShapeArrow:null;
            if(arrow!=null) { SelectShape(arrow); EditCaption(arrow); return; }
            ShapeText text = IsDragMode?HitTest(pt) as ShapeText:null;
            if (text != null) { SelectShape(text);BeginEditText(text); return; }
            if(IsDragMode && HitTest(pt)!=null)return;
            CopyAndQuit();
        }

        void ApplyCaption(ShapeArrow arrow,string value)
        {
            value=value.Trim();
            int index=_shapes.IndexOf(arrow);
            if(index<0 || value==arrow.Caption)return;
            var before=arrow.Snapshot();
            arrow.Caption=value;
            Record(index,before,arrow);
            Invalidate();
        }

        void EditCaption(ShapeArrow arrow)
        {
            using(var form=new Form { Text="箭头说明",ShowInTaskbar=false,StartPosition=FormStartPosition.CenterParent,
                FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false })
            {
                ReaderStyle.Window(form);
                form.ClientSize=new Size(410,114);
                var text=new TextBox { Left=16,Top=16,Width=378,Text=arrow.Caption,MaxLength=80,AccessibleName="箭头说明" };
                var ok=new Button { Text="应用",Left=312,Top=62,DialogResult=DialogResult.OK };
                var cancel=new Button { Text="取消",Left=220,Top=62,DialogResult=DialogResult.Cancel };
                ReaderStyle.Action(ok,true);
                ReaderStyle.Action(cancel,false);
                form.Controls.AddRange(new Control[]{text,cancel,ok});
                form.AcceptButton=ok;
                form.CancelButton=cancel;
                if(form.ShowDialog(this)==DialogResult.OK)ApplyCaption(arrow,text.Text);
            }
        }

        ShapeBase HitTest(Point p)
        {
            for (int i = _shapes.Count - 1; i >= 0; i--)
            {
                ShapeBase s = _shapes[i];
                var labelled=s as ShapeArrow;
                if(labelled!=null && labelled.HasLabel && labelled.LabelBox(_ctx.Scale,_sel).Contains(p))return s;
                if (s.HitTest(p)) return s;
            }
            // Prefer a real hit, then offer a narrow interaction margin on thin shafts.
            for(int i=_shapes.Count-1;i>=0;i--)
            {
                var arrow=_shapes[i] as ShapeArrow;
                if(arrow!=null && arrow.NearShaft(p,IconFont.Scale))return arrow;
            }
            return null;
        }

        static Point PickerStep(Point origin,Keys keyData)
        {
            int distance=(keyData & Keys.Shift)!=0?10:1;
            var direction=keyData & Keys.KeyCode;
            int horizontal=direction==Keys.Left?-distance:direction==Keys.Right?distance:0;
            int vertical=direction==Keys.Up?-distance:direction==Keys.Down?distance:0;
            origin.Offset(horizontal,vertical);
            return origin;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if(draggingSlider!=null)
            {
                if(keyData==Keys.Escape)draggingSlider.Finish(false);
                return true;
            }
            if (MaskKey(keyData)) return true;
            if (textStart>=0 && !draggingText && (keyData==(Keys.Control|Keys.C) || keyData==Keys.Enter))
            { CopyImageText(); return true; }
            if (keyData==Keys.F5 && !_selected && !GestureBusy && selectingMask==SelectionMode.Rectangle)
            { RefreshCandidates(); return true; }
            if ((keyData==Keys.Tab || keyData==(Keys.Shift|Keys.Tab)) && CycleLevel(keyData==Keys.Tab?1:-1))return true;
            if (!_selected && !GestureBusy && _textBox==null && (keyData & (Keys.Control|Keys.Alt))==0)
            {
                Point origin=Control.MousePosition;
                Point next=PickerStep(origin,keyData);
                if(next!=origin){
                    Cursor.Position=next;
                    MovePicker(Control.MousePosition);
                    return true;
                }
                if(keyData==Keys.Enter&&!_candidate.IsEmpty){
                    _sel=_candidate;
                    _selected=true;
                    ShowToolbar();
                    Invalidate();
                    return true;
                }
            }
            if (_selected && _textBox == null && !GestureBusy)
            {
                if ((keyData == Keys.G || keyData==(Keys.Shift|Keys.G)) && mask==null && !_returnPng && applyEdit == null) { BeginRecording(keyData!=Keys.G); return true; }
                if (keyData == Keys.L && mask==null && !_returnPng && applyEdit == null) { BeginScroll(); return true; }
                if (keyData == (Keys.Shift | Keys.C)) { Recognize(false); return true; }
                if (keyData == (Keys.Control | Keys.Shift | Keys.C)) { Recognize(true); return true; }
                if (applyEdit != null && keyData == Keys.Space) { PinSelection(); return true; }
                if (LivePin!=null && keyData==(Keys.Control|Keys.Shift|Keys.T)) { StartLivePin(); return true; }
                if (Pin != null && keyData == (Keys.Control | Keys.T)) { PinSelection(); return true; }
                if (keyData == (Keys.Control | Keys.C)) { CopyAndQuit(true); return true; }
                Keys key = keyData & Keys.KeyCode;
                int step = (keyData & Keys.Shift) != 0 ? 10 : 1;
                int dx = key==Keys.Left ? -step : key==Keys.Right ? step : 0;
                int dy = key==Keys.Up ? -step : key==Keys.Down ? step : 0;
                if (_active!=null && _dragHandle<0 && (dx!=0||dy!=0) && (keyData & (Keys.Control|Keys.Alt))==0)
                {
                    ShapeBase old=_active.Snapshot();
                    Frame frame=Frame.FromRect(_active.GetFrame());
                    _active.BeginTransform();
                    _active.Transform(frame,frame.Offset(dx,dy),_ctx);
                    _active.Commit(_ctx);
                    Record(_shapes.IndexOf(_active),old,_active);
                    Invalidate();
                    return true;
                }
                if ((dx!=0 || dy!=0) && (keyData & (Keys.Control | Keys.Alt))==0)
                {
                    if (applyEdit != null || mask!=null) return true;
                    Rectangle before=_sel;
                    _sel = AdjustCrop(_sel,_vs,16,dx,dy);
                    RecordCrop(before);
                    LayoutToolbar();
                    Invalidate();
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg,keyData);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && !Disposing && !IsDisposed && selectingMask == SelectionMode.Rectangle)
            {
                _rightPending = false;
                if (GestureBusy) CancelGesture();
            }
        }

        void CancelGesture()
        {
            if (draggingText) ClearImageSelection();
            if (_selecting) { _selecting = false; _sel = Rectangle.Empty; }
            if (_drawing != null) { _drawing.DisposeResources(); _drawing = null; }
            if (_dragHandle >= 0)
            {
                if (_beforeDrag != null)
                {
                    int i = _shapes.IndexOf(_active);
                    _active.DisposeResources();
                    _shapes[i] = _active = _beforeDrag;
                    _active.Commit(_ctx);
                }
                _dragHandle = ShapeDragger.None;
                _beforeDrag = _hover = null;
                _dragFramePaint = Rectangle.Empty;
            }
            if (_cropGrip != 0)
            {
                _sel = _cropStart;
                _cropGrip = 0;
                _toolbar.Show();
                ScanSelection();
                LayoutToolbar();
            }
            Capture = false;
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if(_textBox!=null)return;
            if (GestureBusy)
            {
                if (e.KeyCode == Keys.Escape) CancelGesture();
                return;
            }
            if (e.KeyCode == Keys.Escape)
            {
                if (textStart>=0) { ClearImageSelection(); return; }
                if (_active!=null) { ClearSelection(); return; }
                if (CanFallBackToDrag()) { EnterDragMode(); Invalidate(); return; }
                if (_selected) { RequestDiscard(false); return; }
                Quit();
            }
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Return)
            {
                if (_textBox != null) return;
                if (_selected) CopyAndQuit();
            }
            else if (e.Control && e.KeyCode == Keys.Z && e.Shift) Redo();
            else if (e.Control && e.KeyCode == Keys.Z) Undo();
            else if (e.Control && e.KeyCode == Keys.Y) Redo();
            else if (e.Control && e.KeyCode == Keys.S)
            {
                if (!_selected || GestureBusy) return;
                e.SuppressKeyPress = true;
                if (e.Shift) QuickSave();
                else SaveToFile();
            }
            else if (e.KeyCode == Keys.Delete)
            {
                ShapeBase target = _active;
                if (target != null)
                {
                    Record(_shapes.IndexOf(target),target.Snapshot(),null);
                    target.DisposeResources();
                    _shapes.Remove(target);
                    if (target == _hover) _hover = null;
                    ClearSelection();
                    Cursor = Cursors.Cross;
                    Invalidate();
                }
            }
            else if (!_selected && e.Control && e.KeyCode == Keys.H)
            {
                Color c = GetPixelAt(_curPt);
                CopyPickerValue("#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"));
            }
            else if (!_selected && e.Control && e.KeyCode == Keys.R)
            {
                Color c = GetPixelAt(_curPt);
                CopyPickerValue("rgb(" + c.R + "," + c.G + "," + c.B + ")");
            }
            else if (!_selected && e.Control && e.KeyCode == Keys.K)
            {
                Color c = GetPixelAt(_curPt);
                CopyPickerValue("cmyk(" + CmykText(c) + ")");
            }
            else if (!_selected && e.Control && e.KeyCode == Keys.P)
            {
                CopyPickerValue(_curPt.X + "," + _curPt.Y);
            }
        }

        internal static string CmykText(Color c)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double k = 1.0 - Math.Max(r, Math.Max(g, b));
            if (k >= 1.0) return "0,0,0,100";
            double cm = (1.0 - r - k) / (1.0 - k);
            double mm = (1.0 - g - k) / (1.0 - k);
            double ym = (1.0 - b - k) / (1.0 - k);
            return Math.Round(cm * 100) + "," + Math.Round(mm * 100) + "," +
                   Math.Round(ym * 100) + "," + Math.Round(k * 100);
        }

        void CopyPickerValue(string text)
        {
            try
            {
                var data=new DataObject();
                data.SetText(text,TextDataFormat.UnicodeText);
                Clipboard.SetDataObject(data,true,3,20);
            }
            catch(System.Runtime.InteropServices.ExternalException)
            {
                InlineHint("剪贴板正忙，请重试取色或复制坐标");
                return;
            }
            Quit();
        }

        void StartTextInput(Point screenPt)
        {
            if (_textBox != null) CommitText();

            _textBox = new AnnotationInput();
            _textBox.Multiline = true;
            _textBox.AcceptsReturn = true;
            _textBox.WordWrap = false;
            SyncTextBoxStyle();
            _textBox.BackColor = Color.White;
            _textBox.BorderStyle = BorderStyle.None;
            _textBox.Location = ToLocal(screenPt);
            _textBox.KeyDown += TextBoxKeyDown;
            _textBox.TextChanged += TextBoxTextChanged;
            _textBox.AcceptsTab = true;
            Controls.Add(_textBox);
            LayoutTextBox();
            _textBox.Focus();
        }

        static Size MeasureTextSize(string text, Font font)
        {
            return TextRenderer.MeasureText(string.IsNullOrEmpty(text) ? " " : text, font);
        }

        void LayoutTextBox()
        {
            if (_textBox == null) return;
            int pad = Math.Max(1, (int)Math.Round(2f * IconFont.Scale));
            Size sz = MeasureTextSize(_textBox.Text, _textBox.Font);
            int w = Math.Max(sz.Width, _textBox.Font.Height) + pad * 2;
            int maxW = ClientSize.Width - _textBox.Left;
            if (maxW > 0 && w > maxW) w = maxW;
            _textBox.Size = new Size(w, sz.Height + pad * 2);
        }

        void TextBoxTextChanged(object sender, EventArgs e)
        {
            LayoutTextBox();
        }

        void SyncTextBoxStyle()
        {
            if (_textBox == null) return;
            if (_textFont != null) _textFont.Dispose();
            _textFont = new Font("Microsoft YaHei", _fontSize * IconFont.Scale,
                (_bold ? FontStyle.Bold : FontStyle.Regular) | (_italic ? FontStyle.Italic : FontStyle.Regular),
                GraphicsUnit.Pixel);
            _textBox.Font = _textFont;
            _textBox.ForeColor = _color;
            LayoutTextBox();
        }

        void TextBoxKeyDown(object sender, KeyEventArgs e)
        {
            if (_textBox == null || _textBox.Composing) return;
            if(e.KeyCode==Keys.Enter&&!e.Shift){
                e.Handled=e.SuppressKeyPress=true;
                CommitText();
                if(e.Control)CopyAndQuit();
                return;
            }
            if (e.KeyCode == Keys.Tab)
            {
                _textBox.SelectedText = "    ";
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            if (e.KeyCode == Keys.Escape)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                CancelText();
                return;
            }
            e.Handled = false;
        }

        void CancelText()
        {
            if (_textBox==null) return;
            var input=_textBox;
            _textBox=null;
            if (_beforeText!=null)
            {
                _shapes.Insert(Math.Min(_textIndex,_shapes.Count),_beforeText);
                if (IsDragMode) _active=_beforeText;
                _beforeText=null;
            }
            Controls.Remove(input);
            input.Dispose();
            Focus();
            Invalidate();
        }

        ShapeText BuildTextShape(TextBox tb)
        {
            return new ShapeText
            {
                Position = new Point(tb.Location.X + _vs.Left, tb.Location.Y + _vs.Top),
                Text = tb.Text,
                Color = _color,
                FontSize = _fontSize,
                Bold = _bold,
                Italic = _italic
            };
        }

        void CommitText()
        {
            if (_textBox == null || _committingText) return;
            _committingText = true;
            TextBox tb = _textBox;
            _textBox = null;
            try
            {
                if (!string.IsNullOrEmpty(tb.Text))
                {
                    ShapeText s = BuildTextShape(tb);
                    if (_beforeText != null) s.Id = _beforeText.Id;
                    s.Commit(_ctx);
                    int at=_beforeText==null?_shapes.Count:_textIndex;
                    Record(at,_beforeText,s);
                    _shapes.Insert(at,s);
                    if(IsDragMode)_active=s;
                }
                if(string.IsNullOrEmpty(tb.Text)&&_beforeText!=null)Record(_textIndex,_beforeText,null);
                _beforeText=null;
                Controls.Remove(tb);
                tb.Dispose();
            }
            finally
            {
                _textBox = null;
                _committingText = false;
            }
            Invalidate();
            Focus();
        }

        static readonly Color[] Palette = new Color[]
        {
            Color.FromArgb(0xF4, 0x43, 0x43), Color.FromArgb(0xD4, 0x88, 0x06),
            Color.FromArgb(0x38, 0x9E, 0x0D), Color.FromArgb(0x13, 0xC2, 0xC2),
            Color.FromArgb(0x09, 0x58, 0xD9), Color.FromArgb(0x72, 0x2E, 0xD1),
            Color.FromArgb(0xEB, 0x2F, 0x96), Color.FromArgb(0x00, 0x00, 0x00),
            Color.FromArgb(0xFF, 0xFF, 0xFF)
        };

        void ShowToolbar()
        {
            if (_toolbar != null) { Controls.Remove(_toolbar); _toolbar.Dispose(); _toolbar = null; }
            if (_tip != null) { _tip.Dispose(); _tip = null; }
            _tip = new ToolTip { InitialDelay = 500, ReshowDelay = 160 };

            IconFont.ToolbarScale=Native.ToolbarDpi(Screen.FromRectangle(_sel).Bounds);
            _toolbar = new ToolbarPanel();
            _toolbar.BackColor = Theme.Bg;
            _toolbar.BorderStyle = BorderStyle.None;
            _toolbar.Paint += ToolbarPaint;

            BuildMainBar();
            BuildSubBar(true);
            LayoutToolbar();
            Controls.Add(_toolbar);
            _toolbar.BringToFront();
            ScheduleRecipe();
            ScanSelection();
            Focus();
        }

        Point? toolbarAnchor;

        Control ToolbarGrip(int size)
        {
            var grip = new Panel { Width = size / 2, Height = size, Margin = Padding.Empty,
                Cursor = Cursors.SizeAll, AccessibleName = "移动工具栏" };
            _tip.SetToolTip(grip, "拖动工具栏，双击恢复自动定位");
            grip.Paint += delegate(object sender, PaintEventArgs e) {
                int d = Math.Max(2, size / 12);
                using (var brush = new SolidBrush(Theme.DisabledIcon))
                    for (int i = -1; i <= 1; i++)
                        for (int j = 0; j < 2; j++)
                            e.Graphics.FillEllipse(brush, grip.Width/2 + (2*j-1)*d - d/2,
                                size/2 + i*3*d - d/2, d, d);
            };
            Point start = Point.Empty, origin = Point.Empty;
            bool dragging = false;
            grip.MouseDown += delegate(object sender, MouseEventArgs e) {
                if (e.Button != MouseButtons.Left) return;
                if (e.Clicks > 1) { toolbarAnchor = null; LayoutToolbar(); return; }
                start = MousePosition;
                origin = new Point(_toolbar.Left, _toolbar.Top + _mainBar.Top - 2);
                dragging = grip.Capture = true;
            };
            grip.MouseMove += delegate {
                if (!dragging) return;
                Point now = MousePosition;
                toolbarAnchor = new Point(origin.X + now.X - start.X, origin.Y + now.Y - start.Y);
                LayoutToolbar();
            };
            grip.MouseCaptureChanged += delegate { if (!grip.Capture) dragging = false; };
            grip.MouseUp += delegate { dragging = grip.Capture = false; };
            return grip;
        }

        void BuildMainBar()
        {
            int bs = (int)Math.Round(32f * IconFont.ToolbarScale);

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.FlowDirection = FlowDirection.LeftToRight;
            bar.WrapContents = false;
            bar.AutoSize = true;
            bar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            bar.BackColor = Theme.Bg;
            bar.Padding = new Padding(5);
            bar.Controls.Add(ToolbarGrip(bs));

            ToolKind[] kinds = Tools;
            Symbol[] icons = { Symbol.Move, Symbol.Rect, Symbol.Ellipse, Symbol.Arrow, Symbol.Number,
                               Symbol.Pencil, Symbol.Text, Symbol.Mosaic, Symbol.Eraser, Symbol.Highlight, Symbol.Spotlight, Symbol.Magnify };
            string[] names = new string[] { "拖动", "矩形", "椭圆", "箭头", "编号", "线条", "文字", "马赛克", "擦除", "荧光笔", "聚光灯", "局部放大 · 拖动模式下按 Ctrl 拖动取样点" };

            _toolBtns = new List<IconButton>();
            for (int i = 0; i < kinds.Length; i++)
            {
                ToolKind k = kinds[i];
                IconButton b = new IconButton(icons[i], names[i]);
                b.Selected = (_toolActive && _pointerTool == k);
                b.Click += delegate
                {
                    if(GestureBusy)return;
                    if (k != ToolKind.Drag && _toolActive && _pointerTool == k)
                    {
                        _toolActive = false;
                    _active=null;Invalidate();
                        foreach (IconButton t in _toolBtns) { t.Selected = false; t.Invalidate(); }
                        BuildSubBar(true);
                        LayoutToolbar();
                        return;
                    }
                    ApplyTool(k, b);
                };
                _tip.SetToolTip(b, k == ToolKind.Drag ? "拖动选区或标注\n方向键微调，Shift 加速" : k==ToolKind.Number?"编号 · 单击放置，从目标拖出引导线":names[i]);
                _toolBtns.Add(b);
                bar.Controls.Add(b);
            }
            bar.Controls.Add(MakeSeparator(bs));



            bar.Controls.Add(_undoButton=MakeActionButton(Symbol.Undo, "撤销 (Ctrl+Z)", delegate { Undo(); }));
            bar.Controls.Add(_redoButton=MakeActionButton(Symbol.Redo, "重做 (Ctrl+Y)", delegate { Redo(); }));
            bar.Controls.Add(MakeSeparator(bs));
            if (mask==null && !_returnPng && applyEdit == null) bar.Controls.Add(MakeActionButton(Symbol.Record, "录屏 (G)\n快速录制 MP4 (Shift+G)", delegate { BeginRecording((ModifierKeys&Keys.Shift)!=0); }));
            if (mask==null && !_returnPng && applyEdit == null) bar.Controls.Add(MakeActionButton(Symbol.Scroll, "纵向长截图 (L)\nShift + 单击横向截取 · 原标注单独保留", delegate { BeginScroll(); }));
            bar.Controls.Add(MakeActionButton(Symbol.Redact, "敏感内容遮挡", delegate {
                using (var image=RenderResult())
                using (var dialog=new RedactionWindow(image)) dialog.ShowDialog(this);
            }));
            bar.Controls.Add(MakeActionButton(Symbol.Barcode, "识别二维码或条码", delegate {
                ScanCodes();
            }));
            bar.Controls.Add(MakeActionButton(Symbol.Ocr, "文字识别 (Shift+C)\n识别并复制退出 (Ctrl+Shift+C)", delegate { Recognize(false); }));
            bar.Controls.Add(MakeSeparator(bs));
            if (Pin != null) bar.Controls.Add(MakeActionButton(Symbol.Pin, "贴图 (Ctrl+T)"+(LivePin==null?"":"\n实时贴图 (Ctrl+Shift+T)"), delegate { if(LivePin!=null && (ModifierKeys&Keys.Shift)!=0)StartLivePin(); else PinSelection(); }));
            bool primaryQuick=SaveOptions.Read(_folder).PrimaryQuick;
            bar.Controls.Add(MakeActionButton(Symbol.Save, primaryQuick?"快速保存 (Ctrl+Shift+S)\n保存为… (Ctrl+S)":"保存为… (Ctrl+S)\n快速保存 (Ctrl+Shift+S)",
                delegate { if(SaveOptions.Read(_folder).PrimaryQuick)QuickSave(); else SaveToFile(); }));
            if (_returnPng)
            {
                IconButton copy = MakeActionButton(Symbol.Copy, "仅复制到剪贴板 (Ctrl+C)", delegate { CopyAndQuit(true); });
                bar.Controls.Add(copy);
            }
            bar.Controls.Add(MakeActionButton(Symbol.Close, "退出截图", delegate { RequestDiscard(true); }));
            IconButton done = MakeActionButton(Symbol.Done, applyEdit != null ? "应用标注 (Enter)" : _returnPng ? "插入聊天 (Enter / 双击)" : "复制到剪贴板 (Enter / 双击)", delegate { if (textStart>=0) CopyImageText(); else CopyAndQuit(); });
            textAction=done;
            done.Primary = true;
            done.Text = applyEdit != null ? "应用" : _returnPng ? "插入" : "复制";
            if (Recipe!=null)
            {
                done.Text="执行";
                done.AccessibleName=Recipe.Name+" · "+Recipe.Summary();
                _tip.SetToolTip(done,done.AccessibleName);
            }
            done.Width = bs * 2;
            bar.Controls.Add(done);

            bar.PerformLayout();
            _mainBar = bar;
            HistoryButtons();
            _toolbar.Controls.Add(bar);
        }

        // _tool drives the property panel. Selecting an object must not change pointer mode.
        ToolKind _pointerTool=ToolKind.Drag;
        bool IsDragMode { get { return _toolActive && _pointerTool==ToolKind.Drag; } }
        bool DrawingMode { get { return _toolActive && !IsDragMode; } }
        bool GestureBusy { get { return draggingText || _drawing!=null || _dragHandle>=0 || _cropGrip!=0 || _selecting; } }
        void ClearSelection()
        {
            _active=_hover=null;
            if(IsDragMode && _tool!=ToolKind.Drag)EnterDragMode();
            Invalidate();
        }

        bool CanFallBackToDrag() { return _selected && DrawingMode; }

        void ApplyTool(ToolKind k, IconButton btn)
        {
            ClearImageSelection();
            if(GestureBusy)return;
            if(_textBox!=null)CommitText();
            _pointerTool=_tool = k;
            _toolActive = true;
            _active=_hover=null;RestoreTool();Invalidate();
            if (_toolBtns != null) foreach (IconButton t in _toolBtns) { t.Selected = (t == btn); t.Invalidate(); }
            Cursor = k == ToolKind.Drag ? Cursors.Default : Cursors.Cross;
            RefreshSubBar(true);
        }

        void EnterDragMode()
        {
            if (_toolBtns == null || _toolBtns.Count == 0) { _pointerTool=_tool = ToolKind.Drag; _toolActive = true; return; }
            ApplyTool(ToolKind.Drag, _toolBtns[0]);
        }

        ContextMenuStrip DiscardMenu(bool exit)
        {
            var menu = new ContextMenuStrip { ShowImageMargin = false, BackColor = Theme.Bg, ForeColor = Theme.Icon };
            menu.Items.Add("继续编辑", null, delegate { Focus(); });
            menu.Items.Add(exit ? "放弃修改并退出" : "清除标注并重新框选", null, delegate {
                if (exit) Quit();
                else BackToViewing();
            });
            return menu;
        }

        void RequestDiscard(bool exit)
        {
            if (!HasAnnotationChanges)
            {
                if (exit) Quit();
                else BackToViewing();
                return;
            }
            var menu = DiscardMenu(exit || applyEdit != null);
            menu.Closed += delegate { if (IsHandleCreated) BeginInvoke(new Action(menu.Dispose)); };
            menu.Show(this, PointToClient(MousePosition));
        }

        void BackToViewing()
        {
            StopScan();
            ResetMask();
            if (applyEdit != null) { Quit(); return; }
            if (_textBox != null) CommitText();
            DisposeShapes();
            _past.Clear();_future.Clear();
            _active = null;
            _hover = null;
            _drawing = null;
            _dragHandle = ShapeDragger.None;
            _dragFramePaint = Rectangle.Empty;
            _selected = false;
            _candidate=WindowAt(_curPt);
            _selecting = false;
            _sel = Rectangle.Empty;
            _toolActive = false;
            HideToolbar();
            Cursor = Cursors.Cross;
            Invalidate();
        }

        void HideToolbar()
        {
            toolbarAnchor = null;
            _toolBtns = null;
            _colorCells = null;
            _subBar = null;
            if (_toolbar != null) { Controls.Remove(_toolbar); _toolbar.Dispose(); _toolbar = null; }
            if (_tip != null) { _tip.Dispose(); _tip = null; }
        }

        void RefreshSubBar(bool toolChanged)
        {
            if (InvokeRequired) { BeginInvoke(new Action<bool>(RefreshSubBar), toolChanged); return; }
            BuildSubBar(toolChanged);
            LayoutToolbar();
        }

        void BuildSubBar(bool toolChanged)
        {
            if(draggingSlider!=null)draggingSlider.Finish(false);
            if (_subBar != null) { _toolbar.Controls.Remove(_subBar); _subBar.Dispose(); _subBar = null; }

            FlowLayoutPanel bar = new FlowLayoutPanel();
            bar.FlowDirection = FlowDirection.LeftToRight;
            bar.WrapContents = false;
            bar.AutoSize = true;
            bar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            bar.BackColor = Theme.Bg;
            bar.Padding = new Padding(2);
            if(_toolActive && _tool!=ToolKind.Drag && _tool!=ToolKind.Mosaic && _tool!=ToolKind.Eraser)
            {
                string[] colorNames = new string[] { "红", "黄", "绿", "青", "蓝", "紫", "粉", "黑", "白" };
                _colorCells = new List<ColorCell>();
                for (int i = 0; i < Palette.Length; i++)
                {
                    Color c = Palette[i];
                    ColorCell cell = new ColorCell(c);
                    cell.Selected = (_color.ToArgb() == c.ToArgb());
                    cell.Clicked += delegate
                    {
                        _color = c;
                        ApplyStyleChange();
                        foreach (ColorCell t in _colorCells) { t.Selected = (t == cell); t.Invalidate(); }
                    };
                    _tip.SetToolTip(cell, colorNames[i]);
                    _colorCells.Add(cell);
                    bar.Controls.Add(cell);
                }
                bar.Controls.Add(MakeSeparator((int)Math.Round(28f * IconFont.ToolbarScale)));
            }

            if (_toolActive)
            {
                switch (_tool)
                {
                    case ToolKind.Rect:
                        AddFillToggle(bar, "填充", Symbol.SolidRect);
                        if (!_filled) AddSlider(bar, 16f, 1f, _strokeWidth, delegate (float v) { _strokeWidth = (int)Math.Round(v); });
                        break;

                    case ToolKind.Ellipse:
                        AddFillToggle(bar, "填充", Symbol.SolidEllipse);
                        if (!_filled) AddSlider(bar, 16f, 1f, _strokeWidth, delegate (float v) { _strokeWidth = (int)Math.Round(v); });
                        break;

                    case ToolKind.Arrow:
                        var styles=new ComboBox { Width=(int)(100*IconFont.ToolbarScale),
                            DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,AccessibleName="箭头样式" };
                        styles.Items.AddRange(new object[]{"实心箭头","开口箭头","双头箭头","直线","尺寸线","曲线箭头"});
                        styles.SelectedIndex=arrowMode==ArrowMode.Single?(_filled?0:1):(int)arrowMode+1;
                        styles.SelectionChangeCommitted+=delegate {
                            _filled=styles.SelectedIndex!=1;
                            arrowMode=(ArrowMode)Math.Max(0,styles.SelectedIndex-1);
                            ApplyStyleChange();
                            Focus();
                        };
                        bar.Controls.Add(styles);
                        var selected=_active as ShapeArrow;
                        if(selected!=null)
                        {
                            var labelButton=new Button { Text="说明",AutoSize=true,FlatStyle=FlatStyle.Flat,
                                BackColor=Theme.HoverBg,ForeColor=Theme.Icon };
                            labelButton.FlatAppearance.BorderSize=0;
                            labelButton.Click+=delegate { EditCaption(selected); };
                            bar.Controls.Add(labelButton);
                        }
                        AddSlider(bar, 60f, 3f, _arrowSize, delegate (float v) { _arrowSize = (int)Math.Round(v); });
                        break;

                    case ToolKind.Number:
                        AddFillToggle(bar, "填充", Symbol.SolidEllipse);
                        AddSlider(bar,96f,6f,_numberRadius,delegate(float v){ _numberRadius=v; });
                        break;

                    case ToolKind.Magnify:
                        var factor=new NumericUpDown { Minimum=2,Maximum=8,Value=magnification,Width=54 };
                        factor.ValueChanged+=delegate { magnification=(int)factor.Value; ApplyStyleChange(); };
                        _tip.SetToolTip(factor,"放大倍数");
                        bar.Controls.Add(factor);
                        AddFillToggle(bar,"显示连线",Symbol.Arrow,connectLens,delegate { connectLens=!connectLens; });
                        AddFillToggle(bar,"包含前面的标注",Symbol.Copy,lensLayers,delegate { lensLayers=!lensLayers; });
                        AddSlider(bar,16f,1f,_strokeWidth,delegate(float v) { _strokeWidth=(int)Math.Round(v); });
                        break;
                    case ToolKind.Spotlight:
                        AddSlider(bar,16f,1f,_strokeWidth,delegate(float v) { _strokeWidth=(int)Math.Round(v); });
                        break;
                    case ToolKind.Highlight:
                        AddSlider(bar,60f,2f,_brushWidth,delegate(float v) { _brushWidth=(int)Math.Round(v); });
                        break;
                    case ToolKind.Line:
                        AddFillToggle(bar, "半透明", Symbol.Opacity, _semiTransparent, delegate { _semiTransparent = !_semiTransparent; });
                        AddSlider(bar, 60f, 1f, _brushWidth, delegate (float v) { _brushWidth = (int)Math.Round(v); });
                        break;

                    case ToolKind.Text:
                        AddTextToggle(bar, Symbol.Bold, _bold, delegate { _bold = !_bold; });
                        AddTextToggle(bar, Symbol.Italic, _italic, delegate { _italic = !_italic; });
                        AddSlider(bar, 66f, 16f, _fontSize, delegate (float v) { _fontSize = (int)Math.Round(v); });
                        break;

                    case ToolKind.Eraser:
                        if(!IsDragMode){
                            AddFillToggle(bar,"笔刷擦除 · 滚轮调整大小",Symbol.Eraser,BrushErasing,delegate{_objectErase=_rectMode=false;Invalidate();});
                            AddFillToggle(bar,"矩形擦除",Symbol.Rect,_rectMode,delegate{_objectErase=false;_rectMode=true;Invalidate();});
                            AddFillToggle(bar,"单击擦除整条标注",Symbol.ObjectErase,_objectErase,delegate{_objectErase=true;_rectMode=false;Invalidate();});
                        }
                        if(!_rectMode && !_objectErase)AddSlider(bar,96f,2f,_eraseWidth,delegate(float v){
                            RefreshRing(_curPt);
                            _eraseWidth=(int)Math.Round(v);
                            RefreshRing(_curPt);
                        });
                        break;
                    case ToolKind.Mosaic:
                        if(!IsDragMode)AddFillToggle(bar, "矩形", Symbol.SolidRect, _rectMode, delegate { _active=_hover=null; _rectMode = !_rectMode; Invalidate(); });
                        AddSlider(bar, 86f, 26f, _mosaicBrush, delegate (float v) { _mosaicBrush = (int)Math.Round(v); });
                        break;
                }
            }

            bar.PerformLayout();
            if (bar.Controls.Count == 0) { bar.Dispose(); _subBar = null; return; }
            _subBar = bar;

            _toolbar.Controls.Add(bar);
            SyncTextBoxStyle();
        }

        void AddFillToggle(FlowLayoutPanel bar, string label, Symbol glyph)
        {
            AddFillToggle(bar, label, glyph, _filled, delegate { _filled = !_filled; });
        }

        void AddFillToggle(FlowLayoutPanel bar, string label, Symbol glyph, bool state, Action toggle)
        {
            FillButton fb = new FillButton(state, label, glyph);
            fb.Click += delegate { toggle(); ApplyStyleChange(); RefreshSubBar(false); };
            _tip.SetToolTip(fb, label);
            bar.Controls.Add(fb);
        }

        void AddTextToggle(FlowLayoutPanel bar, Symbol glyph, bool state, Action toggle)
        {
            TextToggleButton tb = new TextToggleButton(state, glyph, glyph == Symbol.Bold ? "粗体" : "斜体");
            tb.Click += delegate { toggle(); ApplyStyleChange(); RefreshSubBar(false); };
            _tip.SetToolTip(tb, glyph == Symbol.Bold ? "粗体" : "斜体");
            bar.Controls.Add(tb);
        }

        void AddSlider(FlowLayoutPanel bar, float max, float min, float val, Action<float> changed)
        {
            ToolSlider sl = new ToolSlider(max, min, val);
            BrushPreview preview = new BrushPreview(val * IconFont.ToolbarScale);
            sl.ValueChanged += delegate
            {
                changed(sl.Val);
                ApplyStyleChange(draggingSlider==sl);
                preview.SetValue(sl.Val * IconFont.ToolbarScale);
            };
            ShapeBase original=null, target=null;
            sl.Started+=delegate {
                draggingSlider=sl;
                target=_active;
                original=target==null?null:target.Snapshot();
            };
            sl.Finished+=delegate(bool commit) {
                draggingSlider=null;
                if(commit)
                {
                    RememberTool();
                    if(target!=null && target==_active)Record(_shapes.IndexOf(target),original,target);
                }
                original=target=null;
            };
            preview.Kind=_tool;
            preview.Filled=_filled;
            preview.Ink=delegate{return _color;};
            _tip.SetToolTip(sl, _tool==ToolKind.Number?"编号半径 · 拖动或滚轮调节":_tool==ToolKind.Mosaic?"马赛克颗粒和笔宽":"拖动或滚轮调节");
            bar.Controls.Add(sl);
            bar.Controls.Add(preview);
        }

        IconButton MakeActionButton(Symbol glyph, string tip, EventHandler action)
        {
            IconButton b = new IconButton(glyph, tip);
            b.Click += delegate { action(b, EventArgs.Empty); };
            _tip.SetToolTip(b, tip);
            return b;
        }

        Control MakeSeparator(int btnSize)
        {
            Panel p = new Panel();
            p.Width = 1;
            p.Height = (int)Math.Round(20f * IconFont.ToolbarScale);
            p.BackColor = Theme.Splitter;
            p.Margin = new Padding(4, Math.Max(0, (btnSize - p.Height) / 2), 4, 0);
            return p;
        }

        void ToolbarPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            int w = _toolbar.Width, h = _toolbar.Height;
            g.Clear(Theme.Bg);

            using (Pen p = new Pen(Theme.Splitter, Math.Max(1f, IconFont.ToolbarScale)))
            {
                g.DrawRectangle(p, 0, 0, w - 1, h - 1);
                if (_subBar == null) return;

                float y=_subBar.Top<_mainBar.Top?_mainBar.Top-2:_subBar.Top-2;
                g.DrawLine(p,4,y,w-4,y);
            }
        }

        internal static Rectangle ClampToolbar(Rectangle monitor,Rectangle bar)
        {
            bar.X=Math.Max(monitor.Left+8,Math.Min(bar.X,monitor.Right-bar.Width-8));
            bar.Y=Math.Max(monitor.Top+8,Math.Min(bar.Y,monitor.Bottom-bar.Height-8));
            return bar;
        }

        void LayoutToolbar()
        {
            if (_toolbar == null || _mainBar == null) return;

            Rectangle monitor = Screen.FromRectangle(_sel).Bounds;
            if(IconFont.ToolbarScale!=Native.ToolbarDpi(monitor)){ShowToolbar();return;}
            monitor.Intersect(_vs);
            monitor.Offset(-_vs.Left,-_vs.Top);
            int maxWidth=Math.Max(96,monitor.Width-20);
            _mainBar.MaximumSize=new Size(maxWidth,0);
            _mainBar.WrapContents=true;
            _mainBar.PerformLayout();
            int w=_mainBar.Width+4, mainH=_mainBar.Height;
            int extra=0;
            if(_subBar!=null){
                _subBar.MaximumSize=new Size(w-4,0);
                _subBar.WrapContents=true;
                _subBar.PerformLayout();
                extra=_subBar.Height+3;
            }
            int h=mainH+extra+4;
            int reserve=mainH+4+(int)Math.Ceiling(46*IconFont.ToolbarScale);
            int below=_sel.Bottom-_vs.Top+8, above=_sel.Top-_vs.Top-8;
            int bottomSpace = monitor.Bottom - 8 - below, topSpace = above - monitor.Top - 8;
            bool flip = bottomSpace < Math.Max(reserve,h) && topSpace > bottomSpace;
            int top=flip?above-h:below;
            int left=_sel.Right-_vs.Left-w;
            if (toolbarAnchor.HasValue)
            {
                Point anchor = toolbarAnchor.Value;
                left = anchor.X;
                flip = anchor.Y + h > monitor.Bottom - 8;
                top = anchor.Y - (flip ? extra : 0);
            }
            _toolbar.SuspendLayout();
            _toolbar.Bounds=ClampToolbar(monitor,new Rectangle(left,top,w,h));
            _mainBar.Location=new Point(2,2+(flip?extra:0));
            if(_subBar!=null)_subBar.Location=new Point(Math.Max(2,(w-_subBar.Width)/2),flip?2:mainH+5);
            _toolbar.ResumeLayout();
            _toolbar.Invalidate();
            Invalidate();
        }

        void PaintLayers(Graphics g,bool preview)
        {
            _ctx.Selection=_sel;
            _ctx.Mask=mask;
            var drawing=preview?_drawing:null;
            bool spotlight=drawing is ShapeSpotlight;
            foreach (ShapeBase layer in _shapes)
            {
                if (layer is ShapeSpotlight) { spotlight=true; continue; }
                if (!preview && layer is ShapeMosaic) layer.Commit(_ctx);
                layer.Paint(g,_ctx);
            }
            if (drawing!=null && !(drawing is ShapeSpotlight)) drawing.Paint(g,_ctx);
            if (!spotlight) return;
            var saved=g.Save();
            foreach (var layer in _shapes)
                if (layer is ShapeSpotlight) g.ExcludeClip(layer.GetBounds());
            if (drawing is ShapeSpotlight) g.ExcludeClip(drawing.GetBounds());
            using (var dim=new SolidBrush(Color.FromArgb(145,0,0,0))) g.FillRectangle(dim,_sel);
            g.Restore(saved);
            foreach (var layer in _shapes)
                if (layer is ShapeSpotlight) layer.Paint(g,_ctx);
            if (drawing is ShapeSpotlight) drawing.Paint(g,_ctx);
        }

        Bitmap RenderResult()
        {
            Bitmap bmp = new Bitmap(_sel.Width, _sel.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                Rectangle src = new Rectangle(_sel.X - _vs.Left, _sel.Y - _vs.Top, _sel.Width, _sel.Height);
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(_screen, new Rectangle(0, 0, bmp.Width, bmp.Height), src, GraphicsUnit.Pixel);
                g.InterpolationMode = InterpolationMode.Default;
                g.PixelOffsetMode=PixelOffsetMode.Default;
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TranslateTransform(-_sel.X, -_sel.Y);
                PaintLayers(g,false);
                if (_textBox != null) BuildTextShape(_textBox).Paint(g, _ctx);
                g.ResetTransform();
            }
            return ApplyMask(bmp);
        }

        void Recognize(bool quick)
        {
            using (var image = RenderResult())
            {
                bool recognized;
                bool copied=OcrWindow.ShowResult(this,image,quick,out recognized);
                if (recognized && Archive!=null) Archive.Enqueue(image,"OCR",History!=null && History.Sensitive);
                if (copied && quick) Quit();
            }
        }

        internal AutoArchive Archive;
        internal HistoryStore History;
        internal HistoryEntry HistoryParent;
        internal Action HistoryFailed;

        internal void RecordOutput(Bitmap image, string action, string path)
        {
            if (Archive!=null) Archive.Enqueue(image,action,History!=null && History.Sensitive);
            if (History == null || !History.CanRecord) return;
            try
            {
                Rectangle crop = _sel;
                crop.Offset(-_vs.Left, -_vs.Top);
                var ready=History.Options.IndexText ? ReadyText() : null;
                string recognized=ready==null ? null : string.Join("\n",ready.ConvertAll(line=>line.Text));
                bool editable = History.Options.Editable && _shapes.Count > 0 && _textBox == null;
                using (var snapshot = new PinDocument((Bitmap)image.Clone(), _sel,
                    editable ? ApplyMask(_screen.Clone(crop, _screen.PixelFormat)) : null, editable ? _shapes : null))
                    History.Record(snapshot, HistoryParent==null ? action : "编辑 · "+action, path,
                        HistoryParent==null ? CaptureRegion.Create(_sel) : null, HistoryParent, recognized);
            }
            catch { if (HistoryFailed != null) HistoryFailed(); }
        }

        void CopyAndQuit(bool clipboardOnly = false)
        {
            if (Recipe!=null && !clipboardOnly) { RunRecipe(); return; }
            if (applyEdit != null && !clipboardOnly) { PinSelection(); return; }
            if (_textBox!=null) CommitText();
            using (Bitmap bmp = RenderResult())
            {
                if (_returnPng && !clipboardOnly)
                {
                    using (var encoded = new System.IO.MemoryStream())
                    using (var output = Console.OpenStandardOutput())
                    {
                        bmp.Save(encoded, ImageFormat.Png);
                        encoded.WriteTo(output);
                    }
                }
                else if (!ClipboardImage.Set(bmp, Handle))
                {
                    InlineHint("复制失败，按 Enter 重试或 Ctrl+S 另存为");
                    return;
                }
                else RecordOutput(bmp, "复制", null);
            }
            Quit();
        }

        void QuickSave()
        {
            try
            {
                string path;
                using (var bmp = RenderResult())
                {
                    path = ImageFiles.QuickSave(bmp, _folder, DateTime.Now);
                    RecordOutput(bmp, "快速保存", path);
                }
                if (_tip == null) _tip = new ToolTip();
                Point location = PointToClient(Cursor.Position);
                _tip.Show("已保存到 " + path, this, location.X, location.Y + 20, 4500);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "快速保存失败。\n" + ex.Message, "QuickShot");
            }
        }

        void SaveToFile()
        {
            ImageFiles.SaveAs(this,_folder,RenderResult,(bmp,path)=>RecordOutput(bmp,"保存为",path),Quit);
        }

        void Quit()
        {
            Close();
        }

        void DisposeShapes()
        {
            for (int i = 0; i < _shapes.Count; i++)
            {
                if (_shapes[i] != null) _shapes[i].DisposeResources();
            }
            _shapes.Clear();
        }

        protected override void Dispose(bool disposing)
        {
            Font textFont = _textFont;
            _textFont = null;
            if (disposing)
            {
                StopScan();
                probeTimer.Dispose();
                if (_tip != null) { _tip.Dispose(); _tip = null; }
                if (mask!=null) { mask.Dispose(); mask=null; }
                if (recorder != null) recorder.Dispose();
                if (scroll != null) scroll.Close();
                ShapeBase lastDrawing = _drawing;
                ShapeBase lastActive = _active;
                bool drawingInList = lastDrawing != null && _shapes.Contains(lastDrawing);
                bool activeInList = lastActive != null && _shapes.Contains(lastActive);
                _drawing = null;
                _active = null;
                _hover = null;
                DisposeShapes();
                _past.Clear(); _future.Clear();
                if (lastDrawing != null && !drawingInList) lastDrawing.DisposeResources();
                if (lastActive != null && !activeInList && !object.ReferenceEquals(lastActive, lastDrawing))
                {
                    lastActive.DisposeResources();
                }

            }
            // Destroy child handles before releasing resources used by WM_PAINT.
            base.Dispose(disposing);
            if(disposing)
            {
                if (_screen != null) _screen.Dispose();
                if (_brushDim != null) _brushDim.Dispose();
                if (_brushSizeBg != null) _brushSizeBg.Dispose();
                if (_brushSizeFg != null) _brushSizeFg.Dispose();
                if (_brushPixBg != null) _brushPixBg.Dispose();
                if (_brushPixFg != null) _brushPixFg.Dispose();
                if (_brushCross != null) _brushCross.Dispose();
                if (_penPixBorder != null) _penPixBorder.Dispose();
                if (_fontSizeInfo != null) _fontSizeInfo.Dispose();
                if (_fontPix != null) _fontPix.Dispose();
            }
            if (textFont != null) textFont.Dispose();
        }
    }
}

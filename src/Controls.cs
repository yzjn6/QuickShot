using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed class IconButton : Control
    {
        internal readonly Symbol Glyph;
        internal bool Selected, Primary;
        bool _hover;

        internal IconButton(Symbol glyph, string tip)
        {
            AccessibleName = tip;
            Glyph = glyph;
            int s = (int)Math.Round(32f * IconFont.ToolbarScale);
            Width = s;
            Height = s;
            Margin = new Padding(0);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Color.Transparent;
            MouseEnter += delegate { _hover = true; Invalidate(); };
            MouseLeave += delegate { _hover = false; Invalidate(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            if (Selected || (_hover && Enabled) || Primary)
            {
                float padX = 2f * IconFont.ToolbarScale;
                float padY = 2f * IconFont.ToolbarScale;
                using (GraphicsPath path = IconFont.RoundedRect(
                    new RectangleF(padX, padY, Width - padX * 2f, Height - padY * 2f), 5f * IconFont.ToolbarScale))
                using (SolidBrush b = new SolidBrush(Primary ? (_hover ? Theme.PrimaryHover : Theme.Primary) : Selected ? Theme.SelectBg : Theme.HoverBg))
                {
                    g.FillPath(b, path);
                }
            }

            Color fg = !Enabled ? Theme.DisabledIcon : Primary ? Color.White : Selected ? Theme.Blue : (_hover && Glyph==Symbol.Close) ? Theme.Danger : Theme.Icon;
            if (Glyph == Symbol.Done && Text.Length > 0)
            {
                ToolbarIcons.Draw(g, Glyph, fg, new Size(Height, Height));
                using (var font = new Font("Microsoft YaHei UI", Height * .39f, GraphicsUnit.Pixel))
                    TextRenderer.DrawText(g, Text, font, new Rectangle(Height - 2, 0, Width - Height, Height),
                        fg, TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            }
            else ToolbarIcons.Draw(g,Glyph,fg,Size);
        }
    }

    internal sealed class ToolSlider : Control
    {
        internal float Min, Max, Val;
        internal event Action ValueChanged;
        bool _drag;
        float initial;
        internal event Action Started;
        internal event Action<bool> Finished;
        internal void Finish(bool commit)
        {
            if(!_drag)return;
            _drag=false;
            if(!commit) SetValue(initial);
            Capture=false;
            if(Finished!=null)Finished(commit && Val!=initial);
        }

        internal ToolSlider(float max, float min, float val)
        {
            Max = max;
            Min = min;
            Val = val;
            Width = (int)Math.Round(80f * IconFont.ToolbarScale) + 10;
            Height = (int)Math.Round(28f * IconFont.ToolbarScale);
            Margin = new Padding(0);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Color.Transparent;

            MouseDown += delegate(object sender,MouseEventArgs e) {
                if(e.Button!=MouseButtons.Left || _drag)return;
                Capture=true;
                initial=Val;
                _drag=true;
                if(Started!=null)Started();
                SetFromX(e.X);
            };
            MouseMove += delegate(object sender,MouseEventArgs e) { if (_drag) SetFromX(e.X); };
            MouseUp += delegate(object sender,MouseEventArgs e) { if(e.Button==MouseButtons.Left)Finish(true); };
            MouseCaptureChanged += delegate { if(!Capture)Finish(false); };
            MouseWheel += OnWheel;
        }

        void OnWheel(object sender, MouseEventArgs e)
        {
            Step(e.Delta>0?1:-1);
        }
        internal void Step(int delta)
        {
            SetValue(Val+delta);
        }
        void SetValue(float value)
        {
            value=Math.Min(Max,Math.Max(Min,value));
            if(value==Val)return;
            Val=value;
            Invalidate();
            if (ValueChanged != null) ValueChanged();
        }

        void SetFromX(int x)
        {
            float pad = 5f * IconFont.ToolbarScale;
            float t = (x - pad) / (Width - pad * 2f);
            SetValue((float)Math.Round(Min+t*(Max-Min)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float pad = 5f * IconFont.ToolbarScale;
            float y = Height / 2f;
            using (Pen line = new Pen(Theme.Splitter, 2f * IconFont.ToolbarScale))
            {
                line.StartCap = LineCap.Round;
                line.EndCap = LineCap.Round;
                g.DrawLine(line, pad, y, Width - pad, y);
            }

            float t = (Val - Min) / (Max - Min);
            float cx = pad + (Width - pad * 2f) * t;
            float r = 4f * IconFont.ToolbarScale;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(0x88, 0x88, 0x88)))
            {
                g.FillEllipse(b, cx - r, y - r, r * 2f, r * 2f);
            }

        }
    }

    internal sealed class BrushPreview : Control
    {
        internal float Value;
        internal bool Filled;

        internal ToolKind Kind;
        internal Func<Color> Ink;
        internal BrushPreview(float value)
        {
            Value = value;
            int s = (int)Math.Round(28f * IconFont.ToolbarScale);
            Width = 3*s;
            Height = s;
            Margin = new Padding(0);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Color.Transparent;
        }

        internal void SetValue(float v)
        {
            if (Math.Abs(v - Value) < 0.01f) return;
            Value = v;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float u=IconFont.ToolbarScale;
            int v=(int)Math.Round(Value/u);
            bool mosaic=Kind==ToolKind.Mosaic;
            Color ink=mosaic||Kind==ToolKind.Eraser?Theme.Icon:Ink==null?Theme.Blue:Ink();
            int label=mosaic?MosaicUtil.BlockSize(v):v;
            using(Font f=new Font("Segoe UI",11*u,GraphicsUnit.Pixel))
            using(Brush text=new SolidBrush(Theme.Icon))
                g.DrawString(label+"px",f,text,43*u,6*u);
            g.ScaleTransform(u,u);
            g.SetClip(new Rectangle(0,0,41,28));
            if(!mosaic && Kind!=ToolKind.Eraser && ink.GetBrightness()>0.85f)g.FillRectangle(Brushes.Gray,0,0,41,28);
            using(Pen pen=new Pen(ink,Math.Max(1,v)))
            using(Brush brush=new SolidBrush(ink)){
                switch(Kind){
                case ToolKind.Number:
                    new ShapeNumber{Center=new Point(20,14),Radius=Math.Min(12,6+v*.22f),Color=ink,Filled=Filled}.Paint(g,new PaintContext{Scale=1});break;
                case ToolKind.Rect:g.DrawRectangle(pen,7,6,26,16);break;
                case ToolKind.Ellipse:g.DrawEllipse(pen,7,6,26,16);break;
                case ToolKind.Arrow:
                    new ShapeArrow{Start=new Point(2,14),End=new Point(39,14),Color=ink,ArrowSize=Math.Min(v,21),Filled=Filled}.Paint(g,new PaintContext{Scale=1});break;
                case ToolKind.Text:
                    using(Font f=new Font("Microsoft YaHei",Math.Min(26,v),GraphicsUnit.Pixel))g.DrawString("Aa",f,brush,0,-2);break;
                case ToolKind.Mosaic:
                    int k=Math.Max(3,label/2);
                    for(int x=0;x<40;x+=k)for(int y=0;y<28;y+=k)g.FillRectangle(((x+y)/k)%2==0?Brushes.Gray:Brushes.LightGray,x,y,k,k);
                    break;
                case ToolKind.Eraser:
                    float d=Math.Min(24,4+v*.25f);
                    using(var ring=new Pen(ink,1.6f))g.DrawEllipse(ring,20-d/2,14-d/2,d,d);
                    break;
                default:g.DrawLine(pen,3,14,37,14);break;
                }
            }
        }
    }

    internal sealed class ColorCell : Control
    {
        internal Color Value;
        internal bool Selected;
        bool _hover;
        internal event Action Clicked;

        internal ColorCell(Color value)
        {
            Value = value;
            Width = (int)Math.Round(23f * IconFont.ToolbarScale);
            Height = (int)Math.Round(28f * IconFont.ToolbarScale);
            Margin = new Padding(0);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Color.Transparent;
            MouseEnter += delegate { _hover = true; Invalidate(); };
            MouseLeave += delegate { _hover = false; Invalidate(); };
            Click += delegate { if (Clicked != null) Clicked(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float scale=IconFont.ToolbarScale;
            float diameter=14f*scale;
            var box=new RectangleF((Width-diameter-1)/2f,(Height-diameter-1)/2f,diameter,diameter);
            using(var b=new SolidBrush(Value))g.FillEllipse(b,box);
            using(var border=new Pen(Color.FromArgb(55,Theme.Icon),scale*.8f))g.DrawEllipse(border,box);
            if(Selected || _hover){
                box.Inflate(2.4f*scale,2.4f*scale);
                using(var ring=new Pen(Selected?Theme.Blue:Theme.Splitter,1.4f*scale))g.DrawEllipse(ring,box);
            }
            if(Selected){
                bool light=Value.R*299+Value.G*587+Value.B*114>150000;
                ToolbarIcons.Draw(g,Symbol.Done,light?Color.Black:Color.White,Size,.53f);
            }
        }
    }

    internal sealed class FillButton : Control
    {
        internal bool Filled;
        internal string Label;
        internal readonly Symbol Glyph;
        bool _hover;

        internal FillButton(bool filled, string label, Symbol glyph)
        {
            Filled = filled;
            Label = label;
            AccessibleName = label;
            Glyph = glyph;
            int s = (int)Math.Round(28f * IconFont.ToolbarScale);
            Width = s;
            Height = s;
            Margin = new Padding(0);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Color.Transparent;
            MouseEnter += delegate { _hover = true; Invalidate(); };
            MouseLeave += delegate { _hover = false; Invalidate(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Filled)
            {
                float pad = 3f * IconFont.ToolbarScale;
                using (GraphicsPath path = IconFont.RoundedRect(
                    new RectangleF(pad, pad, Width - pad * 2f, Height - pad * 2f), 5f * IconFont.ToolbarScale))
                using (SolidBrush b = new SolidBrush(Theme.SelectBg))
                {
                    g.FillPath(b, path);
                }
            }

            Color fg = (Filled || _hover) ? Theme.Blue : Theme.Icon;
            ToolbarIcons.Draw(g,Glyph,fg,Size);
        }
    }

    internal sealed class TextToggleButton : Control
    {
        internal bool On;
        internal readonly Symbol Glyph;
        bool _hover;

        internal TextToggleButton(bool on, Symbol glyph, string tip)
        {
            On = on;
            AccessibleName = tip;
            Glyph = glyph;
            int s = (int)Math.Round(28f * IconFont.ToolbarScale);
            Width = s;
            Height = s;
            Margin = new Padding(0);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Color.Transparent;
            MouseEnter += delegate { _hover = true; Invalidate(); };
            MouseLeave += delegate { _hover = false; Invalidate(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            if (On)
            {
                float pad = 3f * IconFont.ToolbarScale;
                using (GraphicsPath path = IconFont.RoundedRect(
                    new RectangleF(pad, pad, Width - pad * 2f, Height - pad * 2f), 5f * IconFont.ToolbarScale))
                using (SolidBrush b = new SolidBrush(Theme.SelectBg))
                {
                    g.FillPath(b, path);
                }
            }

            Color fg = (On || _hover) ? Theme.Blue : Theme.Icon;
            ToolbarIcons.Draw(g,Glyph,fg,Size);
        }
    }
}

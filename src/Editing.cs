using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class CaptureForm
    {
        // History owns geometry, never screen pixels or cached mosaic bitmaps.
        sealed class Change
        {
            internal int Index;
            internal int? CursorBefore,CursorAfter;
            internal ShapeBase Before, After;
            internal List<Change> Batch;
            internal Rectangle FromArea, ToArea;
            internal bool IsCrop { get { return !FromArea.IsEmpty; } }
        }
        readonly List<Change> _past = new List<Change>(), _future = new List<Change>();
        IconButton _undoButton, _redoButton;
        ShapeBase _beforeDrag, _beforeText;
        int _textIndex;
        bool _sliderEditing;
        void HistoryButtons()
        {
            if (_undoButton == null || _undoButton.IsDisposed) return;
            _undoButton.Enabled = _past.Count > 0;
            _redoButton.Enabled = _future.Count > 0;
        }
        void Record(int index, ShapeBase before, ShapeBase after)
        {
            var change=new Change {Index=index, Before=before, After=after==null?null:after.Snapshot()};
            var badge=after as ShapeNumber;
            if(badge!=null && before==null)
            {
                change.CursorBefore=numberCursor;
                numberCursor=Math.Max(numberCursor,badge.Value+1);
                change.CursorAfter=numberCursor;
            }
            PushChange(change);
        }
        void PushChange(Change change)
        {
            _past.Add(change);
            if (_past.Count>100) _past.RemoveAt(0);
            _future.Clear();
            HistoryButtons();
        }
        bool HasAnnotationChanges
        {
            get { return _shapes.Count>0 || _past.Exists(change=>!change.IsCrop) || _textBox!=null; }
        }

        void RecordCrop(Rectangle before)
        {
            if (before==_sel) return;
            PushChange(new Change { FromArea=before,ToArea=_sel });
            ScanSelection();
        }

        void Replay(bool redo)
        {
            if (GestureBusy || _textBox!=null) return;
            List<Change> from=redo?_future:_past, to=redo?_past:_future;
            if (from.Count==0) return;
            Change c=from[from.Count-1];
            if (c.IsCrop)
            {
                _sel=redo ? c.ToArea : c.FromArea;
                _ctx.Selection=_sel;
                from.RemoveAt(from.Count-1);
                to.Add(c);
                HistoryButtons();
                ScanSelection();
                LayoutToolbar();
                Invalidate();
                return;
            }
            ShapeBase old = redo ? c.Before : c.After, next = redo ? c.After : c.Before;
            int at = old == null ? Math.Min(c.Index, _shapes.Count) : _shapes.FindIndex(s => s.Id == old.Id);
            if (at < 0 || (old == null && next != null && _shapes.Exists(s => s.Id == next.Id))) return;
            if (c.Batch != null)
            {
                var targets = new List<ShapeNumber>();
                foreach (var item in c.Batch)
                {
                    var badge = _shapes.Find(s => s.Id == item.Before.Id) as ShapeNumber;
                    if (badge == null) return;
                    targets.Add(badge);
                }
                for (int i = 0; i < targets.Count; i++)
                {
                    var item = c.Batch[i];
                    targets[i].Value = ((ShapeNumber)(redo ? item.After : item.Before)).Value;
                }
                if(c.CursorBefore.HasValue)numberCursor=(redo?c.CursorAfter:c.CursorBefore).Value;
                from.RemoveAt(from.Count - 1);
                to.Add(c);
                HistoryButtons();
                Invalidate();
                return;
            }
            ShapeBase restored = next == null ? null : next.Snapshot();
            if (restored != null) restored.Commit(_ctx);
            if (old != null)
            {
                _shapes[at].DisposeResources();
                _shapes.RemoveAt(at);
                c.Index = at;
            }
            from.RemoveAt(from.Count - 1);
            to.Add(c);
            if(c.CursorBefore.HasValue)numberCursor=(redo?c.CursorAfter:c.CursorBefore).Value;
            _hover = _active = null;
            if (restored != null)
            {
                _shapes.Insert(at, restored);
                if (IsDragMode) SelectShape(restored);
            }
            if(next==null && IsDragMode)ClearSelection();
            HistoryButtons();
            Invalidate();
        }
        void Undo(){ Replay(false); }
        void Redo(){ Replay(true); }

        static readonly ToolKind[] Tools={ToolKind.Drag,ToolKind.Rect,ToolKind.Ellipse,ToolKind.Arrow,
            ToolKind.Number,ToolKind.Line,ToolKind.Text,ToolKind.Mosaic,ToolKind.Eraser,ToolKind.Highlight,ToolKind.Spotlight,ToolKind.Magnify};
        ArrowMode arrowMode;
        int magnification=2;
        bool connectLens=true, lensLayers=true;
        readonly Dictionary<ToolKind,string> _settings=new Dictionary<ToolKind,string>();
        string _folder=AppStorage.Root;
        void LoadTools()
        {
            try
            {
                var settings=UserSettings.Read(_folder);
                var styles=settings.Styles;
                firstNumber=numberCursor=Math.Max(0,Math.Min(9999,settings.FirstNumber??1));
                reuseNumbers=settings.ReuseNumbers;
                foreach(ToolKind k in Tools)
                {
                    string value;
                    if(styles.TryGetValue(k.ToString(),out value))_settings[k]=value;
                }
            }
            catch(IOException){} catch(UnauthorizedAccessException){}
        }
        int WidthValue()
        {
            switch(_tool){
                case ToolKind.Number:return (int)Math.Round(_numberRadius);
                case ToolKind.Arrow:return _arrowSize;
                case ToolKind.Text:return _fontSize;
                case ToolKind.Highlight:
                case ToolKind.Line:return _brushWidth;
                case ToolKind.Mosaic:return _mosaicBrush;
                case ToolKind.Eraser:return _eraseWidth;
                default:return _strokeWidth;
            }
        }
        void RestoreTool()
        {
            _color=Palette[0]; _filled=_tool==ToolKind.Arrow||_tool==ToolKind.Number;
            _bold=_italic=_semiTransparent=_rectMode=false; _objectErase=false; _eraseWidth=18;
            arrowMode=ArrowMode.Single;
            _numberRadius=16; _strokeWidth=_brushWidth=3; _arrowSize=18; _fontSize=26; _mosaicBrush=32;
            magnification=2; connectLens=lensLayers=true;
            if (_tool==ToolKind.Highlight) { _brushWidth=20; _color=Color.FromArgb(255,218,0); }
            string raw;
            if (!_settings.TryGetValue(_tool,out raw))return;
            string[] p=raw.Split(',');
            int argb,w,flags;
            if(p.Length!=3||!int.TryParse(p[0],out argb)||!int.TryParse(p[1],out w)||!int.TryParse(p[2],out flags))return;
            _color=Color.FromArgb(argb);
            if(_tool==ToolKind.Arrow && argb==Color.FromArgb(207,19,34).ToArgb())_color=Palette[0];
            if(_tool==ToolKind.Number)_numberRadius=Math.Max(6,Math.Min(96,w));
            _strokeWidth=Math.Max(1,Math.Min(16,w)); _brushWidth=Math.Max(1,Math.Min(60,w));
            if(_tool==ToolKind.Arrow)arrowMode=(ArrowMode)Math.Min(4,(flags>>8)&7);
            _arrowSize=Math.Max(3,Math.Min(60,w)); _fontSize=Math.Max(16,Math.Min(66,w));
            _mosaicBrush=Math.Max(26,Math.Min(86,w));
            if (_tool==ToolKind.Magnify) { magnification=Math.Max(2,Math.Min(8,(flags>>8)&15)); connectLens=(flags&64)!=0; lensLayers=(flags&128)!=0; }
            _filled=(flags&1)!=0; _bold=(flags&2)!=0; _italic=(flags&4)!=0;
            _semiTransparent=(flags&8)!=0; _rectMode=(flags&16)!=0;
            _objectErase=_tool==ToolKind.Eraser && !_rectMode && (flags&32)!=0;
            _eraseWidth=Math.Max(2,Math.Min(96,w));
        }
        readonly HashSet<ToolKind> _dirty=new HashSet<ToolKind>();
        void SaveTools()
        {
            try {
                if(_dirty.Count==0)return;
                UserSettings.Update(_folder,settings=>{
                    foreach(ToolKind k in _dirty)settings.Styles[k.ToString()]=_settings[k];
                });
                _dirty.Clear();
            } catch(IOException){} catch(UnauthorizedAccessException){}
        }
        void SelectShape(ShapeBase s)
        {
            if(!IsDragMode)return;
            _active=s;
            _tool=(ToolKind)Enum.Parse(typeof(ToolKind),s.GetType().Name.Substring(5));
            _toolActive=true;
            RestoreTool();
            _color=s.Color;
            var r=s as ShapeRect; var e=s as ShapeEllipse; var a=s as ShapeArrow;
            var n=s as ShapeNumber; var l=s as ShapeLine; var t=s as ShapeText;
            var m=s as ShapeMosaic; var er=s as ShapeEraser;
            var lens=s as ShapeMagnify;
            if(lens!=null){ magnification=lens.Factor; connectLens=lens.Connector; lensLayers=lens.IncludeLayers; }
            if(r!=null){_strokeWidth=r.StrokeWidth;_filled=r.Filled;}
            if(e!=null){_strokeWidth=e.StrokeWidth;_filled=e.Filled;}
            if(a!=null){_arrowSize=a.ArrowSize;_filled=a.Filled;arrowMode=a.Mode;}
            if(n!=null){_filled=n.Filled;_numberRadius=n.Radius;}
            if(s is ShapeHighlight)_brushWidth=((ShapeHighlight)s).BrushWidth;
            if(l!=null){_brushWidth=l.BrushWidth;_semiTransparent=l.SemiTransparent;}
            if(t!=null){_fontSize=Math.Max(16,Math.Min(66,(int)t.FontSize));_bold=t.Bold;_italic=t.Italic;}
            if(m!=null){_rectMode=m.RectMode;_mosaicBrush=m.BrushWidth;}
            if(er!=null){_objectErase=false;_rectMode=er.RectMode;if(er.BrushWidth>0)_eraseWidth=er.BrushWidth;}
            foreach(var b in _toolBtns){b.Selected=b==_toolBtns[0];b.Invalidate();}
            RefreshSubBar(true);
        }
        void RememberTool()
        {
            int flags=(_filled?1:0)|(_bold?2:0)|(_italic?4:0)|(_semiTransparent?8:0)|(_rectMode?16:0)|(_objectErase?32:0);
            if (_tool==ToolKind.Arrow) flags|=(int)arrowMode<<8;
            if (_tool==ToolKind.Magnify) flags|=(magnification<<8)|(connectLens?64:0)|(lensLayers?128:0);
            _settings[_tool]=_color.ToArgb()+","+WidthValue()+","+flags;
            _dirty.Add(_tool);
        }
        void ApplyStyleChange(bool slider=false)
        {
            RememberTool();
            SyncTextBoxStyle();
            if(_subBar!=null)_subBar.Invalidate(true);
            if(_active==null)return;
            var s=_active;
            ShapeBase old=s.Snapshot();
            s.Color=_color;
            var r=s as ShapeRect; var e=s as ShapeEllipse; var a=s as ShapeArrow;
            var n=s as ShapeNumber; var l=s as ShapeLine; var t=s as ShapeText;
            var lens=s as ShapeMagnify;
            if(lens!=null){ lens.Factor=magnification; lens.Connector=connectLens; lens.IncludeLayers=lensLayers; }
            if(r!=null){r.StrokeWidth=_strokeWidth;r.Filled=_filled;}
            if(e!=null){e.StrokeWidth=_strokeWidth;e.Filled=_filled;}
            if(a!=null){a.ArrowSize=_arrowSize;a.Filled=_filled;a.Mode=arrowMode;}
            if(n!=null)n.Filled=_filled;
            if(s is ShapeHighlight)((ShapeHighlight)s).BrushWidth=_brushWidth;
            if(l!=null){l.BrushWidth=_brushWidth;l.SemiTransparent=_semiTransparent;}
            if(t!=null){t.FontSize=_fontSize;t.Bold=_bold;t.Italic=_italic;}
            if(s is ShapeEraser && !_rectMode)((ShapeEraser)s).BrushWidth=_eraseWidth;
            if(s is ShapeMosaic)((ShapeBrushBase)s).BrushWidth=_mosaicBrush;
            s.Commit(_ctx);
            if(slider&&_sliderEditing&&_past.Count>0&&!_past[_past.Count-1].IsCrop)_past[_past.Count-1].After=s.Snapshot();
            else Record(_shapes.IndexOf(s),old,s);
            _sliderEditing=slider && Control.MouseButtons==MouseButtons.Left;
            Invalidate();
        }
    }
}

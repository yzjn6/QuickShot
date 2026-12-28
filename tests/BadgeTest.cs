using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class CaptureForm
    {
        static void Require(bool ok,string reason)
        {
            if(!ok)throw new Exception(reason);
        }

        void Stroke(Point a,Point b)
        {
            OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,a.X,a.Y,0));
            if(a!=b)OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,b.X,b.Y,0));
            OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,b.X,b.Y,0));
        }

        void SliderCheck(ShapeArrow arrow)
        {
            ToolSlider slider=null;
            foreach(Control c in _subBar.Controls)if(c is ToolSlider)slider=(ToolSlider)c;
            Require(slider!=null,"arrow slider");
            Action<string,int> mouse=(name,x)=>typeof(Control).GetMethod("OnMouse"+name,
                System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)
                .Invoke(slider,new object[]{new MouseEventArgs(MouseButtons.Left,1,x,5,0)});
            int count=_past.Count;
            mouse("Down",40);
            mouse("Move",75);
            Require(arrow.ArrowSize!=9 && _past.Count==count,"preview");
            Message msg=new Message();
            ProcessCmdKey(ref msg,Keys.Escape);
            Require(arrow.ArrowSize==9 && _past.Count==count,"escape");
            mouse("Down",40);
            slider.Capture=false;
            Require(arrow.ArrowSize==9 && _past.Count==count,"lost capture");
            mouse("Down",40);
            mouse("Move",slider.Width+40);
            mouse("Up",slider.Width+40);
            Require(arrow.ArrowSize==60 && _past.Count==count+1,"commit");
            Undo();
            Require(((ShapeArrow)_shapes[0]).ArrowSize==9,"slider undo");
            Redo();
            Require(((ShapeArrow)_shapes[0]).ArrowSize==60,"slider redo");
            Undo();
        }

        void Arrows()
        {
            Show();
            _selected=true;
            _sel=_vs;
            ShowToolbar();
            EnterDragMode();
            float old=IconFont.Scale;
            try
            {
                foreach(float scale in new[]{1f,1.5f,2f})
                foreach(int length in new[]{20,25,50,200,800,2000})
                foreach(int size in new[]{3,9,24,36})
                for(int i=0;i<8;i++)
                {
                    IconFont.Scale=scale;
                    var arrow=new ShapeArrow { Start=new Point(2200,2200),ArrowSize=size };
                    arrow.End=new Point(2200+(int)Math.Round(length*Math.Cos(i*Math.PI/4)),
                        2200+(int)Math.Round(length*Math.Sin(i*Math.PI/4)));
                    Require(arrow.Endpoint(arrow.Start,scale)==100 && arrow.Endpoint(arrow.End,scale)==101,"endpoint overlap");
                    var mid=new Point((arrow.Start.X+arrow.End.X)/2,(arrow.Start.Y+arrow.End.Y)/2);
                    Require(arrow.Endpoint(mid,scale)==ShapeDragger.None && arrow.NearShaft(mid,scale),"body swallowed");
                }
                IconFont.Scale=2;
                foreach(int length in new[]{25,800})
                {
                    var a=new Point(100,240);
                    var b=new Point(100+length,240);
                    var arrow=new ShapeArrow { Start=a,End=b,ArrowSize=9,Color=Color.Red };
                    _shapes.Add(arrow);
                    SelectShape(arrow);
                    SliderCheck(arrow);
                    arrow=(ShapeArrow)_shapes[0];
                    SelectShape(arrow);
                    var move=new Point(b.X+5,b.Y+40);
                    Stroke(b,move);
                    Require(arrow.Start==a && arrow.End==move,"wrong tip "+length);
                    Undo();
                    Require(((ShapeArrow)_shapes[0]).End==b,"undo tip");
                    Redo();
                    var tail=new Point(90,180);
                    Stroke(a,tail);
                    arrow=(ShapeArrow)_shapes[0];
                    Require(arrow.Start==tail && arrow.End==move,"wrong tail");
                    ClearSelection();
                    _shapes.Clear();
                }
                IconFont.Scale=1;
                using(var sample=new Bitmap(420,400))
                using(var g=Graphics.FromImage(sample))
                {
                    g.Clear(Color.White);
                    g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    var ctx=new PaintContext { Scale=1 };
                    for(int i=0;i<5;i++)
                    {
                        var item=new ShapeArrow { Start=new Point(40,26+i*52),End=new Point(375,26+i*52),
                            ArrowSize=21,Color=Color.FromArgb(218,49,65),Filled=i!=1,Mode=(ArrowMode)Math.Max(0,i-1) };
                        item.Paint(g,ctx);
                        Require(item.HitTest(new Point(120,item.Start.Y)),"shaft missing "+i);
                        if(i==4)Require(item.Measurement=="335 px","pixel dimension");
                    }
                    var curve=new ShapeArrow { Start=new Point(40,365),End=new Point(375,365),
                        ArrowSize=21,Color=Color.FromArgb(218,49,65),Mode=ArrowMode.Curve };
                    curve.Caption="点击这里";
                    curve.Paint(g,ctx);
                    _shapes.Add(curve);
                    SelectShape(curve);
                    var label=curve.LabelBox(_ctx.Scale,_sel);
                    Require(HitTest(new Point((int)label.Left+2,(int)label.Top+2))==curve,"caption hit");
                    ApplyCaption(curve,"新说明");
                    Undo();
                    Require(((ShapeArrow)_shapes[0]).Caption=="点击这里","caption undo");
                    Redo();
                    curve=(ShapeArrow)_shapes[0];
                    Require(curve.Caption=="新说明","caption redo");
                    var original=curve.Bend;
                    Require(curve.HitTest(original) && !curve.NearShaft(new Point(200,365),1),"curve hit");
                    Stroke(curve.Bend,new Point(210,310));
                    Require(curve.Bend==new Point(210,310) && curve.End==new Point(375,365),"bend move");
                    Undo();
                    Require(((ShapeArrow)_shapes[0]).Bend==original,"bend undo");
                    Redo();
                    Require(((ShapeArrow)_shapes[0]).Bend==new Point(210,310),"bend redo");
                    Stroke(new Point(126,324),new Point(146,364));
                    curve=(ShapeArrow)_shapes[0];
                    Require(curve.Start==new Point(60,405) && curve.Bend==new Point(230,350) &&
                        curve.End==new Point(395,405),"curve body translation");
                    ClearSelection();
                    _shapes.Clear();
                    sample.Save("_local_/arrow-modes.png");
                }
                var thin=new ShapeArrow { Start=new Point(20,180),End=new Point(240,180),ArrowSize=3 };
                _shapes.Add(thin);
                Require(!thin.HitTest(new Point(120,183)) && HitTest(new Point(120,183))==thin,"strict and interactive hits");
                SelectShape(thin);
                arrowMode=ArrowMode.Dimension;
                ApplyStyleChange();
                Undo();
                Require(((ShapeArrow)_shapes[0]).Mode==ArrowMode.Single,"style undo");
                Redo();
                Require(((ShapeArrow)_shapes[0]).Mode==ArrowMode.Dimension,"style redo");
            }
            finally { IconFont.Scale=old; }
            Close();
            Console.WriteLine("T07 endpoint and body hit matrix, actual 25/800px drags, undo and redo ok");
        }

        void Badges()
        {
            Show();
            _selected=true;
            _sel=_vs;
            ShowToolbar();
            ApplyTool(ToolKind.Number,_toolBtns[Array.IndexOf(Tools,ToolKind.Number)]);
            OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,100,100,0));
            OnKeyDown(new KeyEventArgs(Keys.Escape));
            Require(_shapes.Count==0 && NextNumber()==1,"cancel consumed a number");
            for(int i=0;i<3;i++)
            {
                var p=new Point(100+i*100,120);
                Stroke(p,p);
                Require(((ShapeNumber)_shapes[i]).Value==i+1,"click count");
            }
            var center=new Point(560,240);
            var tip=new Point(400,240);
            Stroke(tip,center);
            Func<ShapeNumber> last=()=> (ShapeNumber)_shapes[_shapes.Count-1];
            Require(last().Center==center && last().Target==tip && last().Value==4,"pointing badge");
            EnterDragMode();
            Stroke(center,new Point(620,260));
            center=new Point(620,260);
            Require(last().Center==center && last().Target==tip,"move center");
            for(int i=0;i<8;i++)
            {
                var angle=i*Math.PI/4;
                var next=new Point(center.X+(int)(110*Math.Cos(angle)),center.Y+(int)(110*Math.Sin(angle)));
                Stroke(tip,next);
                Require(last().Center==center && last().Target==next,"move target "+i);
                Undo();
                Require(last().Target==tip && last().Center==center,"undo target");
                Redo();
                Require(last().Target==next && last().Center==center,"redo target");
                tip=next;
            }
            SelectShape(last());
            float radius=last().Radius;
            foreach(Control c in _subBar.Controls)if(c is ToolSlider)((ToolSlider)c).Step(5);
            Require(last().Radius==radius+5 && last().Center==center && last().Target==tip,"resize badge");
            Undo();
            Require(last().Radius==radius,"undo radius");
            Redo();
            Require(last().Radius==radius+5 && last().Value==4,"redo radius");
            SelectShape(_shapes[1]);
            OnKeyDown(new KeyEventArgs(Keys.Delete));
            Require(_shapes.Count==3 && ((ShapeNumber)_shapes[1]).Value==3 && NextNumber()==5,"deletion policy");
            reuseNumbers=true;
            Require(NextNumber()==2,"reuse gap");
            reuseNumbers=false;
            Renumber();
            Require(last().Value==3 && NextNumber()==4,"batch");
            Undo();
            Require(last().Value==4 && ((ShapeNumber)_shapes[1]).Value==3 && NextNumber()==5,"batch undo");
            Redo();
            Require(last().Value==3 && last().Target==tip,"batch redo");
            Undo(); Undo();
            Require(_shapes.Count==4 && ((ShapeNumber)_shapes[1]).Value==2,"restore deletion");
            using(var output=RenderResult())output.Save("_local_/badge-gestures.png");
            Console.WriteLine("T08-T10 and T14 click, cancel, eight target directions, independent center, gap policy and batch undo ok");
            Close();
        }

        [STAThread]
        static int Main()
        {
            Native.SetProcessDpiAwarenessContext(-4);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException+=delegate(object sender,System.Threading.ThreadExceptionEventArgs e) {
                Console.Error.WriteLine(e.Exception.Message);
                Console.Error.WriteLine(e.Exception.StackTrace);
                Environment.Exit(91);
            };
            var folder=Path.Combine(Path.GetTempPath(),"QuickShot.Number."+Guid.NewGuid().ToString("N"));
            try
            {
                var area=new Rectangle(0,0,1050,600);
                using(var f=new CaptureForm(new Bitmap(1050,600),area,true,folder))f.Badges();
                using(var f=new CaptureForm(new Bitmap(1050,600),area,true,folder))f.Arrows();
                foreach(int start in new[]{0,9,99})
                {
                    using(var settings=new NumberSettings(start,true))settings.Save(folder);
                    using(var f=new CaptureForm(new Bitmap(1050,600),area,true,folder))
                    {
                        f.Show();
                        f._selected=true;
                        f._sel=area;
                        f.ShowToolbar();
                        f.ApplyTool(ToolKind.Number,f._toolBtns[Array.IndexOf(Tools,ToolKind.Number)]);
                        f.Stroke(new Point(120,120),new Point(120,120));
                        f.Stroke(new Point(240,120),new Point(240,120));
                        Require(f.reuseNumbers && ((ShapeNumber)f._shapes[0]).Value==start &&
                            ((ShapeNumber)f._shapes[1]).Value==start+1,"independent start "+start);
                        f.Close();
                    }
                }
                Console.WriteLine("persisted starts 0, 9, 99 and independent numbering ok");
                return 0;
            }
            catch(Exception ex) {Console.Error.WriteLine(ex.Message); Console.Error.WriteLine(ex.StackTrace);return 1;}
            finally {if(Directory.Exists(folder))Directory.Delete(folder,true);}
        }
    }
}

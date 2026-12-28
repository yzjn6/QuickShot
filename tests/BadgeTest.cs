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

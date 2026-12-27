using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
namespace QuickShot {
 internal sealed partial class CaptureForm {
  internal static void ReviewIcons(){
   var root=AppDomain.CurrentDomain.BaseDirectory;
   var area=new Rectangle(80,70,940,560);
   using(var screen=new Bitmap(area.Width,area.Height))
   using(var f=new CaptureForm(screen,area,true,Path.Combine(root,"icon-review"))){
    using(var g=Graphics.FromImage(screen))g.Clear(Color.LightSteelBlue);
    f.Show();f.Activate();
    f._selected=true;f._sel=new Rectangle(180,128,740,310);
    f.ShowToolbar();
    foreach(var k in Tools){
     f.ApplyTool(k,f._toolBtns[Array.IndexOf(Tools,k)]);
     Application.DoEvents();f.Refresh();System.Threading.Thread.Sleep(100);
     using(var b=new Bitmap(f._toolbar.Width,f._toolbar.Height)){
      f._toolbar.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));
      b.Save(Path.Combine(root,(Theme.Bg.GetBrightness()<.5?"dark-":"bar-")+k+".png"));
     }
    }
    Action<int> mode=index=>{
     var button=f._subBar.Controls[index];
     typeof(Control).GetMethod("OnClick",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
       .Invoke(button,new object[]{EventArgs.Empty});
     Application.DoEvents();f.Refresh();
    };
    Action<int,int> stroke=(x,y)=>{
     f.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,240,150,0));
     if(x!=240)f.OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,x,y,0));
     f.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,x,y,0));
     Application.DoEvents();f.Refresh();System.Threading.Thread.Sleep(90);
    };
    Func<bool> cleared=()=>{
     using(var img=f.RenderResult())return img.GetPixel(140,92).ToArgb()==Color.LightSteelBlue.ToArgb();
    };
    Action<ToolKind> tool=k=>f.ApplyTool(k,f._toolBtns[Array.IndexOf(Tools,k)]);
    tool(ToolKind.Arrow);
    f._filled=true;f._color=Palette[0];f._arrowSize=30;
    stroke(530,150);
    f._filled=false;stroke(530,150);
    tool(ToolKind.Eraser);
    mode(2);stroke(240,150);
    if(f._shapes.Count!=1||cleared())throw new Exception("object");
    f.Undo();if(f._shapes.Count!=2)throw new Exception("restore");
    f.Redo();
    mode(0);
    int width=f._eraseWidth;
    f.OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,240,150,width>=96?-120:120));
    if(width==f._eraseWidth)throw new Exception("wheel");
    stroke(240,150);
    if(!cleared())throw new Exception("dab");
    f.Undo();if(cleared())throw new Exception("undo dab");
    mode(1);stroke(270,170);
    using(var img=f.RenderResult())if(img.GetPixel(150,94).ToArgb()!=Color.LightSteelBlue.ToArgb())throw new Exception("rect");
    f.Undo();mode(0);
    while(f._shapes.Count>0 && f._past.Count>0)f.Undo();
    tool(ToolKind.Number);
    f._filled=true;f._color=Palette[0];
    stroke(240,150);stroke(380,210);
    var first=(ShapeNumber)f._shapes[0];var second=(ShapeNumber)f._shapes[1];
    if(first.Target.HasValue||second.Target!=new Point(320,220))throw new Exception("leader");
    tool(ToolKind.Drag);
    f.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,380,210,0));
    f.OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,420,220,0));
    f.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,420,220,0));
    if(second.Center!=new Point(500,290)||second.Target!=new Point(320,220))throw new Exception("badge move");
    stroke(315,150);
    if(second.Target!=new Point(395,220)||second.Center!=new Point(500,290))throw new Exception("tip move");
    using(var result=f.RenderResult())
    using(var sample=result.Clone(new Rectangle(85,45,300,165),result.PixelFormat))sample.Save(Path.Combine(root,"numbers.png"));
    var menu=f.NumberMenu(second,new Point(420,220));Application.DoEvents();
    ((NumericUpDown)((ToolStripControlHost)menu.Items[0]).Control).Value=15;
    menu.Items[1].PerformClick();Application.DoEvents();
    if(second.Value!=15)throw new Exception("edit");
    f.Renumber();if(second.Value!=2)throw new Exception("renumber");
    f.Undo();if(second.Value!=15)throw new Exception("undo renumber");
    f.Redo();
    menu=f.NumberMenu(second,new Point(420,220));Application.DoEvents();
    menu.Items[3].PerformClick();menu.Close();Application.DoEvents();
    if(second.Target.HasValue)throw new Exception("remove tip");
    f.Undo();if(!((ShapeNumber)f._shapes[1]).Target.HasValue)throw new Exception("undo tip");
    f.Close();
   }
   using(var samples=new Bitmap(406,142))
   using(var g=Graphics.FromImage(samples)){
    g.Clear(Color.White);g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
    for(int row=0;row<2;row++)foreach(int x in new[]{24,145}){
     int y=37+row*68;
     new ShapeArrow{Start=new Point(x,y),End=new Point(x==24?104:382,y),Color=Palette[0],ArrowSize=32,Filled=row==0}.Paint(g,new PaintContext{Scale=1});
    }
    samples.Save(Path.Combine(root,"arrows.png"));
   }
   using(var sheet=new Bitmap(770,340))
   using(var g=Graphics.FromImage(sheet)){
    g.Clear(Color.White);
    int y=0;
    foreach(int size in new[]{32,40,48,64}){
      int x=0;
      foreach(Symbol s in Enum.GetValues(typeof(Symbol))){
       if(x+size>sheet.Width){x=0;y+=size;}
       var state=g.Save();g.TranslateTransform(x,y);
       ToolbarIcons.Draw(g,s,Color.FromArgb(34,49,72),new Size(size,size));
       g.Restore(state);x+=size;
      }
      y+=size;
    }
    sheet.Save(Path.Combine(root,"icons.png"));
   }
  }
 }
}
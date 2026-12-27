using System;
using System.Drawing;
using System.Windows.Forms;
namespace QuickShot {
 internal sealed partial class CaptureForm {
  internal static string CheckModes(){
   var area=new Rectangle(0,0,640,400);
   using(var bmp=new Bitmap(area.Width,area.Height))
   using(var f=new CaptureForm(bmp,area,false,System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"review-settings"))){
    using(var g=Graphics.FromImage(bmp)){
     g.Clear(Color.White);
     g.FillRectangle(Brushes.Green,280,0,360,400);
     g.FillRectangle(Brushes.Black,100,100,1,1);
     g.FillRectangle(Brushes.Black,350,100,1,1);
    }
    f._selecting=true;
    f.OnKeyDown(new KeyEventArgs(Keys.Escape));
    if(f.IsDisposed || f.GestureBusy || f._selected)return "fail:cancel-selection";
    f._selected=true;f._sel=area;f.ShowToolbar();
    var buttons=f._mainBar.Controls;
    var confirm=buttons[buttons.Count-1] as IconButton;
    if(confirm==null || confirm.Text!="复制" || !confirm.Primary ||
       ((IconButton)buttons[buttons.Count-2]).Glyph!=Symbol.Close)return "fail:confirm";
    f.toolbarAnchor=new Point(12,24);
    f.LayoutToolbar();
    if(f._toolbar.Top!=24 || f._toolbar.Left<8)return "fail:anchor";
    f.toolbarAnchor=new Point(-500,900);
    f.LayoutToolbar();
    if(f._toolbar.Left!=8 || f._toolbar.Bottom>392)return "fail:clamp";
    f.toolbarAnchor=null;
    Action<ToolKind> choose=k=>f.ApplyTool(k,f._toolBtns[Array.IndexOf(Tools,k)]);
    Action<int,int> draw=(x,y)=>{
     f.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,100,100,0));
     if(x!=100||y!=100)f.OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,x,y,0));
     f.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,x,y,0));
    };
    choose(ToolKind.Rect);
    f.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,100,100,0));
    if(!f.GestureBusy)return "fail:gesture";
    f.OnMouseCaptureChanged(EventArgs.Empty);
    if(f.GestureBusy || f._shapes.Count!=0 || !f._selected)return "fail:lost-capture";
    draw(170,160);
    choose(ToolKind.Drag);
    int beforeCrop=f._past.Count;
    f.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,640,200,0));
    f.OnMouseMove(new MouseEventArgs(MouseButtons.Left,1,570,200,0));
    f.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,500,200,0));
    if(f._sel!=new Rectangle(0,0,500,400) || f._past.Count!=beforeCrop+1)return "fail:resize";
    Message keyMessage=new Message();
    f.ProcessCmdKey(ref keyMessage,Keys.Shift|Keys.Right);
    if(f._sel!=new Rectangle(10,0,500,400))return "fail:move";
    f.Undo();
    if(f._sel!=new Rectangle(0,0,500,400) || f._shapes.Count!=1)return "fail:undo move";
    f.Undo();
    if(f._sel!=area || f._shapes.Count!=1)return "fail:undo resize";
    f.Redo();f.Redo();
    if(f._sel!=new Rectangle(10,0,500,400))return "fail:redo crop";
    f.Undo();f.Undo();f.Undo();
    if(f._shapes.Count!=0 || f.HasAnnotationChanges)return "fail:annotation after crop";
    choose(ToolKind.Mosaic);f._rectMode=false;
    draw(100,100);
    using(var result=f.RenderResult())if(result.GetPixel(100,100).R<180)return "fail:dot";
    foreach(var tool in new[]{ToolKind.Rect,ToolKind.Ellipse,ToolKind.Arrow,ToolKind.Line,ToolKind.Number,ToolKind.Mosaic,ToolKind.Eraser,ToolKind.Highlight,ToolKind.Spotlight,ToolKind.Magnify,ToolKind.Text}){
     choose(tool);draw(210,180);
     if(tool==ToolKind.Text){if(f._textBox==null)return "fail:text";f._textBox.Text="sample";f.CommitText();}
     if(f._active!=null||f._shapes.Count!=2||!f.DrawingMode)return "fail:draw "+tool;
     if(tool==ToolKind.Spotlight){
      f._shapes.Add(new ShapeSpotlight{Start=new Point(220,100),End=new Point(265,180),Color=Color.Blue});
      using(var lights=f.RenderResult()){
       if(lights.GetPixel(150,140).R!=255||lights.GetPixel(235,140).R!=255||lights.GetPixel(10,10).R!=110)return "fail:spotlight";
      }
      f._shapes.RemoveAt(f._shapes.Count-1);
     }
     if(tool==ToolKind.Highlight)using(var highlighted=f.RenderResult()){
      var c=highlighted.GetPixel(155,140);
      if(c.B>=250||c.B<100||c.R<230)return "fail:highlight alpha";
     }
     f.Undo();if(f._shapes.Count!=1||!f.DrawingMode)return "fail:undo "+tool;
     f.Redo();if(f._active!=null||f._pointerTool!=tool)return "fail:redo "+tool;
     f.Undo();
    }
    choose(ToolKind.Drag);draw(350,100);
    if(!f.IsDragMode||!(f._active is ShapeMosaic))return "fail:move";
    using(var result=f.RenderResult()){
     Color pixel=result.GetPixel(350,100);
     if(pixel.R>25||pixel.G<90||result.GetPixel(100,100).R!=0)return "fail:resample";
    }
    f.DisposeShapes();
    var high=new ShapeHighlight { Color=Color.Yellow,BrushWidth=22 };
    high.AddPoint(new Point(80,110)); high.AddPoint(new Point(160,110));
    f._shapes.Add(high);
    var lens=new ShapeMagnify { Start=new Point(320,90),End=new Point(440,190),Source=new Point(120,110),
        Factor=3,Color=Color.Blue,Connector=false };
    f._shapes.Add(lens);
    f._shapes.Add(new ShapeSpotlight { Start=new Point(300,70),End=new Point(460,210),Color=Color.Red });
    using(var combined=f.RenderResult()){
     var c=combined.GetPixel(380,140);
     if(c.R<240 || c.B<130 || c.B>190 || combined.GetPixel(10,10).R!=110)return "fail:combined effects";
     using(var preview=new Bitmap(640,400))
     using(var paint=Graphics.FromImage(preview)){
      paint.DrawImageUnscaled(bmp,0,0);
      f.PaintLayers(paint,true);
      if(preview.GetPixel(380,140)!=c)return "fail:effects preview";
     }
    }
    lens.IncludeLayers=false;
    using(var plain=f.RenderResult())if(plain.GetPixel(380,140).B!=255)return "fail:layer toggle";
    using(var menu=f.DiscardMenu(false)){
     int count=f._shapes.Count;
     menu.Items[0].PerformClick();
     if(count==0 || f._shapes.Count!=count || !f._selected)return "fail:keep";
     menu.Items[1].PerformClick();
     if(f._selected || f._shapes.Count!=0)return "fail:discard";
    }
    return "ok";
   }
  }
 }
}

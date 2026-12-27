using System;
using System.Drawing;
using System.Windows.Forms;

namespace QuickShot {
 internal sealed partial class CaptureForm {
  static void RequirePicker(bool condition,string name){
   if(!condition)throw new Exception(name);
  }
  internal static void CheckPicker(){
   try{
    foreach(float scale in new[]{1f,1.25f,1.5f,2f}){
     var monitor=new Rectangle(-1920,-240,1920,1080);
     foreach(int x in new[]{monitor.Left,-1})
      foreach(int y in new[]{monitor.Top,monitor.Bottom-1}){
       var p=new Point(x,y);
       var panel=PlacePicker(monitor,p,scale);
       RequirePicker(monitor.Contains(panel)&&!panel.Contains(p),"edge");
      }
    }
    var vs=new Rectangle(60,60,770,510);
    using(var bmp=new Bitmap(vs.Width,vs.Height))
    using(var f=new CaptureForm(bmp,vs,false,System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"review-settings"))){
     using(var g=Graphics.FromImage(bmp))g.Clear(Color.AliceBlue);
     bmp.SetPixel(181,150,Color.Crimson);
     var target=new Rectangle(130,110,500,250);
     f._windows.Clear();f._windows.Add(new WindowTargets.Target { Area=target });
     f.Text="QuickShot picker verification";
     f.Show();f.Activate();Application.DoEvents();
     f.MovePicker(PickerStep(new Point(240,210),Keys.Right));
     f.Refresh();
     RequirePicker(f._curPt==new Point(241,210),"one pixel");
     using(var image=new Bitmap(vs.Width,vs.Height)){
      using(var g=Graphics.FromImage(image))f.DrawMagnifier(g,f._curPt);
      var box=f.MagnifierRect(f._curPt);
      RequirePicker(image.GetPixel(box.Left+box.Width/2,box.Top+PixSrcH*(box.Width/PixSrcW)/2).ToArgb()==Color.Crimson.ToArgb(),"centre colour");
     }
     f.MovePicker(PickerStep(f._curPt,Keys.Shift|Keys.Down));
     RequirePicker(f._curPt==new Point(241,220),"ten pixels");
     Message msg=new Message();f.ProcessCmdKey(ref msg,Keys.Enter);f.Refresh();
     RequirePicker(f._selected&&f._sel==target&&f._toolbar.Visible,"window selection");
     f.ProcessCmdKey(ref msg,Keys.Right);
     var actual=f._sel;RequirePicker(actual.Left==target.Left+1&&f._curPt==new Point(241,220),"selection nudge");
     f.ApplyTool(ToolKind.Line,f._toolBtns[Array.IndexOf(Tools,ToolKind.Line)]);
     f.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,150,105,0));
     f.UpdateDrawing(new Point(370,280),true);
     f.UpdateDrawing(new Point(490,190),true);
     var line=(ShapeLine)f._drawing;
     RequirePicker(line.Points.Count==2&&line.Points[0]==new Point(210,165),"straight segment anchor");
     f.OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,430,130,0));
     f.Refresh();System.Threading.Thread.Sleep(350);
     using(var result=f.RenderResult())RequirePicker(result.Size==target.Size,"clean image dimensions");
     f.Close();
    }
    Console.WriteLine("OK visible picker, centre pixel, nudge, selection, brush, export");
   }catch(Exception e){Console.WriteLine(e.Message);Environment.ExitCode=1;}

  }
 }
}
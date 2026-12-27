using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
namespace QuickShot {
 internal sealed partial class CaptureForm {
  internal static void Measure(){
   var cpu=Process.GetCurrentProcess();
   var select=new List<double>();var ink=new List<double>();var hover=new List<double>();
   var area=Screen.PrimaryScreen.Bounds;
   for(int i=1;i<=30;i++){
    var sw=Stopwatch.StartNew();
    using(var bitmap=new Bitmap(area.Width,area.Height)){
     using(var g=Graphics.FromImage(bitmap))g.Clear(Color.AliceBlue);
     using(var f=new CaptureForm(bitmap,area)){
      f.Show();f.Refresh();Application.DoEvents();
      if(i==1)Console.WriteLine("first synthetic frame ms "+sw.ElapsedMilliseconds);
      if(i==1||i==30){
       for(int j=0;j<40;j++){
        sw.Restart();
        f.OnMouseMove(new MouseEventArgs(MouseButtons.None,0,120+j*6,130,0));f.Update();
        hover.Add(sw.Elapsed.TotalMilliseconds);
       }
      }
      f._selecting=true; f._startPt=new Point(80,60);
      for(int j=0;j<(i==1||i==30?30:1);j++){
       sw.Restart();f.OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,850+j*5,550+j,0));f.Update();select.Add(sw.Elapsed.TotalMilliseconds);
      }
      f._selecting=false;f._selected=true;f._sel=new Rectangle(80,60,900,550);
      f.ShowToolbar();f._drawing=NewBrush(new ShapeLine{Color=Color.Blue,BrushWidth=3},new Point(130,170));
      for(int j=0;j<(i==1||i==30?40:1);j++){
       sw.Restart();f.OnMouseMove(new MouseEventArgs(MouseButtons.Left,0,140+j*10,190+j,0));f.Update();ink.Add(sw.Elapsed.TotalMilliseconds);
      }
      f.Close();
     }
    }
    Application.DoEvents();
    if(i%5==0){GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();cpu.Refresh();Console.WriteLine(i+" private KiB "+cpu.PrivateMemorySize64/1024+" handles "+cpu.HandleCount);}
   }
   foreach(var pair in new[]{hover,select,ink}){pair.Sort();Console.WriteLine("median/p95 ms "+pair[pair.Count/2]+" "+pair[(int)(pair.Count*.95)]);}
  }
 }
}

using System;
using System.Drawing;
using System.Windows.Forms;
namespace QuickShot {
 static class Review {
 [STAThread] static void Main(string[] args){
  Native.SetProcessDpiAwarenessContext(-4);
  IconFont.Scale=1;Application.EnableVisualStyles();
  if(Array.IndexOf(args,"--icons")>=0){try{CaptureForm.ReviewIcons();}catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}return;}
  if(Array.IndexOf(args,"--picker")>=0){CaptureForm.CheckPicker();return;}
  if(Array.IndexOf(args,"--check")>=0){
   foreach(string result in new[]{Program.RunGeometryAssertions(),Program.RunHitAssertions(),Program.RunControlSmoke(),CaptureForm.CheckModes()}){
    Console.WriteLine(result);
    if(result!="ok")Environment.ExitCode=1;
   }
   return;
  }
  if(Array.IndexOf(args,"--perf")>=0){CaptureForm.Measure();return;}
  if(Array.IndexOf(args,"--startup")>=0){
    var desktop=SystemInformation.VirtualScreen;
    using(var screen=new Bitmap(desktop.Width,desktop.Height)){
      using(var g=Graphics.FromImage(screen))g.CopyFromScreen(desktop.Location,Point.Empty,desktop.Size);
      using(var capture=new CaptureForm(screen,desktop)){
        capture.Shown+=delegate { capture.Refresh();
          Console.WriteLine("startup ms "+(DateTime.Now-System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalMilliseconds);
          capture.BeginInvoke(new Action(capture.Close));
        };
        Application.Run(capture);
      }
    }
    return;
  }
  var vs=new Rectangle(60,60,770,510);
  if(Array.IndexOf(args,"--primary")<0 && Screen.AllScreens.Length>1 && SystemInformation.VirtualScreen.Left<0)vs=new Rectangle(-580,80,1060,540);
  if(Array.IndexOf(args,"--screens")>=0)foreach(Screen monitor in Screen.AllScreens)Console.WriteLine(monitor.Bounds+" DPI "+96*Native.ToolbarDpi(monitor.Bounds));
  if(Array.IndexOf(args,"--screens")>=0)return;
  using(var target=new Form{Text="QuickShot Sample",StartPosition=FormStartPosition.Manual,Bounds=new Rectangle(vs.Left+76,vs.Top+90,435,210),TopMost=true})
  using(var bitmap=new Bitmap(vs.Width,vs.Height)){
   target.Show();target.Update();
   using(var g=Graphics.FromImage(bitmap)){
    g.Clear(Color.AliceBlue);
    for(int i=20;i<770;i+=20)g.DrawLine(Pens.LightSteelBlue,i,0,i,510);
    g.DrawString("QuickShot    /    2026    /    SAMPLE",new Font("Segoe UI",21),Brushes.SteelBlue,126,86);
    g.FillRectangle(Brushes.LightSeaGreen,110,180,170,56);
    g.FillEllipse(Brushes.Coral,480,130,90,90);
   }
   using(var f=new CaptureForm(bitmap,vs,Array.IndexOf(args,"--stdout-png")>=0,System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"review-settings"))){f.Text="QuickShot Review";f.ShowInTaskbar=true;Application.Run(f);}
  }
 }
 }
}

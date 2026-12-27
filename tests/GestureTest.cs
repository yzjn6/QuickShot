using System;
using System.Drawing;
using System.IO;

namespace QuickShot
{
    static class GestureTest
    {
        [STAThread]
        static int Main()
        {
            string folder=Path.Combine(Path.GetTempPath(),"QuickShot-gestures-"+Guid.NewGuid().ToString("N"));
            int count=0;
            var actions=new Action[] { delegate { count++; },null,null,null,null,null };
            try
            {
                using(var service=new GestureService(folder,actions,()=>true))
                {
                    if(service.Enabled)return 1;
                    service.Apply(new GestureOptions { Enabled=true });
                    service.Dispatch(true,true,Point.Empty,1);
                    service.Dispatch(false,true,new Point(0,-100),2);
                    if(count!=0)return 2;
                    try { service.Apply(new GestureOptions { Enabled=true,Directions=new[]{1,1,0,0,0,0} }); return 3; }
                    catch(InvalidDataException) {}
                    service.Dispatch(true,false,Point.Empty,10);
                    service.Dispatch(true,true,Point.Empty,11);
                    service.Dispatch(false,true,new Point(0,-100),12);
                    if(count!=0)return 4;
                    service.Dispatch(true,true,new Point(-100,10),30);
                    service.Dispatch(false,true,new Point(-109,-75),300);
                    if(count!=1)return 5;
                    service.Dispatch(true,true,Point.Empty,400);
                    service.Dispatch(false,true,new Point(100,-100),500);
                    service.Dispatch(true,true,Point.Empty,600);
                    service.Dispatch(false,true,new Point(1,-63),640);
                    service.Dispatch(true,true,Point.Empty,700);
                    service.Dispatch(false,true,new Point(0,-70),3000);
                    if(count!=1)return 6;
                    service.Dispatch(true,true,Point.Empty,3100);
                    service.Toggle.PerformClick();
                    service.Dispatch(false,true,new Point(0,-100),3300);
                    if(count!=1 || service.Enabled)return 7;
                }
                using(var reopened=new GestureService(folder,actions,()=>true))
                    if(reopened.Enabled)return 8;
                Console.WriteLine("gestures: opt-in, conflict, late modifier, threshold, diagonal, timeout, disable mid-drag and restart ok");
                return 0;
            }
            finally { Directory.Delete(folder,true); }
        }
    }
}

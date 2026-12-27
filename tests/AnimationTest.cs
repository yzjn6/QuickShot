using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;

namespace QuickShot
{
    static class AnimationTest
    {
        static void Test(string extension,string payload)
        {
            string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+extension);
            using(var workspace=new PinWorkspace())
            {
                try
                {
                    File.WriteAllBytes(path,Convert.FromBase64String(payload));
                    workspace.Import(new DataObject(DataFormats.FileDrop,new[]{path}));
                }
                finally { File.Delete(path); }
                var pin=(PinWindow)Application.OpenForms[0];
                var doc=pin.Document;
                var clip=doc.Animation;
                if(clip==null || clip.Count!=2 || clip.Delay!=120 || doc.Image.GetPixel(3,3).R<240)
                    throw new Exception("first frame");
                var watch=System.Diagnostics.Stopwatch.StartNew();
                while(clip.Delay==120 && watch.ElapsedMilliseconds<1500)
                {
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(5);
                }
                if(clip.Delay!=240 || doc.Image.GetPixel(3,3).B<240)throw new Exception("second frame");
                var menu=((ToolStripMenuItem)pin.ContextMenuStrip.Items[1]).DropDownItems;
                menu[1].PerformClick();
                if(!clip.Paused || clip.Delay!=120)throw new Exception("previous");
                menu[2].PerformClick();
                pin.Close();
                workspace.Restore();
                pin=(PinWindow)Application.OpenForms[0];
                if(pin.Document.Animation!=clip || !clip.Paused || clip.Delay!=240)throw new Exception("restore");
                ((ToolStripMenuItem)pin.ContextMenuStrip.Items[1]).DropDownItems[3].PerformClick();
                if(doc.Animation!=null || doc.Image.GetPixel(3,3).B<240)throw new Exception("freeze");
                Console.WriteLine(extension+" playback, delays, step, restore, freeze ok");
            }
        }

        [STAThread]
        static int Main()
        {
            Test(".gif","R0lGODlhDAAIAIEAAP8AAAAAAAAAAAAAACH/C05FVFNDQVBFMi4wAwEAAAAh+QQADAAAACwAAAAADAAIAAAIEgABCBxIsKDBgwgTKlzIsGHBgAAh+QQBGAABACwAAAAADAAIAIEAAP8AAAAAAAAAAAAIEgABCBxIsKDBgwgTKlzIsGHBgAA7");
            try { PinAnimation.CheckSize(1920,1080,100); return 1; }
            catch(InvalidDataException) {}
            return 0;
        }
    }
}

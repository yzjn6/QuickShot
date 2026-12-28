using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;

namespace QuickShot
{
    static class AnimationTest
    {
        static readonly MediaTool tool=new MediaTool(Environment.GetEnvironmentVariable("QUICKSHOT_FFMPEG") ?? Path.GetFullPath("tools/ffmpeg.exe"));
        static void Test(string extension,string payload)
        {
            string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+extension);
            using(var workspace=new PinWorkspace())
            {
                try
                {
                    workspace.WebPDecoder=tool;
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
                string folder=Path.Combine(Path.GetTempPath(),"QuickShotAnimation-"+Guid.NewGuid().ToString("N"));
                workspace.LoadSession(folder);
                if (Directory.Exists(folder)) throw new InvalidOperationException("Reading default pin preferences must not create a profile.");
                workspace.SetRestore(true);
                using(var second=new PinWorkspace())
                {
                    if(second.LoadSession(folder)!=0)throw new Exception("session read");
                    var restored=((PinWindow)Application.OpenForms[1]).Document.Animation;
                    if(restored==null || !restored.Paused || restored.Delay!=240 || restored.Current.GetPixel(3,3).B<240)
                        throw new Exception("animation session");
                    restored.Step(1);
                    if(restored.Delay!=120 || restored.Current.GetPixel(3,3).R<240)throw new Exception("frame bytes");
                }
                var directory=Path.Combine(folder,"pins");
                var frames=Directory.GetFiles(directory,"*.frames")[0];
                File.WriteAllBytes(frames,new byte[0]);
                using(var fallback=new PinWorkspace())
                {
                    if(fallback.LoadSession(folder)!=1 || fallback.Count!=1)throw new Exception("static fallback");
                }
                workspace.SetRestore(false);
                if(File.Exists(frames))throw new Exception("stale animation");
                File.Delete(Path.Combine(directory,"session.json"));
                Directory.Delete(directory);
                Directory.Delete(folder);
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
            Test(".png","iVBORw0KGgoAAAANSUhEUgAAAAwAAAAICAYAAADN5B7xAAAACGFjVEwAAAACAAAAAPONk3AAAAAaZmNUTAAAAAAAAAAMAAAACAAAAAAAAAAAAAMAGQAAf4b5yQAAABpJREFUeJxj/M/A8J+BBMBEimIQGNXAQAQAABXqAg7L4QBkAAAAGmZjVEwAAAABAAAADAAAAAgAAAAAAAAAAAAGABkAACwVnG0AAAAeZmRBVAAAAAJ4nGNkYPj/n4EEwESKYhAY1cBABAAAE+wCDhTU6GkAAAAASUVORK5CYII=");
            Test(".webp","UklGRoQAAABXRUJQVlA4WAoAAAACAAAACwAABwAAQU5JTQYAAAAAAAAAAABBTk1GKAAAAAAAAAAAAAsAAAcAAHgAAAJWUDhMDwAAAC8LwAEABxD9j/4HIqL/AQBBTk1GKAAAAAAAAAAAAAsAAAcAAPAAAABWUDhMDwAAAC8LwAEABxDR//4HIqL/AQA=");
            var partial=Convert.FromBase64String("UklGRoQAAABXRUJQVlA4WAoAAAACAAAADwAADwAAQU5JTQYAAAAAAAAAAABBTk1GKAAAAAAAAAAAAA8AAA8AAHgAAAJWUDhMDwAAAC8PwAMABxD9j/4HIqL/AQBBTk1GKAAAAAMAAAMAAAMAAAMAAPAAAABWUDhMDwAAAC8DwAAABxDR//4HIqL/AQA=");
            using(var stream=new MemoryStream(partial))
            using(var clip=new AnimatedWebP(stream).Decode(tool))
            {
                clip.Step(1);
                if(clip.Current.GetPixel(7,7).B!=255 || clip.Current.GetPixel(2,2).R!=255)return 5;
            }
            partial[100]=255;
            try { using(var stream=new MemoryStream(partial))new AnimatedWebP(stream).Decode(tool); return 6; }
            catch(InvalidDataException) {}
            Console.WriteLine("WebP variable-size patches and malformed bounds ok");
            var patch=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAwAAAAICAYAAADN5B7xAAAACGFjVEwAAAADAAAAAM7tusAAAAAaZmNUTAAAAAAAAAAMAAAACAAAAAAAAAAAAAIAGQAAQubQeQAAABpJREFUeJxj/M/A8J+BBMBEimIQGNXAQAQAABXqAg7L4QBkAAAAGmZjVEwAAAABAAAABAAAAAQAAAABAAAAAQACABkCAbcJCKwAAAAZZmRBVAAAAAJ4nGNkYPj/nwEJMCFziBMAAIHTAgZKj/BgAAAAGmZjVEwAAAADAAAAAwAAAAMAAAAGAAAAAQACABkAAZCtKBUAAAAYZmRBVAAAAAR4nGNk+M/wnwEKmGAMDA4ASFQCBJm+swAAAAAASUVORK5CYII=");
            using(var stream=new MemoryStream(patch))
            using(var clip=AnimatedPng.Read(stream))
            {
                clip.Step(1);
                if(clip.Current.GetPixel(2,2).B!=255 || clip.Current.GetPixel(7,2).R!=255)return 2;
                clip.Step(1);
                if(clip.Current.GetPixel(2,2).R!=255 || clip.Current.GetPixel(7,2).G!=255)return 3;
            }
            patch[100]^=1;
            try { using(var stream=new MemoryStream(patch))AnimatedPng.Read(stream); return 4; }
            catch(InvalidDataException) {}
            Console.WriteLine("APNG patch, previous disposal and checksum ok");
            try { PinAnimation.CheckSize(1920,1080,100); return 1; }
            catch(InvalidDataException) {}
            return 0;
        }
    }
}

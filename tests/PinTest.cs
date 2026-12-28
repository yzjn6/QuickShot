using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;

namespace QuickShot
{
    internal sealed partial class PinWindow
    {
        internal static bool CheckText()
        {
            var area=new Rectangle(60,60,300,160);
            var doc=new PinDocument(new Bitmap(300,160),area,null,null);
            doc.Recognized=new System.Collections.Generic.List<RecognizedLine> {
                new RecognizedLine { Text="截图测试",Bounds=new Rectangle(40,20,80,20) }
            };
            using(var pin=new PinWindow(doc))
            {
                pin.Show();
                pin.ReadPin();
                foreach (double scale in new[]{.5,1,2})
                {
                    pin.ResizeAt(scale,Point.Empty);
                    var start=pin.Location;
                    var a=new MouseEventArgs(MouseButtons.Left,1,(int)(90*scale),(int)(30*scale),0);
                    var b=new MouseEventArgs(MouseButtons.Left,1,(int)(70*scale),(int)(30*scale),0);
                    pin.Capture=true;
                    pin.OnMouseDown(a);
                    pin.OnMouseMove(b);
                    pin.OnMouseUp(b);
                    pin.Capture=false;
                    if (pin.firstLetter<0 || pin.letters.Range(pin.firstLetter,pin.lastLetter)!="图测" ||
                        pin.Location!=start || !pin.ClientRectangle.Contains(pin.CopyBounds())) return false;
                    using (var canvas=new Bitmap(pin.Width,pin.Height))
                    {
                        pin.DrawToBitmap(canvas,pin.ClientRectangle);
                        if (canvas.GetPixel((int)(70*scale),(int)(30*scale)).B<40 ||
                            doc.Image.GetPixel(70,30).A!=0) return false;
                    }
                }
                pin.PassThrough=true;
                if (pin.firstLetter>=0 || pin.PinHit(new Point(140,60),false)>=0) return false;
                pin.PassThrough=false;
                pin.Capture=true;
                pin.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,140,60,0));
                pin.Capture=false;
                if (pin.firstLetter>=0 || pin.selectingLetters) return false;
                pin.Close();
            }
            return true;
        }
    }

    internal sealed partial class CaptureForm
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr WindowFromPoint(Point point);

        [STAThread]
        static int Main()
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException+=delegate(object sender,System.Threading.ThreadExceptionEventArgs e) {
                Console.Error.WriteLine(e.Exception.Message+e.Exception.StackTrace); Environment.Exit(91);
            };
            if (!PinWindow.CheckText()) return 32;
            Console.WriteLine("pin text selection reverse, 50/100/200%, pass-through and capture loss ok");
            var work=new Rectangle(-1024,0,1024,768);
            var same=new Rectangle(-120,688,120,80);
            var prior=new System.Collections.Generic.List<Rectangle>();
            for (int i=0;i<20;i++)
            {
                var next=new Rectangle(PinWorkspace.Cascade(same,work,prior),same.Size);
                if (!work.Contains(next) || prior.Contains(next)) return 39;
                prior.Add(next);
            }
            Console.WriteLine("20 cascaded pins at negative screen edge ok");
            var area = new Rectangle(0,0,480,320);
            string folder = Path.Combine(Path.GetTempPath(), "QuickShot.Test." + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder,"quick-directory.txt"),folder);
            using (var savePin=new PinWindow(new PinDocument(new Bitmap(80,40),new Rectangle(0,0,80,40),null,null),folder))
            {
                savePin.Document.Image.SetPixel(7,8,Color.Coral);
                savePin.ResizeAt(2,Point.Empty);
                savePin.Opacity=.45;
                var path=savePin.SavePinQuick();
                using (var original=new Bitmap(path))
                    if (original.Size!=new Size(80,40) || original.GetPixel(7,8).ToArgb()!=Color.Coral.ToArgb()) return 33;
                File.Delete(path);
                UserSettings.Update(folder,s=>s.PinView=new PinViewOptions {
                    MinPercent=50, MaxPercent=150, ShiftOpacity=true, FitOnDoubleClick=true });
                savePin.ViewOptions=PinViewOptions.Load(folder);
                savePin.ResizeAt(5,Point.Empty);
                if (savePin.Zoom!=1.5 || !savePin.ViewOptions.FitOnDoubleClick) return 34;
                savePin.AdjustWheel(120,Point.Empty,Keys.Shift);
                if (Math.Abs(savePin.Opacity-.55)>.01 || savePin.Zoom!=1.5) return 35;
                savePin.ResizeAt(.2,Point.Empty);
                if (savePin.Zoom!=.5) return 36;
                savePin.FitPin(new Rectangle(-210,20,100,80));
                if (savePin.Bounds!=new Rectangle(-210,35,100,50))return 37;
                savePin.Locked=true;
                savePin.FitPin(new Rectangle(0,0,40,20));
                if (savePin.Left!=-210 || savePin.Zoom!=1.25) return 38;
                UserSettings.Update(folder,s=>s.PinView=null);
                Console.WriteLine("pin preferences, wheel modifier, fit, negative origin and lock ok");
            }
            Console.WriteLine("pin quick save ignores zoom and opacity ok");
            using (var workspace = new PinWorkspace())
            {
                var screen = new Bitmap(area.Width, area.Height);
                using (var g = Graphics.FromImage(screen)) g.Clear(Color.Gold);
                using (var form = new CaptureForm(screen, area, false, folder))
                {
                    form.Pin = workspace.Add;
                    form.Show();
                    form._sel = new Rectangle(80, 60, 200, 140);
                    form._selected = true;
                    form._shapes.Add(new ShapeRect { Start = new Point(100, 80), End = new Point(140, 120),
                        Color = Color.Blue, Filled = true });
                    form.ShowToolbar();
                    form.PinSelection();
                }
                if (workspace.Count != 1) return 1;
                var pin = (PinWindow)Application.OpenForms[0];
                if (pin.Document.Layers.Count != 1 || pin.Document.Original.GetPixel(30,30).ToArgb() != Color.Gold.ToArgb()
                    || pin.Document.Image.GetPixel(30,30).ToArgb() != Color.Blue.ToArgb()) return 2;
                PinDocument updated = null;
                using (var editor = EditDocument(pin.Document, area, doc => updated = doc, folder))
                {
                    editor.Show();
                    Rectangle selection = editor._sel;
                    if (editor._shapes.Count != 1 || editor.CropGrip(selection.Location) != 0) return 14;
                    var layer = editor._shapes[0];
                    if (layer.Id != pin.Document.Layers[0].Id) return 17;
                    var before = layer.Snapshot();
                    layer.Color = Color.Red;
                    editor.Record(0, before, layer);
                    var unrelated = new ShapeRect();
                    editor._shapes.Insert(0, unrelated);
                    editor.Undo();
                    if (editor._shapes[0] != unrelated || editor._shapes[1].Id != layer.Id ||
                        editor._shapes[1].Color != Color.Blue) return 18;
                    editor.Redo();
                    if (editor._shapes[1].Color != Color.Red) return 19;
                    editor._shapes.RemoveAt(0);
                    editor.CopyAndQuit();
                }
                using (updated)
                {
                    if (updated == null || updated.Image.GetPixel(30,30).ToArgb() != Color.Red.ToArgb() ||
                        pin.Document.Image.GetPixel(30,30).ToArgb() != Color.Blue.ToArgb()) return 15;
                    using (var editor = EditDocument(updated, area, doc => { throw new Exception("cancel"); }, folder))
                    {
                        editor.Show();
                        editor.BackToViewing();
                        if (!editor.IsDisposed) return 16;
                    }
                }
                pin.ResizeAt(2, new Point(50,40));
                if (pin.Bounds != new Rectangle(30,20,400,280)) return 3;
                using (var lower = new Form { StartPosition = FormStartPosition.Manual, Bounds = pin.Bounds,
                    FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false })
                {
                    lower.TopMost = true;
                    lower.Show();
                    pin.Pinned = false;
                    pin.Pinned = true;
                    pin.BringToFront();
                    Point point = pin.PointToScreen(new Point(120, 100));
                    if (WindowFromPoint(point) != pin.Handle) return 11;
                    pin.PassThrough = true;
                    if (WindowFromPoint(point) != lower.Handle) {
                        Console.WriteLine("hit={0}, pin={1}, lower={2}", WindowFromPoint(point), pin.Handle, lower.Handle);
                        return 12;
                    }
                    workspace.DisablePassThrough();
                    if (WindowFromPoint(point) != pin.Handle) return 13;
                }
                pin.Locked = true;
                pin.Pinned = false;
                pin.Opacity = 0.65;
                workspace.Toggle();
                if (pin.Visible) return 8;
                workspace.Toggle();
                if (!pin.Visible) return 9;
                pin.Close();
                workspace.Restore();
                pin = (PinWindow)Application.OpenForms[0];
                if (pin.Zoom != 2 || !pin.Locked || pin.Pinned || Math.Abs(pin.Opacity - 0.65) > 0.01 ||
                    pin.Document.Image.GetPixel(30,30).ToArgb() != Color.Blue.ToArgb()) return 10;
                pin.DestroyPermanently = true;
                pin.Close();
                workspace.Restore();
                if (workspace.Count != 0) return 4;
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, "source.png");
                using (var source = new Bitmap(84, 52))
                {
                    source.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                    var data = new DataObject();
                    data.SetData(DataFormats.FileDrop, new string[] { path });
                    data.SetData(DataFormats.Bitmap, new Bitmap(42, 26));
                    workspace.Import(data);
                    File.Delete(path);
                    if (((PinWindow)Application.OpenForms[0]).Document.Image.Width != 84) return 5;
                    workspace.Import(new DataObject(DataFormats.Bitmap, source));
                }
                if (workspace.Count != 2 || ((PinWindow)Application.OpenForms[1]).Document.Image.Width != 84) return 6;
                var first = (PinWindow)Application.OpenForms[0];
                var second = (PinWindow)Application.OpenForms[1];
                first.Hide();
                Action restore = workspace.HideForCapture();
                if (first.Visible || second.Visible) return 20;
                restore();
                if (first.Visible || !second.Visible) return 21;
                const string link="https://example.invalid/a.png";
                workspace.Import(new DataObject(DataFormats.Text,link));
                var card=((PinWindow)Application.OpenForms[2]).Document;
                if(card.SourceText!=link || !card.Sensitive)return 7;
                workspace.Import(new DataObject(DataFormats.UnicodeText,"#0fa"));
                var swatch=((PinWindow)Application.OpenForms[3]).Document;
                if(swatch.Image.GetPixel(4,4).ToArgb()!=Color.FromArgb(0,255,170).ToArgb())return 31;
                using(var rgb=PinCards.Render("rgb(12, 34, 56)"))
                    if(rgb.GetPixel(10,10).ToArgb()!=Color.FromArgb(12,34,56).ToArgb())return 32;
                using(var code=PinCards.Render("if (a && b) {\n\t测试();\n}"))
                    if(code.GetPixel(1,1).R>50 || code.Height<=60)return 33;
                try { PinCards.Render(new string('x',32001)); return 34; }
                catch(InvalidDataException) {}
                string sample=System.IO.Path.GetTempFileName();
                try
                {
                    File.WriteAllText(sample,"fixture");
                    using(File.Open(sample,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
                        workspace.Import(new DataObject(DataFormats.FileDrop,new[] { sample }));
                    var fileCard=((PinWindow)Application.OpenForms[4]).Document;
                    if(!fileCard.Sensitive || fileCard.SourceFile!=sample || fileCard.Image.Height<65)return 35;
                }
                finally { File.Delete(sample); }
                Console.WriteLine("locked file metadata and path ok");
                Console.WriteLine("literal URL, code, RGB, hex, size limit and private text cards ok");
            }
            Guid id;
            using (var workspace = new PinWorkspace())
            {
                workspace.LoadSession(folder);
                if (workspace.RestoreEnabled) return 22;
                var doc = new PinDocument(new Bitmap(120,80),new Rectangle(30,30,120,80),null,null);
                doc.Group="项目 A";
                id = doc.Id;
                workspace.Add(doc);
                var pin = (PinWindow)Application.OpenForms[0];
                pin.ResizeAt(2,Point.Empty);
                pin.Locked = true;
                pin.PassThrough = true;
                workspace.IsSensitive = delegate { return true; };
                workspace.Add(new PinDocument(new Bitmap(80,80),new Rectangle(30,30,80,80),null,null));
                workspace.SetRestore(true);
            }
            using (var workspace = new PinWorkspace())
            {
                if (workspace.LoadSession(folder) != 0 || workspace.Count != 1) return 23;
                var pin = (PinWindow)Application.OpenForms[0];
                if (pin.Document.Group!="项目 A" || pin.Document.Id != id || pin.Zoom != 2 || !pin.Locked || !pin.PassThrough) return 24;
                workspace.SetRestore(false);
            }
            using (var workspace = new PinWorkspace())
            {
                workspace.LoadSession(folder);
                if (workspace.Count != 0 || workspace.RestoreEnabled) return 25;
            }
            using (var workspace=new PinWorkspace())
            {
                var group=new System.Collections.Generic.List<PinWindow>();
                var other=new System.Collections.Generic.List<PinWindow>();
                for (int i=0;i<20;i++)
                {
                    var doc=new PinDocument(new Bitmap(90,60),new Rectangle(50+i*12,50+i*9,90,60),null,null);
                    doc.Group=i%2==0?"A":"B";
                    workspace.Add(doc);
                    var pin=(PinWindow)Application.OpenForms[Application.OpenForms.Count-1];
                    (doc.Group=="A"?group:other).Add(pin);
                }
                var before=other.ConvertAll(w=>w.Bounds);
                workspace.Arrange(group,PinWorkspace.Arrangement.Grid);
                for (int i=0;i<group.Count;i++)
                    for (int j=0;j<i;j++) if (group[i].Bounds.IntersectsWith(group[j].Bounds)) return 26;
                group[0].Locked=true;
                if (workspace.Arrange(group,PinWorkspace.Arrangement.Left).Count!=1) return 27;
                if (group.Exists(w=>!w.Locked && w.Left!=group[1].Left)) return 28;
                workspace.Arrange(group,PinWorkspace.Arrangement.Hide);
                if (group.Exists(w=>w.Visible)) return 29;
                workspace.Arrange(group,PinWorkspace.Arrangement.Show);
                if (group.Exists(w=>!w.Visible)) return 30;
                for (int i=0;i<other.Count;i++)
                    if (!other[i].Visible || other[i].Bounds!=before[i]) return 31;
                workspace.SwitchGroup("A");
                if (group.Exists(p=>!p.Visible) || other.Exists(p=>p.Visible)) return 40;
                workspace.Toggle(); workspace.Toggle();
                if (other.Exists(p=>p.Visible)) return 41;
                var expected=group[0].Document.Id;
                group[0].Close();
                other[0].Close();
                workspace.Restore();
                var restored=(PinWindow)Application.OpenForms[Application.OpenForms.Count-1];
                if (restored.Document.Id!=expected || !restored.Visible) return 42;
                workspace.Restore();
                if (workspace.Count!=19) return 43;
                workspace.SwitchGroup(null);
                workspace.Restore();
                if (workspace.Count!=20) return 44;
                Console.WriteLine("20 pins: grid, lock, align, group visibility, scoped restore and isolation ok");
            }
            Console.WriteLine("pin crop/layers/zoom/lifetime/session/privacy ok");
            return 0;
        }
    }
}

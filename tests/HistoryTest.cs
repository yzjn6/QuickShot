using System;
using System.Drawing;
using System.IO;
namespace QuickShot
{
    internal sealed partial class CaptureForm
    {
        internal void ShiftArrowAndSave()
        {
            EnterDragMode();
            SelectShape(_shapes[0]);
            var msg=new System.Windows.Forms.Message();
            ProcessCmdKey(ref msg,System.Windows.Forms.Keys.Shift|System.Windows.Forms.Keys.Right);
            QuickSave();
        }
    }

    static class HistoryTest
    {
        [STAThread]
        static int Main()
        {
            string folder = Path.Combine(Path.GetTempPath(), "QuickShot.Test." + Guid.NewGuid().ToString("N"));
            var store = new HistoryStore(folder);
            using (var doc = new PinDocument(new Bitmap(90,60), new Rectangle(-80,0,90,60), new Bitmap(90,60),
                new ShapeBase[] { new ShapeNumber { Value=17 } }))
            {
                store.Sensitive = true;
                store.Record(doc, "private", null);
                if (Directory.Exists(folder)) return 1;
                store.Sensitive = false;
                var screen = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                store.Record(doc, "copy", null, CaptureRegion.Create(screen));
                var saved = new HistoryStore(folder).LastRegion();
                if (saved.Resolve() != screen) return 9;
                saved.Layout += "changed";
                if (!saved.Resolve().IsEmpty) return 10;
                saved = CaptureRegion.Create(screen);
                saved.X = int.MaxValue;
                if (!saved.Resolve().IsEmpty) return 11;
                var first = store.Entries()[0];
                var indexPath=Path.ChangeExtension(store.Preview(first.Id),".ocr");
                store.IndexRecognized(first.Id,"OFF");
                if (File.Exists(indexPath))return 22;
                store.Configure(new HistoryOptions { IndexText=true });
                store.Sensitive=true;
                store.IndexRecognized(first.Id,"private");
                if (File.Exists(indexPath))return 23;
                store.Sensitive=false;
                store.IndexRecognized(first.Id,"TraceLineAlpha");
                if (new HistoryStore(folder).Entries()[0].SearchText!="TraceLineAlpha")return 24;
                store.SetTags(first.Id,"客户， UI,ui、  客户 ");
                if(new HistoryStore(folder).Entries()[0].Tags!="客户，UI") return 18;
                store.Sensitive=true;
                try { store.SetTags(first.Id,"blocked"); return 19; } catch(InvalidOperationException) {}
                store.Sensitive=false;
                using (var pins = new PinWorkspace())
                using (var view = new HistoryWindow(store, pins))
                {
                    view.Show();
                    System.Windows.Forms.Application.DoEvents();
                    var list = (HistoryWindow.PreviewList)view.Controls[0];
                    if (list.Items.Count != 1 || list.Items[0].ImageIndex != 0) return 8;
                    var query=(System.Windows.Forms.TextBox)view.Controls[1].Controls[1];
                    query.Text="unknown";
                    if (list.Items.Count!=0) return 20;
                    query.Text="tracelinealpha";
                    if (list.Items.Count!=1)return 25;
                    query.Text="客户";
                    if (list.Items.Count!=1 || list.Items[0].SubItems[3].Text!="客户，UI") return 21;
                    view.Close();
                }
                using (var loaded = store.Load(first.Id))
                    if (loaded.Layers.Count != 0 || loaded.Original != null) return 2;
                store.Configure(new HistoryOptions { Count=10, Editable=true });
                if (File.Exists(indexPath) || store.Entries()[0].Tags!="客户，UI")return 26;
                File.WriteAllText(Path.Combine(folder,"quick-directory.txt"),folder);
                var start=new Point(10,10);
                var area=new Rectangle(0,0,160,90);
                using (var arrowDoc=new PinDocument(new Bitmap(160,90),area,new Bitmap(160,90),
                    new ShapeBase[] { new ShapeArrow { Start=start,End=new Point(120,55),ArrowSize=16,Color=Color.Red } }))
                    store.Record(arrowDoc,"复制",null,CaptureRegion.Create(screen));
                var parent=store.Entries().Find(e=>e.Action=="复制");
                using (var source=store.Load(parent.Id))
                using (var editor=CaptureForm.EditDocument(source,new Rectangle(0,0,640,400),delegate(PinDocument next){next.Dispose();},folder))
                {
                    editor.History=store;
                    editor.HistoryParent=parent;
                    editor.ShiftArrowAndSave();
                }
                var revision=new HistoryStore(folder).Entries().Find(e=>e.ParentId==parent.Id);
                if (revision==null || revision.Number!=2 || revision.Family!=parent.Id ||
                    revision.Region.Resolve()!=screen || !File.Exists(revision.ExportPath)) return 12;
                using (var old=store.Load(parent.Id))
                using (var changed=store.Load(revision.Id))
                {
                    var before=(ShapeArrow)old.Layers[0];
                    var after=(ShapeArrow)changed.Layers[0];
                    if (before.Start!=start || after.Start.X-changed.Area.X!=20 || after.Id!=before.Id) return 13;
                }
                store.Delete(new[]{parent.Id});
                using (var changed=store.Load(revision.Id)) if (changed.Layers.Count!=1) return 14;
                File.Delete(revision.ExportPath);
                Console.WriteLine("arrow edit, version link, original coordinates, export and independent child ok");
                store.Configure(new HistoryOptions { Count=1, Editable=true });
                string exported = Path.Combine(folder, "export.png");
                doc.Image.Save(exported, System.Drawing.Imaging.ImageFormat.Png);
                store.Record(doc, "save", exported);
                store = new HistoryStore(folder);
                var items = store.Entries();
                if (items.Count != 1 || items[0].Id == first.Id || File.Exists(store.Preview(first.Id))) return 3;
                using (var loaded = store.Load(items[0].Id))
                    if (loaded.Layers.Count != 1 || loaded.Original == null) return 4;
                string bad = Path.Combine(Path.GetDirectoryName(store.Preview(first.Id)), Guid.NewGuid().ToString("N") + ".json");
                File.WriteAllText(bad, "{broken");
                if (store.Entries().Count != 1) return 5;
                store.Delete(new Guid[] { items[0].Id });
                if (!File.Exists(exported) || store.Entries().Count != 0 || !File.Exists(bad)) return 6;
                File.Delete(exported);
                File.Delete(bad);
                store.Record(doc,"past",null);
                var past=store.Entries()[0];
                past.Created=DateTime.UtcNow.AddDays(-8);
                JsonFile.Write(Path.ChangeExtension(store.Preview(past.Id),".json"),past);
                if (new HistoryStore(folder).Entries().Count!=1) return 15;
                store.Configure(new HistoryOptions { Days=7 });
                if (new HistoryStore(folder).Entries().Count!=0 || File.Exists(store.Preview(past.Id))) return 16;
                try { store.Configure(new HistoryOptions { Days=-1 }); return 17; }
                catch (InvalidDataException) { }
                Console.WriteLine("age retention opt-in, expiry and invalid setting ok");
                store.Configure(new HistoryOptions { Enabled=false });
                new HistoryStore(folder).Record(doc, "off", null);
                if (store.Entries().Count != 0) return 7;
                Console.WriteLine("history privacy, flattening, retention, reload, corruption and independent deletion ok");
            }
            return 0;
        }
    }
}

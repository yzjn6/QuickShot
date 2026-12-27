using System;
using System.Drawing;
using System.IO;
namespace QuickShot
{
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
                using (var pins = new PinWorkspace())
                using (var view = new HistoryWindow(store, pins))
                {
                    view.Show();
                    System.Windows.Forms.Application.DoEvents();
                    var list = (HistoryWindow.PreviewList)view.Controls[0];
                    if (list.Items.Count != 1 || list.Items[0].ImageIndex != 0) return 8;
                    view.Close();
                }
                using (var loaded = store.Load(first.Id))
                    if (loaded.Layers.Count != 0 || loaded.Original != null) return 2;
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
                store.Configure(new HistoryOptions { Enabled=false });
                new HistoryStore(folder).Record(doc, "off", null);
                if (store.Entries().Count != 0) return 7;
                Console.WriteLine("history privacy, flattening, retention, reload, corruption and independent deletion ok");
            }
            return 0;
        }
    }
}

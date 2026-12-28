using System;
using System.Drawing;
using System.IO;

namespace QuickShot
{
    static class ProjectTest
    {
        static int Main()
        {
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".qsp");
            Point a = new Point(-1200, -40), b = new Point(-1150, 30);
            var line = new ShapeLine { BrushWidth=9, SemiTransparent=true };
            line.AddPoint(a); line.AddPoint(b);
            var shapes = new ShapeBase[] {
                new ShapeRect { Start=a, End=b, Filled=true },
                new ShapeEllipse { Start=b, End=a, StrokeWidth=12 },
                new ShapeArrow { Start=a, End=b, ArrowSize=21 },
                new ShapeNumber { Target=a, Center=b, Value=17 },
                new ShapeText { Text="中文\n第二行", Position=a, Bold=true, Italic=true },
                new ShapeMosaic { RectStart=a, RectEnd=b },
                new ShapeEraser { RectStart=b, RectEnd=a },
                line,
                new ShapeHighlight { BrushWidth=20, Color=Color.Yellow },
                new ShapeSpotlight { Start=a,End=b },
                new ShapeMagnify { Start=a,End=b,Source=b,Factor=5,IncludeLayers=false },
                new ShapeArrow { Start=a,End=b,Mode=ArrowMode.Double },
                new ShapeArrow { Start=b,End=a,Mode=ArrowMode.Line },
                new ShapeArrow { Start=a,End=b,Mode=ArrowMode.Dimension },
                new ShapeArrow { Start=a,End=b,Mode=ArrowMode.Curve,BendOffset=new Point(-5,12),Caption="查看详情" }
            };
            try
            {
                using (var doc = new PinDocument(new Bitmap(240,160), new Rectangle(-1250,-60,240,160), new Bitmap(240,160), shapes))
                {
                    doc.Original.SetPixel(10, 15, Color.Blue);
                    doc.Image.SetPixel(10, 15, Color.Red);
                    ProjectFile.Write(path, doc, true);
                    using (var loaded = ProjectFile.Read(path))
                    {
                        if (loaded.Area != doc.Area || loaded.Layers.Count != shapes.Length) return 1;
                        for (int i=0; i<shapes.Length; i++)
                            if (loaded.Layers[i].Id != shapes[i].Id || loaded.Layers[i].GetType() != shapes[i].GetType()) return 2;
                        if (((ShapeNumber)loaded.Layers[3]).Target != a || ((ShapeText)loaded.Layers[4]).Text != "中文\n第二行"
                            || !((ShapeText)loaded.Layers[4]).Italic || ((ShapeLine)loaded.Layers[7]).Points[1] != b
                            || ((ShapeMosaic)loaded.Layers[5]).RectEnd != b) return 3;
                        for(int i=11;i<=13;i++)
                            if((int)((ShapeArrow)loaded.Layers[i]).Mode!=i-10)return 8;
                        if(((ShapeArrow)loaded.Layers[14]).Caption!="查看详情")return 10;
                        if(((ShapeArrow)loaded.Layers[14]).Bend!=((ShapeArrow)shapes[14]).Bend)return 9;
                        var lens=(ShapeMagnify)loaded.Layers[10];
                        if (lens.Source!=b || lens.Factor!=5 || lens.IncludeLayers) return 7;
                        if (loaded.Original.GetPixel(10,15).ToArgb()!=Color.Blue.ToArgb()) return 4;
                    }
                    ProjectFile.Write(path, doc, false);
                    using (var flat = ProjectFile.Read(path))
                        if (flat.Original != null || flat.Layers.Count != 0 || flat.Image.GetPixel(10,15).ToArgb()!=Color.Red.ToArgb()) return 5;
                    using (var file = File.OpenWrite(path)) file.SetLength(24);
                    try { using (var damaged = ProjectFile.Read(path)) return 6; }
                    catch (IOException) { }
                    Console.WriteLine("project: 11 layer types, negative origin, original, flat export, truncation ok");
                }
            }
            finally { File.Delete(path); }
            return 0;
        }
    }
}

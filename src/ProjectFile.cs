using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

namespace QuickShot
{
    // Private versioned container. Coordinates are local to the image on disk.
    internal static class ProjectFile
    {
        const int Magic = 0x31505351; // QSP1
        const int MaxPoints = 2000000;

        internal static void Write(string path, PinDocument doc, bool editable)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new BinaryWriter(stream))
                {
                    writer.Write(Magic);
                    PointTo(writer, doc.Area.Location);
                    WriteImage(writer, doc.Image);
                    bool layers = editable && doc.Original != null;
                    writer.Write(layers);
                    if (layers)
                    {
                        WriteImage(writer, doc.Original);
                        writer.Write(doc.Layers.Count);
                        foreach (var shape in doc.Layers)
                            WriteShape(writer, CaptureForm.Translate(shape, new Size(-doc.Area.X, -doc.Area.Y)));
                    }
                    stream.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal static PinDocument Read(string path)
        {
            using (var input = File.OpenRead(path))
            using (var reader = new BinaryReader(input))
            {
                if (reader.ReadInt32() != Magic) throw new InvalidDataException("未知工程版本");
                Point origin = ReadPoint(reader);
                Bitmap image = null, original = null;
                try
                {
                    image = ReadImage(reader);
                    var shapes = new List<ShapeBase>();
                    if (reader.ReadBoolean())
                    {
                        original = ReadImage(reader);
                        if (original.Size != image.Size) throw new InvalidDataException();
                        int count = Limit(reader.ReadInt32(), 0, 10000);
                        int remaining = MaxPoints;
                        var ids = new HashSet<Guid>();
                        for (int i = 0; i < count; i++)
                        {
                            var shape = ReadShape(reader, ref remaining);
                            if (!ids.Add(shape.Id) || shape.Id == Guid.Empty) throw new InvalidDataException();
                            shapes.Add(CaptureForm.Translate(shape, new Size(origin)));
                        }
                    }
                    if (input.Position != input.Length) throw new InvalidDataException();
                    return new PinDocument(image, new Rectangle(origin, image.Size), original, shapes);
                }
                catch
                {
                    if (image != null) image.Dispose();
                    if (original != null) original.Dispose();
                    throw;
                }
            }
        }

        static void WriteImage(BinaryWriter writer, Bitmap image)
        {
            using (var buffer = new MemoryStream())
            {
                image.Save(buffer, ImageFormat.Png);
                writer.Write((int)buffer.Length);
                writer.Write(buffer.GetBuffer(), 0, (int)buffer.Length);
            }
        }

        static int BigEndian(byte[] bytes, int offset)
        {
            return bytes[offset] << 24 | bytes[offset + 1] << 16 | bytes[offset + 2] << 8 | bytes[offset + 3];
        }

        static Bitmap ReadImage(BinaryReader reader)
        {
            int size = Limit(reader.ReadInt32(), 33, 256 * 1024 * 1024);
            if (size > reader.BaseStream.Length - reader.BaseStream.Position) throw new EndOfStreamException();
            byte[] bytes = reader.ReadBytes(size);
            if (BigEndian(bytes, 0) != unchecked((int)0x89504e47) || BigEndian(bytes, 12) != 0x49484452)
                throw new InvalidDataException();
            int w = Limit(BigEndian(bytes, 16), 1, 65535);
            int h = Limit(BigEndian(bytes, 20), 1, 65535);
            if ((long)w * h > 64000000) throw new InvalidDataException();
            using (var buffer = new MemoryStream(bytes))
            using (var decoded = new Bitmap(buffer))
            {
                if (decoded.Width != w || decoded.Height != h) throw new InvalidDataException();
                return decoded.Clone(new Rectangle(0, 0, w, h), PixelFormat.Format32bppArgb);
            }
        }

        static int Limit(int value, int min, int max)
        {
            if (value < min || value > max) throw new InvalidDataException("工程数据超出范围");
            return value;
        }

        static float Positive(BinaryReader reader)
        {
            float value = reader.ReadSingle();
            if (!(value > 0 && value <= 4096)) throw new InvalidDataException();
            return value;
        }

        static void PointTo(BinaryWriter writer, Point p) { writer.Write(p.X); writer.Write(p.Y); }
        static Point ReadPoint(BinaryReader reader)
        {
            return new Point(Limit(reader.ReadInt32(), -1000000, 1000000), Limit(reader.ReadInt32(), -1000000, 1000000));
        }

        static void WriteShape(BinaryWriter w, ShapeBase s)
        {
            w.Write(s.Id.ToByteArray());
            w.Write(s.Color.ToArgb());
            var r = s as ShapeRect;
            var e = s as ShapeEllipse;
            var a = s as ShapeArrow;
            var n = s as ShapeNumber;
            var t = s as ShapeText;
            var lens=s as ShapeMagnify;
            if (lens!=null)
            {
                w.Write(11); PointTo(w,lens.Start); PointTo(w,lens.End); w.Write(lens.StrokeWidth);
                w.Write(lens.Factor); w.Write(lens.Connector); w.Write(lens.IncludeLayers); w.Write(lens.Source.HasValue);
                if (lens.Source.HasValue) PointTo(w,lens.Source.Value);
            }
            else if (r != null) { w.Write(r is ShapeSpotlight ? 10 : 1); PointTo(w,r.Start); PointTo(w,r.End); w.Write(r.StrokeWidth); w.Write(r.Filled); }
            else if (e != null) { w.Write(2); PointTo(w,e.Start); PointTo(w,e.End); w.Write(e.StrokeWidth); w.Write(e.Filled); }
            else if (a != null)
            {
                bool labelled=!string.IsNullOrEmpty(a.Caption);
                w.Write(labelled?13:a.Mode==ArrowMode.Single?3:12);
                PointTo(w,a.Start); PointTo(w,a.End); w.Write(a.ArrowSize); w.Write(a.Filled);
                if(labelled || a.Mode!=ArrowMode.Single)w.Write((int)a.Mode);
                if(a.Mode==ArrowMode.Curve)
                {
                    w.Write(a.BendOffset.HasValue);
                    if(a.BendOffset.HasValue)PointTo(w,a.BendOffset.Value);
                }
                if(labelled)
                {
                    var label=Encoding.UTF8.GetBytes(a.Caption);
                    w.Write(label.Length); w.Write(label);
                }
            }
            else if (n != null)
            {
                w.Write(4); PointTo(w,n.Center); w.Write(n.Radius); w.Write(n.Value); w.Write(n.Filled);
                w.Write(n.Target.HasValue);
                if (n.Target.HasValue) PointTo(w,n.Target.Value);
            }
            else if (t != null)
            {
                w.Write(5); PointTo(w,t.Position); w.Write(t.FontSize); w.Write(t.Bold); w.Write(t.Italic);
                byte[] text = Encoding.UTF8.GetBytes(t.Text);
                w.Write(text.Length); w.Write(text);
            }
            else
            {
                var b = (ShapeBrushBase)s;
                var m = b as ShapeMosaic;
                var x = b as ShapeEraser;
                if (m != null) { w.Write(6); w.Write(m.RectMode); PointTo(w,m.RectStart); PointTo(w,m.RectEnd); }
                else if (x != null) { w.Write(7); w.Write(x.RectMode); PointTo(w,x.RectStart); PointTo(w,x.RectEnd); }
                else if (b is ShapeHighlight) w.Write(9);
                else { w.Write(8); w.Write(((ShapeLine)b).SemiTransparent); }
                w.Write(b.BrushWidth); w.Write(b.Points.Count);
                foreach (Point point in b.Points) PointTo(w,point);
            }
        }

        static ShapeBase ReadShape(BinaryReader r, ref int remaining)
        {
            var id = new Guid(r.ReadBytes(16));
            Color color = Color.FromArgb(r.ReadInt32());
            ShapeBase shape;
            int kind=r.ReadInt32();
            switch (kind)
            {
                case 11:
                    var lens=new ShapeMagnify { Start=ReadPoint(r),End=ReadPoint(r),StrokeWidth=Limit(r.ReadInt32(),1,16),
                        Factor=Limit(r.ReadInt32(),2,8),Connector=r.ReadBoolean(),IncludeLayers=r.ReadBoolean() };
                    if (r.ReadBoolean()) lens.Source=ReadPoint(r);
                    shape=lens;
                    break;
                case 10: shape = new ShapeSpotlight { Start=ReadPoint(r), End=ReadPoint(r), StrokeWidth=Limit(r.ReadInt32(),1,4096), Filled=r.ReadBoolean() }; break;
                case 1: shape = new ShapeRect { Start=ReadPoint(r), End=ReadPoint(r), StrokeWidth=Limit(r.ReadInt32(),1,4096), Filled=r.ReadBoolean() }; break;
                case 2: shape = new ShapeEllipse { Start=ReadPoint(r), End=ReadPoint(r), StrokeWidth=Limit(r.ReadInt32(),1,4096), Filled=r.ReadBoolean() }; break;
                case 13:
                case 12: shape=new ShapeArrow { Start=ReadPoint(r),End=ReadPoint(r),ArrowSize=Limit(r.ReadInt32(),1,4096),
                    Filled=r.ReadBoolean(),Mode=(ArrowMode)Limit(r.ReadInt32(),kind==13?0:1,4) };
                    var curved=(ShapeArrow)shape;
                    if(curved.Mode==ArrowMode.Curve && r.ReadBoolean())curved.BendOffset=ReadPoint(r);
                    if(kind==13)
                    {
                        int bytes=Limit(r.ReadInt32(),1,320);
                        var label=r.ReadBytes(bytes);
                        if(label.Length!=bytes)throw new EndOfStreamException();
                        curved.Caption=new UTF8Encoding(false,true).GetString(label);
                    }
                    break;
                case 3: shape = new ShapeArrow { Start=ReadPoint(r), End=ReadPoint(r), ArrowSize=Limit(r.ReadInt32(),1,4096), Filled=r.ReadBoolean() }; break;
                case 4:
                    var n = new ShapeNumber { Center=ReadPoint(r), Radius=Positive(r), Value=r.ReadInt32(), Filled=r.ReadBoolean() };
                    if (r.ReadBoolean()) n.Target=ReadPoint(r);
                    shape = n;
                    break;
                case 5:
                    var t = new ShapeText { Position=ReadPoint(r), FontSize=Positive(r), Bold=r.ReadBoolean(), Italic=r.ReadBoolean() };
                    int length = Limit(r.ReadInt32(),0,1048576);
                    byte[] text = r.ReadBytes(length);
                    if (text.Length != length) throw new EndOfStreamException();
                    t.Text = new UTF8Encoding(false,true).GetString(text);
                    shape = t;
                    break;
                case 6: shape = new ShapeMosaic { RectMode=r.ReadBoolean(), RectStart=ReadPoint(r), RectEnd=ReadPoint(r) }; break;
                case 7: shape = new ShapeEraser { RectMode=r.ReadBoolean(), RectStart=ReadPoint(r), RectEnd=ReadPoint(r) }; break;
                case 9: shape = new ShapeHighlight(); break;
                case 8: shape = new ShapeLine { SemiTransparent=r.ReadBoolean() }; break;
                default: throw new InvalidDataException();
            }
            var brush = shape as ShapeBrushBase;
            if (brush != null)
            {
                brush.BrushWidth = Limit(r.ReadInt32(),0,4096);
                int count = Limit(r.ReadInt32(),0,remaining);
                remaining -= count;
                for (int i=0; i<count; i++) brush.Points.Add(ReadPoint(r));
            }
            shape.Id = id;
            shape.Color = color;
            return shape;
        }
    }
}

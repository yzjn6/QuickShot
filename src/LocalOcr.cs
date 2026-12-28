using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace QuickShot
{
    internal sealed class RecognizedLine
    {
        internal string Text;
        internal double? Confidence;
        internal Rectangle Bounds;
        internal List<RecognizedLine> Words;
    }

    internal static class LocalOcr
    {
        internal static List<string> Languages()
        {
            var tags = new List<string>();
            foreach (var language in OcrEngine.AvailableRecognizerLanguages) tags.Add(language.LanguageTag);
            tags.Sort(StringComparer.OrdinalIgnoreCase);
            string chinese = tags.Find(tag => tag.StartsWith("zh-Hans", StringComparison.OrdinalIgnoreCase));
            if (chinese != null) { tags.Remove(chinese); tags.Insert(0,chinese); }
            return tags;
        }

        internal static List<RecognizedLine> Read(Bitmap source, string language, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var engine = OcrEngine.TryCreateFromLanguage(new Language(language));
            if (engine == null) throw new InvalidOperationException("请在 Windows 语言设置中安装对应的文字识别包。");
            int limit = (int)Math.Min(3072U,OcrEngine.MaxImageDimension);
            var lines = new List<RecognizedLine>();
            const int overlap = 112;
            int step = limit - overlap * 2;
            if (step < 1) throw new NotSupportedException("系统 OCR 图像尺寸限制过小。");
            for (int y=0; y<source.Height; y+=step)
                for (int x=0; x<source.Width; x+=step)
                {
                    token.ThrowIfCancellationRequested();
                    var core = new Rectangle(x,y,step,step);
                    var tile = Rectangle.Intersect(Rectangle.Inflate(core,overlap,overlap),new Rectangle(Point.Empty,source.Size));
                    using (var image = Pixels(source,tile))
                    {
                        var op = engine.RecognizeAsync(image);
                        try
                        {
                            using (var done = new ManualResetEvent(false))
                            using (token.Register(delegate { op.Cancel(); }))
                            {
                                op.Completed = delegate { done.Set(); };
                                done.WaitOne();
                                token.ThrowIfCancellationRequested();
                                var result = op.GetResults();
                                foreach (var line in result.Lines)
                                {
                                    Rectangle box = Rectangle.Empty;
                                    var words = new List<string>();
                                    var parts = new List<RecognizedLine>();
                                    foreach (var word in line.Words)
                                    {
                                        var rect = word.BoundingRect;
                                        var bounds = Rectangle.FromLTRB(tile.X+(int)rect.X,tile.Y+(int)rect.Y,
                                            tile.X+(int)Math.Ceiling(rect.Right),tile.Y+(int)Math.Ceiling(rect.Bottom));
                                        if (!core.Contains(bounds.Left+bounds.Width/2,bounds.Top+bounds.Height/2)) continue;
                                        box = box.IsEmpty ? bounds : Rectangle.Union(box,bounds);
                                        words.Add(word.Text);
                                        parts.Add(new RecognizedLine { Text=word.Text, Bounds=bounds });
                                    }
                                    if (words.Count > 0) lines.Add(new RecognizedLine { Bounds=box, Text=Join(words), Words=parts });
                                }
                            }
                        }
                        finally { op.Close(); }
                    }
                }
            lines.Sort(delegate(RecognizedLine a, RecognizedLine b) {
                int diff = a.Bounds.Top.CompareTo(b.Bounds.Top);
                return diff == 0 ? a.Bounds.Left.CompareTo(b.Bounds.Left) : diff;
            });
            return lines;
        }

        internal static string Join(List<string> words)
        {
            var text = new System.Text.StringBuilder();
            foreach (var word in words)
            {
                if (word.Length == 0) continue;
                if (text.Length > 0 && text[text.Length-1] < 128 && word[0] < 128) text.Append(' ');
                text.Append(word);
            }
            return text.ToString();
        }

        static SoftwareBitmap Pixels(Bitmap source, Rectangle tile)
        {
            using (var bitmap = new Bitmap(tile.Width,tile.Height,PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.White);
                    g.DrawImage(source,new Rectangle(Point.Empty,tile.Size),tile,GraphicsUnit.Pixel);
                }
                byte[] pixels = new byte[tile.Width*tile.Height*4];
                var data = bitmap.LockBits(new Rectangle(Point.Empty,tile.Size),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                try { Marshal.Copy(data.Scan0,pixels,0,pixels.Length); }
                finally { bitmap.UnlockBits(data); }
                using (var writer = new DataWriter())
                {
                    writer.WriteBytes(pixels);
                    return SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(), BitmapPixelFormat.Bgra8,
                        tile.Width,tile.Height,BitmapAlphaMode.Ignore);
                }
            }
        }
    }
}

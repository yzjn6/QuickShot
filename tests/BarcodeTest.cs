using System;
using System.Drawing;
using System.Runtime.CompilerServices;
namespace QuickShot
{
    static class BarcodeTest
    {
        [STAThread]
        static int Main()
        {
            BarcodeWindow.Initialize();
            return Test();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static int Test()
        {
            const string url = "https://example.invalid/no-open?x=2026";
            foreach (var kind in new[] { ZXing.BarcodeFormat.QR_CODE, ZXing.BarcodeFormat.CODE_128, ZXing.BarcodeFormat.EAN_13, ZXing.BarcodeFormat.DATA_MATRIX })
            {
                string data = kind==ZXing.BarcodeFormat.EAN_13 ? "4006381333931" : url;
                var writer = new ZXing.BarcodeWriter { Format=kind };
                writer.Options.Width = kind==ZXing.BarcodeFormat.DATA_MATRIX ? 360 : 680;
                writer.Options.Height = 360;
                using (var raw = writer.Write(data))
                using (var image = new Bitmap(raw.Width+60,raw.Height+60))
                {
                    using (var g=Graphics.FromImage(image)) { g.Clear(Color.White); g.DrawImageUnscaled(raw,30,30); }
                    for (int turn=0;turn<4;turn++)
                    {
                        Console.WriteLine(kind+" "+turn);
                        var codes = BarcodeWindow.Decode(image);
                        if (codes.Length != 1 || codes[0].Text != data || codes[0].Kind != kind.ToString() ||
                            codes[0].Bounds.IsEmpty) return 1;
                        var box = codes[0].Bounds;
                        if (!new RectangleF(0,0,image.Width,image.Height).Contains(box)) return 3;
                        if (kind==ZXing.BarcodeFormat.CODE_128 || kind==ZXing.BarcodeFormat.EAN_13)
                            if ((box.Width > box.Height) != (turn%2==0)) return 4;
                        var plan = new RedactionPlan(image.Size);
                        plan.AddCodes(codes);
                        using (var masked = plan.Flatten(image))
                            if (BarcodeWindow.Decode(masked).Length != 0) return 5;
                        image.RotateFlip(RotateFlipType.Rotate90FlipNone);
                    }
                }
            }
            using (var empty = new Bitmap(220,160))
                if (BarcodeWindow.Decode(empty).Length != 0) return 2;
            return 0;
        }
    }
}

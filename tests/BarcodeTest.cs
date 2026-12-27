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
            const string data = "https://example.invalid/no-open?x=2026";
            foreach (var kind in new[] { ZXing.BarcodeFormat.QR_CODE, ZXing.BarcodeFormat.CODE_128 })
            {
                var writer = new ZXing.BarcodeWriter { Format=kind };
                writer.Options.Width = 680;
                writer.Options.Height = 360;
                using (var image = writer.Write(data))
                {
                    var codes = BarcodeWindow.Decode(image);
                    if (codes.Length != 1 || codes[0].Text != data || codes[0].Kind != kind.ToString() ||
                        codes[0].Bounds.Width < 1) return 1;
                    Console.WriteLine(codes[0].Kind + " payload and bounds ok");
                }
            }
            using (var empty = new Bitmap(220,160))
                if (BarcodeWindow.Decode(empty).Length != 0) return 2;
            return 0;
        }
    }
}

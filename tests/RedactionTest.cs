using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
namespace QuickShot
{
    static class RedactionTest
    {
        [STAThread]
        static int Main()
        {
            using (var source=new Bitmap(850,480))
            using (var font=new Font("Microsoft YaHei",30))
            {
                using (var g=Graphics.FromImage(source))
                {
                    g.Clear(Color.White);
                    g.DrawString("13800001234",font,Brushes.Black,20,20);
                    g.DrawString("13800001234",font,Brushes.Black,20,130);
                }
                var plan=new RedactionPlan(source.Size);
                plan.AddText(LocalOcr.Read(source,"en-US",CancellationToken.None));
                if (plan.Items.Count!=2 || plan.Items[0].Group!=plan.Items[1].Group) return 1;
                plan.Toggle(plan.Items[0],true);
                if (plan.Items.Exists(x=>x.Enabled)) return 2;
                plan.Toggle(plan.Items[0],true);
                plan.AddText(new[] {
                    new RecognizedLine { Text="账号: TEST-001",Bounds=new Rectangle(10,230,300,40) },
                    new RecognizedLine { Text="account: TEST-001",Bounds=new Rectangle(10,290,300,40) },
                    new RecognizedLine { Text="user@example.invalid",Bounds=new Rectangle(10,350,300,40) }
                });
                if (plan.Items.Count!=5 || plan.Items[2].Group!=plan.Items[3].Group) return 3;
                plan.AddCodes(new[] {new BarcodeWindow.Code { Text="local",Bounds=new RectangleF(650,200,90,90) }});
                plan.AddManual(new Rectangle(-15,410,100,40));
                using (var result=plan.Flatten(source))
                using (var stream=new MemoryStream())
                {
                    result.Save(stream,ImageFormat.Png);
                    stream.Position=0;
                    using (var decoded=new Bitmap(stream))
                    {
                        foreach (var item in plan.Items)
                            for (int y=item.Area.Top;y<item.Area.Bottom;y++)
                                for (int x=item.Area.Left;x<item.Area.Right;x++)
                                    if (decoded.GetPixel(x,y).ToArgb()!=Color.Black.ToArgb()) return 4;
                        if (decoded.GetPixel(810,410).ToArgb()!=Color.White.ToArgb()) return 5;
                    }
                }
                Console.WriteLine("local OCR, linked duplicate values, accounts, mail, manual mask and flattened PNG ok");
                return 0;
            }
        }
    }
}

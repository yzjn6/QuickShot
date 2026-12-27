using System;
using System.Drawing;
using System.IO;
using System.Threading;

namespace QuickShot
{
    static class FormulaTest
    {
        static void Wait(FormulaWindow dialog)
        {
            var watch=System.Diagnostics.Stopwatch.StartNew();
            do
            {
                System.Windows.Forms.Application.DoEvents();
                Thread.Sleep(8);
                if(watch.ElapsedMilliseconds>30000)throw new TimeoutException();
            } while(dialog.Busy);
        }

        [STAThread]
        static int Main(string[] args)
        {
            var engine=new FormulaEngine(args[0],Path.GetFullPath("tools/formula.py"));
            using(var formula=engine.Render("x^2+y^2=z^2",CancellationToken.None))
            {
                PinDocument pinned=null;
                using(var dialog=new FormulaWindow(formula,d=>pinned=d,engine))
                {
                    dialog.Show();
                    Wait(dialog);
                    if(!dialog.HasPreview || !dialog.Latex.Text.Contains("x"))return 5;
                    dialog.Latex.Text=@"\frac{a}{b}+\sqrt{x}";
                    if(dialog.HasPreview || dialog.PinResult.Enabled)return 6;
                    dialog.UpdatePreview.PerformClick();
                    Wait(dialog);
                    if(!dialog.HasPreview)return 7;
                    dialog.PinResult.PerformClick();
                }
                using(pinned)
                    if(pinned==null || !pinned.Sensitive || pinned.SourceText!=@"\frac{a}{b}+\sqrt{x}" ||
                        pinned.Image.Height<=formula.Height)return 8;
                using(var dialog=new FormulaWindow(formula,null,engine))
                {
                    dialog.Show();
                    dialog.Close();
                    Wait(dialog);
                    if(!dialog.IsDisposed)return 9;
                }
                Console.WriteLine("formula window, manual correction, stale preview guard, pin and close during OCR ok");
                string text=engine.Read(formula,CancellationToken.None);
                Console.WriteLine("local model: "+text);
                if(text.Replace(" ","").Replace("{","").Replace("}","")!="x^2+y^2=z^2")return 1;
                using(var preview=engine.Render(text,CancellationToken.None))
                    if(preview.Size!=formula.Size)return 2;
            }
            Console.WriteLine("testing unsupported command");
            try { using(var failed=engine.Render(@"\input{external}",CancellationToken.None))return 3; }
            catch(InvalidDataException) {}
            Console.WriteLine("testing cancellation");
            using(var cancel=new CancellationTokenSource(100))
            {
                try { using(var late=engine.Render("a+b",cancel.Token))return 4; }
                catch(OperationCanceledException) {}
            }
            Console.WriteLine("local math OCR, LaTeX rendering, unsupported command rejection and cancellation ok");
            return 0;
        }
    }
}

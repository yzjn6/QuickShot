using System;
using System.Drawing;
using System.IO;
using System.Threading;

namespace QuickShot
{
    static class FormulaTest
    {
        [STAThread]
        static int Main(string[] args)
        {
            var engine=new FormulaEngine(args[0],Path.GetFullPath("tools/formula.py"));
            using(var formula=engine.Render("x^2+y^2=z^2",CancellationToken.None))
            {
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

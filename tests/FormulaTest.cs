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
            } while(dialog.Busy || (dialog.ClosingRequested && !dialog.IsDisposed));
        }

        [STAThread]
        static int Main(string[] args)
        {
            System.Windows.Forms.Control.CheckForIllegalCrossThreadCalls=true;
            System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.CatchException);
            System.Windows.Forms.Application.ThreadException+=delegate(object sender,ThreadExceptionEventArgs e) {
                Console.Error.WriteLine("UI failure "+e.Exception.GetType().Name+" "+e.Exception.Message);
                Console.Error.WriteLine(e.Exception.StackTrace);
                Environment.Exit(91);
            };
            AppDomain.CurrentDomain.UnhandledException+=delegate(object sender,UnhandledExceptionEventArgs e) {
                Console.Error.WriteLine("process failure "+e.ExceptionObject.GetType().Name);
                Environment.Exit(92);
            };
            try { return Run(args); }
            catch(Exception ex) { Console.Error.WriteLine(ex.GetType().Name+" "+ex.Message+" "+ex.StackTrace); return 90; }
        }

        static int Run(string[] args)
        {
            var engine=new FormulaEngine(args[0],Path.GetFullPath("tools/formula.py"));
            if(args.Length>1)
            {
                using(var src=new Bitmap(80,60))
                for(int i=0;i<70;i++)
                using(var dlg=new FormulaWindow(src,null,new FormulaEngine(args[0],"missing")))
                {
                    dlg.Show();
                    Wait(dlg);
                    dlg.Latex.ReadOnly=true;
                    dlg.Latex.Text="x^2";
                    dlg.Latex.ReadOnly=false;
                    dlg.Close();
                    Wait(dlg);
                }
                Console.WriteLine("70 show/close ok");
                return 0;
            }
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
                    Wait(dialog);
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
                for(int i=0;i<12;i++)
                using(var dialog=new FormulaWindow(formula,null,engine))
                {
                    dialog.Latex.HandleCreated+=delegate { dialog.Close(); };
                    dialog.Show();
                    Wait(dialog);
                    if(!dialog.IsDisposed)return 10;
                }
                using(var dialog=new FormulaWindow(formula,null,engine))
                {
                    dialog.Show();
                    System.Windows.Forms.Application.DoEvents();
                    if(!dialog.Busy)return 11;
                    dialog.Close();
                    dialog.Close();
                    Wait(dialog);
                    if(!dialog.IsDisposed)return 12;
                }
                using(var dialog=new FormulaWindow(null,d=>d.Dispose(),engine))
                using(var timer=new System.Windows.Forms.Timer { Interval=60 })
                {
                    int ticks=0;
                    timer.Tick+=delegate {
                        if(++ticks>400)throw new TimeoutException("modal pin");
                        if(ticks==1)
                        {
                            dialog.Latex.Text=@"\frac{1}{2}";
                            dialog.UpdatePreview.PerformClick();
                        }
                        else if(!dialog.Busy)
                        {
                            if(!dialog.PinResult.Enabled)throw new Exception("missing modal preview");
                            timer.Stop();
                    dialog.PinResult.PerformClick();
                        }
                    };
                    timer.Start();
                    dialog.ShowDialog();
                    if(!dialog.ClosingRequested || dialog.Busy)return 13;
                }
                Console.WriteLine("modal preview and pin close ok");
                Console.WriteLine("child HandleCreated close x12 and repeated close with active OCR ok");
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

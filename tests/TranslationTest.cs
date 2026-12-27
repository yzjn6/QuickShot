using System;
using System.Net;
using System.Threading;
using System.Windows.Forms;

namespace QuickShot
{
    static class TranslationTest
    {
        [STAThread]
        static int Main(string[] args)
        {
            using(var window=new TranslationWindow("local fixture"))
            {
                window.Show();
                Application.DoEvents();
                window.Close();
            }
            foreach(string invalid in new[] { "http://example.invalid", "file:///C:/local",
                "https://user:secret@example.invalid", "https://example.invalid/?q=1" })
            {
                try { Translation.Endpoint(invalid); return 1; }
                catch(ArgumentException) {}
            }
            var uri=Translation.Endpoint(args[0]);
            try { Translation.Send(uri,"blocked","en","zh",false,CancellationToken.None); return 2; }
            catch(InvalidOperationException) {}
            try { Translation.Send(new Uri(uri,"/redirect"),"fixture","en","zh",true,CancellationToken.None); return 3; }
            catch(System.IO.InvalidDataException) {}
            using(var cancel=new CancellationTokenSource(400))
            {
                try { Translation.Send(new Uri(uri,"/slow"),"fixture","en","zh",true,cancel.Token); return 4; }
                catch(WebException) { if(!cancel.IsCancellationRequested)return 5; }
                catch(OperationCanceledException) {}
            }
            if(Translation.Send(uri,"fixture","en","zh",true,CancellationToken.None)!="测试译文")return 6;
            Console.WriteLine("opt-in, endpoint validation, redirect refusal, cancellation and retry ok");
            return 0;
        }
    }
}

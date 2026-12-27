using System;
using System.IO;
using System.Threading.Tasks;
namespace QuickShot
{
    static class RecipeTest
    {
        [STAThread]
        static int Main()
        {
            string folder=Path.Combine(Path.GetTempPath(),"QuickShot-actions-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var book=new RecipeBook();
                var item=new CaptureRecipe { Name="截图并留存",Scope=CaptureScope.Monitor,Edit=false,
                    Steps={OutputStep.QuickSave,OutputStep.Copy,OutputStep.Pin} };
                book.Items.Add(item);
                book.Write(folder);
                var loaded=RecipeBook.Read(folder).Items[0];
                if(loaded.Id!=item.Id || loaded.Edit || loaded.Scope!=CaptureScope.Monitor || loaded.Summary()!=item.Summary())return 1;
                item.Steps.Add(OutputStep.CopyText);
                try { book.Write(folder); return 2; } catch(InvalidDataException) {}
                item.Steps[3]=(OutputStep)100;
                try { book.Write(folder); return 3; } catch(InvalidDataException) {}
                if(RecipeBook.Read(folder).Items[0].Steps.Count!=3)return 4;
                var run=new RecipeRun(loaded);
                loaded.Steps.Clear();
                int saves=0,pins=0,copies=0;
                Func<OutputStep,Task<string>> op=step=>{
                    if(step==OutputStep.QuickSave)saves++;
                    if(step==OutputStep.Pin)pins++;
                    if(step==OutputStep.Copy && ++copies==1)throw new IOException("busy");
                    return Task.FromResult(step.ToString());
                };
                run.Execute(op,delegate {},()=>false).GetAwaiter().GetResult();
                if(run.Failure==null || saves!=1 || pins!=0 || copies!=1)return 5;
                run.Execute(op,delegate {},()=>false).GetAwaiter().GetResult();
                if(!run.Complete || saves!=1 || pins!=1 || copies!=2 || run.Failure!=null)return 6;
                Console.WriteLine("action round trip, allowlist, clipboard conflict, snapshot and exact retry ok");
                return 0;
            }
            finally { Directory.Delete(folder,true); }
        }
    }
}

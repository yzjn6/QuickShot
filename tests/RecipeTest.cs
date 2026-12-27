using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Threading.Tasks;
namespace QuickShot
{
    internal sealed partial class CaptureForm
    {
        internal void ConfirmRecipeTest() { CopyAndQuit(); }
    }
    internal sealed partial class RecipeEditor
    {
        internal void SimulateEdit()
        {
            name.Text="测试组合";
            scope.SelectedIndex=(int)CaptureScope.Selection;
            edit.Checked=true;
            down.PerformClick();
            choices[OutputStep.Pin].PerformClick();
            ((Button)AcceptButton).PerformClick();
        }
    }

    internal sealed partial class QuickShotContext
    {
        internal bool CheckMenu(string folder,Guid expected)
        {
            RefreshActions(folder);
            if (actionKeys.Count!=1 || actionItems.Count!=1 || menu.Items[1]!=actionItems[0]) return false;
            actionItems[0].PerformClick();
            Application.DoEvents();
            if (active==null || active.Recipe==null || active.Recipe.Id!=expected) return false;
            active.Close();
            new RecipeBook().Write(folder);
            RefreshActions(folder);
            return actionKeys.Count==0 && actionItems.Count==0 && manageActions.DropDownItems.Count==1;
        }
    }

    static class RecipeTest
    {
        [STAThread]
        static int Main()
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException+=delegate(object sender,System.Threading.ThreadExceptionEventArgs e) {
                Console.Error.WriteLine(e.Exception.Message+e.Exception.StackTrace); Environment.Exit(91);
            };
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
                File.WriteAllText(Path.Combine(folder,"quick-directory.txt"),folder);
                foreach (bool edit in new[] { false,true })
                {
                    var image=new Bitmap(760,360);
                    using (var g=Graphics.FromImage(image)) g.Clear(Color.Coral);
                    using (var form=new CaptureForm(image,new Rectangle(0,0,760,360),false,folder))
                    using (var timer=new Timer { Interval=5000 })
                    {
                        int delivered=0;
                        bool expired=false;
                        form.Recipe=new CaptureRecipe { Name="保存并贴图",Edit=edit,Steps={OutputStep.QuickSave,OutputStep.Pin} };
                        form.Pin=delegate(PinDocument doc) {
                            using (doc)
                            {
                                var files=Directory.GetFiles(folder,"*.png");
                                if (files.Length!=1) return;
                                using(var saved=new Bitmap(files[0]))
                                    if(saved.Size==doc.Image.Size && saved.Width==200 &&
                                        saved.GetPixel(20,20).ToArgb()==Color.Coral.ToArgb() &&
                                        saved.GetPixel(20,20)==doc.Image.GetPixel(20,20)) delivered++;
                                File.Delete(files[0]);
                            }
                        };
                        form.SelectRegion(new Rectangle(20,30,200,140));
                        if (edit) form.Shown+=delegate { form.BeginInvoke(new Action(form.ConfirmRecipeTest)); };
                        timer.Tick+=delegate { expired=true; form.Close(); };
                        timer.Start();
                        form.ShowDialog();
                        if (expired || delivered!=1) return 7;
                    }
                }
                Console.WriteLine("automatic and confirmed capture save and pin identical pixels once");
                CaptureRecipe created=null;
                using (var dialog=new RecipeEditor(null,r=>created=r,null))
                {
                    dialog.Shown+=delegate { dialog.BeginInvoke(new Action(dialog.SimulateEdit)); };
                    if (dialog.ShowDialog()!=DialogResult.OK || created==null ||
                        created.Steps[0]!=OutputStep.Copy || created.Steps[2]!=OutputStep.Pin) return 8;
                }
                new RecipeBook { Items={created} }.Write(folder);
                using(var identity=System.Security.Principal.WindowsIdentity.GetCurrent())
                using(var host=new QuickShotContext(Path.GetFileName(folder),identity.User,delegate {
                    return new CaptureForm(new Bitmap(680,300),new Rectangle(0,0,680,300),false,folder);
                }))
                    if (!host.CheckMenu(folder,created.Id)) return 9;
                Console.WriteLine("editor reorder, tray launch, key registration lifetime and deletion ok");
                return 0;
            }
            finally { Directory.Delete(folder,true); }
        }
    }
}

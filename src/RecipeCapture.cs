using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class CaptureForm
    {
        internal CaptureRecipe Recipe;
        bool autoQueued, executingRecipe;

        void ScheduleRecipe()
        {
            if (Recipe==null || Recipe.Edit || autoQueued || !_selected || !Visible) return;
            autoQueued=true;
            BeginInvoke(new Action(delegate {
                if (!IsDisposed && _selected && !GestureBusy) RunRecipe();
                else autoQueued=false;
            }));
        }

        async Task<string> OutputRecipeStep(OutputStep step, Bitmap image)
        {
            string path=null;
            switch (step)
            {
                case OutputStep.QuickSave:
                    using (var snapshot=(Bitmap)image.Clone())
                        path=await Task.Run(delegate { return ImageFiles.QuickSave(snapshot,_folder,DateTime.Now); });
                    break;
                case OutputStep.Copy:
                    if (!ClipboardImage.Set(image,Handle)) throw new InvalidOperationException("剪贴板正忙");
                    break;
                case OutputStep.Pin:
                    if (Pin==null) throw new InvalidOperationException("贴图服务不可用");
                    var crop=_sel;
                    crop.Offset(-_vs.X,-_vs.Y);
                    var original=_shapes.Count==0 ? null : ApplyMask(_screen.Clone(crop,_screen.PixelFormat));
                    var document=new PinDocument((Bitmap)image.Clone(),_sel,original,_shapes) { Recognized=ReadyText() };
                    try { Pin(document); }
                    catch { document.Dispose(); throw; }
                    break;
                case OutputStep.Ocr:
                case OutputStep.CopyText:
                    bool recognized;
                    bool quick=step==OutputStep.CopyText;
                    bool copied=OcrWindow.ShowResult(this,image,quick,out recognized);
                    if (!recognized || (quick && !copied))
                        throw new InvalidOperationException("未识别到文字或已取消");
                    break;
                default: throw new InvalidOperationException("未知输出步骤");
            }
            if (!IsDisposed) RecordOutput(image,CaptureRecipe.Label(step),path);
            return path ?? CaptureRecipe.Label(step);
        }

        async void RunRecipe()
        {
            if (executingRecipe || GestureBusy || !_selected || Recipe==null) return;
            executingRecipe=true;
            try
            {
                if (_textBox!=null) CommitText();
                var run=new RecipeRun(Recipe);
                using (var image=RenderResult())
                {
                    Enabled=false;
                    do
                    {
                        await run.Execute(step=>OutputRecipeStep(step,image),delegate {
                            if (!IsDisposed && run.Running)
                                InlineHint(run.Recipe.Name+"  "+(run.Results.Count+1)+"/"+run.Recipe.Steps.Count+
                                    "  "+CaptureRecipe.Label(run.Recipe.Steps[run.Results.Count]));
                        },delegate { return IsDisposed || Disposing; });
                        if (IsDisposed || Disposing) return;
                        if (run.Complete) { Quit(); return; }
                        string done=run.Results.Count==0 ? "" : "已完成  "+string.Join("、",run.Results)+"\n\n";
                        if (MessageBox.Show(this,done+run.Failure+"\n重试会从失败步骤继续。取消后返回编辑。",
                            run.Recipe.Name,MessageBoxButtons.RetryCancel,MessageBoxIcon.Warning)!=DialogResult.Retry)
                        {
                            Recipe=null;
                            ShowToolbar();
                            break;
                        }
                    } while (true);
                }
            }
            catch (Exception ex) { if (!IsDisposed) InlineHint(ex.Message); }
            finally
            {
                executingRecipe=false;
                if (!IsDisposed && !Disposing) Enabled=true;
            }
        }
    }
}

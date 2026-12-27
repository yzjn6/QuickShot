using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class QuickShotContext
    {
        readonly List<CaptureKey> actionKeys=new List<CaptureKey>();
        readonly List<ToolStripItem> actionItems=new List<ToolStripItem>();
        readonly ToolStripMenuItem manageActions=new ToolStripMenuItem("组合动作");
        RecipeEditor actionEditor;

        void AttachActions(string folder)
        {
            menu.Items.Add(manageActions);
            RefreshActions(folder);
        }

        void EditAction(string folder,CaptureRecipe current)
        {
            if (actionEditor!=null) { actionEditor.Activate(); return; }
            Action<CaptureRecipe> write=delegate(CaptureRecipe replacement) {
                var book=RecipeBook.Read(folder);
                if (current==null) book.Items.Add(replacement);
                else
                {
                    int index=book.Items.FindIndex(item=>item.Id==current.Id);
                    if (index<0) throw new InvalidOperationException("动作已被删除，请重新打开。");
                    if (replacement==null) book.Items.RemoveAt(index);
                    else book.Items[index]=replacement;
                }
                book.Write(folder);
            };
            using (actionEditor=new RecipeEditor(current,write,current==null ? null : new Action(delegate { write(null); })))
            {
                try
                {
                    if (actionEditor.ShowDialog()==DialogResult.OK && !stopping)
                    {
                        RefreshActions(folder);
                        if (current!=null && !actionItems.Exists(item=>current.Id.Equals(item.Tag)))
                            UserSettings.Update(folder,s=>s.KeysByAction.Remove("recipe-"+current.Id.ToString("N")));
                    }
                }
                catch(Exception ex) { tray.ShowBalloonTip(4000,"组合动作",ex.Message,ToolTipIcon.Warning); }
                finally { actionEditor=null; }
            }
        }

        void RefreshActions(string folder)
        {
            RecipeBook book;
            try { book=RecipeBook.Read(folder); }
            catch (Exception ex)
            {
                manageActions.DropDownItems.Clear();
                manageActions.DropDownItems.Add("重新读取动作",null,delegate { RefreshActions(folder); });
                manageActions.DropDownItems.Add(ex.Message).Enabled=false;
                return;
            }
            foreach (var keyBinding in actionKeys) keyBinding.Dispose();
            actionKeys.Clear();
            foreach (var item in actionItems) { menu.Items.Remove(item); item.Dispose(); }
            actionItems.Clear();
            while (manageActions.DropDownItems.Count>0)
            {
                var old=manageActions.DropDownItems[0];
                manageActions.DropDownItems.RemoveAt(0);
                old.Dispose();
            }
            manageActions.DropDownItems.Add("新建组合动作…",null,delegate {
                dispatcher.BeginInvoke(new Action(delegate { EditAction(folder,null); }));
            }).Enabled=book.Items.Count<12;
            int position=1;
            foreach (var entry in book.Items)
            {
                var recipe=entry.Snapshot();
                var binding=new CaptureKey(folder,delegate { StartAction(recipe); },
                    "recipe-"+recipe.Id.ToString("N"),recipe.Name,Keys.None);
                actionKeys.Add(binding);
                string warning=binding.Load();
                var command=new ToolStripMenuItem(recipe.Name) { Tag=recipe.Id,ToolTipText=recipe.Summary() };
                command.Click+=delegate { dispatcher.BeginInvoke(new Action(delegate { StartAction(recipe); })); };
                actionItems.Add(command);
                menu.Items.Insert(position++,command);
                var edit=new ToolStripMenuItem(recipe.Name);
                manageActions.DropDownItems.Add(edit);
                edit.DropDownItems.Add("编辑步骤…",null,delegate {
                    dispatcher.BeginInvoke(new Action(delegate { EditAction(folder,recipe); }));
                });
                Action shortcut=delegate {
                    command.ShortcutKeyDisplayString=binding.Current==Keys.None ? "" :
                        new KeysConverter().ConvertToString(binding.Current);
                };
                shortcut();
                edit.DropDownItems.Add(warning==null?"全局快捷键…":"快捷键未启用 · "+warning,null,delegate {
                    using(var dialog=binding.Settings()) dialog.ShowDialog();
                    shortcut();
                });
            }
        }

        void StartAction(CaptureRecipe recipe)
        {
            if (stopping || actionEditor!=null) return;
            Rectangle area=Rectangle.Empty;
            switch (recipe.Scope)
            {
                case CaptureScope.Desktop: area=SystemInformation.VirtualScreen; break;
                case CaptureScope.Monitor: area=Screen.FromPoint(Cursor.Position).Bounds; break;
                case CaptureScope.Window: area=WindowTargets.ForegroundArea(); break;
                case CaptureScope.Previous:
                    var saved=history.LastRegion();
                    if (saved!=null) area=saved.Resolve();
                    break;
            }
            if (recipe.Scope!=CaptureScope.Selection && area.IsEmpty)
                tray.ShowBalloonTip(2500,recipe.Name,"没有可用区域，请手动框选。",ToolTipIcon.Info);
            CaptureArea(area,recipe);
        }
    }
}

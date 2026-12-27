using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class CaptureForm
    {
        [STAThread]
        static int Main()
        {
            string folder=Path.Combine(Path.GetTempPath(),"QuickShot-settings-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string old=Path.Combine(folder,"Rect.txt");
                string hotkey=Path.Combine(folder,"capture-key.v1");
                string json=Path.Combine(folder,"settings.json");
                string blue=Color.Blue.ToArgb()+",7,1";
                File.WriteAllText(old,blue);
                File.WriteAllText(hotkey,((int)(Keys.Control|Keys.Alt|Keys.Shift|Keys.F7)).ToString());
                File.WriteAllText(Path.Combine(folder,"Line.txt"),"unreadable");
                using(var f=new CaptureForm(new Bitmap(140,80),new Rectangle(0,0,140,80),false,folder))
                {
                    f._tool=ToolKind.Rect;
                    f.RestoreTool();
                    Color restoredColor=f._color;
                    if(f._strokeWidth!=7 || restoredColor.ToArgb()!=Color.Blue.ToArgb() || !f._filled)return 1;
                    if(f._settings.ContainsKey(ToolKind.Line))return 2;
                    using(var key=new CaptureKey(folder,delegate {}))
                    {
                        using(var menu=new ContextMenuStrip())
                        {
                            menu.Items.Add("快速保存目录…");
                            menu.Items.Add("截图自动保存…");
                            menu.Items.Add("退出");
                            using(var ui=new SettingsWindow(folder,key,new CaptureKey[0],menu))
                            {
                                ui.Show();
                                ui.Search.Text="保存";
                                if(ui.Results.Items.Count!=2)return 11;
                                ui.Search.Text="箭头";
                                if(ui.Results.Items.Count!=1 || !ui.Results.Items[0].ToString().Contains("样式"))return 12;
                                ui.Search.Text="退出";
                                if(ui.Results.Items.Count!=0)return 13;
                            }
                        }
                        if(key.Load()!=null || key.Current!=(Keys.Control|Keys.Shift|Keys.Alt|Keys.F7))return 3;
                        if(key.Apply(Keys.None,true)!=null)return 4;
                    }
                    f._strokeWidth=9;
                    f.RememberTool();
                    f.SaveTools();
                }
                if(File.ReadAllText(old)!=blue || File.ReadAllText(Path.Combine(folder,"legacy-v1","Rect.txt"))!=blue)return 5;
                var current=UserSettings.Read(folder);
                if(current.KeysByAction["capture"]!="0" || !current.Styles["Rect"].Contains(",9,"))return 6;
                current.Styles["Rect"]="bad";
                current.Styles["Text"]="-1,30,2";
                JsonFile.Write(json,current);
                current=UserSettings.Read(folder);
                if(current.Styles["Rect"]!=blue || current.Styles["Text"]!="-1,30,2")return 7;
                File.WriteAllText(json,"{");
                current=UserSettings.Read(folder);
                if(current.Styles["Text"]!="-1,30,2" || Directory.GetFiles(folder,"*.damaged-*").Length!=2)return 8;
                current.Version=42;
                JsonFile.Write(json,current);
                string future=File.ReadAllText(json);
                try { UserSettings.Update(folder,v=>v.Styles.Clear()); return 9; }
                catch(IOException) {}
                if(File.ReadAllText(json)!=future)return 10;
                Console.WriteLine("legacy styles/hotkeys, merged updates, bad field, damaged JSON, backup and downgrade protection ok");
                return 0;
            }
            finally { Directory.Delete(folder,true); }
        }
    }
}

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
                            var group=new ToolStripMenuItem("保存选项");
                            group.DropDownItems.Add("快速保存目录…");
                            menu.Items.Add(group);
                            menu.Items.Add("截图自动保存…");
                            menu.Items.Add("退出");
                            using(var ui=new SettingsWindow(folder,key,new CaptureKey[0],menu))
                            {
                                ui.Show();
                                ui.Search.Text="保存";
                                if(ui.Results.Items.Count!=3)return 11;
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
                using(var page=new SaveSettings(folder))
                using(var bitmap=new Bitmap(24,24))
                {
                    page.Show();
                    var options=new SaveOptions { PrimaryQuick=true, Format=1,Quality=95,DarkBackground=true,
                        Quick="样本_{date}_{time}_{ms}",StopOnConflict=true,ForgetDirectory=true,CloseOnSave=true };
                    page.LoadOptions(options);
                    page.ApplyTo(folder);
                    File.WriteAllText(Path.Combine(folder,"quick-directory.txt"),folder);
                    var now=new DateTime(2026,12,27,16,58,59,123);
                    string path=ImageFiles.QuickSave(bitmap,folder,now);
                    if(Path.GetFileName(path)!="样本_20261227_165859_123.jpg" || !SaveOptions.Read(folder).PrimaryQuick)return 14;
                    using(var image=new Bitmap(path))
                        if(image.GetPixel(5,5).R>8 || image.RawFormat.Guid!=System.Drawing.Imaging.ImageFormat.Jpeg.Guid)return 15;
                    try { ImageFiles.QuickSave(bitmap,folder,now); return 16; }
                    catch(IOException) {}
                    File.WriteAllText(Path.Combine(folder,"ffmpeg-path.txt"),Environment.GetEnvironmentVariable("QUICKSHOT_FFMPEG")??Path.GetFullPath("tools/ffmpeg.exe"));
                    options.Format=2;
                    options.Quality=100;
                    page.LoadOptions(options);
                    page.ApplyTo(folder);
                    bitmap.SetPixel(12,12,Color.Coral);
                    bitmap.SetPixel(8,8,Color.FromArgb(128,0,255,0));
                    string webp=ImageFiles.QuickSave(bitmap,folder,now);
                    if(!webp.EndsWith(".webp"))return 19;
                    using(var stream=File.OpenRead(webp))
                    using(var clip=new AnimatedWebP(stream).Decode(WebPOutput.Configured(folder)))
                    {
                        if(clip.Current.GetPixel(12,12).ToArgb()!=Color.Coral.ToArgb() ||
                            clip.Current.GetPixel(0,0).A!=0 || clip.Current.GetPixel(8,8).A!=128)return 20;
                    }
                    Console.WriteLine("lossless WebP color and alpha 0/128/255 ok");
                    options.Manual="../bad";
                    page.LoadOptions(options);
                    try { page.ApplyTo(folder); return 17; }
                    catch(ArgumentException) {}
                    page.LoadOptions(new SaveOptions());
                    page.ApplyTo(folder);
                    var defaults=SaveOptions.Read(folder);
                    if(defaults.PrimaryQuick || defaults.CloseOnSave || defaults.ForgetDirectory || defaults.Format!=0)return 18;
                    Console.WriteLine("T32 primary reset, templates, JPEG background, collision and invalid path ok");
                }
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

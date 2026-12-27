using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QuickShot
{
    [DataContract]
    internal sealed class ArchiveOptions
    {
        [DataMember] internal int Version=1;
        [DataMember] internal string DirectoryName;
        [DataMember] internal bool Enabled, Copy, Pin, Recognize, Deduplicate;
        [DataMember] internal int Days=30, Megabytes=500;
        internal bool Accept(string action)
        {
            return Enabled && ((action=="复制" && Copy) || (action=="贴图" && Pin) || (action=="OCR" && Recognize));
        }

        internal void Validate()
        {
            if (Version!=1 || Days<1 || Days>3650 || Megabytes<1 || Megabytes>65536 ||
                string.IsNullOrWhiteSpace(DirectoryName) || !Path.IsPathRooted(DirectoryName) ||
                Path.GetFullPath(DirectoryName)!=DirectoryName ||
                (Enabled && !Copy && !Pin && !Recognize)) throw new InvalidDataException("请选择自动保存目录和至少一个触发动作。");
        }
    }

    internal sealed class AutoArchive : IDisposable
    {
        [DataContract]
        sealed class Record
        {
            [DataMember] internal Guid Id;
            [DataMember] internal DateTime Time;
            [DataMember] internal long Size;
            [DataMember] internal string Hash;
            internal string Name { get { return "QuickShot_"+Time.ToString("yyyyMMdd_HHmmss",System.Globalization.CultureInfo.InvariantCulture)+"_"+Id.ToString("N")+".png"; } }
        }

        readonly string config;
        readonly Action<string> warning;
        Task last=Task.FromResult(0);
        int queued;
        internal ArchiveOptions Options { get; private set; }

        internal AutoArchive(string folder,Action<string> warning)
        {
            this.warning=warning;
            config=Path.Combine(folder,"auto-save.json");
            Options=new ArchiveOptions { DirectoryName=Path.Combine(folder,"autosave"), Copy=true, Deduplicate=true };
            if (!File.Exists(config)) return;
            try
            {
                var options=JsonFile.Read<ArchiveOptions>(config);
                options.Validate();
                Options=options;
            }
            catch { warning("自动保存配置损坏，已停用。"); }
        }

        internal void Configure(ArchiveOptions next)
        {
            next.Validate();
            if (next.Enabled) Directory.CreateDirectory(next.DirectoryName);
            Directory.CreateDirectory(Path.GetDirectoryName(config));
            JsonFile.Write(config,next);
            Options=next;
        }

        internal void Enqueue(Bitmap image,string action,bool sensitive)
        {
            if (sensitive || !Options.Accept(action)) return;
            var options=Options;
            if (System.Threading.Interlocked.Increment(ref queued)>4)
            {
                System.Threading.Interlocked.Decrement(ref queued);
                warning("自动保存队列已满，本次未留档。");
                return;
            }
            Bitmap snapshot;
            try { snapshot=(Bitmap)image.Clone(); }
            catch
            {
                System.Threading.Interlocked.Decrement(ref queued);
                warning("无法复制自动保存图像。");
                return;
            }
            last=last.ContinueWith(delegate(Task previous) {
                try { using (snapshot) Save(snapshot,options); }
                catch { warning("自动保存失败，请检查目录权限和可用空间。"); }
                finally { System.Threading.Interlocked.Decrement(ref queued); }
            },TaskScheduler.Default);
        }

        static string Digest(string file)
        {
            using (var stream=File.OpenRead(file))
            using (var sha=SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(stream));
        }

        static void Save(Bitmap image,ArchiveOptions options)
        {
            string root=options.DirectoryName;
            Directory.CreateDirectory(root);
            string index=Path.Combine(root,".quickshot-archive.json");
            var records=File.Exists(index)?JsonFile.Read<List<Record>>(index):new List<Record>();
            var entry=new Record { Id=Guid.NewGuid(),Time=DateTime.UtcNow };
            string path=Path.Combine(root,entry.Name);
            ImageFiles.Save(image,path,ImageFormat.Png,false);
            entry.Size=new FileInfo(path).Length;
            entry.Hash=Digest(path);
            long max=options.Megabytes*1048576L;
            if (entry.Size>max) { File.Delete(path); throw new IOException(); }
            long total=entry.Size;
            var kept=new List<Record> { entry };
            var expired=new List<string>();
            foreach (var old in records)
            {
                if (old==null || old.Id==Guid.Empty) continue;
                string file=Path.Combine(root,old.Name);
                var info=new FileInfo(file);
                if (!info.Exists || info.Length!=old.Size || (info.Attributes&FileAttributes.ReparsePoint)!=0) continue;
                if (old.Time<entry.Time.AddDays(-options.Days) || total+info.Length>max ||
                    (options.Deduplicate && old.Hash==entry.Hash))
                {
                    if (Digest(file)==old.Hash) expired.Add(file);
                    continue;
                }
                total+=info.Length;
                kept.Add(old);
            }
            JsonFile.Write(index,kept);
            foreach (string file in expired) File.Delete(file);
        }

        internal void Settings()
        {
            using (var dialog=new Form { Text="截图自动保存",StartPosition=FormStartPosition.CenterScreen,
                FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ClientSize=new Size(490,290) })
            {
                var enabled=new CheckBox { Text="启用自动保存",Checked=Options.Enabled,Left=18,Top=12,Width=200 };
                var copy=new CheckBox { Text="复制",Checked=Options.Copy,Left=18,Top=46 };
                var pin=new CheckBox { Text="贴图",Checked=Options.Pin,Left=132,Top=46 };
                var ocr=new CheckBox { Text="文字识别成功",Checked=Options.Recognize,Left=246,Top=46,Width=170 };
                var path=new TextBox { Left=18,Top=87,Width=360,ReadOnly=true,Text=Options.DirectoryName };
                var choose=new Button { Left=388,Top=84,Text="选择目录",Height=28 };
                choose.Click+=delegate {
                    using (var picker=new FolderBrowserDialog { SelectedPath=path.Text })
                        if (picker.ShowDialog(dialog)==DialogResult.OK) path.Text=picker.SelectedPath;
                };
                var days=new NumericUpDown { Left=112,Top=129,Width=88,Minimum=1,Maximum=3650,Value=Options.Days };
                var size=new NumericUpDown { Left=350,Top=129,Width=110,Minimum=1,Maximum=65536,Value=Options.Megabytes };
                var dedup=new CheckBox { Text="相同图片只保留最新一份",Checked=Options.Deduplicate,Left=18,Top=169,Width=350 };
                var save=new Button { Left=380,Top=240,Text="保存",Height=30 };
                save.Click+=delegate {
                    try
                    {
                        Configure(new ArchiveOptions { Enabled=enabled.Checked,Copy=copy.Checked,Pin=pin.Checked,Recognize=ocr.Checked,
                            DirectoryName=path.Text,Days=(int)days.Value,Megabytes=(int)size.Value,Deduplicate=dedup.Checked });
                        dialog.Close();
                    }
                    catch (Exception ex) { MessageBox.Show(dialog,ex.Message,"自动保存"); }
                };
                dialog.Controls.AddRange(new Control[] {enabled,copy,pin,ocr,path,choose,days,size,dedup,save,
                    new Label { Text="保留天数",Left=18,Top=132 },new Label { Text="上限 (MB)",Left=246,Top=132 },
                    new Label { Text="超出限制时只清理此目录中未修改的自动留档。",Left=18,Top=204,Width=450 } });
                dialog.ShowDialog();
            }
        }

        public void Dispose() { last.GetAwaiter().GetResult(); }
    }
}

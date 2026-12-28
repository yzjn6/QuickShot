using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.Serialization;
using System.Windows.Forms;

namespace QuickShot
{
    [DataContract]
    internal sealed class RecordingDraft
    {
        [DataMember] internal int Version=1;
        [DataMember] internal DateTime Updated=DateTime.UtcNow;
        [DataMember] internal double Seconds;
        [DataMember] internal bool Audio;
        [DataMember] internal List<string> Names;
        internal string DirectoryName;
        internal bool Interrupted;
        static bool probing;

        internal double Probe(MediaTool tool)
        {
            string path=Path.Combine(DirectoryName,Names[0]);
            if ((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException();
            using (var timeout=new CancellationTokenSource(30000))
            using (var process=tool.Start("-nostdin -protocol_whitelist file,pipe -progress pipe:1 -f matroska -i "+
                MediaTool.Quote(path)+" -map 0:v:0 -c copy -f null -",true))
            using (timeout.Token.Register(delegate { MediaTool.Kill(process); }))
            {
                process.BeginErrorReadLine();
                string line;
                long last=0;
                while ((line=process.StandardOutput.ReadLine())!=null)
                {
                    long value;
                    if (line.StartsWith("out_time_us=") && long.TryParse(line.Substring(12),out value))
                        last=Math.Max(last,value);
                }
                process.WaitForExit();
                if (timeout.IsCancellationRequested) throw new IOException("读取超时，原片段已保留。");
                if (last<=0 || last>=86400000000L) throw new IOException("未找到可播放的画面，原片段已保留。");
                return last/1000000.0;
            }
        }

        internal static void Save(string folder,List<string> parts,double seconds,bool audio)
        {
            var draft=new RecordingDraft { Seconds=seconds, Audio=audio, Names=parts.ConvertAll(Path.GetFileName) };
            JsonFile.Write(Path.Combine(folder,"draft.json"),draft);
        }

        internal static List<RecordingDraft> Find(string root)
        {
            string folder=Path.Combine(root,"recordings");
            var result=new List<RecordingDraft>();
            if (!Directory.Exists(folder)) return result;
            foreach (string path in Directory.GetDirectories(folder))
            {
                RecordingDraft indexed=null;
                Guid id;
                if (!Guid.TryParseExact(Path.GetFileName(path),"N",out id)) continue;
                try
                {
                    if ((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0) continue;
                    var draft=JsonFile.Read<RecordingDraft>(Path.Combine(path,"draft.json"));
                    if (draft==null || draft.Version!=1 || !(draft.Seconds>0 && draft.Seconds<86400) ||
                        draft.Names==null || draft.Names.Count==0 || draft.Names.Count>10000) continue;
                    if (draft.Names.Exists(name=>string.IsNullOrEmpty(name) ||
                        !System.Text.RegularExpressions.Regex.IsMatch(name,@"\Apart[0-9]+\.mkv\z") ||
                        !File.Exists(Path.Combine(path,name)) ||
                        (File.GetAttributes(Path.Combine(path,name))&FileAttributes.ReparsePoint)!=0)) continue;
                    draft.DirectoryName=path;
                    result.Add(draft);
                    indexed=draft;
                }
                catch (Exception ex)
                {
                    if (!(ex is IOException || ex is UnauthorizedAccessException || ex is SerializationException ||
                        ex is InvalidDataException || ex is System.Xml.XmlException)) throw;
                }
                finally
                {
                    try
                    {
                        if ((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0)
                        {
                            var known=new HashSet<string>(indexed==null ? new List<string>() : indexed.Names);
                            foreach (string file in Directory.GetFiles(path,"part*.mkv"))
                            {
                                var info=new FileInfo(file);
                                if (!known.Contains(info.Name) &&
                                    System.Text.RegularExpressions.Regex.IsMatch(info.Name,@"\Apart[0-9]+\.mkv\z") &&
                                    (info.Attributes&FileAttributes.ReparsePoint)==0 && info.Length>0)
                                    result.Add(new RecordingDraft { Interrupted=true, DirectoryName=path,
                                        Updated=info.LastWriteTimeUtc, Names=new List<string>{info.Name} });
                            }
                        }
                    }
                    catch (IOException) {}
                    catch (UnauthorizedAccessException) {}
                }
            }
            result.Sort((a,b)=>b.Updated.CompareTo(a.Updated));
            return result;
        }

        internal string Playlist()
        {
            if (Interrupted)
            {
                var list=Path.Combine(DirectoryName,Guid.NewGuid().ToString("N")+".ffconcat");
                using (var stream=new FileStream(list,FileMode.CreateNew,FileAccess.Write))
                using (var writer=new StreamWriter(stream)) writer.WriteLine("file "+Names[0]);
                return list;
            }
            return MediaTool.Playlist(DirectoryName,Names.ConvertAll(name=>Path.Combine(DirectoryName,name)));
        }

        internal void Remove()
        {
            foreach (string name in Names) File.Delete(Path.Combine(DirectoryName,name));
            if (Interrupted) return;
            File.Delete(Path.Combine(DirectoryName,"session.ffconcat"));
            File.Delete(Path.Combine(DirectoryName,"draft.json"));
            if (Directory.GetFileSystemEntries(DirectoryName).Length==0) Directory.Delete(DirectoryName);
        }

        internal static void Attach(ContextMenuStrip menu,string folder,Func<bool> available,HistoryStore history=null)
        {
            var drafts=new ToolStripMenuItem("恢复录制");
            drafts.DropDownOpening+=delegate {
                while (drafts.DropDownItems.Count>0)
                {
                    var previous=drafts.DropDownItems[0];
                    drafts.DropDownItems.RemoveAt(0);
                    previous.Dispose();
                }
                foreach (var draft in Find(folder))
                {
                    var item=draft;
                    drafts.DropDownItems.Add(item.Updated.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")+"  ·  "+
                        (item.Interrupted ? "中断片段 "+item.Names[0] : item.Seconds.ToString("0.0")+" 秒"),null,async delegate {
                        if (probing) return;
                        string list=null;
                        if (!available()) { MessageBox.Show("请先关闭当前录制。"); return; }
                        try
                        {
                            var tool=MediaTool.Choose(null,folder);
                            if (tool==null) return;
                            if (item.Interrupted)
                            {
                                probing=true;
                                try { item.Seconds=await Task.Run(()=>item.Probe(tool)); }
                                finally { probing=false; }
                                if (!available()) return;
                            }
                            list=item.Playlist();
                            using (var preview=new RecordingPreview(tool,list,item.Seconds,folder,item.Audio))
                            {
                                if (item.Interrupted) preview.Text="恢复中断片段 · 仅画面，独立音轨保留在原目录";
                                preview.History=history;
                                preview.ShowDialog();
                                if (preview.Discarded || (preview.Saved && !item.Interrupted)) item.Remove();
                            }
                        }
                        catch (Exception ex) { MessageBox.Show(ex.Message,"无法恢复录制"); }
                        finally
                        {
                            if (list!=null && item.Interrupted)
                                try { File.Delete(list); } catch (IOException) {} catch (UnauthorizedAccessException) {}
                        }
                    });
                }
                if (drafts.DropDownItems.Count==0) drafts.DropDownItems.Add("没有可恢复的录制").Enabled=false;
            };
            drafts.DropDownItems.Add("加载中…").Enabled=false;
            menu.Items.Add(drafts);
        }
    }
}

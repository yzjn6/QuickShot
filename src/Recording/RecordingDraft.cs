using System;
using System.Collections.Generic;
using System.IO;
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
                }
                catch (Exception ex)
                {
                    if (!(ex is IOException || ex is UnauthorizedAccessException || ex is SerializationException ||
                        ex is InvalidDataException || ex is System.Xml.XmlException)) throw;
                }
            }
            result.Sort((a,b)=>b.Updated.CompareTo(a.Updated));
            return result;
        }

        internal string Playlist()
        {
            return MediaTool.Playlist(DirectoryName,Names.ConvertAll(name=>Path.Combine(DirectoryName,name)));
        }

        internal void Remove()
        {
            foreach (string name in Names) File.Delete(Path.Combine(DirectoryName,name));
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
                        item.Seconds.ToString("0.0")+" 秒",null,delegate {
                        if (!available()) { MessageBox.Show("请先关闭当前录制。"); return; }
                        try
                        {
                            var tool=MediaTool.Choose(null,folder);
                            if (tool==null) return;
                            using (var preview=new RecordingPreview(tool,item.Playlist(),item.Seconds,folder,item.Audio))
                            {
                                preview.History=history;
                                preview.ShowDialog();
                                if (preview.Discarded || preview.Saved) item.Remove();
                            }
                        }
                        catch (Exception ex) { MessageBox.Show(ex.Message,"无法恢复录制"); }
                    });
                }
                if (drafts.DropDownItems.Count==0) drafts.DropDownItems.Add("没有可恢复的录制").Enabled=false;
            };
            drafts.DropDownItems.Add("加载中…").Enabled=false;
            menu.Items.Add(drafts);
        }
    }
}

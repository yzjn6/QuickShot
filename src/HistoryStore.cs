using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.AccessControl;
using System.Security.Principal;

namespace QuickShot
{
    internal static class JsonFile
    {
        internal static T Read<T>(string path)
        {
            using (var input = File.OpenRead(path))
            {
                if (input.Length > 1024 * 1024) throw new InvalidDataException();
                return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(input);
            }
        }

        internal static void Write<T>(string path, T value)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    new DataContractJsonSerializer(typeof(T)).WriteObject(output, value);
                    output.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }

    [DataContract]
    internal sealed class HistoryOptions
    {
        [DataMember] internal int Version = 1;
        [DataMember] internal bool Enabled = true;
        [DataMember] internal bool Editable;
        [DataMember] internal bool IndexText;
        [DataMember] internal int Days;
        [DataMember] internal int Count = 100;
        [DataMember] internal int Megabytes = 500;

        internal void Validate()
        {
            if (Version != 1 || Days<0 || Days>3650 || Count < 1 || Count > 2000 || Megabytes < 1 || Megabytes > 16384)
                throw new InvalidDataException("历史设置无效");
        }
    }

    [DataContract]
    internal sealed class HistoryEntry
    {
        [DataMember] internal int Version = 1;
        [DataMember] internal Guid Id = Guid.NewGuid();
        [DataMember] internal DateTime Created = DateTime.UtcNow;
        [DataMember] internal CaptureRegion Region;
        [DataMember] internal string Action;
        [DataMember] internal string ExportPath;
        [DataMember] internal int X, Y, Width, Height;
        [DataMember] internal bool Editable;
        [DataMember] internal string Tags = "";
        [DataMember] internal Guid ParentId, RootId;
        [DataMember] internal int Revision;
        internal string SearchText;
        internal bool IsRecording { get { return (Action??"").StartsWith("录屏 · ",StringComparison.Ordinal); } }
        internal string Kind
        {
            get
            {
                if (IsRecording) return "录屏";
                if ((Action??"").StartsWith("长图 · ",StringComparison.Ordinal)) return "长图";
                if ((Action??"").EndsWith("贴图",StringComparison.Ordinal)) return "贴图";
                return "截图";
            }
        }
        internal Guid Family { get { return RootId==Guid.Empty ? Id : RootId; } }
        internal int Number { get { return Math.Max(1,Revision); } }
        internal string VersionLabel { get { return "第 "+Number+" 版 · "+Id.ToString("N").Substring(0,8); } }
        internal string Label { get { return Created.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") + "   " +
            (IsRecording ? Action : Width + " × " + Height + "   " + Action + (Editable ? " · 可编辑" : " · 平面图")); } }
    }

    internal sealed class HistoryStore
    {
        readonly string root, config;
        internal HistoryOptions Options { get; private set; }
        bool sensitive;
        internal bool Sensitive
        {
            get { return sensitive; }
            set { if (sensitive!=value) { sensitive=value; Notify(); } }
        }
        internal bool CanRecord { get { return Options.Enabled && !Sensitive; } }
        internal event Action Changed;

        internal HistoryStore(string folder)
        {
            root = Path.Combine(folder, "history", "items");
            config = Path.Combine(folder, "history.json");
            Options = new HistoryOptions();
            if (File.Exists(config))
            {
                try
                {
                    var options = JsonFile.Read<HistoryOptions>(config);
                    options.Validate();
                    Options = options;
                }
                catch { Options.Enabled = false; }
            }
        }

        internal void Configure(HistoryOptions options)
        {
            options.Validate();
            Directory.CreateDirectory(Path.GetDirectoryName(config));
            JsonFile.Write(config, options);
            Options = options;
            if (!options.IndexText && Directory.Exists(root))
            {
                foreach (string file in Directory.GetFiles(root,"*.ocr"))
                {
                    Guid id;
                    if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(file),"N",out id)) File.Delete(file);
                }
            }
            Trim();
            Notify();
        }

        string FileFor(Guid id, string extension) { return Path.Combine(root, id.ToString("N") + extension); }
        internal string Preview(Guid id) { return FileFor(id, ".png"); }
        internal PinDocument Load(Guid id) { return ProjectFile.Read(FileFor(id, ".qsp")); }

        internal List<HistoryEntry> Entries(bool includeText=true)
        {
            var entries = new List<HistoryEntry>();
            if (!Directory.Exists(root)) return entries;
            DateTime cutoff=Options.Days==0 ? DateTime.MinValue : DateTime.UtcNow.AddDays(-Options.Days);
            foreach (var file in Directory.GetFiles(root, "*.json"))
            {
                Guid id;
                if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out id)) continue;
                try
                {
                    var entry = JsonFile.Read<HistoryEntry>(file);
                    if (entry != null && entry.Version == 1 && entry.Id == id && File.Exists(FileFor(id, ".qsp")))
                    {
                        if (entry.Created!=DateTime.MinValue && entry.Created.ToUniversalTime()<cutoff) Remove(entry.Id);
                        else
                        {
                            entries.Add(entry);
                            if (includeText && Options.IndexText && !Sensitive && File.Exists(FileFor(id,".ocr")))
                                entry.SearchText=JsonFile.Read<string>(FileFor(id,".ocr"));
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (!(ex is IOException || ex is InvalidDataException || ex is SerializationException ||
                        ex is UnauthorizedAccessException || ex is System.Xml.XmlException || ex is FormatException)) throw;
                }
            }
            entries.Sort((a,b) => b.Created.CompareTo(a.Created));
            return entries;
        }

        internal CaptureRegion LastRegion()
        {
            foreach (var item in Entries(false)) if (item.Region != null) return item.Region;
            return null;
        }

        internal void Record(PinDocument document, string action, string path, CaptureRegion region = null, HistoryEntry parent = null, string recognized = null)
        {
            if (!CanRecord) return;
            if (!Directory.Exists(root))
            {
                var security = new DirectorySecurity();
                security.SetAccessRuleProtection(true, false);
                using (var identity = WindowsIdentity.GetCurrent())
                    security.AddAccessRule(new FileSystemAccessRule(identity.User, FileSystemRights.FullControl,
                        InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                Directory.CreateDirectory(root, security);
            }
            var area = document.Area;
            var entry = new HistoryEntry { Region=region, Action=action, ExportPath=path, X=area.X, Y=area.Y, Width=area.Width,
                Height=area.Height, Editable=Options.Editable && document.Original != null };
            entry.RootId=parent==null ? entry.Id : parent.Family;
            entry.Revision=parent==null ? 1 : checked(parent.Number+1);
            if (parent!=null)
            {
                entry.ParentId=parent.Id;
                entry.Region=parent.Region;
                entry.Tags=parent.Tags;
            }
            try
            {
                ProjectFile.Write(FileFor(entry.Id, ".qsp"), document, entry.Editable);
                double ratio = Math.Min(1, Math.Min(160.0 / area.Width, 100.0 / area.Height));
                using (var preview = new Bitmap(document.Image, Math.Max(1,(int)(area.Width * ratio)), Math.Max(1,(int)(area.Height * ratio))))
                    ImageFiles.Save(preview, Preview(entry.Id), ImageFormat.Png, false);
                JsonFile.Write(FileFor(entry.Id, ".json"), entry);
                if (Options.IndexText && !string.IsNullOrWhiteSpace(recognized))
                    WriteIndex(entry.Id,recognized);
            }
            catch { Remove(entry.Id); throw; }
            Trim();
            Notify();
        }

        void WriteIndex(Guid id,string text)
        {
            int length=Math.Min(16384,text.Length);
            if (length>0 && char.IsHighSurrogate(text[length-1])) length--;
            JsonFile.Write(FileFor(id,".ocr"),text.Substring(0,length));
        }

        internal void IndexRecognized(Guid id,string text)
        {
            if (!CanRecord || !Options.IndexText || string.IsNullOrWhiteSpace(text) ||
                !File.Exists(FileFor(id,".json"))) return;
            WriteIndex(id,text);
            Trim();
            Notify();
        }

        void Trim()
        {
            long total = 0;
            int kept = 0;
            foreach (var item in Entries(false))
            {
                long size = 0;
                foreach (string ext in new[] { ".qsp", ".png", ".json", ".ocr" })
                {
                    var info = new FileInfo(FileFor(item.Id, ext));
                    if (info.Exists) size += info.Length;
                }
                if (kept >= Options.Count || total + size > Options.Megabytes * 1048576L) Remove(item.Id);
                else { total += size; kept++; }
            }
        }

        void Remove(Guid id)
        {
            File.Delete(FileFor(id, ".ocr"));
            File.Delete(FileFor(id, ".json"));
            File.Delete(FileFor(id, ".qsp"));
            File.Delete(Preview(id));
        }

        internal void SetTags(Guid id,string value)
        {
            if (!CanRecord) throw new InvalidOperationException("历史记录已关闭或处于敏感模式。");
            var tags=new List<string>();
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string part in value.Split(new[]{',','，','、',';','；'},StringSplitOptions.RemoveEmptyEntries))
            {
                string label=part.Trim();
                if (label.Length>32 || label.IndexOfAny(new[]{'\n','\r','\t'})>=0)
                    throw new InvalidDataException("每个标签最多 32 个字符。");
                if (label.Length>0 && seen.Add(label)) tags.Add(label);
            }
            if (tags.Count>12) throw new InvalidDataException("每条记录最多 12 个标签。");
            var path=FileFor(id,".json");
            var entry=JsonFile.Read<HistoryEntry>(path);
            if (entry==null || entry.Id!=id || entry.Version!=1) throw new InvalidDataException("历史记录不可用。");
            entry.Tags=string.Join("，",tags);
            JsonFile.Write(path,entry);
            Trim();
            Notify();
        }

        internal void Delete(IEnumerable<Guid> ids)
        {
            foreach (var id in ids) Remove(id);
            Notify();
        }

        void Notify() { if (Changed != null) Changed(); }
    }
}

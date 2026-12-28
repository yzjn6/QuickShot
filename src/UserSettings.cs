using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Text;
using System.Windows.Forms;

namespace QuickShot
{
    [DataContract]
    internal sealed class UserSettings
    {
        [DataMember] internal int Version=1;
        [DataMember] internal int? FirstNumber;
        [DataMember] internal bool ReuseNumbers;
        [DataMember] internal bool Floating,HasPosition;
        [DataMember] internal int FloatX,FloatY;
        [DataMember] internal GestureOptions Gestures { get; set; }
        [DataMember] internal PinViewOptions PinView;
        [DataMember] internal SaveOptions Save { get; set; }
        [DataMember] internal Dictionary<string,string> Styles=new Dictionary<string,string>();
        [DataMember] internal Dictionary<string,string> KeysByAction=new Dictionary<string,string>();
        internal static readonly string[] Actions={"capture","pin","restore","desktop","window","last"};
        static readonly object gate=new object();

        static bool ValidStyle(string raw)
        {
            if(string.IsNullOrEmpty(raw))return false;
            string[] p=raw.Split(',');
            int color,width,flags;
            return p.Length==3 && int.TryParse(p[0],out color) && int.TryParse(p[1],out width) &&
                width>0 && width<=96 && int.TryParse(p[2],out flags) && flags>=0 && flags<4096;
        }

        static bool ValidKey(string raw)
        {
            int value;
            return int.TryParse(raw,out value) && CaptureKey.Valid((Keys)value);
        }

        static UserSettings Legacy(string folder,List<string> issues)
        {
            var result=new UserSettings();
            foreach(string name in Enum.GetNames(typeof(ToolKind)))
                Import(folder,name,".txt",result.Styles,issues,ValidStyle);
            foreach(string name in Actions)
                Import(folder,name,"-key.v1",result.KeysByAction,issues,ValidKey);
            return result;
        }

        static void Import(string folder,string name,string suffix,Dictionary<string,string> values,
            List<string> issues,Func<string,bool> valid)
        {
            string file=Path.Combine(folder,name+suffix);
            if(!File.Exists(file))return;
            string backup=Path.Combine(folder,"legacy-v1",name+suffix);
            Directory.CreateDirectory(Path.GetDirectoryName(backup));
            if(!File.Exists(backup))File.Copy(file,backup);
            if(new FileInfo(file).Length<=4096)
            {
                string raw=File.ReadAllText(file).Trim();
                if(valid(raw)) { values[name]=raw; return; }
            }
            issues.Add(name+suffix+" 无效，已保留原文件并使用默认值。");
        }

        static UserSettings Parse(string file)
        {
            if(!File.Exists(file))return null;
            UserSettings result;
            try { result=JsonFile.Read<UserSettings>(file); }
            catch(SerializationException) { return null; }
            catch(System.Xml.XmlException) { return null; }
            catch(InvalidDataException) { return null; }
            if(result==null || result.Version<=0)return null;
            if(result.Version!=1)throw new IOException("当前程序不支持此配置版本，已停止写入。");
            return result;
        }

        static void Repair(ref Dictionary<string,string> values,Dictionary<string,string> backup,
            Func<string,bool> valid,List<string> issues,string group)
        {
            if(values==null)
            {
                issues.Add(group+"缺失，已尝试恢复备份。");
                values=backup==null?new Dictionary<string,string>():new Dictionary<string,string>(backup);
            }
            foreach(string key in new List<string>(values.Keys))
            {
                if(valid(values[key]))continue;
                string raw;
                if(backup!=null && backup.TryGetValue(key,out raw) && valid(raw))values[key]=raw;
                else values.Remove(key);
                issues.Add(group+"中有无效项，已单独恢复。");
            }
        }

        internal static UserSettings Read(string folder)
        {
            string path=Path.Combine(folder,"settings.json");
            var result=Parse(path);
            if(result!=null && result.Styles!=null && result.KeysByAction!=null &&
                !new List<string>(result.Styles.Values).Exists(v=>!ValidStyle(v)) &&
                !new List<string>(result.KeysByAction.Values).Exists(v=>!ValidKey(v)))return result;
            return Update(folder,null);
        }

        internal static UserSettings Update(string folder,Action<UserSettings> change)
        {
            lock(gate)
            {
                Directory.CreateDirectory(folder);
                string path=Path.Combine(folder,"settings.json");
                string backup=path+".bak";
                using(new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
                {
                    var issues=new List<string>();
                    var settings=Parse(path);
                    var previous=Parse(backup);
                    if(settings==null)
                    {
                        if(File.Exists(path))issues.Add("无法解析 settings.json，已保留损坏副本。");
                        settings=previous??Legacy(folder,issues);
                    }
                    Repair(ref settings.Styles,previous==null?null:previous.Styles,ValidStyle,issues,"工具样式");
                    Repair(ref settings.KeysByAction,previous==null?null:previous.KeysByAction,ValidKey,issues,"快捷键");
                    if(issues.Count>0)
                    {
                        if(File.Exists(path))File.Copy(path,path+".damaged-"+Guid.NewGuid().ToString("N"));
                        File.AppendAllLines(Path.Combine(folder,"settings-recovery.log"),issues,new UTF8Encoding(true));
                    }
                    if(change!=null)change(settings);
                    if(File.Exists(path) && issues.Count==0)
                        JsonFile.Write(backup,Parse(path));
                    else JsonFile.Write(backup,settings);
                    JsonFile.Write(path,settings);
                    return settings;
                }
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Threading.Tasks;

namespace QuickShot
{
    internal enum CaptureScope { Selection=0, Desktop=1, Monitor=2, Window=3, Previous=4 }
    internal enum OutputStep { Copy=1, QuickSave=2, Pin=3, Ocr=4, CopyText=5 }

    [DataContract]
    internal sealed class CaptureRecipe
    {
        [DataMember] internal Guid Id=Guid.NewGuid();
        [DataMember] internal string Name;
        [DataMember] internal CaptureScope Scope;
        [DataMember] internal bool Edit=true;
        [DataMember] internal List<OutputStep> Steps=new List<OutputStep>();

        internal static string Label(OutputStep step)
        {
            switch(step)
            {
                case OutputStep.Copy:return "复制图片";
                case OutputStep.QuickSave:return "快速保存";
                case OutputStep.Pin:return "贴图";
                case OutputStep.Ocr:return "查看文字识别";
                case OutputStep.CopyText:return "识别并复制文字";
                default:throw new InvalidDataException("未知输出步骤。");
            }
        }

        internal string Summary()
        {
            return string.Join(" → ",Steps.ConvertAll(Label));
        }

        internal void Validate()
        {
            if(Id==Guid.Empty || string.IsNullOrWhiteSpace(Name) || Name.Length>32 ||
                Name.IndexOfAny(new[]{'\r','\n','\t','&'})>=0)
                throw new InvalidDataException("请填写有效动作名称，最多 32 个字符。");
            if(!Enum.IsDefined(typeof(CaptureScope),Scope))throw new InvalidDataException("未知截图范围。");
            if(Steps==null || Steps.Count==0)throw new InvalidDataException("至少需要一个输出步骤。");
            var seen=new HashSet<OutputStep>();
            foreach(var step in Steps)
            {
                if(!Enum.IsDefined(typeof(OutputStep),step) || !seen.Add(step))
                    throw new InvalidDataException("存在无效或重复的输出步骤。");
            }
            if(seen.Contains(OutputStep.Copy) && seen.Contains(OutputStep.CopyText))
                throw new InvalidDataException("复制图片与复制文字会互相覆盖，请只选择一个。");
        }

        internal CaptureRecipe Snapshot()
        {
            Validate();
            return new CaptureRecipe { Id=Id,Name=Name,Scope=Scope,Edit=Edit,Steps=new List<OutputStep>(Steps) };
        }
    }

    [DataContract]
    internal sealed class RecipeBook
    {
        [DataMember] internal int Version=1;
        [DataMember] internal List<CaptureRecipe> Items=new List<CaptureRecipe>();

        internal void Validate()
        {
            if(Version!=1 || Items==null || Items.Count>12)throw new InvalidDataException("动作配置版本或数量无效，最多 12 项。");
            var ids=new HashSet<Guid>();
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var item in Items)
            {
                if(item==null)throw new InvalidDataException("动作缺少配置。");
                item.Validate();
                if(!ids.Add(item.Id) || !names.Add(item.Name.Trim()))throw new InvalidDataException("动作名称或标识重复。");
            }
        }

        internal static RecipeBook Read(string folder)
        {
            string path=Path.Combine(folder,"actions.json");
            if(!File.Exists(path))return new RecipeBook();
            var book=JsonFile.Read<RecipeBook>(path);
            if(book==null)throw new InvalidDataException("动作配置无效。");
            book.Validate();
            return book;
        }

        internal void Write(string folder)
        {
            Validate();
            Directory.CreateDirectory(folder);
            JsonFile.Write(Path.Combine(folder,"actions.json"),this);
        }
    }

    internal sealed class RecipeRun
    {
        internal readonly CaptureRecipe Recipe;
        internal readonly List<string> Results=new List<string>();
        internal bool Running { get; private set; }
        internal bool Complete { get { return Results.Count==Recipe.Steps.Count; } }
        internal string Failure { get; private set; }

        internal RecipeRun(CaptureRecipe recipe) { Recipe=recipe.Snapshot(); }

        internal async Task Execute(Func<OutputStep,Task<string>> operation,Action update,Func<bool> stop)
        {
            if(Running)throw new InvalidOperationException("动作已在执行。");
            Running=true;
            Failure=null;
            try
            {
                while(!Complete && !stop())
                {
                    var step=Recipe.Steps[Results.Count];
                    update();
                    try { Results.Add(await operation(step)); }
                    catch(Exception ex)
                    {
                        Failure=CaptureRecipe.Label(step)+"失败，"+ex.Message;
                        return;
                    }
                }
            }
            finally { Running=false; update(); }
        }
    }
}

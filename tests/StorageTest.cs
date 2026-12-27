using System;
using System.Drawing;
using System.IO;
namespace QuickShot
{
    static class StorageTest
    {
        [STAThread]
        static int Main(string[] args)
        {
            if(args.Length==0)
            {
                if(AppStorage.Portable || AppStorage.InstanceSuffix()!="" ||
                    AppStorage.Root!=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QuickShot"))return 1;
                return 0;
            }
            string expected=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Data");
            if(!AppStorage.Portable || AppStorage.Root!=expected || !AppStorage.InstanceSuffix().StartsWith(".portable."))return 2;
            AppStorage.CheckWritable();
            if(Directory.GetFiles(expected,"*.tmp").Length!=0)return 3;
            UserSettings.Update(expected,s=>s.Styles["Line"]="-1,5,0");
            if(!File.Exists(Path.Combine(expected,"settings.json")))return 4;
            using(var image=new Bitmap(20,20))
            {
                string output=ImageFiles.QuickSave(image,AppStorage.Root,DateTime.Now);
                if(Path.GetDirectoryName(output)!=Path.Combine(expected,"Pictures"))return 5;
            }
            using(var identity=System.Security.Principal.WindowsIdentity.GetCurrent())
            using(var host=new QuickShotContext("QuickShot.Test."+Guid.NewGuid().ToString("N"),identity.User))
            {
                if(host.Floating.Visible)return 6;
            }
            Console.WriteLine(AppStorage.InstanceSuffix());
            return 0;
        }
    }
}

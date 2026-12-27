using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace QuickShot
{
    internal static class AppStorage
    {
        internal static readonly string Base=Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory);
        internal static readonly bool Portable=File.Exists(Path.Combine(Base,"QuickShot.portable"));
        internal static readonly string Root=Portable ? Path.Combine(Base,"Data") :
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QuickShot");

        internal static string InstanceSuffix()
        {
            if(!Portable)return "";
            using(var hash=SHA256.Create())
                return ".portable."+BitConverter.ToString(hash.ComputeHash(
                    Encoding.UTF8.GetBytes(Root.ToUpperInvariant())),0,12).Replace("-","");
        }

        internal static void CheckWritable()
        {
            if(!Portable)return;
            Directory.CreateDirectory(Root);
            string file=Path.Combine(Root,Guid.NewGuid().ToString("N")+".tmp");
            using(var probe=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,1,
                FileOptions.DeleteOnClose))probe.WriteByte(1);
        }
    }
}

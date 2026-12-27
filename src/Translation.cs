using System;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QuickShot
{
    internal static class Translation
    {
        [DataContract]
        sealed class Input
        {
            [DataMember] internal string q;
            [DataMember] internal string source;
            [DataMember] internal string target;
            [DataMember] internal string format="text";
        }

        [DataContract]
        sealed class Output
        {
            [DataMember] internal string translatedText { get; set; }
        }

        internal static bool Local(Uri uri)
        {
            return uri.Host=="127.0.0.1" || uri.Host=="[::1]";
        }

        internal static Uri Endpoint(string address)
        {
            Uri uri;
            if(!Uri.TryCreate(address,UriKind.Absolute,out uri) || uri.UserInfo!="" ||
                uri.Query!="" || uri.Fragment!="" || uri.IsUnc ||
                (uri.Scheme!="https" && !(uri.Scheme=="http" && Local(uri))))
                throw new ArgumentException("请使用 HTTPS 或本机回环地址，不含账号、查询参数或片段。");
            return uri;
        }

        internal static string Send(Uri uri,string text,string from,string to,bool enabled,CancellationToken token)
        {
            if(!enabled || Endpoint(uri.AbsoluteUri)!=uri)throw new InvalidOperationException("尚未允许发送。");
            if(string.IsNullOrWhiteSpace(text) || text.Length>32000)throw new ArgumentException("请输入 1 至 32000 个字符。");
            token.ThrowIfCancellationRequested();
            var request=(HttpWebRequest)WebRequest.Create(uri);
            request.AllowAutoRedirect=false;
            request.Method="POST";
            request.ContentType="application/json; charset=utf-8";
            request.Timeout=request.ReadWriteTimeout=15000;
            request.KeepAlive=false;
            request.UseDefaultCredentials=false;
            if(Local(uri))request.Proxy=null;
            using(token.Register(request.Abort))
            using(var payload=new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(Input)).WriteObject(payload,new Input { q=text,source=from,target=to });
                request.ContentLength=payload.Length;
                using(var body=request.GetRequestStream())payload.WriteTo(body);
                using(var response=(HttpWebResponse)request.GetResponse())
                {
                    if(response.StatusCode!=HttpStatusCode.OK)throw new InvalidDataException("翻译服务未返回成功结果。");
                    using(var input=response.GetResponseStream())
                    using(var bytes=new MemoryStream())
                    {
                        byte[] buffer=new byte[8192];
                        int read;
                        while((read=input.Read(buffer,0,buffer.Length))>0)
                        {
                            token.ThrowIfCancellationRequested();
                            if(bytes.Length+read>1024*1024)throw new InvalidDataException("翻译结果过大。");
                            bytes.Write(buffer,0,read);
                        }
                        bytes.Position=0;
                        var result=(Output)new DataContractJsonSerializer(typeof(Output)).ReadObject(bytes);
                        if(result==null || string.IsNullOrWhiteSpace(result.translatedText))throw new InvalidDataException("译文为空。");
                        return result.translatedText;
                    }
                }
            }
        }
    }

    internal sealed class TranslationWindow : Form
    {
        readonly TextBox address=new TextBox { Width=330,Text="http://127.0.0.1:5000/translate" };
        readonly ComboBox from=new ComboBox { Width=72,DropDownStyle=ComboBoxStyle.DropDownList };
        readonly ComboBox to=new ComboBox { Width=72,DropDownStyle=ComboBoxStyle.DropDownList };
        readonly RichTextBox source=new RichTextBox { Dock=DockStyle.Fill,DetectUrls=false };
        readonly RichTextBox result=new RichTextBox { Dock=DockStyle.Fill,DetectUrls=false,ReadOnly=true };
        readonly CheckBox allow=new CheckBox { AutoSize=true,Text="允许发送左侧文字和语言选项至上述服务" };
        readonly Button send=new Button { Text="翻译",Enabled=false };
        readonly Label status=new Label { Dock=DockStyle.Bottom,Height=28,Text="本机服务也需单独运行。服务可能转发或保存文本，请核对地址。" };
        CancellationTokenSource cancel;
        bool closing;

        internal TranslationWindow(string text)
        {
            Text="QuickShot · 翻译";
            Width=940; Height=540;
            MinimumSize=new System.Drawing.Size(560,360);
            StartPosition=FormStartPosition.CenterParent;
            var panels=new SplitContainer { Dock=DockStyle.Fill,Width=920,SplitterDistance=450 };
            panels.Panel1.Controls.Add(source);
            panels.Panel2.Controls.Add(result);
            source.Text=text;
            object[] languages={"zh","en","ja","ko","fr","de","es","pt","ru","it","ar"};
            from.Items.Add("auto");
            from.Items.AddRange(languages);
            to.Items.AddRange(languages);
            from.SelectedIndex=0;
            to.SelectedIndex=0;
            var copy=new Button { Text="复制译文",AutoSize=true };
            var bar=new FlowLayoutPanel { Dock=DockStyle.Top,AutoSize=true,Padding=new Padding(5) };
            bar.Controls.AddRange(new Control[] { new Label { AutoSize=true,Text="服务地址" },address,from,
                new Label { Text="→",AutoSize=true },to,allow,send,copy });
            Controls.Add(panels);
            Controls.Add(status);
            Controls.Add(bar);
            address.TextChanged+=delegate { allow.Checked=false; };
            allow.CheckedChanged+=delegate { send.Enabled=allow.Checked; };
            send.Click+=delegate { if(cancel==null)Run(); else cancel.Cancel(); };
            copy.Click+=delegate {
                try { if(result.TextLength>0)Clipboard.SetText(result.Text); }
                catch { status.Text="无法写入剪贴板。"; }
            };
            FormClosing+=delegate(object sender,FormClosingEventArgs e) {
                if(cancel!=null) { closing=true; e.Cancel=true; cancel.Cancel(); }
            };
        }

        async void Run()
        {
            Uri uri;
            try { uri=Translation.Endpoint(address.Text); }
            catch(ArgumentException ex) { status.Text=ex.Message; return; }
            string text=source.Text,a=from.Text,b=to.Text;
            if(!allow.Checked || text.Trim().Length==0 || text.Length>32000)
            { status.Text="请核对授权并输入 1 至 32000 个字符。"; return; }
            if(!Translation.Local(uri) && MessageBox.Show(this,"将发送左侧 "+text.Length+" 个字符及语言选项至\n"+
                uri.AbsoluteUri+"\n仅用于本次翻译。是否继续？","联网翻译",MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            cancel=new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var token=cancel.Token;
            address.Enabled=allow.Enabled=from.Enabled=to.Enabled=false;
            source.ReadOnly=true;
            result.Clear();
            send.Text="取消";
            status.Text="正在请求 "+uri.Host;
            try
            {
                string translation=await Task.Run(()=>Translation.Send(uri,text,a,b,true,token));
                token.ThrowIfCancellationRequested();
                result.Text=translation;
                status.Text="翻译完成";
            }
            catch(Exception ex)
            {
                var web=ex as WebException;
                if(web!=null && web.Response!=null)web.Response.Close();
                status.Text=token.IsCancellationRequested ? "请求已取消或超时。" : "翻译失败，请检查服务地址、语言与连接后重试。";
            }
            finally
            {
                cancel.Dispose(); cancel=null;
                address.Enabled=allow.Enabled=from.Enabled=to.Enabled=true;
                source.ReadOnly=false;
                send.Text=result.TextLength==0?"重试":"翻译";
                if(closing)Close();
            }
        }
    }
}

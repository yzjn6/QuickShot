using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class CaptureForm
    {
        bool readingCodes;

        async void ScanCodes()
        {
            if (readingCodes || GestureBusy) return;
            readingCodes=true;
            var area=_sel;
            try
            {
                BarcodeWindow.Code[] codes;
                using (var image=RenderResult())
                    codes=await System.Threading.Tasks.Task.Run(delegate { return BarcodeWindow.Decode(image); });
                if (IsDisposed || !Visible || area!=_sel || !_selected || GestureBusy) return;
                if (codes.Length==0) { InlineHint("未发现二维码或条码，可调整选区再试"); return; }
                var menu=new ContextMenuStrip { ShowImageMargin=false, BackColor=Theme.Bg, ForeColor=Theme.Icon };
                foreach (var code in codes)
                {
                    string value=code.Text;
                    string caption=value.Replace("\r"," ").Replace("\n"," ");
                    if (caption.Length>48) caption=caption.Substring(0,48)+"…";
                    menu.Items.Add("复制   "+caption.Replace("&","&&"),null,delegate {
                        try { Clipboard.SetText(value); InlineHint("已复制"); }
                        catch { InlineHint("剪贴板正忙，请重试"); }
                    });
                }
                menu.Closed+=delegate { if (IsHandleCreated) BeginInvoke(new Action(menu.Dispose)); };
                menu.Show(this,PointToClient(MousePosition));
            }
            catch (Exception) { if (!IsDisposed) InlineHint("条码识别失败，请重试"); }
            finally { readingCodes=false; }
        }
    }

    internal static class BarcodeWindow
    {
        static readonly Lazy<Assembly> Decoder = new Lazy<Assembly>(delegate {
            using (var stream = typeof(BarcodeWindow).Assembly.GetManifestResourceStream("QuickShot.zxing.dll"))
            using (var buffer = new MemoryStream())
            {
                stream.CopyTo(buffer);
                return Assembly.Load(buffer.ToArray());
            }
        });

        internal static void Initialize()
        {
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e) {
                return new AssemblyName(e.Name).Name == "zxing" ? Decoder.Value : null;
            };
        }

        internal sealed class Code
        {
            internal string Kind, Text;
            internal RectangleF Bounds;
        }

        internal static Code[] Decode(Bitmap bitmap)
        {
            var reader = new ZXing.BarcodeReader { AutoRotate=false };
            reader.Options.TryHarder = true;
            reader.Options.TryInverted = true;
            var results = reader.DecodeMultiple(bitmap);
            bool rotated = results == null || results.Length == 0;
            if (rotated)
            {
                using (var copy = (Bitmap)bitmap.Clone())
                {
                    copy.RotateFlip(RotateFlipType.Rotate90FlipNone);
                    results = reader.DecodeMultiple(copy);
                }
                if (results == null) return new Code[0];
            }
            return Array.ConvertAll(results, delegate(ZXing.Result result) {
                float left=bitmap.Width, top=bitmap.Height, right=0, bottom=0;
                if (result.ResultPoints != null)
                    foreach (var p in result.ResultPoints)
                    {
                        if (p == null) continue;
                        float x = rotated ? p.Y : p.X;
                        float y = rotated ? bitmap.Height - 1 - p.X : p.Y;
                        left=Math.Min(left,x); right=Math.Max(right,x);
                        top=Math.Min(top,y); bottom=Math.Max(bottom,y);
                    }
                return new Code { Kind=result.BarcodeFormat.ToString(), Text=result.Text,
                    Bounds=right < left ? RectangleF.Empty : RectangleF.FromLTRB(left,top,Math.Max(left+1,right),Math.Max(top+1,bottom)) };
            });
        }

        internal static async void Show(Form owner, Bitmap image)
        {
            using (var dialog = new Form { Text="二维码 / 条码", StartPosition=FormStartPosition.CenterParent,
                ClientSize=new Size(520,288), MinimumSize=new Size(400,240) })
            using (var input = (Bitmap)image.Clone())
            {
                var select = new ComboBox { Dock=DockStyle.Top, DropDownStyle=ComboBoxStyle.DropDownList };
                var content = new TextBox { Dock=DockStyle.Fill, Multiline=true, ReadOnly=true, ScrollBars=ScrollBars.Vertical, Text="正在识别…" };
                var copy = new Button { Text="复制内容", Dock=DockStyle.Bottom, Height=36, Enabled=false };
                dialog.Controls.Add(content);
                dialog.Controls.Add(select);
                dialog.Controls.Add(copy);
                var pending = System.Threading.Tasks.Task.Run(delegate { return Decode(input); });
                dialog.Shown += async delegate {
                    try
                    {
                        var codes = await pending;
                        if (dialog.IsDisposed || !dialog.Visible) return;
                        if (codes.Length == 0) { content.Text="没有识别到二维码或条码。"; return; }
                        select.SelectedIndexChanged += delegate {
                            if (select.SelectedIndex >= 0) content.Text = codes[select.SelectedIndex].Text;
                        };
                        foreach (var code in codes)
                            select.Items.Add(code.Kind + "   " + Rectangle.Round(code.Bounds));
                        select.SelectedIndex=0;
                        copy.Enabled=true;
                    }
                    catch (Exception ex) { if (!dialog.IsDisposed) content.Text=ex.Message; }
                };
                copy.Click += delegate {
                    try { Clipboard.SetText(content.Text); copy.Text="已复制"; }
                    catch { copy.Text="剪贴板暂时不可用，点击重试"; }
                };
                dialog.ShowDialog(owner);
                try { await pending; } catch { } // keep the worker bitmap alive until decoding ends
            }
        }
    }
}

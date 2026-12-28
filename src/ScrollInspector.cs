using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class ScrollBuffer
    {
        sealed class Patch
        {
            internal Rectangle Box;
            internal Bitmap Pixels;
        }

        readonly List<Patch> patches=new List<Patch>();
        readonly Stack<Patch> future=new Stack<Patch>();
        internal int EditCount { get { return patches.Count; } }
        internal bool CanRedo { get { return future.Count>0; } }
        internal bool Horizontal { get { return horizontal; } }

        void ClearRedo()
        {
            while(future.Count>0)future.Pop().Pixels.Dispose();
        }

        internal void Edit(Rectangle area,Bitmap pixels)
        {
            if(!new Rectangle(Point.Empty,Size).Contains(area) || pixels.Size!=area.Size)
                throw new InvalidOperationException("请保留当前视口的原始范围。");
            long count=(long)area.Width*area.Height;
            foreach(var item in patches)count+=(long)item.Box.Width*item.Box.Height;
            if(count>16000000)throw new IOException("局部标注已达内存上限，请先保存长图。");
            patches.Add(new Patch { Box=area,Pixels=(Bitmap)pixels.Clone() });
            ClearRedo();
        }

        internal void UndoEdit()
        {
            if(patches.Count==0)return;
            future.Push(patches[patches.Count-1]);
            patches.RemoveAt(patches.Count-1);
        }

        internal void RedoEdit()
        {
            if(future.Count>0)patches.Add(future.Pop());
        }

        void ApplyEdits(Bitmap target,int offset,bool thumbnail)
        {
            if(patches.Count==0)return;
            foreach(var patch in patches)
            {
                var box=patch.Box;
                if(thumbnail)
                {
                    using(var g=Graphics.FromImage(target))
                        g.DrawImage(patch.Pixels,new RectangleF(box.Left*(float)target.Width/Size.Width,
                            box.Top*(float)target.Height/Size.Height,box.Width*(float)target.Width/Size.Width,
                            box.Height*(float)target.Height/Size.Height));
                    continue;
                }
                box.Offset(horizontal?-offset:0,horizontal?0:-offset);
                var clip=Rectangle.Intersect(box,new Rectangle(Point.Empty,target.Size));
                if(clip.Width==0 || clip.Height==0)continue;
                var src=clip;
                src.Offset(-box.Left,-box.Top);
                var input=patch.Pixels.LockBits(src,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
                try
                {
                    var output=target.LockBits(clip,ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
                    try
                    {
                        var row=new byte[clip.Width*4];
                        for(int y=0;y<clip.Height;y++)
                        {
                            Marshal.Copy(IntPtr.Add(input.Scan0,y*input.Stride),row,0,row.Length);
                            Marshal.Copy(row,0,IntPtr.Add(output.Scan0,y*output.Stride),row.Length);
                        }
                    }
                    finally { target.UnlockBits(output); }
                }
                finally { patch.Pixels.UnlockBits(input); }
            }
        }

        internal Bitmap View(Rectangle area)
        {
            if(area.Width<=0 || area.Height<=0 || !new Rectangle(Point.Empty,Size).Contains(area) ||
               (long)area.Width*area.Height>16000000)throw new ArgumentOutOfRangeException();
            int pos=horizontal?area.X:area.Y;
            int span=horizontal?area.Width:area.Height;
            int step=Math.Min(4096,8000000/current.Width);
            var output=new Bitmap(area.Width,area.Height);
            try
            {
                using(var g=Graphics.FromImage(output))
                {
                    g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                    for(int i=0;i<span;i+=step)
                        using(var tile=Render(pos+i,Math.Min(step,span-i)))
                            g.DrawImageUnscaled(tile,horizontal?i:-area.X,horizontal?-area.Y:i);
                }
                return output;
            }
            catch { output.Dispose(); throw; }
        }
    }

    internal sealed class ScrollInspector : Form
    {
        readonly ScrollBuffer source;
        readonly PictureBox canvas=new PictureBox { Dock=DockStyle.Fill,BackColor=Color.FromArgb(38,42,48) };
        readonly HScrollBar across=new HScrollBar { Dock=DockStyle.Bottom };
        readonly VScrollBar down=new VScrollBar { Dock=DockStyle.Right };
        readonly Timer debounce=new Timer { Interval=55 };
        readonly Label position=new Label { Dock=DockStyle.Bottom,Height=32,TextAlign=ContentAlignment.MiddleCenter };
        readonly FlowLayoutPanel bar=new FlowLayoutPanel { Dock=DockStyle.Top,AutoSize=true,Padding=new Padding(6) };
        readonly Button undo,redo;
        internal Rectangle VisibleArea { get; private set; }

        internal ScrollInspector(ScrollBuffer buffer)
        {
            source=buffer;
            ReaderStyle.Window(this);
            Text="长图 · "+buffer.Size.Width+" × "+buffer.Size.Height+"  ·  100%";
            StartPosition=FormStartPosition.CenterScreen;
            Size=new Size(980,700);
            MinimumSize=new Size(520,320);
            Controls.AddRange(new Control[]{canvas,across,down,position,bar});
            Add("标注当前区域",Annotate,true);
            undo=Add("撤销",delegate { source.UndoEdit(); RefreshView(); },false);
            redo=Add("重做",delegate { source.RedoEdit(); RefreshView(); },false);
            Add("复制当前区域",delegate {
                if(!ClipboardImage.Set((Bitmap)canvas.Image,Handle))position.Text="剪贴板正忙，请重试";
                else position.Text="已复制当前区域";
            },false);
            Add("识别文字",delegate { OcrWindow.ShowResult(this,(Bitmap)canvas.Image,false); },false);
            Add("返回长图",Close,false);
            across.ValueChanged+=delegate { QueueView(); };
            down.ValueChanged+=delegate { QueueView(); };
            debounce.Tick+=delegate { RefreshView(); };
            canvas.Resize+=delegate { if(Visible)QueueView(); };
            Load+=delegate { RefreshView(); };
            MouseWheel+=delegate(object sender,MouseEventArgs e) {
                ScrollBar scroll=source.Horizontal ^ ((ModifierKeys&Keys.Shift)!=0)?(ScrollBar)across:down;
                scroll.Value=Math.Max(0,Math.Min(scroll.Maximum-scroll.LargeChange+1,scroll.Value-e.Delta));
            };
        }

        Button Add(string label,Action action,bool primary)
        {
            var button=new Button { Text=label };
            ReaderStyle.Action(button,primary);
            button.Click+=delegate {
                try { action(); }
                catch(Exception ex) { position.Text=ex.Message; }
            };
            bar.Controls.Add(button);
            return button;
        }

        void QueueView()
        {
            debounce.Stop();
            debounce.Start();
        }

        internal void Jump(int x,int y)
        {
            across.Value=x;
            down.Value=y;
            RefreshView();
        }

        static int Range(ScrollBar bar,int total,int visible)
        {
            int amount=Math.Min(total,Math.Max(1,visible));
            bar.Maximum=total-1;
            bar.LargeChange=amount;
            bar.SmallChange=40;
            bar.Enabled=total>amount;
            bar.Value=Math.Min(bar.Value,total-amount);
            return amount;
        }

        void RefreshView()
        {
            try
            {
                int width=Range(across,source.Size.Width,canvas.ClientSize.Width);
                int height=Range(down,source.Size.Height,canvas.ClientSize.Height);
                var area=new Rectangle(across.Value,down.Value,width,height);
                var next=source.View(area);
                var previous=canvas.Image;
                canvas.Image=next;
                if(previous!=null)previous.Dispose();
                VisibleArea=area;
                position.Text=string.Format("X {0} – {1}     Y {2} – {3}     标注 {4}",area.Left+1,area.Right,
                    area.Top+1,area.Bottom,source.EditCount);
                undo.Enabled=source.EditCount>0;
                redo.Enabled=source.CanRedo;
            }
            catch(Exception ex) { position.Text=ex.Message; }
            finally { debounce.Stop(); }
        }

        void Annotate()
        {
            var area=VisibleArea;
            PinDocument applied=null;
            using(var doc=new PinDocument((Bitmap)canvas.Image.Clone(),area,null,null))
            using(var editor=CaptureForm.EditDocument(doc,Screen.FromControl(this).Bounds,delegate(PinDocument next) {
                if(next.Image.Size!=area.Size)throw new InvalidOperationException("请保持当前区域大小。");
                applied=next;
            },null))
            {
                try
                {
                    editor.ShowDialog(this);
                    if(applied!=null) { source.Edit(area,applied.Image); RefreshView(); }
                }
                finally { if(applied!=null)applied.Dispose(); }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing && !IsDisposed)
            {
                debounce.Dispose();
                if(canvas.Image!=null)canvas.Image.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace QuickShot
{
    internal sealed partial class PinAnimation : IDisposable
    {
        readonly List<Bitmap> frames=new List<Bitmap>();
        readonly List<int> delays=new List<int>();
        int index;
        internal bool Paused;
        internal Bitmap Current { get { return frames[index]; } }
        internal int Delay { get { return delays[index]; } }
        internal int Count { get { return frames.Count; } }
        internal void Step(int direction) { index=(index+direction+Count)%Count; }

        internal static void CheckSize(int width,int height,int count)
        {
            if(width<1 || height<1 || width>16384 || height>16384 || count<1 || count>500 ||
                (long)width*height*count>24*1024*1024)
                throw new InvalidDataException("动图超过 500 帧、单边 16384 像素或解码后 96 MiB 限制。");
        }

        internal void Add(Image source,int delay)
        {
            CheckSize(source.Width,source.Height,Count+1);
            frames.Add(new Bitmap(source));
            delays.Add(Math.Max(20,Math.Min(60000,delay)));
        }

        internal static PinAnimation Gif(Image image)
        {
            if(image.RawFormat.Guid!=ImageFormat.Gif.Guid ||
                Array.IndexOf(image.FrameDimensionsList,FrameDimension.Time.Guid)<0)return null;
            int count=image.GetFrameCount(FrameDimension.Time);
            if(count<=1)return null;
            CheckSize(image.Width,image.Height,count);
            byte[] times=Array.IndexOf(image.PropertyIdList,0x5100)<0 ? null : image.GetPropertyItem(0x5100).Value;
            var clip=new PinAnimation();
            try
            {
                for(int i=0;i<count;i++)
                {
                    image.SelectActiveFrame(FrameDimension.Time,i);
                    int ticks=times!=null && times.Length>=4*i+4 ? BitConverter.ToInt32(times,4*i) : 0;
                    clip.Add(image,ticks>0 ? Math.Min(ticks,6000)*10 : 100);
                }
                return clip;
            }
            catch { clip.Dispose(); throw; }
        }

        public void Dispose()
        {
            foreach(var frame in frames) frame.Dispose();
            frames.Clear();
            delays.Clear();
        }
    }

    internal sealed partial class PinWindow
    {
        Timer animationClock;
        void AttachAnimation()
        {
            var clip=Document.Animation;
            if(clip==null)return;
            animationClock=new Timer { Interval=clip.Delay };
            var pause=new ToolStripMenuItem("暂停播放") { CheckOnClick=true,Checked=clip.Paused };
            var animation=new ToolStripMenuItem("动图");
            animation.DropDownItems.Add(pause);
            Action update=delegate {
                animation.Visible=Document.Animation==clip;
                animationClock.Enabled=Visible && !clip.Paused && Document.Animation==clip;
            };
            pause.CheckedChanged+=delegate { clip.Paused=pause.Checked; update(); };
            VisibleChanged+=delegate { update(); };
            Action<int> step=delegate(int direction) {
                clip.Step(direction);
                animationClock.Interval=clip.Delay;
                Invalidate();
            };
            animationClock.Tick+=delegate { step(1); };
            animation.DropDownItems.Add("上一帧",null,delegate { pause.Checked=true; step(-1); });
            animation.DropDownItems.Add("下一帧",null,delegate { pause.Checked=true; step(1); });
            animation.DropDownItems.Add("冻结为当前帧",null,delegate {
                pause.Checked=true;
                Document.Freeze();
                ReadPin();
                animation.Visible=false;
            });
            menu.Items.Add(animation);
        }
    }
}

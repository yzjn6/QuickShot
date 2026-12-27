// Run from the repository root. Generate the multi-resolution Windows app icon.
using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
class BuildLogo
{
    static Bitmap Render(int size)
    {
        int factor=size<64?8:3;
        int side=size*factor;
        using(var hi=new Bitmap(side,side))
        using(var g=Graphics.FromImage(hi)){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.ScaleTransform(side/64f,side/64f);
            using(var tile=new GraphicsPath())
            using(var bg=new LinearGradientBrush(new Point(6,0),new Point(56,64),
                      Color.FromArgb(32,160,255),Color.FromArgb(54,55,211))){
                tile.AddArc(1,1,28,28,180,90);
                tile.AddArc(35,1,28,28,270,90);
                tile.AddArc(35,35,28,28,0,90);
                tile.AddArc(1,35,28,28,90,90);tile.CloseFigure();
                g.FillPath(bg,tile);
            }
            using(var pen=new Pen(Color.White,size<=20?5.5f:4.3f)){
                pen.StartCap=pen.EndCap=LineCap.Round;
                g.TranslateTransform(32,32);
                for(int i=0;i<4;i++){
                    using(var corner=new GraphicsPath()){
                        corner.AddLine(-9,-18,-13,-18);
                        corner.AddArc(-18,-18,10,10,270,-90);
                        corner.AddLine(-18,-13,-18,-9);
                        g.DrawPath(pen,corner);
                    }
                    g.RotateTransform(90);
                }
                using(var bolt=new SolidBrush(Color.FromArgb(129,255,224))){
                    g.FillPolygon(bolt,new Point[]{new Point(5,-16),new Point(-11,2),new Point(-2,2),
                        new Point(-6,16),new Point(11,-3),new Point(2,-3)});
                }
            }
            var result=new Bitmap(size,size);
            using(var dst=Graphics.FromImage(result)){
                dst.InterpolationMode=InterpolationMode.HighQualityBicubic;
                dst.PixelOffsetMode=PixelOffsetMode.Half;
                dst.DrawImage(hi,new Rectangle(0,0,size,size),0,0,side,side,GraphicsUnit.Pixel);
            }
            return result;
        }
    }
    static void Main(){
        int[] sizes={16,20,24,32,40,48,64,128,256};
        using(var data=new MemoryStream())
        using(var index=new BinaryWriter(File.Create("Res/logo.ico"))){
            index.Write((short)0);index.Write((short)1);index.Write((short)sizes.Length);
            foreach(int size in sizes){
                using(var img=Render(size))
                using(var png=new MemoryStream()){
                    img.Save(png,ImageFormat.Png);
                    index.Write((byte)(size%256));index.Write((byte)(size%256));index.Write((short)0);
                    index.Write((short)1);index.Write((short)32);
                    index.Write((int)png.Length);index.Write(6+sizes.Length*16+(int)data.Length);
                    png.WriteTo(data);
                }
            }
            index.Write(data.ToArray());
        }
    }
}

using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace QuickShot
{
    internal enum Symbol
    {
        Move, Rect, Ellipse, Arrow, Number, Pencil, Text, Mosaic, Eraser,
        Undo, Redo, Close, Save, Copy, Done, SolidRect, SolidEllipse, SolidArrow, Opacity, Bold, Italic, ObjectErase, Pin, Ocr, Barcode, Scroll, Record, Highlight, Spotlight, Magnify, Redact
    }

    internal static class ToolbarIcons
    {
        // All icons share a 24-unit grid and scale with the actual button, including fractional DPI.
        static void Stroke(Graphics g, Pen pen, params float[] xy)
        {
            var points = new PointF[xy.Length / 2];
            for (int i=0; i<points.Length; ++i) points[i]=new PointF(xy[2*i],xy[2*i+1]);
            g.DrawLines(pen,points);
        }
        internal static void Draw(Graphics g, Symbol icon, Color color, Size size, float fraction=.72f)
        {
            var saved=g.Save();
            try {
                float unit=Math.Min(size.Width,size.Height)*fraction/24f;
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TranslateTransform((size.Width-1)*.5f,(size.Height-1)*.5f);
                g.ScaleTransform(unit,unit);
                g.TranslateTransform(-12,-12);
                using(var p=new Pen(color,1.85f))
                using(var b=new SolidBrush(color)){
                    p.StartCap=p.EndCap=LineCap.Round;
                    p.LineJoin=LineJoin.Round;
                    switch(icon){
                        case Symbol.ObjectErase:
                            Stroke(g,p,3,8,3,3,8,3); Stroke(g,p,16,3,21,3,21,8);
                            Stroke(g,p,3,16,3,21,8,21); Stroke(g,p,16,21,21,21,21,16);
                            Stroke(g,p,9,9,15,15); Stroke(g,p,9,15,15,9); break;
                        case Symbol.Move:
                            Stroke(g,p,12,2.7f,12,21.3f);Stroke(g,p,2.7f,12,21.3f,12);
                            Stroke(g,p,9,5.7f,12,2.7f,15,5.7f);
                            Stroke(g,p,9,18.3f,12,21.3f,15,18.3f);
                            Stroke(g,p,5.7f,9,2.7f,12,5.7f,15);
                            Stroke(g,p,18.3f,9,21.3f,12,18.3f,15);
                            break;
                        case Symbol.Rect:case Symbol.SolidRect:
                            using(var box=IconFont.RoundedRect(new RectangleF(3.5f,5,17,14),2.4f)){
                                if(icon==Symbol.Rect)g.DrawPath(p,box);else g.FillPath(b,box);
                            }
                            break;
                        case Symbol.Ellipse:g.DrawEllipse(p,3.5f,4,17,16);break;
                        case Symbol.SolidEllipse:g.FillEllipse(b,4,4,16,16);break;
                        case Symbol.Arrow:
                            p.Width=2.25f; Stroke(g,p,5,19,19,5);Stroke(g,p,8,5,19,5,19,16);break;
                        case Symbol.SolidArrow:
                            g.FillPolygon(b,new[]{new Point(3,18),new Point(12,9),new Point(9,6),new Point(21,3),new Point(18,15),new Point(15,12),new Point(6,21)});break;
                        case Symbol.Number:
                            g.DrawEllipse(p,3,3,18,18);
                            Stroke(g,p,10,10,12.5f,8,12.5f,16);Stroke(g,p,10,16,15,16);break;
                        case Symbol.Pencil:
                            Stroke(g,p,4,20,5,15,16,4,20,8,9,19,4,20);
                            Stroke(g,p,13.5f,6.5f,17.5f,10.5f);break;
                        case Symbol.Text:
                            p.Width=2.1f;Stroke(g,p,5,8,5,5,19,5,19,8);
                            Stroke(g,p,12,5,12,19);Stroke(g,p,9,19,15,19);break;
                        case Symbol.Mosaic:
                            using(var pale=new SolidBrush(Color.FromArgb(88,color))){
                                for(int y=0;y<3;y++)for(int x=0;x<3;x++)
                                    g.FillRectangle(((x+y)&1)==0?b:pale,3.5f+x*6,3.5f+y*6,5,5);
                            }
                            break;
                        case Symbol.Eraser:
                            Stroke(g,p,8,19.5f,3,14.5f,13.5f,4,20,10.5f,11,19.5f,8,19.5f,21,19.5f);
                            Stroke(g,p,7,10.5f,13.5f,17);break;
                        case Symbol.Undo:case Symbol.Redo:
                            if(icon==Symbol.Redo){g.TranslateTransform(24,0);g.ScaleTransform(-1,1);}
                            Stroke(g,p,9,4,4,9,9,14);Stroke(g,p,4,9,15,9);
                            g.DrawArc(p,10,9,10,10,270,180);Stroke(g,p,15,19,8,19);break;
                        case Symbol.Close:
                            Stroke(g,p,6,6,18,18);Stroke(g,p,6,18,18,6);break;
                        case Symbol.Redact:
                            Stroke(g,p,3,5,21,5); Stroke(g,p,3,19,16,19);
                            g.FillRectangle(b,3,9,18,6); break;
                        case Symbol.Magnify:
                            g.DrawEllipse(p,3,3,13,13); Stroke(g,p,14,14,21,21);
                            Stroke(g,p,6.5f,9.5f,12.5f,9.5f); Stroke(g,p,9.5f,6.5f,9.5f,12.5f);break;
                        case Symbol.Spotlight:
                            g.DrawEllipse(p,6,6,12,12);
                            Stroke(g,p,12,2,12,4); Stroke(g,p,12,20,12,22);
                            Stroke(g,p,2,12,4,12); Stroke(g,p,20,12,22,12);break;
                        case Symbol.Highlight:
                            Stroke(g,p,5,13,15,3,21,9,11,19,5,13);
                            Stroke(g,p,7,15,4,18,6,20,9,17); Stroke(g,p,3,21,19,21);break;
                        case Symbol.Record:
                            g.DrawEllipse(p,3,3,18,18); g.FillEllipse(b,8,8,8,8); break;
                        case Symbol.Scroll:
                            Stroke(g,p,5,8,5,3,19,3,19,8); Stroke(g,p,5,16,5,21,19,21,19,16);
                            Stroke(g,p,12,7,12,17); Stroke(g,p,8,13,12,17,16,13);break;
                        case Symbol.Barcode:
                            g.DrawRectangle(p,4,4,6,6); g.DrawRectangle(p,14,4,6,6);
                            g.DrawRectangle(p,4,14,6,6); Stroke(g,p,14,14,16,14,16,17,20,17,20,20);
                            Stroke(g,p,14,19,14,20); break;
                        case Symbol.Ocr:
                            Stroke(g,p,3,8,3,3,8,3); Stroke(g,p,16,3,21,3,21,8);
                            Stroke(g,p,3,16,3,21,8,21); Stroke(g,p,16,21,21,21,21,16);
                            Stroke(g,p,8,8,16,8); Stroke(g,p,12,8,12,16); break;
                        case Symbol.Pin:
                            Stroke(g,p,13,3,21,11,18,11,13,16,13,20,4,11,8,11,13,6,13,3);
                            Stroke(g,p,8.5f,15.5f,3,21);break;
                        case Symbol.Save:
                            Stroke(g,p,12,3,12,15);Stroke(g,p,7.5f,10.5f,12,15,16.5f,10.5f);
                            Stroke(g,p,4,15,4,19,5,20,19,20,20,19,20,15);break;
                        case Symbol.Copy:
                            using(var box=IconFont.RoundedRect(new RectangleF(8.5f,8.5f,12,12),2.2f))g.DrawPath(p,box);
                            Stroke(g,p,5.5f,15.5f,4,15.5f,3.5f,15,3.5f,5,5,3.5f,15,3.5f,15.5f,4,15.5f,5.5f);break;
                        case Symbol.Done:
                            p.Width=2.5f;Stroke(g,p,4.5f,12,10,17.5f,20,6.5f);break;
                        case Symbol.Opacity:
                            g.DrawEllipse(p,4,4,16,16);g.FillPie(b,4,4,16,16,90,180);break;
                        case Symbol.Bold:
                            p.Width=2.7f;Stroke(g,p,7,4,7,20);
                            for(int i=0;i<2;i++){
                                int w=13+i,y=4+i*8;
                                Stroke(g,p,7,y,w,y);g.DrawArc(p,w-4,y,8,8,270,180);Stroke(g,p,w,y+8,7,y+8);
                            }
                            break;
                        case Symbol.Italic:
                            p.Width=2.2f;Stroke(g,p,10,4,19,4);Stroke(g,p,5,20,14,20);Stroke(g,p,14.5f,4,9.5f,20);break;
                    }
                }
            }finally{g.Restore(saved);}
        }
    }
}

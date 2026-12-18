using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;
using System.Threading.Tasks;
using Timer = System.Windows.Forms.Timer;

namespace MemoryGuardApp
{

    internal sealed class Palette
    {
        public bool Dark, Contrast;
        public Color Ink,Muted,Link,Line,Top,Base,Accent,White=Color.White;
        public static Color Hex(int n){return Color.FromArgb(unchecked((int)0xff000000)|n);}
        public Palette(bool dark,bool contrast,int percent,bool paused)
        {
            Dark=dark; Contrast=contrast;
            Ink=Hex(dark?0xF1F1F0:0x202020); Muted=Hex(dark?0xB1B1B1:0x686868);
            Link=Ink;
            Line=Color.FromArgb(dark?39:36,Muted);
            Top=Hex(dark?0x202020:0xFDFDFC); Base=Hex(dark?0x1C1C1C:0xF8F8F7);
            White=Hex(dark?0x191919:0xFFFFFF);
            Accent=paused?Muted:percent>=90?Hex(dark?0xF48D70:0xCB563B):
                percent>=75?Hex(dark?0xE1B675:0xB3772F):Ink;
            if(contrast)
            {
                Ink=Muted=Link=Line=SystemColors.WindowText;
                Top=Base=SystemColors.Window; Accent=SystemColors.Highlight;
                White=SystemColors.HighlightText;
            }
        }
    }

    internal sealed partial class Scene
    {
        public const int W=448,H=824;
        readonly Graphics g;
        readonly Palette p;
        readonly MainForm form;
        readonly GuardSession s;
        readonly bool dark;

        public Scene(Graphics surface,MainForm window,float zoom)
        {
            g=surface; form=window; s=window.Session;
            dark=window.Dark;
            p=new Palette(dark,window.Contrast,s.Data.LoadPercent,s.Paused);
            g.ScaleTransform(zoom,zoom);
            g.TextRenderingHint=TextRenderingHint.AntiAlias;g.TextContrast=3;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        }
        static Color C(int hex){return Palette.Hex(hex);}
        static Color A(int alpha,Color c){return Color.FromArgb(alpha,c);}
        static Color Light(int alpha){return A(alpha,Color.White);}
        static GraphicsPath Round(float x,float y,float w,float h,float r)
        {
            var path=new GraphicsPath();
            float d=Math.Min(Math.Min(h,w),r*2);
            path.AddArc(x,y,d,d,180,90);path.AddArc(x+w-d,y,d,d,270,90);
            path.AddArc(x+w-d,y+h-d,d,d,0,90);path.AddArc(x,y+h-d,d,d,90,90);
            path.CloseFigure(); return path;
        }
        void Box(float x,float y,float w,float h,float r,Color fill,Color rim,float width=1)
        {
            using(var path=Round(x,y,w,h,r))
            {
                if(fill.A>0)using(var b=new SolidBrush(fill))g.FillPath(b,path);
                if(rim.A>0)using(var pen=new Pen(rim,width))g.DrawPath(pen,path);
            }
        }
        void Dot(float x,float y,float r,Color color)
        {
            using(var b=new SolidBrush(color))g.FillEllipse(b,x-r,y-r,r*2,r*2);
        }
        void Line(Color c,float width,params float[] coords)
        {
            using(var pen=new Pen(c,width))
            {
                pen.StartCap=pen.EndCap=LineCap.Round;
                pen.LineJoin=LineJoin.Round;
                for(int i=2;i<coords.Length;i+=2)g.DrawLine(pen,coords[i-2],coords[i-1],coords[i],coords[i+1]);
            }
        }
        void Label(string text,float x,float y,float size,Color color,bool bold=false,int align=0,bool latin=false,float max=444)
        {
            string family=latin?(bold?"Segoe UI Semibold":"Segoe UI"):"Microsoft YaHei UI";
            using(var font=new Font(family,size,bold&&!latin?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
            using(var ink=new SolidBrush(color))
            using(var sf=new StringFormat(StringFormat.GenericTypographic))
            {
                sf.Alignment=align==0?StringAlignment.Center:align<0?StringAlignment.Near:StringAlignment.Far;
                sf.LineAlignment=StringAlignment.Center;
                sf.FormatFlags=StringFormatFlags.NoWrap|StringFormatFlags.NoClip;
                sf.Trimming=StringTrimming.EllipsisCharacter;
                g.DrawString(text,font,ink,new RectangleF(align<0?x:align>0?x-max:x-max/2,y-size,max,size*2),sf);
            }
        }
        public void Background(bool glass,bool clipped=false)
        {
            if(!clipped)g.Clear(Color.Transparent);
            g.CompositingMode=CompositingMode.SourceCopy;
            int alpha=glass?(dark?222:214):255;
            using(var b=new LinearGradientBrush(new Point(0,0),new Point(W,H),A(alpha,p.Top),A(alpha,p.Base)))
                g.FillRectangle(b,0,0,W,H);
            g.CompositingMode=CompositingMode.SourceOver;
            if(!p.Contrast)Box(.5f,.5f,W-1,H-1,8,Color.Transparent,Light(dark?21:98),.8f);
        }
    }
}

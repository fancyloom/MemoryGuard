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

    internal static class Crystal
    {
        // Layer geometry matches Feather layers (MIT). See NOTICE.md. Stroke weight increases for small tray sizes.
        public static void Mark(Graphics g,float x,float y,float size,Color color)
        {
            var state=g.Save();
            g.TranslateTransform(x,y);g.ScaleTransform(size/24,size/24);
            using(var p=new Pen(color,size<=18?2.45f:1.95f))
            {
                p.LineJoin=LineJoin.Round;
                p.StartCap=p.EndCap=LineCap.Round;
                g.DrawPolygon(p,new[]{new Point(2,7),new Point(12,2),new Point(22,7),new Point(12,12)});
                g.DrawLines(p,new[]{new Point(2,12),new Point(12,17),new Point(22,12)});
                g.DrawLines(p,new[]{new Point(2,17),new Point(12,22),new Point(22,17)});
            }
            g.Restore(state);
        }
        public static Bitmap Draw(int size,int state)
        {
            var image=new Bitmap(size,size,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(image))
            using(var path=new GraphicsPath())
            {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                float d=size*.51f,edge=size-.75f-d;
                path.AddArc(.75f,.75f,d,d,180,90);path.AddArc(edge,.75f,d,d,270,90);
                path.AddArc(edge,edge,d,d,0,90);path.AddArc(.75f,edge,d,d,90,90);path.CloseFigure();
                Color bg=new[]{Color.FromArgb(34,34,34),Color.DarkGoldenrod,Color.IndianRed,Color.SlateGray}[state];
                using(var b=new SolidBrush(bg))g.FillPath(b,path);
                using(var p=new Pen(Color.FromArgb(180,255,255,255),.9f))g.DrawPath(p,path);
                float pad=size<=32?size*.124f:size*.175f;
                if(state==3)
                {
                    using(var pen=new Pen(Color.White,size*.12f))
                    {
                        g.DrawLine(pen,.38f*size,.27f*size,.38f*size,.73f*size);
                        g.DrawLine(pen,.62f*size,.27f*size,.62f*size,.73f*size);
                    }
                }
                else Mark(g,pad,pad,size-2*pad,Color.White);
            }
            return image;
        }
#if MAKEICON
        static void Main()
        {
            using(var master=Draw(1024,0)) master.Save("Assets/Crystal.png",ImageFormat.Png);
            int[] sizes={16,20,24,32,40,48,64,128,256};
            var data=new List<byte[]>();
            using(var writer=new BinaryWriter(File.Create("Assets/app.ico")))
            {
                writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)sizes.Length);
                int offset=6+16*sizes.Length;
                foreach(int size in sizes)
                using(var bmp=Draw(size,0))
                using(var ms=new MemoryStream())
                {
                    bmp.Save(ms,ImageFormat.Png);
                    data.Add(ms.ToArray());
                    writer.Write((byte)size);writer.Write((byte)size);writer.Write((ushort)0);
                    writer.Write((ushort)1);writer.Write((ushort)32);writer.Write((int)ms.Length);
                    writer.Write(offset);offset+=(int)ms.Length;
                }
                foreach(byte[] frame in data) writer.Write(frame);
            }
        }
#endif
    }
    internal sealed class BadgeIconSet : IDisposable
    {
        readonly Dictionary<string,Icon> icons=new Dictionary<string,Icon>();
        public BadgeIconSet()
        {
            int i=0;
            foreach(string key in new[]{"Green","Amber","Red","Paused"})
            using(Bitmap b=Crystal.Draw(Math.Min(32,Math.Max(16,SystemInformation.SmallIconSize.Width)),i++))
            {
                IntPtr h=b.GetHicon();
                try { using(Icon borrowed=Icon.FromHandle(h)) icons.Add(key,(Icon)borrowed.Clone()); }
                finally { NativeMethods.DestroyIcon(h); }
            }
        }
        public Icon Get(string key){return icons[key];}
        public void Dispose(){foreach(var item in icons.Values)item.Dispose();}
    }
}

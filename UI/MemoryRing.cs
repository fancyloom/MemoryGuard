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

    internal sealed partial class Scene
    {
        const float cx=224,cy=142;
        void Rolling(int a,int b,float x,float size,float u)
        {
            var state=g.Save();
            g.SetClip(new RectangleF(cx-57,cy-33,114,46),System.Drawing.Drawing2D.CombineMode.Intersect);
            Label(a.ToString(),x,cy-11-u*47,size,A((int)(255*(1-u*.55f)),p.Ink),false,0,true);
            Label(b.ToString(),x,cy-11+(1-u)*47,size,A((int)(255*(.45f+u*.55f)),p.Ink),false,0,true);
            g.Restore(state);
        }
        void Ring()
        {
            float percent=form.Display;
            using(var track=new Pen(p.Contrast?p.Muted:A(dark?26:20,p.Ink),p.Contrast?2:8))
                g.DrawEllipse(track,cx-73,cy-73,146,146);
            if(percent>0)
            using(var progress=new Pen(p.Accent,8))
            {
                progress.StartCap=progress.EndCap=LineCap.Round;
                g.DrawArc(progress,cx-73,cy-73,146,146,-90,percent*3.6f);
            }
            int n=(int)Math.Floor(percent);
            float u=percent-n;
            float size=percent>99?52-6*u:52;
            if(n==100)size=46;
            if(u<.001f || p.Contrast || !form.ShortStep)
                Label(Math.Round(percent).ToString(),cx-12,cy-11,size,p.Ink,false,0,true);
            else
            {
                // Adjacent values cross at a fixed baseline; keep unchanged digits solid.
                int next=n+1;
                if(n>=10 && n/10==next/10)
                {
                    Label((n/10).ToString(),cx-26,cy-11,size,p.Ink,false,0,true);
                    Rolling(n%10,next%10,cx+2,size,u);
                }
                else Rolling(n,next,cx-12,size,u);
            }
            float sign=16+14*Math.Min(1,Math.Max(0,percent-9))+10*Math.Max(0,percent-99);
            Label("%",cx+sign,cy-1,22,p.Ink,false,0,true);
            Label("内存占用",cx,cy+25,13,p.Muted);
        }
    }
}

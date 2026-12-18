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
        void Chart()
        {
            var list=s.History;
            if(list.Count==0)return;
            DateTime end=list.Last().Time;
            float lo=list.Min(t=>t.Percent),hi=list.Max(t=>t.Percent);
            float span=Math.Max(6,hi-lo);
            float center=(lo+hi)*.5f;
            for(int i=0;i<3;i++)Line(p.Line,.65f,30,541+21*i,418,541+21*i);
            var pts=list.Select(t=>new PointF(416-(float)(end-t.Time).TotalSeconds*6.4f,562-(t.Percent-center)*33/span)).ToArray();
            Color c=p.Contrast?p.Ink:C(dark?0xCECECE:0x515355);
            if(pts.Length>1)
            using(var path=new GraphicsPath())
            {
                for(int i=1;i<pts.Length;i++)
                {
                    var a=pts[i-1]; var b=pts[i];
                    float m=(a.X+b.X)/2;
                    path.AddBezier(a,new PointF(m,a.Y),new PointF(m,b.Y),b);
                }
                using(var pen=new Pen(c,1.55f))g.DrawPath(pen,path);
                path.AddLine(416,588,pts[0].X,588);path.CloseFigure();
                using(var brush=new LinearGradientBrush(new Point(0,538),new Point(0,590),A(37,c),A(0,c)))
                    g.FillPath(brush,path);
            }
            int nearest=-1;
            for(int i=0;i<pts.Length;i++)
            {
                var pt=pts[i];
                if(list[i].Clean)Dot(pt.X,pt.Y,3,p.Link);
                if(form.Hover==Hit.Chart && Math.Abs(pt.X-form.Pointer.X)<18 &&
                    (nearest<0 || Math.Abs(pt.X-form.Pointer.X)<Math.Abs(pts[nearest].X-form.Pointer.X)))nearest=i;
            }
            var tip=pts.Last();
            Dot(tip.X,tip.Y,4,p.Top);Dot(tip.X,tip.Y,2.9f,c);
            if(nearest>=0)
            {
                var sample=list[nearest]; var pt=pts[nearest];
                Dot(pt.X,pt.Y,4,c);
                float x=Math.Max(88,Math.Min(360,pt.X));
                Box(x-60,506,120,26,12,p.Ink,Color.Transparent);
                Label(sample.Time.ToLocalTime().ToString("HH:mm:ss")+"    "+sample.Percent+"%",x,519,13,p.Top,true,0,true);
            }
        }
    }
}

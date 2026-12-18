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

    internal enum Hit { None, Clean, Gentle, Balanced, Aggressive, Details, Pause, Theme, Hide, Exit, Back, Admin, Refresh, Chart }
    internal sealed partial class Scene
    {
        static readonly RectangleF[] targets={
            RectangleF.Empty,new RectangleF(28,327,392,46),
            new RectangleF(28,389,130,40),new RectangleF(159,389,130,40),new RectangleF(290,389,130,40),
            new RectangleF(332,560,92,31),new RectangleF(316,779,108,37),
            new RectangleF(323,9,36,36),new RectangleF(360,9,36,36),new RectangleF(397,9,36,36),
            new RectangleF(22,57,100,38),new RectangleF(266,750,158,43),new RectangleF(329,57,94,38),
            new RectangleF(28,496,392,58)
        };
        public static RectangleF Bounds(Hit hit){return targets[(int)hit];}
        public void Paint()
        {
            var state=g.Save();
            g.TranslateTransform(0,form.Offset);
            Title();
            if(form.Details) ProcessDetails(); else Home();
            if(form.FocusHit!=Hit.None && form.FocusHit!=Hit.Clean)
            {
                var r=Bounds(form.FocusHit);
                Box(r.X-2,r.Y-2,r.Width+4,r.Height+4,12,Color.Transparent,p.Link,1.6f);
            }
            g.Restore(state);
        }
        void Title()
        {
            Crystal.Mark(g,22,17,22,p.Ink);
            Label("内存守护",52,28,15,p.Ink,true,-1);
            if(s.Mode!=RunMode.Live) Label(s.Demo?"模拟预览":"只读测量",126,29,12,p.Muted,false,-1);
            foreach(Hit hit in form.Actions)
            {
                if(form.Hover!=hit || hit==Hit.Clean)continue;
                var r=Bounds(hit);
                Box(r.X,r.Y,r.Width,r.Height,13,hit==Hit.Exit?A(68,C(0xF96266)):A(18,p.Ink),Color.Transparent);
            }
            Color c=p.Muted;
            if(!dark)
            {
                using(var path=new GraphicsPath())
                {
                    path.AddArc(334,19,15,15,-68,-245);
                    path.AddBezier(347,31,339,32,337,24,344,19);
                    using(var pen=new Pen(c,1.55f))g.DrawPath(pen,path);
                }
            }
            else
            {
                using(var pen=new Pen(c,1.4f))g.DrawEllipse(pen,337,23,8,8);
                for(int i=0;i<8;i++)
                {
                    float x=(float)Math.Cos(Math.PI*i/4),y=(float)Math.Sin(Math.PI*i/4);
                    Line(c,1.45f,341+6*x,27+6*y,341+8*x,27+8*y);
                }
            }
            Line(c,1.45f,372,27,384,27);
            Line(c,1.5f,410,22,420,32);Line(c,1.5f,420,22,410,32);
        }
        public void PaintTelemetry()
        {
            Ring();
            var d=s.Data;
            Label(string.Format("已使用  {0:0.0} / {1:0.0} GB",form.Used/1024.0,d.TotalPhysMB/1024.0),224,238,14,p.Muted);
            Metric(87,"可用内存",form.Available);
            Metric(224,"备用缓存",form.Standby,d.StandbyMB+d.FreeZeroMB>0);
            Metric(361,"压缩内存",form.Compressed,d.MemCompressionMB>0);
            Button();
            if(form.FocusHit==Hit.Clean)Box(26,325,396,50,12,Color.Transparent,p.Link,1.6f);
        }
        void Home()
        {
            var d=s.Data;
            PaintTelemetry();
            var shift=g.Save();g.TranslateTransform(0,-28);
            Controls();
            g.Restore(shift);
            Label("内存趋势",29,483,14,p.Ink,true,-1);
            Label("近 60 秒",418,483,12.5f,p.Muted,false,1);
            shift=g.Save();g.TranslateTransform(0,-36);Chart();g.Restore(shift);
            Ranking();
            shift=g.Save();g.TranslateTransform(0,172);
            Line(p.Line,.85f,28,599,420,599);
            bool high=d.LoadPercent>=90;
            string status=s.Paused?"已暂停":s.Gaming?"游戏模式":s.Deferred?"等待空闲":high?"内存压力高":"守护中";
            Dot(33,625,3.5f,p.Contrast?p.Ink:s.Paused?p.Muted:high?p.Accent:C(dark?0x58BC89:0x259363));
            Label(status,45,625,13,p.Ink,false,-1);
            float x=45+status.Length*13+12;
            string footer=s.Last==""?(s.Engine.KernelReady||s.Demo?"":"普通权限"):
                s.LastAt.ToString("HH:mm")+"   "+s.Last;
            Label(footer,x,625,12,p.Muted,false,-1,false,318-x);
            Label(s.Paused?"恢复守护":"暂停守护",417,625,13,p.Ink,false,1);
            if(s.Paused)Line(p.Ink,1.5f,343,620,351,625,343,630,343,620);
            else {Line(p.Ink,1.7f,344,621,344,629);Line(p.Ink,1.7f,350,621,350,629);}
            g.Restore(shift);
        }
        void Metric(float x,string name,int value,bool available=true)
        {
            Label(name,x,276,13,p.Muted);
            Label(available?GuardSession.Size(value):"—",x,298,17,p.Ink,true,0,true);
        }
        void Button()
        {
            bool busy=s.Running!=Job.Idle;
            bool result=!busy && s.Feedback!="" && s.Until>DateTime.UtcNow;
            float k=form.Press,f=form.Shine;
            var state=g.Save();
            g.TranslateTransform(224,350-f+1.5f*k);
            g.ScaleTransform(1-.02f*k,1-.02f*k);
            g.TranslateTransform(-224,-350);
            Color bg=p.Contrast?p.Accent:p.Ink;
            Box(28,327,392,46,14,bg,Color.Transparent);
            if(!p.Contrast && f>0)Box(28,327,392,46,14,A((int)(29*f),p.White),Color.Transparent);
            string title=busy?(s.Running==Job.Deep?"正在深度清理…":s.Running==Job.Batch?"正在分批回收…":"正在清理备用缓存…"):
                result?s.Feedback:"一键深度清理";
            if(busy)
            {
                using(var pen=new Pen(p.White,1.6f))g.DrawArc(pen,155,343,14,14,form.Phase*360,245);
            }
            Label(title,busy?237:224,350,15,p.White,true);
            g.Restore(state);
        }
        void Controls()
        {
            Box(28,417,392,40,12,p.Contrast?p.Base:A(dark?16:13,p.Ink),p.Contrast?p.Ink:Color.Transparent);
            float x=31+form.Slider*130;
            if(!p.Contrast)Box(x,421,126,34,9,A(18,Color.Black),Color.Transparent);
            Box(x,420,126,34,9,p.Contrast?p.Accent:dark?C(0x454545):Color.White,p.Contrast?p.Ink:A(12,p.Ink),.8f);
            for(int i=0;i<3;i++) Label(s.Profiles[i].ShortLabel,94+i*130,437,13.5f,
                i==s.Selected?(p.Contrast?p.White:p.Link):p.Muted,i==s.Selected);
            string caption=string.Format("占用达到 {0}% 时自动回收，每批最多 {1} 个进程",s.Profile.SelectiveRamThreshold,GuardSession.Limit(s.Profile,false));
            if(s.Profile.Key!=GuardProfileKey.Gentle && s.Data.LoadPercent>=80 && !s.Paused)
                caption=string.Format("高压分批回收 · 每批最多 {0} 个 · 优先处理空闲进程",GuardSession.Limit(s.Profile,false));
            if(s.Gaming && !s.Paused)
                caption=s.AutoDeep?"游戏中每批最多 4 个 · 高压未缓解且空闲 "+s.GameIdleSeconds+" 秒才深清":"游戏中每批最多 4 个 · 托盘自动深清已关闭";
            Label(caption,224,477,12.6f,p.Muted);
        }
    }
}

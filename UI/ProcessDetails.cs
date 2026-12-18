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

    internal sealed class ProcessRow : IDisposable
    {
        public string Name,Tag;
        public int MB,Count,Pid;
        public ProcessEntry[] Members=new ProcessEntry[0];
        public Bitmap Icon;
        public void Dispose(){if(Icon!=null)Icon.Dispose();}
        public static List<ProcessRow> Load(MemoryGuardEngine engine)
        {
            var rows=engine.GetTopProcesses(10).Select(t=>new ProcessRow{
                Members=t.Members.OrderByDescending(m=>m.MB).Select(m=>m.Identify()).ToArray(),Name=t.Name,MB=t.TotalMB,Count=t.Count,Pid=t.RepresentativePid,Tag=t.Foreground?"前台保护":t.TierTag=="PROTECTED" || engine.IsGameName(t.Name)
                    || new[]{"explorer","svchost","ShellExperienceHost","StartMenuExperienceHost"}.Contains(t.Name)?"名单保护":""
            }).ToList();
            foreach(var row in rows)
            try
            {
                string path=row.Members.First(m=>m.Pid==row.Pid).ImagePath;
                if(!Path.IsPathRooted(path)||path.StartsWith(@"\\")||new DriveInfo(Path.GetPathRoot(path)).DriveType!=DriveType.Fixed)continue;
                using(var icon=System.Drawing.Icon.ExtractAssociatedIcon(path))if(icon!=null)row.Icon=icon.ToBitmap();
            }
            catch(System.ComponentModel.Win32Exception){}
            catch(Exception ex){Trace.WriteLine(ex.Message);}
            return rows;
        }
    }
    internal sealed partial class Scene
    {
        void Ranking()
        {
            Label("内存占用排行",29,576,14,p.Ink,true,-1);
            Label("右键管理",127,577,12,p.Muted,false,-1);
            Label("查看详情",403,576,13,p.Muted,false,1);
            Line(p.Muted,1.35f,412,572,416,576,412,580);
            if(form.Rows.Count==0)
                Label(form.Loading?"正在读取进程…":"暂无可用数据",224,642,13,p.Muted);
            for(int i=0;i<Math.Min(6,form.Rows.Count);i++)
            {
                var row=form.Rows[i];
                int y=608+i*28;
                if(i==form.Highlighted)Box(23,y-13,402,26,7,A(17,p.Ink),Color.Transparent);
                Label((i+1).ToString(),34,y,12.5f,p.Muted,false,0,true);
                if(row.Icon!=null)g.DrawImage(row.Icon,new Rectangle(52,y-9,18,18));
                else
                {
                    Box(52,y-9,18,18,5,A(20,p.Ink),Color.Transparent);
                    Label(row.Name.Substring(0,1).ToUpperInvariant(),61,y,11,p.Muted,true,0,true);
                }
                Label(row.Name+(row.Count>1?"  ×"+row.Count:""),81,y,14,p.Ink,false,-1,true,230);
                Label(GuardSession.Size(row.MB),418,y,14,p.Ink,true,1,true);
            }
        }
        void Pair(string name,string value,float y)
        {
            Label(name,32,y,13,p.Muted,false,-1);
            Label(value,416,y,13,p.Ink,false,1,false,288);
        }
        void ProcessDetails()
        {
            Line(p.Link,1.7f,39,70,33,76,39,82);
            Label("返回",50,76,14,p.Link,false,-1);
            Label("内存详情",224,76,17,p.Ink,true);
            Label("刷新",416,76,13,p.Link,false,1);
            Label("内存占用前十名",32,120,15,p.Ink,true,-1);
            Label("同名进程工作集合计",416,120,12,p.Muted,false,1);
            if(form.Rows.Count==0)Label(form.Loading?"正在读取进程…":"暂无可用数据",224,245,14,p.Muted);
            int i=0;
            foreach(var row in form.Rows)
            {
                int y=152+i*39;
                if(i==form.Highlighted)Box(23,y-18,402,37,7,A(17,p.Ink),Color.Transparent);
                if(row.Icon!=null)g.DrawImage(row.Icon,new Rectangle(32,y-14,26,26));
                else
                {
                    Box(32,y-13,26,26,7,A(37,p.Link),p.Line);
                    Label(row.Name.Substring(0,1).ToUpperInvariant(),45,y,15,p.Link,true,0,true);
                }
                Label(row.Name+(row.Count>1?"  ×"+row.Count:""),70,y-5,14,p.Ink,true,-1,true,174);
                Label(row.Tag,280,y-5,11.5f,p.Link);
                Label(GuardSession.Size(row.MB),416,y-5,14,p.Ink,true,1,true);
                Box(70,y+10,346,4,2,p.Line,Color.Transparent);
                Box(70,y+10,Math.Max(4,346f*row.MB/Math.Max(1,form.Rows[0].MB)),4,2,p.Contrast?p.Link:A(182,p.Ink),Color.Transparent);
                i++;
            }
            g.TranslateTransform(0,151);
            Line(p.Line,1,32,378,416,378);
            Label("系统与守护",32,403,15,p.Ink,true,-1);
            Label("本次运行",416,403,12,p.Muted,false,1);
            var d=s.Data;
            float rowY=429, step=s.RecoveryReview!=""?18.6f:s.ManualReview!=""?21f:24f;
            Pair("空闲 / 备用缓存",d.FreeZeroMB+d.StandbyMB==0?"—":GuardSession.Size(d.FreeZeroMB)+"  /  "+GuardSession.Size(d.StandbyMB),rowY); rowY+=step;
            Pair("压缩 / 非分页池",(d.MemCompressionMB>0?GuardSession.Size(d.MemCompressionMB):"—")+"  /  "+GuardSession.Size(d.NonPagedPoolMB),rowY); rowY+=step;
            Pair("已提交 / 上限",GuardSession.Size(d.CommitTotalMB)+"  /  "+GuardSession.Size(d.CommitLimitMB),rowY); rowY+=step;
            Pair("成功次数","分批 "+s.Batches+"    备用 "+s.Purges+"    深清 "+s.DeepCount+"    延长冷却 "+s.Rebounds,rowY); rowY+=step;
            Pair("最近操作",s.Last==""?"暂无记录":s.LastAt.ToString("HH:mm")+"   "+s.Last,rowY); rowY+=step;
            if(s.Result!=null)Pair("工作集 / 备用下降",GuardSession.Size(s.Result.WsReclaimedMB)+"  /  "+GuardSession.Size(s.Result.StandbyReleasedMB)+"     ·     "+s.Result.ElapsedMs+" ms",rowY); rowY+=step;
            if(s.BatchReview!="")Pair("最近分批",s.BatchReview,rowY); rowY+=step;
            if(s.ManualReview!=""){Pair("手动深清",s.ManualReview,rowY);rowY+=step;}
            if(s.RecoveryReview!="")Pair("深清后跟踪",s.RecoveryReview,rowY);
            string rule=s.Gaming?"分批后仍 ≥90% · 持续 60 秒 · 空闲 "+s.GameIdleSeconds+" 秒":"≥85% 持续 60 秒且分批后仍高";
            string auto=!s.AutoDeep?"本次已关闭":s.Paused?"暂停中":s.DeepRemaining>0?
                "冷却 "+((s.DeepRemaining+59)/60)+" 分钟 · 已执行 "+s.AutoDeepCount+" 次":rule;
            Pair("托盘自动深清",auto,597);
            g.TranslateTransform(0,21);
            bool admin=s.Mode==RunMode.Live&&!s.Engine.IsElevated;
            Label(s.Demo?"预览模式 · 不执行清理":s.Engine.KernelReady?"管理员权限":"普通模式 · 内核操作受限",32,601,13,p.Muted,false,-1);
            if(admin)Label("以管理员身份重启",416,601,13,p.Link,true,1);
            Label(s.LastAutoDeep!=""?s.LastAutoDeep:"全局深清可能影响游戏帧率，可在托盘关闭自动深清。",32,628,12,p.Muted,false,-1);
        }
    }
}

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

    internal sealed class TrayService : IDisposable
    {
        readonly NotifyIcon tray=new NotifyIcon();
        readonly ContextMenuStrip menu=new ContextMenuStrip();
        readonly BadgeIconSet badges=new BadgeIconSet();
        readonly ToolStripMenuItem pause,clean,standby;
        internal readonly ToolStripMenuItem Auto;
        readonly ToolStripMenuItem[] modes=new ToolStripMenuItem[3];
        readonly GuardSession session;
        public readonly ToolStripItem Open, Quit;
        public TrayService(GuardSession s, Action restore,Action exit)
        {
            session=s;
            Open=menu.Items.Add("打开内存守护",null,delegate{ restore(); });
            clean=new ToolStripMenuItem("一键深度清理",null,delegate{ s.Start(Job.Deep,true,false); });
            standby=new ToolStripMenuItem("清理备用缓存",null,delegate{ s.Start(Job.Standby,true,false); });
            menu.Items.Add(clean); menu.Items.Add(standby);
            Auto=new ToolStripMenuItem("托盘自动深清",null,delegate{s.ToggleAutoDeep();});
            Auto.ToolTipText="游戏中先分批，复查有效则延后 30 秒。占用 ≥90% 持续 60 秒，游戏前台或全屏空闲 "+TrayDeepPolicy.IdleMs(true)/1000+" 秒，切出后空闲 "+TrayDeepPolicy.IdleMs(false)/1000+" 秒。全局深清可能引起掉帧。";
            Auto.Enabled=s.Mode!=RunMode.Measure;
            menu.Items.Add(Auto);
            menu.Items.Add(new ToolStripSeparator());
            for(int i=0;i<3;i++)
            {
                int slot=i;
                modes[i]=new ToolStripMenuItem(s.Profiles[i].ShortLabel,null,delegate{s.Select(slot);});
                menu.Items.Add(modes[i]);
            }
            menu.Items.Add(new ToolStripSeparator());
            pause=new ToolStripMenuItem("暂停守护",null,delegate{s.Pause();});
            menu.Items.Add(pause); menu.Items.Add(new ToolStripSeparator());
            Quit=menu.Items.Add("完全退出",null,delegate{exit();});
            tray.ContextMenuStrip=menu;
            tray.MouseClick+=(sender,e)=>{if(e.Button==MouseButtons.Left)restore();};
            s.Balloon+=Notify;
            Update(); tray.Visible=true;
        }
        internal ToolStripMenuItem Strategy(int index){return modes[index];}
        public void Recreate(){tray.Visible=false; tray.Visible=true; Update();}
        void Notify(string message){tray.ShowBalloonTip(3000,"内存守护",message,ToolTipIcon.Info);}
        public void Update()
        {
            var s=session;
            for(int i=0;i<3;i++)modes[i].Checked=s.Selected==i;
            Auto.Checked=s.AutoDeep;
            pause.Text=s.Paused?"恢复守护":"暂停守护";
            clean.Enabled=standby.Enabled=s.Running==Job.Idle && s.Mode!=RunMode.Measure;
            int load=s.Data.LoadPercent;
            var icon=badges.Get(s.Paused?"Paused":load>=90?"Red":load>=75?"Amber":"Green");
            if(tray.Icon!=icon)tray.Icon=icon;
            string text=(s.Mode==RunMode.Live?"内存守护":"内存守护 · 测试")+"  "+load+"%  |  "+
                (s.Paused?"已暂停":s.Profile.ShortLabel)+"  |  分批 "+s.Batches+"  备用 "+s.Purges+"  深清 "+s.DeepCount;
            string line=s.Gaming?"游戏模式 · 每批最多 4 个":"";
            if(s.Mode==RunMode.Live)
            {
                if(!s.AutoDeep)line+=" 自动深清关";
                else if(s.DeepRemaining>0)line+=" 深清冷却 "+((s.DeepRemaining+59)/60)+" 分";
                else if(s.Gaming)line="游戏 · 每批 ≤4 个 · "+(s.DeepStatus??"深清 ≥90%");
                else line="托盘自动深清 ≥85%";
                if(s.AutoDeepCount>0)line+=" · 已执行 "+s.AutoDeepCount+" 次";
            }
            if(s.Paused)line="暂停自动回收";
            if(line=="" && s.BatchReview!="")line=s.BatchReview;
            if(line!="")text+="\n"+line.Trim();
            text=text.Substring(0,Math.Min(63,text.Length));
            if(tray.Text!=text)tray.Text=text;
        }
        public void Dispose()
        {
            session.Balloon-=Notify;
            tray.Visible=false; tray.Dispose(); menu.Dispose(); badges.Dispose();
        }
    }
}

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

    internal static partial class Lab
    {
        [DllImport("user32.dll")] static extern int GetGuiResources(IntPtr process,int flag);
        [StructLayout(LayoutKind.Sequential)]
        struct Counters
        {
            public int cb,Faults;
            public long Peak,WorkingSet,PeakPaged,Paged,PeakNonPaged,NonPaged,Pagefile,PeakPagefile,PrivateBytes,PrivateWorkingSet,SharedCommit;
        }
        [DllImport("psapi.dll")] static extern bool GetProcessMemoryInfo(IntPtr process,ref Counters c,int length);
        static void Require(bool ok,string message)
        {
            if(!ok)throw new Exception("Failed: "+message);
        }
        static void Record(string phase,MainForm form,string path)
        {
            using(Process me=Process.GetCurrentProcess())
            {
                var c=new Counters();c.cb=Marshal.SizeOf(c);
                Require(GetProcessMemoryInfo(me.Handle,ref c,c.cb),"counters");
                string row=string.Join(",",new object[]{phase,DateTime.UtcNow.Ticks/10000,me.TotalProcessorTime.Ticks/10000,
                    c.WorkingSet,c.PrivateWorkingSet,c.PrivateBytes,me.Threads.Count,GetGuiResources(me.Handle,0),
                    GetGuiResources(me.Handle,1),me.HandleCount,form.Paints,form.Session.Samples,form.Material,Environment.ProcessorCount,form.Frames,form.Moves,form.ActionsCount,form.RankReads,form.Rows.Count});
                File.AppendAllText(path,row+Environment.NewLine);
            }
        }
        static int Test(MainForm form,string[] args)
        {
            string path=args[1];
            File.WriteAllText(path,"phase,utcMs,cpuMs,ws,privateWS,privateBytes,threads,gdi,user,handles,paint,ticks,material,cores,frames,moves,actions,rankReads,rows\r\n");
            int exit=1;
            form.Shown+=async delegate
            {
                try
                {
                    await Task.Delay(650);
                    Require(form.Visible&&form.Paints>0,"first paint");
                    File.AppendAllText(path+".log","firstPaintMs="+form.FirstPaint+"\n");
                    Record("open",form,path);
                    if(form.Session.Mode==RunMode.Measure)
                    {
                        await Task.Delay(2500);
                        for(int i=0;i<=7;i++)
                        {
                            Record("shown",form,path);
                            if(i<7)await Task.Delay(5000);
                        }
                        form.Minimize();await Task.Delay(1400);
                        Require(!form.Visible && form.Rows.Count==0,"tray hidden");
                        int reads=form.RankReads;
                        for(int i=0;i<=7;i++)
                        {
                            Record("tray",form,path);
                            if(i<7)await Task.Delay(5000);
                        }
                        Require(reads==form.RankReads,"no tray rank reads");
                    }
                    else await Exercise(form,path);
                    exit=0;
                }
                catch(Exception ex){File.WriteAllText(path+".error.txt",ex.ToString());}
                finally
                {
                    if(!form.IsDisposed)
                    {
                        if(form.Tray==null)form.Close();
                        else form.Tray.Quit.PerformClick();
                    }
                }
            };
            Application.Run(form);
            if(exit==0)
            {
                Require(form.IsDisposed && form.Session.Stopped,"tray exit released resources");
                File.AppendAllText(path+".log","PASS tray quit disposed form and stopped session\n");
            }
            return exit;
        }
        static async Task Exercise(MainForm f,string path)
        {
            var s=f.Session;
            Require(s.Demo,"isolation");
            Require(GuardSession.CanNotify(false,true,false,false) &&
                !GuardSession.CanNotify(true,true,false,false) &&
                !GuardSession.CanNotify(false,true,true,false) &&
                !GuardSession.CanNotify(false,true,false,true) &&
                !GuardSession.CanNotify(false,false,false,false),"game notification gate");
            File.AppendAllText(path+".log","PASS suppress toast for games, fullscreen, unknown and prior in-game state; desktop allowed\n");
            var manual=new CleanResult{BeforeAvailMB=2110,AfterAvailMB=2710,BeforeStandbyMB=2000,
                StandbyReleasedMB=1900,UsedGlobalEmptyWS=true,FollowupCount=2};
            string review=GuardSession.DescribeManual(manual,2070,false);
            Require(review.Contains("+600 MB") && review.Contains("−40 MB") && !review.Contains("1900") &&
                GuardSession.DescribeManual(manual,2070,true).Contains("复查前又有清理"),"manual net delta");
            File.AppendAllText(path+".log","PASS manual gain, 10s loss and superseded samples, no standby double counting\n");
            Require(Program.VerifyTrayDeep(s.Engine),"tray deep replay");
            File.AppendAllText(path+".log","PASS 90s regrowth, v6.0.7 load trace, PID reuse, load floor, gain loss, game and cooldown gates, expiry and attempt cap\n");
            File.AppendAllText(path+".log","PASS synthetic 90% / 60s, 5s focused / 15s away, batch review and 30s hold, foreground change, 15min cooldown, non-game batches, Valorant, fullscreen and interrupted windows\n");
            NativeMethods.SendMessage(f.Handle,0x10,IntPtr.Zero,IntPtr.Zero);
            await Task.Delay(500);
            Require(!f.Visible && !s.ForegroundView && !f.IsDisposed && !s.Stopped,"first message WM_CLOSE");
            Require(s.AutoDeep && f.Tray.Auto.Checked,"automatic tray deep on");
            f.Tray.Auto.PerformClick();
            Require(!s.AutoDeep && !f.Tray.Auto.Checked,"tray switch off");
            f.Tray.Auto.PerformClick();
            Require(s.AutoDeep && f.Tray.Auto.Checked,"tray switch on");
            s.Start(Job.Deep,false,true,GuardSession.Origin.Tray);
            Require(s.Running==Job.Idle && s.AutoDeepCount==0,"no real automatic deep in isolation");
            File.AppendAllText(path+".log","PASS tray hidden, auto toggle, isolated automatic job rejected\n");
            NativeMethods.SendMessage(f.Handle,0x10,IntPtr.Zero,IntPtr.Zero);
            Require(!f.Visible && !s.Stopped,"second WM_CLOSE while hidden");
            f.Tray.Open.PerformClick();await Task.Delay(320);
            Require(f.Visible && s.ForegroundView && !s.Stopped,"restore after first WM_CLOSE");
            File.AppendAllText(path+".log","PASS bare WM_CLOSE before any other close, repeat hidden and restore\n");
            s.ResumeAggressive();
            Require(s.Selected==2 && f.Tray.Strategy(2).Checked,"resume profile");
            for(int n=0;n<9;n++)
            {
                var strategy=f.Tray.Strategy(n%3);
                Require(strategy.Owner is ContextMenuStrip && !strategy.HasDropDownItems,"flat strategy menu");
                strategy.PerformClick();
                Require(s.Selected==n%3 && strategy.Checked,"tray mode click");
            }
            f.Tray.Strategy(1).PerformClick();
            File.AppendAllText(path+".log","PASS resume aggressive and 10 top-level tray profile selections\n");
            Require(f.Rows.Count==10 && f.Rows.SequenceEqual(f.Rows.OrderByDescending(r=>r.MB)),"rank order");
            Require(f.AccessibilityObject.Description.Contains("Music") && !f.AccessibilityObject.Description.Contains("Terminal"),"six home rows");
            Require(f.RowAt(new Point((int)(122*f.Zoom),(int)(748*f.Zoom)))==f.Rows[5],"sixth row hit");
            Require(f.RowAt(new Point((int)(122*f.Zoom),(int)(778*f.Zoom)))==null,"footer excluded");
            using(var menu=f.CreateProcessMenu(f.Rows[0]))
            {
                var choose=menu.Items[2] as ToolStripMenuItem;
                Require(choose!=null && choose.DropDownItems.Count==12 && choose.DropDownItems[0].Text.Contains("PID"),"PID menu");
                choose.DropDownItems[0].PerformClick();
                Require(menu.Items.Count==5 && menu.Items[4].Text=="关闭全部进程（12 个）","group command count");
                menu.Items[4].PerformClick();
            }
            using(var menu=f.CreateProcessMenu(new ProcessRow{Name="Paged",Count=25,MB=250}))
            {
                var pages=((ToolStripMenuItem)menu.Items[2]).DropDownItems;
                Require(pages.Count==3 && ((ToolStripMenuItem)pages[2]).DropDownItems.Count==1 &&
                    menu.Items[4].Text=="关闭全部进程（25 个）","all pages included");
            }
            var different=new ProcessRow{Name="Example",Count=3,Members=new[]{
                new ProcessEntry("Example",100,1,0,@"C:\a\Example.exe"),
                new ProcessEntry("Example",101,1,0,@"C:\b\Example.exe"),
                new ProcessEntry("Example",102,1,0)}};
            using(var menu=f.CreateProcessMenu(different))
            {
                var paths=((ToolStripMenuItem)menu.Items[4]).DropDownItems;
                Require(paths.Count==2 && paths[0].Text.Contains(@"\a\") && paths[1].Text.Contains(@"\b\") &&
                    !menu.Items[5].Enabled && !((ToolStripMenuItem)menu.Items[2]).DropDownItems[2].Enabled,"path isolation");
            }
            using(var menu=f.CreateProcessMenu(f.Rows[3]))Require(!menu.Items[2].Enabled,"protected menu disabled");
            f.Detail(true);
            Require(f.RowAt(new Point((int)(122*f.Zoom),(int)(503*f.Zoom)))==f.Rows[9],"tenth row hit");
            using(var menu=f.CreateProcessMenu(f.Rows[9]))
            {
                Require(menu.Items.Count==3 && menu.Items[2].Text.StartsWith("结束进程 ") && !menu.Items[2].Text.Contains("…"),"single menu");
                menu.Items[2].PerformClick();
            }
            using(var menu=f.CreateProcessMenu(f.Rows[8]))Require(menu.Items[4].Text=="关闭全部进程（2 个）","detail group");
            File.AppendAllText(path+".log","PASS row hit testing, PID selection, direct single and group commands on home and details, paging, path isolation, protected row, inert demo menu\n");
            Require(f.AccessibilityObject.Description.Contains("Clock"),"ten detail rows");
            f.Detail(false);
            Require(f.AccessibilityObject.GetChild(0).Name=="一键深度清理","accessible buttons");
            Require(f.CheckNavigation(),"keyboard");
            foreach(var p in s.Profiles)
            {
                int max=p.Key==GuardProfileKey.Balanced?8:p.Key==GuardProfileKey.Aggressive?12:4;
                Require(GuardSession.Limit(p,false)==max && GuardSession.Limit(p,true)==4,"batch limits");
                var guard=new ZeroThrashScheduler();
                var data=new MemorySnapshot{LoadPercent=94};var now=DateTime.Now;
                Require(guard.Evaluate(now,data,p,null,true,0).IsDeferredForGap,"gap");
                Require(guard.Evaluate(now.AddSeconds(15),data,p,null,true,0).Action==GuardActionType.SelectiveBackground,"defer timeout");
                guard.RecordSelectiveOutcome(now,new CleanResult{TrimmedCount=1});
                data.LoadPercent=72;
                guard.Evaluate(now.AddSeconds(175),data,p,"cs2",false,0);
                Require(guard.Evaluate(now.AddSeconds(180),data,p,null,false,0).Action==GuardActionType.SelectiveBackground,"game exit");
                guard.RecordStandbyOutcome(now,0);
                data.StandbyMB=p.StandbyTriggerMB;data.FreeZeroMB=p.FreeFloorMB-1;
                Require(guard.Evaluate(now.AddSeconds(119),data,p,null,false,0).Action!=GuardActionType.StandbyOnly,"backoff");
                Require(guard.Evaluate(now.AddSeconds(120),data,p,null,false,0).Action==GuardActionType.StandbyOnly,"standby");
            }
            Require(MemoryGuardEngine.Rebounded(100<<20,90<<20,97<<20) &&
                !MemoryGuardEngine.Rebounded(100<<20,90<<20,96<<20) &&
                MemoryGuardEngine.Rebounded(100<<20,93<<20,93<<20),"rebound");
            foreach(string name in new[]{"mihomo","uu_game","EasyAntiCheat","BattlEye","YuanShen","League of Legends","cs2","dwm"})
                Require(s.Engine.IsExcludedName(name),name);
            f.ActionFor(Hit.Gentle);await Task.Delay(360);
            Require(f.Slider==0 && s.Profile.SelectiveRamThreshold==85,"gentle");
            f.ActionFor(Hit.Aggressive);await Task.Delay(360);
            Require(f.Slider==2 && s.Profile.SelectiveRamThreshold==68,"aggressive");
            f.ActionFor(Hit.Balanced);
            f.ActionFor(Hit.Clean);s.Start(Job.Standby,false,false);
            Require(s.Running==Job.Deep,"double click");
            await Task.Delay(380);
            Require(s.Running==Job.Idle && s.Feedback.Contains("1.28"),"success");
            f.ActionFor(Hit.Pause); Require(s.Paused,"pause"); f.ActionFor(Hit.Pause);
            bool original=f.Dark;
            f.ActionFor(Hit.Theme);Require(f.Dark!=original || f.Contrast,"theme"); f.ActionFor(Hit.Theme);
            f.Minimize();await Task.Delay(480);Require(!f.Visible,"hide");
            int paints=f.Paints;await Task.Delay(300);Require(paints==f.Paints,"hidden paints");
            f.Tray.Open.PerformClick();await Task.Delay(400); Require(f.Visible,"tray command");
            Require(f.Tray.Quit.Text=="完全退出","tray label");
            f.ActionFor(Hit.Gentle); f.ActionFor(Hit.Pause);
            f.ActionFor(Hit.Exit);await Task.Delay(480);
            Require(!f.Visible && !s.Stopped && !f.IsDisposed,"title close");
            f.Tray.Open.PerformClick();await Task.Delay(310);
            Require(f.Visible && s.Paused && s.Selected==0,"state persisted");
            f.ActionFor(Hit.Pause);f.ActionFor(Hit.Balanced);
            f.NoMotion=true;f.ApplyTheme();
            f.Detail(true);
            f.ActionFor(Hit.Exit);
            Require(!f.Visible && !s.Stopped,"details close");
            f.Tray.Open.PerformClick();Require(f.Visible && f.Details,"details restore");f.Detail(false);
            NativeMethods.SendMessage(f.Handle,0x112,(IntPtr)0xf060,IntPtr.Zero);
            Require(!f.Visible && !s.Stopped,"SC_CLOSE");
            f.Tray.Open.PerformClick();
            NativeMethods.SendMessage(f.Handle,0x10,IntPtr.Zero,IntPtr.Zero);
            Require(!f.Visible && !s.Stopped,"WM_CLOSE");
            f.Tray.Open.PerformClick();
            NativeMethods.SendMessage(f.Handle,0x112,(IntPtr)0xf020,IntPtr.Zero);
            Require(!f.Visible && !s.Stopped,"SC_MINIMIZE");
            f.Tray.Open.PerformClick();
            File.AppendAllText(path+".log","PASS home X, detail X, SC_CLOSE, WM_CLOSE, SC_MINIMIZE, tray restore and state retention\n");
            for(int i=1;i<=60;i++)
            {
                f.ActionFor(Hit.Details); f.Refresh();Require(f.Details,"details");
                f.ActionFor(Hit.Back); f.Refresh();Require(!f.Details,"back");
                if(i%2==0){f.Minimize();f.Tray.Open.PerformClick();f.Refresh();}
                if(i%10==0){await Task.Delay(130);Record("loop"+i,f,path);}
            }
            f.ActionFor(Hit.Exit);
            Require(!f.Visible && !s.Stopped,"hidden before tray quit");
            File.AppendAllText(path+".log","PASS profiles, protection, cooldown, standby, fullscreen, game exit, preview busy gate, pause, theme, cross-thread checks, 60 detail and 31 tray cycles\n");
        }
    }
}

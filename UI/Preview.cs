using System;
using System.Windows.Forms;

namespace MemoryGuardApp
{
    internal static class Preview
    {
        public static int Run(string[] args)
        {
            if(args.Length > 2) return 2;
            using(var form = new MainForm(new MemoryGuardEngine(false), RunMode.Preview))
            {
                Setup(form, args.Length == 2 ? args[1] : "light");
                Application.Run(form);
                return 0;
            }
        }
        public static void Setup(MainForm form,string key)
        {
            var s=form.Session;
            form.Dark=key.Contains("dark"); form.Preferred=form.Dark;
            form.Details=key.Contains("details");
            s.Paused=key.Contains("pause");
            form.Session.Gaming=key.Contains("game");
            form.Session.GameFocused=form.Session.Gaming && !key.Contains("away");
            bool high=key.Contains("high");
            int n=high?92:58;
            int used=high?14791:9335;
            s.Data=new MemorySnapshot{LoadPercent=n,TotalPhysMB=16095,UsedPhysMB=used,AvailPhysMB=16095-used,
                StandbyMB=high?725:2180,MemCompressionMB=856,FreeZeroMB=high?410:4356,NonPagedPoolMB=492,CommitTotalMB=16755,CommitLimitMB=24576};
            s.History.Clear();
            DateTime end=DateTime.UtcNow;
            int[] demo={-5,-4,-5,-2,-2,1,0,-2,-2,2,3,0,0};
            for(int i=0;i<demo.Length;i++)s.History.Add(new Sample{Time=end.AddSeconds(-60+i*5),Percent=n+demo[i]});
            s.Running=key.Contains("busy")?Job.Deep:Job.Idle;
            s.LastAt=DateTime.Today.AddHours(14).AddMinutes(32);
            s.Last="可用内存增加 386 MB";s.Batches=4;s.Purges=2;s.DeepCount=1;s.Rebounds=2;
            s.BatchReview=(s.Gaming?"4":"6")+" 个 · 10 秒后可用 +286 MB";
            s.Result=new CleanResult{WsReclaimedMB=428,StandbyReleasedMB=210,ElapsedMs=643};
            if(key.Contains("manual"))s.RecoveryReview="90 秒 · 净可用 +1.21 GB · 已补清 12 个";
            if(key.Contains("manual"))
                s.ManualReview=GuardSession.DescribeManual(new CleanResult{UsedGlobalEmptyWS=true,FollowupCount=12,BeforeAvailMB=1000,AfterAvailMB=2240},2012,false);
            if(key.Contains("success") || key.Contains("failure"))
            {
                s.Failed=key.Contains("failure");
                s.Feedback=s.Failed?"需要管理员权限":"可用内存增加 1.28 GB";
                s.Last=s.Feedback;s.Until=DateTime.UtcNow.AddSeconds(3);
            }
            form.SnapNumbers();form.Phase=.32f;
            form.Rows.AddRange(new[]{
                new ProcessRow{Name="Aurora",MB=2314,Count=12},
                new ProcessRow{Name="Studio",MB=1584,Count=7,Tag="前台保护"},
                new ProcessRow{Name="Photos",MB=944,Count=2},
                new ProcessRow{Name="Explorer",MB=516,Count=1,Tag="名单保护"},
                new ProcessRow{Name="Notes",MB=327,Count=3},
                new ProcessRow{Name="Music",MB=284,Count=2},
                new ProcessRow{Name="Terminal",MB=237,Count=1},
                new ProcessRow{Name="Calendar",MB=190,Count=1},
                new ProcessRow{Name="Reader",MB=148,Count=2},
                new ProcessRow{Name="Clock",MB=92,Count=1}});
        }
    }
}

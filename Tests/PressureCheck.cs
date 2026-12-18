#if PRESSURECHECK
using System;
using System.IO;
using System.Threading;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;
namespace MemoryGuardApp
{
    static class PressureCheck
    {
        static void Require(bool ok,string what)
        {
            if(!ok)throw new Exception(what);
            Console.WriteLine("PASS "+what);
        }
        static void Main(string[] args)
        {
            if(args.Length>0 && args[0]=="child")
            {
                var bytes=new byte[17*1048576];
                for(int i=0;i<bytes.Length;i+=4096)bytes[i]=7;
                Console.WriteLine("ready");
                Console.ReadLine();
                for(int i=0;i<bytes.Length;i+=4096)if(bytes[i]!=7)Environment.Exit(2);
                var extra=new byte[22*1048576];
                for(int i=0;i<extra.Length;i+=4096)extra[i]=9;
                Console.WriteLine("intact");
                while(Console.ReadLine()=="refresh")
                {
                    for(int i=0;i<extra.Length;i+=4096)extra[i]++;
                    for(int i=0;i<bytes.Length;i+=4096)bytes[i]++;
                    Console.WriteLine("touched");
                }
                GC.KeepAlive(bytes);GC.KeepAlive(extra);
                return;
            }
            var engine=new MemoryGuardEngine(false);
            var profile=engine.Profiles[GuardProfileKey.Balanced];
            var rows=File.ReadAllLines(args[0]).Skip(1).Select(x=>x.Split(',')).ToArray();
            var q=new ZeroThrashScheduler();
            var origin=DateTime.Parse(rows[0][0]);
            var lastOld=origin;
            int old=0,now=0;
            q.RecordSelectiveOutcome(origin,new CleanResult{TrimmedCount=1});
            foreach(var row in rows)
            {
                var t=DateTime.Parse(row[0]);
                int load=int.Parse(row[1]);
                var snap=new MemorySnapshot{LoadPercent=load,AvailPhysMB=int.Parse(row[2]),StandbyMB=int.Parse(row[3])};
                snap.FreeZeroMB=Math.Max(0,snap.AvailPhysMB-snap.StandbyMB);
                if(load>=74 && (t-lastOld).TotalSeconds>=(load>=90?30:90)){old++;lastOld=t;}
                var decision=q.Evaluate(t,snap,profile,null,false,0);
                if(decision.Action==GuardActionType.SelectiveBackground)
                {now++;q.RecordSelectiveOutcome(t,new CleanResult{TrimmedCount=1});}
                if(decision.Action==GuardActionType.StandbyOnly)q.RecordStandbyOutcome(t,200);
            }
            Console.WriteLine("Fixed trace simulation, no full-batch bonus, old interval-only vs new scheduler: "+old+" vs "+now);
            var start=new ProcessStartInfo(Application.ExecutablePath,"child")
                {UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true};
            using(var p=Process.Start(start))
            {
                try
                {
                    Require(p.StandardOutput.ReadLine()=="ready","child initialized");
                    Thread.Sleep(200);
                    long born,cpu,ws;
                    Require(NativeMethods.ReadUsage(p.Id,out born,out cpu,out ws),"read process");
                    Console.WriteLine("Initial child working set MiB: "+ws/1048576);
                    int min=ZeroThrashScheduler.MinimumMB(profile,85,false);
                    Require(ws>=min*1048576L && ws<48*1048576L,"inside newly eligible bracket");
                    Require(engine.RunClean(48,false,true,1,null,p.Id).TrimmedCount==0,"old floor excludes child");
                    Require(engine.RunClean(min,false,true,1,null,p.Id).TrimmedCount==1,"new floor includes child");
                    Require(engine.RunClean(min,false,false,1,()=>true,p.Id).TrimmedCount==0,"cancellation");
                    Require(engine.RunClean(min,false,false,1,null,p.Id,101).TrimmedCount==0,"pressure relieved cancels");
                    Require(MemoryGuardEngine.ShouldFollowUp(68,68,false,false) &&
                        !MemoryGuardEngine.ShouldFollowUp(67,68,false,false) &&
                        !MemoryGuardEngine.ShouldFollowUp(95,68,false,true) &&
                        !MemoryGuardEngine.ShouldFollowUp(95,68,true,false),"manual follow-up gates");
                    Require(engine.TrimResidual(()=>true,p.Id,0).TrimmedCount==0,"manual follow-up cancellation");
                    Require(engine.TrimResidual(()=>false,p.Id,101).TrimmedCount==0,"manual follow-up pressure cleared");
                    // Reuse only the child. First empty its working set, then have it fault the pages back.
                    Require(NativeMethods.TrimProcessWorkingSet(p.Id),"first isolated trim");
                    Thread.Sleep(200);
                    long small;
                    Require(NativeMethods.ReadUsage(p.Id,out born,out cpu,out small),"post-trim resident sample");
                    p.StandardInput.WriteLine("touch");p.StandardInput.Flush();
                    Require(p.StandardOutput.ReadLine()=="intact","child touched all pages after first trim");
                    Thread.Sleep(350);
                    var samples=new System.Collections.Generic.Dictionary<int,ResidentSample>();
                    var trace=new CleanResult{BeforeAvailMB=1,AfterAvailMB=100000,Residents=samples};
                    var window=new RecoveryWindow(0,trace);
                    samples[p.Id]=new ResidentSample(born-1,small);
                    Require(engine.TrimRegrowth(window,0,1,()=>false,p.Id).TrimmedCount==0,"reused PID excluded");
                    samples[p.Id]=new ResidentSample(born,100000000);
                    Require(engine.TrimRegrowth(window,0,1,()=>false,p.Id).TrimmedCount==0,"no growth excluded");
                    samples[p.Id]=new ResidentSample(born,small);
                    Require(engine.TrimRegrowth(window,0,1,()=>true,p.Id).TrimmedCount==0,"stop recovery cancels");
                    Require(engine.TrimRegrowth(window,101,1,()=>false,p.Id).TrimmedCount==0,"low pressure cancels recovery");
                    var actual=engine.TrimRegrowth(window,0,1,()=>false,p.Id);
                    Require(actual.TrimmedCount==1 && actual.KernelStepsSucceeded==0 && !actual.UsedGlobalEmptyWS &&
                        actual.WsReclaimedMB>=8 && !p.HasExited,"isolated soft trim without global steps");
                    Console.WriteLine("Observed working set decrease MiB: "+actual.WsReclaimedMB);
                    Require(engine.TrimRegrowth(window,0,1,()=>false,p.Id).TrimmedCount==0,"no immediate repeat");
                    for(int n=0;n<=10;n++)
                    {
                        if(n>0)Thread.Sleep(1000);
                        p.StandardInput.WriteLine("refresh");p.StandardInput.Flush();
                        if(p.StandardOutput.ReadLine()!="touched")throw new Exception("child exited");
                        bool found=NativeMethods.ReadUsage(p.Id,out born,out cpu,out ws);
                        p.Refresh();
                        Console.WriteLine(n+"s read "+found+" MiB="+ws/1048576+" managed="+p.WorkingSet64/1048576);
                    }
                    int count=engine.CheckRebound();
                    Console.WriteLine("Rebound flags after 10s: "+count);
                    Require(count==1,"deliberate growth triggers extended cooldown");
                    Require(engine.RunClean(1,false,true,1,null,p.Id).CoolingSkipped==1,"PID cooldown in effect");
                    Require(engine.CheckRebound()==0,"same batch not reviewed twice");
                }
                finally{p.StandardInput.Close();p.WaitForExit(2500);}
            }
        }
    }
}
#endif

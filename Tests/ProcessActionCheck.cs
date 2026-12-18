#if ACTIONCHECK
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace MemoryGuardApp
{
    // Standalone test only. All targets come from children created here, never from a name search.
    static class ProcessActionCheck
    {
        static void Check(bool pass,string description)
        {
            if(!pass)throw new Exception(description);
            Console.WriteLine("PASS "+description);
        }
        static Process Spawn(string file)
        {
            return Process.Start(new ProcessStartInfo(file,"--sleeper"){UseShellExecute=false,CreateNoWindow=true});
        }
        [STAThread]
        static void Main(string[] args)
        {
            if(args.Length>0){System.Threading.Thread.Sleep(12000);return;}
            var guard=new MemoryGuardEngine(false);
            string exe=Application.ExecutablePath;
            string second=Path.Combine(Path.GetDirectoryName(exe),Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(second);
            string other=Path.Combine(second,Path.GetFileName(exe));
            File.Copy(exe,other);
            using(var a=Spawn(exe))
            using(var b=Spawn(exe))
            using(var c=Spawn(exe))
            using(var d=Spawn(other))
            using(var self=Process.GetCurrentProcess())
            {
                System.Threading.Thread.Sleep(180);
                var group=guard.GetTopProcesses(int.MaxValue).Single(x=>x.Name==a.ProcessName);
                Func<Process,ProcessEntry> get=p=>group.Members.Single(x=>x.Pid==p.Id).Identify();
                var one=get(a);var two=get(b);var three=get(c);var separate=get(d);
                Check(one.ImagePath==two.ImagePath && one.ImagePath!=separate.ImagePath && separate.Started>0,"same name, two genuine images");
                Check(ProcessAction.End(guard,new[]{get(self)})!=null,"self blocked");
                Check(ProcessAction.End(guard,new[]{new ProcessEntry(one.Name,a.Id,0,one.Captured,one.ImagePath,one.Started-1)})!=null,"reused PID blocked");
                Check(ProcessAction.End(guard,new[]{new ProcessEntry(one.Name,a.Id,0,one.Captured,separate.ImagePath,one.Started)})!=null,"wrong path blocked");
                Check(ProcessAction.End(guard,new[]{new ProcessEntry("wrong",a.Id,0,one.Captured,one.ImagePath,one.Started)})!=null,"wrong name blocked");
                Check(ProcessAction.Protected(guard,"lsass") && ProcessAction.Protected(guard,"explorer") &&
                    ProcessAction.Protected(guard,"EasyAntiCheat") && ProcessAction.Protected(guard,"cs2"),"protection exclusions");
                Check(ProcessAction.End(guard,new[]{one,separate})!=null && !a.HasExited && !d.HasExited,"mixed path request blocked before any action");
                var issue=ProcessAction.End(guard,new[]{one});
                Check(issue==null && a.WaitForExit(1000) && !b.HasExited && !c.HasExited && !d.HasExited,"single command ends selected child only "+issue);
                using(var late=Spawn(exe))
                {
                    issue=ProcessAction.End(guard,new[]{one,two,three});
                    Check(issue==null && b.WaitForExit(1000) && c.WaitForExit(1000),"group ends both remaining children with one already gone "+issue);
                    Check(!d.HasExited && !late.HasExited,"different directory and post-snapshot child stay alive");
                    var newest=guard.GetTopProcesses(int.MaxValue).Single(x=>x.Name==late.ProcessName).Members.Single(x=>x.Pid==late.Id).Identify();
                    Check(ProcessAction.End(guard,new[]{newest})==null && late.WaitForExit(1000),"cleanup late test child");
                }
                Check(ProcessAction.End(guard,new[]{separate})==null && d.WaitForExit(1000),"cleanup alternate test child");
            }
            File.Delete(other);Directory.Delete(second);
        }
    }
}
#endif

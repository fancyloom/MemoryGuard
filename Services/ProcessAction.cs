using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace MemoryGuardApp
{
    // Only called by an explicit menu click in Live mode. No name-based process discovery here.
    internal static class ProcessAction
    {
        [DllImport("kernel32.dll")] static extern bool IsProcessCritical(IntPtr process,out bool critical);
        [DllImport("kernel32.dll")] static extern bool ProcessIdToSessionId(int pid,out int session);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr process,uint ms);
        [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr process,uint exitCode);
        const uint Synchronize=0x100000, Terminate=1, StillRunning=258;

        public static bool Protected(MemoryGuardEngine guard,string name)
        {
            return guard.IsExcludedName(name) || guard.IsGameName(name) ||
                new[]{"explorer","svchost","ShellExperienceHost","StartMenuExperienceHost","SearchHost",
                    "RuntimeBroker","ApplicationFrameHost","taskhostw","内存守护"}.Contains(name,StringComparer.OrdinalIgnoreCase);
        }
        static string Check(IntPtr process,ProcessEntry entry)
        {
            long start;string path;
            bool critical;int session;
            if(!ProcessEntry.ReadIdentity(process,out start,out path) || start>entry.Captured ||
                start!=entry.Started || !String.Equals(entry.ImagePath,path,StringComparison.Ordinal) ||
                !String.Equals(Path.GetFileNameWithoutExtension(path),entry.Name,StringComparison.OrdinalIgnoreCase))
                return "进程身份已变化，请刷新后重新选择。";
            using(var me=Process.GetCurrentProcess())
            {
                if(me.Id==entry.Pid || !ProcessIdToSessionId(entry.Pid,out session) || session==0 || session!=me.SessionId)
                    return "不能结束守护自身或其他会话中的进程。";
            }
            if(!IsProcessCritical(process,out critical) || critical)return "不能结束关键进程或无法核实的进程。";
            if(path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.System)+@"\",StringComparison.OrdinalIgnoreCase))
                return "不支持结束 Windows 系统组件。";
            IntPtr token;
            if(!NativeMethods.OpenProcessToken(process,NativeMethods.TOKEN_QUERY,out token))return "无法确认进程所属账户。";
            try
            {
                using(var owner=new WindowsIdentity(token))
                using(var current=WindowsIdentity.GetCurrent())
                    if(owner.User==null || !owner.User.Equals(current.User))return "只能结束当前账户的应用进程。";
            }
            finally{NativeMethods.CloseHandle(token);}
            return null;
        }
        // Validate and act on the very same handle. Related processes may exit on their own.
        static string Request(MemoryGuardEngine guard,ProcessEntry entry,List<IntPtr> pending)
        {
            if(entry.Pid<=4 || Protected(guard,entry.Name))return "该进程受保护。";
            IntPtr target=NativeMethods.OpenProcess(Synchronize|Terminate|NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION,false,entry.Pid);
            if(target==IntPtr.Zero)
                return Marshal.GetLastWin32Error()==87 ? null : "Windows 拒绝了结束请求。";
            try
            {
                uint state=WaitForSingleObject(target,0);
                if(state==0)return null;
                if(state!=StillRunning)return "无法核实进程状态。";
                string problem=Check(target,entry);
                if(problem!=null)return problem;
                if(!TerminateProcess(target,1))
                    return WaitForSingleObject(target,0)==0 ? null : "系统未允许结束该进程。";
                pending.Add(target);
                target=IntPtr.Zero;
                return null;
            }
            finally{if(target!=IntPtr.Zero)NativeMethods.CloseHandle(target);}
        }
        public static string End(MemoryGuardEngine guard,ProcessEntry[] targets)
        {
            if(targets.Length==0 || String.IsNullOrEmpty(targets[0].ImagePath) ||
                targets.Any(m=>m.ImagePath!=targets[0].ImagePath || m.Started<=0 || m.Captured!=targets[0].Captured))
                return "无法确认这些进程属于同一程序，请刷新排行。";
            var pending=new List<IntPtr>(targets.Length);
            int failed=0;
            string first=null;
            try
            {
                foreach(var entry in targets)
                {
                    string issue;
                    try{issue=Request(guard,entry,pending);}
                    catch(Exception){issue="无法核实进程身份。";}
                    if(issue!=null){failed++;first=first??issue;}
                }
                // One deadline for the group, so a hung process cannot delay every other request.
                var timer=Stopwatch.StartNew();
                foreach(IntPtr process in pending)
                    if(WaitForSingleObject(process,(uint)Math.Max(0,2500-timer.ElapsedMilliseconds))!=0)
                    {
                        failed++;first=first??"已发出请求，尚未确认退出。";
                    }
                return failed==0 || targets.Length==1 ? first : failed+" 个进程未确认关闭。"+first;
            }
            finally{foreach(IntPtr process in pending)NativeMethods.CloseHandle(process);}
        }
    }
}

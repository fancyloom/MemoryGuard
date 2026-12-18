using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MemoryGuardApp
{
    internal sealed class MemoryGuardEngine
    {
        private readonly int _currentPid;
        private readonly int _currentSessionId;
        private readonly Regex[] _gameRegexes;
        private readonly Regex[] _excludedRegexes;
        private readonly Regex[] _tier1Regexes;

        public readonly bool IsElevated;
        public readonly bool HasProfilePrivilege;
        public readonly bool HasQuotaPrivilege;
        public readonly bool HasDebugPrivilege;
        public bool KernelReady { get { return IsElevated && (HasProfilePrivilege || HasQuotaPrivilege); } }

        public readonly Dictionary<GuardProfileKey, GuardProfile> Profiles;

        private static readonly string[] GamePatterns = new string[]
        {
            "VALORANT*", "YuanShen", "GenshinImpact", "StarRail",
            "cs2", "League of Legends", "r5apex*", "TslGame*", "DeltaForce*", "NarakaBladepoint*",
            "Overwatch*", "b1-Win64-Shipping", "Cyberpunk2077", "GTA5", "eldenring"
        };

        private static readonly string[] ExcludedPatterns = new string[]
        {
            "VALORANT*", "RiotClient*", "vgtray*", "vgc*", "vgk*", "UnrealCEFSubProcess*", "CrashReportClient*",
            "WeGame*", "tgp*", "rail*", "SGuard*", "ACE*", "AntiCheat*", "TPHelper*", "TenioDL*",
            "EasyAntiCheat*", "BEService*", "BEDaisy*", "BattlEye*",
            "cs2", "League of Legends*", "r5apex*", "TslGame*", "DeltaForce*", "NarakaBladepoint*",
            "GenshinImpact*", "StarRail*", "YuanShen*", "Overwatch*", "b1-Win64-Shipping", "Cyberpunk2077", "GTA5", "eldenring", "obs64", "obs32",
            "clash*", "mihomo*", "tailscaled*", "v2ray*", "sing-box*", "uu_*", "leigod*", "qiyou*",
            "System", "Idle", "Registry", "MemCompression", "Memory Compression", "smss", "csrss", "wininit", "services", "lsass",
            "winlogon", "fontdrvhost", "dwm", "audiodg", "ctfmon", "ChsIME", "MsMpEng", "NisSrv",
            "SecurityHealthService", "SecurityHealthSystray", "SgrmBroker", "Taskmgr", "conhost", "sihost", "LockApp",
            "NVDisplay*", "RadeonSoftware*", "AMDRSServ*", "RtkAudUService*", "Nahimic*", "Dolby*"
        };

        private static readonly string[] Tier1HogPatterns = new string[]
        {
            "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "360chrome*", "360se*", "qqbrowser*", "quark*", "browser", "msedgewebview2",
            "wallpaper32", "wallpaper64", "ui32",
            "Overwolf*", "Outplayed*", "Blitz*", "Tracker*",
            "bilibili*", "cloudmusic*", "QQMusic*", "kugou*", "kwmusic*", "Spotify*",
            "BaiduNetdisk*", "AliyunDrive*", "QuarkCloudDrive*", "OneDrive", "Thunder*",
            "wps*", "et", "wpp", "WINWORD", "EXCEL", "POWERPNT", "Acrobat*", "Foxit*",
            "steamwebhelper", "EpicWebHelper", "GameBar*",
            "Code", "devenv", "idea64", "pycharm64", "DingTalk*", "Feishu*", "Lark*", "Notion*", "ChatGPT*",
            "QQ", "WeChat", "Weixin", "Discord", "KOOK*", "Antigravity*"
        };

        public MemoryGuardEngine(bool allowPrivileges = true)
        {
            using (Process me = Process.GetCurrentProcess())
            {
                _currentPid = me.Id;
                _currentSessionId = me.SessionId;
            }

            IsElevated = NativeMethods.IsProcessElevated();
            if (allowPrivileges && IsElevated)
            {
                HasProfilePrivilege = NativeMethods.EnablePrivilege("SeProfileSingleProcessPrivilege");
                HasQuotaPrivilege = NativeMethods.EnablePrivilege("SeIncreaseQuotaPrivilege");
                HasDebugPrivilege = NativeMethods.EnablePrivilege("SeDebugPrivilege");
            }

            _gameRegexes = CompileWildcards(GamePatterns);
            _excludedRegexes = CompileWildcards(ExcludedPatterns);
            _tier1Regexes = CompileWildcards(Tier1HogPatterns);

            Profiles = new Dictionary<GuardProfileKey, GuardProfile>();
            Profiles[GuardProfileKey.Balanced] = new GuardProfile
            {
                Key = GuardProfileKey.Balanced,
                ShortLabel = "均衡回收",
                Desc = "占用≥74% 分批回收 · ≥80% 动态加快",
                StandbyTriggerMB = 1024,
                FreeFloorMB = 1024,
                StandbyCooldownSec = 30,
                SelectiveRamThreshold = 74,
                SelectiveCooldownSec = 90,
                SelectiveMinProcessMB = 48
            };
            Profiles[GuardProfileKey.Aggressive] = new GuardProfile
            {
                Key = GuardProfileKey.Aggressive,
                ShortLabel = "积极回收",
                Desc = "占用≥68% 分批回收 · ≥80% 动态加快",
                StandbyTriggerMB = 768,
                FreeFloorMB = 1536,
                StandbyCooldownSec = 25,
                SelectiveRamThreshold = 68,
                SelectiveCooldownSec = 45,
                SelectiveMinProcessMB = 40
            };
            Profiles[GuardProfileKey.Gentle] = new GuardProfile
            {
                Key = GuardProfileKey.Gentle,
                ShortLabel = "轻量守护",
                Desc = "占用≥85% 每7分钟回收一批 · 每批最多4个进程",
                StandbyTriggerMB = 1536,
                FreeFloorMB = 512,
                StandbyCooldownSec = 45,
                SelectiveRamThreshold = 85,
                SelectiveCooldownSec = 420,
                SelectiveMinProcessMB = 100
            };
        }

        private static Regex[] CompileWildcards(string[] patterns)
        {
            Regex[] list = new Regex[patterns.Length];
            for (int i = 0; i < patterns.Length; i++)
            {
                string escaped = "^" + Regex.Escape(patterns[i]).Replace("\\*", ".*").Replace("\\?", ".") + "$";
                list[i] = new Regex(escaped, RegexOptions.IgnoreCase);
            }
            return list;
        }

        public bool IsExcludedName(string name)
        {
            if (string.IsNullOrEmpty(name)) return true;
            for (int i = 0; i < _excludedRegexes.Length; i++)
                if (_excludedRegexes[i].IsMatch(name)) return true;
            return false;
        }

        public bool IsTier1HogName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            for (int i = 0; i < _tier1Regexes.Length; i++)
                if (_tier1Regexes[i].IsMatch(name)) return true;
            return false;
        }

        public bool IsGameName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            for (int i = 0; i < _gameRegexes.Length; i++)
                if (_gameRegexes[i].IsMatch(name)) return true;
            return false;
        }

        public int GetMemoryCompressionMB()
        {
            Process[] procs = Process.GetProcessesByName("Memory Compression");
            int total = 0;
            try
            {
                for (int i = 0; i < procs.Length; i++)
                    try { total += (int)Math.Round(procs[i].WorkingSet64 / 1048576.0); } catch { }
            }
            finally { for (int i = 0; i < procs.Length; i++) procs[i].Dispose(); }
            return total;
        }

        // Coalesce only secondary counters during UI bursts. Load, available memory
        // and the standby lists are always queried. Cleaning bypasses this cache.
        readonly object perfLock=new object();
        long lastPerf;
        NativeMethods.PERFORMANCE_INFORMATION cachedPerf;
        NativeMethods.PERFORMANCE_INFORMATION ReadPerf(bool fresh)
        {
            lock(perfLock)
            {
                if(fresh || lastPerf==0 || Stopwatch.GetTimestamp()-lastPerf>=Stopwatch.Frequency/2)
                {
                    cachedPerf=NativeMethods.GetPerfInfo();
                    lastPerf=cachedPerf.PageSize==UIntPtr.Zero?0:Stopwatch.GetTimestamp();
                }
                return cachedPerf;
            }
        }
        public MemorySnapshot GetSnapshot(bool includeMemComp, int cachedMemCompMB, bool freshPerf=false)
        {
            NativeMethods.MEMORYSTATUSEX m = NativeMethods.GetMemoryStatus();
            NativeMethods.PERFORMANCE_INFORMATION pi = ReadPerf(freshPerf || includeMemComp);
            double pageBytes = pi.PageSize.ToUInt64();
            if (pageBytes <= 0) pageBytes = 4096.0;

            int freeZeroMB, standbyMB, modifiedMB;
            if (!NativeMethods.QueryMemoryLists(out freeZeroMB, out standbyMB, out modifiedMB))
            {
                freeZeroMB = 0;
                standbyMB = 0;
                modifiedMB = 0;
            }

            int totalPhysMB = (int)Math.Round(m.ullTotalPhys / 1048576.0);
            int availPhysMB = (int)Math.Round(m.ullAvailPhys / 1048576.0);
            int usedPhysMB = Math.Max(0, totalPhysMB - availPhysMB);

            return new MemorySnapshot
            {
                LoadPercent = (int)m.dwMemoryLoad,
                TotalPhysMB = totalPhysMB,
                UsedPhysMB = usedPhysMB,
                AvailPhysMB = availPhysMB,
                FreeZeroMB = freeZeroMB,
                StandbyMB = standbyMB,
                ModifiedMB = modifiedMB,
                SystemCacheMB = (int)Math.Round((pi.SystemCache.ToUInt64() * pageBytes) / 1048576.0),
                MemCompressionMB = includeMemComp ? GetMemoryCompressionMB() : cachedMemCompMB,
                CommitTotalMB = (int)Math.Round((pi.CommitTotal.ToUInt64() * pageBytes) / 1048576.0),
                CommitLimitMB = (int)Math.Round((pi.CommitLimit.ToUInt64() * pageBytes) / 1048576.0),
                NonPagedPoolMB = (int)Math.Round((pi.KernelNonpaged.ToUInt64() * pageBytes) / 1048576.0)
            };
        }

        public string GetRunningGameName()
        {
            return GameMonitor.FindGame(this);
        }

        // Standby list and file cache purge.
        public CleanResult RunFastStandbyPurge(bool isFullscreen)
        {
            Stopwatch sw = Stopwatch.StartNew();
            MemorySnapshot before = GetSnapshot(false, 0, true);
            int steps = 0;
            if (KernelReady)
            {
                if (HasQuotaPrivilege && NativeMethods.FlushSystemFileCache()) steps++;
                if (HasProfilePrivilege)
                {
                    // Full standby purge when Free < 512 MB or not fullscreen; gentle low-priority when fullscreen with cushion
                    int cmd = (before.FreeZeroMB < 512 || !isFullscreen)
                        ? NativeMethods.MemoryPurgeStandbyList
                        : NativeMethods.MemoryPurgeLowPriorityStandbyList;
                    if (NativeMethods.InvokeMemoryListCommand(cmd)) steps++;
                }
            }
            Thread.Sleep(80);
            MemorySnapshot after = GetSnapshot(false, 0, true);
            sw.Stop();

            return new CleanResult
            {
                ActionType = GuardActionType.StandbyOnly,
                UsedGlobalEmptyWS = false,
                BeforePercent = before.LoadPercent,
                AfterPercent = after.LoadPercent,
                BeforeAvailMB = before.AvailPhysMB,
                AfterAvailMB = after.AvailPhysMB,
                BeforeFreeMB = before.FreeZeroMB,
                AfterFreeMB = after.FreeZeroMB,
                BeforeStandbyMB = before.StandbyMB,
                AfterStandbyMB = after.StandbyMB,
                AvailFreedMB = Math.Max(0, after.AvailPhysMB - before.AvailPhysMB),
                StandbyReleasedMB = Math.Max(0, before.StandbyMB - after.StandbyMB),
                TrimmedCount = 0,
                KernelStepsSucceeded = steps,
                UsedKernelMode = KernelReady,
                ElapsedMs = (int)sw.ElapsedMilliseconds
            };
        }

        private sealed class Candidate
        {
            public int Pid;
            public long Start, Before, After, Growth;
            public long Cpu;
            public string Name;
            public DateTime Until;
            public bool Priority;
        }

        private readonly Dictionary<int,Candidate> recent = new Dictionary<int,Candidate>();

        internal static bool Rebounded(long before, long after, long current)
        {
            long gain = before - after;
            return gain < 8L * 1048576 || current >= after + gain * 0.7;
        }

        public int CheckRebound()
        {
            int count = 0;
            lock (recent)
            {
                foreach (Candidate c in recent.Values)
                {
                    if (c.After < 0) continue;
                    try
                    {
                        long start,cpu,current;
                        if(NativeMethods.ReadUsage(c.Pid,out start,out cpu,out current) && start==c.Start &&
                            Rebounded(c.Before,c.After,current))
                        {
                            c.Until = DateTime.UtcNow.AddSeconds(ZeroThrashScheduler.ReboundQuietWindowSec);
                            count++;
                        }
                    }
                    catch { }
                    c.After = -1;
                }
            }
            return count;
        }

        private static string ForegroundName(int pid)
        {
            using (Process p = Process.GetProcessById(pid))
                return p.ProcessName;
        }

        private void TrimBatch(List<Candidate> candidates, Dictionary<int,long> trimmed, int limit,
            Func<bool> cancelled, int stopBelow, int fg, long minBytes, CleanResult stats)
        {
            if(candidates.Count==0)return;
            Thread.Sleep(300);
            string foreground;
            if(fg==0 || fg!=NativeMethods.GetForegroundProcessId()){stats.ForegroundChanged=true;return;}
            try{foreground=ForegroundName(fg);}catch{stats.ForegroundChanged=true;return;}
            foreach(Candidate c in candidates.OrderByDescending(x=>x.Growth).ThenByDescending(x=>x.Before*(x.Priority?1.25:1)))
            {
                if(trimmed.Count>=limit){stats.BatchFull=true;break;}
                if(cancelled!=null && cancelled())break;
                if(c.Pid==fg || string.Equals(c.Name,foreground,StringComparison.OrdinalIgnoreCase))continue;
                if(stopBelow>0 && NativeMethods.GetMemoryStatus().dwMemoryLoad<stopBelow)break;
                IntPtr target=NativeMethods.OpenProcess(NativeMethods.PROCESS_SET_QUOTA|NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION,false,c.Pid);
                if(target==IntPtr.Zero){stats.AccessSkipped++;continue;}
                try
                {
                    long start,cpu,actual;
                    if(!NativeMethods.ReadUsage(target,out start,out cpu,out actual) || start!=c.Start || actual<minBytes)continue;
                    if(c.Growth>0 && actual<c.Before-c.Growth+8L*1048576)continue;
                    if(cpu-c.Cpu>=30*TimeSpan.TicksPerMillisecond){stats.ActiveSkipped++;continue;}
                    if(fg!=NativeMethods.GetForegroundProcessId()){stats.ForegroundChanged=true;break;}
                    if(cancelled!=null && cancelled())break;
                    if(!NativeMethods.SetProcessWorkingSetSizeEx(target,new IntPtr(-1),new IntPtr(-1),0))
                    {stats.AccessSkipped++;continue;}
                    trimmed[c.Pid]=c.Before=actual;
                    c.Until=DateTime.UtcNow.AddMinutes(3);
                    c.After=-1;
                    lock(recent)recent[c.Pid]=c;
                }
                finally{NativeMethods.CloseHandle(target);}
                Thread.Sleep(35);
            }
        }

        // Only a direct user action may request the residual working-set pass.
        internal static bool ShouldFollowUp(int load,int floor,bool stopped,bool gaming)
        {
            return load>=floor && !gaming && !stopped;
        }
        public CleanResult RunManualClean(Func<bool> stopped)
        {
            var result=RunClean(2,true,false);
            result.FirstPassAvailMB=result.AfterAvailMB;
            result.FirstPassLoad=result.AfterPercent;
            int floor=Profiles[GuardProfileKey.Aggressive].SelectiveRamThreshold;
            if(!ShouldFollowUp(result.AfterPercent,floor,stopped(),false))return result;
            var elapsed=Stopwatch.StartNew();
            try
            {
                // Give pages a chance to settle. No extra global, kernel or cache purge.
                Thread.Sleep(400);
                bool gaming;
                if(!GameMonitor.TryRead(this,out gaming) ||
                    !ShouldFollowUp((int)NativeMethods.GetMemoryStatus().dwMemoryLoad,floor,stopped(),gaming))return result;
                var extra=TrimResidual(stopped,0,floor);
                result.FollowupCount=extra.TrimmedCount;
                result.AfterPercent=extra.AfterPercent;
                result.AfterAvailMB=extra.AfterAvailMB;
                result.AfterFreeMB=extra.AfterFreeMB;
                result.AfterStandbyMB=extra.AfterStandbyMB;
                // The same pages may have been touched twice. Never add working-set deltas.
                result.AvailFreedMB=Math.Max(0,result.AfterAvailMB-result.BeforeAvailMB);
                result.StandbyReleasedMB=Math.Max(0,result.BeforeStandbyMB-result.AfterStandbyMB);
            }
            catch(Exception e){Trace.WriteLine(e);}
            finally{result.ElapsedMs+=(int)elapsed.ElapsedMilliseconds;}
            return result;
        }

        internal CleanResult TrimResidual(Func<bool> stopped,int testPid,int floor)
        {
            return RunClean(12,false,false,12,stopped,testPid,floor,null,true);
        }

        internal CleanResult TrimRegrowth(RecoveryWindow window,int floor,int limit,Func<bool> stopped,int testPid=0)
        {
            return RunClean(12,false,false,limit,stopped,testPid,floor,null,true,window);
        }

        public CleanResult RunClean(int minWorkingSetMB, bool useGlobalEmptyWS, bool dryRun, int limit = 8, Func<bool> cancelled = null, int testPid = 0, int stopBelow = 0, Func<bool> allowKernel = null, bool residual = false, RecoveryWindow recovery = null)
        {
            Stopwatch sw = Stopwatch.StartNew();
            MemorySnapshot before = GetSnapshot(false, 0, true);
            int fgPid = NativeMethods.GetForegroundProcessId();
            long minBytes = (long)minWorkingSetMB * 1048576L;
            bool includeServices = useGlobalEmptyWS && IsElevated && HasDebugPrivilege;
            var stats=new CleanResult();
            var residents=useGlobalEmptyWS && !dryRun ? new Dictionary<int,ResidentSample>() : null;
            long captured=DateTime.UtcNow.ToFileTimeUtc();
            List<Candidate> candidates = new List<Candidate>();
            if (!useGlobalEmptyWS)
                lock (recent)
                    foreach (int key in recent.Where(x => x.Value.Until <= DateTime.UtcNow).Select(x => x.Key).ToArray())
                        recent.Remove(key);

            int trimmedCount = 0;
            Dictionary<int, long> trimmedBefore = new Dictionary<int, long>();

            Process[] all = Process.GetProcesses();
            bool interrupted=false;
            for (int i = 0; i < all.Length; i++)
            {
                Process p = all[i];
                try
                {
                    if(useGlobalEmptyWS && cancelled!=null && (interrupted || cancelled()))
                    {
                        interrupted=true;
                        continue;
                    }
                    int pid = p.Id;
                    if (pid <= 4 || pid == _currentPid) continue;
                    if (!includeServices && p.SessionId != _currentSessionId) continue;

                    string name = p.ProcessName;
                    if (pid == fgPid || IsExcludedName(name)) continue;

                    long ws = p.WorkingSet64;
                    if (ws < minBytes) continue;
                    if (!useGlobalEmptyWS)
                    {
                        if (testPid != 0 && pid != testPid) continue;
                        if (IsGameName(name) || name == "explorer" || name == "svchost" || name == "ShellExperienceHost" || name == "StartMenuExperienceHost") continue;
                        long start,cpu,actual;
                        if(!NativeMethods.ReadUsage(pid,out start,out cpu,out actual)){stats.AccessSkipped++;continue;}
                        if(start>captured || actual<minBytes)continue;
                        Candidate old;
                        lock(recent)
                            if(recent.TryGetValue(pid,out old) && old.Start==start){stats.CoolingSkipped++;continue;}
                        long growth=0;
                        if(recovery!=null)
                        {
                            ResidentSample original;
                            if(!recovery.Baseline.TryGetValue(pid,out original))continue;
                            growth=original.Growth(start,actual);
                            if(growth<8L*1048576)continue;
                        }
                        candidates.Add(new Candidate { Pid=pid, Name=name, Start=start, Before=actual, Cpu=cpu, Growth=growth, Priority=IsTier1HogName(name) });
                        continue;
                    }
                    if (dryRun) { trimmedCount++; }
                    else if (NativeMethods.TrimProcessWorkingSet(pid))
                    {
                        trimmedCount++;
                        trimmedBefore[pid] = ws;
                    }
                }
                catch { }
                finally { p.Dispose(); }
            }

            if (!useGlobalEmptyWS)
            {
                if (!dryRun)
                {
                    if(residual && testPid==0)
                    {
                        bool gaming;
                        if(!GameMonitor.TryRead(this,out gaming) || gaming)candidates.Clear();
                    }
                    if(recovery!=null)
                    {
                        var stop=cancelled;
                        cancelled=()=> (stop!=null && stop()) ||
                            (long)(NativeMethods.GetMemoryStatus().ullAvailPhys/1048576)>recovery.MaxAvailable;
                    }
                    TrimBatch(candidates, trimmedBefore, limit, cancelled, stopBelow, fgPid, minBytes, stats);
                }
                trimmedCount = dryRun ? candidates.Count : trimmedBefore.Count;
            }
            bool usedGlobal = false;

            int kernelSteps = 0;
            if (useGlobalEmptyWS && !dryRun && KernelReady && !interrupted && (cancelled==null || !cancelled()) && (allowKernel==null || allowKernel()))
            {
                double commitPct = (before.CommitLimitMB > 0) ? (before.CommitTotalMB * 100.0 / before.CommitLimitMB) : 0.0;
                bool pagefileCongested = (commitPct >= 90.0);

                // Step 2: Full deep clean only. Incremental batches never perform global operations.
                if (useGlobalEmptyWS && HasProfilePrivilege && (cancelled==null || !cancelled()))
                {
                    if (NativeMethods.InvokeMemoryListCommand(NativeMethods.MemoryEmptyWorkingSets))
                    {
                        usedGlobal = true;
                        kernelSteps++;
                    }
                }

                // Later expensive steps can still be skipped if the tray job was cancelled.
                if(cancelled==null || !cancelled())
                {
                    // Step 3: Flush System File Cache
                    if (HasQuotaPrivilege && NativeMethods.FlushSystemFileCache()) kernelSteps++;

                    // Step 4: Flush Registry Hive Cache
                    if ((cancelled==null || !cancelled()) && NativeMethods.FlushRegistryCache()) kernelSteps++;

                    // Step 5: Flush Modified Page List (only when pagefile isn't saturated)
                    if (useGlobalEmptyWS && HasProfilePrivilege && !pagefileCongested && (cancelled==null || !cancelled()))
                    {
                        if (NativeMethods.InvokeMemoryListCommand(NativeMethods.MemoryFlushModifiedList)) kernelSteps++;
                    }

                    // Step 6: Physical Page Combining (deep clean only, when not congested)
                    if (useGlobalEmptyWS && HasProfilePrivilege && !pagefileCongested && before.LoadPercent < 94 && (cancelled==null || !cancelled()))
                    {
                        int comb;
                        if (NativeMethods.CombinePhysicalMemory(out comb)) kernelSteps++;
                    }

                    // Step 7: Standby Purge (+ follow-up sweep on deep clean)
                    if (HasProfilePrivilege && (cancelled==null || !cancelled()))
                    {
                        if (NativeMethods.InvokeMemoryListCommand(NativeMethods.MemoryPurgeStandbyList)) kernelSteps++;
                        if (useGlobalEmptyWS && !pagefileCongested)
                        {
                            Thread.Sleep(180);
                            if(cancelled==null || !cancelled())
                            {
                                NativeMethods.FlushSystemFileCache();
                                if(cancelled==null || !cancelled())NativeMethods.InvokeMemoryListCommand(NativeMethods.MemoryPurgeStandbyList);
                            }
                        }
                    }

                }
                Thread.Sleep(200);
            }
            else if (!dryRun && trimmedBefore.Count > 0)
            {
                Thread.Sleep(200);
            }

            long wsReclaimedBytes = 0;
            if (!dryRun && trimmedBefore.Count > 0)
            {
                foreach (KeyValuePair<int, long> kv in trimmedBefore)
                {
                    try
                    {
                        long start,cpu,current;
                        if(!NativeMethods.ReadUsage(kv.Key,out start,out cpu,out current))continue;
                        if(residents!=null && start<=captured)residents[kv.Key]=new ResidentSample(start,current);
                        if(!useGlobalEmptyWS)
                        {
                            lock(recent)
                            {
                                Candidate c;
                                if(!recent.TryGetValue(kv.Key,out c) || c.Start!=start)continue;
                                c.After=current;
                            }
                        }
                        wsReclaimedBytes+=Math.Max(0,kv.Value-current);
                    }
                    catch { }
                }
            }

            MemorySnapshot after = GetSnapshot(false, 0, true);
            sw.Stop();

            return new CleanResult
            {
                ActionType = useGlobalEmptyWS ? GuardActionType.DeepClean : GuardActionType.SelectiveBackground,
                UsedGlobalEmptyWS = usedGlobal,
                Residents = residents,
                BeforePercent = before.LoadPercent,
                AfterPercent = after.LoadPercent,
                BeforeAvailMB = before.AvailPhysMB,
                AfterAvailMB = after.AvailPhysMB,
                BeforeFreeMB = before.FreeZeroMB,
                AfterFreeMB = after.FreeZeroMB,
                BeforeStandbyMB = before.StandbyMB,
                AfterStandbyMB = after.StandbyMB,
                AvailFreedMB = Math.Max(0, after.AvailPhysMB - before.AvailPhysMB),
                StandbyReleasedMB = Math.Max(0, before.StandbyMB - after.StandbyMB),
                WsReclaimedMB = (int)Math.Round(wsReclaimedBytes / 1048576.0),
                TrimmedCount = trimmedCount,
                ForegroundChanged=stats.ForegroundChanged, BatchFull=stats.BatchFull,
                ActiveSkipped=stats.ActiveSkipped, CoolingSkipped=stats.CoolingSkipped, AccessSkipped=stats.AccessSkipped,
                KernelStepsSucceeded = kernelSteps,
                UsedKernelMode = useGlobalEmptyWS && KernelReady,
                ElapsedMs = (int)sw.ElapsedMilliseconds
            };
        }

        public List<ProcessGroupItem> GetTopProcesses(int topN)
        {
            long captured=DateTime.UtcNow.ToFileTimeUtc();
            int foreground = NativeMethods.GetForegroundProcessId();
            Dictionary<string, ProcessGroupItem> map = new Dictionary<string, ProcessGroupItem>(StringComparer.OrdinalIgnoreCase);
            Process[] all = Process.GetProcesses();
            for (int i = 0; i < all.Length; i++)
            {
                Process p = all[i];
                try
                {
                    if (p.Id <= 4) continue;
                    string name = p.ProcessName;
                    int mb = (int)Math.Round(p.WorkingSet64 / 1048576.0);
                    ProcessGroupItem item;
                    if (!map.TryGetValue(name, out item))
                    {
                        string tag = "BG";
                        if (p.Id == _currentPid || IsExcludedName(name)) tag = "PROTECTED";
                        else if (IsTier1HogName(name)) tag = "HOG";
                        item = new ProcessGroupItem { Name = name, TotalMB = 0, Count = 0, TierTag = tag };
                        map[name] = item;
                    }
                    if (item.Count == 0) item.RepresentativePid = p.Id;
                    item.Members.Add(new ProcessEntry(name,p.Id,mb,captured));
                    if (p.Id == foreground) item.Foreground = true;
                    item.TotalMB += mb;
                    item.Count++;
                }
                catch { }
                finally { p.Dispose(); }
            }
            return map.Values.OrderByDescending(x => x.TotalMB).Take(topN).ToList();
        }
    }

}

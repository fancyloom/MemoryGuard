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
    internal static partial class Program
    {
        private static bool VerifyZeroThrashScheduler(MemoryGuardEngine engine)
        {
            GuardProfile bal = engine.Profiles[GuardProfileKey.Balanced];
            DateTime t0 = new DateTime(2026, 12, 16, 1, 30, 0);

            // 1. ISLC Standby trigger (Standby=2500MB, Free=200MB -> StandbyOnly; when Free=2500MB -> None)
            ZeroThrashScheduler s1 = new ZeroThrashScheduler();
            ZeroThrashDecision d1a = s1.Evaluate(t0, new MemorySnapshot { LoadPercent = 70, FreeZeroMB = 200, StandbyMB = 2500 }, bal, null, false, 50);
            ZeroThrashDecision d1b = s1.Evaluate(t0, new MemorySnapshot { LoadPercent = 70, FreeZeroMB = 2500, StandbyMB = 2500 }, bal, null, false, 50);
            bool islcOk = (d1a.Action == GuardActionType.StandbyOnly) && (d1b.Action == GuardActionType.None);

            ZeroThrashScheduler s2 = new ZeroThrashScheduler();
            s2.RecordSelectiveOutcome(t0,new CleanResult{TrimmedCount=1});
            MemorySnapshot high = new MemorySnapshot { LoadPercent=92, FreeZeroMB=1500 };
            bool reboundOk = MemoryGuardEngine.Rebounded(200000000,20000000,160000000)
                && !MemoryGuardEngine.Rebounded(200000000,20000000,40000000)
                && s2.Evaluate(t0.AddSeconds(19),high,bal,null,false,0).Action == GuardActionType.None
                && s2.Evaluate(t0.AddSeconds(20),high,bal,null,false,0).Action == GuardActionType.SelectiveBackground;

            // 3. Fullscreen input-gap deferral on selective background trim
            ZeroThrashScheduler s3 = new ZeroThrashScheduler();
            ZeroThrashDecision d3a = s3.Evaluate(t0, new MemorySnapshot { LoadPercent = 82, FreeZeroMB = 1800, StandbyMB = 500 }, bal, "VALORANT-Win64-Shipping", true, 100);
            ZeroThrashDecision d3b = s3.Evaluate(t0.AddSeconds(5), new MemorySnapshot { LoadPercent = 82, FreeZeroMB = 1800, StandbyMB = 500 }, bal, "VALORANT-Win64-Shipping", true, 1500);
            bool deferOk = (d3a.Action == GuardActionType.None && d3a.IsDeferredForGap) && (d3b.Action == GuardActionType.SelectiveBackground);

            foreach (GuardProfile profile in engine.Profiles.Values)
            {
                var scheduler = new ZeroThrashScheduler();
                int threshold = profile.Key == GuardProfileKey.Balanced ? 74 : profile.Key == GuardProfileKey.Aggressive ? 68 : 85;
                int delay = threshold == 74 ? 90 : threshold == 68 ? 45 : 420;
                var sample = new MemorySnapshot { LoadPercent = threshold - 1 };
                if (scheduler.Evaluate(t0,sample,profile,null,false,0).Action != GuardActionType.None) return false;
                sample.LoadPercent++;
                scheduler.RecordSelectiveOutcome(t0,new CleanResult{TrimmedCount=1});
                if (scheduler.Evaluate(t0.AddSeconds(delay-1),sample,profile,null,false,0).Action != GuardActionType.None ||
                    scheduler.Evaluate(t0.AddSeconds(delay),sample,profile,null,false,0).Action != GuardActionType.SelectiveBackground) return false;
                int urgent = threshold == 74 ? 20 : threshold == 68 ? 15 : 420;
                if (scheduler.Evaluate(t0.AddSeconds(urgent-1),high,profile,null,false,0).Action != GuardActionType.None ||
                    scheduler.Evaluate(t0.AddSeconds(urgent),high,profile,null,false,0).Action != GuardActionType.SelectiveBackground) return false;
            }
            var schedule=new ZeroThrashScheduler();
            var agg=engine.Profiles[GuardProfileKey.Aggressive];
            var gentle=engine.Profiles[GuardProfileKey.Gentle];
            if(schedule.Interval(bal,79,false)!=90 || schedule.Interval(bal,80,false)!=35 ||
                schedule.Interval(bal,85,false)!=25 || schedule.Interval(bal,90,false)!=20 ||
                schedule.Interval(agg,80,false)!=25 || schedule.Interval(agg,85,false)!=20 ||
                schedule.Interval(agg,90,false)!=15 || schedule.Interval(gentle,95,false)!=420 ||
                schedule.Interval(bal,87,true)!=30 || schedule.Interval(agg,95,true)!=15)return false;
            if(ZeroThrashScheduler.MinimumMB(bal,79,false)!=48 || ZeroThrashScheduler.MinimumMB(bal,80,false)!=24 ||
                ZeroThrashScheduler.MinimumMB(agg,86,false)!=20 || ZeroThrashScheduler.MinimumMB(bal,90,false)!=16 ||
                ZeroThrashScheduler.MinimumMB(bal,90,true)!=32 || ZeroThrashScheduler.MinimumMB(gentle,95,false)!=100)return false;
            schedule.RecordSelectiveOutcome(t0,new CleanResult{BatchFull=true,TrimmedCount=8,AvailFreedMB=100});
            if(schedule.Interval(bal,85,false)!=15)return false;
            schedule.ReviewGain(5);
            if(schedule.Interval(bal,85,false)!=25)return false;
            schedule.RecordSelectiveOutcome(t0,new CleanResult{ForegroundChanged=true});
            if(schedule.Interval(bal,85,false)!=5)return false;
            schedule.RecordSelectiveOutcome(t0,new CleanResult());
            if(schedule.Interval(bal,85,false)!=15)return false;
            schedule.RecordSelectiveOutcome(t0,new CleanResult());
            if(schedule.Interval(bal,85,false)!=45)return false;
            schedule.ResetAllCooldowns();
            var both=new MemorySnapshot{LoadPercent=85,StandbyMB=1600,FreeZeroMB=100};
            if(schedule.Evaluate(t0,both,bal,null,false,0).Action!=GuardActionType.SelectiveBackground)return false;
            schedule.RecordSelectiveOutcome(t0,new CleanResult{TrimmedCount=1});
            if(schedule.Evaluate(t0.AddSeconds(5),both,bal,null,false,0).Action!=GuardActionType.StandbyOnly)return false;
            return islcOk && reboundOk && deferOk && VerifyTrayDeep(engine);
        }

        // The worker holds its pages until the parent has sampled the trimmed working set.
        private static int RunWorker()
        {
            var data = new byte[32 * 1048576];
            for (int i = 0; i < data.Length; i += 4096) data[i] = 73;
            Console.WriteLine("ready");
            if (Console.ReadLine() != "verify") return 2;
            for (int i = 0; i < data.Length; i += 4096)
                if (data[i] != 73) return 1;
            Console.WriteLine("intact");
            return 0;
        }

        private static bool ReadWorker(Process worker, string expected)
        {
            var line = worker.StandardOutput.ReadLineAsync();
            return line.Wait(10000) && line.Result == expected;
        }

        private static int RunSelfTest(MemoryGuardEngine engine, string outFile)
        {
            // 20 consecutive snapshots, same path as the guard. Secondary counters may be shared.
            Stopwatch tickSw = Stopwatch.StartNew();
            MemorySnapshot snap = null;
            for (int i = 0; i < 20; i++) snap = engine.GetSnapshot(false, 0);
            tickSw.Stop();
            int twentyTicksMs = (int)tickSw.ElapsedMilliseconds;
            bool lowCpuTickOk = (twentyTicksMs < 100);

            snap = engine.GetSnapshot(true, 0);
            bool ntQueryListOk = (snap.FreeZeroMB >= 0 && snap.StandbyMB >= 0 && (snap.FreeZeroMB + snap.StandbyMB) > 0);
            bool schedulerOk = VerifyZeroThrashScheduler(engine);

            bool iconSetOk;
            using (BadgeIconSet set = new BadgeIconSet())
                iconSetOk = set.Get("Green") != null && set.Get("Amber") != null && set.Get("Red") != null && set.Get("Paused") != null;

            bool mutexConflictOk;
            bool m1New, m2New;
            string mName = "Local\\MemoryGuard_SelfTest_" + Process.GetCurrentProcess().Id;
            using (Mutex m1 = new Mutex(true, mName, out m1New))
            using (Mutex m2 = new Mutex(true, mName, out m2New))
            {
                mutexConflictOk = m1New && !m2New;
                if (m1New) try { m1.ReleaseMutex(); } catch { }
            }

            bool whitelistOk =
                engine.IsExcludedName("VALORANT-Win64-Shipping") &&
                engine.IsExcludedName("vgc") &&
                engine.IsExcludedName("SGuard64") &&
                engine.IsExcludedName("WeGame") &&
                engine.IsExcludedName("YuanShen") &&
                engine.IsExcludedName("Memory Compression") &&
                engine.IsExcludedName("clash-verge") &&
                engine.IsExcludedName("tailscaled") &&
                !engine.IsExcludedName("chrome");

            var psi = new ProcessStartInfo(Application.ExecutablePath, "--test-worker")
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true
            };
            int wsBeforeMB = 0, wsAfterMB = 0;
            bool trimOk = false, stayedAlive = false, dataIntact = false;
            using (Process dummy = Process.Start(psi))
            {
                try
                {
                    if (!ReadWorker(dummy, "ready")) return 1;
                    dummy.Refresh();
                    wsBeforeMB = (int)Math.Round(dummy.WorkingSet64 / 1048576.0);
                    CleanResult actual = engine.RunClean(10,false,false,1,null,dummy.Id);
                    trimOk = actual.TrimmedCount == 1 && actual.KernelStepsSucceeded == 0 &&
                        engine.RunClean(10,false,true,1,null,dummy.Id).TrimmedCount == 0;
                    if (!trimOk)
                        Console.Error.WriteLine("Child trim: count={0}, foregroundChanged={1}, active={2}, access={3}",
                            actual.TrimmedCount, actual.ForegroundChanged, actual.ActiveSkipped, actual.AccessSkipped);
                    dummy.Refresh();
                    wsAfterMB = (int)Math.Round(dummy.WorkingSet64 / 1048576.0);
                    stayedAlive = !dummy.HasExited;
                    dummy.StandardInput.WriteLine("verify");
                    dataIntact = ReadWorker(dummy, "intact") && dummy.WaitForExit(3000) && dummy.ExitCode == 0;
                }
                finally
                {
                    dummy.StandardInput.Close();
                    if (!dummy.WaitForExit(2000)) dummy.Kill();
                }
            }

            int selfWsMB;
            using (Process me = Process.GetCurrentProcess()) { selfWsMB = (int)Math.Round(me.WorkingSet64 / 1048576.0); }

            string json = string.Format(
                "{{\r\n  \"AppName\": \"内存守护\",\r\n  \"Version\": \"6.0.8.1\",\r\n  \"TotalPhysMB\": {0},\r\n  \"LoadPercent\": {1},\r\n  \"FreeZeroMB\": {2},\r\n  \"StandbyMB\": {3},\r\n  \"MemCompressionMB\": {4},\r\n  \"TwentyBgTicksMs\": {5},\r\n  \"LowCpuTickOk\": {6},\r\n  \"NtQueryListOk\": {7},\r\n  \"ZeroThrashSchedulerOk\": {8},\r\n  \"IconSetOk\": {9},\r\n  \"MutexConflictOk\": {10},\r\n  \"WhitelistOk\": {11},\r\n  \"DummyTrimOk\": {12},\r\n  \"DummyWsBeforeMB\": {13},\r\n  \"DummyWsAfterMB\": {14},\r\n  \"DummyStayedAlive\": {15},\r\n  \"DummyDataIntact\": {16},\r\n  \"SelfWsMB\": {17}\r\n}}",
                snap.TotalPhysMB, snap.LoadPercent, snap.FreeZeroMB, snap.StandbyMB, snap.MemCompressionMB,
                twentyTicksMs, lowCpuTickOk ? "true" : "false", ntQueryListOk ? "true" : "false",
                schedulerOk ? "true" : "false", iconSetOk ? "true" : "false", mutexConflictOk ? "true" : "false",
                whitelistOk ? "true" : "false", trimOk ? "true" : "false", wsBeforeMB, wsAfterMB,
                stayedAlive ? "true" : "false", dataIntact ? "true" : "false", selfWsMB
            );

            if (!string.IsNullOrEmpty(outFile)) File.WriteAllText(outFile, json, new UTF8Encoding(false));
            else Console.WriteLine(json);

            return (lowCpuTickOk && ntQueryListOk && schedulerOk && iconSetOk && mutexConflictOk && whitelistOk && trimOk && wsAfterMB < wsBeforeMB && stayedAlive && dataIntact) ? 0 : 1;
        }
    }
}

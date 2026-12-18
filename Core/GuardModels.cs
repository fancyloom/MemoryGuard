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
    internal enum GuardProfileKey
    {
        Balanced,
        Aggressive,
        Gentle
    }

    internal enum GuardActionType
    {
        None,
        StandbyOnly,        // Standby list and file cache purge.
        SelectiveBackground,
        DeepClean
    }

    internal sealed class GuardProfile
    {
        public GuardProfileKey Key;
        public string ShortLabel;
        public string Desc;
        // Standby guard thresholds
        public int StandbyTriggerMB;
        public int FreeFloorMB;
        public int StandbyCooldownSec;
        // Selective background trim thresholds (strictly long cooldown + 10s rebound check!)
        public int SelectiveRamThreshold;
        public int SelectiveCooldownSec;
        public int SelectiveMinProcessMB;
    }

    internal sealed class MemorySnapshot
    {
        public int LoadPercent;
        public int TotalPhysMB;
        public int UsedPhysMB;
        public int AvailPhysMB;
        public int FreeZeroMB;
        public int StandbyMB;
        public int ModifiedMB;
        public int SystemCacheMB;
        public int MemCompressionMB;
        public int CommitTotalMB;
        public int CommitLimitMB;
        public int NonPagedPoolMB;
    }

    internal sealed class ProcessGroupItem
    {
        public string Name;
        public int TotalMB;
        public int RepresentativePid;
        public readonly List<ProcessEntry> Members=new List<ProcessEntry>();
        public bool Foreground;
        public int Count;
        public string TierTag; // "PROTECTED", "HOG", "BG"
    }

    internal sealed class CleanResult
    {
        public GuardActionType ActionType;
        public bool UsedGlobalEmptyWS;
        public int BeforePercent;
        public int AfterPercent;
        public int BeforeAvailMB;
        public int AfterAvailMB;
        public int BeforeFreeMB;
        public int AfterFreeMB;
        public int BeforeStandbyMB;
        public int AfterStandbyMB;
        public int AvailFreedMB;
        public int StandbyReleasedMB;
        public int WsReclaimedMB;
        public int TrimmedCount;
        public Dictionary<int,ResidentSample> Residents;
        public int FollowupCount,FirstPassAvailMB,FirstPassLoad;
        public bool ForegroundChanged, BatchFull;
        public int ActiveSkipped, CoolingSkipped, AccessSkipped;
        public int KernelStepsSucceeded;
        public bool UsedKernelMode;
        public int ElapsedMs;
    }

    internal sealed class ZeroThrashDecision
    {
        public GuardActionType Action;
        public bool IsDeferredForGap;
        public string Reason;
    }
}

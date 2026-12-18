using System;
using System.Collections.Generic;

namespace MemoryGuardApp
{
    // Samples are collected at the end of the deep job, not before trimming.
    internal struct ResidentSample
    {
        public long Start,Bytes;
        public ResidentSample(long start,long bytes){Start=start;Bytes=bytes;}
        public long Growth(long start,long bytes)
        {
            return start==Start ? Math.Max(0,bytes-Bytes) : 0;
        }
    }

    internal sealed class RecoveryWindow
    {
        public const int Duration=90000;
        public readonly int Before,After,Trigger;
        public readonly long Started;
        public readonly Dictionary<int,ResidentSample> Baseline;
        public int Attempts {get;private set;}
        public int Trimmed {get;private set;}
        public int FirstAttemptSeconds {get;private set;}
        public void RecordTrimmed(int count){Trimmed+=count;}
        long next;
        public RecoveryWindow(long now,CleanResult clean)
        {
            Started=now;Before=clean.BeforeAvailMB;After=clean.AfterAvailMB;
            Trigger=Math.Max(256,(After-Before+3)/4);
            Baseline=clean.Residents;
            clean.Residents=null;
            next=now+15000;
        }
        public bool Due(long now,int available, int load, GuardProfile profile,bool gaming,bool pending)
        {
            return now>=next && now-Started<Duration && !pending && !gaming &&
                profile.Key!=GuardProfileKey.Gentle && Attempts<(profile.Key==GuardProfileKey.Aggressive?3:2)
                && After-Before>=256 && available>0 && After-available>=Trigger &&
                load>=profile.SelectiveRamThreshold && Baseline!=null && Baseline.Count>0;
        }
        public void Attempt(long now)
        {
            if(Attempts==0)FirstAttemptSeconds=(int)((now-Started)/1000);
            Attempts++;
            next=now+15000;
        }
        public int MaxAvailable {get{return After-Trigger;}}
    }
}

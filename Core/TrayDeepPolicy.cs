using System;

namespace MemoryGuardApp
{
    // UI thread only. All time values are monotonic and measured in ms.
    internal sealed class TrayDeepPolicy
    {
        public const int Threshold=85, GameThreshold=90, SustainSeconds=60, CooldownSeconds=900;
        const int FocusIdleMs=5000, AwayIdleMs=15000, GainHoldMs=30000;
        long since=-1,lastSample=-1,nextAllowed,stableSince,holdUntil;
        int foreground;
        bool attemptedBatch,gameWindow,focused;
        CleanResult awaiting;
        public string Status {get; private set;}
        public static int IdleMs(bool focus){return focus?FocusIdleMs:AwayIdleMs;}
        public static bool SameScene(GameState a,GameState b)
        {
            return a.ForegroundPid!=0 && a.ForegroundPid==b.ForegroundPid &&
                a.Gaming==b.Gaming && a.Focused==b.Focused;
        }
        public static bool AllowedNow(GameState scene,int load,int idleMs)
        {
            return scene.ForegroundPid!=0 && (scene.Gaming ?
                load>=GameThreshold && idleMs>=IdleMs(scene.Focused) : load>=Threshold);
        }
        public void ResetWindow()
        {
            since=lastSample=-1;
            attemptedBatch=false;
            awaiting=null;
            holdUntil=0;
            foreground=0;
            Status=null;
        }
        public void RecordDeep(long now)
        {
            ResetWindow();
            nextAllowed=now+CooldownSeconds*1000L;
        }
        public void RecordReading(int load)
        {
            if(load<(gameWindow?GameThreshold:Threshold))ResetWindow();
        }
        public void RecordBatch(CleanResult batch)
        {
            if(since<0 || (batch.ForegroundChanged && batch.TrimmedCount==0))return;
            attemptedBatch=true;
            // No eligible targets means this round cannot provide any relief.
            awaiting=gameWindow && batch.TrimmedCount>0 ? batch : null;
        }
        public void Review(long now,CleanResult batch,int load,int gainMB)
        {
            if(batch==null || batch!=awaiting)return;
            RecordReading(load);
            if(since<0)return;
            awaiting=null;
            if(gainMB>=ZeroThrashScheduler.UsefulGainMB)holdUntil=now+GainHoldMs;
        }
        public int Remaining(long now)
        {
            return (int)Math.Max(0,(nextAllowed-now+999)/1000);
        }
        public bool Observe(long now,int load,bool hidden,bool enabled,bool paused,GameState scene,int idleMs)
        {
            if(!hidden || !enabled || paused || load<(scene.Gaming?GameThreshold:Threshold))
            {
                ResetWindow();
                return false;
            }
            if(gameWindow!=scene.Gaming || lastSample<0 || now<lastSample || now-lastSample>12000)
            {
                ResetWindow();
                gameWindow=scene.Gaming;
                since=now;
            }
            lastSample=now;
            if(foreground!=scene.ForegroundPid || focused!=scene.Focused)
            {
                foreground=scene.ForegroundPid;
                focused=scene.Focused;
                stableSince=now;
            }
            if(foreground==0)Status="等待前台稳定";
            else if(awaiting!=null)Status="等待分批复查";
            else if(now<holdUntil)Status="分批有效，暂缓深清";
            else if(!attemptedBatch)Status="等待分批";
            else if(now-since<SustainSeconds*1000)Status="高压 "+((now-since)/1000)+"/60 秒";
            else if(gameWindow && (now-stableSince<IdleMs(focused) || !AllowedNow(scene,load,idleMs)))
                Status="等待空闲 "+(IdleMs(focused)/1000)+" 秒";
            else {Status="等待深清";return now>=nextAllowed;}
            return false;
        }
    }
}

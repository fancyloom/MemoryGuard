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

    internal enum RunMode { Live, Preview, Measure, Test, Render }
    internal enum Job { Idle, Deep, Standby, Batch }
    internal sealed class Sample
    {
        public DateTime Time;
        public int Percent;
        public bool Clean;
    }

    // State changes run on the UI context. Only the engine calls run on worker threads.
    internal sealed class GuardSession : IDisposable
    {
        public readonly MemoryGuardEngine Engine;
        public readonly RunMode Mode;
        public bool Demo {get {return Mode!=RunMode.Live && Mode!=RunMode.Measure;}}
        public readonly ZeroThrashScheduler Scheduler=new ZeroThrashScheduler();
        public readonly List<Sample> History=new List<Sample>();
        public readonly GuardProfile[] Profiles;
        public int Selected=1, Batches, Purges, DeepCount, Rebounds;
        public GuardProfile Profile { get { return Profiles[Selected]; } }
        public MemorySnapshot Data=new MemorySnapshot();
        public Job Running;
        public volatile bool Paused,Stopped;
        public bool Deferred,Failed,Gaming;
        public bool GameFocused;
        public int GameIdleSeconds {get{return TrayDeepPolicy.IdleMs(GameFocused)/1000;}}
        public string DeepStatus {get{return trayDeep.Status;}}
        GameState scene;
        readonly Stopwatch elapsed=Stopwatch.StartNew();
        readonly TrayDeepPolicy trayDeep=new TrayDeepPolicy();
        volatile bool foregroundView=true;
        volatile bool autoDeep=true;
        volatile int deepGeneration;
        public bool ForegroundView
        {
            get{return foregroundView;}
            set
            {
                if(foregroundView==value)return;
                foregroundView=value;
                ResetPressure();
            }
        }
        public bool AutoDeep {get{return autoDeep;}}
        public int AutoDeepCount;
        public string LastAutoDeep="";
        public int DeepRemaining {get{return trayDeep.Remaining(elapsed.ElapsedMilliseconds);}}
        void ResetPressure(){deepGeneration++;trayDeep.ResetWindow();}
        public void ToggleAutoDeep()
        {
            autoDeep=!autoDeep;ResetPressure();Changed();
        }
        public string Last="", Feedback="", Game;
        public DateTime LastAt, Until;
        public int Samples;
        public CleanResult Result;
        public string BatchReview="";
        public string ManualReview="";
        internal static string DescribeManual(CleanResult r,int? available,bool replaced)
        {
            var first=r.UsedGlobalEmptyWS?"全局":"全局未执行";
            string extra=r.FollowupCount>0?" · 补清 "+r.FollowupCount:"";
            string review=replaced?"复查前又有清理":available.HasValue?
                "10 秒 "+SignedSize(available.Value-r.BeforeAvailMB):"等待复查";
            return first+extra+" · "+SignedSize(r.AfterAvailMB-r.BeforeAvailMB)+" · "+review;
        }
        async void ReviewManual(CleanResult result,int id)
        {
            ManualReview=DescribeManual(result,null,false);
            await Task.Delay(10000);
            if(Stopped || lastManual!=result)return;
            var m=NativeMethods.GetMemoryStatus();
            int available=(int)Math.Round(m.ullAvailPhys/1048576.0);
            ManualReview=m.ullTotalPhys==0?"复查读数不可用":DescribeManual(result,available,manualSequence!=id);
            if(result.FollowupCount>0 && manualSequence==id)
            {
                try{Rebounds+=await Task.Run(()=>Engine.CheckRebound());}
                catch(Exception e){Trace.WriteLine(e);}
                if(Stopped || lastManual!=result)return;
            }
            Changed();
        }
        volatile RecoveryWindow recovery;
        public string RecoveryReview="";
        void StopRecovery()
        {
            if(recovery!=null)RecoveryReview="已停止跟踪本轮回升";
            recovery=null;
        }
        void ShowRecovery(RecoveryWindow current,long now,int available)
        {
            int seconds=(int)Math.Min(90,(now-current.Started)/1000);
            RecoveryReview=seconds+" 秒 · 净可用 "+SignedSize(available-current.Before)+
                " · 已补清 "+current.Trimmed+" 个";
        }
        async void TrackRecovery(RecoveryWindow current)
        {
            recovery=current;
            ShowRecovery(current,current.Started,current.After);
            await Task.Delay(RecoveryWindow.Duration);
            if(Stopped || recovery!=current)return;
            var m=NativeMethods.GetMemoryStatus();
            int available=(int)Math.Round(m.ullAvailPhys/1048576.0);
            long now=elapsed.ElapsedMilliseconds;
            if(m.ullTotalPhys>0 && now-current.Started<RecoveryWindow.Duration+5000)
                ShowRecovery(current,now,available);
            else RecoveryReview="90 秒复查未完成";
            recovery=null;
            Changed();
        }
        CleanResult lastManual;
        int manualSequence;
        CleanResult pendingBatch;
        static string NoTargets(CleanResult r)
        {
            if(r.ForegroundChanged)return "前台切换，稍后重试";
            if(r.CoolingSkipped>0)return "其余进程冷却中";
            if(r.ActiveSkipped>0)return "跳过活跃进程";
            if(r.AccessSkipped>0)return "进程访问受限";
            return "暂无合适的后台进程";
        }
        static string SignedSize(int delta)
        {
            return (delta>0?"+":delta<0?"−":"")+Size(Math.Abs(delta));
        }
        public event Action Changed=delegate{};
        public event Action<MemorySnapshot> Reading=delegate{};
        int jobId;
        // UI-only samples never enter scheduling, history or the reported result.
        async void FollowJob(int id)
        {
            while(!Stopped && id==jobId && Running!=Job.Idle)
            {
                await Task.Delay(165);
                if(Stopped || id!=jobId || Running==Job.Idle)return;
                if(!ForegroundView)continue;
                try
                {
                    int cached=Data.MemCompressionMB;
                    var reading=await Task.Run(()=>Engine.GetSnapshot(false,cached));
                    if(!Stopped && id==jobId && ForegroundView && Running!=Job.Idle && reading.TotalPhysMB>0)
                        Reading(reading);
                }
                catch(Exception ex){Trace.WriteLine(ex);return;}
            }
        }
        public event Action<string> Balloon=delegate{};
        volatile bool silenceJob;
        internal static bool CanNotify(bool silenced,bool known,bool gaming,bool fullscreen)
        {
            return !silenced && known && !gaming && !fullscreen;
        }
        async void NotifyIfQuiet(string message,int id)
        {
            if(silenceJob || Gaming || Stopped)return;
            try
            {
                var state=await Task.Run(()=>GameMonitor.Read(Engine));
                int shell;
                // QUNS_ACCEPTS_NOTIFICATIONS. Drop unavailable or stale reports, never queue them.
                bool known=state.ForegroundPid!=0 && state.ForegroundPid==NativeMethods.GetForegroundProcessId();
                if(!Stopped && id==jobId &&
                   CanNotify(silenceJob,known,Gaming || state.Gaming,NativeMethods.IsFullscreenBusy()) &&
                   NativeMethods.SHQueryUserNotificationState(out shell)==0 && shell==5)
                    Balloon(message);
            }
            catch(Exception ex){Trace.WriteLine(ex);}
        }
        readonly Timer guard=new Timer{ Interval=ZeroThrashScheduler.SampleIntervalSec*1000 };
        readonly Timer startup=new Timer{ Interval=350 };
        readonly Timer rebound=new Timer{ Interval=ZeroThrashScheduler.ReboundCheckDelaySec*1000 };
        bool scanning;
        int sequence;
        public GuardSession(MemoryGuardEngine engine,RunMode mode)
        {
            Engine=engine;
            Mode=mode;
            Profiles=new[]{engine.Profiles[GuardProfileKey.Gentle],engine.Profiles[GuardProfileKey.Balanced],engine.Profiles[GuardProfileKey.Aggressive]};
            startup.Tick+=delegate{
                startup.Stop();
                if(Mode==RunMode.Live && !skipInitialClean && !Paused) Start(Job.Deep,false,false,Origin.Startup);
                guard.Start();
            };
            guard.Tick+=delegate{ Poll(true); };
            rebound.Tick+=async delegate{
                rebound.Stop();
                var pending=pendingBatch;
                try
                {
                    int hot=await Task.Run(()=>Engine.CheckRebound());
                    Rebounds+=hot;
                    if(!Stopped && pending!=null && pending==pendingBatch)
                    {
                        var memory=NativeMethods.GetMemoryStatus();
                        int available=(int)Math.Round(memory.ullAvailPhys/1048576.0);
                        int gain=available-pending.BeforeAvailMB;
                        Scheduler.ReviewGain(gain);
                        trayDeep.Review(elapsed.ElapsedMilliseconds,pending,(int)memory.dwMemoryLoad,gain);
                        BatchReview=pending.TrimmedCount+" 个 · 10 秒后可用 "+SignedSize(available-pending.BeforeAvailMB);
                        pendingBatch=null;
                    }
                }
                catch(Exception ex)
                {
                    Trace.WriteLine(ex);
                    if(pendingBatch!=null && pendingBatch==pending)
                    {
                        pendingBatch=null;BatchReview="复查未完成";Scheduler.ReviewGain(0);ResetPressure();
                    }
                }
                if(!Stopped) Changed();
            };
            if(!Demo) { Data=Engine.GetSnapshot(false,0); Add(false); }
        }
        bool skipInitialClean;
        internal void ResumeAggressive()
        {
            skipInitialClean=true;
            long completed;
            if(long.TryParse(Environment.GetEnvironmentVariable("MEMORYGUARD_LAST_DEEP_UTC"),out completed))
            {
                long now=DateTime.UtcNow.Ticks;
                if(completed>0 && completed<=now && now-completed<TimeSpan.TicksPerSecond*TrayDeepPolicy.CooldownSeconds)
                    trayDeep.RecordDeep(elapsed.ElapsedMilliseconds-(now-completed)/TimeSpan.TicksPerMillisecond);
            }
            Select(2);
        }
        public void Begin()
        {
            if(Demo) return;
            Poll(false); startup.Start();
        }
        public void Resume()
        {
            if(Demo || Stopped)return;
            Scheduler.ResetAllCooldowns();
            StopRecovery();ResetPressure();History.Clear();
            guard.Start(); Poll(false);
        }
        public void Select(int i)
        {
            if(Selected==i)return;
            StopRecovery();Selected=i; Deferred=false; ResetPressure();
            if(pendingBatch!=null){pendingBatch=null;BatchReview="已切换策略";}
            Scheduler.ResetAllCooldowns(); Changed();
        }
        public void Pause(){ StopRecovery();Paused=!Paused; Deferred=false; ResetPressure(); Changed(); }
        void Add(bool after)
        {
            DateTime now=DateTime.UtcNow;
            History.RemoveAll(x=>x.Time<now.AddSeconds(-60));
            History.Add(new Sample{Time=now,Percent=Data.LoadPercent,Clean=after});
        }
        async void Poll(bool evaluate)
        {
            if(Stopped || scanning || Demo)return;
            scanning=true;
            int token=sequence;
            try
            {
                bool full=!evaluate || ++Samples%6==0;
                int cache=Data.MemCompressionMB;
                int generation=deepGeneration;
                var read=await Task.Run(()=>new {
                    Data=Engine.GetSnapshot(full,cache),Scene=GameMonitor.Read(Engine)
                });
                if(Stopped || token!=sequence)return;
                scene=read.Scene;
                Game=scene.Name;
                Gaming=scene.Gaming;
                if(Gaming && Running!=Job.Idle)silenceJob=true;
                GameFocused=scene.Focused;
                Data=read.Data;
                if(evaluate) Add(false);
                Deferred=false;
                if(evaluate && Mode==RunMode.Live && generation==deepGeneration)
                {
                    var window=recovery;
                    long tick=elapsed.ElapsedMilliseconds;
                    if(window!=null && tick-window.Started<RecoveryWindow.Duration && Data.TotalPhysMB>0)
                        ShowRecovery(window,tick,Data.AvailPhysMB);
                    int idle=NativeMethods.GetIdleMilliseconds();
                    bool deep=trayDeep.Observe(elapsed.ElapsedMilliseconds,Data.LoadPercent,
                        !ForegroundView,autoDeep,Paused,scene,idle);
                    if(!Paused && Running==Job.Idle)
                    {
                        if(deep && (!Gaming || pendingBatch==null)) Start(Job.Deep,false,Gaming,Origin.Tray);
                        else
                        {
                            var d=Scheduler.Evaluate(DateTime.Now,Data,Profile,Game,scene.Fullscreen,idle);
                            Deferred=d.IsDeferredForGap;
                            if(window!=null && scene.ForegroundPid!=0 &&
                                window.Due(tick,Data.AvailPhysMB,Data.LoadPercent,Profile,Gaming,pendingBatch!=null))
                            {
                                window.Attempt(tick);
                                Start(Job.Batch,false,false,Origin.Recovery);
                            }
                            // Standby already counts as available. Keep it for cheap refaults during recovery.
                            else if(d.Action==GuardActionType.StandbyOnly && pendingBatch==null && window==null) Start(Job.Standby,false,false,Origin.Guard);
                            else if(d.Action==GuardActionType.SelectiveBackground && pendingBatch==null) Start(Job.Batch,false,Gaming,Origin.Guard);
                        }
                    }
                }
                Changed();
            }
            catch(Exception ex){ResetPressure();Trace.WriteLine(ex);}
            finally{scanning=false;}
        }
        public static int Limit(GuardProfile p,bool fullscreen)
        {
            return fullscreen || p.Key==GuardProfileKey.Gentle ? 4 : p.Key==GuardProfileKey.Aggressive ? 12 : 8;
        }
        public static string Size(int mb)
        {
            return mb>=1024 ? (mb/1024.0).ToString("0.##")+" GB" : mb+" MB";
        }
        internal enum Origin { Manual, Startup, Guard, Tray, Recovery }
        public async void Start(Job job,bool notify,bool fs,Origin origin=Origin.Manual)
        {
            if(Stopped || Running!=Job.Idle || Mode==RunMode.Measure || job==Job.Idle)return;
            var window=origin==Origin.Recovery?recovery:null;
            if(origin==Origin.Recovery && (window==null || Gaming || job!=Job.Batch || pendingBatch!=null))return;
            bool trayJob=origin==Origin.Tray;
            bool automatic=origin!=Origin.Manual;
            if(automatic && Paused)return;
            if(origin==Origin.Startup && Gaming)return;
            if(trayJob && (ForegroundView || !autoDeep || Mode!=RunMode.Live))return;
            if(job==Job.Deep && notify)Scheduler.ResetAllCooldowns();
            int generation=deepGeneration;
            GameState expected=scene;
            bool issuedDeep=false,interrupted=false,relieved=false;
            silenceJob=Gaming;
            Running=job; Failed=false; Feedback=""; Deferred=false;
            int min=ZeroThrashScheduler.MinimumMB(Profile,Data.LoadPercent,fs);
            if(job!=Job.Batch && pendingBatch!=null)
            {
                trayDeep.ResetWindow();
                BatchReview=pendingBatch.TrimmedCount+" 个 · 复查前有其他清理";
                pendingBatch=null;
            }
            int stop=Math.Min(Profile.SelectiveRamThreshold,Data.LoadPercent)-3;
            int limit=Limit(Profile,fs);
            int floor=Profile.SelectiveRamThreshold;
            if(job==Job.Deep)StopRecovery();
            Changed();
            try
            {
                if(Demo)
                {
                    await Task.Delay(Mode==RunMode.Test?120:1450);
                    if(Stopped)return;
                    if(Mode==RunMode.Preview && job==Job.Deep && Data.UsedPhysMB>1400)
                    {
                        Data.UsedPhysMB-=1311;Data.AvailPhysMB+=1311;
                        Data.LoadPercent=(int)Math.Round(Data.UsedPhysMB*100.0/Data.TotalPhysMB);
                        Add(true);
                    }
                    Feedback=job==Job.Deep?"可用内存增加 1.28 GB":"备用缓存减少 512 MB";
                    Last=Feedback; LastAt=DateTime.Now;
                    return;
                }
                if(Mode!=RunMode.Live)return;
                manualSequence++;
                FollowJob(++jobId);
                var result=await Task.Run(delegate{
                    if(automatic && (Paused || Stopped))return null;
                    if(notify)
                    {
                        bool gameAtStart;
                        if(!GameMonitor.TryRead(Engine,out gameAtStart) || gameAtStart)silenceJob=true;
                    }
                    if(job==Job.Deep)
                    {
                        if(!automatic){issuedDeep=true;return Engine.RunManualClean(()=>Stopped);}
                        var actual=GameMonitor.Read(Engine);
                        if(actual.ForegroundPid==0 || actual.Gaming!=fs)return null;
                        if(trayJob && (!TrayDeepPolicy.SameScene(expected,actual) ||
                            !TrayDeepPolicy.AllowedNow(actual,(int)NativeMethods.GetMemoryStatus().dwMemoryLoad,
                                NativeMethods.GetIdleMilliseconds())))return null;

                        // Poll only the input timestamp and foreground PID in the inner loop.
                        var recheck=Stopwatch.StartNew();
                        Func<bool> cancel=delegate {
                            if(interrupted)return true;
                            interrupted=Stopped || Paused || (trayJob && (ForegroundView || !autoDeep || generation!=deepGeneration));
                            if(!interrupted && trayJob && NativeMethods.GetForegroundProcessId()!=actual.ForegroundPid)interrupted=true;
                            if(!interrupted && recheck.ElapsedMilliseconds>=250)
                            {
                                try {interrupted=!TrayDeepPolicy.SameScene(actual,GameMonitor.Read(Engine));}
                                catch(Exception){interrupted=true;}
                                recheck.Restart();
                            }
                            if(!interrupted && fs && NativeMethods.GetIdleMilliseconds()<TrayDeepPolicy.IdleMs(actual.Focused))interrupted=true;
                            return interrupted;
                        };
                        if(cancel())return null;
                        issuedDeep=true;
                        return Engine.RunClean(2,true,false,8,cancel,0,0,delegate {
                            if(!trayJob || !fs)return true;
                            var latest=GameMonitor.Read(Engine);
                            if(!TrayDeepPolicy.SameScene(actual,latest) || cancel())
                            {
                                interrupted=true;
                                return false;
                            }
                            // The first phase can remove enough pressure by itself.
                            relieved=NativeMethods.GetMemoryStatus().dwMemoryLoad<TrayDeepPolicy.GameThreshold;
                            return !relieved && !cancel();
                        });
                    }
                    if(job==Job.Standby)
                    {
                        bool currentGame;
                        if(automatic && (!GameMonitor.TryRead(Engine,out currentGame) || currentGame || Paused || Stopped))return null;
                        return Engine.RunFastStandbyPurge(fs);
                    }
                    if(window!=null)
                    {
                        Func<bool> stopWindow=()=>Paused || Stopped || recovery!=window ||
                            elapsed.ElapsedMilliseconds-window.Started>=RecoveryWindow.Duration ||
                            expected.ForegroundPid!=NativeMethods.GetForegroundProcessId();
                        if(stopWindow())return null;
                        return Engine.TrimRegrowth(window,floor,limit,stopWindow);
                    }
                    return Engine.RunClean(min,false,false,limit,()=>Paused||Stopped,0,stop);
                });
                if(Stopped)return;
                if(result==null)
                {
                    if(trayJob)trayDeep.ResetWindow();
                    return;
                }
                int cached=Data.MemCompressionMB;
                var after=await Task.Run(()=>Engine.GetSnapshot(job==Job.Deep && !automatic,cached));
                if(Stopped)return;
                Result=result;
                LastAt=DateTime.Now;
                if(job!=Job.Standby && (window==null || result.TrimmedCount>0))Scheduler.RecordSelectiveOutcome(LastAt,result);
                if(job!=Job.Batch)Scheduler.RecordStandbyOutcome(LastAt,result.StandbyReleasedMB);
                bool success=result.KernelStepsSucceeded>0 || result.TrimmedCount>0 || result.FollowupCount>0;
                if(window!=null && window==recovery)
                {
                    window.RecordTrimmed(result.TrimmedCount);
                    ShowRecovery(window,elapsed.ElapsedMilliseconds,after.AvailPhysMB);
                }
                if(job==Job.Deep && success && !interrupted && !Paused)
                {
                    TrackRecovery(new RecoveryWindow(elapsed.ElapsedMilliseconds,result));
                }
                if(job==Job.Deep && !automatic)
                {
                    lastManual=result;
                    ReviewManual(result,manualSequence);
                }
                if(job!=Job.Deep)
                {
                    trayDeep.RecordReading(result.BeforePercent);
                    trayDeep.RecordReading(Math.Min(after.LoadPercent,result.AfterPercent));
                    if(job==Job.Batch && generation==deepGeneration && fs==Gaming && (window==null || success))trayDeep.RecordBatch(result);
                }
                if(job==Job.Batch && success)
                {
                    Batches++; pendingBatch=result;
                    BatchReview=result.TrimmedCount+" 个 · 等待 10 秒复查";
                    rebound.Stop(); rebound.Start();
                }
                if(job==Job.Deep && success && !interrupted)DeepCount++;
                if(job==Job.Standby && success)Purges++;
                int change=result.AfterAvailMB-result.BeforeAvailMB;
                string delta=change>0?"可用内存增加 "+Size(change):change<0?"可用内存减少 "+Size(-change):"可用内存无变化";
                Last=job==Job.Standby?"备用缓存减少 "+Size(result.StandbyReleasedMB):delta;
                if(job==Job.Batch)
                {
                    if(success)Last=(window==null?"回收 ":"回升补清 ")+result.TrimmedCount+" 个 · 可用 "+SignedSize(change);
                    else if(BatchReview=="")BatchReview=NoTargets(result);
                }
                if(!success) Last=job==Job.Batch?NoTargets(result):
                    job==Job.Standby&&!Engine.KernelReady?"清理备用缓存需要管理员权限":"未执行清理，请检查权限或稍后重试";
                if(trayJob)
                {
                    if(success && !interrupted)AutoDeepCount++;
                    Last=interrupted?"自动深清中断":relieved?"压力已缓解，跳过全局步骤":success?"自动深清 · 可用 "+SignedSize(change):"自动深清未完成";
                    LastAutoDeep=LastAt.ToString("HH:mm")+"  "+Last;
                }
                if(!automatic && job==Job.Deep && success)
                    Last=result.BeforePercent+"% → "+result.AfterPercent+"% · 可用 "+SignedSize(change);
                if(job==Job.Deep || notify){Feedback=Last; Failed=!success || interrupted;}
                sequence++;
                Data=after;
                Add(success);
            }
            catch(UnauthorizedAccessException){Failed=true; Feedback="需要管理员权限";}
            catch(Exception ex){Trace.WriteLine(ex); Failed=true; Feedback="系统清理未完成，请稍后重试";}
            finally
            {
                if(issuedDeep)trayDeep.RecordDeep(elapsed.ElapsedMilliseconds);
                jobId++;Running=Job.Idle;
                if(!Stopped)
                {
                    Until=DateTime.UtcNow.AddSeconds(3);
                    Changed();
                    if(notify && Mode==RunMode.Live && Feedback!="")NotifyIfQuiet(Feedback,jobId);
                }
            }
        }
        public void Dispose()
        {
            Stopped=true; startup.Dispose(); guard.Dispose(); rebound.Dispose();
        }
    }
}

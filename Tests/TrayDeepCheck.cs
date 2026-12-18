using System;

namespace MemoryGuardApp
{
    internal static partial class Program
    {
        internal static bool VerifyRecovery(MemoryGuardEngine engine)
        {
            var aggressive=engine.Profiles[GuardProfileKey.Aggressive];
            var data=new CleanResult{BeforeAvailMB=3429,AfterAvailMB=7615,
                Residents=new System.Collections.Generic.Dictionary<int,ResidentSample>()};
            var old=new ResidentSample(123,200);
            if(old.Growth(124,5000000)!=0 || old.Growth(123,199)!=0 || old.Growth(123,300)!=100)return false;
            data.Residents[5]=old;
            var window=new RecoveryWindow(0,data);
            if(window.Trigger!=1047 || window.Due(10000,7038,56,aggressive,false,false) ||
               window.Due(37000,4222,73,aggressive,true,false) ||
               window.Due(37000,4222,73,aggressive,false,true) ||
               window.Due(37000,4222,73,engine.Profiles[GuardProfileKey.Gentle],false,false) ||
               window.Due(37000,4222,73,engine.Profiles[GuardProfileKey.Balanced],false,false) ||
               window.Due(37000,4222,67,aggressive,false,false) ||
               window.Due(37000,6569,68,aggressive,false,false) ||
               !window.Due(37000,6568,68,aggressive,false,false) ||
               !window.Due(37000,4222,73,aggressive,false,false))return false;
            window.Attempt(37000);
            window.RecordTrimmed(2);
            if(window.FirstAttemptSeconds!=37 || window.Trimmed!=2)return false;
            if(window.Due(44000,3367,79,aggressive,false,false) ||
               !window.Due(58000,3424,78,aggressive,false,false) ||
               window.Due(90000,3424,78,aggressive,false,false))return false;
            window.Attempt(58000);
            if(!window.Due(73000,3424,78,aggressive,false,false))return false;
            window.Attempt(73000);
            return !window.Due(89000,3424,78,aggressive,false,false);
        }
        // All times, loads, foreground states and inputs here are synthetic. No clean call.
        internal static bool VerifyTrayDeep(MemoryGuardEngine engine)
        {
            if(!VerifyRecovery(engine))return false;
            var game=new GameState{Name="VALORANT",ForegroundPid=11,ForegroundGame=true};
            var away=new GameState{Name="VALORANT",ForegroundPid=12};
            var full=new GameState{Fullscreen=true,ForegroundPid=13};
            var desktop=new GameState{ForegroundPid=14};
            var empty=new CleanResult();
            var batch=new CleanResult{TrimmedCount=4};
            foreach(var scene in new[]{game,full,away})
            {
                int gap=scene.Focused?5000:15000;
                var policy=new TrayDeepPolicy();
                for(int t=0;t<=60000;t+=5000)
                    if(policy.Observe(t,90,true,true,false,scene,60000))return false;
                policy.RecordBatch(new CleanResult{ForegroundChanged=true});
                if(policy.Observe(60001,90,true,true,false,scene,60000))return false;
                policy.RecordBatch(batch);
                policy.Review(69000,empty,90,0);
                if(policy.Observe(70000,90,true,true,false,scene,60000))return false;
                policy.Review(70001,batch,90,63);
                if(policy.Observe(70002,90,true,true,false,scene,gap-1))return false;
                if(!policy.Observe(70003,90,true,true,false,scene,gap))return false;
                if(TrayDeepPolicy.AllowedNow(scene,89,60000) ||
                    TrayDeepPolicy.AllowedNow(scene,90,gap-1) ||
                    !TrayDeepPolicy.AllowedNow(scene,90,gap))return false;
            }
            // Stay in a foreground game for the whole high pressure window.
            var uninterrupted=new TrayDeepPolicy();
            for(int t=0;t<60000;t+=5000)
            {
                if(uninterrupted.Observe(t,90,true,true,false,game,7000))return false;
                if(t==10000)uninterrupted.RecordBatch(batch);
                if(t==20000)uninterrupted.Review(t,batch,90,12);
            }
            if(uninterrupted.Observe(59999,90,true,true,false,game,5000) ||
               uninterrupted.Observe(60000,90,true,true,false,game,4999) ||
               !uninterrupted.Observe(60001,90,true,true,false,game,5000) ||
               uninterrupted.Observe(60002,90,true,true,false,game,0))return false;
            var p=new TrayDeepPolicy();
            for(int t=0;t<=50000;t+=5000)
                if(p.Observe(t,91,true,true,false,game,30000))return false;
            p.RecordBatch(batch);
            if(p.Observe(60000,91,true,true,false,game,30000))return false;
            p.Review(60000,batch,90,64);
            p.RecordBatch(empty);
            for(int t=60000;t<90000;t+=5000)
                if(p.Observe(t,90,true,true,false,game,40000))return false;
            // No Alt+Tab is required. Only time with the same foreground counts.
            if(!p.Observe(90000,90,true,true,false,game,5000))return false;
            if(p.Observe(91000,90,true,true,false,away,30000) ||
               p.Observe(96000,90,true,true,false,away,5000) ||
               p.Observe(105999,90,true,true,false,away,30000) ||
               !p.Observe(106000,90,true,true,false,away,15000))return false;
            if(p.Observe(107000,90,true,true,false,game,30000) ||
               p.Observe(111999,90,true,true,false,game,30000) ||
               !p.Observe(112000,90,true,true,false,game,5000))return false;
            var unknown=away;unknown.ForegroundPid=0;
            if(TrayDeepPolicy.SameScene(game,away) || TrayDeepPolicy.SameScene(unknown,unknown) ||
               TrayDeepPolicy.AllowedNow(unknown,99,60000) ||
               p.Observe(113000,90,true,true,false,unknown,60000))return false;
            p.RecordDeep(115000);
            p.ResetWindow();
            for(int t=120000;t<1015000;t+=5000)
            {
                if(p.Observe(t,99,true,true,false,game,60000))return false;
                p.RecordBatch(empty);
            }
            if(p.Remaining(1014999)!=1 || !p.Observe(1015000,90,true,true,false,game,15000))return false;

            for(int reason=0;reason<7;reason++)
            {
                p=new TrayDeepPolicy();
                for(int t=0;t<=55000;t+=5000)
                {
                    if(p.Observe(t,95,true,true,false,game,20000))return false;
                    p.RecordBatch(empty);
                }
                if(reason==6){p.RecordBatch(batch);p.Review(60000,batch,89,1);}
                if(p.Observe(60000,reason==0?89:95,reason!=1,reason!=2,reason==3,reason==4?desktop:game,0))return false;
                int restart=reason==5?80000:65000;
                if(reason==6)restart=60000;
                for(int t=restart;t<restart+60000;t+=5000)
                {
                    if(p.Observe(t,91,true,true,false,game,20000))return false;
                    p.RecordBatch(empty);
                }
                if(!p.Observe(restart+60000,91,true,true,false,game,20000))return false;
            }
            p=new TrayDeepPolicy();
            for(int t=0;t<=60000;t+=5000)
                if(p.Observe(t,85,true,true,false,desktop,0))return false;
            p.RecordBatch(empty);
            if(!p.Observe(65000,85,true,true,false,desktop,0))return false;
            p.RecordReading(84);
            if(p.Observe(70000,85,true,true,false,desktop,10000))return false;
            // A new productive batch extends the hold. An old review cannot leak across resets.
            p=new TrayDeepPolicy();
            for(int t=0;t<=50000;t+=5000)p.Observe(t,92,true,true,false,game,30000);
            p.RecordBatch(batch);
            p.Review(60000,batch,92,200);
            for(int t=60000;t<=75000;t+=5000)
                if(p.Observe(t,92,true,true,false,game,30000))return false;
            var partial=new CleanResult{TrimmedCount=1,ForegroundChanged=true};
            p.RecordBatch(partial);
            p.Review(85000,partial,91,96);
            for(int t=85000;t<115000;t+=5000)
                if(p.Observe(t,91,true,true,false,game,30000))return false;
            if(!p.Observe(115000,91,true,true,false,game,30000))return false;
            p.RecordBatch(batch);
            p.ResetWindow();
            for(int t=120000;t<=175000;t+=5000)p.Observe(t,92,true,true,false,game,30000);
            p.RecordBatch(empty);
            p.Review(179000,batch,89,200);
            if(!p.Observe(180000,92,true,true,false,game,30000))return false;
            if(!engine.IsGameName("VALORANT-Win64-Shipping") || !engine.IsGameName("valorant") ||
                !engine.IsExcludedName("VALORANT-Win64-Shipping") || !engine.IsExcludedName("vgc") ||
                !engine.IsExcludedName("vgtray") || !engine.IsExcludedName("RiotClientServices"))return false;
            var profile=engine.Profiles[GuardProfileKey.Aggressive];
            var data=new MemorySnapshot{LoadPercent=92,StandbyMB=2000,FreeZeroMB=100};
            foreach(bool fullscreen in new[]{true,false})
            {
                var guard=new ZeroThrashScheduler();
                var t0=new DateTime(2026,12,18);
                string gameName=fullscreen?null:"VALORANT-Win64-Shipping";
                if(!guard.Evaluate(t0,data,profile,gameName,fullscreen,0).IsDeferredForGap)return false;
                if(guard.Evaluate(t0.AddSeconds(15),data,profile,gameName,fullscreen,0).Action!=GuardActionType.SelectiveBackground)return false;
                guard.RecordSelectiveOutcome(t0.AddSeconds(15),new CleanResult{TrimmedCount=4});
                if(guard.Evaluate(t0.AddSeconds(20),data,profile,gameName,fullscreen,3000).Action!=GuardActionType.None)return false;
                if(guard.Evaluate(t0.AddSeconds(30),data,profile,gameName,fullscreen,3000).Action!=GuardActionType.SelectiveBackground)return false;
            }
            return true;
        }
    }
}

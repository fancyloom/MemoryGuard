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
    internal sealed class ZeroThrashScheduler
    {
        public const int SampleIntervalSec = 5;
        public const int StandbyBackoffSec = 120;
        public const int UsefulGainMB = 64;
        public const int ReboundCheckDelaySec = 10;
        public const int ReboundQuietWindowSec = 600; // 10 minutes silence on active workload rebound!
        public const int SceneTransitionCooldownSec = 180;
        public const int FullscreenGapIdleMs = 1200;
        public const int FullscreenMaxDeferSec = 15;

        private DateTime _lastStandbyAt = DateTime.MinValue;
        private int _standbyCooldownOverrideSec = 0;

        private int _emptyRounds;
        private bool _productiveBatch, _interrupted;
        private DateTime _lastSelectiveAt = DateTime.MinValue;


        private bool _wasFullscreen = false;
        private string _lastGameName = null;
        private DateTime _deferStartedAt = DateTime.MinValue;
        private string _deferredReason = null;



        public void ResetAllCooldowns()
        {
            _lastStandbyAt = DateTime.MinValue;
            _standbyCooldownOverrideSec = 0;
            _lastSelectiveAt = DateTime.MinValue;
            _emptyRounds=0;
            _productiveBatch=_interrupted=false;

            _deferStartedAt = DateTime.MinValue;
            _deferredReason = null;
        }

        public void RecordStandbyOutcome(DateTime now, int standbyReleasedMB)
        {
            _lastStandbyAt = now;
            _standbyCooldownOverrideSec = (standbyReleasedMB < 128) ? StandbyBackoffSec : 0;
        }

        public void RecordSelectiveOutcome(DateTime now, CleanResult result)
        {
            _lastSelectiveAt = now;
            _interrupted = result.ForegroundChanged && result.TrimmedCount==0;
            _emptyRounds = result.TrimmedCount==0 && !_interrupted ? Math.Min(3,_emptyRounds+1) : 0;
            _productiveBatch = result.BatchFull && result.AvailFreedMB>=UsefulGainMB;
            _deferStartedAt = DateTime.MinValue;
            _deferredReason = null;
        }

        // Only accelerate a full batch if its gain is still visible at the ten-second check.
        public void ReviewGain(int availableDeltaMB)
        {
            if(availableDeltaMB<UsefulGainMB)_productiveBatch=false;
        }

        public static int MinimumMB(GuardProfile profile,int load,bool fullscreen)
        {
            if(profile.Key==GuardProfileKey.Gentle || load<80)return profile.SelectiveMinProcessMB;
            if(fullscreen)return profile.Key==GuardProfileKey.Aggressive?24:32;
            if(load>=90)return 16;
            return profile.Key==GuardProfileKey.Aggressive ? 20 : 24;
        }

        public int Interval(GuardProfile profile,int load,bool fullscreen)
        {
            if(profile.Key==GuardProfileKey.Gentle)return profile.SelectiveCooldownSec;
            bool aggressive=profile.Key==GuardProfileKey.Aggressive;
            int normal=load>=90 ? (aggressive?20:30) : profile.SelectiveCooldownSec;
            if(fullscreen)
            {
                if(load>=90)return aggressive?15:20;
                if(load>=80)return aggressive?20:30;
                return normal;
            }
            if(_interrupted)return 5;
            if(_emptyRounds==1)return Math.Min(15,normal);
            if(_emptyRounds>=2)return Math.Min(normal,45);
            if(load<80)return _productiveBatch ? Math.Min(normal,30) : normal;
            if(_productiveBatch)return 15;
            if(load>=90)return aggressive?15:20;
            if(load>=85)return aggressive?20:25;
            return aggressive?25:35;
        }

        public ZeroThrashDecision Evaluate(DateTime now, MemorySnapshot snap, GuardProfile profile, string activeGameName, bool isFullscreen, int idleMs)
        {
            bool gameExited = (string.IsNullOrEmpty(activeGameName) && !string.IsNullOrEmpty(_lastGameName));
            bool exitedFullscreen = (_wasFullscreen && !isFullscreen);
            _lastGameName = activeGameName;
            _wasFullscreen = isFullscreen;

            // Standby pages are already available. At high load, do not displace a due batch.
            double sinceSelectiveSec = (_lastSelectiveAt == DateTime.MinValue) ? 9999.0 : (now - _lastSelectiveAt).TotalSeconds;
            bool gaming=isFullscreen || !String.IsNullOrEmpty(activeGameName);
            int interval=Interval(profile,snap.LoadPercent,gaming);
            bool due=snap.LoadPercent>=profile.SelectiveRamThreshold && sinceSelectiveSec>=interval;
            bool transition=!gaming && (gameExited || exitedFullscreen) && snap.LoadPercent>=72 && sinceSelectiveSec>=SceneTransitionCooldownSec;
            double sinceStandbySec = (_lastStandbyAt == DateTime.MinValue) ? 9999.0 : (now - _lastStandbyAt).TotalSeconds;
            int stbyCooldown = _standbyCooldownOverrideSec > 0 ? _standbyCooldownOverrideSec : profile.StandbyCooldownSec;
            if (!gaming && !transition && !(due && snap.LoadPercent>=80) &&
                snap.StandbyMB >= profile.StandbyTriggerMB && snap.FreeZeroMB < profile.FreeFloorMB && sinceStandbySec >= stbyCooldown)
            {
                return new ZeroThrashDecision
                {
                    Action = GuardActionType.StandbyOnly,
                    Reason = string.Format("备用稳帧({0}M)", snap.StandbyMB)
                };
            }


            if (transition)
            {
                _deferStartedAt = DateTime.MinValue;
                _deferredReason = null;
                return new ZeroThrashDecision
                {
                    Action = GuardActionType.SelectiveBackground,
                    Reason = gameExited ? "退游轻清" : "切屏轻清"
                };
            }

            if (due)
            {
                string reason = snap.LoadPercent >= 80 ? "高压回收" : "后台回收";
                if (gaming)
                {
                    if (_deferStartedAt == DateTime.MinValue)
                    {
                        _deferStartedAt = now;
                        _deferredReason = reason;
                    }
                    double deferredSec = (now - _deferStartedAt).TotalSeconds;
                    if (idleMs >= FullscreenGapIdleMs || deferredSec >= FullscreenMaxDeferSec)
                    {
                        string r = _deferredReason ?? reason;
                        _deferStartedAt = DateTime.MinValue;
                        _deferredReason = null;
                        return new ZeroThrashDecision { Action = GuardActionType.SelectiveBackground, Reason = r };
                    }
                    return new ZeroThrashDecision { Action = GuardActionType.None, IsDeferredForGap = true, Reason = reason };
                }

                _deferStartedAt = DateTime.MinValue;
                _deferredReason = null;
                return new ZeroThrashDecision { Action = GuardActionType.SelectiveBackground, Reason = reason };
            }

            _deferStartedAt = DateTime.MinValue;
            _deferredReason = null;
            return new ZeroThrashDecision { Action = GuardActionType.None };
        }
    }
}

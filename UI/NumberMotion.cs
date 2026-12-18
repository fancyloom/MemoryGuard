using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MemoryGuardApp
{

    internal sealed partial class MainForm
    {
        readonly Tween used=new Tween(),available=new Tween(),standby=new Tween(),compressed=new Tween();
        public float Used;
        public bool ShortStep {get{return Math.Abs(dial.To-dial.From)<=3;}}
        float free,cache,compression;
        public int Available {get{return (int)Math.Round(free);}}
        public int Standby {get{return (int)Math.Round(cache);}}
        public int Compressed {get{return (int)Math.Round(compression);}}
        bool NumbersMoving {get{return Display!=dial.To || Used!=used.To || free!=available.To ||
            cache!=standby.To || compression!=compressed.To;}}
        internal void SnapNumbers(){SetNumbers(Session.Data,0);}
        void OnReading(MemorySnapshot sample)
        {
            if(!Visible || Details || closing || WindowState==FormWindowState.Minimized)return;
            SetNumbers(sample,motion?215:0);
            if(motion)Animate();else Invalidate();
        }
        void SetNumbers(MemorySnapshot sample,int duration)
        {
            long now=clock.ElapsedMilliseconds;
            if(!motion || !Visible || Details || WindowState==FormWindowState.Minimized)duration=0;
            if(duration==0 || dial.To!=sample.LoadPercent)dial.Go(Display,sample.LoadPercent,now,duration);
            if(duration==0 || used.To!=sample.UsedPhysMB)used.Go(Used,sample.UsedPhysMB,now,duration);
            if(duration==0 || available.To!=sample.AvailPhysMB)available.Go(free,sample.AvailPhysMB,now,duration);
            if(duration==0 || standby.To!=sample.StandbyMB)standby.Go(cache,sample.StandbyMB,now,duration);
            if(duration==0 || compressed.To!=sample.MemCompressionMB)
                compressed.Go(compression,sample.MemCompressionMB,now,compression==0?0:duration);
            if(duration==0)AdvanceNumbers(now);
        }
        void AdvanceNumbers(long now)
        {
            Display=dial.At(now,true);Used=used.At(now,true);
            free=available.At(now,true);cache=standby.At(now,true);compression=compressed.At(now,true);
        }
    }
}

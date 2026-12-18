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

    internal sealed partial class MainForm : Form
    {
        public readonly GuardSession Session;

        public bool Dark, Contrast, Details, Loading;
        public int Material,Paints,FirstPaint,Frames,Moves,ActionsCount;
        public float Zoom=1,Slider=1,Display,Shine,Press,Phase,Offset;
        public PointF Pointer {get;set;}
        public Hit Hover,FocusHit;
        public List<ProcessRow> Rows=new List<ProcessRow>();
        public TrayService Tray;
        public bool? Preferred;
        public bool NoMotion=false;
        Bitmap frame;
        readonly Timer anim=new Timer{Interval=15},expire=new Timer{Interval=3100};
        readonly ToolTip tooltip=new ToolTip();
        readonly Stopwatch clock=Stopwatch.StartNew();
        Hit down;
        bool hiding,closing,motion,exitRequested;
        int version;
        int lastRankSample;
        DateTime lastResult;
        long last;
        readonly Tween slide=new Tween(), dial=new Tween(), move=new Tween();
        sealed class Tween
        {
            public float From,To;
            public long Start;
            public int Duration;
            public void Go(float from,float to,long now,int ms)
            {
                From=from;To=to;Start=now;Duration=ms;
            }
            public float At(long now,bool smooth=false)
            {
                if(Duration==0 || now>=Start+Duration)return To;
                float u=1-(now-Start)/(float)Duration;
                return To+(From-To)*u*u*(smooth?3-2*u:u);
            }
        }
        public MainForm(MemoryGuardEngine engine,RunMode mode)
        {
            Session=new GuardSession(engine,mode);
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual; AutoScaleMode=AutoScaleMode.None;
            MaximizeBox=false; Text=mode==RunMode.Live?"内存守护":"内存守护 · 隔离预览";
            AccessibleName=Text;
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.Opaque|ControlStyles.UserPaint,true);
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            anim.Tick+=Frame;
            expire.Tick+=delegate{expire.Stop();if(Visible)Invalidate();};
            Session.Changed+=Sync;
            Session.Reading+=OnReading;
            SnapNumbers();
            Dark=!WindowSurface.LightTheme;
            slide.To=1;dial.To=Display;
        }
        protected override CreateParams CreateParams
        {
            get {var cp=base.CreateParams; cp.Style|=0x00040000;return cp;}
        }
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            var area=Screen.FromHandle(Handle).WorkingArea;
            Fit(area,WindowSurface.Zoom(Handle),Session.Mode==RunMode.Measure?(Point?)new Point(area.Left+16,area.Top+16):null);
            ApplyTheme();
            bool live=Session.Mode==RunMode.Live;
            if(live || Session.Mode==RunMode.Test || Session.Mode==RunMode.Measure)
                Tray=new TrayService(Session,RestoreFromTray,ExitProcess);
            if(live)
            {
                NativeMethods.ChangeWindowMessageFilterEx(Handle,NativeMethods.WM_SHOW_EXISTING,NativeMethods.MSGFLT_ALLOW,IntPtr.Zero);
                NativeMethods.ChangeWindowMessageFilterEx(Handle,NativeMethods.WM_TASKBAR_CREATED,NativeMethods.MSGFLT_ALLOW,IntPtr.Zero);
                SystemEvents.PowerModeChanged+=Power;

            }
            SystemEvents.UserPreferenceChanged+=Preferences;
            Sync();
        }
        bool startInTray;
        internal void ResumeInTray()
        {
            startInTray=true;
            Session.ResumeAggressive();
        }
        protected override bool ShowWithoutActivation
        {
            get {return startInTray || (Session!=null && Session.Mode==RunMode.Test);}
        }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Session.Begin();
            if(startInTray && Tray!=null)
            {
                startInTray=false;
                HideNow();
                return;
            }
            Intro(); RefreshRows();
        }
        void Fit(Rectangle area,float zoom,Point? suggested)
        {
            Zoom=Math.Min(zoom,Math.Min((area.Height-8f)/Scene.H,(area.Width-8f)/Scene.W));
            int w=(int)Math.Round(Scene.W*Zoom),h=(int)Math.Round(Scene.H*Zoom);
            var pos=suggested??new Point(area.X+(area.Width-w)/2,area.Y+(area.Height-h)/2);
            Bounds=new Rectangle(Math.Max(area.Left,Math.Min(pos.X,area.Right-w)),Math.Max(area.Top,Math.Min(pos.Y,area.Bottom-h)),w,h);
            ClearImages();
        }
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if(Session!=null)Session.ForegroundView=Visible;
        }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if(Session==null||closing)return;
            if(WindowState==FormWindowState.Minimized){anim.Stop();expire.Stop();ClearImages();}
            else if(Visible)Invalidate();
        }
        public void ApplyTheme()
        {
            Contrast=SystemInformation.HighContrast;
            Dark=Contrast?SystemColors.Window.GetBrightness()<.5f:Preferred??!WindowSurface.LightTheme;
            motion=!NoMotion && WindowSurface.Motion;
            if(!motion)
            {
                anim.Stop();Offset=0;Press=Shine=0;Slider=Session.Selected;SnapNumbers();
                if(hiding)HideNow();
            }
            Material=WindowSurface.Apply(Handle,Dark,Contrast);
            ClearImages();
            if(Visible)Invalidate();
        }
        void Post(Action action)
        {
            if(closing||!IsHandleCreated)return;
            try{BeginInvoke((MethodInvoker)delegate{if(!closing)action();});}catch(InvalidOperationException){}
        }
        void Power(object sender,PowerModeChangedEventArgs e)
        {
            if(e.Mode==PowerModes.Resume) Post(delegate{Session.Resume();Tray.Recreate();ApplyTheme();});
        }
        // A normal window close only affects visibility. Windows shutdown and
        // the explicit handoff to an elevated replacement remain possible.
        void ExitProcess()
        {
            if(closing || exitRequested)return;
            exitRequested=true;
            Close();
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if(e.CloseReason==CloseReason.UserClosing && Tray!=null && !exitRequested)
            {
                e.Cancel=true;
                Minimize();
            }
        }
        internal string CloseCaption {get{return Tray==null?"关闭预览":"关闭窗口，缩入托盘";}}
        void Preferences(object sender,UserPreferenceChangedEventArgs e){Post(ApplyTheme);}
        void Sync()
        {
            if(closing)return;
            if(Tray!=null)Tray.Update();
            if(!Visible || !motion || WindowState==FormWindowState.Minimized)
            {
                Slider=slide.To=Session.Selected; SnapNumbers();
                slide.Duration=dial.Duration=0;
            }
            if(!Visible || WindowState==FormWindowState.Minimized)return;
            if(Session.Samples-lastRankSample>=3 || lastResult!=Session.LastAt)
            {
                lastRankSample=Session.Samples;lastResult=Session.LastAt;RefreshRows();
            }
            long now=clock.ElapsedMilliseconds;
            if(slide.To!=Session.Selected)slide.Go(Slider,Session.Selected,now,224);
            if(Session.Running==Job.Idle)SetNumbers(Session.Data,Session.Until>DateTime.UtcNow?690:385);
            if(Session.Until>DateTime.UtcNow && Session.Feedback!="")
            {
                expire.Stop(); expire.Interval=(int)Math.Min(3200,Math.Max(30,(Session.Until-DateTime.UtcNow).TotalMilliseconds+15)); expire.Start();
            }
            Invalidate();
            if(Slider!=slide.To || NumbersMoving || Session.Running!=Job.Idle)Animate();
        }
        void Animate()
        {
            if(!motion || !Visible || WindowState==FormWindowState.Minimized)
            {
                if(Visible){Shine=Hover==Hit.Clean?1:0;Press=down==Hit.Clean?1:0;Invalidate();}
                return;
            }
            if(!anim.Enabled){last=clock.ElapsedMilliseconds;anim.Start();}
        }
        void Intro()
        {
            if(!motion){Offset=0;return;}
            Offset=10;move.Go(Offset,0,clock.ElapsedMilliseconds,246);Animate();
        }
        void Frame(object sender,EventArgs e)
        {
            if(!Visible||WindowState==FormWindowState.Minimized){anim.Stop();return;}
            long now=clock.ElapsedMilliseconds;
            Frames++;
            float dt=Math.Min(80,now-last);last=now;
            bool full=Offset!=move.To || Slider!=slide.To;
            Slider=slide.At(now); AdvanceNumbers(now);Offset=move.At(now);
            int shine=Hover==Hit.Clean?1:0,press=down==Hit.Clean?1:0;
            Shine=Math.Max(0,Math.Min(1,Shine+(shine*2-1)*dt/135));
            Press=Math.Max(0,Math.Min(1,Press+(press*2-1)*dt/102));
            Phase=now%1120/1120f;
            if(hiding && Offset==move.To){HideNow();return;}
            if(Offset==move.To && Slider==slide.To && !NumbersMoving && Shine==shine && Press==press && Session.Running==Job.Idle)anim.Stop();
            if(!Visible){anim.Stop();return;}
            if(full || Offset!=0)Invalidate();
            else if(!Details)
            {
                // Keep the chart, rows and footer outside the animation update region.
                Invalidate(Rectangle.FromLTRB(0,(int)(55*Zoom),ClientSize.Width,(int)Math.Ceiling(382*Zoom)));
            }
        }
        public void Minimize()
        {
            if(Tray==null){WindowState=FormWindowState.Minimized;return;}
            if(!Visible || hiding || closing || exitRequested)return;
            if(WindowState==FormWindowState.Minimized){HideNow();return;}
            if(!motion){HideNow();return;}
            hiding=true;move.Go(Offset,12,clock.ElapsedMilliseconds,158);Animate();
        }
        void HideNow()
        {
            if(processMenu!=null)processMenu.Close();
            rightDown=null;highlighted=-1;hiding=false;anim.Stop();expire.Stop();Hide();
            Offset=Press=Shine=0; Hover=down=Hit.None; ClearImages();
            if(!Session.Demo)
            {
                version++; Loading=false; foreach(var row in Rows)row.Dispose();Rows.Clear();
            }
        }
        public void RestoreFromTray()
        {
            if(closing)return;
            hiding=false;
            if(!Screen.AllScreens.Any(a=>a.WorkingArea.IntersectsWith(Bounds)))
                Fit(Screen.PrimaryScreen.WorkingArea,WindowSurface.Zoom(Handle),null);
            Show();WindowState=FormWindowState.Normal;Sync();Intro();if(Session.Mode!=RunMode.Test)Activate();
            RefreshRows();
        }
        public void Detail(bool enabled)
        {
            highlighted=-1;FocusHit=Hover=down=Hit.None;
            Details=enabled;
            if(enabled)SnapNumbers();
            if(motion){Offset=8;move.Go(Offset,0,clock.ElapsedMilliseconds,255);Animate();}
            Invalidate();
            if(enabled)RefreshRows();
        }
        public int RankReads;
        async void RefreshRows()
        {
            if(endingProcesses || (processMenu!=null && processMenu.Visible) || !Visible || closing || Session.Demo || Loading || WindowState==FormWindowState.Minimized)return;
            int id=++version;
            RankReads++;
            Loading=true;
            try
            {
                var rows=await Task.Run(()=>ProcessRow.Load(Session.Engine));
                if(closing||id!=version||endingProcesses||(processMenu!=null&&processMenu.Visible)){foreach(var row in rows)row.Dispose();return;}
                foreach(var item in Rows)item.Dispose();
                highlighted=-1;Rows=rows;
            }
            catch(Exception ex){Trace.WriteLine(ex);}
            finally{if(!closing && id==version){Loading=false;if(Visible)Invalidate();}}
        }
        public void ActionFor(Hit hit)
        {
            ActionsCount++;
            switch(hit)
            {
                case Hit.Clean:
                    if(Session.Running==Job.Idle && Session.Mode!=RunMode.Measure)
                    {
                        Session.Scheduler.ResetAllCooldowns();Session.Start(Job.Deep,false,false);
                    }
                    break;
                case Hit.Gentle:case Hit.Balanced:case Hit.Aggressive:Session.Select(hit-Hit.Gentle);break;
                case Hit.Pause:Session.Pause();break;
                case Hit.Details:case Hit.Refresh:Detail(true);break;
                case Hit.Back:Detail(false);break;
                case Hit.Theme:Preferred=!Dark;ApplyTheme();break;
                case Hit.Hide:Minimize();break;
                case Hit.Exit:if(Tray==null)Close();else Minimize();break;
                case Hit.Admin:
                    if(Session.Mode!=RunMode.Live || Session.Engine.IsElevated || Session.Running!=Job.Idle)return;
                    try
                    {
                        using(Process child=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--elevated-restart"){Verb="runas",UseShellExecute=true}))
                            if(child!=null)ExitProcess();
                    }
                    catch(System.ComponentModel.Win32Exception){MessageBox.Show(this,"未获得管理员权限，继续使用普通模式。","内存守护");}
                    break;
            }
        }
        static readonly Hit[] main={Hit.Clean,Hit.Gentle,Hit.Balanced,Hit.Aggressive,Hit.Details,Hit.Pause,Hit.Theme,Hit.Hide,Hit.Exit};
        static readonly Hit[] detail={Hit.Back,Hit.Refresh,Hit.Theme,Hit.Hide,Hit.Exit};
        static readonly Hit[] elevated=detail.Concat(new[]{Hit.Admin}).ToArray();
        public Hit[] Actions {get{return !Details?main:Session.Mode==RunMode.Live&&!Session.Engine.IsElevated?elevated:detail;}}
        Hit Find(Point e)
        {
            Pointer=new PointF(e.X/Zoom,e.Y/Zoom);
            if(!Details && Scene.Bounds(Hit.Chart).Contains(Pointer))return Hit.Chart;
            foreach(Hit h in Actions)if(Scene.Bounds(h).Contains(Pointer))return h;
            return Hit.None;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            Moves++;
            var old=Pointer;
            Hit h=Find(e.Location);
            if(processMenu==null||!processMenu.Visible)Highlight(RowAt(e.Location));
            if(h!=Hover)
            {
                Hover=h;
                Cursor=h==Hit.None || h==Hit.Chart?Cursors.Default:Cursors.Hand;
                tooltip.SetToolTip(this,h==Hit.Theme?"切换深浅主题":h==Hit.Hide?(Tray==null?"最小化":"缩入托盘"):h==Hit.Exit?CloseCaption:
                    h==Hit.Clean?"深度清理包含全局操作":null);
                Animate();Invalidate();
            }
            else if(h==Hit.Chart && Math.Abs(old.X-Pointer.X)>.5f)Invalidate();
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e){if(processMenu==null||!processMenu.Visible)Highlight(null);Hover=Hit.None;Animate();Invalidate();base.OnMouseLeave(e);}
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if(e.Button==MouseButtons.Right){rightDown=RowAt(e.Location);return;}
            if(e.Button!=MouseButtons.Left)return;
            FocusHit=Hit.None; down=Find(e.Location);
            if(down==Hit.None && e.Y<Zoom*48)
            {
                NativeMethods.ReleaseCapture();
                NativeMethods.SendMessage(Handle,NativeMethods.WM_NCLBUTTONDOWN,(IntPtr)NativeMethods.HTCAPTION,IntPtr.Zero);
            }
            else{Animate();Invalidate();}
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if(e.Button==MouseButtons.Right)
            {
                var row=rightDown;rightDown=null;
                if(row!=null && row==RowAt(e.Location))OpenProcessMenu(row,e.Location);
                base.OnMouseUp(e);return;
            }
            Hit hit=down;down=Hit.None;
            if(e.Button==MouseButtons.Left && hit==Find(e.Location))ActionFor(hit);
            if(!closing){Animate();Invalidate();}
            base.OnMouseUp(e);
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
        {
            if(keyData==Keys.Apps || keyData==(Keys.Shift|Keys.F10))
            {
                Point point=PointToClient(Cursor.Position);
                var row=RowAt(point);
                if(row!=null)OpenProcessMenu(row,point);
                return true;
            }
            var keys=Actions;
            if(keyData==Keys.Tab||keyData==(Keys.Tab|Keys.Shift))
            {
                int i=Array.IndexOf(keys,FocusHit);
                FocusHit=keys[(i+(keyData==Keys.Tab?1:i<0?0:-1)+keys.Length)%keys.Length];
                AccessibilityNotifyClients(AccessibleEvents.Focus,Array.IndexOf(keys,FocusHit));Invalidate();return true;
            }
            if((keyData==Keys.Right || keyData==Keys.Left) && FocusHit>=Hit.Gentle && FocusHit<=Hit.Aggressive)
            {
                FocusHit=Hit.Gentle+((FocusHit-Hit.Gentle+(keyData==Keys.Right?1:2))%3);
                ActionFor(FocusHit);Invalidate();return true;
            }
            if((keyData==Keys.Space||keyData==Keys.Enter) && FocusHit!=Hit.None){ActionFor(FocusHit);return true;}
            if(keyData==Keys.Escape){if(Details)Detail(false);else Minimize();return true;}
            return base.ProcessCmdKey(ref msg,keyData);
        }
        protected override void WndProc(ref Message m)
        {
            // A first, bare WM_CLOSE can be classified as TaskManagerClosing by WinForms.
            // Handle the window command directly. Explicit quit and Windows session-end still pass through.
            if(m.Msg==0x10 && Tray!=null && !closing && !exitRequested)
            {
                if(Visible && !hiding)Minimize();
                m.Result=IntPtr.Zero;
                return;
            }
            if(m.Msg==0x83){m.Result=IntPtr.Zero;return;}
            if(m.Msg==0x84){m.Result=(IntPtr)1;return;}
            if(m.Msg==0x2E0 && Session!=null)
            {
                var pt=(Point)Marshal.PtrToStructure(m.LParam,typeof(Point));
                Fit(Screen.FromPoint(pt).WorkingArea,(m.WParam.ToInt32()&65535)/96f,pt);
                Invalidate();return;
            }
            if(m.Msg==0x112 && (m.WParam.ToInt32()&0xfff0)==0xf020 && Tray!=null){Minimize();return;}
            if(Session!=null && Session.Mode==RunMode.Live && Tray!=null && !closing)
            {
                if(m.Msg==(int)NativeMethods.WM_SHOW_EXISTING){RestoreFromTray();return;}
                if(m.Msg==(int)NativeMethods.WM_TASKBAR_CREATED){Tray.Recreate();return;}
            }
            base.WndProc(ref m);
        }
        void ClearImages()
        {
            if(frame!=null)frame.Dispose();
            frame=null;
        }
        public Bitmap Render(float zoom,bool glass,Rectangle? clip=null)
        {
            int w=(int)Math.Round(Scene.W*zoom),h=(int)Math.Round(Scene.H*zoom);
            if(frame==null||frame.Width!=w||frame.Height!=h)
            {
                ClearImages();clip=null;
                frame=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
            }
            using(var g=Graphics.FromImage(frame))
            {
                if(clip.HasValue)g.SetClip(clip.Value);
                var scene=new Scene(g,this,zoom);
                scene.Background(glass,clip.HasValue);
                if(clip.HasValue)scene.PaintTelemetry();
                else scene.Paint();
            }
            return frame;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if(closing||WindowState==FormWindowState.Minimized)return;
            Paints++;
            bool partial=!Details && Offset==0 && frame!=null && e.ClipRectangle.Top>=(int)(55*Zoom)
                && e.ClipRectangle.Bottom<=(int)Math.Ceiling(382*Zoom);
            var image=Render(Zoom,Material!=0,partial?(Rectangle?)e.ClipRectangle:null);
            if(!WindowSurface.Present(e.Graphics,image))
            {
                e.Graphics.Clear(Dark?Color.MidnightBlue:Color.AliceBlue);e.Graphics.DrawImageUnscaled(image,0,0);
            }
            if(Paints==1 && Session.Mode!=RunMode.Live)using(Process me=Process.GetCurrentProcess()) FirstPaint=(int)(DateTime.Now-me.StartTime).TotalMilliseconds;
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing&&!closing)
            {
                closing=true;
                SystemEvents.UserPreferenceChanged-=Preferences;
                SystemEvents.PowerModeChanged-=Power;
                Session.Changed-=Sync;Session.Reading-=OnReading;Session.Dispose();
                anim.Dispose();expire.Dispose();tooltip.Dispose();
                if(processMenu!=null)processMenu.Dispose();
                if(Tray!=null)Tray.Dispose();
                ClearImages();
                foreach(var item in Rows)item.Dispose();
                if(Icon!=null)Icon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

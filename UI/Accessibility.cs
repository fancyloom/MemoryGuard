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

    internal sealed partial class MainForm
    {
        protected override AccessibleObject CreateAccessibilityInstance(){return new WindowInfo(this);}
        sealed class WindowInfo : ControlAccessibleObject
        {
            readonly MainForm owner;
            public WindowInfo(MainForm f):base(f){owner=f;}
            public override string Description
            {
                get
                {
                    var s=owner.Session;
                    return "内存占用 "+s.Data.LoadPercent+"%，可用 "+GuardSession.Size(s.Data.AvailPhysMB)+
                        (s.Paused?"，已暂停":"，"+s.Profile.ShortLabel)+"。"+s.Last+"。"+string.Join("，",owner.Rows.Take(owner.Details?10:6).Select(row=>row.Name+" "+GuardSession.Size(row.MB)));
                }
            }
            public override int GetChildCount(){return owner.Actions.Length;}
            public override AccessibleObject GetChild(int i)
            {
                if(i<0||i>=GetChildCount())return null;
                return new ActionInfo(owner,owner.Actions[i]);
            }
            public override AccessibleObject GetFocused(){return GetChild(Array.IndexOf(owner.Actions,owner.FocusHit));}
        }
        sealed class ActionInfo : AccessibleObject
        {
            static readonly string[] labels={"","一键深度清理","轻量守护","均衡回收","积极回收","查看详情","暂停守护",
                "切换深浅主题","最小化","关闭窗口","返回","以管理员身份重启","刷新进程"};
            readonly MainForm owner;
            readonly Hit hit;
            public ActionInfo(MainForm f,Hit h){owner=f;hit=h;}
            public override AccessibleObject Parent{get{return owner.AccessibilityObject;}}
            public override string Name
            {
                get{if(hit==Hit.Exit)return owner.CloseCaption;
                    if(hit==Hit.Hide && owner.Tray!=null)return "缩入托盘";
                    return hit==Hit.Pause&&owner.Session.Paused?"恢复守护":labels[(int)hit];}
                set{}
            }
            public override string DefaultAction{get{return "按下";}}
            public override Rectangle Bounds
            {
                get
                {
                    RectangleF r=Scene.Bounds(hit);
                    return owner.RectangleToScreen(Rectangle.Round(new RectangleF(r.X*owner.Zoom,r.Y*owner.Zoom,r.Width*owner.Zoom,r.Height*owner.Zoom)));
                }
            }
            bool IsMode{get{return hit>=Hit.Gentle&&hit<=Hit.Aggressive;}}
            public override AccessibleRole Role{get{return IsMode?AccessibleRole.RadioButton:AccessibleRole.PushButton;}}
            public override AccessibleStates State
            {
                get
                {
                    var state=AccessibleStates.Focusable;
                    if(owner.FocusHit==hit)state|=AccessibleStates.Focused;
                    if(IsMode && hit-Hit.Gentle==owner.Session.Selected)state|=AccessibleStates.Checked;
                    if(hit==Hit.Clean && owner.Session.Running!=Job.Idle)state|=AccessibleStates.Unavailable;
                    return state;
                }
            }
            public override void DoDefaultAction(){owner.Post(delegate{if(owner.Actions.Contains(hit))owner.ActionFor(hit);});}
        }
    }
}

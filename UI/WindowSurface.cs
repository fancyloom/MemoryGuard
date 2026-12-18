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

    internal static class WindowSurface
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Margins { public int Left,Right,Top,Bottom; }
        [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int key,ref int val,int length);
        [DllImport("dwmapi.dll")]static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd,ref Margins margins);
        [DllImport("dwmapi.dll")]static extern int DwmIsCompositionEnabled(out bool enabled);
        [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")]static extern bool SystemParametersInfo(uint action,uint p,out bool flag,uint flags);
        [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr h,IntPtr dc);
        [DllImport("gdi32.dll")]static extern int GetDeviceCaps(IntPtr dc,int index);
        const string ThemeKey=@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        public static bool LightTheme
        {
            get{try{return (int)Registry.GetValue(ThemeKey,"AppsUseLightTheme",1)!=0;}catch{return true;}}
        }
        public static bool Motion
        {
            get{bool flag;return !SystemInformation.TerminalServerSession && !SystemInformation.HighContrast &&
                SystemParametersInfo(0x1042,0,out flag,0) && flag;}
        }
        public static float Zoom(IntPtr h)
        {
            try{return Math.Max(.75f,GetDpiForWindow(h)/96f);}
            catch(EntryPointNotFoundException){ using(var g=Graphics.FromHwnd(h))return g.DpiX/96; }
        }
        static bool Set(IntPtr hwnd,int id,int value){return DwmSetWindowAttribute(hwnd,id,ref value,4)==0;}
        public static int Apply(IntPtr hwnd,bool dark,bool contrast)
        {
            try
            {
                bool composition;
                if(DwmIsCompositionEnabled(out composition)!=0 || !composition)return 0;
                Set(hwnd,20,dark?1:0); Set(hwnd,33,2);
                int build=Environment.OSVersion.Version.Build;
                var margins=new Margins{Left=1,Right=1,Top=1,Bottom=1};
                int material=0;
                if(build>=22621 && !contrast && !SystemInformation.TerminalServerSession &&
                    (int)Registry.GetValue(ThemeKey,"EnableTransparency",1)==1)
                {
                    var dc=GetDC(hwnd);
                    bool display;
                    try{display=GetDeviceCaps(dc,2)==1 && GetDeviceCaps(dc,12)>=24;}
                    finally{ReleaseDC(hwnd,dc);}
                    if(display)
                    {
                        var glass=new Margins{Left=-1,Right=-1,Top=-1,Bottom=-1};
                        if(DwmExtendFrameIntoClientArea(hwnd,ref glass)==0)
                            material=Set(hwnd,38,3)?3:Set(hwnd,38,4)?4:0;
                    }
                }
                if(material==0){Set(hwnd,38,1);DwmExtendFrameIntoClientArea(hwnd,ref margins);}
                return material;
            }
            catch{return 0;}
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Header
        {
            public int Size,Width,Height;
            public short Planes,Bits;
            public int Compression,Length,X,Y,Used,Important;
        }
        [DllImport("gdi32.dll")]
        static extern int SetDIBitsToDevice(IntPtr dc,int x,int y,int w,int h,int sx,int sy,int start,int lines,IntPtr bits,ref Header info,int type);
        // Transfer premultiplied alpha into the DWM redirection surface without opaque GDI text.
        public static bool Present(Graphics target,Bitmap frame)
        {
            var rect=new Rectangle(0,0,frame.Width,frame.Height);
            var header=new Header{Size=40,Width=rect.Width,Height=-rect.Height,Planes=1,Bits=32};
            var data=frame.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
            try
            {
                IntPtr dc=target.GetHdc();
                try{return SetDIBitsToDevice(dc,0,0,rect.Width,rect.Height,0,0,0,rect.Height,data.Scan0,ref header,0)!=0;}
                finally{target.ReleaseHdc(dc);}
            }
            finally{frame.UnlockBits(data);}
        }
    }
}

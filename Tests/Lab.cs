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
        internal bool CheckNavigation()
        {
            Message m=new Message();
            ProcessCmdKey(ref m,Keys.Tab);
            if(FocusHit!=Hit.Clean)return false;
            ProcessCmdKey(ref m,Keys.Tab);
            ProcessCmdKey(ref m,Keys.Right);
            bool correct=FocusHit==Hit.Balanced;
            FocusHit=Hit.None;
            return correct;
        }
    }
    internal static partial class Lab
    {
        public static int Run(string[] args,string mode)
        {
            Control.CheckForIllegalCrossThreadCalls=true;
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            bool render=mode=="--render-preview";
            var type=render?RunMode.Render:mode=="--preview"?RunMode.Preview:mode=="--measure"?RunMode.Measure:RunMode.Test;
            if(type!=RunMode.Preview && args.Length<2)return 2;
            try
            {
                using(var form=new MainForm(new MemoryGuardEngine(false),type))
                {
                    if(form.Session.Demo)Preview.Setup(form,type==RunMode.Test?"light":args.Length>(render?2:1)?args[render?2:1]:"light");
                    if(render)
                    {
                        int dpi=args.Length>3?int.Parse(args[3]):100;
                        if(dpi<75||dpi>400)return 2;
                        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[1])));
                        form.Render(dpi/100f,false).Save(args[1],ImageFormat.Png); return 0;
                    }
                    if(type==RunMode.Test||type==RunMode.Measure)return Test(form,args);
                    Application.Run(form);return 0;
                }
            }
            catch(Exception ex)
            {
                if(args.Length>1 && type!=RunMode.Preview)File.WriteAllText(args[1]+".error.txt",ex.ToString());
                return 1;
            }
        }

    }
}

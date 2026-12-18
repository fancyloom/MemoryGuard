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

[assembly: System.Reflection.AssemblyVersion("6.0.8.1")]
[assembly: System.Reflection.AssemblyFileVersion("6.0.8.1")]
[assembly: System.Reflection.AssemblyProduct("内存守护")]
namespace MemoryGuardApp
{
    internal static partial class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string mode = args.Length==0 ? "" : args[0].ToLowerInvariant();
            // The public preview uses sample data and never enters live mode.
            if(mode=="--preview") return Preview.Run(args);
#if GUARD_TESTS
            if(mode=="--test-worker") return RunWorker();
            if(mode=="--selftest") return RunSelfTest(new MemoryGuardEngine(false),args.Length>1?args[1]:null);
            if(mode=="--render-preview" || mode=="--ui-test" || mode=="--measure")
                return Lab.Run(args,mode);
            return 2;
#else
            bool skipElevate=mode=="--no-elevate", elevatedRestart=mode=="--elevated-restart";
            bool resumeAggressive=mode=="--resume-aggressive";
            if(args.Length>1 || (args.Length==1 && !skipElevate && !elevatedRestart && !resumeAggressive)) return 2;

            if (elevatedRestart) Thread.Sleep(450);

            bool alreadyRunning = false;
            Mutex mutex = null;
            try
            {
                bool createdNew;
                mutex = new Mutex(true, "Local\\MemoryGuard_SingleInstance_v52", out createdNew);
                if (!createdNew) { alreadyRunning = true; mutex.Dispose(); mutex = null; }
            }
            catch (UnauthorizedAccessException) { alreadyRunning = true; }

            if (alreadyRunning)
            {
                NativeMethods.PostMessage((IntPtr)NativeMethods.HWND_BROADCAST, NativeMethods.WM_SHOW_EXISTING, IntPtr.Zero, IntPtr.Zero);
                return 0;
            }

            if (!NativeMethods.IsProcessElevated() && !skipElevate)
            {
                if (mutex != null) { try { mutex.ReleaseMutex(); } catch { } mutex.Dispose(); mutex = null; }
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = Application.ExecutablePath,
                        Arguments = resumeAggressive ? "--resume-aggressive" : "--elevated-restart",
                        Verb = "runas",
                        UseShellExecute = true
                    });
                    return 0;
                }
                catch (Win32Exception)
                {
                    bool reNew;
                    mutex = new Mutex(true, "Local\\MemoryGuard_SingleInstance_v52", out reNew);
                    if (!reNew) { mutex.Dispose(); return 0; }
                }
            }

            try
            {
                MemoryGuardEngine engine = new MemoryGuardEngine();
                using (MainForm form = new MainForm(engine, RunMode.Live))
                {
                    if(resumeAggressive)form.ResumeInTray();
                    Application.Run(form);
                }
            }
            finally
            {
                if (mutex != null) { try { mutex.ReleaseMutex(); } catch { } mutex.Dispose(); }
            }
            return 0;
#endif
        }
    }
}

using System;
using System.IO;
using System.Runtime.InteropServices;

namespace MemoryGuardApp
{
    internal struct GameState
    {
        public string Name;
        public int ForegroundPid;
        public bool ForegroundGame,Fullscreen;
        public bool Gaming {get{return Fullscreen || Name!=null;}}
        public bool Focused {get{return Fullscreen || ForegroundGame;}}
    }

    // Take a names-only process snapshot. No game memory, modules or process handles are opened.
    internal static class GameMonitor
    {
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct Entry
        {
            public uint size,usage,pid;
            public UIntPtr heap;
            public uint module,threads,parent;
            public int priority;
            public uint flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=260)] public string file;
        }
        [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr CreateToolhelp32Snapshot(uint flags,uint pid);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool Process32First(IntPtr snapshot,ref Entry entry);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool Process32Next(IntPtr snapshot,ref Entry entry);

        public static string FindGame(MemoryGuardEngine engine){return Read(engine).Name;}

        public static GameState Read(MemoryGuardEngine engine)
        {
            var state=new GameState{ForegroundPid=NativeMethods.GetForegroundProcessId()};
            IntPtr snap=CreateToolhelp32Snapshot(2,0);
            if(snap==new IntPtr(-1))throw new InvalidOperationException("Process snapshot unavailable");
            try
            {
                var e=new Entry{size=(uint)Marshal.SizeOf(typeof(Entry))};
                if(!Process32First(snap,ref e))throw new InvalidOperationException("Cannot read snapshot");
                do
                {
                    if(e.pid<=4 || String.IsNullOrEmpty(e.file))continue;
                    string name=Path.GetFileNameWithoutExtension(e.file);
                    if(!engine.IsGameName(name))continue;
                    state.Name=name;
                    if(e.pid==state.ForegroundPid){state.ForegroundGame=true;break;}
                }while(Process32Next(snap,ref e));
                if(!state.ForegroundGame && Marshal.GetLastWin32Error()!=18)throw new InvalidOperationException("Incomplete snapshot");
                state.Fullscreen=NativeMethods.IsFullscreenBusy();
                if(state.ForegroundPid!=NativeMethods.GetForegroundProcessId())state.ForegroundPid=0;
                return state;
            }
            finally{NativeMethods.CloseHandle(snap);}
        }

        // Recheck on the worker before automatic work, including startup. Fail closed on read errors.
        public static bool TryRead(MemoryGuardEngine engine,out bool gaming)
        {
            gaming=true;
            try
            {
                var state=Read(engine);
                if(state.ForegroundPid==0)return false;
                gaming=state.Gaming;
                return true;
            }
            catch(Exception){return false;}
        }
    }
}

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
    // =========================================================================
    // Win32 & Windows NT Native APIs (Official User-Mode & NT Kernel Memory APIs)
    // =========================================================================
    internal static class NativeMethods
    {
        public const uint PROCESS_SET_QUOTA = 0x0100;
        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        public const uint TOKEN_ADJUST_PRIVILEGES = 0x0020;
        public const uint TOKEN_QUERY = 0x0008;
        public const uint SE_PRIVILEGE_ENABLED = 0x00000002;

        public const int SystemMemoryListInformation = 0x0050;              // 80
        public const int SystemCombinePhysicalMemoryInformation = 0x0082;   // 130
        public const int SystemRegistryReconciliationInformation = 0x009B;  // 155

        public const int MemoryEmptyWorkingSets = 2;
        public const int MemoryFlushModifiedList = 3;
        public const int MemoryPurgeStandbyList = 4;
        public const int MemoryPurgeLowPriorityStandbyList = 5;

        public const int WM_NCLBUTTONDOWN = 0x00A1;
        public const int HTCAPTION = 0x0002;
        public const int HWND_BROADCAST = 0xFFFF;
        public const uint MSGFLT_ALLOW = 1;

        public static readonly uint WM_SHOW_EXISTING = RegisterWindowMessage("MemoryGuard_ShowExisting_v52");
        public static readonly uint WM_TASKBAR_CREATED = RegisterWindowMessage("TaskbarCreated");

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PERFORMANCE_INFORMATION
        {
            public uint cb;
            public UIntPtr CommitTotal;
            public UIntPtr CommitLimit;
            public UIntPtr CommitPeak;
            public UIntPtr PhysicalTotal;
            public UIntPtr PhysicalAvailable;
            public UIntPtr SystemCache;
            public UIntPtr KernelTotal;
            public UIntPtr KernelPaged;
            public UIntPtr KernelNonpaged;
            public UIntPtr PageSize;
            public uint HandleCount;
            public uint ProcessCount;
            public uint ThreadCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SYSTEM_MEMORY_LIST_INFORMATION
        {
            public UIntPtr ZeroPageCount;
            public UIntPtr FreePageCount;
            public UIntPtr ModifiedPageCount;
            public UIntPtr ModifiedNoWritePageCount;
            public UIntPtr BadPageCount;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
            public UIntPtr[] PageCountByPriority;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
            public UIntPtr[] RepurposedPagesByPriority;
            public UIntPtr ModifiedPageCountPageFile;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct LUID
        {
            public uint LowPart;
            public int HighPart;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct TOKEN_PRIVILEGES
        {
            public uint PrivilegeCount;
            public LUID Luid;
            public uint Attributes;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MEMORY_COMBINE_INFORMATION_EX
        {
            public IntPtr Handle;
            public UIntPtr PagesCombined;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        [DllImport("psapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetPerformanceInfo(out PERFORMANCE_INFORMATION pPerformanceInformation, uint cb);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetProcessWorkingSetSizeEx(IntPtr hProcess, IntPtr dwMinimumWorkingSetSize, IntPtr dwMaximumWorkingSetSize, uint Flags);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetSystemFileCacheSize(IntPtr MinimumFileCacheSize, IntPtr MaximumFileCacheSize, uint Flags);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll")]
        public static extern IntPtr GetCurrentProcess();

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool OpenProcessToken(IntPtr ProcessHandle, uint DesiredAccess, out IntPtr TokenHandle);

        [DllImport("advapi32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool LookupPrivilegeValue(string lpSystemName, string lpName, out LUID lpLuid);

        [DllImport("advapi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool AdjustTokenPrivileges(IntPtr TokenHandle, bool DisableAllPrivileges, ref TOKEN_PRIVILEGES NewState, uint BufferLength, IntPtr PreviousState, IntPtr ReturnLength);

        [DllImport("ntdll.dll")]
        public static extern uint NtQuerySystemInformation(int SystemInformationClass, IntPtr SystemInformation, uint SystemInformationLength, out uint ReturnLength);

        [DllImport("ntdll.dll")]
        public static extern uint NtSetSystemInformation(int SystemInformationClass, IntPtr SystemInformation, uint SystemInformationLength);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern uint RegisterWindowMessage(string lpString);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ChangeWindowMessageFilterEx(IntPtr hWnd, uint msg, uint action, IntPtr changeInfo);

        [DllImport("shell32.dll")]
        public static extern int SHQueryUserNotificationState(out int pquns);

        public static bool IsProcessElevated()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal principal = new WindowsPrincipal(id);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch { return false; }
        }

        public static bool EnablePrivilege(string privilegeName)
        {
            IntPtr hToken = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out hToken))
                    return false;

                LUID luid;
                if (!LookupPrivilegeValue(null, privilegeName, out luid))
                    return false;

                TOKEN_PRIVILEGES tp = new TOKEN_PRIVILEGES
                {
                    PrivilegeCount = 1,
                    Luid = luid,
                    Attributes = SE_PRIVILEGE_ENABLED
                };

                if (!AdjustTokenPrivileges(hToken, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero))
                    return false;

                return Marshal.GetLastWin32Error() == 0;
            }
            catch { return false; }
            finally { if (hToken != IntPtr.Zero) CloseHandle(hToken); }
        }

        public static MEMORYSTATUSEX GetMemoryStatus()
        {
            MEMORYSTATUSEX mem = new MEMORYSTATUSEX();
            mem.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            GlobalMemoryStatusEx(ref mem);
            return mem;
        }

        public static PERFORMANCE_INFORMATION GetPerfInfo()
        {
            PERFORMANCE_INFORMATION pi = new PERFORMANCE_INFORMATION();
            pi.cb = (uint)Marshal.SizeOf(typeof(PERFORMANCE_INFORMATION));
            GetPerformanceInfo(out pi, pi.cb);
            return pi;
        }

        // Zero-overhead (~0.05ms) exact Free / Standby / Modified MB via NtQuerySystemInformation(0x50)
        public static bool QueryMemoryLists(out int freeZeroMB, out int standbyMB, out int modifiedMB)
        {
            freeZeroMB = 0;
            standbyMB = 0;
            modifiedMB = 0;
            int sz = Marshal.SizeOf(typeof(SYSTEM_MEMORY_LIST_INFORMATION));
            IntPtr ptr = Marshal.AllocHGlobal(sz);
            try
            {
                uint retLen = 0;
                uint status = NtQuerySystemInformation(SystemMemoryListInformation, ptr, (uint)sz, out retLen);
                if (status != 0) return false;

                SYSTEM_MEMORY_LIST_INFORMATION info = (SYSTEM_MEMORY_LIST_INFORMATION)Marshal.PtrToStructure(ptr, typeof(SYSTEM_MEMORY_LIST_INFORMATION));
                ulong freePages = info.ZeroPageCount.ToUInt64() + info.FreePageCount.ToUInt64();
                ulong stbyPages = 0;
                if (info.PageCountByPriority != null)
                {
                    for (int i = 0; i < info.PageCountByPriority.Length; i++)
                        stbyPages += info.PageCountByPriority[i].ToUInt64();
                }
                ulong modPages = info.ModifiedPageCount.ToUInt64();

                freeZeroMB = (int)Math.Round((freePages * 4096.0) / 1048576.0);
                standbyMB = (int)Math.Round((stbyPages * 4096.0) / 1048576.0);
                modifiedMB = (int)Math.Round((modPages * 4096.0) / 1048576.0);
                return true;
            }
            catch { return false; }
            finally { Marshal.FreeHGlobal(ptr); }
        }

        public static int GetForegroundProcessId()
        {
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return 0;
            uint pid = 0;
            GetWindowThreadProcessId(hwnd, out pid);
            return (int)pid;
        }

        public static int GetIdleMilliseconds()
        {
            LASTINPUTINFO lii = new LASTINPUTINFO();
            lii.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
            if (!GetLastInputInfo(ref lii)) return 0;
            uint now = unchecked((uint)Environment.TickCount);
            uint diff = unchecked(now - lii.dwTime);
            // Stale or out-of-order input timestamps must not be read as a long idle gap.
            return diff > (uint)int.MaxValue ? 0 : (int)diff;
        }

        [StructLayout(LayoutKind.Sequential)] struct Box { public int left,top,right,bottom; }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr hwnd,StringBuilder name,int limit);
        [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr hwnd,out Box rect);
        [DllImport("user32.dll")]static extern bool ClientToScreen(IntPtr hwnd,ref Point pt);
        public static bool IsFullscreenBusy()
        {
            int state = 0;
            if (SHQueryUserNotificationState(out state) != 0) return true;
            if (state == 2 || state == 3 || state == 4) return true;
            // Borderless fullscreen may not set a shell notification state.
            IntPtr window=GetForegroundWindow();
            if(window==IntPtr.Zero)return false;
            var name=new StringBuilder(128);
            GetClassName(window,name,name.Capacity);
            if(name.ToString()=="Progman" || name.ToString()=="WorkerW")return false;
            Box client;
            var origin=new Point();
            if(!GetClientRect(window,out client) || !ClientToScreen(window,ref origin))return false;
            var area=Screen.FromHandle(window).Bounds;
            return origin.X<=area.Left && origin.Y<=area.Top && origin.X+client.right>=area.Right && origin.Y+client.bottom>=area.Bottom;
        }

        [DllImport("kernel32.dll")]
        private static extern bool GetProcessTimes(IntPtr process,out long start,out long exit,out long kernel,out long user);
        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessMemory
        {
            public uint Size,Faults;
            public UIntPtr PeakWorkingSet,WorkingSet,PeakPaged,Paged,PeakNonpaged,Nonpaged,Pagefile,PeakPagefile;
        }
        [DllImport("psapi.dll")]
        private static extern bool GetProcessMemoryInfo(IntPtr process,ref ProcessMemory memory,int size);

        // Sample and trim via handles tied to the original creation time, even across PID reuse.
        internal static bool ReadUsage(IntPtr process,out long start,out long cpu,out long ws)
        {
            long exit,kernel,user;
            cpu=ws=0;
            var mem=new ProcessMemory();
            mem.Size=(uint)Marshal.SizeOf(mem);
            if(!GetProcessTimes(process,out start,out exit,out kernel,out user) || exit!=0 ||
                !GetProcessMemoryInfo(process,ref mem,(int)mem.Size))return false;
            cpu=kernel+user;
            ws=(long)mem.WorkingSet.ToUInt64();
            return true;
        }
        internal static bool ReadUsage(int pid,out long start,out long cpu,out long ws)
        {
            start=cpu=ws=0;
            IntPtr handle=OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION,false,pid);
            if(handle==IntPtr.Zero)return false;
            try{return ReadUsage(handle,out start,out cpu,out ws);}
            finally{CloseHandle(handle);}
        }

        public static bool TrimProcessWorkingSet(int pid)
        {
            IntPtr hProc = OpenProcess(PROCESS_SET_QUOTA | PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (hProc == IntPtr.Zero) return false;
            try { return SetProcessWorkingSetSizeEx(hProc, new IntPtr(-1), new IntPtr(-1), 0); }
            finally { CloseHandle(hProc); }
        }

        public static bool InvokeMemoryListCommand(int command)
        {
            IntPtr ptr = Marshal.AllocHGlobal(sizeof(int));
            try
            {
                Marshal.WriteInt32(ptr, command);
                return NtSetSystemInformation(SystemMemoryListInformation, ptr, (uint)sizeof(int)) == 0;
            }
            catch { return false; }
            finally { Marshal.FreeHGlobal(ptr); }
        }

        public static bool FlushSystemFileCache()
        {
            try { return SetSystemFileCacheSize(new IntPtr(-1), new IntPtr(-1), 0); }
            catch { return false; }
        }

        public static bool FlushRegistryCache()
        {
            try { return NtSetSystemInformation(SystemRegistryReconciliationInformation, IntPtr.Zero, 0) == 0; }
            catch { return false; }
        }

        public static bool CombinePhysicalMemory(out int combinedMB)
        {
            combinedMB = 0;
            int size = Marshal.SizeOf(typeof(MEMORY_COMBINE_INFORMATION_EX));
            IntPtr ptr = Marshal.AllocHGlobal(size);
            try
            {
                MEMORY_COMBINE_INFORMATION_EX info = new MEMORY_COMBINE_INFORMATION_EX
                {
                    Handle = IntPtr.Zero,
                    PagesCombined = UIntPtr.Zero,
                    Flags = 0
                };
                Marshal.StructureToPtr(info, ptr, false);
                if (NtSetSystemInformation(SystemCombinePhysicalMemoryInformation, ptr, (uint)size) != 0) return false;

                MEMORY_COMBINE_INFORMATION_EX result = (MEMORY_COMBINE_INFORMATION_EX)Marshal.PtrToStructure(ptr, typeof(MEMORY_COMBINE_INFORMATION_EX));
                combinedMB = (int)Math.Round((result.PagesCombined.ToUInt64() * 4096.0) / 1048576.0);
                return true;
            }
            catch { return false; }
            finally { Marshal.FreeHGlobal(ptr); }
        }
    }

}

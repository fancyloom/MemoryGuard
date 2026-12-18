using System;
using System.Runtime.InteropServices;
using System.Text;

namespace MemoryGuardApp
{
    // Immutable identity from the rank snapshot. Never resolve a later row by index or name.
    internal sealed class ProcessEntry
    {
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr process,out long start,out long exit,out long kernel,out long user);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process,int flags,StringBuilder name,ref int length);
        public readonly string Name, ImagePath;
        public readonly int Pid,MB;
        public readonly long Captured,Started;
        public ProcessEntry(string name,int pid,int mb,long captured,string path=null,long started=0)
        {
            Name=name;Pid=pid;MB=mb;Captured=captured;ImagePath=path;Started=started;
        }
        public static bool ReadIdentity(IntPtr process,out long start,out string path)
        {
            long exit,kernel,user;
            path=null;
            if(!GetProcessTimes(process,out start,out exit,out kernel,out user))return false;
            int size=512;
            var buffer=new StringBuilder(size);
            if(!QueryFullProcessImageName(process,0,buffer,ref size))
            {
                size=32768;
                buffer=new StringBuilder(size);
                if(!QueryFullProcessImageName(process,0,buffer,ref size))return false;
            }
            path=buffer.ToString();
            return true;
        }
        public ProcessEntry Identify()
        {
            IntPtr handle=NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION,false,Pid);
            if(handle==IntPtr.Zero)return this;
            try
            {
                long start;string path;
                if(!ReadIdentity(handle,out start,out path) || start>Captured)return this;
                return new ProcessEntry(Name,Pid,MB,Captured,path,start);
            }
            finally{NativeMethods.CloseHandle(handle);}
        }
    }
}

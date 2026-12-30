using System;
using System.Runtime.InteropServices;

namespace LumaDock
{
    internal static class ResidentMemory
    {
        const uint HardMax=4;
        // Leave room for the native recovery helper in a 100 MB combined
        // target. This limits resident pages, not allocations. No trim timer.
        internal const ulong Budget=90UL*1024*1024;
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool GetProcessWorkingSetSizeEx(IntPtr p,out UIntPtr min,out UIntPtr max,out uint flags);
        [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSizeEx(IntPtr p,UIntPtr min,UIntPtr max,uint flags);

        internal static bool Configure()
        {
            UIntPtr min,max;uint flags;
            var p=GetCurrentProcess();
            if(!GetProcessWorkingSetSizeEx(p,out min,out max,out flags) || min.ToUInt64()>Budget)return false;
            if((flags&HardMax)!=0 && max.ToUInt64()<=Budget)return true;
            return SetProcessWorkingSetSizeEx(p,min,new UIntPtr(Budget),HardMax);
        }
    }
}

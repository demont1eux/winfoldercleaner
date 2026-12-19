using System;
using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;

namespace WinFolderCleanerApp
{
    // v3.1: consumo mínimo. Quando a janela está minimizada ou escondida, os timers de tela deixam de redesenhar
    // e o Windows pode recolher a memória de trabalho do processo (a RAM volta quando a janela reabre).
    public static class Activity
    {
        static volatile bool active = true;
        public static bool Active { get { return active; } }

        [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);

        public static void Set(bool isActive)
        {
            if (active == isActive) return;
            active = isActive;
            if (!isActive) TrimMemory();
        }

        public static void TrimMemory()
        {
            try
            {
                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(2, GCCollectionMode.Forced, true);
                if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                    SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, (IntPtr)(-1), (IntPtr)(-1));
            }
            catch { }
        }
    }
}

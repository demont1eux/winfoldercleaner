using System;
using System.IO;
using System.Runtime.InteropServices;

namespace WinFolderCleanerApp
{
    // NVML (a mesma biblioteca de driver que o MSI Afterburner e o nvidia-smi usam): leitura direta, em microssegundos, de uso, temperatura,
    // clock, consumo, ventoinha e VRAM. Sem abrir processo e sem esperar: é o que dá a atualização em tempo real da HUD.
    // Se a placa não for NVIDIA ou o driver não trouxer o nvml.dll, Available = false e o programa usa o plano B (contadores do Windows).
    public static class Nvml
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryW(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr h, string name);

        [StructLayout(LayoutKind.Sequential)] struct Util { public uint Gpu, Memory; }
        [StructLayout(LayoutKind.Sequential)] struct Mem { public ulong Total, Free, Used; }

        delegate int FInit();
        delegate int FHandle(uint index, out IntPtr dev);
        delegate int FUint(IntPtr dev, out uint v);
        delegate int FTemp(IntPtr dev, int sensor, out uint v);
        delegate int FClock(IntPtr dev, int type, out uint v);
        delegate int FUtil(IntPtr dev, out Util u);
        delegate int FMem(IntPtr dev, out Mem m);

        static bool tried, ok;
        static IntPtr dev;
        static FTemp temp; static FClock clock; static FUtil util; static FMem mem; static FUint power, fan;
        static readonly object lk = new object();

        public class Reading
        {
            public double? UsePct, TempC, PowerW, FanPct; public int ClockMhz, MemClockMhz; public long MemUsed, MemTotal;
        }

        public static bool Available { get { Init(); return ok; } }

        static T Fn<T>(IntPtr lib, string name) where T : class
        {
            IntPtr p = GetProcAddress(lib, name);
            return p == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
        }

        static void Init()
        {
            lock (lk)
            {
                if (tried) return; tried = true;
                if (!Ctx.IsWindows) return;
                try
                {
                    string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
                    string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                    string[] cands = { Path.Combine(sys, "nvml.dll"), Path.Combine(pf, @"NVIDIA Corporation\NVSMI\nvml.dll") };
                    IntPtr lib = IntPtr.Zero;
                    foreach (string c in cands) { if (File.Exists(c)) { lib = LoadLibraryW(c); if (lib != IntPtr.Zero) break; } }
                    if (lib == IntPtr.Zero) return;
                    FInit init = Fn<FInit>(lib, "nvmlInit_v2");
                    FHandle byIdx = Fn<FHandle>(lib, "nvmlDeviceGetHandleByIndex_v2");
                    temp = Fn<FTemp>(lib, "nvmlDeviceGetTemperature"); clock = Fn<FClock>(lib, "nvmlDeviceGetClockInfo");
                    util = Fn<FUtil>(lib, "nvmlDeviceGetUtilizationRates"); mem = Fn<FMem>(lib, "nvmlDeviceGetMemoryInfo");
                    power = Fn<FUint>(lib, "nvmlDeviceGetPowerUsage"); fan = Fn<FUint>(lib, "nvmlDeviceGetFanSpeed");
                    if (init == null || byIdx == null || util == null) return;
                    if (init() != 0) return;
                    if (byIdx(0, out dev) != 0) return;
                    ok = true;
                }
                catch (Exception ex) { ok = false; Crash.Log("GPU", "NVML", ex); }
            }
        }

        // Leitura instantânea. Cada sensor que a placa não tiver fica null (nada é estimado).
        public static Reading Read()
        {
            Init();
            if (!ok) return null;
            try
            {
                Reading r = new Reading(); uint v; Util u; Mem m;
                if (util(dev, out u) == 0) r.UsePct = Math.Min(100, u.Gpu);
                if (temp != null && temp(dev, 0, out v) == 0 && v > 5 && v < 130) r.TempC = v;
                if (clock != null && clock(dev, 0, out v) == 0) r.ClockMhz = (int)v;
                if (clock != null && clock(dev, 2, out v) == 0) r.MemClockMhz = (int)v; // NVML_CLOCK_MEM = 2
                if (power != null && power(dev, out v) == 0) r.PowerW = v / 1000.0;
                if (fan != null && fan(dev, out v) == 0 && v <= 100) r.FanPct = v;
                if (mem != null && mem(dev, out m) == 0) { r.MemUsed = (long)m.Used; r.MemTotal = (long)m.Total; }
                return r;
            }
            catch (Exception ex) { ok = false; Crash.Log("GPU", "NVML.Read", ex); return null; }
        }
    }
}

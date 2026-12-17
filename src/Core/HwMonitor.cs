using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;

namespace WinFolderCleanerApp
{
    public class DiskTempInfo
    {
        public string Name = "";
        public double? TempC;
        public string Health = "Desconhecido";
    }

    public class HwSnapshot
    {
        public DateTime Time = DateTime.Now;
        public string CpuName = "", GpuName = "";
        public int CpuCores, CpuClockMhz, CpuMaxClockMhz;
        public double CpuUsagePct;
        public double? CpuTempC;

        public long RamTotalBytes, RamUsedBytes;
        public double RamUsagePct;

        public long VramTotalBytes, VramUsedBytes;
        public double? GpuUsagePct;
        public double? GpuTempC;

        public List<DiskTempInfo> Disks = new List<DiskTempInfo>();
        public List<string> Alerts = new List<string>();
    }

    // Monitoramento de hardware em tempo real usando apenas APIs nativas do Windows (PDH, WMI, Win32).
    // Quando um sensor (ex.: temperatura via ACPI/BIOS) não é exposto pelo fabricante, retorna null
    // em vez de inventar valores.
    public static class HwMonitor
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MEMORYSTATUSEX
        {
            public uint dwLength, dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }
        [DllImport("kernel32.dll")]
        static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lp);

        static PerformanceCounter cpuCounter;
        static bool cpuCounterInit;
        static string cachedCpuName = "", cachedGpuName = "";
        static int cachedCores, cachedMaxMhz;
        static long cachedVramTotal;
        static DateTime lastSlowPoll = DateTime.MinValue;
        static double? lastCpuTemp, lastGpuTemp;
        static int lastClockMhz;
        static List<DiskTempInfo> lastDisks = new List<DiskTempInfo>();

        static void InitStaticInfo()
        {
            if (cachedCpuName != "") return;
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, NumberOfCores, MaxClockSpeed FROM Win32_Processor"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        cachedCpuName = (o["Name"] ?? "CPU").ToString().Trim();
                        cachedCores = Convert.ToInt32(o["NumberOfCores"] ?? 0);
                        cachedMaxMhz = Convert.ToInt32(o["MaxClockSpeed"] ?? 0);
                        break;
                    }
                }
            }
            catch { cachedCpuName = "Processador"; }

            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, AdapterRAM FROM Win32_VideoController"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        string n = (o["Name"] ?? "").ToString().Trim();
                        if (n == "") continue;
                        long ram = 0;
                        try { ram = Convert.ToInt64(o["AdapterRAM"] ?? 0); } catch { }
                        if (cachedGpuName == "" || ram > cachedVramTotal)
                        {
                            cachedGpuName = n;
                            if (ram > 0) cachedVramTotal = ram;
                        }
                    }
                }
            }
            catch { cachedGpuName = "Placa de Vídeo"; }
        }

        static double ReadCpuUsage()
        {
            try
            {
                if (!cpuCounterInit)
                {
                    cpuCounterInit = true;
                    cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
                    cpuCounter.NextValue();
                    return 0;
                }
                if (cpuCounter != null) return Math.Max(0, Math.Min(100, cpuCounter.NextValue()));
            }
            catch { }
            return 0;
        }

        static double? ReadCpuTemp()
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"))
                {
                    double best = -1;
                    foreach (ManagementObject o in s.Get())
                    {
                        double k = Convert.ToDouble(o["CurrentTemperature"]);
                        double c = (k / 10.0) - 273.15;
                        if (c > 10 && c < 120 && c > best) best = c;
                    }
                    if (best > 0) return Math.Round(best, 1);
                }
            }
            catch { }
            return null;
        }

        static double? ReadNvidiaTemp()
        {
            try
            {
                string smi = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"NVIDIA Corporation\NVSMI\nvidia-smi.exe");
                if (!File.Exists(smi)) smi = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
                if (!File.Exists(smi)) return null;
                ProcessStartInfo si = new ProcessStartInfo(smi, "--query-gpu=temperature.gpu --format=csv,noheader,nounits");
                si.UseShellExecute = false; si.RedirectStandardOutput = true; si.CreateNoWindow = true;
                using (Process p = Process.Start(si))
                {
                    string outStr = p.StandardOutput.ReadToEnd().Trim();
                    p.WaitForExit(1500);
                    double t;
                    if (double.TryParse(outStr.Split('\n')[0].Trim(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out t))
                        if (t > 10 && t < 120) return t;
                }
            }
            catch { }
            return null;
        }

        static void ReadGpuMetrics(out double? usagePct, out long vramUsed)
        {
            usagePct = null; vramUsed = 0;
            try
            {
                if (PerformanceCounterCategory.Exists("GPU Adapter Memory"))
                {
                    PerformanceCounterCategory cat = new PerformanceCounterCategory("GPU Adapter Memory");
                    long sum = 0;
                    foreach (string inst in cat.GetInstanceNames())
                    {
                        try
                        {
                            using (PerformanceCounter pc = new PerformanceCounter("GPU Adapter Memory", "Dedicated Usage", inst, true))
                                sum += (long)pc.NextValue();
                        }
                        catch { }
                    }
                    vramUsed = sum;
                }
            }
            catch { }

            try
            {
                if (PerformanceCounterCategory.Exists("GPU Engine"))
                {
                    PerformanceCounterCategory cat = new PerformanceCounterCategory("GPU Engine");
                    double max3d = 0;
                    bool any = false;
                    foreach (string inst in cat.GetInstanceNames())
                    {
                        if (inst.IndexOf("engtype_3D", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        try
                        {
                            using (PerformanceCounter pc = new PerformanceCounter("GPU Engine", "Utilization Percentage", inst, true))
                            {
                                double v = pc.NextValue();
                                max3d += v;
                                any = true;
                            }
                        }
                        catch { }
                    }
                    if (any) usagePct = Math.Min(100, Math.Round(max3d, 1));
                }
            }
            catch { }
        }

        static List<DiskTempInfo> ReadDiskTemps()
        {
            List<DiskTempInfo> list = new List<DiskTempInfo>();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT FriendlyName, HealthStatus, Temperature FROM MSFT_PhysicalDisk"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        DiskTempInfo d = new DiskTempInfo();
                        d.Name = (o["FriendlyName"] ?? "Disco").ToString().Trim();
                        int hs = 0;
                        try { hs = Convert.ToInt32(o["HealthStatus"] ?? 0); } catch { }
                        d.Health = hs == 0 ? "Saudável" : (hs == 1 ? "Aviso" : (hs == 2 ? "Crítico" : "Desconhecido"));
                        object tObj = o["Temperature"];
                        if (tObj != null)
                        {
                            double raw = Convert.ToDouble(tObj);
                            double c = raw > 200 ? raw - 273.15 : raw;
                            if (c > 5 && c < 110) d.TempC = Math.Round(c, 1);
                        }
                        list.Add(d);
                    }
                }
            }
            catch { }

            if (list.Count > 0 && list.TrueForAll(x => !x.TempC.HasValue))
            {
                try
                {
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\WMI", "SELECT VendorSpecific FROM MSStorageDriver_ATAPISmartData"))
                    {
                        int idx = 0;
                        foreach (ManagementObject o in s.Get())
                        {
                            byte[] vs = o["VendorSpecific"] as byte[];
                            if (vs == null) continue;
                            for (int i = 2; i < vs.Length - 6; i += 12)
                            {
                                if (vs[i] == 194 || vs[i] == 190)
                                {
                                    int tc = vs[i + 5];
                                    if (tc > 10 && tc < 100 && idx < list.Count) { list[idx].TempC = tc; break; }
                                }
                            }
                            idx++;
                        }
                    }
                }
                catch { }
            }
            return list;
        }

        public static HwSnapshot Capture(bool fullRefresh)
        {
            InitStaticInfo();
            HwSnapshot snap = new HwSnapshot();
            snap.CpuName = cachedCpuName;
            snap.CpuCores = cachedCores;
            snap.CpuMaxClockMhz = cachedMaxMhz;
            snap.GpuName = cachedGpuName;
            snap.VramTotalBytes = cachedVramTotal;
            snap.CpuUsagePct = Math.Round(ReadCpuUsage(), 1);

            MEMORYSTATUSEX ms = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
            if (GlobalMemoryStatusEx(ref ms))
            {
                snap.RamTotalBytes = (long)ms.ullTotalPhys;
                snap.RamUsedBytes = (long)(ms.ullTotalPhys - ms.ullAvailPhys);
                snap.RamUsagePct = ms.dwMemoryLoad;
            }

            double? gpuUse; long vramUsed;
            ReadGpuMetrics(out gpuUse, out vramUsed);
            snap.GpuUsagePct = gpuUse;
            snap.VramUsedBytes = vramUsed;

            if (fullRefresh || (DateTime.Now - lastSlowPoll).TotalSeconds >= 3)
            {
                lastSlowPoll = DateTime.Now;
                lastCpuTemp = ReadCpuTemp();
                lastGpuTemp = ReadNvidiaTemp();
                lastDisks = ReadDiskTemps();
                try
                {
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT CurrentClockSpeed FROM Win32_Processor"))
                        foreach (ManagementObject o in s.Get()) { lastClockMhz = Convert.ToInt32(o["CurrentClockSpeed"] ?? 0); break; }
                }
                catch { }
            }

            snap.CpuTempC = lastCpuTemp;
            snap.GpuTempC = lastGpuTemp;
            snap.CpuClockMhz = lastClockMhz > 0 ? lastClockMhz : cachedMaxMhz;
            snap.Disks = lastDisks;

            // Diagnóstico automático de gargalos / temperaturas
            if (snap.CpuTempC.HasValue && snap.CpuTempC.Value >= 85)
                snap.Alerts.Add("Temperatura da CPU elevada (" + snap.CpuTempC.Value + " °C): verifique pasta térmica, poeira ou fluxo de ar.");
            if (snap.GpuTempC.HasValue && snap.GpuTempC.Value >= 85)
                snap.Alerts.Add("Temperatura da GPU elevada (" + snap.GpuTempC.Value + " °C): verifique curva de ventoinha e ventilação.");
            if (snap.RamUsagePct >= 88)
                snap.Alerts.Add("Uso de memória RAM muito alto (" + snap.RamUsagePct + "%): feche apps em segundo plano ou use o Modo Gamer.");
            if (snap.CpuUsagePct >= 90)
                snap.Alerts.Add("Uso de CPU acima de 90%: verifique processos pesados na aba Processos.");
            foreach (DiskTempInfo d in snap.Disks)
            {
                if (d.TempC.HasValue && d.TempC.Value >= 58)
                    snap.Alerts.Add("Disco '" + d.Name + "' quente (" + d.TempC.Value + " °C): SSDs NVMe podem sofrer thermal throttling.");
                if (d.Health != "Saudável" && d.Health != "Desconhecido")
                    snap.Alerts.Add("Disco '" + d.Name + "' reportou status '" + d.Health + "': faça backup dos seus dados!");
            }

            return snap;
        }
    }
}

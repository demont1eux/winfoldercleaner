using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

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
        public int CpuCores, CpuThreads, CpuClockMhz, CpuMaxClockMhz;
        public double CpuUsagePct;
        public double? CpuTempC;
        public string CpuTempSource = "";   // de onde veio a temperatura (vazio = indisponível)

        public long RamTotalBytes, RamUsedBytes;
        public double RamUsagePct;

        public long VramTotalBytes, VramUsedBytes;
        public double? GpuUsagePct;         // null = o Windows não expôs o contador (nunca 0 inventado)
        public double? GpuTempC;
        public string GpuTempSource = "";
        public int GpuClockMhz, GpuMemClockMhz;
        // detalhe opcional (HwMonitor.CollectDetail): vazio/null = não coletado ou sem sensor
        public double[] CoreUsage = new double[0];        // % por thread lógica
        public int[] CoreClockMhz = new int[0];           // MHz por thread lógica (base x % performance)
        public double?[] CoreTempC = new double?[0];      // por núcleo físico; só com LibreHardwareMonitor aberto
        public bool CpuTempApprox;                        // true = zona térmica ACPI (aproximada), não o sensor do núcleo
        public double? GpuPowerW, GpuFanPct, DiskActivityPct;
        public double NetDownBps = -1, NetUpBps = -1;     // -1 = ainda sem duas amostras

        public List<DiskTempInfo> Disks = new List<DiskTempInfo>();
        public List<string> Alerts = new List<string>();
    }

    // Situação de cada sensor: o diagnóstico de hardware mostra isso em vez de esconder o que não funciona.
    public class SensorStatus
    {
        public string Name = "", Value = "", Source = "", Note = "";
        public bool Available;
    }

    // Monitoramento de hardware em tempo real usando apenas APIs nativas do Windows (PDH, WMI, Win32, registro).
    // Quando um sensor (ex.: temperatura via ACPI/BIOS) não é exposto pelo fabricante, retorna null
    // em vez de inventar valores. Todo acesso passa por um lock: PerformanceCounter não é thread-safe e
    // o HUD, a aba Desempenho e os benchmarks leem ao mesmo tempo.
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

        static readonly object sync = new object();

        static PerformanceCounter cpuUse, cpuPerf, cpuBase;
        public static bool CollectDetail;                 // a HUD liga: por-núcleo, rede, atividade de disco
        static bool detailInit;
        static List<string> coreInst = new List<string>();
        static List<PerformanceCounter> coreUse = new List<PerformanceCounter>(), corePerf = new List<PerformanceCounter>(), coreFreq = new List<PerformanceCounter>();
        static PerformanceCounter diskAct;
        static long lastNetRx = -1, lastNetTx = -1; static DateTime lastNetAt;
        static double?[] lastCoreTemps = new double?[0];
        static double? lastGpuPower, lastGpuFan;
        static bool cpuInit, cpuUseIsUtility;
        static string cachedCpuName = "", cachedGpuName = "";
        static int cachedCores, cachedMaxMhz;
        static long cachedVramTotal;
        static bool staticInit;
        static DateTime lastSlowPoll = DateTime.MinValue;
        static double? lastCpuTemp, lastGpuTemp, lastSmiUse;
        static string lastCpuTempSrc = "", lastGpuTempSrc = "";
        static int lastClockMhz, lastGpuClockMhz;
        static long lastSmiMemUsed, lastSmiMemTotal;
        static List<DiskTempInfo> lastDisks = new List<DiskTempInfo>();

        // motivo pelo qual um sensor não respondeu (mostrado no diagnóstico)
        static readonly Dictionary<string, string> why = new Dictionary<string, string>();
        static void Why(string key, string msg) { lock (why) { why[key] = msg; } }
        static string GetWhy(string key) { lock (why) { string s; return why.TryGetValue(key, out s) ? s : ""; } }

        class Ctr { public PerformanceCounter C; public bool Primed; }
        static readonly Dictionary<string, Ctr> gpuEngine = new Dictionary<string, Ctr>();
        static readonly Dictionary<string, Ctr> gpuMem = new Dictionary<string, Ctr>();
        static DateTime lastGpuRefresh = DateTime.MinValue;
        static bool gpuEngineCat = true, gpuMemCat = true;
        static string smiPath;
        static bool smiSearched;

        public static bool IsElevated()
        {
            try { using (WindowsIdentity id = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator); }
            catch { return false; }
        }

        // ---------------------------------------------------------------- informações estáticas
        static long VramFromRegistry(string gpuName)
        {
            long best = 0;
            try
            {
                using (RegistryKey cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (cls == null) return 0;
                    foreach (string sub in cls.GetSubKeyNames())
                    {
                        if (sub.Length != 4) continue;
                        try
                        {
                            using (RegistryKey k = cls.OpenSubKey(sub))
                            {
                                if (k == null) continue;
                                string desc = (k.GetValue("DriverDesc") as string ?? "").Trim();
                                if (gpuName != "" && !string.Equals(desc, gpuName, StringComparison.OrdinalIgnoreCase)) continue;
                                object q = k.GetValue("HardwareInformation.qwMemorySize");
                                long v = 0;
                                if (q is long) v = (long)q;
                                else if (q is int) v = (uint)(int)q;
                                else if (q is byte[] && ((byte[])q).Length >= 8) v = BitConverter.ToInt64((byte[])q, 0);
                                if (v > best) best = v;
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return best;
        }

        static bool IsVirtualAdapter(string n)
        {
            string l = n.ToLowerInvariant();
            return l.Contains("basic render") || l.Contains("basic display") || l.Contains("remote display") || l.Contains("virtual") || l.Contains("parsec") || l.Contains("displaylink") || l.Contains("meta");
        }

        static void InitStaticInfo()
        {
            if (staticInit) return;
            staticInit = true;
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, NumberOfCores, MaxClockSpeed FROM Win32_Processor"))
                {
                    int cores = 0;
                    foreach (ManagementObject o in s.Get())
                    {
                        if (cachedCpuName == "") cachedCpuName = (o["Name"] ?? "CPU").ToString().Trim();
                        cores += Convert.ToInt32(o["NumberOfCores"] ?? 0);   // soma de todos os soquetes
                        if (cachedMaxMhz == 0) cachedMaxMhz = Convert.ToInt32(o["MaxClockSpeed"] ?? 0);
                    }
                    cachedCores = cores;
                }
            }
            catch (Exception ex) { Why("cpu.info", ex.Message); }
            if (cachedCpuName == "") cachedCpuName = "Processador";

            try
            {
                string bestName = ""; long bestVram = -1; bool bestVirtual = true;
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, AdapterRAM FROM Win32_VideoController"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        string n = (o["Name"] ?? "").ToString().Trim();
                        if (n == "") continue;
                        // Win32_VideoController.AdapterRAM é de 32 bits: placas com mais de 4 GB aparecem erradas.
                        // O registro guarda o valor de 64 bits (qwMemorySize).
                        long ram = VramFromRegistry(n);
                        if (ram <= 0) { try { ram = Convert.ToInt64(o["AdapterRAM"] ?? 0); } catch { } }
                        bool virt = IsVirtualAdapter(n);
                        if ((bestVirtual && !virt) || (virt == bestVirtual && ram > bestVram))
                        { bestName = n; bestVram = ram; bestVirtual = virt; }
                    }
                }
                cachedGpuName = bestName != "" ? bestName : "Placa de Vídeo";
                if (bestVram > 0) cachedVramTotal = bestVram;
            }
            catch (Exception ex) { cachedGpuName = "Placa de Vídeo"; Why("gpu.info", ex.Message); }
        }

        // ---------------------------------------------------------------- CPU
        static void InitCpuCounters()
        {
            if (cpuInit) return;
            cpuInit = true;
            try
            {
                // "% Processor Utility" é o que o Gerenciador de Tarefas mostra (considera boost); "Processor Time" é o fallback.
                if (PerformanceCounterCategory.Exists("Processor Information"))
                {
                    try { cpuUse = new PerformanceCounter("Processor Information", "% Processor Utility", "_Total", true); cpuUse.NextValue(); cpuUseIsUtility = true; }
                    catch { cpuUse = null; }
                    try { cpuPerf = new PerformanceCounter("Processor Information", "% Processor Performance", "_Total", true); cpuPerf.NextValue(); }
                    catch { cpuPerf = null; }
                    try { cpuBase = new PerformanceCounter("Processor Information", "Processor Frequency", "_Total", true); cpuBase.NextValue(); }
                    catch { cpuBase = null; }
                }
                if (cpuUse == null) { cpuUse = new PerformanceCounter("Processor", "% Processor Time", "_Total", true); cpuUse.NextValue(); cpuUseIsUtility = false; }
            }
            catch (Exception ex) { Why("cpu.use", ex.Message); cpuUse = null; }
        }

        static void InitDetail()
        {
            if (detailInit) return;
            detailInit = true;
            try
            {
                if (PerformanceCounterCategory.Exists("Processor Information"))
                {
                    PerformanceCounterCategory cat = new PerformanceCounterCategory("Processor Information");
                    coreInst = GpuCounters.CpuInstances(cat.GetInstanceNames());
                    foreach (string inst in coreInst)
                    {
                        PerformanceCounter u = null, pf = null, fr = null;
                        try { u = new PerformanceCounter("Processor Information", "% Processor Utility", inst, true); u.NextValue(); } catch { u = null; }
                        if (u == null) { try { u = new PerformanceCounter("Processor Information", "% Processor Time", inst, true); u.NextValue(); } catch { u = null; } }
                        try { pf = new PerformanceCounter("Processor Information", "% Processor Performance", inst, true); pf.NextValue(); } catch { pf = null; }
                        try { fr = new PerformanceCounter("Processor Information", "Processor Frequency", inst, true); fr.NextValue(); } catch { fr = null; }
                        coreUse.Add(u); corePerf.Add(pf); coreFreq.Add(fr);
                    }
                }
                else Why("cpu.cores", "Contadores \"Processor Information\" indisponíveis neste Windows.");
            }
            catch (Exception ex) { Why("cpu.cores", ex.Message); }
            try { diskAct = new PerformanceCounter("PhysicalDisk", "% Disk Time", "_Total", true); diskAct.NextValue(); } catch (Exception ex) { diskAct = null; Why("disk.act", ex.Message); }
        }

        static void ReadDetail(HwSnapshot snap)
        {
            InitDetail();
            int n = coreInst.Count;
            snap.CoreUsage = new double[n]; snap.CoreClockMhz = new int[n];
            for (int i = 0; i < n; i++)
            {
                try { if (coreUse[i] != null) snap.CoreUsage[i] = Math.Round(Math.Max(0, Math.Min(100, coreUse[i].NextValue())), 1); } catch { }
                try { if (corePerf[i] != null && coreFreq[i] != null) { double pf = corePerf[i].NextValue(), fr = coreFreq[i].NextValue(); if (pf > 0 && fr > 0) snap.CoreClockMhz[i] = (int)Math.Round(fr * pf / 100.0); } } catch { }
            }
            snap.CoreTempC = lastCoreTemps;
            snap.GpuPowerW = lastGpuPower; snap.GpuFanPct = lastGpuFan;
            try { if (diskAct != null) snap.DiskActivityPct = Math.Round(Math.Max(0, Math.Min(100, diskAct.NextValue())), 0); } catch { }
            // rede: bytes das interfaces ativas (sem loopback/túnel) entre duas leituras
            try
            {
                long rx = 0, tx = 0;
                foreach (System.Net.NetworkInformation.NetworkInterface ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Tunnel) continue;
                    System.Net.NetworkInformation.IPv4InterfaceStatistics st = ni.GetIPv4Statistics();
                    rx += st.BytesReceived; tx += st.BytesSent;
                }
                DateTime now = DateTime.Now;
                if (lastNetRx >= 0 && rx >= lastNetRx && tx >= lastNetTx)
                {
                    double sec = (now - lastNetAt).TotalSeconds;
                    if (sec > 0.05) { snap.NetDownBps = (rx - lastNetRx) / sec; snap.NetUpBps = (tx - lastNetTx) / sec; }
                }
                lastNetRx = rx; lastNetTx = tx; lastNetAt = now;
            }
            catch (Exception ex) { Why("net", ex.Message); }
        }

        static double ReadCpuUsage()
        {
            try { if (cpuUse != null) return Math.Max(0, Math.Min(100, cpuUse.NextValue())); } catch (Exception ex) { Why("cpu.use", ex.Message); }
            return 0;
        }

        // Clock real = frequência base × % Processor Performance. O CurrentClockSpeed do WMI costuma ficar parado no clock base.
        static int ReadCpuClock()
        {
            try
            {
                if (cpuPerf != null && cpuBase != null)
                {
                    double perf = cpuPerf.NextValue(), baseMhz = cpuBase.NextValue();
                    if (perf > 0 && baseMhz > 0) return (int)Math.Round(baseMhz * perf / 100.0);
                }
            }
            catch (Exception ex) { Why("cpu.clock", ex.Message); }
            return 0;
        }

        // Sensores expostos pelo LibreHardwareMonitor / OpenHardwareMonitor (se o usuário os executa): é a única via
        // sem driver de kernel próprio para ler o sensor de pacote da CPU em PCs onde o ACPI não o expõe.
        static List<KeyValuePair<string, double>> ReadExternalSensors(string parentContains, string sensorType, out string source)
        {
            List<KeyValuePair<string, double>> list = new List<KeyValuePair<string, double>>();
            source = "";
            foreach (string ns in new string[] { @"root\LibreHardwareMonitor", @"root\OpenHardwareMonitor" })
            {
                try
                {
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher(ns, "SELECT Name, Value, Identifier, SensorType FROM Sensor WHERE SensorType='" + sensorType + "'"))
                    {
                        foreach (ManagementObject o in s.Get())
                        {
                            string id = (o["Identifier"] ?? "").ToString().ToLowerInvariant();
                            if (parentContains != "" && !parentContains.Split('|').Any(p => id.Contains(p))) continue;
                            if (o["Value"] == null) continue;
                            list.Add(new KeyValuePair<string, double>((o["Name"] ?? "").ToString(), Convert.ToDouble(o["Value"])));
                        }
                    }
                    if (list.Count > 0) { source = ns.EndsWith("LibreHardwareMonitor") ? "LibreHardwareMonitor" : "OpenHardwareMonitor"; return list; }
                }
                catch { }
            }
            return list;
        }

        static void ReadCpuTemp(out double? temp, out string src)
        {
            temp = null; src = "";
            string s1;
            List<KeyValuePair<string, double>> ext = ReadExternalSensors("/intelcpu/|/amdcpu/|/cpu/", "Temperature", out s1);
            double? p = GpuCounters.PickCpuTemp(ext);
            if (p.HasValue) { temp = Math.Round(p.Value, 1); src = s1; return; }
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"))
                {
                    double best = -1;
                    foreach (ManagementObject o in s.Get())
                    {
                        double c = (Convert.ToDouble(o["CurrentTemperature"]) / 10.0) - 273.15;
                        if (c > 10 && c < 120 && c > best) best = c;
                    }
                    if (best > 0) { temp = Math.Round(best, 1); src = "ACPI (zona térmica da placa-mãe)"; return; }
                    Why("cpu.temp", "O BIOS não expõe zonas térmicas ACPI neste PC.");
                }
            }
            catch (ManagementException ex) { Why("cpu.temp", ex.ErrorCode == ManagementStatus.AccessDenied || ex.ErrorCode == ManagementStatus.NotSupported || ex.ErrorCode == ManagementStatus.InvalidClass ? "Requer administrador ou o BIOS não expõe o sensor ACPI. Para ler o sensor do pacote da CPU, abra o LibreHardwareMonitor." : ex.Message); }
            catch (Exception ex) { Why("cpu.temp", ex.Message); }

            // Fallback sem admin em alguns PCs: Win32_PerfFormattedData_Counters_ThermalZoneInformation (Kelvin)
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\CIMV2", "SELECT HighPrecisionTemperature, Temperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation"))
                {
                    double best = -1;
                    foreach (ManagementObject o in s.Get())
                    {
                        double c = -1;
                        object hp = o["HighPrecisionTemperature"];
                        if (hp != null)
                        {
                            double raw = Convert.ToDouble(hp);
                            if (raw > 2000) c = (raw / 10.0) - 273.15;
                        }
                        if (c <= 10 || c >= 120)
                        {
                            object tp = o["Temperature"];
                            if (tp != null)
                            {
                                double raw = Convert.ToDouble(tp);
                                c = raw > 1000 ? (raw / 10.0) - 273.15 : (raw > 200 ? raw - 273.15 : raw);
                            }
                        }
                        if (c > 10 && c < 120 && c > best) best = c;
                    }
                    if (best > 0) { temp = Math.Round(best, 1); src = "ACPI (ThermalZone)"; return; }
                }
            }
            catch { }
        }

        // ---------------------------------------------------------------- GPU
        static string FindSmi()
        {
            if (smiSearched) return smiPath;
            smiSearched = true;
            try
            {
                string a = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"NVIDIA Corporation\NVSMI\nvidia-smi.exe");
                string b = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
                smiPath = File.Exists(a) ? a : (File.Exists(b) ? b : null);
            }
            catch { smiPath = null; }
            return smiPath;
        }

        static GpuCounters.SmiReading ReadNvidiaSmi()
        {
            string smi = FindSmi();
            if (smi == null) { Why("gpu.smi", "nvidia-smi não encontrado (placa não-NVIDIA ou driver sem NVSMI)."); return null; }
            try
            {
                ProcessStartInfo si = new ProcessStartInfo(smi, "--query-gpu=temperature.gpu,clocks.gr,utilization.gpu,memory.used,memory.total,power.draw,fan.speed --format=csv,noheader,nounits");
                si.UseShellExecute = false; si.RedirectStandardOutput = true; si.CreateNoWindow = true;
                using (Process p = Process.Start(si))
                {
                    // leitura assíncrona + timeout: antes um nvidia-smi travado congelava o monitor inteiro
                    Task<string> rd = p.StandardOutput.ReadToEndAsync();
                    if (!rd.Wait(2500)) { try { p.Kill(); } catch { } Why("gpu.smi", "nvidia-smi não respondeu em 2,5 s."); return null; }
                    p.WaitForExit(500);
                    GpuCounters.SmiReading r = GpuCounters.ParseSmi(rd.Result.Trim());
                    if (!r.TempC.HasValue && r.ClockMhz == 0 && !r.UsePct.HasValue) { Why("gpu.smi", "nvidia-smi respondeu sem dados legíveis."); return null; }
                    return r;
                }
            }
            catch (Exception ex) { Why("gpu.smi", ex.Message); return null; }
        }

        static void RefreshGpuCounters()
        {
            if ((DateTime.Now - lastGpuRefresh).TotalSeconds < 2) return;   // v3.1: processo novo de jogo aparece em até 2 s (era 5)
            lastGpuRefresh = DateTime.Now;
            try
            {
                if (gpuEngineCat && !PerformanceCounterCategory.Exists("GPU Engine")) { gpuEngineCat = false; Why("gpu.use", "Contador \"GPU Engine\" ausente (requer Windows 10 1709+ e driver WDDM 2.x)."); }
                if (gpuMemCat && !PerformanceCounterCategory.Exists("GPU Adapter Memory")) { gpuMemCat = false; Why("gpu.vram", "Contador \"GPU Adapter Memory\" ausente."); }
            }
            catch (Exception ex) { gpuEngineCat = gpuMemCat = false; Why("gpu.use", ex.Message); return; }

            if (gpuEngineCat) SyncCounters(gpuEngine, "GPU Engine", "Utilization Percentage", delegate(string inst) { return GpuCounters.IsLoadEngine(GpuCounters.EngineType(inst)); });
            if (gpuMemCat) SyncCounters(gpuMem, "GPU Adapter Memory", "Dedicated Usage", null);
        }

        // Mantém UM PerformanceCounter por instância durante toda a execução. O código antigo criava contadores novos a cada
        // leitura; como "Utilization Percentage" é uma taxa, a primeira leitura de um contador novo é sempre 0 (GPU% travada em 0).
        static void SyncCounters(Dictionary<string, Ctr> map, string category, string counter, Func<string, bool> filter)
        {
            try
            {
                string[] names = new PerformanceCounterCategory(category).GetInstanceNames();
                HashSet<string> alive = new HashSet<string>(names);
                foreach (string gone in map.Keys.Where(k => !alive.Contains(k)).ToList())
                {
                    try { map[gone].C.Dispose(); } catch { }
                    map.Remove(gone);
                }
                foreach (string inst in names)
                {
                    if (map.ContainsKey(inst) || (filter != null && !filter(inst))) continue;
                    try
                    {
                        PerformanceCounter pc = new PerformanceCounter(category, counter, inst, true);
                        pc.NextValue(); // amostra de referência; a próxima leitura já é válida
                        map[inst] = new Ctr { C = pc, Primed = true };
                    }
                    catch { }
                }
            }
            catch (Exception ex) { Why(category == "GPU Engine" ? "gpu.use" : "gpu.vram", ex.Message); }
        }

        static void ReadGpuMetrics(out double? usagePct, out long vramUsed)
        {
            usagePct = null; vramUsed = 0;
            RefreshGpuCounters();

            Dictionary<string, long> memByLuid = new Dictionary<string, long>();
            foreach (KeyValuePair<string, Ctr> kv in gpuMem.ToList())
            {
                try
                {
                    long v = (long)kv.Value.C.NextValue();
                    string luid = GpuCounters.Luid(kv.Key);
                    long cur; memByLuid.TryGetValue(luid, out cur); memByLuid[luid] = cur + v;
                }
                catch { }
            }

            List<KeyValuePair<string, double>> samples = new List<KeyValuePair<string, double>>();
            foreach (KeyValuePair<string, Ctr> kv in gpuEngine.ToList())
            {
                try { samples.Add(new KeyValuePair<string, double>(kv.Key, kv.Value.C.NextValue())); } catch { }
            }
            Dictionary<string, double> useByLuid = GpuCounters.UsageByAdapter(samples);

            string luidPick = GpuCounters.PickAdapter(memByLuid, useByLuid);
            if (luidPick != "")
            {
                long m; if (memByLuid.TryGetValue(luidPick, out m)) vramUsed = m;
                double u; if (useByLuid.TryGetValue(luidPick, out u)) usagePct = Math.Round(u, 1);
            }
            // Só afirma 0% quando o contador existe e foi amostrado; sem amostras = null (N/D).
            if (!usagePct.HasValue && samples.Count > 0 && luidPick != "") usagePct = 0;
        }

        // ---------------------------------------------------------------- discos
        static List<DiskTempInfo> ReadDiskTemps()
        {
            List<DiskTempInfo> list = new List<DiskTempInfo>();
            try
            {
                ManagementScope scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
                scope.Connect();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM MSFT_PhysicalDisk")))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        DiskTempInfo d = new DiskTempInfo();
                        d.Name = (o["FriendlyName"] ?? "Disco").ToString().Trim();
                        int hs = 5;
                        try { hs = Convert.ToInt32(o["HealthStatus"] ?? 5); } catch { }
                        d.Health = hs == 0 ? "Saudável" : (hs == 1 ? "Aviso" : (hs == 2 ? "Crítico" : "Desconhecido"));
                        // MSFT_PhysicalDisk NÃO tem propriedade de temperatura (a consulta antiga falhava e zerava a lista inteira).
                        // A temperatura vem de MSFT_StorageReliabilityCounter, associada ao disco.
                        try
                        {
                            foreach (ManagementObject rc in o.GetRelated("MSFT_StorageReliabilityCounter"))
                            {
                                object t = rc["Temperature"];
                                if (t != null)
                                {
                                    double c = Convert.ToDouble(t);
                                    if (c > 5 && c < 110) d.TempC = Math.Round(c, 1);
                                }
                                break;
                            }
                        }
                        catch (Exception ex) { Why("disk.temp", ex.Message); }
                        list.Add(d);
                    }
                }
                if (list.Count > 0 && list.All(x => !x.TempC.HasValue)) Why("disk.temp", "Os discos não reportam temperatura via Windows (comum em USB/RAID/alguns NVMe).");
            }
            catch (Exception ex) { Why("disk.temp", ex.Message); }
            return list;
        }

        // ---------------------------------------------------------------- leituras lentas (thread própria)
        static Thread slowThread;
        static DateTime lastDiskPoll = DateTime.MinValue;
        static DateTime lastCaptureUtc = DateTime.MinValue;

        static void EnsureSlowThread()
        {
            if (slowThread != null) return;
            slowThread = new Thread(delegate()
            {
                while (true)
                {
                    try
                    {
                        if ((DateTime.UtcNow - lastCaptureUtc).TotalSeconds <= 6) SlowPoll(false);
                    }
                    catch (Exception ex) { Crash.Log("HW", "SlowPoll", ex); }
                    Thread.Sleep(1500);
                }
            }) { IsBackground = true, Name = "WFC-HW-slow" };
            slowThread.Start();
        }

        // Os valores novos são montados em variáveis locais e só então publicados: antes eram zerados no começo da leitura
        // e a HUD piscava "N/D" no meio do ciclo.
        static void SlowPoll(bool forceDisks)
        {
            double? cpuT; string cpuSrc; ReadCpuTemp(out cpuT, out cpuSrc);
            double?[] coreT = null;
            if (CollectDetail)
            {
                string cs; List<KeyValuePair<string, double>> ct = ReadExternalSensors("/intelcpu/|/amdcpu/|/cpu/", "Temperature", out cs);
                int maxIdx = 0; foreach (KeyValuePair<string, double> kv in ct) maxIdx = Math.Max(maxIdx, GpuCounters.CoreTempIndex(kv.Key));
                double?[] arr = new double?[maxIdx];
                foreach (KeyValuePair<string, double> kv in ct) { int ix = GpuCounters.CoreTempIndex(kv.Key); if (ix > 0 && kv.Value > 5 && kv.Value < 125) arr[ix - 1] = Math.Round(kv.Value, 1); }
                coreT = arr;
                if (arr.Length == 0) Why("cpu.coretemp", "Temperatura por núcleo exige o LibreHardwareMonitor (ou OpenHardwareMonitor) aberto; o Windows não expõe esse sensor sozinho.");
            }
            if (lastClockMhz <= 0)
            {
                try
                {
                    using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT CurrentClockSpeed FROM Win32_Processor"))
                        foreach (ManagementObject o in s.Get()) { lastClockMhz = Convert.ToInt32(o["CurrentClockSpeed"] ?? 0); break; }
                }
                catch { }
            }
            double? gPower = null, gFan = null, gTemp = null, sUse = null; string gSrc = ""; int gClk = 0; long sMemU = 0, sMemT = 0;
            if (!Nvml.Available)
            {
                GpuCounters.SmiReading smi = ReadNvidiaSmi();
                if (smi != null)
                {
                    gTemp = smi.TempC; if (smi.TempC.HasValue) gSrc = "nvidia-smi";
                    gPower = smi.PowerW; gFan = smi.FanPct; gClk = smi.ClockMhz; sUse = smi.UsePct; sMemU = smi.MemUsedBytes; sMemT = smi.MemTotalBytes;
                    if (sMemT > 0 && cachedVramTotal < sMemT) cachedVramTotal = sMemT;
                }
            }
            if (!gTemp.HasValue && !Nvml.Available)
            {
                string src;
                List<KeyValuePair<string, double>> g = ReadExternalSensors("/gpu", "Temperature", out src);
                double? gt = GpuCounters.PickCpuTemp(g);
                if (gt.HasValue) { gTemp = Math.Round(gt.Value, 1); gSrc = src; }
            }
            List<DiskTempInfo> disks = null;
            if (forceDisks || (DateTime.Now - lastDiskPoll).TotalSeconds >= 20) { disks = ReadDiskTemps(); lastDiskPoll = DateTime.Now; }   // temperatura de disco muda devagar

            lastCpuTemp = cpuT; lastCpuTempSrc = cpuSrc;
            if (coreT != null) lastCoreTemps = coreT;
            lastGpuPower = gPower; lastGpuFan = gFan; lastGpuTemp = gTemp; lastGpuTempSrc = gSrc; lastGpuClockMhz = gClk; lastSmiUse = sUse; lastSmiMemUsed = sMemU; lastSmiMemTotal = sMemT;
            if (disks != null) lastDisks = disks;
        }

        // ---------------------------------------------------------------- captura
        public static HwSnapshot Capture(bool fullRefresh)
        {
            lock (sync)
            {
                lastCaptureUtc = DateTime.UtcNow;
                InitStaticInfo();
                InitCpuCounters();
                HwSnapshot snap = new HwSnapshot();
                snap.CpuName = cachedCpuName;
                snap.CpuCores = cachedCores;
                snap.CpuThreads = Environment.ProcessorCount;
                snap.CpuMaxClockMhz = cachedMaxMhz;
                snap.GpuName = cachedGpuName;
                snap.VramTotalBytes = cachedVramTotal;
                snap.CpuUsagePct = Math.Round(ReadCpuUsage(), 1);

                try
                {
                    MEMORYSTATUSEX ms = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
                    if (GlobalMemoryStatusEx(ref ms))
                    {
                        snap.RamTotalBytes = (long)ms.ullTotalPhys;
                        snap.RamUsedBytes = (long)(ms.ullTotalPhys - ms.ullAvailPhys);
                        snap.RamUsagePct = ms.dwMemoryLoad;
                    }
                }
                catch (Exception ex) { Why("ram", ex.Message); }   // fora do Windows (testes/CI) a API não existe

                // v3.1: NVIDIA lê direto do driver (NVML, como o MSI Afterburner): instantâneo, sem abrir processo.
                // Outras placas usam os contadores do Windows. As leituras lentas (sensores WMI, discos, nvidia-smi) rodam em outra thread
                // e só deixam valores prontos aqui, então nada disso atrasa o ciclo rápido da HUD.
                Nvml.Reading nv = Nvml.Read();
                double? gpuUse = null; long vramUsed = 0;
                if (nv != null) { gpuUse = nv.UsePct; vramUsed = nv.MemUsed; if (nv.MemTotal > cachedVramTotal) cachedVramTotal = nv.MemTotal; }
                else ReadGpuMetrics(out gpuUse, out vramUsed);
                snap.GpuUsagePct = gpuUse;
                snap.VramUsedBytes = vramUsed;
                lastClockMhz = ReadCpuClock();
                if (fullRefresh) SlowPoll(true); else EnsureSlowThread();

                snap.CpuTempC = lastCpuTemp; snap.CpuTempSource = lastCpuTempSrc;
                snap.CpuTempApprox = lastCpuTemp.HasValue && lastCpuTempSrc.StartsWith("ACPI");
                if (CollectDetail) ReadDetail(snap);
                snap.GpuTempC = lastGpuTemp; snap.GpuTempSource = lastGpuTempSrc;
                snap.GpuClockMhz = lastGpuClockMhz;
                if (nv != null)
                {
                    if (nv.TempC.HasValue) { snap.GpuTempC = nv.TempC; snap.GpuTempSource = "NVML (driver NVIDIA)"; }
                    if (nv.ClockMhz > 0) snap.GpuClockMhz = nv.ClockMhz;
                    if (nv.MemClockMhz > 0) snap.GpuMemClockMhz = nv.MemClockMhz;
                    if (nv.PowerW.HasValue) snap.GpuPowerW = nv.PowerW;
                    if (nv.FanPct.HasValue) snap.GpuFanPct = nv.FanPct;
                }
                if (!snap.GpuUsagePct.HasValue && lastSmiUse.HasValue) snap.GpuUsagePct = lastSmiUse;
                if (snap.VramUsedBytes <= 0 && lastSmiMemUsed > 0) snap.VramUsedBytes = lastSmiMemUsed;
                snap.VramTotalBytes = cachedVramTotal;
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

        // ---------------------------------------------------------------- diagnóstico de hardware
        // Relata, sensor por sensor, o que está disponível, de onde vem o valor e — quando não está — o motivo real.
        public static List<SensorStatus> Diagnose()
        {
            HwSnapshot s = Capture(true);
            Thread.Sleep(1200);          // contadores de taxa precisam de duas amostras
            s = Capture(true);
            List<SensorStatus> r = new List<SensorStatus>();
            string adm = IsElevated() ? "executando como administrador" : "sem privilégio de administrador";

            r.Add(new SensorStatus { Name = "Processador", Available = s.CpuName != "", Value = s.CpuName + " · " + s.CpuCores + " núcleos / " + s.CpuThreads + " threads", Source = "WMI Win32_Processor", Note = GetWhy("cpu.info") });
            r.Add(new SensorStatus { Name = "Uso da CPU", Available = cpuUse != null, Value = cpuUse != null ? s.CpuUsagePct.ToString("0.0") + "%" : "", Source = cpuUseIsUtility ? "PDH Processor Information\\% Processor Utility (igual ao Gerenciador de Tarefas)" : "PDH Processor\\% Processor Time", Note = GetWhy("cpu.use") });
            r.Add(new SensorStatus { Name = "Clock da CPU", Available = cpuPerf != null && cpuBase != null, Value = s.CpuClockMhz > 0 ? s.CpuClockMhz + " MHz" : "", Source = cpuPerf != null ? "PDH (frequência base × % Performance)" : "WMI CurrentClockSpeed (costuma ficar no clock base)", Note = cpuPerf == null ? "Contadores \"Processor Information\" indisponíveis: o clock mostrado pode não refletir o boost. " + GetWhy("cpu.clock") : "" });
            r.Add(new SensorStatus { Name = "Temperatura da CPU", Available = s.CpuTempC.HasValue, Value = s.CpuTempC.HasValue ? s.CpuTempC.Value + " °C" : "", Source = s.CpuTempSource, Note = s.CpuTempC.HasValue ? (s.CpuTempSource.StartsWith("ACPI") ? "Zona térmica ACPI não é necessariamente o sensor do núcleo da CPU." : "") : GetWhy("cpu.temp") + " (" + adm + ")" });
            r.Add(new SensorStatus { Name = "Memória RAM", Available = s.RamTotalBytes > 0, Value = Fmt.Size(s.RamUsedBytes) + " / " + Fmt.Size(s.RamTotalBytes) + " (" + s.RamUsagePct + "%)", Source = "Win32 GlobalMemoryStatusEx" });
            r.Add(new SensorStatus { Name = "GPU", Available = s.GpuName != "", Value = s.GpuName, Source = "WMI Win32_VideoController", Note = GetWhy("gpu.info") });
            r.Add(new SensorStatus { Name = "VRAM total", Available = s.VramTotalBytes > 0, Value = s.VramTotalBytes > 0 ? Fmt.Size(s.VramTotalBytes) : "", Source = "Registro (qwMemorySize, 64 bits) / nvidia-smi", Note = s.VramTotalBytes > 0 ? "" : "Driver não informa a memória dedicada." });
            r.Add(new SensorStatus { Name = "Uso da GPU", Available = s.GpuUsagePct.HasValue, Value = s.GpuUsagePct.HasValue ? s.GpuUsagePct.Value.ToString("0.0") + "%" : "", Source = gpuEngineCat && gpuEngine.Count > 0 ? "PDH GPU Engine (3D + Compute, " + gpuEngine.Count + " instâncias)" : "nvidia-smi", Note = s.GpuUsagePct.HasValue ? "" : GetWhy("gpu.use") + " " + GetWhy("gpu.smi") });
            r.Add(new SensorStatus { Name = "VRAM em uso", Available = s.VramUsedBytes > 0, Value = s.VramUsedBytes > 0 ? Fmt.Size(s.VramUsedBytes) : "", Source = "PDH GPU Adapter Memory (adaptador principal)", Note = GetWhy("gpu.vram") });
            r.Add(new SensorStatus { Name = "Temperatura da GPU", Available = s.GpuTempC.HasValue, Value = s.GpuTempC.HasValue ? s.GpuTempC.Value + " °C" : "", Source = s.GpuTempSource, Note = s.GpuTempC.HasValue ? "" : "Sem leitura: " + GetWhy("gpu.smi") + " Placas AMD/Intel exigem LibreHardwareMonitor aberto." });
            r.Add(new SensorStatus { Name = "Clock da GPU", Available = s.GpuClockMhz > 0, Value = s.GpuClockMhz > 0 ? s.GpuClockMhz + " MHz" : "", Source = "nvidia-smi", Note = s.GpuClockMhz > 0 ? "" : GetWhy("gpu.smi") });
            foreach (DiskTempInfo d in s.Disks)
                r.Add(new SensorStatus { Name = "Disco: " + d.Name, Available = d.TempC.HasValue, Value = d.Health + (d.TempC.HasValue ? " · " + d.TempC.Value + " °C" : ""), Source = "WMI MSFT_PhysicalDisk + MSFT_StorageReliabilityCounter", Note = d.TempC.HasValue ? "" : GetWhy("disk.temp") });
            if (s.Disks.Count == 0) r.Add(new SensorStatus { Name = "Discos", Available = false, Source = "WMI Storage", Note = GetWhy("disk.temp") });
            return r;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace WinFolderCleanerApp
{
    // Lógica pura (sem APIs do Windows) para interpretar os contadores PDH "GPU Engine" e "GPU Adapter Memory".
    // Fica separada do HwMonitor para poder ser testada com nomes de instância reais.
    //
    // Formato real das instâncias:
    //   GPU Engine:         pid_4312_luid_0x00000000_0x0000F4B2_phys_0_eng_0_engtype_3D
    //   GPU Adapter Memory: luid_0x00000000_0x0000F4B2_phys_0
    public static class GpuCounters
    {
        static readonly Regex LuidRx = new Regex(@"luid_(0x[0-9a-fA-F]+_0x[0-9a-fA-F]+)", RegexOptions.Compiled);
        static readonly Regex EngRx = new Regex(@"engtype_([A-Za-z0-9]+)", RegexOptions.Compiled);

        public static string Luid(string instance)
        {
            if (string.IsNullOrEmpty(instance)) return "";
            Match m = LuidRx.Match(instance);
            return m.Success ? m.Groups[1].Value.ToLowerInvariant() : "";
        }

        public static string EngineType(string instance)
        {
            if (string.IsNullOrEmpty(instance)) return "";
            Match m = EngRx.Match(instance);
            return m.Success ? m.Groups[1].Value : "";
        }

        // Engines que representam carga "de jogo": 3D e Compute. Copy, VideoDecode etc. não contam como uso da GPU.
        public static bool IsLoadEngine(string engType)
        {
            return string.Equals(engType, "3D", StringComparison.OrdinalIgnoreCase) || string.Equals(engType, "Compute", StringComparison.OrdinalIgnoreCase)
                || (engType != null && engType.StartsWith("Compute", StringComparison.OrdinalIgnoreCase));
        }

        // Igual ao Gerenciador de Tarefas: soma os processos por (adaptador, tipo de engine) e usa o MAIOR tipo.
        // Retorna o uso por adaptador (LUID). Valores acima de 100 (ruído de amostragem) são limitados a 100.
        public static Dictionary<string, double> UsageByAdapter(IEnumerable<KeyValuePair<string, double>> samples)
        {
            Dictionary<string, double> perType = new Dictionary<string, double>();
            foreach (KeyValuePair<string, double> kv in samples)
            {
                string et = EngineType(kv.Key);
                if (!IsLoadEngine(et)) continue;
                string luid = Luid(kv.Key);
                if (luid == "") continue;
                string key = luid + "|" + et.ToLowerInvariant();
                double cur; perType.TryGetValue(key, out cur);
                perType[key] = cur + Math.Max(0, kv.Value);
            }
            Dictionary<string, double> res = new Dictionary<string, double>();
            foreach (KeyValuePair<string, double> kv in perType)
            {
                string luid = kv.Key.Substring(0, kv.Key.IndexOf('|'));
                double v = Math.Min(100.0, kv.Value);
                double cur;
                if (!res.TryGetValue(luid, out cur) || v > cur) res[luid] = v;
            }
            return res;
        }

        // Escolhe o adaptador "principal" (placa dedicada): o que tem mais memória dedicada em uso.
        // Em notebooks com iGPU + dGPU isso evita misturar os dois nos números do HUD.
        public static string PickAdapter(IDictionary<string, long> dedicatedUsageByLuid, IDictionary<string, double> usageByLuid)
        {
            string best = ""; long bestMem = -1; double bestUse = -1;
            HashSet<string> all = new HashSet<string>(dedicatedUsageByLuid.Keys);
            foreach (string k in usageByLuid.Keys) all.Add(k);
            foreach (string luid in all)
            {
                long mem; dedicatedUsageByLuid.TryGetValue(luid, out mem);
                double use; usageByLuid.TryGetValue(luid, out use);
                if (mem > bestMem || (mem == bestMem && use > bestUse)) { best = luid; bestMem = mem; bestUse = use; }
            }
            return best;
        }

        // nvidia-smi --format=csv,noheader,nounits  ->  temperatura, clock, uso, memória usada/total (MiB)
        public class SmiReading
        {
            public double? TempC, UsePct, PowerW, FanPct; public int ClockMhz; public long MemUsedBytes, MemTotalBytes;
        }

        public static SmiReading ParseSmi(string output)
        {
            SmiReading r = new SmiReading();
            if (string.IsNullOrEmpty(output)) return r;
            string first = output.Replace("\r", "").Split('\n')[0];
            string[] p = first.Split(',');
            System.Globalization.NumberStyles ns = System.Globalization.NumberStyles.Float;
            System.Globalization.CultureInfo ci = System.Globalization.CultureInfo.InvariantCulture;
            double t, u, mu, mt; int clk;
            if (p.Length > 0 && double.TryParse(p[0].Trim(), ns, ci, out t) && t > 10 && t < 120) r.TempC = t;
            if (p.Length > 1 && int.TryParse(p[1].Trim(), out clk) && clk > 0) r.ClockMhz = clk;
            if (p.Length > 2 && double.TryParse(p[2].Trim(), ns, ci, out u) && u >= 0 && u <= 100) r.UsePct = u;
            if (p.Length > 3 && double.TryParse(p[3].Trim(), ns, ci, out mu) && mu >= 0) r.MemUsedBytes = (long)(mu * 1048576.0);
            if (p.Length > 4 && double.TryParse(p[4].Trim(), ns, ci, out mt) && mt > 0) r.MemTotalBytes = (long)(mt * 1048576.0);
            double pw, fan;   // "[N/A]" (placas sem sensor) não é número e fica null
            if (p.Length > 5 && double.TryParse(p[5].Trim(), ns, ci, out pw) && pw >= 0 && pw < 1500) r.PowerW = pw;
            if (p.Length > 6 && double.TryParse(p[6].Trim(), ns, ci, out fan) && fan >= 0 && fan <= 100) r.FanPct = fan;
            return r;
        }

        // Instâncias de "Processor Information": "0,3" = grupo 0, thread lógica 3. "_Total" e "0,_Total" são agregados e saem.
        public static List<string> CpuInstances(IEnumerable<string> names)
        {
            List<KeyValuePair<int, string>> l = new List<KeyValuePair<int, string>>();
            foreach (string n in names)
            {
                if (string.IsNullOrEmpty(n)) continue;
                string[] p = n.Split(',');
                int g, t;
                if (p.Length == 2 && int.TryParse(p[0], out g) && int.TryParse(p[1], out t)) l.Add(new KeyValuePair<int, string>(g * 1000 + t, n));
            }
            l.Sort((a, b) => a.Key.CompareTo(b.Key));
            List<string> r = new List<string>(); foreach (KeyValuePair<int, string> k in l) r.Add(k.Value);
            return r;
        }

        // Nomes de sensor do LibreHardwareMonitor: "CPU Core #3", "Core #3", "Core #3 (SMU)"... devolve 3 (1-based) ou -1.
        public static int CoreTempIndex(string sensorName)
        {
            if (string.IsNullOrEmpty(sensorName)) return -1;
            string n = sensorName.ToLowerInvariant();
            if (n.Contains("distance") || n.Contains("max") || n.Contains("average")) return -1;
            int i = n.IndexOf("core #");
            if (i < 0) return -1;
            i += 6; int j = i; while (j < n.Length && char.IsDigit(n[j])) j++;
            int idx; return j > i && int.TryParse(n.Substring(i, j - i), out idx) ? idx : -1;
        }

        // Escolhe a temperatura de CPU mais representativa entre sensores do LibreHardwareMonitor/OpenHardwareMonitor.
        public static double? PickCpuTemp(IEnumerable<KeyValuePair<string, double>> namedTemps)
        {
            double? pkg = null, anyMax = null;
            foreach (KeyValuePair<string, double> kv in namedTemps)
            {
                if (kv.Value < 5 || kv.Value > 125) continue;
                string n = (kv.Key ?? "").ToLowerInvariant();
                if (n.Contains("package") || n.Contains("tctl") || n.Contains("tdie") || n.Contains("cpu total"))
                { if (!pkg.HasValue || kv.Value > pkg.Value) pkg = kv.Value; }
                if (!anyMax.HasValue || kv.Value > anyMax.Value) anyMax = kv.Value;
            }
            return pkg ?? anyMax;
        }
    }
}

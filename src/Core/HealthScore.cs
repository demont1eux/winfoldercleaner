using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace WinFolderCleanerApp
{
    public class HealthMetric
    {
        public string Name = "";
        public int Score, MaxScore;
        public string Status = "";     // Bom, Atenção, Crítico
        public string Summary = "";
        public string Detail = "";
        public string FixAction = "";  // "", "clean", "sfc", "dism", "startup", "devmgmt", "winupdate", "processes"
        public string FixLabel = "";
    }

    public class HealthReport
    {
        public string Timestamp = "";
        public int TotalScore;
        public string Grade = "";
        public List<HealthMetric> Metrics = new List<HealthMetric>();
        public List<string> Recommendations = new List<string>();
    }

    public class HealthHistoryPoint
    {
        public string Timestamp = "";
        public int Score;
    }

    // Diagnóstico preventivo do Windows e cálculo transparente do PC Health Score (0 a 100).
    // Nunca inventa problemas: cada ponto deduzido aponta a evidência real encontrada.
    public static class HealthScore
    {
        static string HistoryFile() { return AppPaths.File("health-history.json"); }

        public static List<HealthHistoryPoint> History()
        {
            try
            {
                string f = HistoryFile();
                if (!File.Exists(f)) return new List<HealthHistoryPoint>();
                return new JavaScriptSerializer().Deserialize<List<HealthHistoryPoint>>(File.ReadAllText(f, Encoding.UTF8)) ?? new List<HealthHistoryPoint>();
            }
            catch { return new List<HealthHistoryPoint>(); }
        }

        static void SavePoint(int score)
        {
            try
            {
                List<HealthHistoryPoint> list = History();
                list.Add(new HealthHistoryPoint { Timestamp = DateTime.Now.ToString("dd/MM HH:mm"), Score = score });
                if (list.Count > 30) list = list.Skip(list.Count - 30).ToList();
                string f = HistoryFile();
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.WriteAllText(f, new JavaScriptSerializer().Serialize(list), Encoding.UTF8);
            }
            catch { }
        }

        public static HealthReport Evaluate()
        {
            HealthReport rep = new HealthReport { Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm") };

            rep.Metrics.Add(CheckWindowsIntegrity());
            rep.Metrics.Add(CheckStorage());
            rep.Metrics.Add(CheckDrivers());
            rep.Metrics.Add(CheckStabilityLogs());
            rep.Metrics.Add(CheckStartupAndMemory());
            rep.Metrics.Add(CheckTemperatures());

            int total = 0;
            foreach (HealthMetric m in rep.Metrics)
            {
                total += m.Score;
                if (m.Status != "Bom" && !string.IsNullOrEmpty(m.Summary))
                    rep.Recommendations.Add(m.Name + ": " + m.Summary);
            }
            rep.TotalScore = Math.Max(0, Math.Min(100, total));
            rep.Grade = rep.TotalScore >= 85 ? "Excelente" : (rep.TotalScore >= 70 ? "Bom" : (rep.TotalScore >= 50 ? "Atenção" : "Crítico"));

            SavePoint(rep.TotalScore);
            return rep;
        }

        static HealthMetric CheckWindowsIntegrity()
        {
            int pts = 25;
            List<string> issues = new List<string>();
            bool pendingReboot = false;
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired"))
                    if (k != null) pendingReboot = true;
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager"))
                    if (k != null && k.GetValue("PendingFileRenameOperations") != null) pendingReboot = true;
            }
            catch { }
            if (pendingReboot) { pts -= 5; issues.Add("Reinicialização pendente para concluir atualizações do Windows."); }

            bool uac = true;
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System"))
                    if (k != null && Convert.ToInt32(k.GetValue("EnableLUA", 1)) == 0) uac = false;
            }
            catch { }
            if (!uac) { pts -= 5; issues.Add("Controle de Conta de Usuário (UAC) está desativado."); }

            return new HealthMetric
            {
                Name = "Integridade do Windows",
                Score = Math.Max(0, pts),
                MaxScore = 25,
                Status = pts >= 22 ? "Bom" : "Atenção",
                Summary = issues.Count == 0 ? "Sistema íntegro, sem reinicializações pendentes." : string.Join(" ", issues.ToArray()),
                Detail = issues.Count == 0
                    ? "UAC ativo e nenhuma atualização pendente. Se houver travamentos no sistema, você pode rodar SFC /scannow ou DISM."
                    : string.Join("\n", issues.ToArray()) + "\n\nRecomendação: reinicie o computador ou execute a verificação SFC/DISM na aba Manutenção.",
                FixAction = "sfc",
                FixLabel = "Verificar sistema (SFC)"
            };
        }

        static HealthMetric CheckStorage()
        {
            int pts = 25;
            List<string> issues = new List<string>();
            List<string> details = new List<string>();
            bool lowSpace = false;

            try
            {
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    if (!d.IsReady || d.DriveType != DriveType.Fixed || d.TotalSize <= 0) continue;
                    double freePct = (double)d.AvailableFreeSpace / d.TotalSize * 100.0;
                    details.Add(d.Name + " " + Fmt.Size(d.AvailableFreeSpace) + " livres de " + Fmt.Size(d.TotalSize) + " (" + freePct.ToString("0.0") + "% livre)");
                    if (freePct < 8.0) { pts -= 12; lowSpace = true; issues.Add("Disco " + d.Name + " com menos de 8% livres."); }
                    else if (freePct < 15.0) { pts -= 6; lowSpace = true; issues.Add("Disco " + d.Name + " com pouco espaço livre (" + freePct.ToString("0.0") + "%)."); }
                }
            }
            catch { }

            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT FriendlyName, HealthStatus FROM MSFT_PhysicalDisk"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        string name = (o["FriendlyName"] ?? "Disco").ToString();
                        int hs = 0;
                        try { hs = Convert.ToInt32(o["HealthStatus"] ?? 0); } catch { }
                        if (hs == 1) { pts -= 8; issues.Add("Disco '" + name + "' com aviso SMART."); }
                        else if (hs >= 2) { pts -= 15; issues.Add("Disco '" + name + "' em estado CRÍTICO!"); }
                    }
                }
            }
            catch { }

            return new HealthMetric
            {
                Name = "Armazenamento e Espaço",
                Score = Math.Max(0, pts),
                MaxScore = 25,
                Status = pts >= 20 ? "Bom" : (pts >= 12 ? "Atenção" : "Crítico"),
                Summary = issues.Count == 0 ? "Discos saudáveis e com espaço livre adequado." : string.Join(" ", issues.ToArray()),
                Detail = string.Join("\n", details.ToArray()) + (issues.Count > 0 ? "\n\nProblemas:\n" + string.Join("\n", issues.ToArray()) : ""),
                FixAction = lowSpace ? "clean" : "",
                FixLabel = lowSpace ? "Liberar espaço (Limpeza)" : ""
            };
        }

        static HealthMetric CheckDrivers()
        {
            int pts = 15;
            List<string> bad = new List<string>();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode != 0"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        string name = (o["Name"] ?? "Dispositivo").ToString();
                        int code = Convert.ToInt32(o["ConfigManagerErrorCode"] ?? 0);
                        if (code == 22) continue; // 22 = desativado pelo usuário intencionalmente
                        bad.Add(name + " (Código " + code + ")");
                        if (bad.Count >= 8) break;
                    }
                }
            }
            catch { }

            if (bad.Count > 0) pts = Math.Max(0, pts - Math.Min(15, bad.Count * 5));
            return new HealthMetric
            {
                Name = "Drivers e Dispositivos",
                Score = pts,
                MaxScore = 15,
                Status = bad.Count == 0 ? "Bom" : "Atenção",
                Summary = bad.Count == 0 ? "Todos os dispositivos estão funcionando sem erros." : bad.Count + " dispositivo(s) com erro de driver.",
                Detail = bad.Count == 0
                    ? "Nenhum dispositivo com código de erro no Gerenciador de Dispositivos."
                    : "Dispositivos com falha:\n• " + string.Join("\n• ", bad.ToArray()) + "\n\nAbra o Gerenciador de Dispositivos para atualizar ou reinstalar o driver.",
                FixAction = bad.Count > 0 ? "devmgmt" : "",
                FixLabel = bad.Count > 0 ? "Gerenciador de Dispositivos" : ""
            };
        }

        static HealthMetric CheckStabilityLogs()
        {
            int pts = 15;
            int sysErrors = 0, appErrors = 0;
            Dictionary<string, int> crashApps = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            DateTime cutoff = DateTime.Now.AddDays(-7);

            try
            {
                using (EventLog el = new EventLog("Application"))
                {
                    int checkedN = 0;
                    for (int i = el.Entries.Count - 1; i >= 0 && checkedN < 400; i--, checkedN++)
                    {
                        EventLogEntry en = el.Entries[i];
                        if (en.TimeGenerated < cutoff) break;
                        if (en.EntryType == EventLogEntryType.Error)
                        {
                            appErrors++;
                            if (string.Equals(en.Source, "Application Error", StringComparison.OrdinalIgnoreCase) && en.ReplacementStrings != null && en.ReplacementStrings.Length > 0)
                            {
                                string app = en.ReplacementStrings[0];
                                if (!string.IsNullOrEmpty(app)) crashApps[app] = (crashApps.ContainsKey(app) ? crashApps[app] : 0) + 1;
                            }
                        }
                    }
                }
            }
            catch { }

            try
            {
                using (EventLog el = new EventLog("System"))
                {
                    int checkedN = 0;
                    for (int i = el.Entries.Count - 1; i >= 0 && checkedN < 400; i--, checkedN++)
                    {
                        EventLogEntry en = el.Entries[i];
                        if (en.TimeGenerated < cutoff) break;
                        if (en.EntryType == EventLogEntryType.Error) sysErrors++;
                    }
                }
            }
            catch { }

            if (appErrors > 15 || sysErrors > 15) pts -= 7;
            else if (appErrors > 5 || sysErrors > 5) pts -= 3;
            if (crashApps.Count > 2) pts -= 3;

            StringBuilder det = new StringBuilder();
            det.AppendLine("Últimos 7 dias (amostra recente): " + appErrors + " erro(s) de aplicativo, " + sysErrors + " erro(s) de sistema.");
            if (crashApps.Count > 0)
            {
                det.AppendLine("\nAplicativos com falhas recentes:");
                foreach (var kv in crashApps.OrderByDescending(x => x.Value).Take(5))
                    det.AppendLine("• " + kv.Key + " (" + kv.Value + "x)");
            }

            return new HealthMetric
            {
                Name = "Estabilidade e Logs",
                Score = Math.Max(0, pts),
                MaxScore = 15,
                Status = pts >= 12 ? "Bom" : "Atenção",
                Summary = (appErrors + sysErrors) <= 5 ? "Poucos erros registrados nos logs do Windows." : (appErrors + sysErrors) + " erros recentes nos logs (7 dias).",
                Detail = det.ToString().Trim(),
                FixAction = pts < 12 ? "dism" : "",
                FixLabel = pts < 12 ? "Reparar imagem (DISM)" : ""
            };
        }

        static HealthMetric CheckStartupAndMemory()
        {
            int pts = 10;
            List<string> issues = new List<string>();
            HwSnapshot snap = HwMonitor.Capture(false);
            if (snap.RamUsagePct >= 88) { pts -= 5; issues.Add("Memória RAM muito cheia (" + snap.RamUsagePct + "%)."); }
            else if (snap.RamUsagePct >= 78) { pts -= 2; issues.Add("Uso de RAM elevado (" + snap.RamUsagePct + "%)."); }

            double upDays = TimeSpan.FromMilliseconds(Environment.TickCount & 0x7FFFFFFF).TotalDays;
            if (upDays >= 7) { pts -= 3; issues.Add("PC ligado há " + (int)upDays + " dias sem reiniciar."); }

            return new HealthMetric
            {
                Name = "Memória e Inicialização",
                Score = Math.Max(0, pts),
                MaxScore = 10,
                Status = pts >= 8 ? "Bom" : "Atenção",
                Summary = issues.Count == 0 ? "Uso de memória (" + snap.RamUsagePct + "%) e inicialização normais." : string.Join(" ", issues.ToArray()),
                Detail = "RAM em uso: " + Fmt.Size(snap.RamUsedBytes) + " / " + Fmt.Size(snap.RamTotalBytes) + " (" + snap.RamUsagePct + "%)\nTempo ligado: " + upDays.ToString("0.0") + " dias",
                FixAction = snap.RamUsagePct >= 78 ? "processes" : "startup",
                FixLabel = snap.RamUsagePct >= 78 ? "Ver processos" : "Ver Inicialização"
            };
        }

        static HealthMetric CheckTemperatures()
        {
            HwSnapshot snap = HwMonitor.Capture(true);
            int pts = 10;
            List<string> info = new List<string>();
            List<string> hot = new List<string>();

            if (snap.CpuTempC.HasValue)
            {
                info.Add("CPU: " + snap.CpuTempC.Value + " °C");
                if (snap.CpuTempC.Value >= 85) { pts -= 5; hot.Add("CPU quente (" + snap.CpuTempC.Value + " °C)"); }
            }
            if (snap.GpuTempC.HasValue)
            {
                info.Add("GPU: " + snap.GpuTempC.Value + " °C");
                if (snap.GpuTempC.Value >= 85) { pts -= 5; hot.Add("GPU quente (" + snap.GpuTempC.Value + " °C)"); }
            }
            foreach (DiskTempInfo d in snap.Disks)
            {
                if (d.TempC.HasValue)
                {
                    info.Add(d.Name + ": " + d.TempC.Value + " °C");
                    if (d.TempC.Value >= 58) { pts -= 3; hot.Add(d.Name + " quente (" + d.TempC.Value + " °C)"); }
                }
            }

            if (info.Count == 0)
            {
                return new HealthMetric
                {
                    Name = "Temperaturas",
                    Score = 10,
                    MaxScore = 10,
                    Status = "Bom",
                    Summary = "Sensores térmicos não expostos pelo BIOS (sem penalidade).",
                    Detail = "Algumas placas-mãe e notebooks não expõem temperatura via ACPI/WMI padrão. Nenhuma penalidade aplicada."
                };
            }

            return new HealthMetric
            {
                Name = "Temperaturas",
                Score = Math.Max(0, pts),
                MaxScore = 10,
                Status = hot.Count == 0 ? "Bom" : "Atenção",
                Summary = hot.Count == 0 ? string.Join(" · ", info.ToArray()) : string.Join(" · ", hot.ToArray()),
                Detail = string.Join("\n", info.ToArray()) + (hot.Count > 0 ? "\n\nVerifique limpeza das ventoinhas e fluxo de ar." : "")
            };
        }
    }
}

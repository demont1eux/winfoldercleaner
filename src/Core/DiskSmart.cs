using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;

namespace WinFolderCleanerApp
{
    // v4: saúde dos discos (S.M.A.R.T.) e cartões das unidades.
    // Adaptado de DiskHealth.cs e DriveMap.cs do projeto ResetExplode (MIT, Copyright (c) 2026 Gustavo / GustavoReset,
    // https://github.com/GustavoReset/ResetExplode), reescrito em C# 5 para Windows Forms, sem WPF e sem LibreHardwareMonitor.
    // Só lê: nada é escrito no disco.
    public enum DiskVerdict { Good, Warning, Critical, Unknown }

    public class DiskRaw
    {
        public int Index;
        public string Model = "", Serial = "", Firmware = "", Bus = "", Media = "", Pnp = "", Letters = "";
        public long Size;
        public int Health = 5;            // 0 saudável, 1 atenção, 2 não saudável, 5 desconhecido
        public bool? PredictFail;
        public double? Temp, TempMax, Wear;
        public long? PowerOnHours, ReadErr, WriteErr, ReadErrUncorrected, WriteErrUncorrected, StartStop;
    }

    public class DiskCard
    {
        public int Index;
        public string Title = "", Meta = "", Serial = "", Reasons = "";
        public DiskVerdict Verdict = DiskVerdict.Unknown;
        public List<KeyValuePair<string, string>> Metrics = new List<KeyValuePair<string, string>>();
        public string VerdictText
        {
            get { switch (Verdict) { case DiskVerdict.Good: return "Saudável"; case DiskVerdict.Warning: return "Atenção"; case DiskVerdict.Critical: return "Crítico"; default: return "Sem dados"; } }
        }
    }

    public class DriveCard
    {
        public string Letter = "", Label = "", Kind = "", FileSystem = "", Disk = "";
        public long Total, Free;
        public bool Removable;
        public double UsedFraction { get { return Total > 0 ? Math.Max(0, Math.Min(1, (double)(Total - Free) / Total)) : 0; } }
        public string Title { get { return string.IsNullOrWhiteSpace(Label) ? Letter : Letter + "  " + Label; } }
        public string Meta { get { return string.Join(" · ", new string[] { Kind, FileSystem, Disk }.Where(s => !string.IsNullOrEmpty(s)).ToArray()); } }
    }

    public static class DiskSmart
    {
        const string StorageScope = @"\\.\root\Microsoft\Windows\Storage";

        static double? Num(object v)
        {
            if (v == null) return null;
            try { double d = Convert.ToDouble(v); return d < 0 || d > 1e12 ? (double?)null : d; } catch { return null; }
        }
        static string Str(object v) { return v == null ? "" : (v.ToString() ?? "").Trim(); }

        public static List<DiskCard> Read()
        {
            Dictionary<int, DiskRaw> raws = new Dictionary<int, DiskRaw>();
            // 1) base: Win32_DiskDrive
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Index, Model, SerialNumber, FirmwareRevision, InterfaceType, Size, PNPDeviceID FROM Win32_DiskDrive"))
                    foreach (ManagementObject d in s.Get())
                    {
                        int idx = Convert.ToInt32(d["Index"] ?? 0);
                        string pnp = Str(d["PNPDeviceID"]);
                        DiskRaw r = new DiskRaw();
                        r.Index = idx; r.Model = Str(d["Model"]); if (r.Model == "") r.Model = "Disco " + idx;
                        r.Serial = Str(d["SerialNumber"]); r.Firmware = Str(d["FirmwareRevision"]);
                        r.Bus = pnp.StartsWith("USBSTOR", StringComparison.OrdinalIgnoreCase) ? "USB" : Str(d["InterfaceType"]);
                        r.Size = Convert.ToInt64(d["Size"] ?? 0L); r.Pnp = pnp;
                        raws[idx] = r;
                    }
            }
            catch (Exception ex)
            {
                DiskCard c = new DiskCard(); c.Title = "Não foi possível ler os discos"; c.Reasons = ex.Message;
                return new List<DiskCard> { c };
            }

            // 2) API de armazenamento: tipo de mídia, saúde e contadores (temperatura, desgaste, horas...)
            try
            {
                ManagementScope scope = new ManagementScope(StorageScope);
                scope.Connect();
                Dictionary<string, int> idByDeviceId = new Dictionary<string, int>();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM MSFT_PhysicalDisk")))
                    foreach (ManagementObject d in s.Get())
                    {
                        string devId = Str(d["DeviceId"]); int idx; DiskRaw r;
                        if (!int.TryParse(devId, out idx) || !raws.TryGetValue(idx, out r)) continue;
                        idByDeviceId[devId] = idx;
                        r.Health = Convert.ToInt32(d["HealthStatus"] ?? 5);
                        int media = Convert.ToInt32(d["MediaType"] ?? 0);
                        r.Media = media == 3 ? "HDD" : (media == 4 ? "SSD" : (media == 5 ? "SCM" : ""));
                        int bus = Convert.ToInt32(d["BusType"] ?? 0);
                        if (bus == 17) r.Bus = "NVMe"; else if (bus == 11) r.Bus = "SATA"; else if (bus == 7) r.Bus = "USB"; else if (bus == 10) r.Bus = "SAS"; else if (bus == 8) r.Bus = "RAID";
                    }
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM MSFT_StorageReliabilityCounter")))
                    foreach (ManagementObject c in s.Get())
                    {
                        int idx;
                        if (!idByDeviceId.TryGetValue(Str(c["DeviceId"]), out idx)) continue;
                        DiskRaw r = raws[idx];
                        r.Temp = Num(c["Temperature"]); r.TempMax = Num(c["TemperatureMax"]); r.Wear = Num(c["Wear"]);
                        r.PowerOnHours = (long?)Num(c["PowerOnHours"]);
                        r.ReadErr = (long?)Num(c["ReadErrorsTotal"]); r.WriteErr = (long?)Num(c["WriteErrorsTotal"]);
                        r.ReadErrUncorrected = (long?)Num(c["ReadErrorsUncorrected"]); r.WriteErrUncorrected = (long?)Num(c["WriteErrorsUncorrected"]);
                        r.StartStop = (long?)Num(c["StartStopCycleCount"]);
                    }
            }
            catch { /* sem a API de armazenamento (ou sem permissão): segue com o resto */ }

            // 3) S.M.A.R.T. "falha prevista"
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\wmi", "SELECT InstanceName, PredictFailure FROM MSStorageDriver_FailurePredictStatus"))
                    foreach (ManagementObject p in s.Get())
                    {
                        string inst = Str(p["InstanceName"]);
                        bool fail = p["PredictFailure"] is bool && (bool)p["PredictFailure"];
                        foreach (DiskRaw r in raws.Values)
                            if (r.Pnp.Length > 0 && inst.StartsWith(r.Pnp, StringComparison.OrdinalIgnoreCase)) r.PredictFail = (r.PredictFail ?? false) || fail;
                    }
            }
            catch { }

            // 4) letras das unidades de cada disco
            try
            {
                Dictionary<string, string> diskOfPart = PartitionToDisk();
                Dictionary<int, List<string>> letters = new Dictionary<int, List<string>>();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Antecedent, Dependent FROM Win32_LogicalDiskToPartition"))
                    foreach (ManagementObject a in s.Get())
                    {
                        string part = RefId(a["Antecedent"]), letter = RefId(a["Dependent"]), disk;
                        if (part == null || letter == null || !diskOfPart.TryGetValue(part, out disk)) continue;
                        Match m = Regex.Match(disk, @"PHYSICALDRIVE(\d+)", RegexOptions.IgnoreCase);
                        if (!m.Success) continue;
                        int idx = int.Parse(m.Groups[1].Value);
                        List<string> l; if (!letters.TryGetValue(idx, out l)) { l = new List<string>(); letters[idx] = l; }
                        l.Add(letter);
                    }
                foreach (KeyValuePair<int, List<string>> kv in letters)
                {
                    DiskRaw r; if (raws.TryGetValue(kv.Key, out r)) r.Letters = string.Join(" ", kv.Value.Distinct().OrderBy(x => x).ToArray());
                }
            }
            catch { }

            return raws.Values.OrderBy(r => r.Index).Select(r => Evaluate(r)).ToList();
        }

        static Dictionary<string, string> PartitionToDisk()
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Antecedent, Dependent FROM Win32_DiskDriveToDiskPartition"))
                foreach (ManagementObject a in s.Get())
                {
                    string disk = RefId(a["Antecedent"]), part = RefId(a["Dependent"]);
                    if (disk != null && part != null) map[part] = disk;
                }
            return map;
        }

        // ...Win32_DiskDrive.DeviceID="\\\\.\\PHYSICALDRIVE0" -> \\.\PHYSICALDRIVE0
        static string RefId(object reference)
        {
            Match m = Regex.Match(reference == null ? "" : reference.ToString(), "DeviceID=\"(.*)\"");
            return m.Success ? m.Groups[1].Value.Replace("\\\\", "\\") : null;
        }

        // Transforma as leituras brutas num veredito com explicação em português (sem acessar o sistema: dá para testar).
        public static DiskCard Evaluate(DiskRaw r)
        {
            bool isSsd = r.Media == "SSD" || r.Bus == "NVMe";
            bool isUsb = r.Bus == "USB";
            List<string> crit = new List<string>(), warn = new List<string>();
            bool anyData = r.Health != 5 || r.PredictFail.HasValue || r.Wear.HasValue || r.Temp.HasValue || r.PowerOnHours.HasValue;

            if (r.PredictFail == true) crit.Add("O próprio disco avisa (S.M.A.R.T.) que deve falhar em breve. Faça backup agora.");
            if (r.Health == 2) crit.Add("O Windows classifica o disco como NÃO saudável.");
            else if (r.Health == 1) warn.Add("O Windows classifica a saúde do disco como \"atenção\".");

            if (r.Wear.HasValue)
            {
                double w = r.Wear.Value;
                if (w >= 95) crit.Add("Desgaste de " + w.ToString("0") + "%: o SSD está no fim da vida útil. Troque e faça backup.");
                else if (w >= 80) warn.Add("Desgaste de " + w.ToString("0") + "%: o SSD já gastou boa parte da vida útil. Planeje a troca.");
            }
            if (r.Temp.HasValue)
            {
                double t = r.Temp.Value, okMax = isSsd ? 70 : 55, critMax = isSsd ? 85 : 65;
                if (t >= critMax) crit.Add("Temperatura de " + t.ToString("0") + " °C é muito alta para este disco.");
                else if (t >= okMax) warn.Add("Temperatura de " + t.ToString("0") + " °C está alta. Melhore a ventilação.");
            }
            if ((r.ReadErrUncorrected ?? 0) > 0 || (r.WriteErrUncorrected ?? 0) > 0)
                warn.Add("Erros não corrigidos: " + (r.ReadErrUncorrected ?? 0) + " de leitura e " + (r.WriteErrUncorrected ?? 0) + " de escrita.");

            DiskVerdict v = crit.Count > 0 ? DiskVerdict.Critical : (warn.Count > 0 ? DiskVerdict.Warning : (anyData ? DiskVerdict.Good : DiskVerdict.Unknown));
            List<string> reasons = crit.Concat(warn).ToList();
            if (reasons.Count == 0)
                reasons.Add(v == DiskVerdict.Good ? "Nenhum problema encontrado nas leituras disponíveis." : "Este disco não informa dados de saúde (comum em pendrives e alguns HDs externos).");

            string kind = r.Media.Length > 0 ? r.Media : (isSsd ? "SSD" : "");
            DiskCard c = new DiskCard();
            c.Index = r.Index; c.Title = r.Model; c.Serial = r.Serial;
            c.Meta = string.Join(" · ", new string[] { kind, r.Bus, r.Size > 0 ? Fmt.Size(r.Size) : "", r.Letters.Length > 0 ? "Unidades: " + r.Letters : "" }.Where(x => !string.IsNullOrEmpty(x)).ToArray());
            c.Verdict = isUsb && !anyData ? DiskVerdict.Unknown : v;
            c.Reasons = string.Join(" ", reasons.ToArray());

            Action<string, string> M = delegate(string k, string val) { if (val != null) c.Metrics.Add(new KeyValuePair<string, string>(k, val)); };
            M("Temperatura", r.Temp.HasValue ? r.Temp.Value.ToString("0") + " °C" + (r.TempMax.HasValue && r.TempMax.Value > 0 ? " (máx. registrado " + r.TempMax.Value.ToString("0") + ")" : "") : null);
            if (r.Wear.HasValue) { M("Desgaste", r.Wear.Value.ToString("0") + "%"); M("Vida útil restante", Math.Max(0, 100 - r.Wear.Value).ToString("0") + "%"); }
            M("Horas ligado", r.PowerOnHours.HasValue ? Fmt.Num(r.PowerOnHours.Value) + " h (" + Fmt.Num((long)(r.PowerOnHours.Value / 24.0)) + " dias)" : null);
            M("Ciclos liga/desliga", r.StartStop.HasValue ? Fmt.Num(r.StartStop.Value) : null);
            M("Erros de leitura", r.ReadErr.HasValue ? Fmt.Num(r.ReadErr.Value) + ((r.ReadErrUncorrected ?? 0) > 0 ? " (" + Fmt.Num(r.ReadErrUncorrected.Value) + " não corrigidos)" : "") : null);
            M("Erros de escrita", r.WriteErr.HasValue ? Fmt.Num(r.WriteErr.Value) + ((r.WriteErrUncorrected ?? 0) > 0 ? " (" + Fmt.Num(r.WriteErrUncorrected.Value) + " não corrigidos)" : "") : null);
            M("Falha prevista (S.M.A.R.T.)", r.PredictFail.HasValue ? (r.PredictFail.Value ? "SIM" : "Não") : null);
            M("Saúde segundo o Windows", r.Health == 0 ? "Saudável" : (r.Health == 1 ? "Atenção" : (r.Health == 2 ? "Não saudável" : null)));
            M("Firmware", r.Firmware.Length > 0 ? r.Firmware : null);
            return c;
        }

        // Só letra, nome, sistema de arquivos e espaço: instantâneo (sem WMI). Usado na coluna "Unidades" do Armazenamento.
        public static List<DriveCard> QuickDrives()
        {
            List<DriveCard> list = new List<DriveCard>();
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady || d.TotalSize <= 0) continue;
                    if (!Ctx.IsWindows && d.Name != "/") continue;   // no Linux (testes) só a raiz
                    if (d.DriveType == DriveType.CDRom) continue;
                    DriveCard c = new DriveCard();
                    c.Letter = d.Name.TrimEnd('\\'); c.Label = d.VolumeLabel; c.FileSystem = d.DriveFormat; c.Total = d.TotalSize; c.Free = d.TotalFreeSpace;
                    c.Removable = d.DriveType == DriveType.Removable;
                    c.Kind = d.DriveType == DriveType.Network ? "Rede" : (d.DriveType == DriveType.Removable ? "Removível" : "Interno");
                    list.Add(c);
                }
                catch { }
            }
            return list.OrderBy(c => c.Letter).ToList();
        }

        // ---------------------------------------------------------------- cartões das unidades (C:, D:, pendrive...)
        public static List<DriveCard> Drives()
        {
            Dictionary<string, string[]> disks = PhysicalDiskByLetter();
            List<DriveCard> list = new List<DriveCard>();
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady) continue;
                    string letter = d.Name.TrimEnd('\\');
                    string[] disk; disks.TryGetValue(letter, out disk);
                    bool usb = disk != null && string.Equals(disk[1], "USB", StringComparison.OrdinalIgnoreCase);
                    DriveCard c = new DriveCard();
                    c.Letter = letter; c.Label = d.VolumeLabel; c.FileSystem = d.DriveFormat; c.Total = d.TotalSize; c.Free = d.TotalFreeSpace;
                    c.Disk = disk != null ? disk[0] : "";
                    c.Removable = d.DriveType == DriveType.Removable || usb;
                    switch (d.DriveType)
                    {
                        case DriveType.Removable: c.Kind = "Removível"; break;
                        case DriveType.Fixed: c.Kind = usb ? "Externo (USB)" : "Interno"; break;
                        case DriveType.Network: c.Kind = "Rede"; break;
                        case DriveType.CDRom: c.Kind = "Óptico"; break;
                        default: c.Kind = d.DriveType.ToString(); break;
                    }
                    list.Add(c);
                }
                catch { /* a unidade sumiu no meio da leitura */ }
            }
            return list.OrderBy(c => c.Letter).ToList();
        }

        // "C:" -> { modelo, barramento } do disco físico, lendo as tabelas de associação do WMI.
        static Dictionary<string, string[]> PhysicalDiskByLetter()
        {
            Dictionary<string, string[]> map = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            if (!Ctx.IsWindows) return map;
            try
            {
                Dictionary<string, string[]> disks = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT DeviceID, Model, InterfaceType, PNPDeviceID FROM Win32_DiskDrive"))
                    foreach (ManagementObject d in s.Get())
                    {
                        string bus = Str(d["InterfaceType"]);
                        if (Str(d["PNPDeviceID"]).StartsWith("USBSTOR", StringComparison.OrdinalIgnoreCase)) bus = "USB";
                        disks[Str(d["DeviceID"])] = new string[] { Str(d["Model"]), bus };
                    }
                Dictionary<string, string> diskOfPart = PartitionToDisk();
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Antecedent, Dependent FROM Win32_LogicalDiskToPartition"))
                    foreach (ManagementObject a in s.Get())
                    {
                        string part = RefId(a["Antecedent"]), letter = RefId(a["Dependent"]), disk; string[] info;
                        if (part != null && letter != null && diskOfPart.TryGetValue(part, out disk) && disks.TryGetValue(disk, out info)) map[letter] = info;
                    }
            }
            catch { }
            return map;
        }
    }
}

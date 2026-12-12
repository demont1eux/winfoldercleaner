using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WinFolderCleanerApp
{
    public class PcSpec
    {
        public string Title = "", Sub = "", SizeText = "", Pill = "", Advice = "", Summary = "";
        public Color PillColor = Theme.Accent;
        public double Bar;
        public List<KeyValuePair<string, string>> Details = new List<KeyValuePair<string, string>>();
    }

    public class PcInfoPage : ListPage
    {
        List<PcSpec> specs = new List<PcSpec>();
        bool loading;
        string fullText = "";

        public PcInfoPage() : base("Meu PC", "Configuração completa de hardware, discos, placa de vídeo e sistema operacional")
        {
            List.ColTitle = "COMPONENTE"; List.ColM1 = ""; List.ColM2 = ""; List.ColSize = "CAPACIDADE"; List.ColPill = "STATUS";
            FlatBtn copy = new FlatBtn("Copiar especificações", 1, Ico.CheckAll); copy.Click += delegate { CopyAll(); };
            FlatBtn re = new FlatBtn("", 0, Ico.Refresh); re.Tip = "Atualizar"; re.Click += delegate { Load(); };
            AddHead(re); AddHead(copy);
            List.EmptyText = "Carregando informações do PC...";
        }
        protected override void OnSearch() { Rebuild(); }

        public void Load()
        {
            if (loading) return;
            loading = true;
            if (specs.Count == 0) Sub.Text = "Lendo hardware e sistema...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<PcSpec> res = Collect();
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        specs = res; loading = false;
                        Rebuild();
                    });
                }
                catch { loading = false; }
            });
        }

        static Dictionary<string, long> ReadRealVram()
        {
            Dictionary<string, long> map = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            if (!Ctx.IsWindows) return map;
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\ControlSet001\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (k == null) return map;
                    foreach (string sn in k.GetSubKeyNames())
                    {
                        try
                        {
                            using (RegistryKey s = k.OpenSubKey(sn))
                            {
                                string desc = s.GetValue("DriverDesc") as string;
                                if (string.IsNullOrEmpty(desc)) continue;
                                object qw = s.GetValue("HardwareInformation.qwMemorySize");
                                long bytes = 0;
                                if (qw is long) bytes = (long)qw;
                                else if (qw is int) bytes = (uint)(int)qw;
                                else if (qw is byte[] && ((byte[])qw).Length >= 8) bytes = BitConverter.ToInt64((byte[])qw, 0);
                                if (bytes > 0) map[desc.Trim()] = bytes;
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return map;
        }

        static List<Dictionary<string, string>> Wmi(string cls, params string[] props)
        {
            List<Dictionary<string, string>> list = new List<Dictionary<string, string>>();
            if (!Ctx.IsWindows) return list;
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT " + string.Join(",", props) + " FROM " + cls))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        foreach (string p in props) { try { object v = o[p]; d[p] = v != null ? Convert.ToString(v).Trim() : ""; } catch { d[p] = ""; } }
                        list.Add(d);
                    }
                }
            }
            catch { }
            return list;
        }

        List<PcSpec> Collect()
        {
            List<PcSpec> list = new List<PcSpec>();
            StringBuilder all = new StringBuilder();
            all.AppendLine("=== Configuração do PC ===");

            // 1. CPU
            var cpus = Wmi("Win32_Processor", "Name", "NumberOfCores", "NumberOfLogicalProcessors", "MaxClockSpeed", "LoadPercentage", "SocketDesignation");
            foreach (var c in cpus)
            {
                string name = c["Name"];
                string cores = c["NumberOfCores"] + " núcleos / " + c["NumberOfLogicalProcessors"] + " threads";
                double ghz = 0; double.TryParse(c["MaxClockSpeed"], out ghz); ghz /= 1000.0;
                int load = 0; int.TryParse(c["LoadPercentage"], out load);
                PcSpec sp = new PcSpec
                {
                    Title = "Processador (CPU)", Sub = name + "  ·  " + cores + (load > 0 ? "  ·  " + load + "% uso" : ""),
                    SizeText = ghz > 0 ? ghz.ToString("0.00") + " GHz" : cores,
                    Bar = load > 0 ? load / 100.0 : 0,
                    Pill = load > 0 ? load + "% uso" : "CPU", PillColor = load > 80 ? Theme.Amber : Theme.Accent,
                    Advice = name + " (" + cores + ")." + (load > 0 ? " Uso atual: " + load + "%." : "")
                };
                sp.Details.Add(new KeyValuePair<string, string>("MODELO", name));
                sp.Details.Add(new KeyValuePair<string, string>("NÚCLEOS E THREADS", cores));
                if (ghz > 0) sp.Details.Add(new KeyValuePair<string, string>("CLOCK MÁXIMO", ghz.ToString("0.00") + " GHz"));
                if (load > 0) sp.Details.Add(new KeyValuePair<string, string>("USO ATUAL", load + "%"));
                if (c["SocketDesignation"] != "") sp.Details.Add(new KeyValuePair<string, string>("SOQUETE", c["SocketDesignation"]));
                list.Add(sp);
                all.AppendLine("CPU: " + name + " (" + cores + ")");
            }

            // 2. GPU (lê VRAM real 64-bit do Registro e filtra adaptadores virtuais como MuMuPlayer)
            Dictionary<string, long> regVram = ReadRealVram();
            long usedVramNow = 0;
            try { usedVramNow = SysInfo.Gpu().Sum(x => x.Vram); } catch { }
            var gpus = Wmi("Win32_VideoController", "Name", "AdapterRAM", "DriverVersion", "CurrentHorizontalResolution", "CurrentVerticalResolution", "CurrentRefreshRate");
            foreach (var g in gpus)
            {
                string name = g["Name"];
                string nl = name.ToLowerInvariant();
                if (nl.Contains("virtual") || nl.Contains("mumu") || nl.Contains("parsec") || nl.Contains("spacedesk") || nl.Contains("basic display") || nl.Contains("remote")) continue;
                long realVram = 0;
                if (!regVram.TryGetValue(name, out realVram))
                {
                    foreach (var kv in regVram) if (nl.Contains(kv.Key.ToLowerInvariant()) || kv.Key.ToLowerInvariant().Contains(nl)) { realVram = kv.Value; break; }
                }
                if (realVram <= 0) { ulong wmiRam = 0; ulong.TryParse(g["AdapterRAM"], out wmiRam); realVram = (long)wmiRam; }
                string vramTxt = realVram > 0 ? Fmt.Size(realVram) : "—";
                string res = g["CurrentHorizontalResolution"] != "" ? g["CurrentHorizontalResolution"] + "×" + g["CurrentVerticalResolution"] + " @ " + g["CurrentRefreshRate"] + " Hz" : "";
                double vramPct = (realVram > 0 && usedVramNow > 0) ? Math.Min(1.0, (double)usedVramNow / realVram) : 0;
                PcSpec sp = new PcSpec
                {
                    Title = "Placa de Vídeo (GPU)",
                    Sub = name + (res != "" ? "  ·  " + res : "") + (usedVramNow > 0 ? "  ·  " + Fmt.Size(usedVramNow) + " VRAM em uso" : ""),
                    SizeText = vramTxt, Bar = vramPct,
                    Pill = usedVramNow > 0 && realVram > 0 ? Math.Round(vramPct * 100) + "% VRAM" : "GPU", PillColor = Theme.Green,
                    Advice = "Driver " + g["DriverVersion"] + (res != "" ? " em " + res : "") + (usedVramNow > 0 ? ". Uso atual de VRAM: " + Fmt.Size(usedVramNow) + " de " + vramTxt + "." : ".")
                };
                sp.Details.Add(new KeyValuePair<string, string>("MODELO", name));
                sp.Details.Add(new KeyValuePair<string, string>("MEMÓRIA VRAM TOTAL", vramTxt));
                if (usedVramNow > 0) sp.Details.Add(new KeyValuePair<string, string>("VRAM EM USO AGORA", Fmt.Size(usedVramNow)));
                if (g["DriverVersion"] != "") sp.Details.Add(new KeyValuePair<string, string>("VERSÃO DO DRIVER", g["DriverVersion"]));
                if (res != "") sp.Details.Add(new KeyValuePair<string, string>("MONITOR / RESOLUÇÃO", res));
                list.Add(sp);
                all.AppendLine("GPU: " + name + " | VRAM: " + vramTxt + " | Driver: " + g["DriverVersion"]);
            }

            // 3. RAM
            var mems = Wmi("Win32_PhysicalMemory", "Capacity", "Speed", "Manufacturer", "PartNumber", "ConfiguredClockSpeed");
            var osList = Wmi("Win32_OperatingSystem", "Caption", "Version", "BuildNumber", "OSArchitecture", "TotalVisibleMemorySize", "FreePhysicalMemory", "LastBootUpTime");
            long totalRam = 0;
            foreach (var m in mems) { long cap = 0; long.TryParse(m["Capacity"], out cap); totalRam += cap; }
            long freeRam = 0, visRam = 0;
            if (osList.Count > 0)
            {
                long.TryParse(osList[0]["TotalVisibleMemorySize"], out visRam); visRam *= 1024;
                long.TryParse(osList[0]["FreePhysicalMemory"], out freeRam); freeRam *= 1024;
                if (totalRam == 0) totalRam = visRam;
            }
            long usedRam = Math.Max(0, (visRam > 0 ? visRam : totalRam) - freeRam);
            double ramPct = totalRam > 0 ? (double)usedRam / totalRam : 0;
            string spd = mems.Select(m => m["ConfiguredClockSpeed"] != "" ? m["ConfiguredClockSpeed"] : m["Speed"]).FirstOrDefault(s => s != "" && s != "0") ?? "";
            PcSpec ramSp = new PcSpec
            {
                Title = "Memória RAM",
                Sub = mems.Count + (mems.Count == 1 ? " pente" : " pentes") + (spd != "" ? " · " + spd + " MHz" : "") + "  ·  " + Fmt.Size(usedRam) + " em uso agora",
                SizeText = Fmt.Size(totalRam), Bar = ramPct, Pill = Math.Round(ramPct * 100) + "% uso", PillColor = ramPct > 0.85 ? Theme.Amber : Theme.Accent,
                Advice = "Em uso: " + Fmt.Size(usedRam) + "  ·  Livre: " + Fmt.Size(freeRam) + " de " + Fmt.Size(totalRam) + "."
            };
            StringBuilder sticks = new StringBuilder();
            int idx = 1;
            foreach (var m in mems)
            {
                long cap = 0; long.TryParse(m["Capacity"], out cap);
                sticks.AppendLine("Slot " + idx++ + ": " + Fmt.Size(cap) + (m["Speed"] != "" ? " @ " + m["Speed"] + " MHz" : "") + (m["Manufacturer"] != "" ? " (" + m["Manufacturer"] + ")" : ""));
            }
            if (sticks.Length > 0) ramSp.Details.Add(new KeyValuePair<string, string>("MÓDULOS INSTALADOS", sticks.ToString().Trim()));
            list.Add(ramSp);
            all.AppendLine("RAM: " + Fmt.Size(totalRam) + (spd != "" ? " @ " + spd + " MHz" : "") + " (" + mems.Count + " slots)");

            // 4. Discos
            foreach (DriveInfo d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady) continue;
                    long tot = d.TotalSize, free = d.AvailableFreeSpace, used = tot - free;
                    double frac = tot > 0 ? (double)used / tot : 0;
                    PcSpec dsp = new PcSpec
                    {
                        Title = "Disco " + d.Name.TrimEnd('\\') + (d.VolumeLabel != "" ? " (" + d.VolumeLabel + ")" : ""),
                        Sub = d.DriveFormat + "  ·  " + Fmt.Size(free) + " livres de " + Fmt.Size(tot),
                        SizeText = Fmt.Size(tot), Bar = frac,
                        Pill = Math.Round(frac * 100) + "% cheio", PillColor = frac > 0.88 ? Theme.Red : (frac > 0.7 ? Theme.Amber : Theme.Green),
                        Advice = frac > 0.85 ? "Disco quase cheio (" + Fmt.Size(free) + " livres). Use as abas Scanner e Limpeza para liberar espaço." : "Espaço saudável: " + Fmt.Size(free) + " disponíveis."
                    };
                    dsp.Details.Add(new KeyValuePair<string, string>("ESPAÇO", "Usado: " + Fmt.Size(used) + "\nLivre: " + Fmt.Size(free) + "\nTotal: " + Fmt.Size(tot)));
                    dsp.Details.Add(new KeyValuePair<string, string>("FORMATO", d.DriveFormat + " (" + d.DriveType + ")"));
                    list.Add(dsp);
                    all.AppendLine("Disco " + d.Name + ": " + Fmt.Size(used) + " / " + Fmt.Size(tot) + " (" + Fmt.Size(free) + " livres)");
                }
                catch { }
            }

            // 5. Placa-mãe e BIOS
            var boards = Wmi("Win32_BaseBoard", "Manufacturer", "Product");
            var bios = Wmi("Win32_BIOS", "SMBIOSBIOSVersion", "ReleaseDate");
            if (boards.Count > 0)
            {
                string mb = (boards[0]["Manufacturer"] + " " + boards[0]["Product"]).Trim();
                string bv = bios.Count > 0 ? bios[0]["SMBIOSBIOSVersion"] : "";
                PcSpec msp = new PcSpec
                {
                    Title = "Placa-mãe & BIOS", Sub = mb + (bv != "" ? "  ·  BIOS " + bv : ""),
                    SizeText = "—", Pill = "Hardware", PillColor = Theme.Purple,
                    Advice = mb + (bv != "" ? " (BIOS " + bv + ")" : "")
                };
                msp.Details.Add(new KeyValuePair<string, string>("FABRICANTE / MODELO", mb));
                if (bv != "") msp.Details.Add(new KeyValuePair<string, string>("VERSÃO DA BIOS", bv));
                list.Add(msp);
                all.AppendLine("Placa-mãe: " + mb + (bv != "" ? " | BIOS: " + bv : ""));
            }

            // 6. Windows / Sistema
            if (osList.Count > 0)
            {
                var os = osList[0];
                string up = "";
                try
                {
                    if (os["LastBootUpTime"] != "")
                    {
                        DateTime boot = ManagementDateTimeConverter.ToDateTime(os["LastBootUpTime"]);
                        up = Fmt.Dur(DateTime.Now - boot);
                    }
                }
                catch { }
                PcSpec osp = new PcSpec
                {
                    Title = "Sistema Operacional",
                    Sub = os["Caption"] + "  ·  Build " + os["BuildNumber"] + (up != "" ? "  ·  ligado há " + up : ""),
                    SizeText = os["OSArchitecture"], Pill = "Windows", PillColor = Theme.Muted,
                    Advice = "Computador: " + Environment.MachineName + "  ·  Usuário: " + Environment.UserName
                };
                osp.Details.Add(new KeyValuePair<string, string>("SISTEMA", os["Caption"] + " (" + os["OSArchitecture"] + ")"));
                osp.Details.Add(new KeyValuePair<string, string>("VERSÃO / BUILD", os["Version"] + " (Build " + os["BuildNumber"] + ")"));
                if (up != "") osp.Details.Add(new KeyValuePair<string, string>("TEMPO LIGADO", up));
                list.Add(osp);
                all.AppendLine("SO: " + os["Caption"] + " " + os["OSArchitecture"] + " (Build " + os["BuildNumber"] + ")");
            }

            fullText = all.ToString();
            return list;
        }

        public void Rebuild()
        {
            Sub.Text = Environment.MachineName + "  ·  " + Environment.UserName + "  ·  " + specs.Count + " componentes detectados";
            string q = Search.Text.Trim().ToLowerInvariant();
            IEnumerable<PcSpec> v = specs;
            if (q != "") v = v.Where(s => (s.Title + " " + s.Sub + " " + s.Advice).ToLowerInvariant().Contains(q));
            List<Row> rows = new List<Row>();
            foreach (PcSpec sp0 in v)
            {
                PcSpec sp = sp0;
                Row r = new Row
                {
                    Title = sp.Title, Sub = sp.Sub, SizeText = sp.SizeText, Bar = sp.Bar, BarColor = sp.PillColor,
                    Pill = sp.Pill, PillColor = sp.PillColor, Icon = 3, Tag = sp,
                    DetailFn = delegate
                    {
                        Detail d = new Detail { Title = sp.Title, Pill = sp.Pill, PillColor = sp.PillColor, AdviceHead = "RESUMO", Advice = sp.Advice };
                        foreach (var kv in sp.Details) d.Add(kv.Key, kv.Value);
                        return d;
                    }
                };
                rows.Add(r);
            }
            List.SetItems(rows, true);
            ShowDetail();
        }

        void CopyAll()
        {
            if (string.IsNullOrEmpty(fullText)) return;
            try { Clipboard.SetText(fullText); Info(this, "Especificações do PC copiadas para a área de transferência!"); } catch { }
        }
    }
}

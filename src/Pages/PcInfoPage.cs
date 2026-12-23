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
        public double Bar, UpDays; public bool NoAlert;
        public int GoTab = -1;                 // aba do programa que resolve o problema (-1 = nenhuma)
        public string Link = "", ActionText = "";   // ou uma tela de Configurações do Windows
        public List<KeyValuePair<string, string>> Details = new List<KeyValuePair<string, string>>();
    }

    public class PcInfoPage : ListPage
    {
        List<PcSpec> specs = new List<PcSpec>();
        bool loading;
        int filter;
        string chipSig = "";
        string fullText = "";
        readonly FlatBtn btnAct, btnSave;

        public PcInfoPage() : base("Meu PC", "Saúde, hardware, discos e sistema — com atalhos para resolver o que estiver errado")
        {
            List.ColTitle = "COMPONENTE"; List.ColM1 = ""; List.ColM2 = ""; List.ColSize = "CAPACIDADE"; List.ColPill = "STATUS";
            FlatBtn copy = new FlatBtn("Copiar especificações", 0, Ico.CheckAll); copy.Click += delegate { CopyAll(); };
            FlatBtn re = new FlatBtn("", 0, Ico.Refresh); re.Tip = "Atualizar"; re.Click += delegate { Load(); };
            AddHead(re); AddHead(copy);
            btnAct = new FlatBtn("", 4, Ico.Sparkle); btnAct.Click += delegate { DoAction(); };
            btnSave = new FlatBtn("Salvar relatório (.txt)", 0, Ico.External); btnSave.Click += delegate { SaveReport(); };
            AddBtn(btnAct, true); AddBtn(btnSave, true);
            List.EmptyText = "Carregando informações do PC...";
            UpdateBtns();
        }
        protected override void OnSearch() { Rebuild(); }
        protected override void OnSelected() { ShowDetail(); UpdateBtns(); }

        PcSpec Sel() { return List.Selected != null ? List.Selected.Tag as PcSpec : null; }
        void UpdateBtns()
        {
            PcSpec sp = Sel();
            bool has = sp != null && sp.ActionText != "";
            btnAct.Visible = has; if (has) btnAct.Text = sp.ActionText;
            DoLayout();
        }

        void DoAction()
        {
            PcSpec sp = Sel(); if (sp == null) return;
            if (sp.GoTab >= 0) { MainForm mf = FindForm() as MainForm; if (mf != null) mf.ShowTab(sp.GoTab); return; }
            if (sp.Link != "")
            {
                try { Process.Start(new ProcessStartInfo(sp.Link) { UseShellExecute = true }); }
                catch (Exception ex) { Info(this, ex.Message); }
            }
        }

        void SaveReport()
        {
            if (string.IsNullOrEmpty(fullText)) return;
            try
            {
                using (SaveFileDialog d = new SaveFileDialog())
                {
                    d.Filter = "Texto (*.txt)|*.txt"; d.FileName = "PC-" + Environment.MachineName + "-" + DateTime.Now.ToString("yyyy-MM-dd") + ".txt";
                    d.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    File.WriteAllText(d.FileName, fullText, new UTF8Encoding(true));
                    Info(this, "Relatório salvo em:\n" + d.FileName);
                }
            }
            catch (Exception ex) { Info(this, "Não consegui salvar: " + ex.Message); }
        }

        // atalhos de ação para cada componente
        static void Decorate(List<PcSpec> list)
        {
            foreach (PcSpec sp in list)
            {
                if (sp.Title.StartsWith("Processador")) { sp.GoTab = 5; sp.ActionText = "Ver o que usa a CPU"; }
                else if (sp.Title.StartsWith("Placa de Vídeo")) { sp.GoTab = 4; sp.ActionText = "Abrir a aba GPU"; }
                else if (sp.Title == "Memória RAM") { sp.GoTab = 5; sp.ActionText = "Ver o que usa memória"; }
                else if (sp.Title.StartsWith("Disco")) { sp.GoTab = 2; sp.ActionText = "Liberar espaço (Limpeza)"; }
                else if (sp.Title.StartsWith("Placa-mãe")) { sp.Link = "ms-settings:about"; sp.ActionText = "Abrir Sobre o PC"; }
                else if (sp.Title.StartsWith("Sistema")) { sp.Link = "ms-settings:windowsupdate"; sp.ActionText = "Abrir o Windows Update"; }
            }
        }

        // resumo no topo: o que merece atenção agora
        static PcSpec Health(List<PcSpec> list)
        {
            List<string> alerts = new List<string>();
            string action = ""; int tab = -1;
            foreach (PcSpec sp in list)
            {
                if (sp.Title.StartsWith("Disco") && !sp.NoAlert && sp.Bar > 0.88) { alerts.Add(sp.Title + " está " + Math.Round(sp.Bar * 100) + "% cheio. Libere espaço na aba Limpeza."); if (tab < 0) { tab = 2; action = "Liberar espaço (Limpeza)"; } }
                else if (sp.Title == "Memória RAM" && sp.Bar > 0.85) { alerts.Add("A memória RAM está " + Math.Round(sp.Bar * 100) + "% em uso. Feche programas pesados (aba Processos ou Modo jogo)."); if (tab < 0) { tab = 5; action = "Ver o que usa memória"; } }
                else if (sp.Title.StartsWith("Processador") && sp.Bar > 0.85) alerts.Add("A CPU está com " + Math.Round(sp.Bar * 100) + "% de uso agora.");
                else if (sp.Title.StartsWith("Sistema") && sp.UpDays >= 7) alerts.Add("O PC está ligado há " + (int)sp.UpDays + " dias sem reiniciar. Reiniciar resolve lentidão e aplica atualizações.");
            }
            PcSpec h = new PcSpec
            {
                Title = "Saúde do PC", Pill = alerts.Count == 0 ? "Tudo certo" : alerts.Count + (alerts.Count == 1 ? " alerta" : " alertas"),
                PillColor = alerts.Count == 0 ? Theme.Green : Theme.Amber, SizeText = alerts.Count == 0 ? "OK" : "Atenção",
                Sub = alerts.Count == 0 ? "Disco, memória e tempo ligado dentro do normal" : alerts[0],
                Advice = alerts.Count == 0 ? "Nada preocupante agora: espaço em disco, memória e tempo ligado estão normais." : string.Join("\n\n", alerts.ToArray()),
                GoTab = tab, ActionText = action
            };
            return h;
        }

        static string Report(List<PcSpec> list)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== Relatório do PC — " + Environment.MachineName + " (" + DateTime.Now.ToString("dd/MM/yyyy HH:mm") + ") ===");
            foreach (PcSpec sp in list)
            {
                sb.AppendLine(); sb.AppendLine("## " + sp.Title + (sp.Pill != "" ? "  [" + sp.Pill + "]" : ""));
                if (sp.Sub != "") sb.AppendLine(sp.Sub);
                if (sp.Title == "Saúde do PC") sb.AppendLine(sp.Advice);
                foreach (KeyValuePair<string, string> kv in sp.Details) sb.AppendLine("  " + kv.Key + ": " + kv.Value.Replace("\n", " | "));
            }
            return sb.ToString();
        }

        public void Load()
        {
            if (loading) return;
            loading = true;
            if (specs.Count == 0) Sub.Text = "Lendo hardware e sistema...";
            Work.Run(delegate
            {
                List<PcSpec> res = new List<PcSpec>();
                try { res = Collect(); } catch (Exception ex) { Crash.Log(ex); }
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
                        Title = "Disco " + d.Name.TrimEnd(new[] { '\\' }) + (d.VolumeLabel != "" ? " (" + d.VolumeLabel + ")" : ""),
                        Sub = d.DriveFormat + "  ·  " + Fmt.Size(free) + " livres de " + Fmt.Size(tot),
                        SizeText = Fmt.Size(tot), Bar = frac,
                        Pill = Math.Round(frac * 100) + "% cheio", PillColor = frac > 0.88 ? Theme.Red : (frac > 0.7 ? Theme.Amber : Theme.Green),
                        Advice = frac > 0.85 ? "Disco quase cheio (" + Fmt.Size(free) + " livres). Use as abas Scanner e Limpeza para liberar espaço." : "Espaço saudável: " + Fmt.Size(free) + " disponíveis."
                    };
                    dsp.NoAlert = d.DriveType != DriveType.Fixed; // DVD cheio ou pendrive de dados não é problema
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
                try { if (os["LastBootUpTime"] != "") osp.UpDays = (DateTime.Now - ManagementDateTimeConverter.ToDateTime(os["LastBootUpTime"])).TotalDays; } catch { }
                osp.Details.Add(new KeyValuePair<string, string>("SISTEMA", os["Caption"] + " (" + os["OSArchitecture"] + ")"));
                osp.Details.Add(new KeyValuePair<string, string>("VERSÃO / BUILD", os["Version"] + " (Build " + os["BuildNumber"] + ")"));
                if (up != "") osp.Details.Add(new KeyValuePair<string, string>("TEMPO LIGADO", up));
                list.Add(osp);
                all.AppendLine("SO: " + os["Caption"] + " " + os["OSArchitecture"] + " (Build " + os["BuildNumber"] + ")");
            }

            Decorate(list);
            list.Insert(0, Health(list));
            fullText = Report(list);
            return list;
        }

        static int SpecIcon(string title)
        {
            if (title == "Saúde do PC") return Ico.Gauge;
            if (title.StartsWith("Processador") || title == "Memória RAM") return Ico.Chip;
            if (title.StartsWith("Placa de Vídeo")) return Ico.Layers;
            if (title.StartsWith("Disco")) return Ico.Folder;
            return Ico.Monitor;
        }

        public void Rebuild()
        {
            Sub.Text = Environment.MachineName + "  ·  " + Environment.UserName + "  ·  " + Math.Max(0, specs.Count - 1) + " componentes" + (specs.Count > 0 ? "  ·  " + specs[0].Pill.ToLowerInvariant() : "");
            string sig = filter + "|" + specs.Count;
            if (sig != chipSig)
            {
                chipSig = sig;
                ClearChips();
                Chip("Tudo", filter == 0, delegate { filter = 0; Rebuild(); });
                Chip("Hardware", filter == 1, delegate { filter = 1; Rebuild(); });
                Chip("Discos", filter == 2, delegate { filter = 2; Rebuild(); });
                Chip("Sistema", filter == 3, delegate { filter = 3; Rebuild(); });
                DoLayout();
            }

            string q = Search.Text.Trim().ToLowerInvariant();
            IEnumerable<PcSpec> v = specs;
            if (filter == 1) v = v.Where(s => s.Title.StartsWith("Processador") || s.Title.StartsWith("Placa de Vídeo") || s.Title == "Memória RAM" || s.Title.StartsWith("Placa-mãe"));
            else if (filter == 2) v = v.Where(s => s.Title.StartsWith("Disco"));
            else if (filter == 3) v = v.Where(s => s.Title == "Saúde do PC" || s.Title.StartsWith("Sistema"));
            if (q != "") v = v.Where(s => (s.Title + " " + s.Sub + " " + s.Advice).ToLowerInvariant().Contains(q));
            List<Row> rows = new List<Row>();
            foreach (PcSpec sp0 in v)
            {
                PcSpec sp = sp0;
                Row r = new Row
                {
                    Title = sp.Title, Sub = sp.Sub, SizeText = sp.SizeText, Bar = sp.Bar, Pct = sp.Bar > 0 ? sp.Bar * 100.0 : -1, BarColor = sp.PillColor,
                    Pill = sp.Pill, PillColor = sp.PillColor, StripeColor = sp.PillColor, Icon = 3, VectorIcon = SpecIcon(sp.Title), Tag = sp,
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
            ShowDetail(); UpdateBtns();
        }

        void CopyAll()
        {
            if (string.IsNullOrEmpty(fullText)) return;
            try { Clipboard.SetText(fullText); Toast("Especificações do PC copiadas"); } catch { }
        }
    }
}

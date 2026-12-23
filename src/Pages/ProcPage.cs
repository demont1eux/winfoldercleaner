using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // ===================================================================== PROCESSOS
    public class ProcPage : ListPage
    {
        List<ProcInfo> procs = new List<ProcInfo>();
        int filter, sort; FlatBtn btnKill, btnOpen, btnPrio, btnEco;
        HashSet<string> startupNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        bool refreshing;
        string chipSig = "";

        public ProcPage() : base("Processos", "Separe processos essenciais do Windows dos apps em segundo plano que podem ser fechados")
        {
            List.ColTitle = "PROCESSO"; List.ColM1 = ""; List.ColM2 = "CPU"; List.ColSize = "MEMÓRIA"; List.ColPill = "TIPO";
            btnKill = new FlatBtn("Encerrar processo", 2, Ico.Close); btnKill.Click += delegate { Kill(); };
            btnOpen = new FlatBtn("Abrir local", 0, Ico.External); btnOpen.Click += delegate { ProcInfo p = Sel2(); if (p != null && p.Path != "" && File.Exists(p.Path)) OpenInExplorer(p.Path); };
            btnPrio = new FlatBtn("Prioridade", 0, Ico.Gauge); btnPrio.Dropdown = true; btnPrio.Tip = "Mudar a prioridade de CPU do programa (vale até ele fechar)";
            btnPrio.Click += delegate { ShowPriorityMenu(); };
            btnEco = new FlatBtn("Modo eficiência", 1, Ico.Power); btnEco.Tip = "Roda o programa com prioridade baixa e economia de energia (EcoQoS), como no Gerenciador de Tarefas do Windows 11";
            btnEco.Click += delegate { ToggleEco(); };
            AddBtn(btnKill, true); AddBtn(btnPrio, false); AddBtn(btnEco, false); AddBtn(btnOpen, true);
            FlatBtn re = new FlatBtn("", 0, Ico.Refresh); re.Tip = "Atualizar"; re.Click += delegate { RefreshAsync(); };
            AddHead(re);
            timer.Interval = 4000; timer.Tick += delegate { if (Visible && Activity.Active) RefreshAsync(); };
            List.EmptyText = "Nenhum processo encontrado.";
        }
        protected override void OnSearch() { Rebuild(); }

        public void Begin()
        {
            RefreshAsync();
            if (!timer.Enabled) timer.Start();
        }

        public void RefreshAsync()
        {
            if (refreshing) return;
            refreshing = true;
            Work.Run(delegate
            {
                try
                {
                    if (startupNames.Count == 0)
                    {
                        HashSet<string> sn = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (StartupItem s in SysInfo.Startup()) sn.Add(Path.GetFileNameWithoutExtension(s.Exe ?? ""));
                        startupNames = sn;
                    }
                }
                catch { }
                List<ProcInfo> raw = new List<ProcInfo>();
                try { raw = SysInfo.Processes(true); } catch (Exception ex) { Crash.Log(ex); }
                List<ProcInfo> grouped = raw.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Select(g =>
                {
                    ProcInfo f = new ProcInfo(); f.Name = g.Key; f.Pid = g.First().Pid; f.Count = g.Count(); f.Mem = g.Sum(x => x.Mem); f.Cpu = g.Sum(x => x.Cpu);
                    f.Path = g.Select(x => x.Path).FirstOrDefault(x => !string.IsNullOrEmpty(x)) ?? "";
                    f.HasWindow = g.Any(x => x.HasWindow);
                    f.Category = g.Select(x => x.Category).FirstOrDefault(x => x != "software") ?? g.First().Category;
                    f.Essential = g.Any(x => x.Essential);
                    DateTime? st = null; foreach (ProcInfo x in g) if (x.Start.HasValue && (!st.HasValue || x.Start.Value < st.Value)) st = x.Start; f.Start = st;
                    return f;
                }).ToList();
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        procs = grouped; refreshing = false;
                        Rebuild();
                    });
                }
                catch { refreshing = false; }
            });
        }

        public void Rebuild()
        {
            int canClose = procs.Count(p => !p.HasWindow && !p.Essential && p.Category != "driver");
            int win = procs.Count(p => p.HasWindow);
            int drv = procs.Count(p => p.Category == "driver");
            int ess = procs.Count(p => p.Essential || p.Category == "windows");
            long mem = procs.Sum(p => p.Mem);
            Sub.Text = procs.Count + " processos  ·  " + canClose + " em segundo plano (podem fechar)  ·  " + Fmt.Size(mem) + " RAM";

            string sig = filter + "|" + sort + "|" + procs.Count + "," + canClose + "," + win + "," + drv + "," + ess;
            if (sig != chipSig)
            {
                chipSig = sig;
                ClearChips();
                Chip("Todos (" + procs.Count + ")", filter == 0, delegate { filter = 0; Rebuild(); });
                Chip("Podem fechar (" + canClose + ")", filter == 1, delegate { filter = 1; Rebuild(); });
                Chip("Com janela (" + win + ")", filter == 2, delegate { filter = 2; Rebuild(); });
                Chip("Drivers (" + drv + ")", filter == 3, delegate { filter = 3; Rebuild(); });
                Chip("Windows (" + ess + ")", filter == 4, delegate { filter = 4; Rebuild(); });
                ChipLabel("Ordenar:");
                Chip("Memória", sort == 0, delegate { sort = 0; Rebuild(); });
                Chip("CPU", sort == 1, delegate { sort = 1; Rebuild(); });
                Chip("Mais antigos", sort == 2, delegate { sort = 2; Rebuild(); });
                DoLayout();
            }

            string q = Search.Text.Trim().ToLowerInvariant();
            IEnumerable<ProcInfo> v = procs;
            if (filter == 1) v = v.Where(p => !p.HasWindow && !p.Essential && p.Category != "driver");
            else if (filter == 2) v = v.Where(p => p.HasWindow);
            else if (filter == 3) v = v.Where(p => p.Category == "driver");
            else if (filter == 4) v = v.Where(p => p.Essential || p.Category == "windows");
            if (q != "") v = v.Where(p => (p.Name + " " + p.Path).ToLowerInvariant().Contains(q));

            if (sort == 1) v = v.OrderByDescending(p => p.Cpu).ThenByDescending(p => p.Mem);
            else if (sort == 2) v = v.OrderBy(p => p.Start ?? DateTime.MinValue).ThenByDescending(p => p.Mem);
            else v = v.OrderByDescending(p => p.Mem);

            long totalMem = Math.Max(1, mem);
            List<Row> rows = new List<Row>();
            foreach (ProcInfo p0 in v.Take(300))
            {
                ProcInfo p = p0;
                Row r = new Row(); r.Title = p.Name + (p.Count > 1 ? "  ×" + p.Count : ""); r.Icon = 3; r.IconPath = p.Path; r.Tag = p.Name;
                string up = p.Start.HasValue ? "aberto há " + Fmt.Dur(DateTime.Now - p.Start.Value) : (p.Essential ? "desde o boot" : "");
                r.Sub = (up != "" ? up + "  ·  " : "") + (p.Path != "" ? p.Path : (p.Essential ? "processo protegido do Windows" : "caminho protegido pelo sistema"));
                r.M2 = p.Cpu >= 0.1 ? p.Cpu.ToString("0.0") + "%" : "0%"; r.M2Color = p.Cpu >= 10 ? Theme.Amber : Theme.Muted;
                r.SizeText = Fmt.Size(p.Mem);
                r.Pct = p.Mem > 0 ? Math.Min(100.0, 100.0 * p.Mem / totalMem) : -1;
                r.Bar = r.Pct >= 0 ? r.Pct / 100.0 : 0; r.BarColor = p.Mem > 1L << 30 ? Theme.Amber : Theme.Accent;

                if (p.Essential) { r.Pill = "Essencial"; r.PillColor = Theme.Muted; }
                else if (p.Category == "driver") { r.Pill = "Driver"; r.PillColor = Theme.Purple; }
                else if (p.Category == "game") { r.Pill = "Jogo"; r.PillColor = Theme.Green; }
                else if (p.HasWindow) { r.Pill = "Com janela"; r.PillColor = Theme.Blue; }
                else { r.Pill = "Pode fechar"; r.PillColor = Theme.Amber; }
                r.StripeColor = r.PillColor;
                r.DetailFn = delegate { return Build(p); };
                rows.Add(r);
            }
            List.SetItems(rows, true);
            ShowDetail(); UpdateBtns();
        }

        Detail Build(ProcInfo p)
        {
            Detail d = new Detail(); d.Title = p.Name;
            if (p.Essential) { d.Pill = "Essencial do Windows"; d.PillColor = Theme.Muted; }
            else if (p.Category == "driver") { d.Pill = "Driver / Hardware"; d.PillColor = Theme.Purple; }
            else if (p.Category == "game") { d.Pill = "Jogo / Launcher"; d.PillColor = Theme.Green; }
            else if (p.HasWindow) { d.Pill = "App aberto com janela"; d.PillColor = Theme.Blue; }
            else { d.Pill = "Segundo plano · Pode fechar"; d.PillColor = Theme.Amber; }

            d.AdviceHead = "O QUE É";
            string kd = SysInfo.DescribeExe(p.Name);
            if (kd != "") d.Advice = kd;
            else if (p.Essential) d.Advice = "Processo essencial do Windows. Encerrar pode causar tela azul ou travamento; o botão fica bloqueado por segurança.";
            else if (p.Category == "driver") d.Advice = "Serviço de driver (vídeo, áudio ou periférico). Só encerre se estiver com problema; ele pode reiniciar sozinho.";
            else if (p.HasWindow) d.Advice = "App aberto com janela. Se não estiver usando, feche pela janela para liberar memória.";
            else d.Advice = "Roda em segundo plano sem janela (atualizador, launcher ou serviço). Se não estiver usando, pode encerrar para liberar RAM. Para não abrir mais ao ligar o PC, desative na aba Inicialização.";

            string who = "";
            try { if (p.Path != "" && File.Exists(p.Path)) { FileVersionInfo vi = FileVersionInfo.GetVersionInfo(p.Path); who = (vi.ProductName ?? "") + (string.IsNullOrWhiteSpace(vi.CompanyName) ? "" : "  ·  " + vi.CompanyName); } } catch { }
            d.Add("FABRICANTE / PRODUTO", who.Trim());
            d.Add("ABERTO EM", p.Start.HasValue ? p.Start.Value.ToString("dd/MM/yyyy HH:mm:ss") + " (" + Fmt.Dur(DateTime.Now - p.Start.Value) + ")" : "Protegido pelo sistema (iniciado com o Windows ou requer administrador)");
            d.Add("INICIA COM O WINDOWS?", startupNames.Contains(p.Name) ? "Sim: está na aba Inicialização." : "Não está na lista de inicialização.");
            d.Add("USO AGORA", "Memória: " + Fmt.Size(p.Mem) + "\nCPU: " + p.Cpu.ToString("0.0") + "%" + (p.Count > 1 ? "\nInstâncias: " + p.Count : ""));
            d.Path = p.Path;
            return d;
        }
        void UpdateBtns()
        {
            ProcInfo p = Sel2(); btnKill.Enabled = p != null && !p.Essential; btnOpen.Enabled = p != null && p.Path != "";
            bool tunable = p != null && !p.Essential && p.Category != "driver";
            btnPrio.Enabled = tunable; btnEco.Enabled = tunable;
        }
        ProcInfo Sel2() { string n = List.Selected != null ? List.Selected.Tag as string : null; return n == null ? null : procs.FirstOrDefault(x => x.Name == n); }
        protected override void OnSelected() { ShowDetail(); UpdateBtns(); }

        void ShowPriorityMenu()
        {
            ProcInfo p = Sel2(); if (p == null || p.Essential) return;
            ContextMenuStrip m = Theme.Menu();
            for (int i = 0; i < ProcTune.PriorityNames.Length; i++)
            {
                int k = i;
                Theme.Item(m, (k == 2 ? "✓  " : "     ") + ProcTune.PriorityNames[k] + (k == 2 ? "  (padrão)" : ""), delegate { SetPriority(p, k); });
            }
            m.Show(btnPrio, new Point(0, btnPrio.Height));
        }

        public override void RefreshTheme() { Rebuild(); base.RefreshTheme(); }

        void SetPriority(ProcInfo p, int idx)
        {
            if (idx == 4 && !Confirm(this, "Prioridade Alta pode deixar o resto do PC lento se o programa usar muita CPU. Aplicar em \"" + p.Name + "\"?\n\nVale só até ele fechar.", "Prioridade alta", true, "Aplicar Alta", "Cancelar")) return;
            int fail; int ok = ProcTune.SetPriority(p.Name, idx, out fail);
            Sub.Text = ok > 0 ? "\"" + p.Name + "\": prioridade " + ProcTune.PriorityNames[idx].ToLowerInvariant() + " em " + ok + " processo(s). " + ProcTune.PriorityNote(idx) : "Não consegui mudar a prioridade (acesso negado). Tente como administrador.";
            if (fail > 0 && ok > 0) Sub.Text += "  " + fail + " negado(s).";
            if (ok > 0) Toast(p.Name + ": prioridade " + ProcTune.PriorityNames[idx].ToLowerInvariant());
            else Toast("Acesso negado ao mudar prioridade", ToastKind.Warning);
        }

        void ToggleEco()
        {
            ProcInfo p = Sel2(); if (p == null || p.Essential) return;
            DialogResult r = AppDialog.AskYesNoCancel(this, "Ligar o Modo de Eficiência em \"" + p.Name + "\"?\n\n• Ligar: reduz prioridade e energia (EcoQoS)\n• Desligar: volta ao comportamento normal\n\nVale só até o programa fechar.", "Modo de eficiência", "Ligar eficiência", "Desligar", "Cancelar");
            if (r == DialogResult.Cancel) return;
            bool on = r == DialogResult.Yes;
            int fail; int ok = ProcTune.SetEfficiency(p.Name, on, out fail);
            Sub.Text = ok > 0 ? "\"" + p.Name + "\": modo de eficiência " + (on ? "ligado" : "desligado") + " em " + ok + " processo(s)." : "Não consegui mudar o modo de eficiência (acesso negado ou Windows antigo).";
            if (ok > 0 && fail > 0) Sub.Text += "  " + fail + " negado(s).";
            if (ok > 0) Toast(p.Name + ": modo de eficiência " + (on ? "ligado" : "desligado"));
            else Toast("Não foi possível alterar o modo de eficiência", ToastKind.Warning);
        }

        void Kill()
        {
            ProcInfo p = Sel2(); if (p == null || p.Essential) return;
            if (!Confirm(this, "Encerrar \"" + p.Name + "\"" + (p.Count > 1 ? " (" + p.Count + " instâncias)" : "") + "?\n\nO que não foi salvo nele será perdido.", "Encerrar processo", true, "Encerrar", "Cancelar")) return;
            int fail = 0;
            foreach (Process x in Process.GetProcessesByName(p.Name)) { try { x.Kill(); } catch { fail++; } }
            if (fail > 0) AppDialog.Info(this, "Alguns processos não puderam ser encerrados (acesso negado). Tente abrindo o WinFolderCleaner como administrador.", "Acesso negado", Ico.Close, Theme.Amber);
            Thread.Sleep(200); RefreshAsync();
        }
    }
}

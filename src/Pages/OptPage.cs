using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WinFolderCleanerApp
{
    // ===================================================================== OTIMIZAÇÃO
    public class OptPage : ListPage
    {
        class Info2 { public string Title = "", Sub = "", Value = "", Pill = "", Advice = "", Link = ""; public bool Warn; }

        int mode, gamerFilter, dupFilter, driverFilter; bool busy;
        string cat = "Recomendados", chipSig = "";
        List<DriverItem> drivers = new List<DriverItem>(); string driverNote = ""; bool driversScanned;
        List<Tweak> tweaks = new List<Tweak>();
        readonly Dictionary<string, bool> applied = new Dictionary<string, bool>();
        readonly HashSet<string> marked = new HashSet<string>();
        List<RunningApp> apps = new List<RunningApp>();
        List<GameMode.DetectedGame> detectedGames = new List<GameMode.DetectedGame>();
        List<GameMode.GameProfile> gameProfiles = new List<GameMode.GameProfile>();
        List<GameMode.GameSession> gameSessions = new List<GameMode.GameSession>();
        GameMode.GameSession activeSession;
        DateTime activeSessionStart;
        int sessionSamples; double sessionCpuSum;
        readonly System.Windows.Forms.Timer sessionTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        List<Info2> netSpeed = new List<Info2>(), netStab = new List<Info2>();
        List<DupGroup> dupGroups = new List<DupGroup>();
        List<OrphanItem> orphanItems = new List<OrphanItem>();
        RepoReport repoRep;
        readonly List<MaintTask> maint = Maintenance.All();
        readonly FlatBtn btnMain, btnSecond, btnOpen, btnThird;
        readonly TabStrip modeTabs = new TabStrip();

        public OptPage() : base("Otimização", "Ajustes seguros e reversíveis, Modo Gamer, rede, manutenção, duplicados e drivers")
        {
            List.ColTitle = "ITEM"; List.ColM1 = ""; List.ColM2 = ""; List.ColSize = "VALOR"; List.ColPill = "SITUAÇÃO";

            modeTabs.Items = new string[] { "Ajustes", "Modo Gamer", "Rede", "Manutenção", "Duplicados", "Drivers" };
            modeTabs.Changed += delegate(int k) { SetMode(k); };
            Extra = modeTabs;
            ExtraH = Theme.Sx(34);
            ExtraAboveChips = true;

            btnMain = new FlatBtn("", 4, Ico.Sparkle); btnSecond = new FlatBtn("", 0, Ico.Refresh); btnThird = new FlatBtn("Configurações de rede", 0, Ico.External); btnOpen = new FlatBtn("Abrir configuração", 0, Ico.External);
            btnMain.Click += delegate { Main(); }; btnSecond.Click += delegate { Second(); };
            btnThird.Click += delegate { Third(); };
            btnOpen.Click += delegate
            {
                if (mode == 5)
                {
                    DriverItem d = List.Selected != null ? List.Selected.Tag as DriverItem : null;
                    if (d != null)
                    {
                        string query = !string.IsNullOrEmpty(d.HardwareId) ? d.HardwareId : d.Device;
                        Open("https://www.catalog.update.microsoft.com/Search.aspx?q=" + Uri.EscapeDataString(query));
                        return;
                    }
                }
                Info2 i = List.Selected != null ? List.Selected.Tag as Info2 : null;
                if (i != null && i.Link != "") Open(i.Link);
            };
            AddBtn(btnMain, true); AddBtn(btnSecond, true); AddBtn(btnThird, true); AddBtn(btnOpen, true);
            List.CheckedChanged += delegate(object s, EventArgs ev)
            {
                Row r = (Row)s;
                Tweak t = r.Tag as Tweak; if (t != null) { if (r.Checked) marked.Add(t.Id); else marked.Remove(t.Id); }
                RunningApp a = r.Tag as RunningApp; if (a != null) a.Checked = r.Checked;
                DupFile df = r.Tag as DupFile; if (df != null) { if (r.Checked) markedDup.Add(df.Path); else markedDup.Remove(df.Path); }
                OrphanItem oi = r.Tag as OrphanItem; if (oi != null) { if (r.Checked) markedDup.Add(oi.Path); else markedDup.Remove(oi.Path); }
                UpdateBtns();
            };
            sessionTimer.Tick += delegate { SampleActiveSession(); };
        }
        readonly HashSet<string> markedDup = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        protected override void OnSearch() { Rebuild(); }
        protected override void OnSelected() { ShowDetail(); UpdateBtns(); }
        public override void RefreshTheme() { Rebuild(); base.RefreshTheme(); }

        void RefreshApplied() { applied.Clear(); foreach (Tweak t in tweaks) applied[t.Id] = Optimizer.IsApplied(t); }
        bool On(Tweak t) { bool v; return applied.TryGetValue(t.Id, out v) && v; }

        public void Load()
        {
            tweaks = Optimizer.All();
            RefreshApplied();
            marked.Clear();
            foreach (Tweak t in tweaks) if (t.Recommended && !On(t) && t.BlockedReason() == null) marked.Add(t.Id);
            Rebuild();
        }

        // roda o trabalho com a tela grande de andamento (barra, o que está fazendo agora, cancelar)
        void RunOp(Op op, Action<Op> work, Action<Op> after)
        {
            if (busy) return;
            busy = true; UpdateBtns();
            bool ok = ProgressPanel.Go(op, work, delegate(Op o) { busy = false; if (after != null) after(o); Rebuild(); });
            if (!ok) { busy = false; UpdateBtns(); }
        }

        void SetMode(int m)
        {
            if (busy) return;
            mode = m;
            if (m == 1) RefreshGameModeData();
            Rebuild();
            if (m == 5 && !driversScanned && Ctx.IsWindows) ScanDriversQuiet();
        }

        void ScanDriversQuiet()
        {
            if (busy) return;
            busy = true; UpdateBtns();
            SetBusy("Auditando drivers e dispositivos em segundo plano...");
            Work.Run(delegate
            {
                string note = "";
                List<DriverItem> res = null;
                try { res = DriverAudit.Scan(out note); } catch { res = new List<DriverItem>(); }
                Work.Post(this, delegate
                {
                    busy = false; SetBusy(null);
                    if (res != null) { drivers = res; driverNote = note; driversScanned = true; }
                    if (mode == 5) Rebuild(); else UpdateBtns();
                });
            });
        }

        void RefreshGameModeData()
        {
            apps = GameMode.Running();
            detectedGames = GameMode.DetectRunningGames();
            gameProfiles = GameMode.LoadProfiles();
            gameSessions = GameMode.LoadSessions();
        }

        void SampleActiveSession()
        {
            if (activeSession == null) { sessionTimer.Stop(); return; }
            Work.Run(delegate
            {
                HwSnapshot hw = HwMonitor.Capture(false);
                Work.Post(this, delegate
                {
                    if (activeSession == null) return;
                    sessionSamples++;
                    sessionCpuSum += hw.CpuUsagePct;
                    activeSession.AvgCpuPct = Math.Round(sessionCpuSum / sessionSamples, 1);
                    if (hw.CpuTempC.HasValue && hw.CpuTempC.Value > activeSession.PeakCpuTempC) activeSession.PeakCpuTempC = hw.CpuTempC.Value;
                    if (hw.GpuTempC.HasValue && hw.GpuTempC.Value > activeSession.PeakGpuTempC) activeSession.PeakGpuTempC = hw.GpuTempC.Value;
                    if (hw.RamUsagePct > activeSession.PeakRamPct) activeSession.PeakRamPct = (int)Math.Round(hw.RamUsagePct);
                    if (hw.VramUsedBytes > activeSession.PeakVramBytes) activeSession.PeakVramBytes = hw.VramUsedBytes;
                    activeSession.DurationSec = Math.Max(1, (int)(DateTime.Now - activeSessionStart).TotalSeconds);
                    if (mode == 1 && Visible) UpdateBtns();
                });
            });
        }

        static int TweakIcon(string cat)
        {
            if (cat == "Privacidade") return Ico.Shield;
            if (cat == "Interface") return Ico.Monitor;
            if (cat == "Restauração") return Ico.History;
            return Ico.Sparkle;
        }

        void BuildModeChips()
        {
            string sig = mode + "|" + cat + "|" + gamerFilter + "|" + dupFilter + "|" + driverFilter + "|" +
                detectedGames.Count + "," + apps.Count + "," + gameProfiles.Count + "," + gameSessions.Count + "|" +
                dupGroups.Count + "," + orphanItems.Count + "," + (repoRep != null && repoRep.Ok ? 1 : 0) + "|" +
                drivers.Count + "," + driversScanned;
            if (sig == chipSig) return;
            chipSig = sig;
            ClearChips();
            if (mode == 0)
            {
                ChipLabel("Filtrar:");
                List<string> cats = new List<string> { "Recomendados", "Todos" };
                foreach (string c in new[] { "Desempenho", "Privacidade", "Interface", "Restauração" }) if (tweaks.Any(t => t.Category == c)) cats.Add(c);
                foreach (string c in cats) { string cc = c; Chip(c, cat == cc, delegate { cat = cc; Rebuild(); }); }
            }
            else if (mode == 1)
            {
                ChipLabel("Exibir:");
                Chip("Tudo", gamerFilter == 0, delegate { gamerFilter = 0; Rebuild(); });
                Chip("Apps em 2º plano (" + apps.Count + ")", gamerFilter == 1, delegate { gamerFilter = 1; Rebuild(); });
                Chip("Jogos (" + detectedGames.Count + ")", gamerFilter == 2, delegate { gamerFilter = 2; Rebuild(); });
                Chip("Perfis (" + gameProfiles.Count + ")", gamerFilter == 3, delegate { gamerFilter = 3; Rebuild(); });
                Chip("Sessões (" + Math.Min(10, gameSessions.Count) + ")", gamerFilter == 4, delegate { gamerFilter = 4; Rebuild(); });
            }
            else if (mode == 4)
            {
                ChipLabel("Ferramenta:");
                Chip("Tudo", dupFilter == 0, delegate { dupFilter = 0; Rebuild(); });
                Chip("Duplicados (" + dupGroups.Sum(g => Math.Max(0, g.Files.Count - 1)) + ")", dupFilter == 1, delegate { dupFilter = 1; Rebuild(); });
                Chip("Órfãos (" + orphanItems.Count + ")", dupFilter == 2, delegate { dupFilter = 2; Rebuild(); });
                Chip("GitHub", dupFilter == 3, delegate { dupFilter = 3; Rebuild(); });
            }
            else if (mode == 5 && driversScanned)
            {
                int attn = drivers.Count(d => d.Status != "OK");
                ChipLabel("Filtrar:");
                Chip("Tudo (" + drivers.Count + ")", driverFilter == 0, delegate { driverFilter = 0; Rebuild(); });
                Chip("Com atenção (" + attn + ")", driverFilter == 1, delegate { driverFilter = 1; Rebuild(); });
                Chip("Integridade", driverFilter == 2, delegate { driverFilter = 2; Rebuild(); });
            }
            else
            {
                ChipLabel(mode == 2 ? "Diagnóstico de rede em tempo real (somente leitura)" : "Ferramentas oficiais do Windows com progresso na tela");
            }
        }

        void Rebuild()
        {
            if (modeTabs.Active != mode) { modeTabs.Active = mode; modeTabs.Invalidate(); }
            BuildModeChips();
            DoLayout();
            string q = Search.Text.Trim().ToLowerInvariant();
            List<Row> rows = new List<Row>();
            if (mode == 0)
            {
                WinInfo wi = WinInfo.Current();
                int recAvail = tweaks.Count(t => t.Recommended && !On(t) && t.BlockedReason() == null);
                Sub.Text = wi.Display + (wi.LooksModified ? "  ·  sistema modificado (" + string.Join(", ", wi.ModHints.ToArray()) + ")" : "") +
                    "  ·  " + (recAvail > 0 ? recAvail + " recomendados disponíveis" : "todos os recomendados aplicados") + "  ·  100% reversível";
                List.EmptyText = cat == "Recomendados"
                    ? "Os ajustes recomendados já estão aplicados\nUse os filtros acima para explorar ajustes opcionais ou restaurar recursos."
                    : "Nenhum ajuste nesta categoria.";
                foreach (Tweak x in tweaks)
                {
                    Tweak t = x; bool on = On(t); string blocked = t.BlockedReason();
                    if (cat == "Recomendados" && !(t.Recommended || blocked != null)) continue;
                    if (cat != "Recomendados" && cat != "Todos" && t.Category != cat) continue;
                    Row r = new Row { Title = t.Title, Sub = t.Category + "  ·  " + t.Sub, Tag = t, Icon = 3, VectorIcon = TweakIcon(t.Category), Checkable = !on && blocked == null, Checked = !on && blocked == null && marked.Contains(t.Id) };
                    r.Pill = blocked != null ? "Bloqueado" : (on ? "Já aplicado" : (t.Recommended ? "Recomendado" : (t.IsRestore ? "Restaurar" : "Opcional")));
                    r.PillColor = blocked != null ? Theme.Amber : (on ? Theme.Green : (t.Recommended ? Theme.Blue : Theme.Muted));
                    r.StripeColor = r.PillColor;
                    r.DetailFn = delegate
                    {
                        Detail d = new Detail { Title = t.Title, Pill = r.Pill, PillColor = r.PillColor, AdviceHead = "O QUE MUDA", Advice = t.Changes };
                        if (blocked != null) d.Add("POR QUE ESTÁ BLOQUEADO", blocked);
                        d.Add("O QUE VOCÊ GANHA", t.Benefits);
                        d.Add("RISCO / OBSERVAÇÃO", t.Risks);
                        d.Add("COMO DESFAZER", t.UndoNote);
                        return d;
                    };
                    rows.Add(r);
                }
            }
            else if (mode == 1)
            {
                HwSnapshot hw = HwMonitor.Capture(false);
                Sub.Text = "Modo Gamer · RAM: " + hw.RamUsagePct + "% (" + Fmt.Size(hw.RamUsedBytes) + ") · CPU: " + hw.CpuUsagePct + "%" +
                    (hw.CpuTempC.HasValue ? " · Temp: " + hw.CpuTempC.Value + " °C" : "") +
                    (activeSession != null ? " · Gravando sessão: " + activeSession.GameName + " (" + activeSession.DurationSec + "s)" : " · Jogos detectados: " + detectedGames.Count);
                List.EmptyText = "Nenhum jogo ou app em 2º plano detectado\nAbra um jogo ou clique em 'Detectar jogos / atualizar' abaixo.";

                if (gamerFilter == 0 || gamerFilter == 2)
                foreach (GameMode.DetectedGame g in detectedGames)
                {
                    GameMode.DetectedGame dg = g;
                    rows.Add(new Row
                    {
                        Title = dg.Name,
                        Sub = "Jogo detectado  ·  " + dg.Exe + ".exe  ·  " + (dg.HasProfile ? "Perfil salvo" : "Sem perfil ainda"),
                        Tag = dg,
                        Icon = 3,
                        IconPath = dg.Path,
                        SizeText = Fmt.Size(dg.VramBytes),
                        Pill = dg.HasProfile ? "Perfil OK" : "Em execução",
                        PillColor = dg.HasProfile ? Theme.Green : Theme.Accent,
                        StripeColor = Theme.Accent,
                        DetailFn = delegate
                        {
                            Detail d = new Detail { Title = dg.Name, Pill = "Jogo em execução", PillColor = Theme.Accent, AdviceHead = "O QUE VOCÊ PODE FAZER", Advice = "Salve um perfil para este jogo ou inicie uma sessão monitorada para registrar uso médio de CPU, temperaturas e pico de RAM/VRAM." };
                            d.Add("EXECUTÁVEL", dg.Exe + ".exe");
                            d.Add("VRAM EM USO", Fmt.Size(dg.VramBytes));
                            return d;
                        }
                    });
                }

                if (gamerFilter == 0 || gamerFilter == 1)
                foreach (RunningApp x in apps)
                {
                    RunningApp a = x;
                    Row r = new Row { Title = a.Info.Title, Sub = "Em 2º plano  ·  " + a.Info.Note, Tag = a, Icon = 3, IconPath = a.Path, Checkable = true, Checked = a.Checked, SizeText = Fmt.Size(a.Mem), Pill = "Pode fechar", PillColor = Theme.Blue, StripeColor = Theme.Blue };
                    r.DetailFn = delegate
                    {
                        Detail d = D(a.Info.Title, a.Info.Note + (a.Info.Force ? "\n\nÉ encerrado se não fechar sozinho." : "\n\nSó recebe o pedido para fechar. Se continuar aberto, feche você mesmo."));
                        d.Pill = "App em 2º plano"; d.PillColor = Theme.Blue;
                        d.Add("REVERSIBILIDADE", "Depois de jogar, clique em 'Reabrir fechados' para iniciar estes apps novamente.");
                        return d;
                    };
                    rows.Add(r);
                }

                if (gamerFilter == 0 || gamerFilter == 3)
                foreach (GameMode.GameProfile gp in gameProfiles)
                {
                    GameMode.GameProfile p = gp;
                    rows.Add(new Row
                    {
                        Title = p.Name,
                        Sub = "Perfil salvo  ·  " + p.Exe + ".exe · HUD: " + p.HudPreset + (p.CloseBgApps ? " · Fecha apps" : "") + (p.HighPerfPower ? " · Alto desempenho" : ""),
                        Tag = p,
                        Icon = 3,
                        VectorIcon = Ico.Power,
                        SizeText = p.TargetFps > 0 ? p.TargetFps + " FPS" : "Livre",
                        Pill = "Perfil",
                        PillColor = Theme.Purple,
                        StripeColor = Theme.Purple,
                        DetailFn = delegate
                        {
                            Detail d = new Detail { Title = "Perfil: " + p.Name, Pill = "Perfil salvo", PillColor = Theme.Purple, AdviceHead = "CONFIGURAÇÃO DO PERFIL", Advice = "Aplica automaticamente as preferências definidas ao iniciar uma sessão para este jogo." };
                            d.Add("EXECUTÁVEL", p.Exe + ".exe");
                            d.Add("PRESET HUD", p.HudPreset);
                            d.Add("AÇÕES", "Fechar apps em segundo plano: " + (p.CloseBgApps ? "Sim" : "Não") + "\nPlano Alto Desempenho: " + (p.HighPerfPower ? "Sim" : "Não"));
                            return d;
                        }
                    });
                }

                if (gamerFilter == 0 || gamerFilter == 4)
                foreach (GameMode.GameSession gs in gameSessions.Take(10))
                {
                    GameMode.GameSession s = gs;
                    rows.Add(new Row
                    {
                        Title = s.GameName,
                        Sub = "Sessão " + s.StartedAt + " · " + s.DurationSec + "s · CPU média: " + s.AvgCpuPct + "%",
                        Tag = s,
                        Icon = 3,
                        VectorIcon = Ico.History,
                        SizeText = s.PeakGpuTempC > 0 ? s.PeakGpuTempC.ToString("0") + " °C" : s.PeakRamPct + "% RAM",
                        Pill = "Sessão",
                        PillColor = Theme.Green,
                        StripeColor = Theme.Green,
                        DetailFn = delegate
                        {
                            Detail d = new Detail { Title = "Sessão: " + s.GameName, Pill = "Registrada", PillColor = Theme.Green, AdviceHead = "RESUMO DA SESSÃO", Advice = "Telemetria gravada durante a partida para comparar desempenho e temperaturas." };
                            d.Add("DURAÇÃO E CPU", "Início: " + s.StartedAt + "\nDuração: " + s.DurationSec + " s\nCPU média: " + s.AvgCpuPct + "%");
                            d.Add("PICOS MEDIDOS", "Temp CPU: " + (s.PeakCpuTempC > 0 ? s.PeakCpuTempC + " °C" : "N/D") + "\nTemp GPU: " + (s.PeakGpuTempC > 0 ? s.PeakGpuTempC + " °C" : "N/D") + "\nRAM: " + s.PeakRamPct + "%\nVRAM: " + Fmt.Size(s.PeakVramBytes));
                            return d;
                        }
                    });
                }
            }
            else if (mode == 3)
            {
                Sub.Text = "Ferramentas oficiais do Windows com andamento na tela. Nenhuma apaga seus arquivos pessoais.";
                List.EmptyText = "Nenhuma ferramenta encontrada.";
                List.ColSize = "DURAÇÃO"; List.ColPill = "PERMISSÃO";
                foreach (MaintTask x in maint)
                {
                    MaintTask t = x;
                    if (t.Id == "sfc" || t.Id == "dism" || t.Id == "sfc_verify" || t.Id == "dism_check" || t.Id == "chkdsk_scan" || t.Id == "driver_backup") continue;   // ficam em "Drivers"
                    Row r = new Row { Title = t.Title, Sub = t.Sub, Tag = t, Icon = 3, VectorIcon = t.Admin ? Ico.Shield : Ico.Sliders, SizeText = t.Time, Pill = t.Admin ? "Pede admin" : "Sem admin", PillColor = t.Admin ? Theme.Amber : Theme.Green, StripeColor = t.Admin ? Theme.Amber : Theme.Green };
                    r.DetailFn = delegate
                    {
                        Detail d = D(t.Title, t.Advice);
                        d.Pill = t.Admin ? "Pede administrador" : "Sem administrador";
                        d.PillColor = t.Admin ? Theme.Amber : Theme.Green;
                        d.Add("DURAÇÃO ESTIMADA", t.Time);
                        d.Add("SEGURANÇA", t.Admin ? "O Windows pedirá confirmação de administrador (UAC). Se você recusar, nada é alterado." : "Executa com segurança para o usuário atual, sem apagar arquivos pessoais.");
                        return d;
                    };
                    rows.Add(r);
                }
            }
            else if (mode == 5)
            {
                Sub.Text = driversScanned ? drivers.Count + " drivers lidos  ·  " + drivers.Count(d => d.Status != "OK") + " merecem atenção. Nada é instalado ou removido aqui." : "Verificações de integridade do Windows e auditoria de drivers (somente leitura). Clique em \"Analisar drivers\".";
                List.EmptyText = "Nenhum driver neste filtro\nClique em 'Analisar drivers' para verificar todos os dispositivos.";
                List.ColSize = "VERSÃO"; List.ColPill = "SITUAÇÃO";
                if (driverFilter == 0 || driverFilter == 2)
                foreach (MaintTask x in maint)
                {
                    MaintTask t = x;
                    if (t.Id != "sfc_verify" && t.Id != "dism_check" && t.Id != "chkdsk_scan" && t.Id != "driver_backup" && t.Id != "sfc" && t.Id != "dism") continue;
                    Row r = new Row { Title = t.Title, Sub = "Integridade  ·  " + t.Sub, Tag = t, Icon = 3, VectorIcon = Ico.Shield, SizeText = t.Time, Pill = "Executar", PillColor = Theme.Blue, StripeColor = Theme.Blue };
                    r.DetailFn = delegate { return D(t.Title, t.Advice + "\n\nO Windows vai mostrar o aviso de permissão de administrador. Se você negar, nada é feito."); };
                    rows.Add(r);
                }
                if (driverFilter != 2)
                foreach (DriverItem x in drivers)
                {
                    DriverItem d = x;
                    if (driverFilter == 1 && (d.Status == "OK" || d.Status == "Desativado" || d.Status == "Desconectado")) continue;
                    string sub = (d.Class != "" ? d.Class : "Sistema") + (d.Maker != "" ? "  ·  " + d.Maker : "") + (d.Date != DateTime.MinValue ? "  ·  " + d.Date.ToString("dd/MM/yyyy") : "") + (d.HardwareId != "" ? "  ·  " + d.HardwareId : "");
                    Row r = new Row { Title = d.Device, Sub = sub, Tag = d, Icon = 3, VectorIcon = Ico.Layers, SizeText = d.Version != "" ? d.Version : (d.ErrorCode != 0 ? "Cód. " + d.ErrorCode : "—"), Pill = d.Status };
                    r.PillColor = d.Status == "OK" ? Theme.Green : ((d.Status == "Antigo" || d.Status == "Sem driver") ? Theme.Amber : ((d.Status == "Desativado" || d.Status == "Desconectado") ? Theme.Muted : Theme.Red));
                    r.StripeColor = r.PillColor;
                    r.DetailFn = delegate
                    {
                        string adv = d.Problem != "" ? d.Problem + "\n" : "";
                        if (!string.IsNullOrEmpty(d.Hint)) adv += d.Hint + "\n";
                        if (d.Status == "Antigo") adv += "\nDriver de " + (d.AgeDays / 365) + " ano(s). Procure atualização no Windows Update (atualizações opcionais) ou no site do fabricante (NVIDIA, AMD, Intel, placa-mãe).";
                        else if (d.Status == "Sem assinatura") adv += "\nDriver sem assinatura digital válida. Se você não o instalou de propósito, reinstale pelo site oficial do fabricante.";
                        else if (d.Status == "OK") adv += "Driver funcionando normalmente, sem problemas detectados.";
                        Detail dt = new Detail { Title = d.Device, Pill = d.Status, PillColor = r.PillColor, AdviceHead = "O QUE É E DIAGNÓSTICO", Advice = adv.Trim() };
                        if (!string.IsNullOrEmpty(d.FixSteps)) dt.Add("COMO CORRIGIR PASSO A PASSO", d.FixSteps);
                        dt.Add("DETALHES DO DRIVER",
                            "Classe: " + (d.Class != "" ? d.Class : "—") +
                            "\nFabricante: " + (d.Maker != "" ? d.Maker : "—") +
                            "\nVersão: " + (d.Version != "" ? d.Version : "Sem driver instalado") +
                            "\nData: " + (d.Date == DateTime.MinValue ? "—" : d.Date.ToString("dd/MM/yyyy")) +
                            (d.HardwareId != "" ? "\nHardware ID: " + d.HardwareId : "") +
                            (d.ErrorCode != 0 ? "\nCódigo do Windows: " + d.ErrorCode : ""));
                        return dt;
                    };
                    rows.Add(r);
                }
                if (driverNote != "") rows.Add(new Row { Title = "Aviso", Sub = driverNote, Icon = 3, Pill = "Aviso", PillColor = Theme.Amber });
            }
            else if (mode == 4)
            {
                Sub.Text = "Encontre arquivos duplicados (SHA-256), instaladores esquecidos ou analise um projeto do GitHub.";
                List.EmptyText = "Escolha uma ferramenta nos botões à direita\n• Buscar duplicados: acha cópias idênticas e sugere manter a mais antiga.\n• Buscar instaladores/órfãos: limpa .exe/.msi antigos em Downloads.\n• Analisar repositório GitHub: avalia compatibilidade e gera regras.";
                if (dupFilter == 0 || dupFilter == 1)
                foreach (DupGroup g in dupGroups)
                {
                    bool first = true;
                    foreach (DupFile f in g.Files)
                    {
                        DupFile item = f;
                        bool keep = first; first = false;
                        rows.Add(new Row
                        {
                            Title = Path.GetFileName(item.Path),
                            Sub = Path.GetDirectoryName(item.Path),
                            SizeText = Fmt.Size(item.Size),
                            Pill = keep ? "Original (manter)" : "Duplicado",
                            PillColor = keep ? Theme.Green : Theme.Amber,
                            StripeColor = keep ? Theme.Green : Theme.Amber,
                            Checkable = !keep,
                            Checked = !keep && markedDup.Contains(item.Path),
                            Tag = item,
                            Icon = 1, IconPath = item.Path,
                            DetailFn = delegate { Detail d = D(Path.GetFileName(item.Path), keep ? "Sugestão: manter este arquivo original (cópia mais antiga)." : "Cópia idêntica encontrada. Marque para mover para a Lixeira."); d.Path = item.Path; d.Add("TAMANHO E HASH", Fmt.Size(item.Size) + "\nSHA-256: " + g.Hash); return d; }
                        });
                    }
                }
                if (dupFilter == 0 || dupFilter == 2)
                foreach (OrphanItem oi in orphanItems)
                {
                    OrphanItem item = oi;
                    rows.Add(new Row
                    {
                        Title = item.Name,
                        Sub = item.Kind + " · " + item.Path,
                        SizeText = Fmt.Size(item.Size),
                        Pill = "Revisar",
                        PillColor = Theme.Amber,
                        StripeColor = Theme.Amber,
                        Checkable = true,
                        Checked = markedDup.Contains(item.Path),
                        Tag = item,
                        Icon = 1, IconPath = item.Path,
                        DetailFn = delegate { Detail d = D(item.Name, item.Note); d.Path = item.Path; return d; }
                    });
                }
                if ((dupFilter == 0 || dupFilter == 3) && repoRep != null && repoRep.Ok)
                {
                    rows.Add(new Row { Title = repoRep.FullName, Sub = "GitHub · " + repoRep.Purpose, SizeText = repoRep.Stars + " ★", Pill = repoRep.Language == "" ? "Repo" : repoRep.Language, PillColor = Theme.Blue, StripeColor = Theme.Accent, Icon = 3, VectorIcon = Ico.External, DetailFn = delegate { return D(repoRep.FullName, repoRep.Purpose + "\n\nREADME:\n" + repoRep.ReadmeExcerpt); } });
                    rows.Add(new Row { Title = "Atividade e Licença", Sub = repoRep.ActivityStatus, SizeText = repoRep.License, Pill = "Ativo", PillColor = Theme.Green, Icon = 3, VectorIcon = Ico.Check, DetailFn = delegate { return D("Atividade", repoRep.ActivityStatus + "\nLicença: " + repoRep.License + "\nURL: " + repoRep.HtmlUrl); } });
                    rows.Add(new Row { Title = "Compatibilidade Windows", Sub = repoRep.Compatibility, SizeText = repoRep.Dependencies.Count + " deps", Pill = "Compatível", PillColor = Theme.Green, Icon = 3, VectorIcon = Ico.Shield, DetailFn = delegate { return D("Dependências e Compatibilidade", repoRep.Compatibility + "\n\nDependências detectadas:\n• " + string.Join("\n• ", repoRep.Dependencies.ToArray())); } });
                    rows.Add(new Row { Title = "Sugestão de regra para o KB", Sub = "Pasta: " + repoRep.SuggestedKey + " · Tipo: " + repoRep.SuggestedKind, SizeText = "KB", Pill = "Regra", PillColor = Theme.Purple, Tag = "add_kb", Icon = 3, VectorIcon = Ico.Plus, DetailFn = delegate { return D("Regra sugerida para KB", "Chave: " + repoRep.SuggestedKey + "\nApp: " + repoRep.SuggestedApp + "\nTipo: " + repoRep.SuggestedKind + "\nDescrição: " + repoRep.SuggestedDesc + "\n\nClique em 'Adicionar regra ao KB' para salvar esta regra."); } });
                }
            }
            else
            {
                Sub.Text = "Mede a velocidade real e a estabilidade da sua conexão. Nada é alterado no PC.";
                List.EmptyText = "Pronto para testar sua conexão\nClique em 'Teste de velocidade' para medir download, upload, latência e bufferbloat.";
                foreach (Info2 x in netSpeed.Concat(netStab))
                {
                    Info2 i = x;
                    Row r = new Row { Title = i.Title, Sub = i.Sub, Tag = i, Icon = 3, VectorIcon = Ico.Activity, SizeText = i.Value, Pill = i.Pill, PillColor = i.Warn ? Theme.Amber : Theme.Green, StripeColor = i.Warn ? Theme.Amber : Theme.Green };
                    r.DetailFn = delegate { Detail d = D(i.Title, i.Advice); d.Pill = i.Pill; d.PillColor = i.Warn ? Theme.Amber : Theme.Green; return d; };
                    rows.Add(r);
                }
            }
            if (mode != 3 && mode != 5) { List.ColSize = "VALOR"; List.ColPill = "SITUAÇÃO"; }
            if (q != "") rows = rows.Where(r => (r.Title + " " + r.Sub).ToLowerInvariant().Contains(q)).ToList();
            List.SetItems(rows, true);
            ShowDetail(); UpdateBtns();
        }

        static Detail D(string title, string advice) { Detail d = new Detail(); d.Title = title; d.AdviceHead = "O QUE FAZ"; d.Advice = advice; return d; }

        void UpdateBtns()
        {
            btnSecond.Visible = true; btnThird.Visible = false;
            if (mode == 0)
            {
                btnMain.Text = "Aplicar marcados (" + marked.Count + ")"; btnMain.BtnIcon = Ico.Sparkle; btnMain.Style = 4; btnMain.Enabled = !busy && marked.Count > 0;
                btnSecond.Text = "Desfazer ajustes"; btnSecond.BtnIcon = Ico.Back; btnSecond.Enabled = !busy && Optimizer.CanUndo;
                btnThird.Text = "Criar Ponto de Restauração"; btnThird.BtnIcon = Ico.Shield; btnThird.Visible = true; btnThird.Enabled = !busy;
            }
            else if (mode == 1)
            {
                object selTag = List.Selected != null ? List.Selected.Tag : null;
                if (activeSession != null)
                {
                    btnMain.Text = "Encerrar sessão (" + activeSession.DurationSec + "s)"; btnMain.BtnIcon = Ico.Power; btnMain.Style = 2; btnMain.Enabled = true;
                }
                else if (selTag is GameMode.DetectedGame || selTag is GameMode.GameProfile)
                {
                    btnMain.Text = "Iniciar sessão monitorada"; btnMain.BtnIcon = Ico.Activity; btnMain.Style = 4; btnMain.Enabled = true;
                }
                else
                {
                    btnMain.Text = "Fechar apps marcados"; btnMain.BtnIcon = Ico.Power; btnMain.Style = 2; btnMain.Enabled = !busy && apps.Any(a => a.Checked);
                }
                btnSecond.Text = selTag is GameMode.DetectedGame ? "Salvar perfil do jogo" : (GameMode.ClosedCount > 0 ? "Reabrir fechados (" + GameMode.ClosedCount + ")" : "Detectar jogos / atualizar");
                btnSecond.BtnIcon = selTag is GameMode.DetectedGame ? Ico.Plus : Ico.Refresh;
                btnSecond.Enabled = !busy;
                btnThird.Text = "Abrir configurações da HUD"; btnThird.BtnIcon = Ico.Monitor; btnThird.Visible = true; btnThird.Enabled = !busy;
            }
            else if (mode == 2)
            {
                btnMain.Text = "Teste de velocidade"; btnMain.BtnIcon = Ico.Activity; btnMain.Style = 1; btnMain.Enabled = !busy;
                btnSecond.Text = "Testar estabilidade (ping e DNS)"; btnSecond.BtnIcon = Ico.Refresh; btnSecond.Enabled = !busy;
                btnThird.Text = "Configurações de rede"; btnThird.BtnIcon = Ico.External; btnThird.Visible = true; btnThird.Enabled = true;
            }
            else if (mode == 3)
            {
                btnMain.Text = "Executar ferramenta"; btnMain.BtnIcon = Ico.Sparkle; btnMain.Style = 1; btnMain.Enabled = !busy && List.Selected != null && List.Selected.Tag is MaintTask;
                btnSecond.Visible = false;
            }
            else if (mode == 5)
            {
                bool selM = List.Selected != null && List.Selected.Tag is MaintTask;
                DriverItem sd = List.Selected != null ? List.Selected.Tag as DriverItem : null;
                btnMain.Text = selM ? "Executar verificação" : (sd != null && sd.ErrorCode == 28 ? "Buscar via Windows PnP" : "Analisar drivers");
                btnMain.BtnIcon = selM ? Ico.Shield : Ico.Layers; btnMain.Style = 1; btnMain.Enabled = !busy;
                btnSecond.Text = "Windows Update (drivers)"; btnSecond.BtnIcon = Ico.External; btnSecond.Enabled = true;
                btnThird.Text = "Gerenciador de dispositivos"; btnThird.BtnIcon = Ico.Sliders; btnThird.Visible = true; btnThird.Enabled = true;
            }
            else
            {
                btnMain.Text = markedDup.Count > 0 ? "Mover marcados p/ Lixeira (" + markedDup.Count + ")" : "Buscar duplicados em pasta";
                btnMain.BtnIcon = markedDup.Count > 0 ? Ico.Trash : Ico.Search;
                btnMain.Style = markedDup.Count > 0 ? 2 : 1;
                btnMain.Enabled = !busy;
                btnSecond.Text = "Buscar instaladores/órfãos"; btnSecond.BtnIcon = Ico.Folder; btnSecond.Enabled = !busy;
                btnThird.Text = (repoRep != null && repoRep.Ok && List.Selected != null && object.Equals(List.Selected.Tag, "add_kb")) ? "Adicionar regra ao KB" : "Analisar repositório GitHub";
                btnThird.BtnIcon = Ico.External; btnThird.Visible = true; btnThird.Enabled = !busy;
            }
            Info2 sel = List.Selected != null ? List.Selected.Tag as Info2 : null;
            DriverItem selDrv = mode == 5 ? (List.Selected != null ? List.Selected.Tag as DriverItem : null) : null;
            btnOpen.Text = selDrv != null ? "Pesquisar driver (Catalog)" : "Abrir configuração";
            btnOpen.Visible = (sel != null && sel.Link != "") || (selDrv != null && selDrv.Status != "OK");
            DoLayout();
        }

        void Main()
        {
            if (mode == 0)
            {
                List<Tweak> todo = tweaks.Where(t => marked.Contains(t.Id)).ToList();
                if (!Confirm(this, "Aplicar estes ajustes?\n\n•  " + string.Join("\n•  ", todo.Select(t => t.Title).ToArray()) + "\n\nTodos podem ser desfeitos pelo botão Desfazer. Para uma segurança extra, crie um ponto de restauração em Manutenção.", "Aplicar otimizações", false, "Aplicar agora", "Cancelar")) return;
                List<string> fail = new List<string>();
                foreach (Tweak t in todo) { string err = Optimizer.Apply(t); if (err != null) fail.Add(t.Title + ": " + err); }
                marked.Clear(); RefreshApplied(); Rebuild();
                if (fail.Count == 0) Toast(todo.Count + " ajuste(s) aplicado(s) com sucesso");
                else Info(this, "Não aplicados:\n\n" + string.Join("\n", fail.ToArray()));
            }
            else if (mode == 1)
            {
                if (activeSession != null)
                {
                    sessionTimer.Stop();
                    GameMode.RecordSession(activeSession);
                    GameMode.GameSession done = activeSession;
                    activeSession = null;
                    RefreshGameModeData();
                    Rebuild();
                    Info(this, "Sessão '" + done.GameName + "' salva (" + done.DurationSec + "s, CPU média " + done.AvgCpuPct + "%).");
                    return;
                }
                object selTag = List.Selected != null ? List.Selected.Tag : null;
                if (selTag is GameMode.DetectedGame || selTag is GameMode.GameProfile)
                {
                    string gName = selTag is GameMode.DetectedGame ? ((GameMode.DetectedGame)selTag).Name : ((GameMode.GameProfile)selTag).Name;
                    string gExe = selTag is GameMode.DetectedGame ? ((GameMode.DetectedGame)selTag).Exe : ((GameMode.GameProfile)selTag).Exe;
                    activeSession = new GameMode.GameSession { GameName = gName, Exe = gExe, StartedAt = DateTime.Now.ToString("dd/MM HH:mm") };
                    activeSessionStart = DateTime.Now;
                    sessionSamples = 0; sessionCpuSum = 0;
                    sessionTimer.Start();
                    SampleActiveSession();
                    Rebuild();
                    return;
                }
                List<RunningApp> todo = apps.Where(a => a.Checked).ToList();
                if (!Confirm(this, "Fechar estes apps?\n\n•  " + string.Join("\n•  ", todo.Select(a => a.Info.Title).ToArray()) + "\n\nSalve seu trabalho antes.", "Modo Gamer", true, "Fechar apps", "Cancelar")) return;
                RunOp(new Op { Title = "Fechando apps para jogar", Step = "Pedindo para " + todo.Count + " app(s) fecharem...", Indeterminate = true, ShowStats = false },
                    delegate(Op o)
                    {
                        List<string> still = GameMode.Close(todo); apps = GameMode.Running();
                        o.Result = "Apps fechados. Use \"Reabrir fechados\" quando terminar de jogar.";
                        if (still.Count > 0) o.Error = "Continuaram abertos (feche você mesmo): " + string.Join(", ", still.ToArray());
                    }, null);
            }
            else if (mode == 2) RunSpeed();
            else if (mode == 3) RunMaint();
            else if (mode == 5)
            {
                DriverItem sd = List.Selected != null ? List.Selected.Tag as DriverItem : null;
                if (List.Selected != null && List.Selected.Tag is MaintTask) RunMaint();
                else if (sd != null && sd.ErrorCode == 28) RunPnpScanDrivers();
                else RunDrivers();
            }
            else RunDupOrTrash();
        }

        void Second()
        {
            if (mode == 0) { string err = Optimizer.Undo(); Load(); if (err == null) Toast("Ajustes revertidos com sucesso"); else Info(this, err); }
            else if (mode == 1)
            {
                GameMode.DetectedGame dg = List.Selected != null ? List.Selected.Tag as GameMode.DetectedGame : null;
                if (dg != null)
                {
                    GameMode.SaveProfile(new GameMode.GameProfile { Name = dg.Name, Exe = dg.Exe, CloseBgApps = true, HighPerfPower = true, HudPreset = "Completa" });
                    RefreshGameModeData(); Rebuild();
                    Info(this, "Perfil salvo para " + dg.Name + " (" + dg.Exe + ".exe).");
                }
                else if (GameMode.ClosedCount > 0)
                {
                    List<string> f = GameMode.Reopen(); RefreshGameModeData(); Rebuild();
                    if (f.Count > 0) Info(this, "Abra manualmente:\n" + string.Join("\n", f.ToArray()));
                }
                else
                {
                    RefreshGameModeData(); Rebuild();
                }
            }
            else if (mode == 2) RunStability();
            else if (mode == 5) Open("ms-settings:windowsupdate-optionalupdates");
            else RunOrphans();
        }

        void Third()
        {
            if (mode == 0) CreateRestorePoint();
            else if (mode == 1) { MainForm mf = FindForm() as MainForm; if (mf != null) mf.ShowTab(9); }
            else if (mode == 2) Open("ms-settings:network");
            else if (mode == 5) { try { Process.Start(new ProcessStartInfo("devmgmt.msc") { UseShellExecute = true }); } catch (Exception ex) { Info(this, ex.Message); } }
            else if (mode == 4)
            {
                if (repoRep != null && repoRep.Ok && List.Selected != null && object.Equals(List.Selected.Tag, "add_kb")) AddRepoRuleToKb();
                else RunGitHubAnalyze();
            }
        }

        void CreateRestorePoint()
        {
            if (!Confirm(this, "Criar um Ponto de Restauração do Windows agora?\n\nPede permissão de administrador.", "Ponto de Restauração", false, "Criar ponto", "Cancelar")) return;
            RunOp(new Op { Title = "Criando Ponto de Restauração", Step = "Executando Checkpoint-Computer...", Indeterminate = true, ShowStats = false },
                delegate(Op o)
                {
                    try
                    {
                        ProcessStartInfo si = new ProcessStartInfo("powershell.exe", "-NoProfile -Command \"Checkpoint-Computer -Description 'WinFolderCleaner' -RestorePointType 'MODIFY_SETTINGS'\"");
                        si.UseShellExecute = true; si.Verb = "runas";
                        using (Process p = Process.Start(si)) { p.WaitForExit(); o.Result = p.ExitCode == 0 ? "Ponto de restauração criado com sucesso." : "O Windows retornou código " + p.ExitCode + " (verifique se a Proteção do Sistema está ativada)."; }
                        HistoryLog.Add("Restauração", "Criar Ponto de Restauração", "Windows System Restore", "Sucesso", "—", "Criado", false, "");
                    }
                    catch (Exception ex) { o.Error = Maintenance.Explain(ex); }
                }, null);
        }

        void RunDupOrTrash()
        {
            if (markedDup.Count > 0)
            {
                List<string> paths = markedDup.ToList();
                if (!Confirm(this, "Mover " + paths.Count + " arquivo(s) selecionado(s) para a Lixeira?", "Confirmar Lixeira", true, "Mover para Lixeira", "Cancelar")) return;
                int ok = 0, fail = 0, blocked = 0;
                foreach (string p in paths)
                {
                    if (Protect.Has(p) || Guard.IsSystem(p) || Guard.IsRoot(p)) { blocked++; continue; }
                    if (Recycle.Trash(p) == null) { ok++; markedDup.Remove(p); } else fail++;
                }
                dupGroups.ForEach(g => g.Files.RemoveAll(f => !File.Exists(f.Path)));
                dupGroups.RemoveAll(g => g.Files.Count < 2);
                orphanItems.RemoveAll(o => !File.Exists(o.Path));
                HistoryLog.Add("Limpeza", "Remover duplicados/órfãos", ok + " arquivo(s)", fail == 0 ? "Sucesso" : "Parcial", paths.Count + " itens", "Movidos para Lixeira (" + ok + ")", true, "", "recycle_bin");
                Rebuild();
                Info(this, ok + " arquivo(s) movido(s) para a Lixeira." + (blocked > 0 ? " (" + blocked + " protegido(s) pulado(s))" : "") + (fail > 0 ? " (" + fail + " falharam)" : ""));
                return;
            }
            using (FolderBrowserDialog fbd = new FolderBrowserDialog())
            {
                fbd.Description = "Escolha a pasta para procurar arquivos duplicados";
                if (fbd.ShowDialog(this) != DialogResult.OK) return;
                string root = fbd.SelectedPath;
                markedDup.Clear(); orphanItems.Clear();
                RunOp(new Op { Title = "Buscando Arquivos Duplicados", Cancellable = true },
                    delegate(Op o) { dupGroups = ExtraTools.FindDuplicates(root, o); }, null);
            }
        }

        void RunDrivers()
        {
            List<DriverItem> res = null; string note = "";
            RunOp(new Op { Title = "Analisando os drivers", Step = "Lendo drivers e estado dos dispositivos (WMI)...", Indeterminate = true, ShowStats = false },
                delegate(Op o) { res = DriverAudit.Scan(out note); o.Result = res.Count + " drivers lidos, " + res.Count(d => d.Status != "OK") + " com observação."; },
                delegate(Op o) { if (res != null) { drivers = res; driverNote = note; driversScanned = true; } });
        }

        void RunPnpScanDrivers()
        {
            List<DriverItem> res = null; string note = "";
            RunOp(new Op { Title = "Buscando drivers no Windows (PnP)", Step = "Executando pnputil /scan-devices...", Indeterminate = true, ShowStats = false },
                delegate(Op o)
                {
                    try
                    {
                        ProcessStartInfo si = new ProcessStartInfo("pnputil.exe", "/scan-devices") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
                        using (Process p = Process.Start(si)) { if (p != null) p.WaitForExit(15000); }
                    }
                    catch { }
                    res = DriverAudit.Scan(out note);
                    o.Result = res.Count + " drivers verificados, " + res.Count(d => d.Status == "Sem driver" || d.Status == "Com problema") + " pendente(s).";
                },
                delegate(Op o) { if (res != null) { drivers = res; driverNote = note; driversScanned = true; } });
        }

        void RunOrphans()
        {
            markedDup.Clear(); dupGroups.Clear();
            RunOp(new Op { Title = "Buscando Instaladores e Órfãos", Cancellable = true },
                delegate(Op o) { orphanItems = ExtraTools.FindOrphans(o); }, null);
        }

        void RunGitHubAnalyze()
        {
            string input = PromptText("Analisador de Projetos GitHub", "Digite o link ou usuario/repositorio do GitHub (ex.: demont1eux/winfoldercleaner):", "demont1eux/winfoldercleaner");
            if (string.IsNullOrEmpty(input)) return;
            RunOp(new Op { Title = "Analisando projeto no GitHub", Step = "Consultando API e README...", Indeterminate = true, ShowStats = false },
                delegate(Op o)
                {
                    RepoReport r = RepoAnalyzer.Analyze(input);
                    if (!r.Ok) o.Error = r.Error;
                    else { repoRep = r; o.Result = r.FullName + " analisado com sucesso."; }
                }, null);
        }

        void AddRepoRuleToKb()
        {
            if (repoRep == null || !repoRep.Ok) return;
            KB.Teach(repoRep.SuggestedKey, repoRep.SuggestedApp, repoRep.SuggestedDesc, repoRep.SuggestedKind);
            HistoryLog.Add("Compatibilidade", "Regra adicionada ao KB", repoRep.SuggestedKey, "Sucesso", "—", repoRep.SuggestedApp + " (" + repoRep.SuggestedKind + ")", false, "");
            Info(this, "Regra para '" + repoRep.SuggestedApp + "' adicionada ao banco de compatibilidade!");
        }

        static string PromptText(string title, string label, string def)
        {
            using (Form f = new Form())
            {
                f.Text = title; f.StartPosition = FormStartPosition.CenterParent;
                f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MaximizeBox = false; f.MinimizeBox = false; f.ShowInTaskbar = false;
                f.ClientSize = new Size(Theme.Px(460), Theme.Px(148));
                f.BackColor = Theme.Panel; f.ForeColor = Theme.Text; f.Font = Theme.F(9.5f, FontStyle.Regular);
                f.KeyPreview = true;
                f.KeyDown += delegate(object s, KeyEventArgs ke) { if (ke.KeyCode == Keys.Escape) { f.DialogResult = DialogResult.Cancel; f.Close(); } };
                Label l = new Label { Text = label, AutoSize = false, BackColor = Theme.Panel, ForeColor = Theme.Text };
                l.SetBounds(Theme.Px(18), Theme.Px(14), Theme.Px(424), Theme.Px(22));
                f.Controls.Add(l);
                TextBox tb;
                DialogUi.StyledTextBox(f, Theme.Px(18), Theme.Px(42), Theme.Px(424), Theme.Px(30), def, out tb);
                FlatBtn ok = new FlatBtn("Analisar", 1, Ico.Search);
                ok.SetBounds(Theme.Px(246), Theme.Px(92), Theme.Px(100), Theme.Px(34));
                ok.Click += delegate { f.DialogResult = DialogResult.OK; f.Close(); };
                FlatBtn cancel = new FlatBtn("Cancelar", 0);
                cancel.SetBounds(Theme.Px(354), Theme.Px(92), Theme.Px(88), Theme.Px(34));
                cancel.Click += delegate { f.DialogResult = DialogResult.Cancel; f.Close(); };
                f.Controls.Add(ok); f.Controls.Add(cancel);
                f.HandleCreated += delegate { Theme.DarkTitle(f); };
                return f.ShowDialog() == DialogResult.OK ? tb.Text.Trim() : "";
            }
        }

        void Open(string link)
        {
            try { Process.Start(new ProcessStartInfo(link) { UseShellExecute = true }); }
            catch (Exception ex) { Info(this, ex.Message); }
        }

        // ------------------------------------------------------------ manutenção
        void RunMaint()
        {
            MaintTask t = List.Selected != null ? List.Selected.Tag as MaintTask : null; if (t == null) return;
            if (!Confirm(this, (t.Confirm != "" ? t.Confirm + "\n\n" : "") + "Executar \"" + t.Title + "\" agora?", "Manutenção do Windows", false, "Executar", "Cancelar")) return;
            RunOp(new Op { Title = t.Title, Step = "Preparando...", Indeterminate = true, ShowStats = false },
                delegate(Op o)
                {
                    try { string err = t.Run(o); if (err != null) o.Error = err; }
                    catch (Exception ex) { Crash.Log(ex); o.Error = Maintenance.Explain(ex); }
                }, null);
        }

        // ------------------------------------------------------------ teste de velocidade
        static string Grade(double v, double warnBelow, double okBelow) { return v < warnBelow ? "Baixa" : (v < okBelow ? "Razoável" : "Boa"); }

        void RunSpeed()
        {
            SpeedResult res = null; SpeedRecord prev = SpeedHistory.Last();
            RunOp(new Op { Title = "Teste de velocidade", Step = "Preparando...", Total = 100, Bytes = false, ShowStats = false, Cancellable = true },
                delegate(Op o)
                {
                    res = NetTest.Run(o);
                    if (res.DownMbps >= 0)
                    {
                        o.Big = Fmt.Mbps(res.DownMbps);
                        o.BigLabel = "download" + (res.UpMbps >= 0 ? "  ·  upload " + Fmt.Mbps(res.UpMbps) : "") + (res.PingMs >= 0 ? "  ·  latência " + res.PingMs.ToString("0") + " ms" : "");
                        o.Result = "Medido com o servidor " + res.ServerDown + (res.BloatMs >= 0 ? " · latência sob carga nota " + res.BloatGrade : "") + ". Resultados na lista.";
                        SpeedHistory.Add(res);
                        Crash.Info("Rede", "Teste de velocidade", "↓ " + Fmt.Mbps(res.DownMbps) + " · ↑ " + (res.UpMbps >= 0 ? Fmt.Mbps(res.UpMbps) : "N/D") + " · ping " + (res.PingMs >= 0 ? res.PingMs.ToString("0") + " ms" : "N/D") + " · servidor " + res.ServerDown);
                        HistoryLog.Add("Benchmark", "Teste de velocidade", res.ServerDown, "Sucesso", prev == null ? "" : "↓ " + Fmt.Mbps(prev.Down) + " · ↑ " + Fmt.Mbps(prev.Up) + " · " + prev.Ping.ToString("0") + " ms",
                            "↓ " + Fmt.Mbps(res.DownMbps) + " · ↑ " + (res.UpMbps >= 0 ? Fmt.Mbps(res.UpMbps) : "N/D") + " · " + (res.PingMs >= 0 ? res.PingMs.ToString("0") + " ms" : "N/D"), false, "");
                    }
                    else if (!res.Cancelled) o.Error = res.Note != "" ? res.Note : "Não foi possível medir.";
                },
                delegate(Op o) { if (res != null && !res.Cancelled) netSpeed = SpeedRows(res, prev); });
        }

        static string Delta(double now, double before)
        {
            if (before <= 0) return "";
            double pct = (now - before) / before * 100.0;
            if (Math.Abs(pct) < 3) return "igual ao teste anterior";
            return (pct > 0 ? "+" : "") + pct.ToString("0") + "% vs teste anterior";
        }

        List<Info2> SpeedRows(SpeedResult r, SpeedRecord prev)
        {
            List<Info2> l = new List<Info2>();
            string verdict = NetTest.Verdict(r);
            if (r.DownMbps >= 0)
            {
                bool w = r.DownMbps < 25;
                string d = Delta(r.DownMbps, prev == null ? 0 : prev.Down);
                l.Add(new Info2 { Title = "Velocidade de download", Sub = "servidor " + r.ServerDown + "  ·  " + r.DownConnections + " conexões  ·  pico " + Fmt.Mbps(r.DownPeakMbps) + (d != "" ? "  ·  " + d : "  ·  medido às " + DateTime.Now.ToString("HH:mm")), Value = Fmt.Mbps(r.DownMbps), Warn = w, Pill = Grade(r.DownMbps, 10, 25),
                    Advice = "Quanto o PC consegue baixar por segundo, medido em regime estável (o começo lento e os picos soltos ficam de fora). O pico mostra a melhor janela de 1 segundo.\n\nReferência: 25 Mbps já serve para vídeo em 4K; jogos grandes baixam mais rápido com 100 Mbps ou mais.\n\nSe veio abaixo do contratado: use cabo de rede em vez de Wi-Fi, pause downloads e outros aparelhos, reinicie o roteador e teste de novo. O resultado também depende da distância do servidor de teste." });
            }
            if (r.UpMbps >= 0)
            {
                string d = Delta(r.UpMbps, prev == null ? 0 : prev.Up);
                l.Add(new Info2 { Title = "Velocidade de upload", Sub = "servidor " + r.ServerUp + "  ·  " + r.UpConnections + " conexões  ·  pico " + Fmt.Mbps(r.UpPeakMbps) + (d != "" ? "  ·  " + d : ""), Value = Fmt.Mbps(r.UpMbps), Warn = r.UpMbps < 5, Pill = Grade(r.UpMbps, 3, 8),
                    Advice = "Quanto o PC consegue enviar por segundo. Só conta o que o servidor confirmou ter recebido, então o número não é inflado pelo buffer do Windows. Importa para chamadas de vídeo, transmitir jogo (live) e enviar arquivos. Para live em Full HD, o ideal é ter 8 Mbps ou mais livres." });
            }
            if (r.PingMs >= 0)
            {
                bool w = r.PingMs > 60 || r.JitterMs > 15 || r.Loss > 0;
                l.Add(new Info2 { Title = "Latência (ping)", Sub = r.PingHost + (r.PingMethod == "TCP" ? " (TCP)" : "") + "  ·  mínimo " + r.PingMinMs.ToString("0") + " ms  ·  variação " + r.JitterMs.ToString("0") + " ms  ·  perda " + r.Loss + "%", Value = r.PingMs.ToString("0") + " ms", Warn = w, Pill = w ? "Pode atrapalhar jogos" : "Boa",
                    Advice = "Tempo de ida e volta até a internet (mediana de várias medições). Em jogos online, abaixo de 40 ms é ótimo e acima de 100 ms atrapalha. Variação alta ou perda de pacotes causam lag mesmo com internet rápida: prefira cabo e feche downloads." });
            }
            else if (r.PingSent > 0)
                l.Add(new Info2 { Title = "Latência (ping)", Sub = "1.1.1.1", Value = "sem resposta", Warn = true, Pill = "Verificar", Advice = "Nenhuma resposta ao ping nem à conexão TCP. Pode ser falta de conexão ou uma rede que bloqueia o teste." });
            if (r.BloatMs >= 0)
            {
                string g = r.BloatGrade; bool w = g == "C" || g == "D" || g == "F";
                l.Add(new Info2 { Title = "Latência sob carga (bufferbloat)", Sub = "parada " + r.PingMs.ToString("0") + " ms  ·  baixando " + (r.LoadedPingDownMs >= 0 ? r.LoadedPingDownMs.ToString("0") : "N/D") + " ms  ·  enviando " + (r.LoadedPingUpMs >= 0 ? r.LoadedPingUpMs.ToString("0") : "N/D") + " ms",
                    Value = "nota " + g, Warn = w, Pill = w ? "Lag com a linha cheia" : "Boa",
                    Advice = "Mostra quanto a latência sobe quando a conexão está ocupada (alguém baixando, um jogo atualizando, upload de backup). Nota A ou B: tudo bem. C ou pior: o jogo ou a chamada vai travar sempre que algo usar a internet ao mesmo tempo.\n\nO que ajuda: ligar o SQM / QoS (Smart Queue) no roteador, limitar a velocidade de downloads grandes a uns 90% da linha e usar cabo." });
            }
            if (verdict != "") l.Add(new Info2 { Title = "Resumo", Sub = verdict, Value = "", Warn = !verdict.StartsWith("Ótima"), Pill = verdict.StartsWith("Ótima") ? "Tudo certo" : "Atenção", Advice = verdict + "\n\nAs notas vêm só de números medidos agora: latência, variação, perda de pacotes, download, upload e latência sob carga." });
            if (r.Note != "") l.Add(new Info2 { Title = "Observação", Sub = r.Note.Trim(), Value = "", Warn = true, Pill = "Aviso", Advice = r.Note.Trim() });
            return l;
        }

        void RunStability()
        {
            List<Info2> res = null;
            RunOp(new Op { Title = "Testando a estabilidade da conexão", Step = "Preparando...", Total = 4, Bytes = false, ShowStats = false },
                delegate(Op o) { res = TestNet(o); o.Result = "Veja os resultados na lista."; },
                delegate(Op o) { if (res != null) netStab = res; });
        }

        // ------------------------------------------------------------ internet (somente leitura)
        static Info2 PingTest(string name, string host, Op op)
        {
            List<long> ms = new List<long>(); const int N = 20; int sent = 0;
            using (Ping p = new Ping())
                for (int i = 0; i < N && (op == null || !op.Cancel); i++)
                {
                    sent++;
                    try { PingReply r = p.Send(host, 1500); if (r.Status == IPStatus.Success) ms.Add(r.RoundtripTime); } catch { }
                    Thread.Sleep(120);
                }
            Info2 x = new Info2 { Title = name, Sub = host };
            if (ms.Count == 0) { x.Value = "sem resposta"; x.Pill = "Verificar"; x.Warn = true; x.Advice = "Nenhuma resposta. Pode ser falta de conexão ou um equipamento que bloqueia ping."; return x; }
            List<long> use = ms.Count > 4 ? ms.Skip(1).ToList() : ms;          // a primeira resposta inclui a resolução de rota
            List<long> sorted = use.OrderBy(v => v).ToList();
            double median = sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2.0;
            double jitter = use.Count < 2 ? 0 : Enumerable.Range(1, use.Count - 1).Average(i => Math.Abs((double)(use[i] - use[i - 1])));
            long worst = sorted[sorted.Count - 1];
            int loss = sent == 0 ? 0 : (sent - ms.Count) * 100 / sent;
            x.Value = median.ToString("0") + " ms";
            x.Sub = host + "  ·  variação " + jitter.ToString("0") + " ms  ·  pior " + worst + " ms  ·  perda " + loss + "% de " + sent + " pings";
            x.Warn = loss > 0 || jitter > 15 || median > 100 || worst > Math.Max(150, median * 4);
            x.Pill = x.Warn ? "Instável ou alto" : "Bom";
            x.Advice = x.Warn ? "Teste com cabo de rede em vez de Wi-Fi, pause downloads e reinicie o roteador. Se continuar, fale com a operadora. Picos isolados (pior ping muito acima da mediana) indicam interferência no Wi-Fi ou rede ocupada." : "Conexão estável neste destino (20 pings, mediana).";
            return x;
        }

        static List<Info2> TestNet(Op op)
        {
            List<Info2> r = new List<Info2>();
            string gw = null;
            try
            {
                gw = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up)
                    .SelectMany(n => n.GetIPProperties().GatewayAddresses).Select(g => g.Address)
                    .Where(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && a.ToString() != "0.0.0.0").Select(a => a.ToString()).FirstOrDefault();
            }
            catch { }
            op.Total = (gw != null ? 1 : 0) + 3; op.Done = 0;
            if (gw != null && !op.Cancel) { op.Step = "Pingando o seu roteador"; op.Current = gw; r.Add(PingTest("Seu roteador", gw, op)); op.Done++; }
            if (!op.Cancel) { op.Step = "Pingando a internet (Cloudflare)"; op.Current = "1.1.1.1"; r.Add(PingTest("Internet (Cloudflare)", "1.1.1.1", op)); op.Done++; }
            if (!op.Cancel) { op.Step = "Pingando a internet (Google)"; op.Current = "8.8.8.8"; r.Add(PingTest("Internet (Google)", "8.8.8.8", op)); op.Done++; }
            if (!op.Cancel)
            {
                op.Step = "Testando o DNS (achar sites pelo nome)"; op.Current = "5 consultas sem cache + 3 sites";
                // nomes que não existem nunca estão no cache do Windows: o tempo até a resposta "não existe" é o tempo real do servidor DNS
                List<long> dnsMs = new List<long>();
                for (int i = 0; i < 5 && !op.Cancel; i++)
                {
                    Stopwatch d = Stopwatch.StartNew();
                    try { Dns.GetHostAddresses("wfc-" + Guid.NewGuid().ToString("N").Substring(0, 12) + ".example.com"); } catch { }
                    d.Stop(); dnsMs.Add(d.ElapsedMilliseconds);
                }
                int ok = 0;
                foreach (string h in new[] { "www.microsoft.com", "store.steampowered.com", "www.youtube.com" }) { try { Dns.GetHostAddresses(h); ok++; } catch { } }
                double dnsMed = dnsMs.Count == 0 ? 0 : dnsMs.OrderBy(v => v).ElementAt(dnsMs.Count / 2);
                bool slow = dnsMed > 80;
                r.Add(new Info2 { Title = "DNS (resolver nomes de sites)", Sub = ok + " de 3 sites encontrados  ·  consultas sem cache", Value = dnsMed.ToString("0") + " ms", Warn = ok < 3 || slow, Pill = ok < 3 ? "Verificar" : (slow ? "Lento" : "OK"),
                    Advice = "Mede quanto o servidor DNS demora para responder (consultas a nomes novos, que não vêm do cache do Windows). Até 30 ms é ótimo; acima de 80 ms deixa sites e lojas de jogos lentos para abrir.\n\nSe estiver lento: troque o DNS do adaptador de rede para 1.1.1.1 / 1.0.0.1 (Cloudflare) ou 8.8.8.8 / 8.8.4.4 (Google).", Link = "ms-settings:network" });
                op.Done++;
            }
            return r;
        }
    }
}

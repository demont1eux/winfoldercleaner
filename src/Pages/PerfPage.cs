using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Aba Desempenho: monitoramento em tempo real (CPU, RAM, GPU, temperaturas),
    // benchmarks com histórico/comparação e teste de estabilidade com proteção térmica.
    public class PerfPage : ListPage
    {
        int mode; // 0 monitor, 1 benchmarks, 2 histórico
        BenchIntensity intensity = BenchIntensity.Rapido;
        bool busy, polling;
        string chipSig = "";
        readonly System.Windows.Forms.Timer liveTimer = new System.Windows.Forms.Timer();
        readonly TabStrip modeTabs = new TabStrip();
        readonly BufferedPanel chartHost = new BufferedPanel();
        readonly SparkChart cpuChart = new SparkChart { Title = "CPU (%)", LineColor = Theme.Accent, MaxValue = 100 };
        readonly SparkChart ramChart = new SparkChart { Title = "Memória RAM (%)", LineColor = Theme.Green, MaxValue = 100 };
        readonly SparkChart gpuChart = new SparkChart { Title = "GPU (%)", LineColor = Theme.Purple, MaxValue = 100 };
        readonly BufferedPanel histHost = new BufferedPanel();
        readonly SparkChart histChart = new SparkChart { Title = "Evolução de Benchmarks", LineColor = Theme.Blue };
        readonly FlatBtn btnRun, btnRefresh;
        HwSnapshot lastSnap;

        public PerfPage() : base("Desempenho", "Monitor de hardware em tempo real, benchmarks e teste de estabilidade")
        {
            List.ColTitle = "COMPONENTE / TESTE"; List.ColM1 = ""; List.ColM2 = ""; List.ColSize = "VALOR"; List.ColPill = "STATUS";
            btnRefresh = new FlatBtn("", 0, Ico.Refresh); btnRefresh.Tip = "Atualizar agora";
            btnRefresh.Click += delegate { PollOnce(true); };
            AddHead(btnRefresh);

            FlatBtn btnHud = new FlatBtn("Configurar HUD", 0, Ico.Monitor);
            btnHud.Tip = "Abrir a aba dedicada da HUD e Limitador de FPS";
            btnHud.Click += delegate { MainForm mf = FindForm() as MainForm; if (mf != null) mf.ShowTab(9); };
            AddHead(btnHud);

            btnRun = new FlatBtn("Executar teste", 4, Ico.Activity);
            btnRun.Click += delegate { RunSelectedBench(); };
            AddBtn(btnRun, true);

            modeTabs.Items = new string[] { "Monitor ao vivo", "Benchmarks & Stress", "Histórico" };
            modeTabs.Changed += delegate(int m) { SetMode(m); };
            Controls.Add(modeTabs);

            chartHost.BackColor = Theme.Bg;
            chartHost.Controls.Add(cpuChart);
            chartHost.Controls.Add(ramChart);
            chartHost.Controls.Add(gpuChart);
            chartHost.Resize += delegate { LayoutCharts(); };
            histHost.BackColor = Theme.Bg;
            histHost.Controls.Add(histChart);
            histHost.Resize += delegate { histChart.SetBounds(0, 0, histHost.Width, histHost.Height); };
            Extra = chartHost;
            ExtraH = Theme.Px(120);

            liveTimer.Interval = 1500;
            liveTimer.Tick += delegate { if (Visible && Activity.Active && mode == 0 && !busy) PollOnce(false); };
            VisibleChanged += delegate { if (Visible && mode == 0) liveTimer.Start(); else liveTimer.Stop(); };
        }

        protected override void Dispose(bool disposing) { if (disposing) liveTimer.Dispose(); base.Dispose(disposing); }

        public override void RefreshTheme()
        {
            cpuChart.LineColor = Theme.Accent;
            ramChart.LineColor = Theme.Green;
            gpuChart.LineColor = Theme.Purple;
            histChart.LineColor = Theme.Blue;
            Theme.ApplyRecursive(chartHost);
            Theme.ApplyRecursive(histHost);
            Rebuild();
            base.RefreshTheme();
        }

        public override void DoLayout()
        {
            Chips.Visible = (mode == 1);
            Search.Visible = (mode != 0);
            ExtraAboveChips = false;
            int pad = Theme.Px(22);
            int tabTop = Theme.Px(88);
            int sw = Math.Min(Theme.Px(248), Math.Max(Theme.Px(160), Width / 4));
            if (modeTabs != null && Width > 100)
            {
                int tabW = mode == 2 ? Math.Max(180, Width - pad * 2 - sw - Theme.Px(14)) : Math.Max(200, Width - pad * 2);
                modeTabs.SetBounds(pad, tabTop, tabW, Theme.Sx(34));
            }
            base.DoLayout();
            if (modeTabs != null && Width > 100 && Height > 100)
            {
                int top = tabTop + Theme.Sx(34) + Theme.Px(10);
                if (mode == 1)
                {
                    int chipsW = Math.Max(120, Width - pad * 2 - sw - Theme.Px(14));
                    Search.SetBounds(Width - pad - sw, top, sw, Theme.Px(34));
                    Chips.SetBounds(pad, top, chipsW, Theme.Px(36));
                    Chips.PerformLayout();
                    top += Theme.Px(42);
                }
                else if (mode == 2)
                {
                    Search.SetBounds(Width - pad - sw, tabTop, sw, Theme.Sx(34));
                    Search.BringToFront();
                    histHost.SetBounds(pad, top, Width - pad * 2, ExtraH);
                    top += ExtraH + Theme.Px(10);
                }
                else
                {
                    chartHost.SetBounds(pad, top, Width - pad * 2, ExtraH);
                    top += ExtraH + Theme.Px(10);
                }

                int bodyH = Math.Max(100, Height - top - Theme.Px(14));
                int dw = Width > Theme.Px(1040) ? Theme.Px(376) : Math.Max(Theme.Px(260), Width * 35 / 100);
                int rx = Width - pad - dw;
                int bh = Theme.Px(35), gap = Theme.Px(6);
                int total = btnRun.Visible ? bh + gap : 0;
                if (btnRun.Visible) btnRun.SetBounds(rx, top + bodyH - bh, dw, bh);
                Detail.SetBounds(rx, top, dw, Math.Max(50, bodyH - total));
                List.SetBounds(pad, top, Math.Max(220, rx - pad - Theme.Px(14)), Math.Max(50, bodyH));
            }
        }

        void LayoutCharts()
        {
            int w = chartHost.Width, h = chartHost.Height, gap = Theme.Px(10);
            int cw = Math.Max(80, (w - gap * 2) / 3);
            cpuChart.SetBounds(0, 0, cw, h);
            ramChart.SetBounds(cw + gap, 0, cw, h);
            gpuChart.SetBounds((cw + gap) * 2, 0, Math.Max(80, w - (cw + gap) * 2), h);
        }

        public void Load()
        {
            PollOnce(true);
            if (Visible && mode == 0) liveTimer.Start();
        }

        void SetMode(int m)
        {
            if (busy || mode == m) return;
            mode = m;
            if (m == 0 && Visible) liveTimer.Start(); else liveTimer.Stop();
            Extra = (m == 0) ? (Control)chartHost : (m == 2 ? (Control)histHost : null);
            ExtraH = (m == 0 || m == 2) ? Theme.Px(120) : 0;
            chartHost.Visible = (m == 0);
            histHost.Visible = (m == 2);
            if (Extra != chartHost && chartHost.Parent == this) Controls.Remove(chartHost);
            if (Extra != histHost && histHost.Parent == this) Controls.Remove(histHost);
            Rebuild();
        }

        void PollOnce(bool full)
        {
            if (polling) return;
            polling = true;
            Work.Run(delegate
            {
                HwSnapshot snap = null;
                try { snap = HwMonitor.Capture(full); }
                finally { polling = false; }
                if (snap == null) return;
                Work.Post(this, delegate
                {
                    if (IsDisposed) return;
                    lastSnap = snap;
                    cpuChart.RightText = snap.CpuUsagePct.ToString("0") + "%";
                    cpuChart.Push(snap.CpuUsagePct, 40);
                    ramChart.RightText = snap.RamUsagePct.ToString("0") + "% (" + Fmt.Size(snap.RamUsedBytes) + ")";
                    ramChart.Push(snap.RamUsagePct, 40);
                    if (snap.GpuUsagePct.HasValue)
                    {
                        gpuChart.RightText = snap.GpuUsagePct.Value.ToString("0") + "%" + (snap.GpuTempC.HasValue ? " · " + snap.GpuTempC.Value.ToString("0") + " °C" : "");
                        gpuChart.Push(snap.GpuUsagePct.Value, 40);
                    }
                    else
                    {
                        gpuChart.RightText = "Sem leitura";
                    }
                    if (mode == 0) Rebuild();
                });
            });
        }

        protected override void OnSearch() { Rebuild(); }
        protected override void OnSelected() { ShowDetail(); UpdateBtns(); }

        void UpdateBtns()
        {
            bool want = (mode == 1);
            if (btnRun.Visible != want) { btnRun.Visible = want; DoLayout(); }
        }

        void Rebuild()
        {
            if (modeTabs.Active != mode) { modeTabs.Active = mode; modeTabs.Invalidate(); }
            string sig = mode + "|" + intensity;
            if (sig != chipSig)
            {
                chipSig = sig;
                ClearChips();
                if (mode == 1)
                {
                    ChipLabel("Intensidade:");
                    Chip("Rápido", intensity == BenchIntensity.Rapido, delegate { intensity = BenchIntensity.Rapido; Rebuild(); });
                    Chip("Intermediário", intensity == BenchIntensity.Intermediario, delegate { intensity = BenchIntensity.Intermediario; Rebuild(); });
                    Chip("Prolongado", intensity == BenchIntensity.Prolongado, delegate { intensity = BenchIntensity.Prolongado; Rebuild(); });
                }
                DoLayout();
            }
            UpdateBtns();

            string q = Search.Text.Trim().ToLowerInvariant();
            List<Row> rows = new List<Row>();

            if (mode == 0)
            {
                List.ColM1 = "";
                Sub.Text = "Leitura nativa em tempo real. Sensores não expostos pelo BIOS são indicados claramente.";
                if (lastSnap != null)
                {
                    HwSnapshot s = lastSnap;
                    rows.Add(MakeHwRow("hw_cpu", Ico.Chip, "Processador (CPU)", s.CpuName + " · " + s.CpuCores + " núcleos · " + s.CpuClockMhz + " MHz",
                        Math.Round(s.CpuUsagePct) + "%" + (s.CpuTempC.HasValue ? " · " + Math.Round(s.CpuTempC.Value) + "°C" : ""),
                        s.CpuTempC.HasValue && s.CpuTempC.Value >= 85 ? "Quente" : (s.CpuUsagePct >= 90 ? "Alto" : "Normal"),
                        s.CpuTempC.HasValue && s.CpuTempC.Value >= 85 ? Theme.Red : Theme.Green,
                        s.CpuUsagePct / 100.0,
                        "Uso atual: " + s.CpuUsagePct + "%\nClock atual: " + s.CpuClockMhz + " MHz (Máx: " + s.CpuMaxClockMhz + " MHz)\nTemperatura: " + (s.CpuTempC.HasValue ? s.CpuTempC.Value + " °C" : "Sensor não exposto pelo BIOS/ACPI")));

                    rows.Add(MakeHwRow("hw_ram", Ico.Gauge, "Memória RAM", Fmt.Size(s.RamUsedBytes) + " em uso de " + Fmt.Size(s.RamTotalBytes),
                        s.RamUsagePct + "%", s.RamUsagePct >= 88 ? "Cheia" : (s.RamUsagePct >= 75 ? "Elevada" : "Normal"),
                        s.RamUsagePct >= 88 ? Theme.Red : (s.RamUsagePct >= 75 ? Theme.Amber : Theme.Green),
                        s.RamUsagePct / 100.0,
                        "RAM utilizada: " + Fmt.Size(s.RamUsedBytes) + "\nRAM total: " + Fmt.Size(s.RamTotalBytes)));

                    string gpuVal = (s.GpuUsagePct.HasValue ? Math.Round(s.GpuUsagePct.Value) + "% " : "") +
                        (s.VramTotalBytes > 0 ? Fmt.Size(s.VramUsedBytes) : "—");
                    rows.Add(MakeHwRow("hw_gpu", Ico.Layers, "Placa de Vídeo (GPU)", s.GpuName + (s.GpuTempC.HasValue ? " · Temp: " + s.GpuTempC.Value + " °C" : ""),
                        gpuVal.Trim(), s.GpuTempC.HasValue && s.GpuTempC.Value >= 85 ? "Quente" : "Ativa",
                        s.GpuTempC.HasValue && s.GpuTempC.Value >= 85 ? Theme.Red : Theme.Blue,
                        s.GpuUsagePct.HasValue ? s.GpuUsagePct.Value / 100.0 : 0,
                        "GPU: " + s.GpuName + "\nUso 3D: " + (s.GpuUsagePct.HasValue ? s.GpuUsagePct.Value + "%" : "Não exposto") +
                        "\nVRAM usada: " + (s.VramUsedBytes > 0 ? Fmt.Size(s.VramUsedBytes) : "—") +
                        "\nTemperatura: " + (s.GpuTempC.HasValue ? s.GpuTempC.Value + " °C" : "Sensor não exposto (disponível via NVIDIA)")));

                    foreach (DiskTempInfo d in s.Disks)
                    {
                        rows.Add(MakeHwRow("hw_disk_" + d.Name, Ico.Folder, "Armazenamento: " + d.Name, "Saúde SMART: " + d.Health,
                            d.TempC.HasValue ? d.TempC.Value + " °C" : "Sem sensor",
                            d.Health == "Saudável" ? (d.TempC.HasValue && d.TempC.Value >= 58 ? "Quente" : "OK") : d.Health,
                            d.Health == "Saudável" ? Theme.Green : Theme.Red,
                            0,
                            "Unidade: " + d.Name + "\nStatus SMART: " + d.Health + "\nTemperatura: " + (d.TempC.HasValue ? d.TempC.Value + " °C" : "Não exposta pelo controlador")));
                    }

                    foreach (string al in s.Alerts)
                    {
                        rows.Add(MakeHwRow("hw_alert_" + al, Ico.Shield, "Alerta de Desempenho", al, "Atenção", "Alerta", Theme.Amber, 0, al));
                    }
                }
            }
            else if (mode == 1)
            {
                List.ColM1 = "";
                Sub.Text = "Benchmarks medem velocidade; Testes de Estabilidade validam operação contínua com rampa gradual e corte em 90 °C.";
                rows.Add(MakeBenchRow("cpu_bench", Ico.Chip, "CPU Single-Core + Multi-Core", "Benchmark · Carga matemática real (primos + FPU) em 1 thread e todos os núcleos", intensity == BenchIntensity.Prolongado ? "~30 s" : (intensity == BenchIntensity.Intermediario ? "~16 s" : "~8 s"), "Desempenho", Theme.Blue));
                rows.Add(MakeBenchRow("gpu_bench", Ico.Layers, "GPU Renderização 3D (OpenGL)", "Benchmark · Mede FPS real em cena 3D acelerada por hardware", intensity == BenchIntensity.Prolongado ? "~20 s" : (intensity == BenchIntensity.Intermediario ? "~12 s" : "~6 s"), "Desempenho", Theme.Blue));
                rows.Add(MakeBenchRow("ram", Ico.Gauge, "RAM Banda + Latência + Integridade", "Benchmark · Leitura/escrita sequencial, pointer-chasing (ns) e padrão 0xAA", "~4 s", "Desempenho", Theme.Blue));
                rows.Add(MakeBenchRow("disk", Ico.Folder, "Armazenamento (Seq + 4K IOPS)", "Benchmark · Leitura/escrita sequencial e aleatória 4K com latência (ms)", "~5 s", "Desempenho", Theme.Blue));
                rows.Add(MakeBenchRow("stress_cpu", Ico.Shield, "Stress CPU Sustentado", "Estabilidade · Rampa 50% -> 75% -> 100%, verificação de erros e corte térmico 90 °C", intensity == BenchIntensity.Prolongado ? "120 s" : (intensity == BenchIntensity.Intermediario ? "45 s" : "15 s"), "Estabilidade", Theme.Amber));
                rows.Add(MakeBenchRow("stress_gpu", Ico.Shield, "Stress GPU Sustentado (OpenGL 3D)", "Estabilidade · Carga gráfica progressiva contínua com corte térmico em 90 °C", intensity == BenchIntensity.Prolongado ? "120 s" : (intensity == BenchIntensity.Intermediario ? "45 s" : "15 s"), "Estabilidade", Theme.Amber));
                rows.Add(MakeBenchRow("diag", Ico.Search, "Diagnóstico de sensores e hardware", "Diagnóstico · Lista cada sensor (CPU, GPU, VRAM, discos), fonte e motivo quando indisponível", "~3 s", "Diagnóstico", Theme.Green));
            }
            else
            {
                List.ColM1 = "VARIAÇÃO";
                Sub.Text = "Histórico salvo com comparação automática e variação percentual entre execuções.";
                List<BenchmarkResult> hist = Benchmark.History();
                if (hist.Count == 0) List.EmptyText = "Nenhum benchmark executado ainda\nVá em 'Benchmarks & Stress' e execute um teste para começar o histórico.";
                var chartPts = hist.Where(x => x.Score > 0).Reverse().Select(x => x.Score).ToList();
                histChart.Title = "Evolução de Pontuações (" + chartPts.Count + " execuções)";
                histChart.RightText = chartPts.Count > 0 ? chartPts.Last().ToString("0.##") : "";
                histChart.SetData(chartPts);

                for (int i = 0; i < hist.Count; i++)
                {
                    BenchmarkResult item = hist[i];
                    BenchmarkResult prev = null;
                    for (int j = i + 1; j < hist.Count; j++)
                        if (hist[j].Kind == item.Kind && hist[j].IsStabilityTest == item.IsStabilityTest && hist[j].Score > 0) { prev = hist[j]; break; }

                    string deltaTxt = "—";
                    Color deltaCol = Theme.Muted;
                    string cmpNote = "Primeira execução registrada para este teste.";
                    if (prev != null && item.Score > 0 && prev.Score > 0)
                    {
                        double pct = ((item.Score - prev.Score) / prev.Score) * 100.0;
                        deltaTxt = (pct >= 0 ? "+" : "") + pct.ToString("0.0") + "%";
                        deltaCol = pct > 1.0 ? Theme.Green : (pct < -1.0 ? Theme.Red : Theme.Muted);
                        cmpNote = "Anterior (" + prev.Timestamp + "): " + prev.Score.ToString("0.##") + " " + prev.Unit + "\nVariação: " + deltaTxt;
                    }

                    Color pillCol = (item.SafetyAborted || item.ErrorsDetected > 0) ? Theme.Red : (item.IsStabilityTest ? Theme.Amber : Theme.Blue);
                    Row r = new Row
                    {
                        Title = item.Kind + " · " + item.Summary,
                        Sub = item.Timestamp + " (" + item.Intensity + ") — " + item.Detail.Replace("\n", " · "),
                        M1 = deltaTxt,
                        M1Color = deltaCol,
                        SizeText = item.Score > 0 ? item.Score.ToString("0.##") + " " + item.Unit : (item.SafetyAborted ? "Abortado" : "0"),
                        Pill = item.SafetyAborted ? "Corte térmico" : (item.ErrorsDetected > 0 ? item.ErrorsDetected + " erros" : (item.IsStabilityTest ? "Estabilidade" : "Benchmark")),
                        PillColor = pillCol,
                        StripeColor = pillCol,
                        VectorIcon = item.IsStabilityTest ? Ico.Shield : Ico.Activity,
                        Icon = 3,
                        Tag = "hist_" + i,
                        DetailFn = delegate
                        {
                            Detail d = new Detail { Title = item.Kind + " (" + item.Timestamp + ")", Pill = item.Intensity, PillColor = pillCol, AdviceHead = "RESUMO", Advice = item.Summary };
                            d.Add("COMPARAÇÃO", cmpNote);
                            d.Add("DETALHES DO TESTE", item.Detail);
                            return d;
                        }
                    };
                    rows.Add(r);
                }
            }

            if (q != "") rows = rows.Where(r => (r.Title + " " + r.Sub).ToLowerInvariant().Contains(q)).ToList();
            List.SetItems(rows, true);
            ShowDetail();
        }

        static Detail D(string title, string text) { return new Detail { Title = title, AdviceHead = "DETALHES", Advice = text }; }

        static Row MakeHwRow(string tag, int ico, string title, string sub, string val, string pill, Color col, double bar, string detail)
        {
            return new Row
            {
                Title = title, Sub = sub, SizeText = val, Pill = pill, PillColor = col, StripeColor = col, Bar = bar, VectorIcon = ico, Icon = 3, Tag = tag,
                DetailFn = delegate { Detail d = D(title, detail); d.Pill = pill; d.PillColor = col; return d; }
            };
        }

        static Row MakeBenchRow(string id, int ico, string title, string sub, string dur, string pill, Color pillCol)
        {
            return new Row
            {
                Title = title, Sub = sub, SizeText = dur, Pill = pill, PillColor = pillCol, StripeColor = pillCol, VectorIcon = ico, Tag = id, Icon = 3,
                DetailFn = delegate { Detail d = D(title, sub); d.Pill = pill; d.PillColor = pillCol; d.Add("DURAÇÃO ESTIMADA", dur); return d; }
            };
        }

        static void RunDiagnostics(Op o)
        {
            o.Title = "Diagnóstico de hardware"; o.Step = "Lendo sensores (duas amostras para contadores de taxa)"; o.Total = 1; o.Done = 0;
            List<SensorStatus> list = HwMonitor.Diagnose();
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            sb.AppendLine("Executando " + (HwMonitor.IsElevated() ? "como administrador" : "SEM administrador (alguns sensores exigem)") + ".");
            int ok = 0;
            foreach (SensorStatus x in list)
            {
                if (x.Available) ok++;
                sb.AppendLine((x.Available ? "[OK]  " : "[N/D] ") + x.Name + (x.Value != "" ? ": " + x.Value : "") +
                    (x.Source != "" ? "  — fonte: " + x.Source : "") + (x.Note.Trim() != "" ? "  — " + x.Note.Trim() : ""));
            }
            sb.AppendLine(ok + " de " + list.Count + " sensores disponíveis.");
            o.Done = 1;
            o.Result = sb.ToString().TrimEnd();
        }

        void RunSelectedBench()
        {
            if (busy || List.Selected == null) return;
            string id = List.Selected.Tag as string;
            if (string.IsNullOrEmpty(id)) return;

            busy = true;
            BenchIntensity inten = intensity;
            Op op = new Op { Title = "Executando Teste", Cancellable = true };
            ProgressPanel.Go(op, delegate(Op o)
            {
                if (id == "cpu_bench") Benchmark.RunCpuBenchmark(o, inten);
                else if (id == "gpu_bench") Benchmark.RunGpu(o, inten, false);
                else if (id == "ram") Benchmark.RunRam(o, inten);
                else if (id == "disk") Benchmark.RunDisk(o, inten);
                else if (id == "stress_cpu") Benchmark.RunCpuStress(o, inten);
                else if (id == "stress_gpu") Benchmark.RunGpu(o, inten, true);
                else if (id == "diag") RunDiagnostics(o);
            }, delegate(Op o)
            {
                busy = false;
                if (!o.Cancel && !string.IsNullOrEmpty(o.Result))
                    HistoryLog.Add("Benchmark", o.Title, id.ToUpperInvariant(), o.Failed ? "Erro" : "Sucesso", "—", o.Result.Replace("\n", " | "), false, "");
                Rebuild();
            });
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Aba Desempenho: monitoramento em tempo real (CPU, GPU, RAM, VRAM, temperaturas),
    // benchmarks com histórico/comparação e teste de estabilidade com proteção térmica.
    public class PerfPage : ListPage
    {
        int mode; // 0 monitor, 1 benchmarks, 2 histórico
        BenchIntensity intensity = BenchIntensity.Rapido;
        bool busy;
        readonly System.Windows.Forms.Timer liveTimer = new System.Windows.Forms.Timer();
        readonly Panel chartHost = new Panel();
        readonly SparkChart cpuChart = new SparkChart { Title = "CPU (%)", LineColor = Theme.Accent, MaxValue = 100 };
        readonly SparkChart ramChart = new SparkChart { Title = "Memória RAM (%)", LineColor = Theme.Green, MaxValue = 100 };
        readonly Panel histHost = new Panel();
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

            chartHost.BackColor = Theme.Bg;
            chartHost.Controls.Add(cpuChart);
            chartHost.Controls.Add(ramChart);
            chartHost.Resize += delegate { LayoutCharts(); };
            histHost.BackColor = Theme.Bg;
            histHost.Controls.Add(histChart);
            histHost.Resize += delegate { histChart.SetBounds(0, 0, histHost.Width, histHost.Height); };
            Extra = chartHost;
            ExtraH = Theme.Px(122);

            liveTimer.Interval = 1500;
            liveTimer.Tick += delegate { if (Visible && Activity.Active && mode == 0 && !busy) PollOnce(false); };
            VisibleChanged += delegate { if (Visible && mode == 0) liveTimer.Start(); else liveTimer.Stop(); };
        }

        void LayoutCharts()
        {
            int w = chartHost.Width, h = chartHost.Height, gap = Theme.Px(10);
            int cw = Math.Max(100, (w - gap) / 2);
            cpuChart.SetBounds(0, 0, cw, h);
            ramChart.SetBounds(cw + gap, 0, w - cw - gap, h);
        }

        public void Load()
        {
            PollOnce(true);
            if (Visible && mode == 0) liveTimer.Start();
        }

        void SetMode(int m)
        {
            if (busy) return;
            mode = m;
            if (m == 0 && Visible) liveTimer.Start(); else liveTimer.Stop();
            Extra = (m == 0) ? (Control)chartHost : (m == 2 ? (Control)histHost : null);
            ExtraH = (m == 0 || m == 2) ? Theme.Px(122) : 0;
            chartHost.Visible = (m == 0);
            histHost.Visible = (m == 2);
            if (Extra != chartHost && chartHost.Parent == this) Controls.Remove(chartHost);
            if (Extra != histHost && histHost.Parent == this) Controls.Remove(histHost);
            Rebuild();
        }

        void PollOnce(bool full)
        {
            Work.Run(delegate
            {
                HwSnapshot snap = HwMonitor.Capture(full);
                Work.Post(this, delegate
                {
                    lastSnap = snap;
                    cpuChart.RightText = snap.CpuUsagePct + "%";
                    cpuChart.Push(snap.CpuUsagePct, 40);
                    ramChart.RightText = snap.RamUsagePct + "% (" + Fmt.Size(snap.RamUsedBytes) + ")";
                    ramChart.Push(snap.RamUsagePct, 40);
                    if (mode == 0) Rebuild();
                });
            });
        }

        protected override void OnSearch() { Rebuild(); }
        protected override void OnSelected() { ShowDetail(); UpdateBtns(); }

        void UpdateBtns()
        {
            btnRun.Visible = mode == 1;
            DoLayout();
        }

        void Rebuild()
        {
            ClearChips();
            string[] names = { "Monitor ao vivo", "Benchmarks & Stress", "Histórico" };
            for (int i = 0; i < names.Length; i++) { int k = i; Chip(names[i], mode == k, delegate { SetMode(k); }); }
            if (mode == 1)
            {
                ChipLabel("Intensidade:");
                Chip("Rápido", intensity == BenchIntensity.Rapido, delegate { intensity = BenchIntensity.Rapido; Rebuild(); });
                Chip("Intermediário", intensity == BenchIntensity.Intermediario, delegate { intensity = BenchIntensity.Intermediario; Rebuild(); });
                Chip("Prolongado", intensity == BenchIntensity.Prolongado, delegate { intensity = BenchIntensity.Prolongado; Rebuild(); });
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
                    rows.Add(MakeHwRow("Processador (CPU)", s.CpuName + " · " + s.CpuCores + " núcleos · " + s.CpuClockMhz + " MHz",
                        s.CpuUsagePct + "%" + (s.CpuTempC.HasValue ? " · " + s.CpuTempC.Value + " °C" : ""),
                        s.CpuTempC.HasValue && s.CpuTempC.Value >= 85 ? "Quente" : (s.CpuUsagePct >= 90 ? "Alto" : "Normal"),
                        s.CpuTempC.HasValue && s.CpuTempC.Value >= 85 ? Theme.Red : Theme.Green,
                        "Uso atual: " + s.CpuUsagePct + "%\nClock atual: " + s.CpuClockMhz + " MHz (Máx: " + s.CpuMaxClockMhz + " MHz)\nTemperatura: " + (s.CpuTempC.HasValue ? s.CpuTempC.Value + " °C" : "Sensor não exposto pelo BIOS/ACPI")));

                    rows.Add(MakeHwRow("Memória RAM", Fmt.Size(s.RamUsedBytes) + " em uso de " + Fmt.Size(s.RamTotalBytes),
                        s.RamUsagePct + "%", s.RamUsagePct >= 88 ? "Cheia" : (s.RamUsagePct >= 75 ? "Elevada" : "Normal"),
                        s.RamUsagePct >= 88 ? Theme.Red : (s.RamUsagePct >= 75 ? Theme.Amber : Theme.Green),
                        "RAM utilizada: " + Fmt.Size(s.RamUsedBytes) + "\nRAM total: " + Fmt.Size(s.RamTotalBytes)));

                    string gpuVal = (s.GpuUsagePct.HasValue ? s.GpuUsagePct.Value + "% " : "") +
                        (s.VramTotalBytes > 0 ? Fmt.Size(s.VramUsedBytes) + " / " + Fmt.Size(s.VramTotalBytes) : "—");
                    rows.Add(MakeHwRow("Placa de Vídeo (GPU)", s.GpuName + (s.GpuTempC.HasValue ? " · Temp: " + s.GpuTempC.Value + " °C" : ""),
                        gpuVal.Trim(), s.GpuTempC.HasValue && s.GpuTempC.Value >= 85 ? "Quente" : "Ativa",
                        s.GpuTempC.HasValue && s.GpuTempC.Value >= 85 ? Theme.Red : Theme.Blue,
                        "GPU: " + s.GpuName + "\nUso 3D: " + (s.GpuUsagePct.HasValue ? s.GpuUsagePct.Value + "%" : "Não exposto") +
                        "\nVRAM usada: " + (s.VramUsedBytes > 0 ? Fmt.Size(s.VramUsedBytes) : "—") +
                        "\nTemperatura: " + (s.GpuTempC.HasValue ? s.GpuTempC.Value + " °C" : "Sensor não exposto (disponível via NVIDIA)")));

                    foreach (DiskTempInfo d in s.Disks)
                    {
                        rows.Add(MakeHwRow("Armazenamento: " + d.Name, "Saúde SMART: " + d.Health,
                            d.TempC.HasValue ? d.TempC.Value + " °C" : "Sem sensor",
                            d.Health == "Saudável" ? (d.TempC.HasValue && d.TempC.Value >= 58 ? "Quente" : "OK") : d.Health,
                            d.Health == "Saudável" ? Theme.Green : Theme.Red,
                            "Unidade: " + d.Name + "\nStatus SMART: " + d.Health + "\nTemperatura: " + (d.TempC.HasValue ? d.TempC.Value + " °C" : "Não exposta pelo controlador")));
                    }

                    foreach (string al in s.Alerts)
                    {
                        rows.Add(MakeHwRow("Alerta de Desempenho", al, "Atenção", "Alerta", Theme.Amber, al));
                    }
                }
            }
            else if (mode == 1)
            {
                List.ColM1 = "";
                Sub.Text = "Benchmarks medem velocidade; Testes de Estabilidade validam operação contínua com rampa gradual e corte em 90 °C.";
                rows.Add(MakeBenchRow("cpu_bench", "[Benchmark] CPU Single-Core + Multi-Core", "Carga matemática real (crivo de primos + FPU) em 1 thread e todos os núcleos", intensity == BenchIntensity.Prolongado ? "~30 s" : (intensity == BenchIntensity.Intermediario ? "~16 s" : "~8 s"), "Desempenho", Theme.Blue));
                rows.Add(MakeBenchRow("gpu_bench", "[Benchmark] GPU Renderização 3D (OpenGL)", "Mede FPS real em cena 3D acelerada por hardware", intensity == BenchIntensity.Prolongado ? "~20 s" : (intensity == BenchIntensity.Intermediario ? "~12 s" : "~6 s"), "Desempenho", Theme.Blue));
                rows.Add(MakeBenchRow("ram", "[Benchmark] RAM Banda + Latência + Integridade", "Leitura/escrita sequencial, pointer-chasing (ns) e padrão 0xAA", "~4 s", "Desempenho", Theme.Blue));
                rows.Add(MakeBenchRow("disk", "[Benchmark] Armazenamento (Seq + 4K IOPS)", "Leitura/escrita sequencial e aleatória 4K com latência (ms)", "~5 s", "Desempenho", Theme.Blue));
                rows.Add(MakeBenchRow("stress_cpu", "[Estabilidade] Stress CPU Sustentado", "Rampa 50% -> 75% -> 100%, verificação de erros e corte térmico 90 °C", intensity == BenchIntensity.Prolongado ? "120 s" : (intensity == BenchIntensity.Intermediario ? "45 s" : "15 s"), "Estabilidade", Theme.Amber));
                rows.Add(MakeBenchRow("diag", "[Diagnóstico] Sensores e hardware", "Lista cada sensor (CPU, GPU, VRAM, discos): valor, fonte da leitura e, quando indisponível, o motivo real", "~3 s", "Diagnóstico", Theme.Green));
                rows.Add(MakeBenchRow("stress_gpu", "[Estabilidade] Stress GPU Sustentado (OpenGL 3D)", "Carga gráfica progressiva contínua com corte térmico em 90 °C", intensity == BenchIntensity.Prolongado ? "120 s" : (intensity == BenchIntensity.Intermediario ? "45 s" : "15 s"), "Estabilidade", Theme.Amber));
            }
            else
            {
                List.ColM1 = "VARIAÇÃO";
                Sub.Text = "Histórico salvo com comparação automática e variação percentual entre execuções.";
                List<BenchmarkResult> hist = Benchmark.History();
                if (hist.Count == 0) List.EmptyText = "Nenhum benchmark executado ainda.";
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

                    Row r = new Row
                    {
                        Title = (item.IsStabilityTest ? "[Estabilidade] " : "[Bench] ") + item.Kind + " · " + item.Summary,
                        Sub = item.Timestamp + " (" + item.Intensity + ") — " + item.Detail.Replace("\n", " · "),
                        M1 = deltaTxt,
                        M1Color = deltaCol,
                        SizeText = item.Score > 0 ? item.Score.ToString("0.##") + " " + item.Unit : (item.SafetyAborted ? "Abortado" : "0"),
                        Pill = item.SafetyAborted ? "Corte térmico" : (item.ErrorsDetected > 0 ? item.ErrorsDetected + " erros" : item.Kind),
                        PillColor = (item.SafetyAborted || item.ErrorsDetected > 0) ? Theme.Red : (item.IsStabilityTest ? Theme.Amber : Theme.Blue),
                        VectorIcon = item.IsStabilityTest ? Ico.Shield : Ico.Activity,
                        Icon = 3,
                        DetailFn = delegate { return D(item.Kind + " (" + item.Timestamp + ")", item.Summary + "\n\n" + cmpNote + "\n\n" + item.Detail); }
                    };
                    rows.Add(r);
                }
            }

            if (q != "") rows = rows.Where(r => (r.Title + " " + r.Sub).ToLowerInvariant().Contains(q)).ToList();
            List.SetItems(rows, true);
            ShowDetail();
        }

        static Detail D(string title, string text) { return new Detail { Title = title, AdviceHead = "DETALHES", Advice = text }; }

        static Row MakeHwRow(string title, string sub, string val, string pill, Color col, string detail)
        {
            return new Row
            {
                Title = title, Sub = sub, SizeText = val, Pill = pill, PillColor = col, Icon = 3,
                DetailFn = delegate { return D(title, detail); }
            };
        }

        static Row MakeBenchRow(string id, string title, string sub, string dur, string pill, Color pillCol)
        {
            return new Row
            {
                Title = title, Sub = sub, SizeText = dur, Pill = pill, PillColor = pillCol, StripeColor = pillCol, Tag = id, Icon = 3,
                DetailFn = delegate { return D(title, sub + "\n\nDuração estimada: " + dur); }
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

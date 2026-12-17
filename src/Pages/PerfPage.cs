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
        bool busy;
        readonly System.Windows.Forms.Timer liveTimer = new System.Windows.Forms.Timer();
        readonly Panel chartHost = new Panel();
        readonly SparkChart cpuChart = new SparkChart { Title = "CPU (%)", LineColor = Theme.Accent, MaxValue = 100 };
        readonly SparkChart ramChart = new SparkChart { Title = "Memória RAM (%)", LineColor = Theme.Green, MaxValue = 100 };
        readonly FlatBtn btnRun, btnRefresh;
        HwSnapshot lastSnap;

        public PerfPage() : base("Desempenho", "Monitor de hardware em tempo real, benchmarks e teste de estabilidade")
        {
            List.ColTitle = "COMPONENTE / TESTE"; List.ColM1 = ""; List.ColM2 = ""; List.ColSize = "VALOR"; List.ColPill = "STATUS";
            btnRefresh = new FlatBtn("", 0, Ico.Refresh); btnRefresh.Tip = "Atualizar agora";
            btnRefresh.Click += delegate { PollOnce(true); };
            AddHead(btnRefresh);

            FlatBtn btnHud = new FlatBtn("HUD / FPS", 0, Ico.Monitor);
            btnHud.Tip = "Sobreposição HUD (estilo MSI Afterburner) e Limitador de FPS";
            btnHud.Click += delegate { using (OverlayDialog d = new OverlayDialog()) d.ShowDialog(this); };
            AddHead(btnHud);

            btnRun = new FlatBtn("Executar teste", 4, Ico.Activity);
            btnRun.Click += delegate { RunSelectedBench(); };
            AddBtn(btnRun, true);

            chartHost.BackColor = Theme.Bg;
            chartHost.Controls.Add(cpuChart);
            chartHost.Controls.Add(ramChart);
            chartHost.Resize += delegate { LayoutCharts(); };
            Extra = chartHost;
            ExtraH = Theme.Px(122);

            liveTimer.Interval = 1500;
            liveTimer.Tick += delegate { if (Visible && mode == 0 && !busy) PollOnce(false); };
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
            Extra = (m == 0) ? chartHost : null;
            ExtraH = (m == 0) ? Theme.Px(122) : 0;
            chartHost.Visible = (m == 0);
            if (Extra == null && chartHost.Parent == this) Controls.Remove(chartHost);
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
            string[] names = { "Monitor ao vivo", "Benchmarks", "Histórico de Benchmarks" };
            for (int i = 0; i < names.Length; i++) { int k = i; Chip(names[i], mode == k, delegate { SetMode(k); }); }
            UpdateBtns();

            string q = Search.Text.Trim().ToLowerInvariant();
            List<Row> rows = new List<Row>();

            if (mode == 0)
            {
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
                Sub.Text = "Selecione um teste e clique em Executar. O teste de estabilidade possui corte térmico automático.";
                rows.Add(MakeBenchRow("cpu", "Benchmark de CPU (Multi-thread)", "Carga matemática intensiva por 4 segundos", "~4 s", "Seguro"));
                rows.Add(MakeBenchRow("ram", "Benchmark de Memória RAM", "Mede largura de banda de cópia sequencial (MB/s)", "~2 s", "Seguro"));
                rows.Add(MakeBenchRow("disk", "Benchmark de Disco (Leitura e Escrita)", "Testa 128 MB sequenciais na unidade do sistema", "~3 s", "Seguro"));
                rows.Add(MakeBenchRow("gpu", "Benchmark de Renderização (GPU / 2D)", "Renderiza quadros 1080p e mede FPS médio", "~4 s", "Seguro"));
                rows.Add(MakeBenchRow("stability", "Teste de Estabilidade Monitorado", "Carga sustentada (20 s) com proteção contra superaquecimento (92 °C)", "~20 s", "Protegido"));
                rows.Add(MakeBenchRow("stress_cpu", "Stress Máximo Seguro — CPU", "Estressa 100% dos núcleos por 30 s para testar temperatura e clock máximo (corte em 90 °C)", "~30 s", "Corte 90 °C"));
                rows.Add(MakeBenchRow("stress_gpu", "Stress Máximo Seguro — GPU (OpenGL 3D)", "Renderização 3D contínua na GPU por 25 s para testar temperatura e uso máximo (corte em 90 °C)", "~25 s", "Corte 90 °C"));
            }
            else
            {
                Sub.Text = "Histórico salvo dos seus benchmarks para comparar evolução de desempenho.";
                List<BenchmarkResult> hist = Benchmark.History();
                if (hist.Count == 0) List.EmptyText = "Nenhum benchmark executado ainda.";
                foreach (BenchmarkResult h in hist)
                {
                    BenchmarkResult item = h;
                    Row r = new Row
                    {
                        Title = item.Kind + " · " + item.Summary,
                        Sub = item.Timestamp + " — " + item.Detail,
                        SizeText = item.Score > 0 ? item.Score.ToString("0.##") + " " + item.Unit : "Abortado",
                        Pill = item.SafetyAborted ? "Corte térmico" : item.Kind,
                        PillColor = item.SafetyAborted ? Theme.Red : Theme.Blue,
                        DetailFn = delegate { return D(item.Kind + " (" + item.Timestamp + ")", item.Summary + "\n\n" + item.Detail); }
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

        static Row MakeBenchRow(string id, string title, string sub, string dur, string pill)
        {
            return new Row
            {
                Title = title, Sub = sub, SizeText = dur, Pill = pill, PillColor = Theme.Green, Tag = id, Icon = 3,
                DetailFn = delegate { return D(title, sub + "\n\nDuração estimada: " + dur); }
            };
        }

        void RunSelectedBench()
        {
            if (busy || List.Selected == null) return;
            string id = List.Selected.Tag as string;
            if (string.IsNullOrEmpty(id)) return;

            busy = true;
            Op op = new Op { Title = "Executando Benchmark", Cancellable = true };
            ProgressPanel.Go(op, delegate(Op o)
            {
                if (id == "cpu") Benchmark.RunCpu(o);
                else if (id == "ram") Benchmark.RunRam(o);
                else if (id == "disk") Benchmark.RunDisk(o);
                else if (id == "gpu") Benchmark.RunGpuRender(o);
                else if (id == "stability") Benchmark.RunStability(o);
                else if (id == "stress_cpu") Benchmark.RunCpuStressMax(o);
                else if (id == "stress_gpu") Benchmark.RunGpuStressMax(o);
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

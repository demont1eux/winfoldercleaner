using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Aba Saúde: PC Health Score (0-100) transparente, histórico de evolução,
    // diagnóstico preventivo do Windows e correções guiadas.
    public class HealthPage : ListPage
    {
        readonly BufferedPanel topHost = new BufferedPanel();
        readonly ScoreGauge gauge = new ScoreGauge();
        readonly SparkChart trend = new SparkChart { Title = "Evolução da Saúde do PC", LineColor = Theme.Green, MaxValue = 100 };
        readonly FlatBtn btnFix, btnWinUpd, btnScan;
        HealthReport current;
        List<DiagFinding> findings = new List<DiagFinding>();
        int viewMode; // 0 = Diagnóstico Inteligente, 1 = Pontuação (0-100)
        bool scanning, onlyAlerts;
        string chipSig = "";

        public HealthPage() : base("Saúde & Diagnóstico", "Diagnóstico inteligente de CPU, GPU, temperatura, RAM, VRAM e drivers + nota de saúde (0–100)")
        {
            List.ColTitle = "INDICADOR"; List.ColM1 = ""; List.ColM2 = ""; List.ColSize = "PONTOS"; List.ColPill = "STATUS";
            List.EmptyText = "Avaliando integridade do sistema, sensores e drivers...\nO resultado aparecerá em alguns segundos.";

            btnScan = new FlatBtn("Reavaliar saúde", 1, Ico.Refresh);
            btnScan.Click += delegate { Load(); };
            AddHead(btnScan);

            btnFix = new FlatBtn("Corrigir", 4, Ico.Sparkle);
            btnFix.Click += delegate { RunFix(); };
            btnWinUpd = new FlatBtn("Windows Update (drivers)", 0, Ico.External);
            btnWinUpd.Tip = "Abre as Atualizações Opcionais do Windows Update para instalar drivers oficiais com segurança";
            btnWinUpd.Click += delegate { try { Process.Start(new ProcessStartInfo("ms-settings:windowsupdate-optionalupdates") { UseShellExecute = true }); } catch { } };
            AddBtn(btnFix, true);
            AddBtn(btnWinUpd, true);

            topHost.BackColor = Theme.Bg;
            topHost.Controls.Add(gauge);
            topHost.Controls.Add(trend);
            topHost.Resize += delegate { LayoutTop(); };
            Extra = topHost;
            ExtraH = Theme.Px(148);
        }

        void LayoutTop()
        {
            int w = topHost.Width, h = topHost.Height, gap = Theme.Px(12);
            int gw = Theme.Px(190);
            gauge.SetBounds(0, 0, gw, h);
            trend.SetBounds(gw + gap, 0, Math.Max(100, w - gw - gap), h);
        }

        public void Load()
        {
            if (scanning) return;
            scanning = true;
            SetBusy("Analisando integridade do Windows, discos, drivers, logs e sensores...");
            Work.Run(delegate
            {
                HealthReport rep = HealthScore.Evaluate();
                List<HealthHistoryPoint> hist = HealthScore.History();
                HwSnapshot snap = HwMonitor.Capture(true);
                List<DriverItem> drv = new List<DriverItem>();
                try { string drvNote; drv = DriverAudit.Scan(out drvNote); } catch { }
                List<GpuRow> gpu = new List<GpuRow>();
                try { gpu = SysInfo.Gpu(); } catch { }
                List<DiagFinding> diag = Diagnostics.Analyze(snap, drv, gpu);
                Work.Post(this, delegate
                {
                    scanning = false;
                    SetBusy(null);
                    current = rep;
                    findings = diag;
                    int alerts = diag.Count(f => f.Severity != "OK");
                    Sub.Text = "Nota " + rep.TotalScore + "/100 (" + rep.Grade + ")  ·  " + (alerts == 0 ? "tudo funcionando normalmente" : alerts + (alerts == 1 ? " ponto de atenção encontrado" : " pontos de atenção encontrados"));
                    gauge.Score = rep.TotalScore;
                    gauge.GradeText = rep.Grade;
                    gauge.Invalidate();
                    trend.RightText = rep.TotalScore + "/100";
                    trend.SetData(hist.Select(x => (double)x.Score));
                    Rebuild();
                });
            });
        }

        protected override void OnSearch() { Rebuild(); }
        protected override void OnSelected() { ShowDetail(); UpdateBtns(); }

        HealthMetric Sel() { return List.Selected != null ? List.Selected.Tag as HealthMetric : null; }

        void UpdateBtns()
        {
            DiagFinding df = List.Selected != null ? List.Selected.Tag as DiagFinding : null;
            if (df != null)
            {
                bool has = df.GoTab >= 0 && !string.IsNullOrEmpty(df.ActionLabel);
                btnFix.Visible = has;
                if (has) btnFix.Text = df.ActionLabel;
                btnWinUpd.Visible = (df.Category == "Drivers" && df.Severity != "OK");
                DoLayout();
                return;
            }
            HealthMetric m = Sel();
            bool hasM = m != null && !string.IsNullOrEmpty(m.FixAction);
            btnFix.Visible = hasM;
            if (hasM) btnFix.Text = m.FixLabel;
            btnWinUpd.Visible = false;
            DoLayout();
        }

        void Rebuild()
        {
            int issues = findings.Count(f => f.Severity != "OK");
            string sig = viewMode + "|" + onlyAlerts + "|" + issues + "|" + findings.Count + "|" + (current != null ? current.TotalScore : -1);
            if (sig != chipSig)
            {
                chipSig = sig;
                ClearChips();
                Chip("Diagnóstico Inteligente" + (issues > 0 ? " (" + issues + ")" : ""), viewMode == 0, delegate { viewMode = 0; Rebuild(); });
                Chip("Pontuação (0–100)", viewMode == 1, delegate { viewMode = 1; Rebuild(); });
                if (viewMode == 0 && issues > 0)
                {
                    ChipLabel("Filtrar:");
                    Chip("Só alertas (" + issues + ")", onlyAlerts, delegate { onlyAlerts = !onlyAlerts; Rebuild(); });
                }
            }
            UpdateBtns();
            if (current == null) return;
            string q = Search.Text.Trim().ToLowerInvariant();
            List<Row> rows = new List<Row>();
            if (viewMode == 0)
            {
                List.ColTitle = "DIAGNÓSTICO"; List.ColSize = "ÁREA"; List.ColPill = "STATUS";
                foreach (DiagFinding f in findings)
                {
                    DiagFinding item = f;
                    if (onlyAlerts && item.Severity == "OK") continue;
                    if (q != "" && !(item.Category + " " + item.Title + " " + item.Summary).ToLowerInvariant().Contains(q)) continue;
                    Color col = item.Severity == "OK" ? Theme.Green : (item.Severity == "Atenção" ? Theme.Amber : Theme.Red);
                    rows.Add(new Row
                    {
                        Title = item.Title,
                        Sub = item.Summary,
                        SizeText = item.Category,
                        Pill = item.Severity,
                        PillColor = col,
                        StripeColor = col,
                        VectorIcon = item.Severity == "OK" ? Ico.Check : Ico.Shield,
                        Icon = 3,
                        Tag = item,
                        DetailFn = delegate
                        {
                            Detail d = new Detail
                            {
                                Title = item.Title,
                                Pill = item.Category + " · " + item.Severity,
                                PillColor = col,
                                AdviceHead = "DIAGNÓSTICO",
                                Advice = item.Summary
                            };
                            d.Add("CAUSAS POSSÍVEIS", item.Causes);
                            d.Add("SOLUÇÕES RECOMENDADAS", item.Solutions);
                            return d;
                        }
                    });
                }
            }
            else
            {
                List.ColTitle = "INDICADOR"; List.ColSize = "PONTOS"; List.ColPill = "STATUS";
                foreach (HealthMetric m in current.Metrics)
                {
                    HealthMetric item = m;
                    if (q != "" && !(item.Name + " " + item.Summary).ToLowerInvariant().Contains(q)) continue;
                    Color col = item.Status == "Bom" ? Theme.Green : (item.Status == "Atenção" ? Theme.Amber : Theme.Red);
                    rows.Add(new Row
                    {
                        Title = item.Name,
                        Sub = item.Summary,
                        SizeText = item.Score + " / " + item.MaxScore,
                        Pill = item.Status,
                        PillColor = col,
                        VectorIcon = item.Status == "Bom" ? Ico.Check : Ico.Shield,
                        Tag = item,
                        Icon = 3,
                        DetailFn = delegate
                        {
                            return new Detail
                            {
                                Title = item.Name + " (" + item.Score + "/" + item.MaxScore + " pts)",
                                Pill = item.Status,
                                PillColor = col,
                                AdviceHead = "DIAGNÓSTICO",
                                Advice = item.Detail
                            };
                        }
                    });
                }
            }
            List.SetItems(rows, true);
            ShowDetail();
        }

        public override void RefreshTheme()
        {
            trend.LineColor = Theme.Green;
            Rebuild();
            base.RefreshTheme();
        }

        void RunFix()
        {
            DiagFinding df = List.Selected != null ? List.Selected.Tag as DiagFinding : null;
            if (df != null && df.GoTab >= 0)
            {
                MainForm mf0 = FindForm() as MainForm;
                if (mf0 != null) mf0.ShowTab(df.GoTab);
                return;
            }
            HealthMetric m = Sel();
            if (m == null || string.IsNullOrEmpty(m.FixAction)) return;
            MainForm mf = FindForm() as MainForm;
            switch (m.FixAction)
            {
                case "clean": if (mf != null) mf.OpenClean(0, 1, ""); break;
                case "startup": if (mf != null) mf.ShowTab(3); break;
                case "processes": if (mf != null) mf.ShowTab(5); break;
                case "sfc":
                case "dism":
                    MaintTask t = Maintenance.All().FirstOrDefault(x => x.Id == m.FixAction);
                    if (t != null)
                    {
                        if (!string.IsNullOrEmpty(t.Confirm) && !Confirm(this, t.Confirm, t.Title, false, "Executar", "Cancelar")) return;
                        Op op = new Op { Title = t.Title, ShowStats = false, Indeterminate = true };
                        ProgressPanel.Go(op, delegate(Op o) { string err = t.Run(o); if (err != null) o.Error = err; }, delegate { Load(); });
                    }
                    break;
                case "devmgmt":
                    try { Process.Start(new ProcessStartInfo("devmgmt.msc") { UseShellExecute = true }); } catch { }
                    break;
            }
        }
    }
}

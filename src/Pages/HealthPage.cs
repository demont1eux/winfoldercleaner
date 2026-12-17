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
        readonly Panel topHost = new Panel();
        readonly ScoreGauge gauge = new ScoreGauge();
        readonly SparkChart trend = new SparkChart { Title = "Evolução da Saúde do PC", LineColor = Theme.Green, MaxValue = 100 };
        readonly FlatBtn btnFix, btnScan;
        HealthReport current;
        bool scanning;

        public HealthPage() : base("Saúde do PC", "Nota transparente (0 a 100) baseada em integridade, discos, drivers, logs e temperaturas")
        {
            List.ColTitle = "INDICADOR"; List.ColM1 = ""; List.ColM2 = ""; List.ColSize = "PONTOS"; List.ColPill = "STATUS";

            btnScan = new FlatBtn("Reavaliar saúde", 1, Ico.Refresh);
            btnScan.Click += delegate { Load(); };
            AddHead(btnScan);

            btnFix = new FlatBtn("Corrigir", 4, Ico.Sparkle);
            btnFix.Click += delegate { RunFix(); };
            AddBtn(btnFix, true);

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
                Work.Post(this, delegate
                {
                    scanning = false;
                    SetBusy(null);
                    current = rep;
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
            HealthMetric m = Sel();
            bool has = m != null && !string.IsNullOrEmpty(m.FixAction);
            btnFix.Visible = has;
            if (has) btnFix.Text = m.FixLabel;
            DoLayout();
        }

        void Rebuild()
        {
            UpdateBtns();
            if (current == null) return;
            string q = Search.Text.Trim().ToLowerInvariant();
            List<Row> rows = new List<Row>();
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
            List.SetItems(rows, true);
            ShowDetail();
        }

        void RunFix()
        {
            HealthMetric m = Sel();
            if (m == null || string.IsNullOrEmpty(m.FixAction)) return;
            MainForm mf = FindForm() as MainForm;
            switch (m.FixAction)
            {
                case "clean": if (mf != null) mf.ShowTab(2); break;
                case "startup": if (mf != null) mf.ShowTab(3); break;
                case "processes": if (mf != null) mf.ShowTab(5); break;
                case "sfc":
                case "dism":
                    MaintTask t = Maintenance.All().FirstOrDefault(x => x.Id == m.FixAction);
                    if (t != null)
                    {
                        if (!string.IsNullOrEmpty(t.Confirm) && MessageBox.Show(this, t.Confirm, t.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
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

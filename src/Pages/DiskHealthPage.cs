using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // v4: aba Discos. Saúde (S.M.A.R.T.) de cada disco físico com veredito explicado, e as unidades (C:, D:, pendrive).
    // Leitura via Windows (WMI), baseada no módulo de saúde de discos do ResetExplode (MIT). Só lê, nunca escreve no disco.
    public class DiskHealthPage : ListPage
    {
        readonly FlatBtn btnReload, btnExport, btnMap;
        List<DiskCard> cards = new List<DiskCard>();
        List<DriveCard> drives = new List<DriveCard>();
        bool loading;

        public DiskHealthPage() : base("Discos", "Saúde (S.M.A.R.T.), temperatura, desgaste e espaço de cada disco e unidade")
        {
            List.ColTitle = "DISCO / UNIDADE"; List.ColM1 = "TIPO"; List.ColM2 = "USO"; List.ColSize = "TAMANHO"; List.ColPill = "SAÚDE";
            btnReload = new FlatBtn("Reler discos", 1, Ico.Refresh);
            btnReload.Click += delegate { Load(); };
            AddHead(btnReload);
            btnMap = new FlatBtn("Ver no mapa de espaço", 1, Ico.Layers);
            btnMap.Click += delegate { if (OpenMap != null && List.Selected != null && List.Selected.Tag is DriveCard) OpenMap(((DriveCard)List.Selected.Tag).Letter + "\\"); };
            btnExport = new FlatBtn("Exportar relatório", 0, Ico.Export);
            btnExport.Click += delegate { Export(); };
            AddBtn(btnMap, true); AddBtn(btnExport, true);
            List.EmptyText = "Lendo os discos...";
            UpdateBtns();
        }

        // preenchido pela janela principal: abre a aba Armazenamento numa unidade
        public Action<string> OpenMap;

        protected override void OnSearch() { Rebuild(); }
        protected override void OnSelected() { ShowDetail(); UpdateBtns(); }
        void UpdateBtns() { btnMap.Enabled = List.Selected != null && List.Selected.Tag is DriveCard; btnExport.Enabled = cards.Count > 0; }

        public static Color VerdictColor(DiskVerdict v)
        {
            switch (v) { case DiskVerdict.Good: return Theme.Green; case DiskVerdict.Warning: return Theme.Amber; case DiskVerdict.Critical: return Theme.Red; default: return Theme.Muted; }
        }

        public void Load()
        {
            if (loading) return;
            loading = true; SetBusy("Lendo discos e S.M.A.R.T. (pode levar alguns segundos)...");
            Work.Run(delegate
            {
                List<DiskCard> c = new List<DiskCard>(); List<DriveCard> d = new List<DriveCard>();
                try { c = DiskSmart.Read(); } catch (Exception ex) { Crash.Log("Discos", "S.M.A.R.T.", ex); }
                try { d = DiskSmart.Drives(); } catch (Exception ex) { Crash.Log("Discos", "Unidades", ex); }
                Work.Post(this, delegate
                {
                    loading = false; SetBusy(null);
                    cards = c; drives = d;
                    int bad = c.Count(x => x.Verdict == DiskVerdict.Critical), warn = c.Count(x => x.Verdict == DiskVerdict.Warning);
                    Sub.Text = c.Count + " disco(s)" + (bad > 0 ? "  ·  " + bad + " CRÍTICO(S)" : "") + (warn > 0 ? "  ·  " + warn + " com atenção" : "") + (bad + warn == 0 && c.Count > 0 ? "  ·  nenhum problema encontrado" : "");
                    Rebuild();
                });
            });
        }

        void Rebuild()
        {
            string q = Search.Text.Trim().ToLowerInvariant();
            List<Row> rows = new List<Row>();
            foreach (DiskCard c0 in cards)
            {
                DiskCard c = c0;
                if (q != "" && !(c.Title + " " + c.Meta + " " + c.Serial).ToLowerInvariant().Contains(q)) continue;
                Color col = VerdictColor(c.Verdict);
                rows.Add(new Row
                {
                    Title = c.Title, Sub = c.Meta, Icon = 3, VectorIcon = Ico.Chip, StripeColor = col,
                    M1 = "Disco", M1Color = Theme.Text, M1Sub = c.Serial.Length > 0 ? "série " + c.Serial : "",
                    Pill = c.VerdictText, PillColor = col, Tag = c,
                    DetailFn = delegate
                    {
                        Detail d = new Detail { Title = c.Title, Pill = c.VerdictText, PillColor = col, AdviceHead = "DIAGNÓSTICO", Advice = c.Reasons };
                        StringBuilder sb = new StringBuilder();
                        foreach (KeyValuePair<string, string> m in c.Metrics) sb.AppendLine(m.Key + ": " + m.Value);
                        d.Add("LEITURAS", sb.ToString().TrimEnd());
                        d.Add("DISCO", c.Meta);
                        return d;
                    }
                });
            }
            foreach (DriveCard d0 in drives)
            {
                DriveCard d = d0;
                if (q != "" && !(d.Title + " " + d.Meta + " " + d.Kind).ToLowerInvariant().Contains(q)) continue;
                double f = d.UsedFraction;
                Color col = f >= 0.9 ? Theme.Red : (f >= 0.75 ? Theme.Amber : Theme.Green);
                rows.Add(new Row
                {
                    Title = d.Title, Sub = d.Meta, Icon = 3, VectorIcon = Ico.Folder, StripeColor = col,
                    M1 = d.Kind, M1Color = Theme.Text, M2 = (f * 100).ToString("0") + "%", M2Sub = Fmt.Size(d.Free) + " livres",
                    M2Color = f >= 0.9 ? Theme.Red : Theme.Text,
                    SizeText = Fmt.Size(d.Total), Bar = f, Pct = f * 100.0, BarColor = col,
                    Pill = f >= 0.9 ? "Quase cheio" : (f >= 0.75 ? "Enchendo" : "Com espaço"), PillColor = col, Tag = d,
                    DetailFn = delegate
                    {
                        Detail x = new Detail { Title = d.Title, Pill = d.Kind, PillColor = Theme.Blue, AdviceHead = "ESPAÇO" };
                        x.Advice = Fmt.Size(d.Total - d.Free) + " usados · " + Fmt.Size(d.Free) + " livres de " + Fmt.Size(d.Total) + " (" + (f * 100).ToString("0") + "% usado).";
                        if (f >= 0.9) x.Advice += "\n\nO disco está quase cheio: abaixo de 10% livre o Windows e os jogos ficam mais lentos. Use a aba Armazenamento para ver o que ocupa espaço.";
                        x.Add("DETALHES", d.Meta);
                        return x;
                    }
                });
            }
            List.EmptyText = "Nenhum disco encontrado.";
            List.SetItems(rows, false);
            UpdateBtns();
        }

        void Export()
        {
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = "Texto (*.txt)|*.txt";
                sfd.FileName = "saude-discos-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".txt";
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                try { File.WriteAllText(sfd.FileName, BuildReport(cards, drives), new UTF8Encoding(true)); Toast("Relatório de discos salvo"); }
                catch (Exception ex) { Info(this, "Não foi possível salvar: " + ex.Message); }
            }
        }

        public static string BuildReport(List<DiskCard> cards, List<DriveCard> drives)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("WinFolderCleaner - saúde dos discos - " + DateTime.Now.ToString("dd/MM/yyyy HH:mm"));
            sb.AppendLine(new string('=', 60));
            foreach (DiskCard c in cards)
            {
                sb.AppendLine(); sb.AppendLine(c.Title + "  [" + c.VerdictText.ToUpperInvariant() + "]");
                sb.AppendLine("  " + c.Meta);
                sb.AppendLine("  " + c.Reasons);
                foreach (KeyValuePair<string, string> m in c.Metrics) sb.AppendLine("  - " + m.Key + ": " + m.Value);
            }
            sb.AppendLine(); sb.AppendLine("Unidades");
            foreach (DriveCard d in drives) sb.AppendLine("  " + d.Title + " (" + d.Kind + "): " + Fmt.Size(d.Free) + " livres de " + Fmt.Size(d.Total));
            return sb.ToString();
        }
    }
}

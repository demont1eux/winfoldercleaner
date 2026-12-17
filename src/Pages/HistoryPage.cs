using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Central de Histórico e Reversão: registra operações, mostra antes/depois,
    // permite desfazer alterações reversíveis e exportar para CSV.
    public class HistoryPage : ListPage
    {
        string filterCat = "";
        readonly FlatBtn btnUndo, btnExport, btnRefresh;
        List<HistoryEntry> entries = new List<HistoryEntry>();

        public HistoryPage() : base("Histórico e Reversão", "Registro de alterações, comparação antes/depois e reversão segura")
        {
            List.ColTitle = "OPERAÇÃO"; List.ColM1 = ""; List.ColM2 = ""; List.ColSize = "DATA"; List.ColPill = "RESULTADO";

            btnRefresh = new FlatBtn("", 0, Ico.Refresh); btnRefresh.Tip = "Atualizar";
            btnRefresh.Click += delegate { Load(); };
            AddHead(btnRefresh);

            btnUndo = new FlatBtn("Desfazer alteração", 4, Ico.Back);
            btnUndo.Click += delegate { DoUndo(); };
            AddBtn(btnUndo, true);

            btnExport = new FlatBtn("Exportar histórico (.csv)", 0, Ico.Export);
            btnExport.Click += delegate { ExportCsv(); };
            AddBtn(btnExport, true);
        }

        public void Load()
        {
            entries = HistoryLog.All();
            Rebuild();
        }

        protected override void OnSearch() { Rebuild(); }
        protected override void OnSelected() { ShowDetail(); UpdateBtns(); }

        HistoryEntry Sel() { return List.Selected != null ? List.Selected.Tag as HistoryEntry : null; }

        void UpdateBtns()
        {
            HistoryEntry e = Sel();
            bool can = e != null && e.Reversible && !e.Undone;
            btnUndo.Enabled = can;
            btnUndo.Text = (e != null && e.Undone) ? "Já desfeito" : (can ? (e.UndoType == "recycle_bin" ? "Abrir Lixeira" : "Desfazer alteração") : "Não reversível");
            DoLayout();
        }

        void Rebuild()
        {
            ClearChips();
            string[] cats = { "", "Limpeza", "Otimização", "Restauração", "Manutenção", "Benchmark", "Atualização", "Reversão" };
            foreach (string c in cats)
            {
                string cat = c;
                Chip(cat == "" ? "Tudo" : cat, filterCat == cat, delegate { filterCat = cat; Rebuild(); });
            }

            string q = Search.Text.Trim().ToLowerInvariant();
            List<Row> rows = new List<Row>();
            foreach (HistoryEntry e in entries)
            {
                HistoryEntry item = e;
                if (filterCat != "" && !string.Equals(item.Category, filterCat, StringComparison.OrdinalIgnoreCase)) continue;
                if (q != "" && !(item.Operation + " " + item.Target + " " + item.Category).ToLowerInvariant().Contains(q)) continue;

                Color col = item.Undone ? Theme.Muted : (item.Result == "Sucesso" ? Theme.Green : (item.Result == "Erro" ? Theme.Red : Theme.Amber));
                string pill = item.Undone ? "Desfeito" : item.Result;

                rows.Add(new Row
                {
                    Title = "[" + item.Category + "] " + item.Operation,
                    Sub = item.Target + (item.Reversible && !item.Undone ? " · Reversível" : ""),
                    SizeText = item.Timestamp,
                    Pill = pill,
                    PillColor = col,
                    Tag = item,
                    Icon = 3,
                    DetailFn = delegate
                    {
                        StringBuilder sb = new StringBuilder();
                        sb.AppendLine("Data: " + item.Timestamp);
                        sb.AppendLine("Categoria: " + item.Category);
                        sb.AppendLine("Alvo: " + item.Target);
                        sb.AppendLine("Resultado: " + item.Result + (item.Undone ? " (Já desfeito)" : ""));
                        sb.AppendLine();
                        sb.AppendLine("Antes: " + (string.IsNullOrEmpty(item.Before) ? "—" : item.Before));
                        sb.AppendLine("Depois: " + (string.IsNullOrEmpty(item.After) ? "—" : item.After));
                        sb.AppendLine();
                        sb.AppendLine("Reversibilidade: " + (item.Reversible ? (item.Undone ? "Já revertido." : "Sim — clique em 'Desfazer alteração'.") : "Não reversível automaticamente."));
                        return new Detail { Title = item.Operation, Pill = item.Category, PillColor = col, AdviceHead = "DETALHES", Advice = sb.ToString() };
                    }
                });
            }

            if (rows.Count == 0) List.EmptyText = "Nenhuma operação registrada ainda.";
            List.SetItems(rows, true);
            UpdateBtns();
            ShowDetail();
        }

        void DoUndo()
        {
            HistoryEntry e = Sel();
            if (e == null || !e.Reversible || e.Undone) return;
            if (e.UndoType != "recycle_bin" && MessageBox.Show(this, "Deseja desfazer:\n\n" + e.Operation + "\n\nValor anterior: " + e.Before, "Confirmar reversão", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            string err = HistoryLog.Undo(e);
            if (err == "::OPENED_BIN::")
            {
                Info(this, "A Lixeira do Windows foi aberta para você restaurar os arquivos desejados.");
                return;
            }
            if (err != null) { Info(this, "Não foi possível desfazer: " + err); return; }
            Load();
            Info(this, "Alteração revertida com sucesso.");
        }

        void ExportCsv()
        {
            try
            {
                using (SaveFileDialog d = new SaveFileDialog())
                {
                    d.Filter = "CSV (*.csv)|*.csv";
                    d.FileName = "WinFolderCleaner-Historico-" + DateTime.Now.ToString("yyyy-MM-dd") + ".csv";
                    d.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    HistoryLog.ExportCsv(d.FileName);
                    Info(this, "Histórico exportado para:\n" + d.FileName);
                }
            }
            catch (Exception ex) { Info(this, "Erro ao exportar: " + ex.Message); }
        }
    }
}

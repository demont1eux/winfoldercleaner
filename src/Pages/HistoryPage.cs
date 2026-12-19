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
        string filterCat = "", filterRes = "";
        bool logsMode;
        readonly FlatBtn btnUndo, btnExport, btnExportJson, btnClear, btnLogDir, btnRefresh;
        List<HistoryEntry> entries = new List<HistoryEntry>();

        public HistoryPage() : base("Histórico e Logs", "Registro de alterações, comparação antes/depois, reversão segura e logs do programa")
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

            btnExportJson = new FlatBtn("Exportar (.json)", 0, Ico.Export);
            btnExportJson.Click += delegate { ExportJson(); };
            AddBtn(btnExportJson, true);

            btnLogDir = new FlatBtn("Abrir pasta de logs", 0, Ico.External);
            btnLogDir.Click += delegate { try { OpenInExplorer(AppPaths.Dir()); } catch { } };
            AddBtn(btnLogDir, true);

            btnClear = new FlatBtn("Limpar histórico", 2, Ico.Trash);
            btnClear.Click += delegate { DoClear(); };
            AddBtn(btnClear, true);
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
            btnUndo.Visible = !logsMode; btnExport.Visible = !logsMode; btnExportJson.Visible = !logsMode; btnClear.Visible = !logsMode;
            btnUndo.Enabled = can;
            btnUndo.Text = (e != null && e.Undone) ? "Já desfeito" : (can ? (e.UndoType == "recycle_bin" ? "Abrir Lixeira" : "Desfazer alteração") : "Não reversível");
            DoLayout();
        }

        void Rebuild()
        {
            ClearChips();
            Chip(logsMode ? "Voltar ao histórico" : "Ver logs do programa", logsMode, delegate { logsMode = !logsMode; filterRes = ""; Rebuild(); });
            if (logsMode) { RebuildLogs(); return; }
            Sub.Text = HistoryLog.Summary(entries);
            ChipLabel("Tipo");
            string[] cats = { "", "Limpeza", "Otimização", "Restauração", "Manutenção", "Benchmark", "Atualização", "Reversão" };
            foreach (string c in cats)
            {
                string cat = c;
                Chip(cat == "" ? "Tudo" : cat, filterCat == cat, delegate { filterCat = cat; Rebuild(); });
            }
            ChipLabel("Resultado");
            string[] ress = { "", "Sucesso", "Erro", "Reversível", "Desfeito" };
            foreach (string r0 in ress)
            {
                string res = r0;
                Chip(res == "" ? "Todos" : res, filterRes == res, delegate { filterRes = res; Rebuild(); });
            }

            string q = Search.Text.Trim().ToLowerInvariant();
            List<Row> rows = new List<Row>();
            foreach (HistoryEntry e in entries)
            {
                HistoryEntry item = e;
                if (filterCat != "" && !string.Equals(item.Category, filterCat, StringComparison.OrdinalIgnoreCase)) continue;
                if (filterRes == "Reversível" && !(item.Reversible && !item.Undone)) continue;
                if (filterRes == "Desfeito" && !item.Undone) continue;
                if ((filterRes == "Sucesso" || filterRes == "Erro") && (item.Result != filterRes || item.Undone)) continue;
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

        // ---- visualizador de logs: atividade (app.log) e erros (erro.log), mais recentes primeiro
        void RebuildLogs()
        {
            List<LogEntry> logs = LogReader.LoadAll(600);
            int errs = logs.Count(l => l.Level == "ERROR");
            Sub.Text = logs.Count + " registros  ·  " + errs + (errs == 1 ? " erro" : " erros") + "  ·  salvos em " + AppPaths.Dir();
            ChipLabel("Nível");
            string[] lv = { "", "ERROR", "INFO" };
            foreach (string l0 in lv)
            {
                string lvl = l0;
                Chip(lvl == "" ? "Todos" : (lvl == "ERROR" ? "Erros" : "Atividade"), filterRes == lvl, delegate { filterRes = lvl; Rebuild(); });
            }
            string q = Search.Text.Trim().ToLowerInvariant();
            List<Row> rows = new List<Row>();
            foreach (LogEntry l in logs)
            {
                LogEntry e = l;
                if ((filterRes == "ERROR" || filterRes == "INFO") && e.Level != filterRes) continue;
                if (q != "" && !(e.Module + " " + e.Operation + " " + e.Message + " " + e.Detail).ToLowerInvariant().Contains(q)) continue;
                bool bad = e.Level == "ERROR";
                rows.Add(new Row
                {
                    Title = "[" + e.Module + "] " + e.Operation,
                    Sub = e.Message != "" ? e.Message : (e.Detail.Length > 0 ? e.Detail.Split('\n')[0] : ""),
                    SizeText = e.Stamp, Pill = bad ? "Erro" : "Info", PillColor = bad ? Theme.Red : Theme.Accent, Tag = null, Icon = 3,
                    DetailFn = delegate
                    {
                        StringBuilder sb = new StringBuilder();
                        sb.AppendLine("Data: " + e.Stamp); sb.AppendLine("Nível: " + (bad ? "Erro" : "Informação")); sb.AppendLine("Módulo: " + e.Module);
                        sb.AppendLine("Operação: " + e.Operation); if (e.Message != "") sb.AppendLine("Mensagem: " + e.Message);
                        if (e.Detail != "") { sb.AppendLine(); sb.AppendLine("Detalhe técnico:"); sb.AppendLine(e.Detail); }
                        sb.AppendLine(); sb.AppendLine("Arquivo: " + (e.Source == "erros" ? Crash.LogPath() : Crash.AppLogPath()));
                        return new Detail { Title = e.Operation, Pill = bad ? "Erro" : "Informação", PillColor = bad ? Theme.Red : Theme.Accent, AdviceHead = "REGISTRO", Advice = sb.ToString() };
                    }
                });
            }
            List.EmptyText = "Nenhum registro de log ainda.";
            List.SetItems(rows, true);
            UpdateBtns();
            ShowDetail();
        }

        void DoClear()
        {
            if (entries.Count == 0) { Info(this, "O histórico já está vazio."); return; }
            if (MessageBox.Show(this, "Apagar todo o histórico (" + entries.Count + " registros)?\n\nIsso remove também a possibilidade de desfazer as alterações antigas. Os logs do programa não são afetados.", "Limpar histórico", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            HistoryLog.Clear(); Crash.Info("Histórico", "Limpar", entries.Count + " registros apagados pelo usuário");
            Load();
        }

        void ExportJson()
        {
            try
            {
                using (SaveFileDialog d = new SaveFileDialog())
                {
                    d.Filter = "JSON (*.json)|*.json";
                    d.FileName = "WinFolderCleaner-Historico-" + DateTime.Now.ToString("yyyy-MM-dd") + ".json";
                    d.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    HistoryLog.ExportJson(d.FileName);
                    Info(this, "Histórico exportado para:\n" + d.FileName);
                }
            }
            catch (Exception ex) { Info(this, "Erro ao exportar: " + ex.Message); }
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

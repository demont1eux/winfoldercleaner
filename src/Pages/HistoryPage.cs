using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Central de Histórico e Reversão: registra operações, mostra antes/depois,
    // permite desfazer alterações reversíveis e exportar para CSV/JSON.
    public class HistoryPage : ListPage
    {
        string filterCat = "", filterRes = "", chipSig = "";
        bool logsMode;
        readonly TabStrip modeTabs = new TabStrip();
        readonly FlatBtn btnUndo, btnExport, btnExportJson, btnClear, btnLogDir, btnRefresh;
        List<HistoryEntry> entries = new List<HistoryEntry>();

        public HistoryPage() : base("Histórico e Logs", "Registro de alterações, comparação antes/depois, reversão segura e logs do programa")
        {
            List.ColTitle = "OPERAÇÃO"; List.ColM1 = "CATEGORIA"; List.ColM2 = ""; List.ColSize = "DATA"; List.ColPill = "RESULTADO";

            modeTabs.Items = new string[] { "Histórico de ações", "Logs do programa" };
            modeTabs.Changed += delegate(int i) { logsMode = (i == 1); filterRes = ""; Rebuild(); };
            Extra = modeTabs;
            ExtraH = Theme.Sx(34);
            ExtraAboveChips = true;

            btnRefresh = new FlatBtn("", 0, Ico.Refresh); btnRefresh.Tip = "Atualizar";
            btnRefresh.Click += delegate { Load(); };
            AddHead(btnRefresh);

            btnUndo = new FlatBtn("Desfazer alteração", 4, Ico.Back);
            btnUndo.Click += delegate { DoUndo(); };
            AddBtn(btnUndo, true);

            btnExport = new FlatBtn("Exportar (.csv)", 0, Ico.Export);
            btnExport.Click += delegate { ExportCsv(); };
            AddBtn(btnExport, false);

            btnExportJson = new FlatBtn("Exportar (.json)", 0, Ico.Export);
            btnExportJson.Click += delegate { ExportJson(); };
            AddBtn(btnExportJson, false);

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
            btnUndo.Text = (e != null && e.Undone) ? "Já desfeito" : (can ? (e.UndoType == "recycle_bin" ? "Abrir Lixeira" : (e.UndoType == "reg_backup" ? "Restaurar .reg" : "Desfazer alteração")) : "Não reversível");
            DoLayout();
        }

        static int CatIcon(string cat)
        {
            switch (cat)
            {
                case "Limpeza": return Ico.Sparkle;
                case "Desinstalador": return Ico.Trash;
                case "Otimização": return Ico.Sliders;
                case "Benchmark": return Ico.Activity;
                case "Restauração":
                case "Manutenção": return Ico.Shield;
                case "Reversão": return Ico.Back;
                default: return Ico.History;
            }
        }

        void Rebuild()
        {
            if (modeTabs.Active != (logsMode ? 1 : 0)) { modeTabs.Active = logsMode ? 1 : 0; modeTabs.Invalidate(); }
            if (logsMode) { RebuildLogs(); return; }

            Sub.Text = HistoryLog.Summary(entries);
            string sig = "H|" + filterCat + "|" + filterRes + "|" + entries.Count;
            if (sig != chipSig)
            {
                chipSig = sig;
                ClearChips();
                ChipLabel("Tipo:");
                string[] cats = { "", "Desinstalador", "Limpeza", "Otimização", "Restauração", "Manutenção", "Benchmark", "Atualização", "Reversão" };
                foreach (string c in cats)
                {
                    string cat = c;
                    Chip(cat == "" ? "Tudo" : cat, filterCat == cat, delegate { filterCat = cat; Rebuild(); });
                }
                ChipLabel("Resultado:");
                string[] ress = { "", "Sucesso", "Erro", "Reversível", "Desfeito" };
                foreach (string r0 in ress)
                {
                    string res = r0;
                    Chip(res == "" ? "Todos" : res, filterRes == res, delegate { filterRes = res; Rebuild(); });
                }
            }

            List.ColTitle = "OPERAÇÃO"; List.ColM1 = "CATEGORIA"; List.ColSize = "DATA"; List.ColPill = "RESULTADO";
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
                    Title = item.Operation,
                    Sub = item.Target + (item.Reversible && !item.Undone ? " · Reversível" : ""),
                    M1 = item.Category,
                    M1Color = Theme.Muted,
                    SizeText = item.Timestamp,
                    Pill = pill,
                    PillColor = col,
                    StripeColor = col,
                    VectorIcon = CatIcon(item.Category),
                    Tag = item,
                    Icon = 3,
                    DetailFn = delegate
                    {
                        Detail d = new Detail
                        {
                            Title = item.Operation,
                            Pill = item.Category + " · " + pill,
                            PillColor = col,
                            AdviceHead = "REVERSIBILIDADE",
                            Advice = item.Reversible ? (item.Undone ? "Esta alteração já foi revertida anteriormente." : "Alteração reversível — clique em 'Desfazer alteração' abaixo para restaurar.") : "Ação informativa ou permanente (não requer reversão automática)."
                        };
                        d.Add("DATA E ALVO", item.Timestamp + "\n" + item.Target);
                        d.Add("ANTES", string.IsNullOrEmpty(item.Before) ? "—" : item.Before);
                        d.Add("DEPOIS", string.IsNullOrEmpty(item.After) ? "—" : item.After);
                        return d;
                    }
                });
            }

            if (rows.Count == 0) List.EmptyText = "Nenhuma operação registrada ainda\nLimpezas, otimizações e benchmarks aparecerão aqui automaticamente.";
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
            string sig = "L|" + filterRes + "|" + logs.Count;
            if (sig != chipSig)
            {
                chipSig = sig;
                ClearChips();
                ChipLabel("Nível:");
                string[] lv = { "", "ERROR", "INFO" };
                foreach (string l0 in lv)
                {
                    string lvl = l0;
                    Chip(lvl == "" ? "Todos" : (lvl == "ERROR" ? "Erros" : "Atividade"), filterRes == lvl, delegate { filterRes = lvl; Rebuild(); });
                }
            }
            List.ColTitle = "REGISTRO"; List.ColM1 = "MÓDULO"; List.ColSize = "DATA"; List.ColPill = "NÍVEL";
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
                    Title = e.Operation,
                    Sub = e.Message != "" ? e.Message : (e.Detail.Length > 0 ? e.Detail.Split('\n')[0] : ""),
                    M1 = e.Module,
                    M1Color = Theme.Muted,
                    SizeText = e.Stamp,
                    Pill = bad ? "Erro" : "Info",
                    PillColor = bad ? Theme.Red : Theme.Accent,
                    StripeColor = bad ? Theme.Red : Theme.Accent,
                    VectorIcon = bad ? Ico.Close : Ico.Shield,
                    Tag = null,
                    Icon = 3,
                    DetailFn = delegate
                    {
                        Detail d = new Detail
                        {
                            Title = e.Operation,
                            Pill = bad ? "Erro" : "Informação",
                            PillColor = bad ? Theme.Red : Theme.Accent,
                            AdviceHead = "MENSAGEM",
                            Advice = e.Message != "" ? e.Message : "Registro de atividade do aplicativo."
                        };
                        d.Add("ORIGEM", e.Stamp + " · Módulo: " + e.Module);
                        if (e.Detail != "") d.Add("DETALHE TÉCNICO", e.Detail);
                        d.Path = e.Source == "erros" ? Crash.LogPath() : Crash.AppLogPath();
                        return d;
                    }
                });
            }
            List.EmptyText = "Nenhum registro de log ainda.";
            List.SetItems(rows, true);
            UpdateBtns();
            ShowDetail();
        }

        public override void RefreshTheme() { Rebuild(); base.RefreshTheme(); }

        void DoClear()
        {
            if (entries.Count == 0) { Info(this, "O histórico já está vazio."); return; }
            if (!Confirm(this, "Apagar todo o histórico (" + entries.Count + " registros)?\n\nIsso remove também a possibilidade de desfazer as alterações antigas. Os logs do programa não são afetados.", "Limpar histórico", true, "Apagar tudo", "Cancelar")) return;
            HistoryLog.Clear(); Crash.Info("Histórico", "Limpar", entries.Count + " registros apagados pelo usuário");
            Load();
            Toast("Histórico limpo", ToastKind.Info);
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
                    Toast("Histórico JSON exportado");
                }
            }
            catch (Exception ex) { Info(this, "Erro ao exportar: " + ex.Message); }
        }

        void DoUndo()
        {
            HistoryEntry e = Sel();
            if (e == null || !e.Reversible || e.Undone) return;
            if (e.UndoType != "recycle_bin" && e.UndoType != "reg_backup" && !Confirm(this, "Deseja desfazer:\n\n" + e.Operation + "\n\nValor anterior: " + e.Before, "Confirmar reversão", false, "Desfazer", "Cancelar"))
                return;

            string err = HistoryLog.Undo(e);
            if (err == "::OPENED_BIN::")
            {
                Toast("Lixeira aberta para restaurar arquivos", ToastKind.Info);
                return;
            }
            if (err == "::OPENED_REG::")
            {
                Toast("Backup .reg aberto para restauração", ToastKind.Info);
                return;
            }
            if (err != null) { Info(this, "Não foi possível desfazer: " + err); return; }
            Load();
            Toast("Alteração revertida com sucesso");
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
                    Toast("Histórico CSV exportado");
                }
            }
            catch (Exception ex) { Info(this, "Erro ao exportar: " + ex.Message); }
        }
    }
}

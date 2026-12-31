using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Diálogo de revisão de sobras (Fase 2).
    // Só itens de Alta confiança vêm marcados; exibe motivo, confiança, botão "Abrir pasta" e "Copiar caminho".
    public class LeftoverDialog : Form
    {
        readonly RowList list = new RowList();
        readonly Label lSum = new Label();
        readonly FlatBtn[] levelBtns = new FlatBtn[3];
        readonly FlatBtn ok, btnOpenFolder, btnCopy;
        readonly List<LeftoverItem> allItems;
        LeftoverLevel viewLevel = LeftoverLevel.Advanced;

        public List<LeftoverItem> SelectedItems
        {
            get { return allItems.Where(x => x.Checked).ToList(); }
        }

        public static string OpenablePathOf(LeftoverItem item)
        {
            if (item == null) return "";
            if (item.Kind == LeftoverKind.Folder)
                return !string.IsNullOrWhiteSpace(item.Target) && Directory.Exists(item.Target) ? item.Target : "";
            if (item.Kind == LeftoverKind.File || item.Kind == LeftoverKind.Shortcut)
            {
                if (!string.IsNullOrWhiteSpace(item.Target) && File.Exists(item.Target)) return item.Target;
                try
                {
                    string par = Path.GetDirectoryName(item.Target ?? "");
                    if (!string.IsNullOrEmpty(par) && Directory.Exists(par)) return par;
                }
                catch { }
                return "";
            }
            if (item.Kind == LeftoverKind.Service && !string.IsNullOrWhiteSpace(item.ServiceImagePath))
            {
                UninstallCommand cmd = UninstallRegistry.SplitCommand(item.ServiceImagePath, false);
                if (!string.IsNullOrEmpty(cmd.Exe) && File.Exists(cmd.Exe)) return cmd.Exe;
                try
                {
                    string par = Path.GetDirectoryName(cmd.Exe ?? "");
                    if (!string.IsNullOrEmpty(par) && Directory.Exists(par)) return par;
                }
                catch { }
                return "";
            }
            if (item.Kind == LeftoverKind.StartupEntry && item.StartupRef != null && !string.IsNullOrWhiteSpace(item.StartupRef.Exe))
            {
                if (File.Exists(item.StartupRef.Exe)) return item.StartupRef.Exe;
                try
                {
                    string par = Path.GetDirectoryName(item.StartupRef.Exe);
                    if (!string.IsNullOrEmpty(par) && Directory.Exists(par)) return par;
                }
                catch { }
            }
            return "";
        }

        public LeftoverDialog(string appName, List<LeftoverItem> items)
        {
            allItems = items ?? new List<LeftoverItem>();
            Text = "Revisar sobras — " + appName;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Theme.Panel;
            ForeColor = Theme.Text;
            Font = Theme.F(9.5f, FontStyle.Regular);
            ClientSize = new Size(Theme.Px(820), Theme.Px(560));
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs ke) { if (ke.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };

            lSum.Font = Theme.FSU(10.5f);
            lSum.BackColor = Theme.Panel;
            lSum.ForeColor = Theme.Text;
            lSum.TextAlign = ContentAlignment.MiddleLeft;
            lSum.SetBounds(Theme.Px(20), Theme.Px(14), Theme.Px(420), Theme.Px(30));
            Controls.Add(lSum);

            FlatBtn btnNone = new FlatBtn("Desmarcar", 0, Ico.Close);
            btnNone.Width = Math.Max(Theme.Px(116), btnNone.Measure());
            btnNone.Height = Theme.Px(32);
            btnNone.Location = new Point(ClientSize.Width - Theme.Px(20) - btnNone.Width, Theme.Px(13));
            btnNone.Click += delegate
            {
                foreach (LeftoverItem it in allItems) it.Checked = false;
                Rebuild();
            };
            Controls.Add(btnNone);

            FlatBtn btnHigh = new FlatBtn("Só Alta confiança", 0, Ico.CheckAll);
            btnHigh.Width = Math.Max(Theme.Px(164), btnHigh.Measure());
            btnHigh.Height = Theme.Px(32);
            btnHigh.Location = new Point(btnNone.Left - Theme.Px(8) - btnHigh.Width, Theme.Px(13));
            btnHigh.Click += delegate
            {
                foreach (LeftoverItem it in allItems) it.Checked = (it.Confidence == ConfidenceLevel.High);
                Rebuild();
            };
            Controls.Add(btnHigh);

            string[] lvlNames = { "Seguro", "Moderado", "Avançado" };
            int lx = Theme.Px(20);
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                FlatBtn b = new FlatBtn(lvlNames[i], 3);
                b.Font = Theme.F(8.8f, FontStyle.Regular);
                b.Height = Theme.Px(28);
                b.Width = Math.Max(Theme.Px(94), b.Measure());
                b.Location = new Point(lx, Theme.Px(52));
                b.Active = (i == 2);
                b.Click += delegate
                {
                    viewLevel = (LeftoverLevel)idx;
                    for (int k = 0; k < 3; k++) { levelBtns[k].Active = (k == idx); levelBtns[k].Invalidate(); }
                    Rebuild();
                };
                levelBtns[i] = b;
                Controls.Add(b);
                lx += b.Width + Theme.Px(6);
            }

            list.ColTitle = "SOBRA E MOTIVO";
            list.ColM1 = "TIPO";
            list.ColM2 = "";
            list.ColSize = "TAMANHO";
            list.ColPill = "CONFIANÇA";
            list.ToggleOnRowClick = false;
            list.EmptyText = "Nenhuma sobra encontrada neste nível.";
            list.SetBounds(Theme.Px(20), Theme.Px(88), ClientSize.Width - Theme.Px(40), Theme.Px(360));
            Controls.Add(list);

            Label lFoot = new Label();
            lFoot.Text = "Clique na linha para selecionar (ou duplo clique para abrir a pasta). Clique na caixinha para marcar/desmarcar. Arquivos vão para a Lixeira; Registro, serviços e tarefas agendadas ganham backup automático (.reg / XML).";
            lFoot.ForeColor = Theme.Muted;
            lFoot.BackColor = Theme.Panel;
            lFoot.Font = Theme.F(8.5f, FontStyle.Regular);
            lFoot.SetBounds(Theme.Px(20), Theme.Px(456), ClientSize.Width - Theme.Px(40), Theme.Px(36));
            Controls.Add(lFoot);

            int by = ClientSize.Height - Theme.Px(52);
            btnOpenFolder = new FlatBtn("Abrir pasta", 0, Ico.External);
            btnOpenFolder.SetBounds(Theme.Px(20), by, Theme.Px(136), Theme.Px(36));
            btnOpenFolder.Tip = "Abrir a pasta ou arquivo desta sobra no Explorer";
            btnOpenFolder.Click += delegate { OpenSelected(); };
            Controls.Add(btnOpenFolder);

            btnCopy = new FlatBtn("Copiar caminho", 0, Ico.Export);
            btnCopy.SetBounds(btnOpenFolder.Right + Theme.Px(8), by, Theme.Px(150), Theme.Px(36));
            btnCopy.Tip = "Copiar caminho ou chave do Registro";
            btnCopy.Click += delegate
            {
                LeftoverItem sel = Sel();
                if (sel == null || string.IsNullOrEmpty(sel.Target)) return;
                try { Clipboard.SetText(sel.Target); btnCopy.Text = "Copiado"; } catch { }
            };
            Controls.Add(btnCopy);

            FlatBtn cancel = new FlatBtn("Manter tudo", 0);
            cancel.Width = Math.Max(Theme.Px(104), cancel.Measure());
            cancel.Height = Theme.Px(36);
            cancel.Location = new Point(ClientSize.Width - Theme.Px(20) - cancel.Width, by);
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(cancel);

            ok = new FlatBtn("Remover selecionadas", 2, Ico.Trash);
            ok.Width = Math.Max(Theme.Px(204), ok.Measure());
            ok.Height = Theme.Px(36);
            ok.Location = new Point(cancel.Left - Theme.Px(8) - ok.Width, by);
            ok.Click += delegate { DialogResult = DialogResult.OK; Close(); };
            Controls.Add(ok);

            list.CheckedChanged += delegate(object s, EventArgs ev)
            {
                Row r = (Row)s;
                LeftoverItem it = r.Tag as LeftoverItem;
                if (it != null) { it.Checked = r.Checked; SyncSummary(); }
            };
            list.SelectionChanged += delegate { btnCopy.Text = "Copiar caminho"; SyncActionBtns(); };
            list.OpenRequested += delegate { OpenSelected(); };

            Rebuild();
            HandleCreated += delegate { Theme.DarkTitle(this); };
        }

        LeftoverItem Sel() { return list.Selected != null ? list.Selected.Tag as LeftoverItem : null; }

        void OpenSelected()
        {
            string p = OpenablePathOf(Sel());
            if (p != "") ListPage.OpenInExplorer(p);
        }

        void SyncActionBtns()
        {
            LeftoverItem sel = Sel();
            btnOpenFolder.Enabled = sel != null && OpenablePathOf(sel) != "";
            btnCopy.Enabled = sel != null && !string.IsNullOrEmpty(sel.Target);
        }

        void Rebuild()
        {
            List<Row> rows = new List<Row>();
            foreach (LeftoverItem it0 in allItems.Where(x => x.Level <= viewLevel))
            {
                LeftoverItem it = it0;
                Color cc = it.Confidence == ConfidenceLevel.High ? Theme.Green : (it.Confidence == ConfidenceLevel.Medium ? Theme.Amber : Theme.Muted);
                string openPath = OpenablePathOf(it);
                rows.Add(new Row
                {
                    Title = it.Title,
                    Sub = it.Reason + "  ·  " + it.Target,
                    M1 = it.KindLabel,
                    M1Color = Theme.Muted,
                    SizeText = it.SizeBytes > 0 ? Fmt.Size(it.SizeBytes) : "—",
                    Pill = it.ConfidenceLabel,
                    PillColor = cc,
                    StripeColor = cc,
                    Checkable = true,
                    Checked = it.Checked,
                    Icon = it.Kind == LeftoverKind.Folder ? 0 : (it.Kind == LeftoverKind.File || it.Kind == LeftoverKind.Shortcut ? 1 : 3),
                    IconPath = it.Kind == LeftoverKind.Folder ? "" : openPath,
                    VectorIcon = IconFor(it.Kind),
                    Tag = it
                });
            }
            list.SetItems(rows, true);
            SyncSummary();
            SyncActionBtns();
        }

        static int IconFor(LeftoverKind k)
        {
            switch (k)
            {
                case LeftoverKind.RegistryKey: return Ico.Sliders;
                case LeftoverKind.Service: return Ico.Activity;
                case LeftoverKind.ScheduledTask: return Ico.History;
                case LeftoverKind.StartupEntry: return Ico.Power;
                case LeftoverKind.Shortcut: return Ico.External;
                default: return 0;
            }
        }

        void SyncSummary()
        {
            int cnt = allItems.Count(x => x.Checked);
            long sz = allItems.Where(x => x.Checked).Sum(x => x.SizeBytes);
            lSum.Text = cnt + " de " + allItems.Count + " sobras marcadas" + (sz > 0 ? "  ·  " + Fmt.Size(sz) : "");
            ok.Enabled = cnt > 0;
        }
    }
}

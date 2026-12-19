using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // v3.5: resultado de "Quem está usando isto?". Só mostra quem segura o arquivo; encerrar é sempre escolha sua
    // e fica bloqueado para serviços do Windows, Explorer e processos críticos.
    public class LockDialog : Form
    {
        readonly RowList list = new RowList();
        readonly FlatBtn btnKill;
        readonly List<Locker> lockers;

        public LockDialog(string path, List<Locker> found, int filesChecked, bool truncated)
        {
            lockers = found;
            Text = "Quem está usando isto?"; StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false; BackColor = Theme.Panel; ForeColor = Theme.Text; Font = Theme.F(9.5f, FontStyle.Regular);
            ClientSize = new Size(Theme.Px(620), Theme.Px(470));
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs ke) { if (ke.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };

            Label l0 = new Label(); l0.Text = found.Count == 0 ? "Nenhum programa está segurando este item" : found.Count + (found.Count == 1 ? " programa está usando este item" : " programas estão usando este item");
            l0.Font = Theme.F(10.5f, FontStyle.Bold); l0.BackColor = Theme.Panel; l0.ForeColor = Theme.Text; l0.SetBounds(Theme.Px(20), Theme.Px(14), Theme.Px(580), Theme.Px(26)); Controls.Add(l0);
            Label l1 = new Label(); l1.Text = path; l1.Font = Theme.F(8.8f, FontStyle.Regular); l1.BackColor = Theme.Panel; l1.ForeColor = Theme.Muted; l1.AutoEllipsis = true;
            l1.SetBounds(Theme.Px(20), Theme.Px(42), Theme.Px(580), Theme.Px(20)); Controls.Add(l1);

            list.ColTitle = "PROGRAMA"; list.ColM1 = "PID"; list.ColM2 = ""; list.ColSize = ""; list.ColPill = "TIPO";
            list.EmptyText = "Livre. Se a exclusão ainda falhar, o bloqueio pode ser de uma permissão (tente como administrador) ou de um processo protegido que o Windows não deixa consultar.";
            list.SetBounds(Theme.Px(20), Theme.Px(70), Theme.Px(580), Theme.Px(300));
            Controls.Add(list);
            List<Row> rows = new List<Row>();
            foreach (Locker k0 in found)
            {
                Locker k = k0;
                Row r = new Row(); r.Title = k.Name != "" ? k.Name : "PID " + k.Pid; r.Sub = k.Service != "" ? "serviço: " + k.Service : k.Kind; r.Icon = 3; r.Tag = k;
                r.M1 = k.Pid.ToString(); r.M1Color = Theme.Muted;
                r.Pill = k.Critical ? "Do sistema" : "Pode fechar"; r.PillColor = k.Critical ? Theme.Muted : Theme.Amber; r.StripeColor = r.PillColor;
                rows.Add(r);
            }
            list.SetItems(rows, false);

            string note = "Verificado" + (filesChecked > 1 ? ": " + filesChecked + " arquivos" : "") + (truncated ? " (só os primeiros; a pasta tem mais)" : "") + ". Feche o programa pela janela dele antes de usar \"Encerrar\".";
            Label l2 = new Label(); l2.Text = note; l2.Font = Theme.F(8.8f, FontStyle.Regular); l2.BackColor = Theme.Panel; l2.ForeColor = Theme.Muted;
            l2.SetBounds(Theme.Px(20), Theme.Px(378), Theme.Px(580), Theme.Px(36)); Controls.Add(l2);

            btnKill = new FlatBtn("Encerrar programa", 2, Ico.Close); btnKill.SetBounds(Theme.Px(20), Theme.Px(420), Theme.Px(200), Theme.Px(36));
            btnKill.Click += delegate { KillSelected(); }; Controls.Add(btnKill);
            FlatBtn close = new FlatBtn("Fechar", 0); close.SetBounds(Theme.Px(504), Theme.Px(420), Theme.Px(96), Theme.Px(36));
            close.Click += delegate { DialogResult = DialogResult.OK; Close(); }; Controls.Add(close);
            list.SelectionChanged += delegate { Sync(); };
            Sync();
            HandleCreated += delegate { Theme.DarkTitle(this); };
        }

        Locker Sel() { return list.Selected != null ? list.Selected.Tag as Locker : null; }
        void Sync() { Locker k = Sel(); btnKill.Enabled = k != null && !k.Critical; }

        void KillSelected()
        {
            Locker k = Sel(); if (k == null || k.Critical) return;
            if (MessageBox.Show(this, "Encerrar \"" + k.Name + "\" (PID " + k.Pid + ")?\n\nO que não foi salvo nele será perdido.", "Encerrar programa", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try { using (Process p = Process.GetProcessById(k.Pid)) p.Kill(); lockers.Remove(k); list.SetItems(list.Items.Where(x => x.Tag != k).ToList(), true); Sync(); }
            catch (Exception ex) { MessageBox.Show(this, "Não consegui encerrar: " + ex.Message, "WinFolderCleaner"); }
        }
    }
}

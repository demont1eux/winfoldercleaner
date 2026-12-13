using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Gerencia a lista de protegidos
    public class ProtectedDialog : Form
    {
        readonly RowList list = new RowList();
        readonly Label lSum = new Label();
        readonly FlatBtn btnRemove;
        public bool Changed;

        public ProtectedDialog()
        {
            Text = "Pastas protegidas"; StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false; BackColor = Theme.Panel; ForeColor = Theme.Text; Font = Theme.F(9.5f, FontStyle.Regular);
            ClientSize = new Size(Theme.Px(680), Theme.Px(460));
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs ke) { if (ke.KeyCode == Keys.Escape) Close(); };

            lSum.Font = Theme.F(10.5f, FontStyle.Bold); lSum.BackColor = Theme.Panel; lSum.SetBounds(Theme.Px(20), Theme.Px(14), Theme.Px(400), Theme.Px(28)); Controls.Add(lSum);
            FlatBtn btnAdd = new FlatBtn("Adicionar pasta", 1, Ico.Plus); btnAdd.SetBounds(Theme.Px(480), Theme.Px(12), Theme.Px(180), Theme.Px(32)); Controls.Add(btnAdd);

            Label lHint = new Label(); lHint.Text = "O programa nunca apaga nem limpa estas pastas (nem o que está dentro delas). Marque e clique em Remover para liberar.";
            lHint.Font = Theme.F(8.8f, FontStyle.Regular); lHint.ForeColor = Theme.Muted; lHint.BackColor = Theme.Panel;
            lHint.SetBounds(Theme.Px(20), Theme.Px(46), Theme.Px(640), Theme.Px(20)); Controls.Add(lHint);

            list.ColTitle = "PASTA PROTEGIDA"; list.ColM1 = ""; list.ColM2 = ""; list.ColSize = "ESTADO"; list.ColPill = "";
            list.EmptyText = "Nenhuma pasta protegida ainda. Use \"Proteger\" na aba Pastas ou desmarque itens ao limpar.";
            list.ToggleOnRowClick = true;
            list.SetBounds(Theme.Px(20), Theme.Px(70), Theme.Px(640), Theme.Px(330));
            Controls.Add(list);

            btnRemove = new FlatBtn("Remover proteção dos marcados", 2, Ico.ShieldOff); btnRemove.SetBounds(Theme.Px(20), Theme.Px(412), Theme.Px(260), Theme.Px(36)); Controls.Add(btnRemove);
            FlatBtn close = new FlatBtn("Fechar", 0); close.SetBounds(Theme.Px(584), Theme.Px(412), Theme.Px(76), Theme.Px(36)); Controls.Add(close);

            list.CheckedChanged += delegate { UpdateBtns(); };
            btnAdd.Click += delegate
            {
                using (FolderBrowserDialog d = new FolderBrowserDialog())
                {
                    d.Description = "Escolha a pasta que nunca deve ser apagada"; d.ShowNewFolderButton = false;
                    if (d.ShowDialog(this) == DialogResult.OK && Protect.Add(d.SelectedPath)) { Changed = true; Fill(); }
                }
            };
            btnRemove.Click += delegate
            {
                foreach (Row r in list.Items.ToList()) if (r.Checked && r.Tag is string) { Protect.Remove((string)r.Tag); Changed = true; }
                Fill();
            };
            close.Click += delegate { Close(); };
            Fill();
            HandleCreated += delegate { Theme.DarkTitle(this); };
        }

        void Fill()
        {
            List<Row> rows = new List<Row>();
            foreach (string p in Protect.All())
            {
                bool exists = Directory.Exists(p) || File.Exists(p);
                string nm = Path.GetFileName(p); if (nm == "") nm = p;
                string par = ""; try { par = Path.GetDirectoryName(p) ?? ""; } catch { }
                rows.Add(new Row { Title = nm, Sub = par != "" ? par : p, SizeText = exists ? "protegida" : "não existe", IconPath = p, Icon = 0, Checkable = true, Tag = p, Shield = false });
            }
            list.SetItems(rows, false);
            UpdateBtns();
        }
        void UpdateBtns()
        {
            lSum.Text = Protect.Count + (Protect.Count == 1 ? " item protegido" : " itens protegidos");
            btnRemove.Enabled = list.Items.Any(r => r.Checked);
        }
    }
}

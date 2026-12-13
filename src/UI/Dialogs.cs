using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // ------------------------------------------------------------------ diálogos
    public class TeachDialog : Form
    {
        public TextBox AppBox, DescBox; public ComboBox KindBox;
        public TeachDialog(string folder, string app)
        {
            Text = "Ensinar o que é esta pasta"; StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; BackColor = Theme.Panel; ForeColor = Theme.Text; Font = Theme.F(9.5f, FontStyle.Regular);
            ClientSize = new Size(Theme.Px(460), Theme.Px(300));
            Label l0 = new Label(); l0.Text = "Pasta: " + folder; l0.SetBounds(Theme.Px(20), Theme.Px(16), Theme.Px(420), Theme.Px(22)); l0.ForeColor = Theme.Muted; Controls.Add(l0);
            Label l1 = new Label(); l1.Text = "De qual app é?"; l1.SetBounds(Theme.Px(20), Theme.Px(46), Theme.Px(420), Theme.Px(20)); Controls.Add(l1);
            AppBox = Box(app, Theme.Px(70)); Label l2 = new Label(); l2.Text = "Para que serve? (opcional)"; l2.SetBounds(Theme.Px(20), Theme.Px(108), Theme.Px(420), Theme.Px(20)); Controls.Add(l2);
            DescBox = Box("", Theme.Px(132));
            Label l3 = new Label(); l3.Text = "O que ela guarda?"; l3.SetBounds(Theme.Px(20), Theme.Px(170), Theme.Px(420), Theme.Px(20)); Controls.Add(l3);
            KindBox = new ComboBox(); KindBox.DropDownStyle = ComboBoxStyle.DropDownList; KindBox.FlatStyle = FlatStyle.Flat; KindBox.BackColor = Theme.Panel2; KindBox.ForeColor = Theme.Text;
            KindBox.Items.AddRange(new object[] { "Dados importantes do app (não apagar)", "Cache (pode apagar)", "Recriável (baixa de novo)" });
            KindBox.SelectedIndex = 0; KindBox.SetBounds(Theme.Px(20), Theme.Px(194), Theme.Px(420), Theme.Px(28)); Controls.Add(KindBox);
            FlatBtn ok = new FlatBtn("Salvar", 1); ok.SetBounds(Theme.Px(250), Theme.Px(246), Theme.Px(90), Theme.Px(34)); ok.Click += delegate { if (AppBox.Text.Trim() == "") return; DialogResult = DialogResult.OK; Close(); }; Controls.Add(ok);
            FlatBtn cancel = new FlatBtn("Cancelar", 0); cancel.SetBounds(Theme.Px(350), Theme.Px(246), Theme.Px(90), Theme.Px(34)); cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); }; Controls.Add(cancel);
            HandleCreated += delegate { Theme.DarkTitle(this); };
        }
        TextBox Box(string t, int y)
        {
            TextBox b = new TextBox(); b.Text = t; b.BackColor = Theme.Panel2; b.ForeColor = Theme.Text; b.BorderStyle = BorderStyle.FixedSingle;
            b.SetBounds(Theme.Px(20), y, Theme.Px(420), Theme.Px(28)); Controls.Add(b); return b;
        }
        public string KindValue { get { return KindBox.SelectedIndex == 1 ? "cache" : (KindBox.SelectedIndex == 2 ? "regen" : "user"); } }
    }

    public class AddStartupDialog : Form
    {
        public TextBox NameBox, PathBox;
        public AddStartupDialog()
        {
            Text = "Adicionar à Inicialização"; StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; BackColor = Theme.Panel; ForeColor = Theme.Text; Font = Theme.F(9.5f, FontStyle.Regular);
            ClientSize = new Size(Theme.Px(480), Theme.Px(230));
            Label l1 = new Label(); l1.Text = "Programa (.exe ou atalho):"; l1.SetBounds(Theme.Px(20), Theme.Px(18), Theme.Px(440), Theme.Px(20)); Controls.Add(l1);
            PathBox = new TextBox(); PathBox.BackColor = Theme.Panel2; PathBox.ForeColor = Theme.Text; PathBox.BorderStyle = BorderStyle.FixedSingle;
            PathBox.SetBounds(Theme.Px(20), Theme.Px(42), Theme.Px(340), Theme.Px(28)); Controls.Add(PathBox);
            FlatBtn browse = new FlatBtn("Procurar...", 0); browse.SetBounds(Theme.Px(368), Theme.Px(40), Theme.Px(92), Theme.Px(30));
            browse.Click += delegate
            {
                using (OpenFileDialog d = new OpenFileDialog())
                {
                    d.Filter = "Programas (*.exe)|*.exe|Todos os arquivos (*.*)|*.*";
                    if (d.ShowDialog(this) == DialogResult.OK)
                    {
                        PathBox.Text = d.FileName;
                        if (string.IsNullOrWhiteSpace(NameBox.Text)) NameBox.Text = Path.GetFileNameWithoutExtension(d.FileName);
                    }
                }
            };
            Controls.Add(browse);

            Label l2 = new Label(); l2.Text = "Nome na lista:"; l2.SetBounds(Theme.Px(20), Theme.Px(84), Theme.Px(440), Theme.Px(20)); Controls.Add(l2);
            NameBox = new TextBox(); NameBox.BackColor = Theme.Panel2; NameBox.ForeColor = Theme.Text; NameBox.BorderStyle = BorderStyle.FixedSingle;
            NameBox.SetBounds(Theme.Px(20), Theme.Px(108), Theme.Px(440), Theme.Px(28)); Controls.Add(NameBox);

            FlatBtn ok = new FlatBtn("Adicionar", 1); ok.SetBounds(Theme.Px(270), Theme.Px(170), Theme.Px(90), Theme.Px(34));
            ok.Click += delegate { if (NameBox.Text.Trim() == "" || PathBox.Text.Trim() == "") return; DialogResult = DialogResult.OK; Close(); }; Controls.Add(ok);
            FlatBtn cancel = new FlatBtn("Cancelar", 0); cancel.SetBounds(Theme.Px(370), Theme.Px(170), Theme.Px(90), Theme.Px(34));
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); }; Controls.Add(cancel);
            HandleCreated += delegate { Theme.DarkTitle(this); };
        }
    }

    // ------------------------------------------------------------------ diálogo de confirmação interativo (permite desmarcar caches que não quer apagar)
    public class CleanPickItem
    {
        public string Label = "", Sub = "", IconPath = ""; public long Size; public bool Checked = true, Pre = false; public int Icon = 2; public object Tag;
    }

    public class ConfirmCleanDialog : Form
    {
        readonly RowList list = new RowList();
        readonly Label lSum = new Label();
        readonly FlatBtn ok, chipRemember;
        public readonly List<CleanPickItem> Items;

        // mostra a opção "lembrar os desmarcados" (eles passam a ser protegidos para sempre)
        public bool OfferRemember { set { chipRemember.Visible = value; } }
        public bool RememberUnchecked { get { return chipRemember.Visible && chipRemember.Active; } }
        public string OkText { set { ok.Text = value; } }

        public ConfirmCleanDialog(string title, List<CleanPickItem> items, string footerNote, bool danger)
        {
            Items = items;
            Text = title; StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false; BackColor = Theme.Panel; ForeColor = Theme.Text; Font = Theme.F(9.5f, FontStyle.Regular);
            ClientSize = new Size(Theme.Px(680), Theme.Px(500));
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs ke) { if (ke.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };

            lSum.Font = Theme.F(10.5f, FontStyle.Bold); lSum.BackColor = Theme.Panel; lSum.ForeColor = Theme.Text;
            lSum.SetBounds(Theme.Px(20), Theme.Px(14), Theme.Px(380), Theme.Px(28)); Controls.Add(lSum);

            FlatBtn btnAll = new FlatBtn("Marcar tudo", 0, Ico.CheckAll); btnAll.SetBounds(Theme.Px(410), Theme.Px(12), Theme.Px(132), Theme.Px(32));
            FlatBtn btnNone = new FlatBtn("Desmarcar", 0, Ico.Close); btnNone.SetBounds(Theme.Px(548), Theme.Px(12), Theme.Px(112), Theme.Px(32));
            Controls.Add(btnAll); Controls.Add(btnNone);

            Label lHint = new Label(); lHint.Text = "Clique numa linha para marcar ou desmarcar. O que ficar desmarcado não será apagado.";
            lHint.Font = Theme.F(8.8f, FontStyle.Regular); lHint.ForeColor = Theme.Muted; lHint.BackColor = Theme.Panel;
            lHint.SetBounds(Theme.Px(20), Theme.Px(46), Theme.Px(640), Theme.Px(20)); Controls.Add(lHint);

            list.ColTitle = "PASTA / ARQUIVO"; list.ColM1 = ""; list.ColM2 = ""; list.ColSize = "TAMANHO"; list.ColPill = "";
            list.ToggleOnRowClick = true;
            list.SetBounds(Theme.Px(20), Theme.Px(70), Theme.Px(640), Theme.Px(322));
            Controls.Add(list);

            List<Row> rows = new List<Row>();
            long max = Math.Max(1, items.Count == 0 ? 1 : items.Max(x => x.Size));
            foreach (CleanPickItem it0 in items)
            {
                CleanPickItem it = it0;
                rows.Add(new Row
                {
                    Title = it.Label, Sub = it.Sub, SizeText = it.Size > 0 ? Fmt.Size(it.Size) : "vazia", IconPath = it.IconPath,
                    Bar = it.Size > 0 ? Math.Sqrt((double)it.Size / max) : 0, BarColor = danger ? Theme.Red : Theme.Green,
                    Checkable = true, Checked = it.Checked, Icon = it.Icon, Tag = it
                });
            }
            list.SetItems(rows, false);

            Label lFoot = new Label(); lFoot.Text = footerNote; lFoot.ForeColor = danger ? Theme.Amber : Theme.Muted; lFoot.BackColor = Theme.Panel;
            lFoot.Font = Theme.F(8.8f, FontStyle.Regular);
            lFoot.SetBounds(Theme.Px(20), Theme.Px(398), Theme.Px(640), Theme.Px(38)); Controls.Add(lFoot);

            chipRemember = new FlatBtn("Proteger os desmarcados para sempre", 3, Ico.Shield);
            chipRemember.Active = true; chipRemember.Visible = false; chipRemember.Tip = "Os itens desmarcados entram na lista Protegidos e nunca mais serão apagados nem listados aqui";
            chipRemember.SetBounds(Theme.Px(20), Theme.Px(448), Theme.Px(300), Theme.Px(36));
            chipRemember.Click += delegate { chipRemember.Active = !chipRemember.Active; chipRemember.Invalidate(); };
            Controls.Add(chipRemember);

            ok = new FlatBtn("Confirmar limpeza", danger ? 2 : 4, Ico.Trash);
            ok.SetBounds(Theme.Px(380), Theme.Px(448), Theme.Px(196), Theme.Px(36));
            ok.Click += delegate { DialogResult = DialogResult.OK; Close(); }; Controls.Add(ok);

            FlatBtn cancel = new FlatBtn("Cancelar", 0);
            cancel.SetBounds(Theme.Px(584), Theme.Px(448), Theme.Px(76), Theme.Px(36));
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); }; Controls.Add(cancel);

            Action sync = delegate
            {
                int cnt = Items.Count(x => x.Checked);
                long sz = Items.Where(x => x.Checked).Sum(x => x.Size);
                lSum.Text = cnt + " de " + Items.Count + " selecionados" + (sz > 0 ? "  ·  " + Fmt.Size(sz) : "");
                ok.Enabled = cnt > 0;
            };
            list.CheckedChanged += delegate(object s, EventArgs ev) { Row r = (Row)s; CleanPickItem it = r.Tag as CleanPickItem; if (it != null) { it.Checked = r.Checked; sync(); } };
            btnAll.Click += delegate { foreach (Row r in list.Items) { r.Checked = true; ((CleanPickItem)r.Tag).Checked = true; } list.Invalidate(); sync(); };
            btnNone.Click += delegate { foreach (Row r in list.Items) { r.Checked = false; ((CleanPickItem)r.Tag).Checked = false; } list.Invalidate(); sync(); };
            sync();
            HandleCreated += delegate { Theme.DarkTitle(this); };
        }
    }
}

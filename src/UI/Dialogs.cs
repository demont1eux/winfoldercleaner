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
    public static class DialogUi
    {
        public static Panel StyledTextBox(Control parent, int x, int y, int w, int h, string initial, out TextBox tb)
        {
            BufferedPanel box = new BufferedPanel { BackColor = parent != null ? parent.BackColor : Theme.Panel };
            box.SetBounds(x, y, w, h);
            tb = new TextBox { Text = initial, BorderStyle = BorderStyle.None, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.F(9.5f, FontStyle.Regular) };
            TextBox t = tb;
            box.Paint += delegate(object s, PaintEventArgs pe)
            {
                pe.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                pe.Graphics.Clear(box.Parent != null ? box.Parent.BackColor : Theme.Panel);
                Theme.FillRound(pe.Graphics, new Rectangle(0, 0, box.Width - 1, box.Height - 1), Theme.RadiusControl, Theme.Panel2, t.Focused ? Theme.Accent : Theme.Border);
            };
            t.GotFocus += delegate { box.Invalidate(); };
            t.LostFocus += delegate { box.Invalidate(); };
            box.Controls.Add(t);
            box.Resize += delegate { t.SetBounds(Theme.Px(10), (box.Height - t.Height) / 2, Math.Max(20, box.Width - Theme.Px(20)), t.Height); };
            t.SetBounds(Theme.Px(10), Math.Max(4, (h - t.Height) / 2), Math.Max(20, w - Theme.Px(20)), t.Height);
            parent.Controls.Add(box);
            return box;
        }
    }

    // Janela de aviso/confirmação com o mesmo tema do programa (substitui MessageBox branca do Windows)
    public class AppDialog : Form
    {
        DialogResult picked = DialogResult.Cancel;

        AppDialog(string title, string message, string yesText, string noText, string cancelText, int icon, Color accentColor, bool danger)
        {
            Text = title;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            BackColor = Theme.Panel; ForeColor = Theme.Text;
            Font = Theme.F(9.5f, FontStyle.Regular);
            KeyPreview = true;

            int w = Theme.Px(470), pad = Theme.Px(22);
            int isz = Theme.Px(34), textX = pad + isz + Theme.Px(14);
            int textW = w - textX - pad;

            Font fMsg = Theme.F(9.4f, FontStyle.Regular);
            int msgH;
            using (Bitmap tmp = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(tmp))
            {
                SizeF sz = g.MeasureString(message ?? "", fMsg, textW);
                msgH = (int)Math.Ceiling(sz.Height) + Theme.Px(8);
            }
            int bodyMaxH = Theme.Px(360);
            int bodyH = Math.Max(Theme.Px(42), Math.Min(bodyMaxH, msgH));
            bool needScroll = msgH > bodyMaxH;

            Panel top = new Panel { BackColor = Theme.Panel, Tag = "panel" };
            top.SetBounds(0, 0, w, pad + Theme.Px(28) + bodyH + Theme.Px(18));
            top.Paint += delegate(object s, PaintEventArgs pe)
            {
                pe.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle ir = new Rectangle(pad, pad, isz, isz);
                Theme.FillRound(pe.Graphics, ir, Theme.RadiusControl, Theme.Blend(accentColor, Theme.IsLight ? 24 : 28, Theme.Panel), null);
                int inner = Theme.Px(17);
                Ico.Draw(pe.Graphics, icon, new Rectangle(ir.X + (isz - inner) / 2, ir.Y + (isz - inner) / 2, inner, inner), accentColor);
            };
            Controls.Add(top);

            Label lTitle = new Label { Text = title, Font = Theme.FSU(11.2f), ForeColor = Theme.Text, BackColor = Theme.Panel, AutoSize = false, UseMnemonic = false };
            lTitle.SetBounds(textX, pad - Theme.Px(2), textW, Theme.Px(24));
            top.Controls.Add(lTitle);

            if (needScroll)
            {
                DarkRichBox rb = new DarkRichBox();
                rb.Box.Text = message ?? "";
                rb.SetBounds(textX, pad + Theme.Px(28), textW, bodyH);
                top.Controls.Add(rb);
            }
            else
            {
                Label lMsg = new Label { Text = message ?? "", Font = fMsg, ForeColor = Theme.Blend(Theme.Text, 215, Theme.Panel), BackColor = Theme.Panel, AutoSize = false, UseMnemonic = false };
                lMsg.SetBounds(textX, pad + Theme.Px(28), textW, bodyH);
                top.Controls.Add(lMsg);
            }

            int footH = Theme.Px(58);
            Panel foot = new Panel { BackColor = Theme.Bg };
            foot.SetBounds(0, top.Bottom, w, footH);
            foot.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (Pen p = new Pen(Theme.Border)) pe.Graphics.DrawLine(p, 0, 0, foot.Width, 0);
            };
            Controls.Add(foot);

            int x = w - pad, bh = Theme.Px(34), by = (footH - bh) / 2;
            Action<string, int, DialogResult> addBtn = delegate(string txt, int style, DialogResult res)
            {
                if (string.IsNullOrEmpty(txt)) return;
                FlatBtn b = new FlatBtn(txt, style);
                int bw = Math.Max(Theme.Px(90), b.Measure());
                x -= bw;
                b.SetBounds(x, by, bw, bh);
                b.Click += delegate { picked = res; DialogResult = res; Close(); };
                foot.Controls.Add(b);
                x -= Theme.Px(8);
            };

            if (!string.IsNullOrEmpty(cancelText)) addBtn(cancelText, 0, DialogResult.Cancel);
            if (!string.IsNullOrEmpty(noText)) addBtn(noText, 0, DialogResult.No);
            addBtn(yesText, danger ? 2 : 1, !string.IsNullOrEmpty(noText) ? DialogResult.Yes : DialogResult.OK);

            KeyDown += delegate(object s, KeyEventArgs ke)
            {
                if (ke.KeyCode == Keys.Escape)
                {
                    picked = !string.IsNullOrEmpty(cancelText) ? DialogResult.Cancel : (!string.IsNullOrEmpty(noText) ? DialogResult.No : DialogResult.OK);
                    DialogResult = picked; Close();
                }
                else if (ke.KeyCode == Keys.Enter)
                {
                    picked = !string.IsNullOrEmpty(noText) ? DialogResult.Yes : DialogResult.OK;
                    DialogResult = picked; Close();
                }
            };

            ClientSize = new Size(w, foot.Bottom);
            HandleCreated += delegate { Theme.DarkTitle(this); };
        }

        static Form OwnerForm(IWin32Window owner)
        {
            Control c = owner as Control;
            return c != null ? c.FindForm() : Form.ActiveForm;
        }

        public static void Info(IWin32Window owner, string message, string title = "WinFolderCleaner", int icon = Ico.Shield, Color? accent = null)
        {
            Form ow = OwnerForm(owner);
            if (ow == null && owner == null)
            {
                using (AppDialog d = new AppDialog(title, message, "OK", null, null, icon, accent ?? Theme.Accent, false))
                { d.StartPosition = FormStartPosition.CenterScreen; d.ShowDialog(); }
                return;
            }
            using (AppDialog d = new AppDialog(title, message, "OK", null, null, icon, accent ?? Theme.Accent, false))
                d.ShowDialog(ow ?? owner);
        }

        public static bool Ask(IWin32Window owner, string message, string title = "Confirmar", string yesText = "Confirmar", string noText = "Cancelar", bool danger = false, int icon = 0)
        {
            if (icon == 0) icon = danger ? Ico.Shield : Ico.Sliders;
            Color col = danger ? Theme.Red : Theme.Accent;
            using (AppDialog d = new AppDialog(title, message, yesText, noText, null, icon, col, danger))
                return d.ShowDialog(OwnerForm(owner) ?? owner) == DialogResult.Yes;
        }

        public static DialogResult AskYesNoCancel(IWin32Window owner, string message, string title, string yesText, string noText, string cancelText = "Cancelar")
        {
            using (AppDialog d = new AppDialog(title, message, yesText, noText, cancelText, Ico.Power, Theme.Accent, false))
                return d.ShowDialog(OwnerForm(owner) ?? owner);
        }
    }

    public class TeachDialog : Form
    {
        public TextBox AppBox, DescBox; public DarkSelect KindBox;
        public TeachDialog(string folder, string app)
        {
            Text = "Ensinar o que é esta pasta"; StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false; BackColor = Theme.Panel; ForeColor = Theme.Text; Font = Theme.F(9.5f, FontStyle.Regular);
            ClientSize = new Size(Theme.Px(460), Theme.Px(308));
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs ke) { if (ke.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };

            Label l0 = new Label(); l0.Text = "Pasta: " + folder; l0.SetBounds(Theme.Px(20), Theme.Px(16), Theme.Px(420), Theme.Px(22)); l0.ForeColor = Theme.Muted; l0.AutoEllipsis = true; Controls.Add(l0);
            Label l1 = new Label(); l1.Text = "De qual programa ou jogo é?"; l1.SetBounds(Theme.Px(20), Theme.Px(46), Theme.Px(420), Theme.Px(20)); Controls.Add(l1);
            DialogUi.StyledTextBox(this, Theme.Px(20), Theme.Px(70), Theme.Px(420), Theme.Px(30), app, out AppBox);
            Label l2 = new Label(); l2.Text = "Para que serve? (opcional)"; l2.SetBounds(Theme.Px(20), Theme.Px(110), Theme.Px(420), Theme.Px(20)); Controls.Add(l2);
            DialogUi.StyledTextBox(this, Theme.Px(20), Theme.Px(134), Theme.Px(420), Theme.Px(30), "", out DescBox);
            Label l3 = new Label(); l3.Text = "O que ela guarda?"; l3.SetBounds(Theme.Px(20), Theme.Px(174), Theme.Px(420), Theme.Px(20)); Controls.Add(l3);
            KindBox = new DarkSelect();
            KindBox.Items.Add("Dados importantes do app (não apagar)");
            KindBox.Items.Add("Cache (pode apagar)");
            KindBox.Items.Add("Recriável (baixa de novo)");
            KindBox.SelectedIndex = 0; KindBox.SetBounds(Theme.Px(20), Theme.Px(198), Theme.Px(420), Theme.Px(32)); Controls.Add(KindBox);
            FlatBtn ok = new FlatBtn("Salvar", 1, Ico.Check); ok.SetBounds(Theme.Px(244), Theme.Px(254), Theme.Px(98), Theme.Px(34)); ok.Click += delegate { if (AppBox.Text.Trim() == "") return; DialogResult = DialogResult.OK; Close(); }; Controls.Add(ok);
            FlatBtn cancel = new FlatBtn("Cancelar", 0); cancel.SetBounds(Theme.Px(350), Theme.Px(254), Theme.Px(90), Theme.Px(34)); cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); }; Controls.Add(cancel);
            HandleCreated += delegate { Theme.DarkTitle(this); };
        }
        public string KindValue { get { return KindBox.SelectedIndex == 1 ? "cache" : (KindBox.SelectedIndex == 2 ? "regen" : "user"); } }
    }

    public class AddStartupDialog : Form
    {
        public TextBox NameBox, PathBox;
        public AddStartupDialog()
        {
            Text = "Adicionar à Inicialização"; StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false; BackColor = Theme.Panel; ForeColor = Theme.Text; Font = Theme.F(9.5f, FontStyle.Regular);
            ClientSize = new Size(Theme.Px(480), Theme.Px(236));
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs ke) { if (ke.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };

            Label l1 = new Label(); l1.Text = "Programa (.exe ou atalho):"; l1.SetBounds(Theme.Px(20), Theme.Px(18), Theme.Px(440), Theme.Px(20)); Controls.Add(l1);
            DialogUi.StyledTextBox(this, Theme.Px(20), Theme.Px(42), Theme.Px(340), Theme.Px(30), "", out PathBox);
            FlatBtn browse = new FlatBtn("Procurar...", 0, Ico.Folder); browse.SetBounds(Theme.Px(368), Theme.Px(41), Theme.Px(92), Theme.Px(32));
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

            Label l2 = new Label(); l2.Text = "Nome na lista:"; l2.SetBounds(Theme.Px(20), Theme.Px(86), Theme.Px(440), Theme.Px(20)); Controls.Add(l2);
            DialogUi.StyledTextBox(this, Theme.Px(20), Theme.Px(110), Theme.Px(440), Theme.Px(30), "", out NameBox);

            FlatBtn ok = new FlatBtn("Adicionar", 1, Ico.Plus); ok.SetBounds(Theme.Px(258), Theme.Px(174), Theme.Px(104), Theme.Px(34));
            ok.Click += delegate { if (NameBox.Text.Trim() == "" || PathBox.Text.Trim() == "") return; DialogResult = DialogResult.OK; Close(); }; Controls.Add(ok);
            FlatBtn cancel = new FlatBtn("Cancelar", 0); cancel.SetBounds(Theme.Px(370), Theme.Px(174), Theme.Px(90), Theme.Px(34));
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

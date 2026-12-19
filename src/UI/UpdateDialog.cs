using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Central de Atualizações v3.1: cartão de status, lista de versões com selos (Instalada / Nova / Beta),
    // changelog formatado (títulos, listas, negrito e código), notas locais offline e atalhos (GitHub, copiar notas).
    public class UpdateDialog : Form
    {
        UpdateInfo info;
        List<ReleaseItem> view = new List<ReleaseItem>();
        readonly ComboBox cbChannel;
        readonly ListBox lbVersions;
        readonly RichTextBox rtNotes;
        readonly Label lblStatus, lblMeta, lblHead;
        readonly Panel card;
        readonly DarkCheck chkAuto;
        readonly FlatBtn btnInstall, btnCheck, btnSnooze, btnGit, btnCopy;
        public ReleaseItem SelectedToInstall;

        public UpdateDialog(UpdateInfo initialInfo)
        {
            info = initialInfo ?? new UpdateInfo { CurrentVersion = Updater.CurrentVersion(), Channel = Updater.GetChannel() };
            Text = "Atualizações & Changelog — WinFolderCleaner";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            ClientSize = new Size(Theme.Px(860), Theme.Px(600));
            BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.F(9.5f, FontStyle.Regular);
            HandleCreated += delegate { Theme.DarkTitle(this); };

            int pad = Theme.Px(20), W = ClientSize.Width;

            lblHead = new Label { Text = "Central de Atualizações", Font = Theme.F(14f, FontStyle.Bold), ForeColor = Theme.Text, AutoSize = false, BackColor = Theme.Bg };
            lblHead.SetBounds(pad, Theme.Px(14), Theme.Px(420), Theme.Px(28)); Controls.Add(lblHead);

            Label lCh = new Label { Text = "Canal:", ForeColor = Theme.Muted, AutoSize = false, TextAlign = ContentAlignment.MiddleRight, BackColor = Theme.Bg };
            lCh.SetBounds(W - pad - Theme.Px(270), Theme.Px(17), Theme.Px(54), Theme.Px(24)); Controls.Add(lCh);
            cbChannel = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Theme.Panel2, ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat };
            cbChannel.Items.AddRange(new object[] { "Estável", "Testes (Beta / RC)" });
            cbChannel.SelectedIndex = info.Channel == UpdateChannel.Beta ? 1 : 0;
            cbChannel.SetBounds(W - pad - Theme.Px(210), Theme.Px(17), Theme.Px(210), Theme.Px(26));
            cbChannel.SelectedIndexChanged += delegate { Updater.SetChannel(cbChannel.SelectedIndex == 1 ? UpdateChannel.Beta : UpdateChannel.Stable); RefreshFromGitHub(); };
            Controls.Add(cbChannel);

            // cartão de status
            card = new Panel { BackColor = Theme.Panel };
            card.SetBounds(pad, Theme.Px(54), W - pad * 2, Theme.Px(78)); Controls.Add(card);
            card.Paint += delegate(object s, PaintEventArgs pe)
            {
                Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen p = new Pen(Theme.Border)) g.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
                using (SolidBrush b = new SolidBrush(StatusColor())) g.FillRectangle(b, 0, 0, Theme.Px(4), card.Height);
            };
            lblStatus = new Label { Font = Theme.F(11f, FontStyle.Bold), ForeColor = Theme.Accent, AutoSize = false, BackColor = Theme.Panel };
            lblStatus.SetBounds(Theme.Px(18), Theme.Px(10), card.Width - Theme.Px(30), Theme.Px(26)); card.Controls.Add(lblStatus);
            lblMeta = new Label { Font = Theme.F(9f, FontStyle.Regular), ForeColor = Theme.Muted, AutoSize = false, BackColor = Theme.Panel };
            lblMeta.SetBounds(Theme.Px(18), Theme.Px(38), card.Width - Theme.Px(30), Theme.Px(34)); card.Controls.Add(lblMeta);

            int top = Theme.Px(146);
            Label lVer = new Label { Text = "VERSÕES", Font = Theme.F(8f, FontStyle.Bold), ForeColor = Theme.Muted, AutoSize = false, BackColor = Theme.Bg };
            lVer.SetBounds(pad, top, Theme.Px(250), Theme.Px(18)); Controls.Add(lVer);
            lbVersions = new ListBox { BackColor = Theme.Panel, ForeColor = Theme.Text, BorderStyle = BorderStyle.None, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = Theme.Px(50) };
            lbVersions.SetBounds(pad, top + Theme.Px(20), Theme.Px(250), Theme.Px(318));
            lbVersions.DrawItem += DrawVersion;
            lbVersions.SelectedIndexChanged += delegate { ShowSelectedRelease(); };
            Controls.Add(lbVersions);

            Label lNot = new Label { Text = "NOVIDADES, MELHORIAS E CORREÇÕES", Font = Theme.F(8f, FontStyle.Bold), ForeColor = Theme.Muted, AutoSize = false, BackColor = Theme.Bg };
            lNot.SetBounds(Theme.Px(290), top, Theme.Px(540), Theme.Px(18)); Controls.Add(lNot);
            rtNotes = new RichTextBox { ReadOnly = true, BackColor = Theme.Panel, ForeColor = Theme.Text, BorderStyle = BorderStyle.None, DetectUrls = false, ScrollBars = RichTextBoxScrollBars.Vertical, Font = Theme.F(9.6f, FontStyle.Regular) };
            rtNotes.SetBounds(Theme.Px(290), top + Theme.Px(20), W - Theme.Px(290) - pad, Theme.Px(318));
            rtNotes.Margin = new Padding(12);
            Controls.Add(rtNotes);

            int by = Theme.Px(548);
            btnInstall = new FlatBtn("Atualizar agora", 4, Ico.Sparkle); btnInstall.SetBounds(pad, by, Theme.Px(190), Theme.Px(38));
            btnInstall.Click += delegate
            {
                ReleaseItem rel = info.Latest;
                if (rel == null || !info.HasUpdate) return;
                if (string.IsNullOrEmpty(rel.ExeUrl)) { OpenUrl(rel.PageUrl); return; }
                SelectedToInstall = rel; DialogResult = DialogResult.OK; Close();
            };
            Controls.Add(btnInstall);

            btnCheck = new FlatBtn("Verificar", 0, Ico.Refresh); btnCheck.SetBounds(pad + Theme.Px(200), by, Theme.Px(120), Theme.Px(38));
            btnCheck.Click += delegate { RefreshFromGitHub(); }; Controls.Add(btnCheck);

            btnGit = new FlatBtn("Ver no GitHub", 0, Ico.External); btnGit.SetBounds(pad + Theme.Px(330), by, Theme.Px(150), Theme.Px(38));
            btnGit.Click += delegate
            {
                ReleaseItem r = Selected();
                OpenUrl(r != null && !string.IsNullOrEmpty(r.PageUrl) ? r.PageUrl : "https://github.com/" + Updater.Repo + "/releases");
            };
            Controls.Add(btnGit);

            btnCopy = new FlatBtn("Copiar notas", 0, Ico.Export); btnCopy.SetBounds(pad + Theme.Px(490), by, Theme.Px(130), Theme.Px(38));
            btnCopy.Click += delegate { ReleaseItem r = Selected(); if (r != null && !string.IsNullOrEmpty(r.Notes)) { try { Clipboard.SetText(r.Notes); btnCopy.Text = "Copiado"; } catch { } } };
            Controls.Add(btnCopy);

            btnSnooze = new FlatBtn("Lembrar depois", 0); btnSnooze.SetBounds(W - pad - Theme.Px(140), by, Theme.Px(140), Theme.Px(38));
            btnSnooze.Click += delegate { Updater.Snooze24h(); Close(); }; Controls.Add(btnSnooze);

            chkAuto = new DarkCheck { Text = "Avisar sobre novas versões ao abrir o programa", Checked = Updater.AutoCheckEnabled(), BackColor = Theme.Bg };
            chkAuto.SetBounds(pad, Theme.Px(512), Theme.Px(420), Theme.Px(26));
            chkAuto.CheckedChanged += delegate { Updater.SetAutoCheck(chkAuto.Checked); };
            Controls.Add(chkAuto);

            Populate();
        }

        static void OpenUrl(string u) { if (string.IsNullOrEmpty(u)) return; try { Process.Start(new ProcessStartInfo(u) { UseShellExecute = true }); } catch { } }

        ReleaseItem Selected() { int i = lbVersions.SelectedIndex; return i >= 0 && i < view.Count ? view[i] : null; }

        Color StatusColor() { return info.Offline ? Theme.Amber : (info.HasUpdate ? Theme.Green : Theme.Accent); }

        void RefreshFromGitHub()
        {
            btnCheck.Enabled = false;
            lblStatus.Text = "Consultando releases no GitHub (" + (cbChannel.SelectedIndex == 1 ? "Testes/Beta" : "Estável") + ")...";
            lblStatus.ForeColor = Theme.Accent; lblMeta.Text = "";
            Updater.CheckAsync(true, delegate(UpdateInfo res)
            {
                Work.Post(this, delegate { if (IsDisposed) return; btnCheck.Enabled = true; info = res; Populate(); });
            });
        }

        // lista exibida = releases do GitHub + (se faltar) as notas embutidas da versão instalada
        void BuildView()
        {
            view = new List<ReleaseItem>(info.AllReleases);
            SemVer cur = Updater.CurrentSemVer();
            bool has = view.Any(r => r.ParsedVer != null && r.ParsedVer.CompareTo(cur) == 0);
            if (!has)
            {
                ReleaseItem local = new ReleaseItem { TagName = "v" + WhatsNew.Version, Title = "Notas desta versão (embutidas no programa)", VersionStr = WhatsNew.Version, Notes = WhatsNew.Notes, ParsedVer = SemVer.Parse(WhatsNew.Version) };
                int pos = view.FindIndex(r => r.ParsedVer != null && r.ParsedVer.CompareTo(cur) < 0);
                if (pos < 0) pos = view.Count;
                view.Insert(pos, local);
            }
        }

        void Populate()
        {
            if (info.Offline)
            {
                lblStatus.Text = "Sem conexão com o GitHub";
                lblMeta.Text = (info.Error != "" ? info.Error + "  ·  " : "") + "Versão instalada: v" + info.CurrentVersion + ". Mostrando as notas guardadas no programa e o histórico em cache, se houver.";
                btnInstall.Enabled = false; btnInstall.Text = "Atualizar agora";
            }
            else if (info.HasUpdate && info.Latest != null)
            {
                string tipo = info.Latest.IsPrerelease ? "pré-lançamento (Beta/RC)" : "versão estável";
                lblStatus.Text = "Nova versão disponível: v" + info.Latest.VersionStr;
                lblMeta.Text = "Instalada: v" + info.CurrentVersion + "  →  Nova: v" + info.Latest.VersionStr + " (" + tipo + ")" +
                    (info.Latest.PublishedAt == DateTime.MinValue ? "" : "  ·  publicada em " + info.Latest.PublishedAt.ToString("dd/MM/yyyy HH:mm")) +
                    (info.Latest.ExeSize > 0 ? "  ·  download de " + Fmt.Size(info.Latest.ExeSize) : "") + "\nO arquivo é conferido por SHA-256 antes de instalar.";
                btnInstall.Enabled = true; btnInstall.Text = "Atualizar para v" + info.Latest.VersionStr;
            }
            else
            {
                lblStatus.Text = "Você está na versão mais recente (v" + info.CurrentVersion + ")";
                lblMeta.Text = "Canal ativo: " + (info.Channel == UpdateChannel.Beta ? "Testes (Beta/RC)" : "Estável") + (info.FromCache ? "  ·  dados em cache, clique em Verificar para atualizar" : "  ·  verificado agora");
                btnInstall.Enabled = false; btnInstall.Text = "Tudo atualizado";
            }
            lblStatus.ForeColor = info.Offline ? Theme.Amber : (info.HasUpdate ? Theme.Green : Theme.Text);
            card.Invalidate();

            BuildView();
            lbVersions.Items.Clear();
            foreach (ReleaseItem r in view) lbVersions.Items.Add(r);
            if (lbVersions.Items.Count > 0)
            {
                int pick = 0;
                if (info.HasUpdate && info.Latest != null) { int i = view.IndexOf(info.Latest); if (i >= 0) pick = i; }
                else { SemVer cur = Updater.CurrentSemVer(); int i = view.FindIndex(r => r.ParsedVer != null && r.ParsedVer.CompareTo(cur) == 0); if (i >= 0) pick = i; }
                lbVersions.SelectedIndex = pick;
            }
            else { rtNotes.Text = "Nenhuma release carregada."; }
        }

        void DrawVersion(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= view.Count) return;
            ReleaseItem r = view[e.Index]; Graphics g = e.Graphics; Rectangle b = e.Bounds;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            SemVer cur = Updater.CurrentSemVer(), v = r.ParsedVer;
            bool installed = v != null && v.CompareTo(cur) == 0;
            bool isNew = info.HasUpdate && info.Latest != null && object.ReferenceEquals(r, info.Latest);
            using (SolidBrush bg = new SolidBrush(sel ? Theme.Hover : Theme.Panel)) g.FillRectangle(bg, b);
            if (sel) using (SolidBrush ac = new SolidBrush(Theme.Accent)) g.FillRectangle(ac, b.X, b.Y + 6, 3, b.Height - 12);
            using (Pen p = new Pen(Theme.Border)) g.DrawLine(p, b.X + 12, b.Bottom - 1, b.Right - 12, b.Bottom - 1);

            Rectangle t1 = new Rectangle(b.X + 14, b.Y + 6, b.Width - 110, Theme.Px(22));
            Rectangle t2 = new Rectangle(b.X + 14, b.Y + Theme.Px(27), b.Width - 24, Theme.Px(18));
            Theme.Draw(g, "v" + r.VersionStr, Theme.F(10.4f, FontStyle.Bold), Theme.Text, t1, StringAlignment.Near, StringAlignment.Center);
            string sub = r.PublishedAt == DateTime.MinValue ? (r.Assets.Count == 0 ? "notas locais" : "") : r.PublishedAt.ToString("dd/MM/yyyy");
            if (r.Assets.Count > 0 && r.ExeSize > 0) sub += (sub != "" ? "  ·  " : "") + Fmt.Size(r.ExeSize);
            Theme.Draw(g, sub, Theme.F(8.4f, FontStyle.Regular), Theme.Muted, t2, StringAlignment.Near, StringAlignment.Center);

            List<KeyValuePair<string, Color>> pills = new List<KeyValuePair<string, Color>>();
            if (isNew) pills.Add(new KeyValuePair<string, Color>("NOVA", Theme.Green));
            else if (installed) pills.Add(new KeyValuePair<string, Color>("INSTALADA", Theme.Accent));
            if (r.IsPrerelease) pills.Add(new KeyValuePair<string, Color>("BETA", Theme.Amber));
            int x = b.Right - 12;
            Font pf = Theme.F(7.2f, FontStyle.Bold);   // fonte em cache do Theme: NUNCA descartar com using
            {
                foreach (KeyValuePair<string, Color> pl in pills)
                {
                    SizeF sz = g.MeasureString(pl.Key, pf); int w = (int)sz.Width + 12;
                    Rectangle pr = new Rectangle(x - w, b.Y + 9, w, Theme.Px(17)); x -= w + 4;
                    Theme.FillRound(g, pr, 8, Color.FromArgb(40, pl.Value), Color.FromArgb(120, pl.Value));
                    Theme.Draw(g, pl.Key, pf, pl.Value, pr, StringAlignment.Center, StringAlignment.Center);
                }
            }
        }

        void ShowSelectedRelease()
        {
            ReleaseItem r = Selected();
            btnCopy.Text = "Copiar notas";
            if (r == null) return;
            btnGit.Enabled = !string.IsNullOrEmpty(r.PageUrl) || r.Assets.Count == 0;
            rtNotes.SuspendLayout();
            rtNotes.Clear();
            AppendLine("Versão " + r.VersionStr + (r.IsPrerelease ? "  ·  pré-lançamento / teste" : "  ·  estável"), Theme.F(13f, FontStyle.Bold), Theme.Text, 4);
            List<string> meta = new List<string>();
            if (!string.IsNullOrEmpty(r.Title) && r.Title != "WinFolderCleaner " + r.VersionStr) meta.Add(r.Title);
            if (r.PublishedAt != DateTime.MinValue) meta.Add("Publicada em " + r.PublishedAt.ToString("dd/MM/yyyy HH:mm"));
            if (r.Assets.Count > 0) meta.Add(string.Join(", ", r.Assets.Select(a => a.Name + " (" + Fmt.Size(a.Size) + ")").ToArray()));
            if (meta.Count > 0) AppendLine(string.Join("  ·  ", meta.ToArray()), Theme.F(8.8f, FontStyle.Regular), Theme.Muted, 10);
            RenderMarkdown(string.IsNullOrEmpty(r.Notes) ? "Sem notas publicadas nesta release." : r.Notes);
            rtNotes.SelectionStart = 0; rtNotes.SelectionLength = 0; rtNotes.ScrollToCaret();
            rtNotes.ResumeLayout();
        }

        void AppendLine(string text, Font f, Color c, int spaceAfter)
        {
            rtNotes.SelectionStart = rtNotes.TextLength; rtNotes.SelectionLength = 0;
            rtNotes.SelectionFont = f; rtNotes.SelectionColor = c; rtNotes.SelectionBullet = false; rtNotes.SelectionIndent = 0;
            rtNotes.AppendText(text + "\n");
            if (spaceAfter > 0) { rtNotes.SelectionFont = Theme.F(spaceAfter, FontStyle.Regular); rtNotes.AppendText("\n"); }
        }

        // Markdown simples: ## título, - item, **negrito**, `código`. Tudo o mais vira parágrafo.
        void RenderMarkdown(string md)
        {
            string[] lines = md.Replace("\r\n", "\n").Split('\n');
            Font body = Theme.F(9.6f, FontStyle.Regular), bold = Theme.F(9.6f, FontStyle.Bold), mono = Theme.Mono(9.2f);
            foreach (string raw in lines)
            {
                string line = raw.TrimEnd();
                if (line.Trim() == "") { rtNotes.AppendText("\n"); continue; }
                Match h = Regex.Match(line, @"^\s*#{1,4}\s+(.*)$");
                if (h.Success) { AppendLine(h.Groups[1].Value.Trim(), Theme.F(11f, FontStyle.Bold), Theme.Accent, 3); continue; }
                string text = line; string prefix = "";
                Match li = Regex.Match(line, @"^\s*[-*+]\s+(.*)$");
                if (li.Success) { text = li.Groups[1].Value; prefix = "•  "; }
                rtNotes.SelectionStart = rtNotes.TextLength; rtNotes.SelectionLength = 0;
                rtNotes.SelectionIndent = prefix != "" ? 14 : 0; rtNotes.SelectionHangingIndent = prefix != "" ? 14 : 0;
                if (prefix != "") { rtNotes.SelectionFont = body; rtNotes.SelectionColor = Theme.Accent; rtNotes.AppendText(prefix); }
                foreach (string part in Regex.Split(text, @"(\*\*[^*]+\*\*|`[^`]+`)"))
                {
                    if (part == "") continue;
                    rtNotes.SelectionStart = rtNotes.TextLength; rtNotes.SelectionLength = 0;
                    if (part.StartsWith("**") && part.EndsWith("**") && part.Length > 4) { rtNotes.SelectionFont = bold; rtNotes.SelectionColor = Theme.Text; rtNotes.AppendText(part.Substring(2, part.Length - 4)); }
                    else if (part.StartsWith("`") && part.EndsWith("`") && part.Length > 2) { rtNotes.SelectionFont = mono; rtNotes.SelectionColor = Theme.AccentHover; rtNotes.AppendText(part.Substring(1, part.Length - 2)); }
                    else { rtNotes.SelectionFont = body; rtNotes.SelectionColor = Theme.Text; rtNotes.AppendText(part); }
                }
                rtNotes.AppendText("\n");
            }
            rtNotes.SelectionIndent = 0; rtNotes.SelectionHangingIndent = 0;
        }
    }
}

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
    // Central de Atualizações (v4): janela redimensionável, lista de versões e notas com a barra de rolagem escura
    // e rolagem suave (antes eram a ListBox e a RichTextBox padrão do Windows, com barra clara e rolagem em saltos),
    // texto maior e com mais respiro. Mantém: cartão de status, selos (Instalada / Nova / Beta), changelog formatado
    // (títulos, listas, negrito e código), notas locais offline e atalhos (GitHub, copiar notas).
    public class UpdateDialog : Form
    {
        UpdateInfo info;
        List<ReleaseItem> view = new List<ReleaseItem>();
        readonly DarkSelect cbChannel;
        readonly DarkListView lbVersions;
        readonly DarkRichBox notes;
        readonly RichTextBox rtNotes;
        readonly Label lblStatus, lblMeta, lblHead, lblCh, lblVer, lblNot;
        readonly BufferedPanel card;
        readonly DarkCheck chkAuto;
        readonly FlatBtn btnInstall, btnCheck, btnSnooze, btnGit, btnCopy;
        public ReleaseItem SelectedToInstall;

        public UpdateDialog(UpdateInfo initialInfo)
        {
            info = initialInfo ?? new UpdateInfo { CurrentVersion = Updater.CurrentVersion(), Channel = Updater.GetChannel() };
            Text = "Atualizações & Changelog — WinFolderCleaner";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true; MinimizeBox = false; ShowInTaskbar = false;
            ClientSize = new Size(Theme.Px(980), Theme.Px(680));
            MinimumSize = new Size(Theme.Px(760), Theme.Px(520));
            BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.F(9.5f, FontStyle.Regular);
            HandleCreated += delegate { Theme.DarkTitle(this); };

            lblHead = new Label { Text = "Central de Atualizações", Font = Theme.FSU(16.5f), ForeColor = Theme.Text, AutoSize = false, BackColor = Theme.Bg };
            Controls.Add(lblHead);

            lblCh = new Label { Text = "Canal:", ForeColor = Theme.Muted, AutoSize = false, TextAlign = ContentAlignment.MiddleRight, BackColor = Theme.Bg, Tag = "muted" };
            Controls.Add(lblCh);
            cbChannel = new DarkSelect();
            cbChannel.Items.Add("Estável"); cbChannel.Items.Add("Testes (Beta / RC)");
            cbChannel.SelectedIndex = info.Channel == UpdateChannel.Beta ? 1 : 0;
            cbChannel.SelectedIndexChanged += delegate { Updater.SetChannel(cbChannel.SelectedIndex == 1 ? UpdateChannel.Beta : UpdateChannel.Stable); RefreshFromGitHub(); };
            Controls.Add(cbChannel);

            // cartão de status
            card = new BufferedPanel { BackColor = Theme.Panel, Tag = "panel" };
            Controls.Add(card);
            card.Paint += delegate(object s, PaintEventArgs pe)
            {
                Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Theme.Bg);
                Theme.FillRound(g, new Rectangle(0, 0, card.Width - 1, card.Height - 1), Theme.RadiusCard, Theme.Panel, Theme.Border);
                Theme.FillRound(g, new Rectangle(Theme.Px(3), Theme.Px(12), Theme.Px(3), Math.Max(10, card.Height - Theme.Px(24))), Theme.Px(2), StatusColor(), null);
            };
            lblStatus = new Label { Font = Theme.FSU(12.5f), ForeColor = Theme.Accent, AutoSize = false, BackColor = Theme.Panel };
            card.Controls.Add(lblStatus);
            lblMeta = new Label { Font = Theme.F(9.6f, FontStyle.Regular), ForeColor = Theme.Muted, AutoSize = false, BackColor = Theme.Panel, Tag = "muted" };
            card.Controls.Add(lblMeta);

            lblVer = new Label { Text = "Versões", Font = Theme.FSU(9f), ForeColor = Theme.Muted, AutoSize = false, BackColor = Theme.Bg, Tag = "muted" };
            Controls.Add(lblVer);
            lbVersions = new DarkListView { ItemHeight = Theme.Px(58) };
            lbVersions.DrawItem += DrawVersion;
            lbVersions.SelectedIndexChanged += delegate { ShowSelectedRelease(); };
            Controls.Add(lbVersions);

            lblNot = new Label { Text = "O que mudou", Font = Theme.FSU(9f), ForeColor = Theme.Muted, AutoSize = false, BackColor = Theme.Bg, Tag = "muted" };
            Controls.Add(lblNot);
            notes = new DarkRichBox();
            rtNotes = notes.Box;
            Controls.Add(notes);

            btnInstall = new FlatBtn("Atualizar agora", 4, Ico.Sparkle);
            btnInstall.Click += delegate
            {
                ReleaseItem rel = info.Latest;
                if (rel == null || !info.HasUpdate) return;
                if (string.IsNullOrEmpty(rel.ExeUrl)) { OpenUrl(rel.PageUrl); return; }
                SelectedToInstall = rel; DialogResult = DialogResult.OK; Close();
            };
            Controls.Add(btnInstall);

            btnCheck = new FlatBtn("Verificar", 0, Ico.Refresh);
            btnCheck.Click += delegate { RefreshFromGitHub(); }; Controls.Add(btnCheck);

            btnGit = new FlatBtn("Ver no GitHub", 0, Ico.External);
            btnGit.Click += delegate
            {
                ReleaseItem r = Selected();
                OpenUrl(r != null && !string.IsNullOrEmpty(r.PageUrl) ? r.PageUrl : "https://github.com/" + Updater.Repo + "/releases");
            };
            Controls.Add(btnGit);

            btnCopy = new FlatBtn("Copiar notas", 0, Ico.Export);
            btnCopy.Click += delegate { ReleaseItem r = Selected(); if (r != null && !string.IsNullOrEmpty(r.Notes)) { try { Clipboard.SetText(r.Notes); btnCopy.Text = "Copiado"; } catch { } } };
            Controls.Add(btnCopy);

            btnSnooze = new FlatBtn("Lembrar depois", 0);
            btnSnooze.Click += delegate { Updater.Snooze24h(); Close(); }; Controls.Add(btnSnooze);

            chkAuto = new DarkCheck { Text = "Avisar sobre novas versões ao abrir o programa", Checked = Updater.AutoCheckEnabled(), BackColor = Theme.Bg };
            chkAuto.CheckedChanged += delegate { Updater.SetAutoCheck(chkAuto.Checked); };
            Controls.Add(chkAuto);

            Resize += delegate { DoLayout(); };
            DoLayout();
            Populate();
        }

        // Posições calculadas pelo tamanho atual: a janela cresce e as notas crescem junto.
        void DoLayout()
        {
            int pad = Theme.Px(22), W = ClientSize.Width, H = ClientSize.Height;
            if (W < 100 || H < 100) return;
            lblHead.SetBounds(pad, Theme.Px(14), Theme.Px(460), Theme.Px(32));
            cbChannel.SetBounds(W - pad - Theme.Px(210), Theme.Px(16), Theme.Px(210), Theme.Px(30));
            lblCh.SetBounds(W - pad - Theme.Px(280), Theme.Px(16), Theme.Px(66), Theme.Px(30));

            card.SetBounds(pad, Theme.Px(60), W - pad * 2, Theme.Px(88));
            lblStatus.SetBounds(Theme.Px(20), Theme.Px(10), card.Width - Theme.Px(34), Theme.Px(28));
            lblMeta.SetBounds(Theme.Px(20), Theme.Px(40), card.Width - Theme.Px(34), Theme.Px(44));

            int top = Theme.Px(164), listW = Theme.Px(280), gap = Theme.Px(20);
            int bottomBlock = Theme.Px(112), bodyH = Math.Max(Theme.Px(120), H - top - Theme.Px(22) - bottomBlock);
            lblVer.SetBounds(pad, top, listW, Theme.Px(18));
            lbVersions.SetBounds(pad, top + Theme.Px(24), listW, bodyH);
            lblNot.SetBounds(pad + listW + gap, top, W - pad * 2 - listW - gap, Theme.Px(18));
            notes.SetBounds(pad + listW + gap, top + Theme.Px(24), W - pad * 2 - listW - gap, bodyH);

            int by = H - Theme.Px(56), bh = Theme.Px(40);
            chkAuto.SetBounds(pad, by - Theme.Px(38), Theme.Px(480), Theme.Px(28));
            btnInstall.SetBounds(pad, by, Theme.Px(210), bh);
            btnCheck.SetBounds(pad + Theme.Px(220), by, Theme.Px(120), bh);
            btnGit.SetBounds(pad + Theme.Px(350), by, Theme.Px(150), bh);
            btnCopy.SetBounds(pad + Theme.Px(510), by, Theme.Px(140), bh);
            btnSnooze.SetBounds(W - pad - Theme.Px(150), by, Theme.Px(150), bh);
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
            lbVersions.RefreshItems();
            if (lbVersions.Items.Count > 0)
            {
                int pick = 0;
                if (info.HasUpdate && info.Latest != null) { int i = view.IndexOf(info.Latest); if (i >= 0) pick = i; }
                else { SemVer cur = Updater.CurrentSemVer(); int i = view.FindIndex(r => r.ParsedVer != null && r.ParsedVer.CompareTo(cur) == 0); if (i >= 0) pick = i; }
                lbVersions.SelectedIndex = -1;   // força o redesenho das notas mesmo que o índice seja o mesmo de antes
                lbVersions.SelectedIndex = pick;
            }
            else { rtNotes.Text = "Nenhuma release carregada."; }
        }

        void DrawVersion(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= view.Count) return;
            ReleaseItem r = view[e.Index]; Graphics g = e.Graphics; Rectangle b = e.Bounds;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            bool sel = (e.State & DrawItemState.Selected) != 0, hot = (e.State & DrawItemState.HotLight) != 0;
            SemVer cur = Updater.CurrentSemVer(), v = r.ParsedVer;
            bool installed = v != null && v.CompareTo(cur) == 0;
            bool isNew = info.HasUpdate && info.Latest != null && object.ReferenceEquals(r, info.Latest);
            using (SolidBrush bg = new SolidBrush(sel || hot ? Theme.Hover : Theme.Panel)) g.FillRectangle(bg, b);
            if (sel) using (SolidBrush ac = new SolidBrush(Theme.Accent)) g.FillRectangle(ac, b.X, b.Y + 8, 3, b.Height - 16);
            using (Pen p = new Pen(Theme.Border)) g.DrawLine(p, b.X + 14, b.Bottom - 1, b.Right - 14, b.Bottom - 1);

            // selos primeiro, para o título saber quanto espaço sobra
            List<KeyValuePair<string, Color>> pills = new List<KeyValuePair<string, Color>>();
            if (isNew) pills.Add(new KeyValuePair<string, Color>("NOVA", Theme.Green));
            else if (installed) pills.Add(new KeyValuePair<string, Color>("INSTALADA", Theme.Accent));
            if (r.IsPrerelease) pills.Add(new KeyValuePair<string, Color>("BETA", Theme.Amber));
            int x = b.Right - 14;
            Font pf = Theme.F(7.6f, FontStyle.Bold);   // fonte em cache do Theme: NUNCA descartar com using
            foreach (KeyValuePair<string, Color> pl in pills)
            {
                SizeF sz = g.MeasureString(pl.Key, pf); int w = (int)sz.Width + 14;
                Rectangle pr = new Rectangle(x - w, b.Y + Theme.Px(10), w, Theme.Px(19)); x -= w + 4;
                Theme.FillRound(g, pr, 9, Color.FromArgb(40, pl.Value), Color.FromArgb(120, pl.Value));
                Theme.Draw(g, pl.Key, pf, pl.Value, pr, StringAlignment.Center, StringAlignment.Center);
            }

            Rectangle t1 = new Rectangle(b.X + 16, b.Y + Theme.Px(7), Math.Max(40, x - b.X - 22), Theme.Px(24));
            Rectangle t2 = new Rectangle(b.X + 16, b.Y + Theme.Px(32), b.Width - 30, Theme.Px(19));
            Theme.Draw(g, "v" + r.VersionStr, Theme.F(11f, FontStyle.Bold), Theme.Text, t1, StringAlignment.Near, StringAlignment.Center);
            string sub = r.PublishedAt == DateTime.MinValue ? (r.Assets.Count == 0 ? "notas locais" : "") : r.PublishedAt.ToString("dd/MM/yyyy");
            if (r.Assets.Count > 0 && r.ExeSize > 0) sub += (sub != "" ? "  ·  " : "") + Fmt.Size(r.ExeSize);
            Theme.Draw(g, sub, Theme.F(9f, FontStyle.Regular), Theme.Muted, t2, StringAlignment.Near, StringAlignment.Center);
        }

        void ShowSelectedRelease()
        {
            ReleaseItem r = Selected();
            btnCopy.Text = "Copiar notas";
            if (r == null) return;
            btnGit.Enabled = !string.IsNullOrEmpty(r.PageUrl) || r.Assets.Count == 0;
            rtNotes.SuspendLayout();
            rtNotes.Clear();
            AppendLine("Versão " + r.VersionStr + (r.IsPrerelease ? "  ·  pré-lançamento / teste" : "  ·  estável"), Theme.F(15f, FontStyle.Bold), Theme.Text, 5);
            List<string> meta = new List<string>();
            if (!string.IsNullOrEmpty(r.Title) && r.Title != "WinFolderCleaner " + r.VersionStr) meta.Add(r.Title);
            if (r.PublishedAt != DateTime.MinValue) meta.Add("Publicada em " + r.PublishedAt.ToString("dd/MM/yyyy HH:mm"));
            if (r.Assets.Count > 0) meta.Add(string.Join(", ", r.Assets.Select(a => a.Name + " (" + Fmt.Size(a.Size) + ")").ToArray()));
            if (meta.Count > 0) AppendLine(string.Join("  ·  ", meta.ToArray()), Theme.F(9.4f, FontStyle.Regular), Theme.Muted, 12);
            RenderMarkdown(string.IsNullOrEmpty(r.Notes) ? "Sem notas publicadas nesta release." : r.Notes);
            rtNotes.SelectionStart = 0; rtNotes.SelectionLength = 0;
            rtNotes.ResumeLayout();
            notes.ScrollToTop();
        }

        void AppendLine(string text, Font f, Color c, int spaceAfter)
        {
            rtNotes.SelectionStart = rtNotes.TextLength; rtNotes.SelectionLength = 0;
            rtNotes.SelectionFont = f; rtNotes.SelectionColor = c; rtNotes.SelectionBullet = false; rtNotes.SelectionIndent = 0;
            rtNotes.AppendText(text + "\n");
            if (spaceAfter > 0) { rtNotes.SelectionFont = Theme.F(spaceAfter, FontStyle.Regular); rtNotes.AppendText("\n"); }
        }

        // Markdown simples: ## título, - item, **negrito**, `código`. Tudo o mais vira parágrafo.
        // v4: corpo em 10,4 pt, títulos de seção em 12,5 pt e um respiro antes de cada título.
        void RenderMarkdown(string md)
        {
            string[] lines = md.Replace("\r\n", "\n").Split('\n');
            Font body = Theme.F(10.4f, FontStyle.Regular), bold = Theme.F(10.4f, FontStyle.Bold), mono = Theme.Mono(10f);
            bool first = true;
            foreach (string raw in lines)
            {
                string line = raw.TrimEnd();
                if (line.Trim() == "") { continue; }   // o espaçamento vem dos títulos e dos itens, não de linhas em branco soltas
                Match h = Regex.Match(line, @"^\s*#{1,4}\s+(.*)$");
                if (h.Success)
                {
                    if (!first) AppendLine("", Theme.F(7f, FontStyle.Regular), Theme.Text, 0);
                    AppendLine(h.Groups[1].Value.Trim(), Theme.F(12.5f, FontStyle.Bold), Theme.Accent, 4);
                    first = false; continue;
                }
                first = false;
                string text = line; string prefix = "";
                Match li = Regex.Match(line, @"^\s*[-*+]\s+(.*)$");
                if (li.Success) { text = li.Groups[1].Value; prefix = "•  "; }
                rtNotes.SelectionStart = rtNotes.TextLength; rtNotes.SelectionLength = 0;
                rtNotes.SelectionIndent = prefix != "" ? 16 : 0; rtNotes.SelectionHangingIndent = prefix != "" ? 16 : 0;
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
                rtNotes.SelectionFont = Theme.F(prefix != "" ? 4f : 6f, FontStyle.Regular); rtNotes.AppendText("\n");   // respiro entre itens e parágrafos
            }
            rtNotes.SelectionIndent = 0; rtNotes.SelectionHangingIndent = 0;
        }
    }
}

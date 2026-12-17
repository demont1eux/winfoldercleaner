using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Central de Atualizações e Changelog do Launcher:
    // Canal Estável vs Canal de Testes (Beta/RC), histórico de versões e notas organizadas.
    public class UpdateDialog : Form
    {
        UpdateInfo info;
        readonly ComboBox cbChannel;
        readonly ListBox lbVersions;
        readonly TextBox tbNotes;
        readonly Label lblStatus, lblMeta;
        readonly FlatBtn btnInstall, btnCheck, btnSnooze;
        public ReleaseItem SelectedToInstall;

        public UpdateDialog(UpdateInfo initialInfo)
        {
            info = initialInfo ?? new UpdateInfo { CurrentVersion = Updater.CurrentVersion(), Channel = Updater.GetChannel() };
            Text = "Atualizações & Changelog — WinFolderCleaner";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            ClientSize = new Size(Theme.Px(740), Theme.Px(520));
            BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.F(9.5f, FontStyle.Regular);
            HandleCreated += delegate { Theme.DarkTitle(this); };

            int pad = Theme.Px(18);
            Label h = new Label { Text = "Central de Atualizações (GitHub Releases)", Font = Theme.F(13f, FontStyle.Bold), ForeColor = Theme.Text, AutoSize = false };
            h.SetBounds(pad, Theme.Px(14), Theme.Px(440), Theme.Px(26)); Controls.Add(h);

            Label lCh = new Label { Text = "Canal:", ForeColor = Theme.Muted, AutoSize = false, TextAlign = ContentAlignment.MiddleRight };
            lCh.SetBounds(Theme.Px(460), Theme.Px(16), Theme.Px(54), Theme.Px(24)); Controls.Add(lCh);

            cbChannel = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Theme.Panel2, ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat };
            cbChannel.Items.AddRange(new object[] { "Canal Estável", "Canal de Testes (Beta / RC)" });
            cbChannel.SelectedIndex = info.Channel == UpdateChannel.Beta ? 1 : 0;
            cbChannel.SetBounds(Theme.Px(520), Theme.Px(16), Theme.Px(202), Theme.Px(26));
            cbChannel.SelectedIndexChanged += delegate
            {
                Updater.SetChannel(cbChannel.SelectedIndex == 1 ? UpdateChannel.Beta : UpdateChannel.Stable);
                RefreshFromGitHub();
            };
            Controls.Add(cbChannel);

            lblStatus = new Label { Font = Theme.F(9.8f, FontStyle.Bold), ForeColor = Theme.Accent, AutoSize = false };
            lblStatus.SetBounds(pad, Theme.Px(46), Theme.Px(704), Theme.Px(22)); Controls.Add(lblStatus);

            lblMeta = new Label { Font = Theme.F(8.6f, FontStyle.Regular), ForeColor = Theme.Muted, AutoSize = false };
            lblMeta.SetBounds(pad, Theme.Px(70), Theme.Px(704), Theme.Px(20)); Controls.Add(lblMeta);

            Label lVer = new Label { Text = "VERSÕES DISPONÍVEIS", Font = Theme.F(8f, FontStyle.Bold), ForeColor = Theme.Muted, AutoSize = false };
            lVer.SetBounds(pad, Theme.Px(98), Theme.Px(220), Theme.Px(18)); Controls.Add(lVer);

            lbVersions = new ListBox { BackColor = Theme.Panel, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false };
            lbVersions.SetBounds(pad, Theme.Px(118), Theme.Px(220), Theme.Px(332));
            lbVersions.SelectedIndexChanged += delegate { ShowSelectedRelease(); };
            Controls.Add(lbVersions);

            Label lNot = new Label { Text = "NOVIDADES, MELHORIAS E CORREÇÕES", Font = Theme.F(8f, FontStyle.Bold), ForeColor = Theme.Muted, AutoSize = false };
            lNot.SetBounds(Theme.Px(250), Theme.Px(98), Theme.Px(472), Theme.Px(18)); Controls.Add(lNot);

            tbNotes = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Theme.Panel, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = Theme.F(9.2f, FontStyle.Regular) };
            tbNotes.SetBounds(Theme.Px(250), Theme.Px(118), Theme.Px(472), Theme.Px(332));
            Controls.Add(tbNotes);

            btnInstall = new FlatBtn("Atualizar agora", 4, Ico.Sparkle);
            btnInstall.SetBounds(pad, Theme.Px(466), Theme.Px(170), Theme.Px(36));
            btnInstall.Click += delegate
            {
                ReleaseItem rel = info.Latest;
                if (rel == null || !info.HasUpdate) return;
                if (string.IsNullOrEmpty(rel.ExeUrl))
                {
                    if (!string.IsNullOrEmpty(rel.PageUrl))
                        try { Process.Start(new ProcessStartInfo(rel.PageUrl) { UseShellExecute = true }); } catch { }
                    return;
                }
                SelectedToInstall = rel;
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(btnInstall);

            btnCheck = new FlatBtn("Verificar agora", 0, Ico.Refresh);
            btnCheck.SetBounds(Theme.Px(198), Theme.Px(466), Theme.Px(150), Theme.Px(36));
            btnCheck.Click += delegate { RefreshFromGitHub(); };
            Controls.Add(btnCheck);

            btnSnooze = new FlatBtn("Lembrar depois", 0, 0);
            btnSnooze.SetBounds(Theme.Px(572), Theme.Px(466), Theme.Px(150), Theme.Px(36));
            btnSnooze.Click += delegate { Updater.Snooze24h(); Close(); };
            Controls.Add(btnSnooze);

            Populate();
        }

        void RefreshFromGitHub()
        {
            btnCheck.Enabled = false;
            lblStatus.Text = "Consultando releases no GitHub (" + (cbChannel.SelectedIndex == 1 ? "Testes/Beta" : "Estável") + ")...";
            lblStatus.ForeColor = Theme.Accent;
            Updater.CheckAsync(true, delegate(UpdateInfo res)
            {
                Work.Post(this, delegate
                {
                    if (IsDisposed) return;
                    btnCheck.Enabled = true;
                    info = res;
                    Populate();
                });
            });
        }

        void Populate()
        {
            if (info.Offline)
            {
                lblStatus.Text = info.Error != "" ? info.Error : "Sem conexão com a internet.";
                lblStatus.ForeColor = Theme.Amber;
                lblMeta.Text = "Versão instalada: v" + info.CurrentVersion + " · Modo offline (exibindo histórico em cache, se disponível).";
                btnInstall.Enabled = false;
            }
            else if (info.HasUpdate && info.Latest != null)
            {
                string tipo = info.Latest.IsPrerelease ? "Pré-lançamento (Beta/RC)" : "Versão Estável";
                lblStatus.Text = "Nova atualização disponível: v" + info.Latest.VersionStr + " (" + tipo + ")";
                lblStatus.ForeColor = Theme.Green;
                lblMeta.Text = "Instalada: v" + info.CurrentVersion + "  ->  Nova: v" + info.Latest.VersionStr +
                    "  ·  Publicado em: " + (info.Latest.PublishedAt == DateTime.MinValue ? "—" : info.Latest.PublishedAt.ToString("dd/MM/yyyy HH:mm")) +
                    (info.Latest.ExeSize > 0 ? "  ·  Arquivo: " + Fmt.Size(info.Latest.ExeSize) : "");
                btnInstall.Enabled = true;
                btnInstall.Text = "Atualizar para v" + info.Latest.VersionStr;
            }
            else
            {
                lblStatus.Text = "Você já está na versão mais recente para este canal (v" + info.CurrentVersion + ").";
                lblStatus.ForeColor = Theme.Text;
                lblMeta.Text = "Canal ativo: " + (info.Channel == UpdateChannel.Beta ? "Testes (Beta/RC)" : "Estável");
                btnInstall.Enabled = false;
                btnInstall.Text = "Atualizado";
            }

            lbVersions.Items.Clear();
            foreach (ReleaseItem r in info.AllReleases)
            {
                string tag = "v" + r.VersionStr + (r.IsPrerelease ? " [Beta/RC]" : " [Estável]");
                lbVersions.Items.Add(tag);
            }
            if (lbVersions.Items.Count > 0) lbVersions.SelectedIndex = 0;
            else tbNotes.Text = "Nenhuma release carregada.";
        }

        void ShowSelectedRelease()
        {
            int idx = lbVersions.SelectedIndex;
            if (idx < 0 || idx >= info.AllReleases.Count) return;
            ReleaseItem r = info.AllReleases[idx];
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Versão: v" + r.VersionStr + (r.IsPrerelease ? "  [Pré-lançamento / Teste]" : "  [Estável]"));
            if (!string.IsNullOrEmpty(r.Title)) sb.AppendLine("Título: " + r.Title);
            if (r.PublishedAt != DateTime.MinValue) sb.AppendLine("Data: " + r.PublishedAt.ToString("dd/MM/yyyy HH:mm"));
            if (r.Assets.Count > 0)
            {
                sb.Append("Arquivos: ");
                sb.AppendLine(string.Join(", ", r.Assets.Select(a => a.Name + " (" + Fmt.Size(a.Size) + ")").ToArray()));
            }
            sb.AppendLine(new string('─', 48));
            sb.AppendLine(string.IsNullOrEmpty(r.Notes) ? "Sem notas publicadas nesta release." : r.Notes.Replace("\n", "\r\n"));
            tbNotes.Text = sb.ToString();
        }
    }
}

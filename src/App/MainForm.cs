using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    public class MainForm : Form
    {
        readonly Panel nav = new Panel(); readonly ProgressPanel progress = new ProgressPanel();
        readonly FlatBtn[] tabs; readonly ListPage[] pages; readonly bool[] started = new bool[12];
        readonly DateTime[] lastRefresh = new DateTime[12];
        readonly FolderPage folders, scanner;
        readonly CleanPage clean = new CleanPage();
        readonly StartupPage startup = new StartupPage();
        readonly GpuPage gpu = new GpuPage();
        readonly ProcPage procs = new ProcPage();
        readonly PcInfoPage pc = new PcInfoPage();
        readonly OptPage opt = new OptPage();
        readonly PerfPage perf = new PerfPage();
        readonly HudPage hud = new HudPage();
        readonly HealthPage health = new HealthPage();
        readonly HistoryPage history = new HistoryPage();
        readonly FlatBtn btnUpdate;
        UpdateInfo latestUpdate;
        string[] initial;

        public MainForm(string[] initialRoots, int tab)
        {
            string ver = Updater.CurrentVersion();
            Text = "WinFolderCleaner v" + ver;
            BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.F(9.5f, FontStyle.Regular);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Theme.Px(1340), Theme.Px(800));
            MinimumSize = new Size(Theme.Px(1180), Theme.Px(640));
            initial = initialRoots;

            folders = new FolderPage(this, false); scanner = new FolderPage(this, true);
            pages = new ListPage[] { folders, scanner, clean, startup, gpu, procs, pc, opt, perf, hud, health, history };

            nav.BackColor = Theme.Panel; nav.Dock = DockStyle.Top; nav.Height = Theme.Px(54);
            nav.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (Pen p = new Pen(Theme.Border)) pe.Graphics.DrawLine(p, 0, nav.Height - 1, nav.Width, nav.Height - 1);
            };

            PictureBox pic = new PictureBox(); pic.BackColor = Theme.Panel; pic.SizeMode = PictureBoxSizeMode.StretchImage;
            pic.SetBounds(Theme.Px(12), Theme.Px(16), Theme.Px(20), Theme.Px(20));
            try { if (Icon != null) pic.Image = Icon.ToBitmap(); } catch { }
            nav.Controls.Add(pic);

            Label logo = new Label();
            logo.Text = "WinFolderCleaner";
            logo.Font = Theme.F(11f, FontStyle.Bold); logo.ForeColor = Theme.Text; logo.BackColor = Theme.Panel;
            logo.SetBounds(Theme.Px(38), 0, Theme.Px(132), Theme.Px(53));
            logo.TextAlign = ContentAlignment.MiddleLeft;
            nav.Controls.Add(logo);

            Label verLbl = new Label();
            verLbl.Text = "v" + ver;
            verLbl.Font = Theme.F(8f, FontStyle.Bold); verLbl.ForeColor = Theme.Accent; verLbl.BackColor = Theme.Panel;
            verLbl.SetBounds(Theme.Px(170), Theme.Px(1), Theme.Px(44), Theme.Px(52));
            verLbl.TextAlign = ContentAlignment.MiddleLeft;
            nav.Controls.Add(verLbl);

            string[] names = new string[] { "Pastas", "Scanner", "Limpeza", "Inicialização", "GPU", "Processos", "Meu PC", "Otimização", "Desempenho", "HUD", "Saúde", "Histórico" };
            int[] icons = new int[] { Ico.Folder, Ico.Search, Ico.Sparkle, Ico.Power, Ico.Chip, Ico.Activity, Ico.Monitor, Ico.Sparkle, Ico.Activity, Ico.Monitor, Ico.Shield, Ico.Sort };
            tabs = new FlatBtn[names.Length];
            tabNatural = new int[names.Length];
            tabIcons = icons;
            int x = Theme.Px(216);
            for (int i = 0; i < names.Length; i++)
            {
                int k = i;
                FlatBtn b = new FlatBtn(names[i], 5, icons[i]);
                b.Font = Theme.F(8.6f, FontStyle.Regular);
                b.Height = Theme.Px(38);
                b.Width = Math.Max(Theme.Px(64), b.Measure() - Theme.Px(9));
                b.Location = new Point(x, Theme.Px(8));
                x += b.Width + Theme.Px(2);
                b.Click += delegate { ShowTab(k); };
                tabs[i] = b;
                tabNatural[i] = b.Width;
                nav.Controls.Add(b);
            }

            btnUpdate = new FlatBtn("Atualizações", 0, Ico.Refresh);
            btnUpdate.Font = Theme.F(8.3f, FontStyle.Regular);
            btnUpdate.Height = Theme.Px(30);
            btnUpdate.Width = Theme.Px(104);
            btnUpdate.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnUpdate.Location = new Point(ClientSize.Width - btnUpdate.Width - Theme.Px(10), Theme.Px(12));
            btnUpdate.Tip = "Central de Atualizações e Changelog (GitHub)";
            btnUpdate.Click += delegate { OpenUpdateCenter(); };
            nav.Controls.Add(btnUpdate);
            nav.Resize += delegate { LayoutTabs(); };
            LayoutTabs();

            foreach (ListPage p in pages) { p.Dock = DockStyle.Fill; p.Visible = false; Controls.Add(p); }
            progress.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            progress.SetBounds(0, 0, ClientSize.Width, ClientSize.Height);
            Controls.Add(progress);
            Controls.Add(nav);
            HandleCreated += delegate { Theme.DarkTitle(this); };
            Shown += delegate
            {
                ShowTab(tab);
                CheckUpdatesSilently();
            };
            FormClosing += delegate(object sender, FormClosingEventArgs ev)
            {
                if (ProgressPanel.Working && MessageBox.Show(this, "Ainda há uma operação em andamento. Sair agora pode deixá-la pela metade.\n\nSair mesmo assim?", "WinFolderCleaner", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) ev.Cancel = true;
            };
        }

        void CheckUpdatesSilently()
        {
            Updater.CheckAsync(false, delegate(UpdateInfo info)
            {
                Work.Post(this, delegate
                {
                    latestUpdate = info;
                    if (info != null && info.HasUpdate && info.Latest != null && !Updater.IsSnoozed())
                    {
                        btnUpdate.Text = "Nova v" + info.Latest.VersionStr;
                        btnUpdate.Style = 4;
                        btnUpdate.Width = Math.Max(Theme.Px(104), btnUpdate.Measure());
                        btnUpdate.Location = new Point(ClientSize.Width - btnUpdate.Width - Theme.Px(10), Theme.Px(12));
                        btnUpdate.Invalidate();
                    }
                });
            });
        }

        void OpenUpdateCenter()
        {
            if (latestUpdate == null)
            {
                btnUpdate.Enabled = false;
                btnUpdate.Text = "Buscando...";
                Updater.CheckAsync(true, delegate(UpdateInfo info)
                {
                    Work.Post(this, delegate
                    {
                        btnUpdate.Enabled = true;
                        btnUpdate.Text = "Atualizações";
                        latestUpdate = info;
                        ShowUpdateDialog(info);
                    });
                });
            }
            else
            {
                ShowUpdateDialog(latestUpdate);
            }
        }

        void ShowUpdateDialog(UpdateInfo info)
        {
            using (UpdateDialog dlg = new UpdateDialog(info))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.SelectedToInstall != null)
                {
                    ReleaseItem rel = dlg.SelectedToInstall;
                    bool restart = false;
                    Op op = new Op { Title = "Atualizando WinFolderCleaner", Cancellable = true };
                    ProgressPanel.Go(op, delegate(Op o)
                    {
                        string res = Updater.DownloadAndInstall(rel, o);
                        if (res == "::RESTART::") restart = true;
                        else if (res != null) o.Error = res;
                    }, delegate
                    {
                        if (restart) Application.Exit();
                    });
                }
            }
        }

        int[] tabNatural, tabIcons;

        // As 12 abas não cabiam na largura mínima (a última ficava cortada por baixo do botão Atualizações):
        // quando falta espaço, todas encolhem juntas (e a fonte diminui um pouco) em vez de estourar.
        void LayoutTabs()
        {
            if (tabs == null || tabNatural == null || btnUpdate == null) return;
            int x0 = Theme.Px(216), gap = Theme.Px(2);
            int avail = nav.Width - x0 - btnUpdate.Width - Theme.Px(24);
            int sum = 0; foreach (int w in tabNatural) sum += w + gap;
            bool icons = sum <= avail;                       // sem espaço: tira os ícones antes de apertar o texto
            int[] widths = new int[tabs.Length];
            for (int i = 0; i < tabs.Length; i++)
            {
                tabs[i].Font = Theme.F(8.6f, FontStyle.Regular);
                tabs[i].BtnIcon = icons ? tabIcons[i] : 0;
                widths[i] = icons ? tabNatural[i] : Math.Max(Theme.Px(48), tabs[i].Measure() - Theme.Px(9));
            }
            int tot = 0; foreach (int w in widths) tot += w + gap;
            if (tot > avail && avail > 0)
            {
                double scale = (double)avail / tot;
                for (int i = 0; i < tabs.Length; i++) { tabs[i].Font = Theme.F(8.0f, FontStyle.Regular); widths[i] = Math.Max(Theme.Px(44), (int)(Math.Max(Theme.Px(48), tabs[i].Measure() - Theme.Px(9)) * Math.Min(1.0, scale * 1.05))); }
            }
            int x = x0;
            for (int i = 0; i < tabs.Length; i++)
            {
                tabs[i].Width = widths[i];
                tabs[i].Location = new Point(x, Theme.Px(8));
                tabs[i].Invalidate();
                x += widths[i] + gap;
            }
        }

        public void ShowTab(int i)
        {
            if (i < 0 || i >= pages.Length) i = 0;
            for (int k = 0; k < pages.Length; k++) { pages[k].Visible = k == i; tabs[k].Active = k == i; tabs[k].Invalidate(); }
            pages[i].DoLayout();
            bool first = !started[i];
            started[i] = true;
            bool stale = (DateTime.Now - lastRefresh[i]).TotalSeconds > 10;
            if (first || stale) lastRefresh[i] = DateTime.Now;
            switch (i)
            {
                case 0: if (first) folders.StartScan(initial != null && initial.Length > 0 ? initial : (Scanner.AppDataRoots().Length > 0 ? Scanner.AppDataRoots() : new string[] { Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) }), null, false); break;
                case 1: if (first) scanner.Begin(); break;
                case 2: if (first || stale) clean.Load(); break;
                case 3: if (first || stale) startup.Load(); break;
                case 4: if (first || stale) gpu.Load(); break;
                case 5: if (first) procs.Begin(); else procs.RefreshAsync(); break;
                case 6: if (first) pc.Load(); break;
                case 7: if (first) opt.Load(); break;
                case 8: if (first || stale) perf.Load(); break;
                case 9: if (first) hud.Load(); break;
                case 10: if (first) health.Load(); break;
                case 11: if (first || stale) history.Load(); break;
            }
        }

        public void OpenFolder(Entry e)
        {
            started[0] = true; ShowTab(0); folders.StartScan(new string[] { e.Path }, e, true);
        }
    }
}

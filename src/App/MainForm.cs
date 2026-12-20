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
        readonly Panel sidebar = new Panel(); readonly ProgressPanel progress = new ProgressPanel();
        readonly SidebarNavBtn[] tabs = new SidebarNavBtn[16]; readonly ListPage[] pages; readonly bool[] started = new bool[16];
        readonly DateTime[] lastRefresh = new DateTime[16];
        readonly FolderPage folders, scanner;
        readonly CleanPage clean = new CleanPage();
        readonly StartupPage startup = new StartupPage();
        readonly GpuPage gpu = new GpuPage();
        readonly ProcPage procs = new ProcPage();
        readonly ConnPage conn = new ConnPage();
        readonly PcInfoPage pc = new PcInfoPage();
        readonly OptPage opt = new OptPage();
        readonly PerfPage perf = new PerfPage();
        readonly HudPage hud = new HudPage();
        readonly HealthPage health = new HealthPage();
        readonly HistoryPage history = new HistoryPage();
        readonly StorageMapPage storage = new StorageMapPage();
        readonly HomePage home = new HomePage();
        readonly DiskHealthPage disks = new DiskHealthPage();
        readonly FlatBtn btnUpdate, btnTheme;
        readonly PictureBox pic = new PictureBox();
        UpdateInfo latestUpdate;
        string[] initial;

        public MainForm(string[] initialRoots, int tab)
        {
            string ver = Updater.CurrentVersion();
            Text = "WinFolderCleaner v" + ver;
            BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.F(9.5f, FontStyle.Regular);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Theme.Px(1400), Theme.Px(840));
            MinimumSize = new Size(Theme.Px(1180), Theme.Px(800));
            initial = initialRoots;

            folders = new FolderPage(this, false); scanner = new FolderPage(this, true);
            pages = new ListPage[] { folders, scanner, clean, startup, gpu, procs, pc, opt, perf, hud, health, history, storage, conn, disks, home };
            home.Go = delegate(int t) { ShowTab(t); };
            disks.OpenMap = delegate(string root) { ShowTab(12); storage.ScanDir(root, true); };

            int sideW = Theme.Px(244);
            sidebar.BackColor = Theme.Panel; sidebar.Tag = "panel"; sidebar.Dock = DockStyle.Left; sidebar.Width = sideW;
            sidebar.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (Pen p = new Pen(Theme.Border))
                {
                    pe.Graphics.DrawLine(p, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
                    pe.Graphics.DrawLine(p, Theme.Px(14), Theme.Px(66), sidebar.Width - Theme.Px(15), Theme.Px(66));
                    pe.Graphics.DrawLine(p, Theme.Px(14), sidebar.Height - Theme.Px(96), sidebar.Width - Theme.Px(15), sidebar.Height - Theme.Px(96));
                }
            };

            pic.BackColor = Theme.Panel; pic.SizeMode = PictureBoxSizeMode.StretchImage;
            pic.SetBounds(Theme.Px(16), Theme.Px(18), Theme.Px(26), Theme.Px(26));
            try { if (Icon != null) pic.Image = Icon.ToBitmap(); } catch { }
            sidebar.Controls.Add(pic);

            Label logo = new Label();
            logo.Text = "WinFolderCleaner";
            logo.Font = Theme.FSU(11f); logo.ForeColor = Theme.Text; logo.BackColor = Theme.Panel;
            logo.SetBounds(Theme.Px(48), Theme.Px(12), sideW - Theme.Px(54), Theme.Px(22));
            logo.TextAlign = ContentAlignment.MiddleLeft;
            sidebar.Controls.Add(logo);

            Label verLbl = new Label();
            verLbl.Text = "Versão " + ver; verLbl.Tag = "accent";
            verLbl.Font = Theme.F(8.0f, FontStyle.Regular); verLbl.ForeColor = Theme.Accent; verLbl.BackColor = Theme.Panel;
            verLbl.SetBounds(Theme.Px(48), Theme.Px(33), sideW - Theme.Px(54), Theme.Px(18));
            verLbl.TextAlign = ContentAlignment.MiddleLeft;
            sidebar.Controls.Add(verLbl);

            int y = Theme.Px(72);
            y = AddNavGroup(null, y, sideW, new NavSpec(15, "Início", Ico.Gauge, "Resumo simples do seu PC, limpeza recomendada e espaço em disco"));
            y = AddNavGroup("LIMPEZA & DISCO", y, sideW,
                new NavSpec(1, "Scanner", Ico.Search, "O que mais pesa no PC e está parado"),
                new NavSpec(0, "Pastas", Ico.Folder, "Explorar e analisar qualquer pasta"),
                new NavSpec(12, "Armazenamento", Ico.Layers, "Espaço dos discos e das pastas, com aviso do que consome muito"),
                new NavSpec(14, "Discos", Ico.Chip, "Saúde S.M.A.R.T. e espaço de cada disco e unidade"),
                new NavSpec(2, "Limpeza", Ico.Sparkle, "Lixeira, temporários e cache de shaders"));
            y = AddNavGroup("SISTEMA & SAÚDE", y, sideW,
                new NavSpec(10, "Saúde", Ico.Gauge, "Diagnóstico inteligente e nota de saúde (0–100)"),
                new NavSpec(6, "Meu PC", Ico.Monitor, "Hardware, discos e sistema"),
                new NavSpec(3, "Inicialização", Ico.Power, "Programas que abrem com o Windows"),
                new NavSpec(5, "Processos", Ico.Activity, "Apps em execução, prioridade e modo eficiência"),
                new NavSpec(13, "Conexões", Ico.Export, "Portas abertas e quem está usando a rede"));
            y = AddNavGroup("DESEMPENHO & JOGOS", y, sideW,
                new NavSpec(7, "Otimização", Ico.Sliders, "Ajustes rápidos, Modo Gamer, rede e drivers"),
                new NavSpec(8, "Desempenho", Ico.Chip, "Monitor ao vivo, benchmarks e histórico"),
                new NavSpec(4, "GPU", Ico.Layers, "Placa de vídeo, VRAM e sensores"),
                new NavSpec(9, "HUD", Ico.Monitor, "Editor de overlay de FPS e métricas"));
            AddNavGroup("REGISTRO", y, sideW,
                new NavSpec(11, "Histórico", Ico.History, "Registro de limpezas e ações"));

            btnTheme = new FlatBtn("Tema: " + Theme.ModeName(Theme.CurrentMode), 0, Ico.Monitor);
            btnTheme.Dropdown = true;
            btnTheme.Font = Theme.F(8.6f, FontStyle.Regular);
            btnTheme.Height = Theme.Px(32);
            btnTheme.Width = sideW - Theme.Px(28);
            btnTheme.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            btnTheme.Location = new Point(Theme.Px(14), sidebar.Height - Theme.Px(86));
            btnTheme.Tip = "Trocar tema visual (8 temas), cor de destaque (9 cores) e tamanho do texto";
            btnTheme.Click += delegate { ShowThemeMenu(); };
            sidebar.Controls.Add(btnTheme);

            btnUpdate = new FlatBtn("Atualizações", 0, Ico.Refresh);
            btnUpdate.Font = Theme.F(8.6f, FontStyle.Regular);
            btnUpdate.Height = Theme.Px(32);
            btnUpdate.Width = sideW - Theme.Px(28);
            btnUpdate.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            btnUpdate.Location = new Point(Theme.Px(14), sidebar.Height - Theme.Px(46));
            btnUpdate.Tip = "Central de Atualizações e Changelog (GitHub)";
            btnUpdate.Click += delegate { OpenUpdateCenter(); };
            sidebar.Controls.Add(btnUpdate);

            foreach (ListPage p in pages) { p.Dock = DockStyle.Fill; p.Visible = false; Controls.Add(p); }
            progress.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            progress.SetBounds(0, 0, ClientSize.Width, ClientSize.Height);
            Controls.Add(progress);
            Controls.Add(sidebar);
            HandleCreated += delegate { Theme.DarkTitle(this); };
            Shown += delegate
            {
                ShowTab(tab);
                CheckUpdatesSilently();
            };
            // v3.1: minimizada = timers de tela parados e memória recolhida
            Resize += delegate { Activity.Set(WindowState != FormWindowState.Minimized); };
            VisibleChanged += delegate { Activity.Set(Visible && WindowState != FormWindowState.Minimized); };
            Microsoft.Win32.UserPreferenceChangedEventHandler prefHandler = delegate
            {
                if (Theme.CurrentMode != ThemeMode.Auto) return;
                Work.Post(this, delegate { Theme.Apply(ThemeMode.Auto, Theme.CurrentAccent, false); ApplyThemeNow(); });
            };
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += prefHandler;
            FormClosed += delegate { Microsoft.Win32.SystemEvents.UserPreferenceChanged -= prefHandler; };
            FormClosing += delegate(object sender, FormClosingEventArgs ev)
            {
                if (ProgressPanel.Working && MessageBox.Show(this, "Ainda há uma operação em andamento. Sair agora pode deixá-la pela metade.\n\nSair mesmo assim?", "WinFolderCleaner", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) ev.Cancel = true;
            };
        }

        class NavSpec
        {
            public readonly int Tab, Icon; public readonly string Name, Tip;
            public NavSpec(int tab, string name, int icon, string tip) { Tab = tab; Name = name; Icon = icon; Tip = tip; }
        }

        int AddNavGroup(string heading, int y, int sideW, params NavSpec[] items)
        {
            if (heading != null)
            {
                Label h = new Label();
                h.UseMnemonic = false;   // "Limpeza & disco": o & não pode virar tecla de atalho
                h.Text = Theme.Sentence(heading);
                h.Tag = "muted";
                h.Font = Theme.FSU(8.6f);
                h.ForeColor = Theme.Muted;
                h.BackColor = Theme.Panel;
                h.SetBounds(Theme.Px(16), y, sideW - Theme.Px(28), Theme.Px(16));
                h.TextAlign = ContentAlignment.MiddleLeft;
                sidebar.Controls.Add(h);
                y += Theme.Px(19);
            }

            foreach (NavSpec it in items)
            {
                int k = it.Tab;
                SidebarNavBtn b = new SidebarNavBtn(it.Name, it.Icon);
                b.Tip = it.Tip;
                b.Height = Theme.Px(28);
                b.SetBounds(Theme.Px(10), y, sideW - Theme.Px(20), Theme.Px(28));
                b.Click += delegate { ShowTab(k); };
                tabs[k] = b;
                sidebar.Controls.Add(b);
                y += Theme.Px(29);
            }
            return y + Theme.Px(8);
        }

        void ShowThemeMenu()
        {
            ContextMenuStrip m = Theme.Menu();
            ThemeMode[] modes = { ThemeMode.Padrao, ThemeMode.Branco, ThemeMode.Preto, ThemeMode.Amoled, ThemeMode.Grafite, ThemeMode.Oceano, ThemeMode.Nord, ThemeMode.Auto };
            foreach (ThemeMode tm in modes)
            {
                ThemeMode mode = tm;
                string lbl = (Theme.CurrentMode == mode ? "✓  " : "     ") + Theme.ModeName(mode) + (mode == ThemeMode.Amoled ? " (#000000)" : (mode == ThemeMode.Auto ? " (segue o Windows)" : ""));
                Theme.Item(m, lbl, delegate
                {
                    Theme.Apply(mode, Theme.CurrentAccent, true);
                    ApplyThemeNow();
                });
            }
            m.Items.Add(new ToolStripSeparator());
            AccentMode[] accents = { AccentMode.Ciano, AccentMode.Azul, AccentMode.Esmeralda, AccentMode.Roxo, AccentMode.Ambar, AccentMode.Coral, AccentMode.Rosa, AccentMode.Lima, AccentMode.Laranja };
            foreach (AccentMode ac in accents)
            {
                AccentMode acc = ac;
                string lbl = (Theme.CurrentAccent == acc ? "✓  " : "     ") + "Cor: " + Theme.AccentName(acc);
                Theme.Item(m, lbl, delegate
                {
                    Theme.Apply(Theme.CurrentMode, acc, true);
                    ApplyThemeNow();
                });
            }
            m.Items.Add(new ToolStripSeparator());
            float[] scales = { 1f, 1.12f, 1.25f };
            foreach (float sc0 in scales)
            {
                float sc = sc0;
                bool on = Math.Abs(Theme.TextScale - sc) < 0.02f;
                Theme.Item(m, (on ? "✓  " : "     ") + "Texto das listas: " + Theme.TextScaleName(sc), delegate
                {
                    Theme.SetTextScale(sc);
                    foreach (ListPage pg in pages) { pg.DoLayout(); pg.Invalidate(true); }
                    ApplyThemeNow();
                });
            }
            m.Show(btnTheme, new Point(0, -m.Height - 2));
        }

        void ApplyThemeNow()
        {
            btnTheme.Text = "Tema: " + Theme.ModeName(Theme.CurrentMode);
            Theme.DarkTitle(this);
            Theme.ApplyRecursive(this);
            pic.BackColor = Theme.Panel;
        }

        void CheckUpdatesSilently()
        {
            if (!Updater.AutoCheckEnabled()) return;
            Updater.CheckAsync(false, delegate(UpdateInfo info)
            {
                Work.Post(this, delegate
                {
                    latestUpdate = info;
                    if (info != null && info.HasUpdate && info.Latest != null && !Updater.IsSnoozed())
                    {
                        btnUpdate.Text = "Nova v" + info.Latest.VersionStr;
                        btnUpdate.Style = 4;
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
                case 12: if (first) storage.Load(); break;
                case 13: if (first) conn.Begin(); else conn.RefreshAsync(); break;
                case 14: if (first || stale) disks.Load(); break;
                case 15: if (first || stale) home.Load(); break;
            }
        }

        public void OpenFolder(Entry e)
        {
            started[0] = true; ShowTab(0); folders.StartScan(new string[] { e.Path }, e, true);
        }
    }
}

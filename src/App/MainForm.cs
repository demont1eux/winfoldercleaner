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
        readonly BufferedPanel sidebar = new BufferedPanel(), navHost = new BufferedPanel();
        readonly DarkScrollBar navScrollBar = new DarkScrollBar { TrackColor = Theme.Panel };
        readonly ProgressPanel progress = new ProgressPanel();
        readonly ToastBar toast = new ToastBar();
        readonly SidebarNavBtn[] tabs = new SidebarNavBtn[18]; readonly ListPage[] pages; readonly bool[] started = new bool[18];
        readonly DateTime[] lastRefresh = new DateTime[18];
        int navTotalH, navScroll;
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
        readonly SettingsPage settings = new SettingsPage();
        readonly UninstallPage uninstall = new UninstallPage();
        readonly SidebarDiskCard diskCard = new SidebarDiskCard();
        readonly Label verLbl = new Label();
        readonly List<Label> navHeadings = new List<Label>();
        readonly List<string> navHeadingKeys = new List<string>();
        readonly List<string> tabOrigNames = new List<string>();
        readonly FlatBtn btnUpdate, btnTheme;
        readonly PictureBox pic = new PictureBox();
        UpdateInfo latestUpdate;
        string[] initial;

        class SidebarDiskCard : Control
        {
            public DriveCard Drive;
            bool hover;
            static readonly ToolTip tt = new ToolTip();
            public SidebarDiskCard()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                Cursor = Cursors.Hand;
                BackColor = Theme.Panel;
                try { tt.SetToolTip(this, "Espaço em tempo real do disco principal. Clique para abrir Armazenamento."); } catch { }
            }
            protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnPaint(PaintEventArgs pe)
            {
                Graphics g = pe.Graphics; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                g.Clear(Parent != null ? Parent.BackColor : Theme.Panel);
                Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
                Theme.FillRound(g, r, Theme.RadiusControl, hover ? Theme.Hover : Theme.Panel2, hover ? Theme.Accent : Theme.Blend(Theme.Border, 190, Theme.Panel));
                int pad = Theme.Px(10);
                if (Drive == null || Drive.Total <= 0)
                {
                    Theme.Draw(g, "Disco Local (C:)", Theme.FSU(8.4f), Theme.Text, new Rectangle(pad, Theme.Px(8), Width - pad * 2, Theme.Px(16)), StringAlignment.Near, StringAlignment.Center);
                    Theme.Draw(g, "Lendo espaço...", Theme.F(8.0f, FontStyle.Regular), Theme.Muted, new Rectangle(pad, Theme.Px(26), Width - pad * 2, Theme.Px(16)), StringAlignment.Near, StringAlignment.Center);
                    return;
                }
                double used = Drive.UsedFraction; Color col = Theme.Level(UsageMath.DiskLevel(used));
                string title = Drive.Letter.TrimEnd('\\');
                Theme.DrawTrim(g, "Disco " + title, Theme.FSU(8.5f), Theme.Text, new Rectangle(pad, Theme.Px(7), Width / 2 - pad, Theme.Px(16)), StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisCharacter);
                Theme.Draw(g, Fmt.Size(Drive.Free) + " livres", Theme.F(8.0f, FontStyle.Regular), col, new Rectangle(Width / 2 - Theme.Px(4), Theme.Px(7), Width / 2 - pad + Theme.Px(4), Theme.Px(16)), StringAlignment.Far, StringAlignment.Center);
                Rectangle tr = new Rectangle(pad, Theme.Px(27), Width - pad * 2, Theme.Px(5));
                Theme.FillRound(g, tr, tr.Height / 2, Theme.Blend(Theme.Text, 18, Theme.Panel2), null);
                Theme.FillRound(g, new Rectangle(tr.X, tr.Y, Math.Max(tr.Height, (int)(tr.Width * Math.Max(0.02, used))), tr.Height), tr.Height / 2, col, null);
                Theme.DrawTrim(g, Fmt.Size(Drive.Total - Drive.Free) + " / " + Fmt.Size(Drive.Total), Theme.F(7.8f, FontStyle.Regular), Theme.Muted, new Rectangle(pad, Theme.Px(36), Width - pad * 2 - Theme.Px(34), Theme.Px(15)), StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisCharacter);
                Theme.Draw(g, (used * 100).ToString("0") + "%", Theme.F(7.8f, FontStyle.Bold), Theme.Muted, new Rectangle(Width - pad - Theme.Px(34), Theme.Px(36), Theme.Px(34), Theme.Px(15)), StringAlignment.Far, StringAlignment.Center);
            }
        }

        public MainForm(string[] initialRoots, int tab)
        {
            string ver = Updater.CurrentVersion();
            Text = "WinFolderCleaner v" + ver;
            BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.F(9.5f, FontStyle.Regular);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle wa = Screen.PrimaryScreen != null ? Screen.PrimaryScreen.WorkingArea : new Rectangle(0, 0, 1360, 820);
            int initW = Math.Min(Theme.Px(1360), Math.Max(Theme.Px(980), wa.Width - Theme.Px(40)));
            int initH = Math.Min(Theme.Px(820), Math.Max(Theme.Px(640), wa.Height - Theme.Px(40)));
            ClientSize = new Size(initW, initH);
            MinimumSize = new Size(Theme.Px(980), Theme.Px(640));
            initial = initialRoots;

            folders = new FolderPage(this, false); scanner = new FolderPage(this, true);
            pages = new ListPage[] { folders, scanner, clean, startup, gpu, procs, pc, opt, perf, hud, health, history, storage, conn, disks, home, settings, uninstall };
            home.Go = delegate(int t) { ShowTab(t); };
            home.GoClean = delegate(int m, int f, string selId) { OpenClean(m, f, selId); };
            disks.OpenMap = delegate(string root) { ShowTab(12); storage.ScanDir(root, true); };
            settings.ThemeChanged = delegate { ApplyThemeNow(); };
            settings.LanguageChanged = delegate { ApplyLanguageNow(); };
            settings.OpenUpdatesRequested = delegate { OpenUpdateCenter(); };

            int sideW = Theme.Px(236);
            sidebar.BackColor = Theme.Panel; sidebar.Tag = "panel"; sidebar.Dock = DockStyle.Left; sidebar.Width = sideW;
            sidebar.Paint += delegate(object s, PaintEventArgs pe)
            {
                Graphics g = pe.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                int footTop = diskCard.Visible ? sidebar.Height - Theme.Px(160) : sidebar.Height - Theme.Px(92);
                Theme.FillRound(g, new Rectangle(Theme.Px(12), Theme.Px(13), Theme.Px(34), Theme.Px(34)), Theme.RadiusControl, Theme.Blend(Theme.Accent, Theme.IsLight ? 22 : 28, Theme.Panel), Theme.Alpha(Theme.Accent, 70));
                using (Pen p = new Pen(Theme.Border))
                {
                    g.DrawLine(p, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
                    g.DrawLine(p, Theme.Px(14), Theme.Px(62), sidebar.Width - Theme.Px(15), Theme.Px(62));
                    g.DrawLine(p, Theme.Px(14), footTop, sidebar.Width - Theme.Px(15), footTop);
                }
            };

            pic.BackColor = Theme.Blend(Theme.Accent, Theme.IsLight ? 22 : 28, Theme.Panel); pic.SizeMode = PictureBoxSizeMode.StretchImage;
            pic.SetBounds(Theme.Px(17), Theme.Px(18), Theme.Px(24), Theme.Px(24));
            try { if (Icon != null) pic.Image = Icon.ToBitmap(); } catch { }
            sidebar.Controls.Add(pic);

            Label logo = new Label();
            logo.Text = "WinFolderCleaner";
            logo.Font = Theme.FSU(10.8f); logo.ForeColor = Theme.Text; logo.BackColor = Theme.Panel;
            logo.SetBounds(Theme.Px(52), Theme.Px(12), sideW - Theme.Px(58), Theme.Px(21));
            logo.TextAlign = ContentAlignment.MiddleLeft;
            sidebar.Controls.Add(logo);

            verLbl.Text = Lang.T("version") + ver; verLbl.Tag = "accent";
            verLbl.Font = Theme.F(8.0f, FontStyle.Regular); verLbl.ForeColor = Theme.Accent; verLbl.BackColor = Theme.Panel;
            verLbl.SetBounds(Theme.Px(52), Theme.Px(33), sideW - Theme.Px(58), Theme.Px(17));
            verLbl.TextAlign = ContentAlignment.MiddleLeft;
            sidebar.Controls.Add(verLbl);

            navHost.BackColor = Theme.Panel; navHost.Tag = "panel";
            navHost.SetBounds(0, Theme.Px(66), sideW - 1, Math.Max(100, sidebar.Height - Theme.Px(162)));
            navHost.MouseWheel += delegate(object s, MouseEventArgs me) { ScrollNav(-Math.Sign(me.Delta) * Theme.Px(36)); };
            navScrollBar.Width = Theme.Px(8);
            navScrollBar.Scroll += delegate { ScrollNav(navScrollBar.Value - navScroll); };
            navHost.Controls.Add(navScrollBar);
            sidebar.Controls.Add(navHost);
            sidebar.Resize += delegate { LayoutSidebar(sideW); };

            int y = Theme.Px(4);
            y = AddNavGroup(null, y, sideW, new NavSpec(15, "Início", Ico.Gauge, "Resumo simples do seu PC, limpeza recomendada e espaço em disco"));
            y = AddNavGroup("LIMPEZA & DISCO", y, sideW,
                new NavSpec(1, "Scanner", Ico.Search, "O que mais pesa no PC e está parado"),
                new NavSpec(0, "Pastas", Ico.Folder, "Explorar e analisar qualquer pasta"),
                new NavSpec(12, "Armazenamento", Ico.Layers, "Espaço dos discos e das pastas, com aviso do que consome muito"),
                new NavSpec(14, "Discos", Ico.Chip, "Saúde S.M.A.R.T. e espaço de cada disco e unidade"),
                new NavSpec(2, "Limpeza", Ico.Sparkle, "Lixeira, temporários e cache de shaders"),
                new NavSpec(17, "Desinstalador", Ico.Trash, "Desinstalar programas com ponto de restauração, backup .reg e limpeza segura"));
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
            navTotalH = AddNavGroup("REGISTRO", y, sideW,
                new NavSpec(11, "Histórico", Ico.History, "Registro de limpezas e ações"),
                new NavSpec(16, "Configurações", Ico.Sliders, "Temas, cor personalizada, iniciar com o Windows e preferências"));

            diskCard.SetBounds(Theme.Px(12), sidebar.Height - Theme.Px(150), sideW - Theme.Px(24), Theme.Px(58));
            diskCard.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            diskCard.Click += delegate { ShowTab(12); };
            sidebar.Controls.Add(diskCard);

            btnTheme = new FlatBtn(Lang.T("theme_prefix") + Theme.ModeName(Theme.CurrentMode), 0, Ico.Monitor);
            btnTheme.Dropdown = true;
            btnTheme.Font = Theme.F(8.6f, FontStyle.Regular);
            btnTheme.Height = Theme.Px(32);
            btnTheme.Width = sideW - Theme.Px(24);
            btnTheme.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            btnTheme.Location = new Point(Theme.Px(12), sidebar.Height - Theme.Px(82));
            btnTheme.Tip = "Trocar tema visual (8 temas), cor de destaque (9 cores) e tamanho do texto";
            btnTheme.Click += delegate { ShowThemeMenu(); };
            sidebar.Controls.Add(btnTheme);

            btnUpdate = new FlatBtn(Lang.T("updates"), 0, Ico.Refresh);
            btnUpdate.Font = Theme.F(8.6f, FontStyle.Regular);
            btnUpdate.Height = Theme.Px(32);
            btnUpdate.Width = sideW - Theme.Px(24);
            btnUpdate.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            btnUpdate.Location = new Point(Theme.Px(12), sidebar.Height - Theme.Px(44));
            btnUpdate.Tip = "Central de Atualizações e Changelog (GitHub)";
            btnUpdate.Click += delegate { OpenUpdateCenter(); };
            sidebar.Controls.Add(btnUpdate);

            foreach (ListPage p in pages) { p.Dock = DockStyle.Fill; p.Visible = false; Controls.Add(p); }
            Controls.Add(toast);
            progress.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            progress.SetBounds(0, 0, ClientSize.Width, ClientSize.Height);
            Controls.Add(progress);
            Controls.Add(sidebar);
            LayoutSidebar(sideW);
            HandleCreated += delegate { Theme.DarkTitle(this); };
            Shown += delegate
            {
                ApplyLanguageNow();
                ShowTab(tab);
                RefreshSidebarDisk();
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
                if (ProgressPanel.Working && !AppDialog.Ask(this, "Ainda há uma operação em andamento. Sair agora pode deixá-la pela metade.\n\nSair mesmo assim?", "Operação em andamento", "Sair mesmo assim", "Continuar aberto", true)) ev.Cancel = true;
            };
        }

        class NavSpec
        {
            public readonly int Tab, Icon; public readonly string Name, Tip;
            public NavSpec(int tab, string name, int icon, string tip) { Tab = tab; Name = name; Icon = icon; Tip = tip; }
        }

        void RefreshSidebarDisk()
        {
            Work.Run(delegate
            {
                DriveCard c = null;
                try
                {
                    var list = DiskSmart.QuickDrives();
                    string sysDrive = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").TrimEnd('\\');
                    c = list.FirstOrDefault(d => d.Letter.TrimEnd('\\').Equals(sysDrive, StringComparison.OrdinalIgnoreCase)) ?? list.FirstOrDefault();
                }
                catch { }
                Work.Post(this, delegate { if (!IsDisposed) { diskCard.Drive = c; diskCard.Invalidate(); } });
            });
        }

        void LayoutSidebar(int sideW)
        {
            bool showDisk = sidebar.Height >= Theme.Px(730);
            diskCard.Visible = showDisk;
            int footerH = showDisk ? Theme.Px(168) : Theme.Px(100);
            int nh = Math.Max(100, sidebar.Height - Theme.Px(68) - footerH);
            navHost.SetBounds(0, Theme.Px(66), sideW - 1, nh);
            int maxScroll = Math.Max(0, navTotalH - nh);
            if (navScroll > maxScroll) ScrollNav(maxScroll - navScroll);
            bool needScroll = navTotalH > nh;
            navScrollBar.TrackColor = Theme.Panel;
            navScrollBar.Visible = needScroll;
            if (needScroll)
            {
                navScrollBar.SetBounds(navHost.Width - Theme.Px(10), Theme.Px(4), Theme.Px(8), Math.Max(20, nh - Theme.Px(8)));
                navScrollBar.Minimum = 0;
                navScrollBar.Maximum = Math.Max(1, navTotalH - 1);
                navScrollBar.LargeChange = Math.Max(1, nh);
                navScrollBar.SmallChange = Theme.Px(30);
                navScrollBar.Value = navScroll;
                navScrollBar.BringToFront();
            }
            sidebar.Invalidate();
        }

        void ScrollNav(int delta)
        {
            int maxScroll = Math.Max(0, navTotalH - navHost.Height);
            int next = Math.Max(0, Math.Min(maxScroll, navScroll + delta));
            int dy = next - navScroll;
            if (dy == 0) return;
            navScroll = next;
            navHost.SuspendLayout();
            foreach (Control c in navHost.Controls) if (c != navScrollBar) c.Top -= dy;
            navHost.ResumeLayout(false);
            if (navScrollBar.Visible) navScrollBar.Value = navScroll;
        }

        int AddNavGroup(string heading, int y, int sideW, params NavSpec[] items)
        {
            if (heading != null)
            {
                Label h = new Label();
                h.UseMnemonic = false;   // "Limpeza & disco": o & não pode virar tecla de atalho
                h.Text = Theme.Sentence(heading);
                h.Tag = "muted";
                h.Font = Theme.FSU(8.0f);
                h.ForeColor = Theme.Muted;
                h.BackColor = Theme.Panel;
                h.SetBounds(Theme.Px(16), y, sideW - Theme.Px(30), Theme.Px(16));
                h.TextAlign = ContentAlignment.MiddleLeft;
                h.MouseWheel += delegate(object s, MouseEventArgs me) { ScrollNav(-Math.Sign(me.Delta) * Theme.Px(36)); };
                navHeadings.Add(h);
                navHeadingKeys.Add(Theme.Sentence(heading));
                navHost.Controls.Add(h);
                y += Theme.Px(17);
            }

            foreach (NavSpec it in items)
            {
                int k = it.Tab;
                SidebarNavBtn b = new SidebarNavBtn(it.Name, it.Icon);
                b.Tip = it.Tip;
                b.Height = Theme.Px(26);
                b.SetBounds(Theme.Px(10), y, sideW - Theme.Px(24), Theme.Px(26));
                b.Click += delegate { ShowTab(k); };
                b.MouseWheel += delegate(object s, MouseEventArgs me) { ScrollNav(-Math.Sign(me.Delta) * Theme.Px(36)); };
                tabs[k] = b;
                while (tabOrigNames.Count <= k) tabOrigNames.Add("");
                tabOrigNames[k] = it.Name;
                navHost.Controls.Add(b);
                y += Theme.Px(27);
            }
            return y + Theme.Px(5);
        }

        void ShowThemeMenu()
        {
            ContextMenuStrip m = Theme.Menu();
            ThemeMode[] modes = { ThemeMode.Padrao, ThemeMode.Branco, ThemeMode.Preto, ThemeMode.Amoled, ThemeMode.Grafite, ThemeMode.Oceano, ThemeMode.Nord, ThemeMode.Auto };
            foreach (ThemeMode tm in modes)
            {
                ThemeMode mode = tm;
                string name = mode == ThemeMode.Padrao ? "Padrão (Azul-noite)" : Theme.ModeName(mode);
                string lbl = (Theme.CurrentMode == mode ? "✓  " : "     ") + name + (mode == ThemeMode.Amoled ? " (#000000)" : (mode == ThemeMode.Auto ? " (segue o Windows)" : ""));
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
            Theme.Item(m, (Theme.CurrentAccent == AccentMode.Personalizada ? "✓  " : "     ") + "Cor personalizada (" + Theme.CustomAccentHex + ")...", delegate { ShowTab(16); });
            m.Items.Add(new ToolStripSeparator());
            Theme.Item(m, "     Abrir Configurações completas...", delegate { ShowTab(16); });
            m.Show(btnTheme, new Point(0, -m.Height - 2));
        }

        void ApplyLanguageNow()
        {
            verLbl.Text = Lang.T("version") + Updater.CurrentVersion();
            btnTheme.Text = Lang.T("theme_prefix") + Theme.ModeName(Theme.CurrentMode);
            if (latestUpdate == null || !latestUpdate.HasUpdate) btnUpdate.Text = Lang.T("updates");
            for (int i = 0; i < navHeadings.Count && i < navHeadingKeys.Count; i++)
                navHeadings[i].Text = Lang.Tr(navHeadingKeys[i]);
            for (int i = 0; i < tabs.Length && i < tabOrigNames.Count; i++)
                if (tabs[i] != null && !string.IsNullOrEmpty(tabOrigNames[i]))
                {
                    tabs[i].Text = Lang.Tr(tabOrigNames[i]);
                    tabs[i].Invalidate();
                }
            foreach (ListPage pg in pages) if (pg != null) Lang.TranslateTree(pg);
            sidebar.Invalidate();
        }

        void ApplyThemeNow()
        {
            btnTheme.Text = Lang.T("theme_prefix") + Theme.ModeName(Theme.CurrentMode);
            Theme.DarkTitle(this);
            Theme.ApplyRecursive(this);
            pic.BackColor = Theme.Blend(Theme.Accent, Theme.IsLight ? 22 : 28, Theme.Panel);
            navScrollBar.TrackColor = Theme.Panel;
            navScrollBar.Invalidate();
            diskCard.BackColor = Theme.Panel;
            diskCard.Invalidate();
            sidebar.Invalidate();
            foreach (ListPage pg in pages) if (pg != null) pg.RefreshTheme();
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
                case 16: if (first || stale) settings.Load(); break;
                case 17: if (first || stale) uninstall.Load(); break;
            }
            if (stale) RefreshSidebarDisk();
        }

        public void OpenClean(int cleanMode, int cleanFilter, string selectId = "")
        {
            ShowTab(2);
            clean.OpenMode(cleanMode, cleanFilter, selectId);
        }

        public void OpenFolder(Entry e)
        {
            started[0] = true; ShowTab(0); folders.StartScan(new string[] { e.Path }, e, true);
        }
    }
}

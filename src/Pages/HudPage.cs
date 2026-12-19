using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    public class HudPreviewBox : Control
    {
        public OverlayConfig Config;
        public HwSnapshot Snap;
        public FpsLimiterStatus Fps;
        public FpsReading Reading = new FpsReading();
        public string FpsError = "";
        readonly List<HudLine> lines = new List<HudLine>();
        readonly DateTime started = DateTime.Now;
        Rectangle lastHudRect;
        bool draggingHud;
        Point dragStart, dragOrig;
        public event Action ConfigEdited;

        public HudPreviewBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (Config != null && e.Button == MouseButtons.Left && lastHudRect.Contains(e.Location))
            {
                draggingHud = true;
                dragStart = e.Location;
                dragOrig = lastHudRect.Location;
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (draggingHud && Config != null)
            {
                int dx = e.X - dragStart.X, dy = e.Y - dragStart.Y;
                if (Math.Abs(dx) > 4 || Math.Abs(dy) > 4)
                {
                    Rectangle area = Screen.PrimaryScreen.WorkingArea;
                    int nx = Math.Max(0, Math.Min(Math.Max(1, Width - lastHudRect.Width), dragOrig.X + dx));
                    int ny = Math.Max(Theme.Px(30), Math.Min(Math.Max(Theme.Px(30), Height - lastHudRect.Height), dragOrig.Y + dy));
                    double rx = (double)nx / Math.Max(1, Width - lastHudRect.Width);
                    double ry = (double)(ny - Theme.Px(30)) / Math.Max(1, Height - Theme.Px(30) - lastHudRect.Height);
                    Config.Corner = "Custom";
                    Config.PosX = area.Left + (int)(rx * Math.Max(0, area.Width - lastHudRect.Width));
                    Config.PosY = area.Top + (int)(ry * Math.Max(0, area.Height - lastHudRect.Height));
                    Invalidate();
                }
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (draggingHud && Config != null)
            {
                bool moved = Math.Abs(e.X - dragStart.X) > 4 || Math.Abs(e.Y - dragStart.Y) > 4;
                draggingHud = false;
                if (!moved && !Config.Horizontal && lines.Count > 1)
                {
                    float fs = Config.Fs();
                    float sc = Math.Max(70, Math.Min(200, Config.ScalePct)) / 100f;
                    int rowH = (int)(fs * 1.9f) + Theme.Px((int)Math.Round(Math.Max(0, Config.Spacing) * sc));
                    int relY = e.Y - lastHudRect.Y - Theme.Px((int)Math.Round(Math.Max(4, Config.Padding) * sc)) - (Config.ShowHeader ? Theme.Px(20) : 0);
                    int idx = Math.Max(0, Math.Min(lines.Count - 1, relY / Math.Max(1, rowH)));
                    string key = lines[idx].Key;
                    if (key == "1% LOW" || key == "FRAME" || key == "TELA") key = "FPS";
                    if (!string.IsNullOrEmpty(key))
                    {
                        var order = (string.IsNullOrEmpty(Config.MetricOrder) ? "FPS,GPU,VRAM,CPU,RAM,DISCO,REDE,SSD,TEMPO,HORA" : Config.MetricOrder)
                            .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).ToList();
                        int pos = order.FindIndex(s => string.Equals(s, key, StringComparison.OrdinalIgnoreCase));
                        if (pos > 0) { string tmp = order[pos - 1]; order[pos - 1] = order[pos]; order[pos] = tmp; }
                        else if (pos == 0 && order.Count > 1) { order.RemoveAt(0); order.Add(key); }
                        Config.MetricOrder = string.Join(",", order.ToArray());
                    }
                }
                if (ConfigEdited != null) ConfigEdited();
                Invalidate();
            }
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            Theme.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Theme.Px(10), Theme.Panel, Theme.Border);
            Theme.Draw(g, "PRÉVIA INTERATIVA  ·  Arraste para posicionar · Clique na linha para subir", Theme.F(7.9f, FontStyle.Bold), Theme.Muted, new Rectangle(Theme.Px(14), Theme.Px(10), Width - Theme.Px(28), Theme.Px(18)), StringAlignment.Near, StringAlignment.Center);

            if (Config == null) return;
            OverlayForm.BuildLines(Config, Snap, Fps, Reading, FpsError, DateTime.Now - started, lines);
            Size sz = OverlayForm.MeasureHudSize(this, Config, lines);
            int maxW = Math.Max(100, Width - Theme.Px(28));
            int maxH = Math.Max(40, Height - Theme.Px(44));
            int w = Math.Min(sz.Width, maxW);
            int h = Math.Min(sz.Height, maxH);
            int x = (Width - w) / 2;
            int y = Theme.Px(32) + (maxH - h) / 2;
            if (Config.Corner == "Custom")
            {
                Rectangle area = Screen.PrimaryScreen.WorkingArea;
                double rx = Math.Max(0, Math.Min(1, (double)(Config.PosX - area.Left) / Math.Max(1, area.Width - w)));
                double ry = Math.Max(0, Math.Min(1, (double)(Config.PosY - area.Top) / Math.Max(1, area.Height - h)));
                x = Theme.Px(12) + (int)(rx * Math.Max(0, Width - Theme.Px(24) - w));
                y = Theme.Px(32) + (int)(ry * Math.Max(0, Height - Theme.Px(42) - h));
            }
            lastHudRect = new Rectangle(x, y, w, h);
            OverlayForm.PaintHud(g, lastHudRect, Config, lines);
        }
    }

    // Aba exclusiva HUD: configuração completa da sobreposição em tela, perfis,
    // prévia ao vivo, arrastar livremente e limitador de FPS.
    public class HudPage : ListPage
    {
        readonly Panel host = new Panel();
        readonly DarkScrollBar vsb = new DarkScrollBar();
        int scrollY, contentH;
        readonly HudPreviewBox preview = new HudPreviewBox();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        OverlayConfig cfg;
        bool loadingUi;

        FlatBtn btnToggle, btnDrag, btnSaveProf, btnReset;
        DarkSelect cbPreset, cbProfile, cbCorner, cbFont, cbAccent, cbRefresh, cbMonitor;
        TextBox cbFps;
        TextBox tbHotkey;
        CheckBox ckHotkey, ckElev, ckAuto, ckFpsLow, ckGraph, ckHz, ckTarget;
        Label lblHudState;
        DarkSlider tbOpacity, tbFont, tbSpacing, tbCorner, tbScale;
        Label lblOp, lblFn, lblSp, lblFpsInfo, lblCorner, lblScale;
        DarkSelect cbBg;
        TextBox tbHex;
        CheckBox ckBorder, ckHeader, ckDots, ckLoadBars, ckByLoad, ckSpark;
        DarkSelect cbSmooth;
        static readonly string[] SmoothNames = { "Nenhuma (valores crus)", "Leve", "Média" };
        static readonly string[] BgNames = { "Vidro", "Sólido", "Sem fundo" }, BgKeys = { "Vidro", "Solido", "SemFundo" };

        CheckBox StyleCk(string text, string hint)
        {
            CheckBox ck = new DarkCheck { Text = text, ForeColor = Theme.Text, BackColor = Theme.Bg, AutoEllipsis = true };
            ck.CheckedChanged += delegate { if (!loadingUi) { ReadStyleToConfig(); ApplyLive(); } };
            if (hint != "") tip.SetToolTip(ck, hint);
            return ck;
        }

        void ReadStyleToConfig()
        {
            cfg.ShowBorder = ckBorder.Checked; cfg.ShowHeader = ckHeader.Checked; cfg.ShowDots = ckDots.Checked;
            cfg.ShowLoadBars = ckLoadBars.Checked; cfg.ColorByLoad = ckByLoad.Checked; cfg.ShowSparklines = ckSpark.Checked;
        }
        CheckBox ckHoriz, ckFps, ckFt, ckCpu, ckCpuT, ckCpuC, ckGpu, ckGpuT, ckGpuC, ckVram, ckRam, ckDisk, ckUp, ckClock;

        public HudPage() : base("HUD", "Sobreposição de telemetria configurável em tempo real sobre jogos e aplicativos")
        {
            Search.Visible = false; List.Visible = false; Detail.Visible = false; Chips.Visible = false;   // a faixa de chips vazia cobria o topo da área de opções
            host.BackColor = Theme.Bg;
            vsb.Dock = DockStyle.Right;
            vsb.Scroll += delegate { scrollY = vsb.Value; LayoutInner(); };
            host.Controls.Add(vsb);
            host.MouseWheel += OnWheel;
            Controls.Add(host);

            btnToggle = new FlatBtn("Ligar HUD na tela", 4, Ico.Monitor);
            btnToggle.Click += delegate { ToggleHud(); };
            AddHead(btnToggle);

            btnDrag = new FlatBtn("Destravar posição", 0, Ico.External);
            btnDrag.Tip = "Quando destravado, você pode arrastar a HUD livremente pela tela";
            btnDrag.Click += delegate
            {
                cfg.UnlockedDrag = !cfg.UnlockedDrag;
                cfg.Save();          // o processo da HUD observa o arquivo e aplica sozinho
                SyncToggleBtn();
            };
            AddHead(btnDrag);

            BuildUi();
            preview.ConfigEdited += delegate { if (!loadingUi && cfg != null) { cfg.Save(); SyncFromConfig(); } };
            timer.Interval = 500;
            timer.Tick += delegate { if (Visible && Activity.Active) { SyncToggleBtn(); PollPreview(); } };
            VisibleChanged += delegate { if (Visible) { BeginInvoke(new Action(delegate { scrollY = 0; vsb.Value = 0; LayoutInner(); })); PollPreview(); timer.Start(); } else timer.Stop(); };
        }

        public void Load()
        {
            cfg = OverlayConfig.Load();
            LoadProfilesCombo();
            SyncFromConfig();
            SyncToggleBtn();
            PollPreview();
            if (Visible) timer.Start();
        }

        void SyncToggleBtn()
        {
            bool on = HudHost.IsRunning();
            string before = btnToggle.Text + "|" + btnDrag.Text;
            btnToggle.Text = on ? "Desligar HUD" : "Ligar HUD na tela";
            btnToggle.Style = on ? 2 : 4;
            btnToggle.Invalidate();

            btnDrag.Text = (cfg != null && cfg.UnlockedDrag) ? "Travar HUD (click-through)" : "Destravar p/ arrastar";
            btnDrag.Style = (cfg != null && cfg.UnlockedDrag) ? 1 : 0;
            btnDrag.Invalidate();
            if (before != btnToggle.Text + "|" + btnDrag.Text) DoLayout();   // o timer de 1 s não deve reposicionar tudo à toa
        }

        void ToggleHud()
        {
            cfg.Save();
            string err = HudHost.IsRunning() ? HudHost.Stop() : HudHost.Launch(cfg.RunElevated);
            if (err != null) Info(this, err);
            SyncToggleBtn();
        }

        void PollPreview()
        {
            Work.Run(delegate
            {
                HwMonitor.CollectDetail = cfg != null && cfg.NeedsDetail();
                HwSnapshot s = HwMonitor.Capture(false);
                FpsLimiterStatus f = FpsLimiter.GetStatus();
                HudStatus st = HudHost.ReadStatus();
                Work.Post(this, delegate
                {
                    if (IsDisposed) return;
                    preview.Config = cfg;
                    preview.Snap = s;
                    preview.Fps = f;
                    // o FPS da prévia é o que a HUD ligada está medindo; com a HUD desligada fica N/D (nunca um número simulado)
                    FpsReading rd = new FpsReading();
                    if (st != null && st.FpsValid) { rd.Valid = true; rd.Fps = st.Fps; rd.Low1PctFps = st.Low1Pct; rd.AvgFrameMs = st.AvgMs; rd.MaxFrameMs = st.MaxMs; rd.RecentFrameMs = st.Graph ?? new double[0]; rd.Process = st.Target ?? ""; }
                    preview.Reading = rd;
                    preview.FpsError = st != null ? (st.FpsError ?? "") : "";
                    preview.Invalidate();
                    if (lblHudState != null)
                        lblHudState.Text = st == null ? (HudHost.IsRunning() ? "HUD ligada, aguardando dados..." : "HUD desligada.")
                            : (st.FpsValid ? "HUD ligada · FPS real ativo: " + st.Target + " a " + st.Fps.ToString("0") + " FPS"
                              : (st.FpsActive ? "HUD ligada · medindo FPS: nenhum jogo apresentando quadros agora."
                                              : "HUD ligada · FPS real INDISPONÍVEL: " + (string.IsNullOrEmpty(st.FpsError) ? "desativado nos itens exibidos." : st.FpsError)));
                    if (lblFpsInfo != null && f != null)
                        lblFpsInfo.Text = f.RtssInstalled
                            ? "RTSS ativo · Limite atual: " + (f.CurrentRtssLimit == 0 ? "Ilimitado" : f.CurrentRtssLimit + " FPS") + " · Monitor: " + f.MonitorHz + " Hz"
                            : "Monitor: " + f.MonitorHz + " Hz · RTSS não detectado (use limitador do driver ou instale RTSS).";
                });
            });
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int pad = Theme.Px(20);
            int top = Theme.Px(74);
            host.SetBounds(pad, top, Math.Max(200, Width - pad * 2), Math.Max(150, Height - top - Theme.Px(14)));
            LayoutInner();
        }

        void OnWheel(object sender, MouseEventArgs e)
        {
            if (!vsb.Visible) return;
            vsb.Value = vsb.Value - Math.Sign(e.Delta) * Theme.Px(60);
            scrollY = vsb.Value; LayoutInner();
        }

        void LayoutInner()
        {
            int w = host.ClientSize.Width - (vsb.Visible ? vsb.Width : 0);
            if (w < 200) return;
            int leftW = Math.Max(Theme.Px(340), (int)(w * 0.40));
            int rightX = leftW + Theme.Px(24);
            preview.SetBounds(0, 0, leftW, Math.Max(Theme.Px(340), host.ClientSize.Height - Theme.Px(8)));
            int bottom = 0;
            foreach (Control c in host.Controls)
                if (c != preview && c.Tag is Point) bottom = Math.Max(bottom, ((Point)c.Tag).Y + c.Height);
            contentH = bottom + Theme.Px(12);
            int page = host.ClientSize.Height;
            bool need = contentH > page;
            if (vsb.Visible != need) { vsb.Visible = need; }
            vsb.Minimum = 0; vsb.Maximum = Math.Max(0, contentH - 1); vsb.LargeChange = Math.Max(1, page); vsb.SmallChange = Theme.Px(40);
            if (!need) scrollY = 0;
            scrollY = Math.Max(0, Math.Min(scrollY, Math.Max(0, contentH - page)));
            foreach (Control c in host.Controls)
                if (c != preview && c.Tag is Point)
                {
                    Point p = (Point)c.Tag;
                    c.Location = new Point(rightX + p.X, p.Y - scrollY);
                }
        }

        void AddAt(Control c, int rx, int ry, int w, int h)
        {
            c.Tag = new Point(rx, ry);
            c.Size = new Size(Theme.Px(w), Theme.Px(h));
            c.MouseWheel += OnWheel;
            host.Controls.Add(c);
        }

        DarkSelect MakeCombo(int rx, int ry, int w, string label, string[] items)
        {
            Label l = new Label { Text = label, ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.5f, FontStyle.Regular) };
            AddAt(l, rx, ry, w, 18);
            DarkSelect cb = new DarkSelect();
            cb.Items.AddRange(items);
            AddAt(cb, rx, ry + Theme.Px(18), w, 26);
            return cb;
        }

        CheckBox MakeCk(int rx, int ry, string text)
        {
            CheckBox ck = new DarkCheck { Text = text, ForeColor = Theme.Text, BackColor = Theme.Bg };
            AddAt(ck, rx, ry, 160, 22);
            ck.CheckedChanged += delegate { if (!loadingUi) { ReadToConfig(); cfg.Preset = "Personalizada"; cbPreset.SelectedItem = "Personalizada"; ApplyLive(); } };
            return ck;
        }

        readonly ToolTip tip = new ToolTip { InitialDelay = 300, AutoPopDelay = 12000 };
        CheckBox ckCoreBars, ckCoreList, ckCoreTemp, ckGpuPow, ckGpuFan, ckNet, ckDiskAct;

        // cabeçalho de seção: título pequeno em caixa alta, descrição curta e um filete fino (hierarquia sem cores gritantes)
        void Section(ref int y, string title, string desc)
        {
            Label h = new Label { Text = title.ToUpperInvariant(), ForeColor = Theme.Text, BackColor = Theme.Bg, Font = Theme.F(8.5f, FontStyle.Bold), AutoSize = false };
            AddAt(h, 0, y, 640, 18);
            y += Theme.Px(19);
            if (desc != "")
            {
                Label d = new Label { Text = desc, ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.3f, FontStyle.Regular), AutoSize = false };
                AddAt(d, 0, y, 640, 16); y += Theme.Px(18);
            }
            Panel line = new Panel { BackColor = Theme.Border };
            AddAt(line, 0, y, 640, 1); y += Theme.Px(10);
        }

        CheckBox Ck(string text, string hint)
        {
            CheckBox ck = new DarkCheck { Text = text, ForeColor = Theme.Text, BackColor = Theme.Bg, AutoEllipsis = true };
            ck.CheckedChanged += delegate { if (!loadingUi) { ReadToConfig(); cfg.Preset = "Personalizada"; loadingUi = true; cbPreset.SelectedItem = "Personalizada"; loadingUi = false; ApplyLive(); } };
            if (hint != "") tip.SetToolTip(ck, hint);
            return ck;
        }

        // grade de 3 colunas
        void Grid(ref int y, params CheckBox[] cks)
        {
            int col = 0, colW = Theme.Px(196);
            foreach (CheckBox ck in cks)
            {
                AddAt(ck, col * colW, y, 190, 22);
                col++;
                if (col == 3) { col = 0; y += Theme.Px(26); }
            }
            if (col != 0) y += Theme.Px(26);
            y += Theme.Px(8);
        }

        void BuildUi()
        {
            host.Controls.Add(preview);
            int y = 0;

            Section(ref y, "Layout", "Comece por uma predefinição e ajuste o resto. A prévia ao lado atualiza na hora.");
            cbPreset = MakeCombo(0, y, 150, "Predefinição", new[] { "Completa", "Compacta", "Minimalista", "Streamer", "Competitivo", "Personalizada" });
            cbPreset.SelectedIndexChanged += delegate
            {
                if (loadingUi) return;
                string s = cbPreset.SelectedItem as string;
                if (s != null && s != "Personalizada") { cfg.ApplyPreset(s); SyncFromConfig(); ApplyLive(); }
            };

            cbProfile = MakeCombo(Theme.Px(160), y, 150, "Perfis salvos", new string[0]);
            cbProfile.SelectedIndexChanged += delegate
            {
                if (loadingUi) return;
                string name = cbProfile.SelectedItem as string;
                var d = OverlayConfig.LoadProfiles();
                if (name != null && d.ContainsKey(name)) { cfg = d[name]; SyncFromConfig(); ApplyLive(); }
            };

            btnSaveProf = new FlatBtn("Salvar perfil", 1, Ico.Plus);
            btnSaveProf.Click += delegate { SaveNewProfile(); };
            AddAt(btnSaveProf, Theme.Px(320), y + Theme.Px(16), 112, 28);

            btnReset = new FlatBtn("Restaurar padrão", 0, Ico.Refresh);
            btnReset.Click += delegate { cfg.ResetDefaults(); SyncFromConfig(); ApplyLive(); };
            AddAt(btnReset, Theme.Px(438), y + Theme.Px(16), 148, 28);
            y += Theme.Px(56);

            Section(ref y, "Aparência", "Posição, fonte, cor e transparência.");
            cbCorner = MakeCombo(0, y, 145, "Posição na tela", new[] { "TopLeft", "TopRight", "BottomLeft", "BottomRight", "Custom" });
            cbCorner.SelectedIndexChanged += delegate { if (!loadingUi) { cfg.Corner = cbCorner.SelectedItem.ToString(); ApplyLive(); } };

            cbFont = MakeCombo(Theme.Px(156), y, 145, "Fonte", new[] { "Consolas", "Segoe UI" });
            cbFont.SelectedIndexChanged += delegate { if (!loadingUi) { cfg.FontFamily = cbFont.SelectedItem.ToString(); ApplyLive(); } };

            cbAccent = MakeCombo(Theme.Px(312), y, 145, "Cor de destaque", new[] { "Ciano", "Verde", "Ambar", "Coral", "Branco", "Roxo", "Rosa", "Lima", "Laranja", "Personalizada" });
            cbAccent.SelectedIndexChanged += delegate { if (!loadingUi) { cfg.AccentName = cbAccent.SelectedItem.ToString(); ApplyLive(); } };

            ckHoriz = new DarkCheck { Text = "Horizontal", ForeColor = Theme.Text, BackColor = Theme.Bg };
            AddAt(ckHoriz, Theme.Px(470), y + Theme.Px(20), 120, 22);
            ckHoriz.CheckedChanged += delegate { if (!loadingUi) { cfg.Horizontal = ckHoriz.Checked; ApplyLive(); } };
            tip.SetToolTip(ckHoriz, "Uma linha só. Barras e lista por thread só existem no modo vertical.");
            y += Theme.Px(56);

            lblOp = new Label { Text = "Opacidade (86%)", ForeColor = Theme.Muted, BackColor = Theme.Bg };
            AddAt(lblOp, 0, y, 180, 18);
            tbOpacity = new DarkSlider { Minimum = 40, Maximum = 96, Value = 86, BackColor = Theme.Bg };
            AddAt(tbOpacity, 0, y + Theme.Px(18), 180, 26);
            tbOpacity.ValueChanged += delegate { if (!loadingUi) { cfg.OpacityPct = tbOpacity.Value; lblOp.Text = "Opacidade (" + tbOpacity.Value + "%)"; ApplyLive(); } };

            lblFn = new Label { Text = "Tamanho da fonte (10)", ForeColor = Theme.Muted, BackColor = Theme.Bg };
            AddAt(lblFn, Theme.Px(196), y, 180, 18);
            tbFont = new DarkSlider { Minimum = 8, Maximum = 16, Value = 10, BackColor = Theme.Bg };
            AddAt(tbFont, Theme.Px(196), y + Theme.Px(18), 180, 26);
            tbFont.ValueChanged += delegate { if (!loadingUi) { cfg.FontSize = tbFont.Value; lblFn.Text = "Tamanho da fonte (" + tbFont.Value + ")"; ApplyLive(); } };

            lblSp = new Label { Text = "Espaçamento (4 px)", ForeColor = Theme.Muted, BackColor = Theme.Bg };
            AddAt(lblSp, Theme.Px(392), y, 180, 18);
            tbSpacing = new DarkSlider { Minimum = 0, Maximum = 14, Value = 4, BackColor = Theme.Bg };
            AddAt(tbSpacing, Theme.Px(392), y + Theme.Px(18), 180, 26);
            tbSpacing.ValueChanged += delegate { if (!loadingUi) { cfg.Spacing = tbSpacing.Value; lblSp.Text = "Espaçamento (" + tbSpacing.Value + " px)"; ApplyLive(); } };
            y += Theme.Px(58);

            Section(ref y, "Estilo", "Fundo, cantos, tamanho geral e uma cor de destaque só sua.");
            cbBg = MakeCombo(0, y, 145, "Fundo", BgNames);
            cbBg.SelectedIndexChanged += delegate { if (!loadingUi && cbBg.SelectedIndex >= 0) { cfg.BgStyle = BgKeys[cbBg.SelectedIndex]; ApplyLive(); } };
            Label lHex = new Label { Text = "Cor própria (#RRGGBB)", ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.5f, FontStyle.Regular) };
            AddAt(lHex, Theme.Px(156), y, 170, 18);
            tbHex = new TextBox { BackColor = Theme.Panel2, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, MaxLength = 7 };
            AddAt(tbHex, Theme.Px(156), y + Theme.Px(18), 145, 26);
            tip.SetToolTip(tbHex, "Digite uma cor como #22D3EE e saia do campo. Ela passa a valer como cor de destaque (\"Personalizada\").");
            tbHex.Leave += delegate
            {
                Color pc;
                if (OverlayConfig.TryParseHex(tbHex.Text, out pc))
                {
                    cfg.AccentHex = "#" + pc.R.ToString("X2") + pc.G.ToString("X2") + pc.B.ToString("X2"); cfg.AccentName = "Personalizada";
                    loadingUi = true; cbAccent.SelectedItem = "Personalizada"; tbHex.Text = cfg.AccentHex; loadingUi = false; ApplyLive();
                }
                else if (tbHex.Text.Trim() != "") { Info(this, "Cor inválida. Use o formato #RRGGBB, por exemplo #22D3EE."); tbHex.Text = cfg.AccentHex; }
            };
            y += Theme.Px(56);

            lblCorner = new Label { Text = "Cantos (8 px)", ForeColor = Theme.Muted, BackColor = Theme.Bg };
            AddAt(lblCorner, 0, y, 180, 18);
            tbCorner = new DarkSlider { Minimum = 0, Maximum = 20, Value = 8, BackColor = Theme.Bg };
            AddAt(tbCorner, 0, y + Theme.Px(18), 180, 26);
            tbCorner.ValueChanged += delegate { if (!loadingUi) { cfg.CornerRadius = tbCorner.Value; lblCorner.Text = "Cantos (" + tbCorner.Value + " px)"; ApplyLive(); } };

            lblScale = new Label { Text = "Escala geral (100%)", ForeColor = Theme.Muted, BackColor = Theme.Bg };
            AddAt(lblScale, Theme.Px(196), y, 180, 18);
            tbScale = new DarkSlider { Minimum = 70, Maximum = 200, Value = 100, BackColor = Theme.Bg };
            AddAt(tbScale, Theme.Px(196), y + Theme.Px(18), 180, 26);
            tbScale.ValueChanged += delegate { if (!loadingUi) { cfg.ScalePct = tbScale.Value; lblScale.Text = "Escala geral (" + tbScale.Value + "%)"; ApplyLive(); } };
            y += Theme.Px(58);

            ckBorder = StyleCk("Borda", "Contorno na cor de destaque.");
            ckHeader = StyleCk("Cabeçalho", "Título \"WFC HUD\" e indicador ao vivo no topo (modo vertical).");
            ckDots = StyleCk("Pontos de status", "Bolinha colorida antes de cada linha.");
            ckLoadBars = StyleCk("Barras de carga", "Barra fina sob CPU, GPU, VRAM e RAM.");
            ckByLoad = StyleCk("Cores por carga", "Verde, âmbar e vermelho conforme uso e temperatura. Desligado, os valores ficam na cor do texto.");
            ckSpark = StyleCk("Gráficos de histórico", "Mini-gráfico dos últimos segundos sob CPU, GPU, VRAM e RAM (modo vertical). Substitui a barra fina.");
            Grid(ref y, ckBorder, ckHeader, ckDots, ckLoadBars, ckByLoad, ckSpark);
            cbSmooth = MakeCombo(0, y, 200, "Suavização dos percentuais", SmoothNames);
            tip.SetToolTip(cbSmooth, "Evita degraus falsos (8% -> 30% sem motivo) nos percentuais de uso. FPS e temperaturas nunca são suavizados. Com 'Nenhuma' você vê o valor cru do contador.");
            cbSmooth.SelectedIndexChanged += delegate { if (!loadingUi && cbSmooth.SelectedIndex >= 0) { cfg.Smoothing = cbSmooth.SelectedIndex; ApplyLive(); } };
            y += Theme.Px(58);

            Section(ref y, "Desempenho no jogo", "FPS real medido pelos eventos de apresentação de quadros (precisa de administrador). Sem medição: N/D.");
            ckFps = Ck("FPS", "FPS real medido por ETW (DXGI/D3D9).");
            ckFpsLow = Ck("1% low", "Média dos 1% piores quadros.");
            ckFt = Ck("Tempo de quadro", "Média e pior quadro, em ms.");
            ckGraph = Ck("Gráfico de quadros", "Últimos quadros; a linha pontilhada marca 60 FPS.");
            ckHz = Ck("Taxa da tela (Hz)", "Taxa de atualização do monitor (não é o FPS do jogo).");
            ckTarget = Ck("Nome do jogo", "Mostra o processo que está sendo medido.");
            Grid(ref y, ckFps, ckFpsLow, ckFt, ckGraph, ckHz, ckTarget);

            Section(ref y, "Processador", "Uso e clock por thread vêm do Windows. Temperatura por núcleo exige o LibreHardwareMonitor aberto.");
            ckCpu = Ck("Uso total (%)", "");
            ckCpuC = Ck("Clock (MHz)", "Frequência real = base x % de desempenho.");
            ckCpuT = Ck("Temperatura", "Sensor do pacote via LibreHardwareMonitor; sem ele, zona térmica ACPI, mostrada com \"~\" por ser aproximada.");
            ckCoreBars = Ck("Barras por thread", "Uma barra para cada thread lógica (inclui Hyper-Threading/SMT).");
            ckCoreList = Ck("Lista por thread", "Uso e clock de cada thread, uma linha por thread (até 32).");
            ckCoreTemp = Ck("Temp. por núcleo", "Exige LibreHardwareMonitor/OpenHardwareMonitor aberto. Sem ele mostra N/D.");
            Grid(ref y, ckCpu, ckCpuC, ckCpuT, ckCoreBars, ckCoreList, ckCoreTemp);

            Section(ref y, "Placa de vídeo", "Uso e VRAM vêm do Windows. Temperatura, clock, consumo e ventoinha: NVIDIA (nvidia-smi).");
            ckGpu = Ck("Uso (%)", "");
            ckGpuC = Ck("Clock (MHz)", "Somente NVIDIA (nvidia-smi).");
            ckGpuT = Ck("Temperatura", "NVIDIA (nvidia-smi) ou LibreHardwareMonitor.");
            ckVram = Ck("VRAM", "");
            ckGpuPow = Ck("Consumo (W)", "Somente NVIDIA com sensor de potência.");
            ckGpuFan = Ck("Ventoinha (%)", "Somente NVIDIA com sensor de ventoinha.");
            Grid(ref y, ckGpu, ckGpuC, ckGpuT, ckVram, ckGpuPow, ckGpuFan);

            Section(ref y, "Sistema", "");
            ckRam = Ck("Memória RAM", "");
            ckDisk = Ck("Temp. do SSD/HD", "Quando o disco informa temperatura ao Windows.");
            ckDiskAct = Ck("Atividade do disco", "Percentual de tempo ocupado.");
            ckNet = Ck("Rede (↓ ↑)", "Velocidade de download e upload das interfaces ativas.");
            ckUp = Ck("Tempo de HUD", "");
            ckClock = Ck("Relógio", "");
            Grid(ref y, ckRam, ckDisk, ckDiskAct, ckNet, ckUp, ckClock);

            Section(ref y, "Comportamento", "A HUD roda em processo próprio e continua depois de fechar esta janela.");
            lblHudState = new Label { Text = "HUD desligada.", ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.5f, FontStyle.Regular) };
            AddAt(lblHudState, 0, y, 620, 18); y += Theme.Px(24);

            cbRefresh = MakeCombo(0, y, 145, "Atualização", new[] { "100 ms", "200 ms", "250 ms", "500 ms", "1000 ms", "2000 ms" });
            cbRefresh.SelectedIndexChanged += delegate { if (!loadingUi) { cfg.RefreshMs = int.Parse(cbRefresh.SelectedItem.ToString().Replace(" ms", "")); ApplyLive(); } };
            string[] mons = new string[Screen.AllScreens.Length];
            for (int i = 0; i < mons.Length; i++) mons[i] = (i == 0 ? "Principal" : "Monitor " + (i + 1));
            cbMonitor = MakeCombo(Theme.Px(156), y, 145, "Monitor da HUD", mons);
            cbMonitor.SelectedIndexChanged += delegate { if (!loadingUi) { cfg.MonitorIndex = Math.Max(0, cbMonitor.SelectedIndex); ApplyLive(); } };
            Label lh = new Label { Text = "Atalho (mostrar/ocultar)", ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.5f, FontStyle.Regular) };
            AddAt(lh, Theme.Px(312), y, 160, 18);
            tbHotkey = new TextBox { BackColor = Theme.Panel2, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
            AddAt(tbHotkey, Theme.Px(312), y + Theme.Px(18), 150, 26);
            tbHotkey.Leave += delegate
            {
                uint m, v;
                if (HotkeySpec.TryParse(tbHotkey.Text, out m, out v)) { cfg.Hotkey = tbHotkey.Text.Trim(); ApplyLive(); }
                else { Info(this, "Atalho inválido. Use modificador + tecla, por exemplo: Ctrl+Alt+F10."); tbHotkey.Text = cfg.Hotkey; }
            };
            y += Theme.Px(56);

            ckHotkey = new DarkCheck { Text = "Atalho global ativo", ForeColor = Theme.Text, BackColor = Theme.Bg };
            AddAt(ckHotkey, 0, y, 190, 22);
            ckHotkey.CheckedChanged += delegate { if (!loadingUi) { cfg.HotkeyEnabled = ckHotkey.Checked; ApplyLive(); } };
            ckAuto = new DarkCheck { Text = "Iniciar com o Windows", ForeColor = Theme.Text, BackColor = Theme.Bg };
            AddAt(ckAuto, Theme.Px(196), y, 190, 22);
            ckAuto.CheckedChanged += delegate
            {
                if (loadingUi) return;
                string err = HudHost.SetAutostart(ckAuto.Checked, cfg.RunElevated);
                if (err != null) { Info(this, err); loadingUi = true; ckAuto.Checked = HudHost.IsAutostart(); loadingUi = false; }
                else { cfg.AutoStart = ckAuto.Checked; cfg.Save(); }
            };
            y += Theme.Px(26);
            ckElev = new DarkCheck { Text = "Executar como administrador (necessário para FPS real)", ForeColor = Theme.Text, BackColor = Theme.Bg };
            AddAt(ckElev, 0, y, 420, 22);
            ckElev.CheckedChanged += delegate { if (!loadingUi) { cfg.RunElevated = ckElev.Checked; ApplyLive(); } };
            y += Theme.Px(38);

            Section(ref y, "Limitador de FPS (RTSS)", "");
            lblFpsInfo = new Label { Text = "Verificando RTSS...", ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.5f, FontStyle.Regular) };
            AddAt(lblFpsInfo, 0, y, 560, 18); y += Theme.Px(24);

            cbFps = new TextBox { BackColor = Theme.Panel2, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Text = "60" };
            tip.SetToolTip(cbFps, "Limite em quadros por segundo. 0 = ilimitado.");
            AddAt(cbFps, 0, y, 90, 26);
            Label lfps = new Label { Text = "FPS (0 = ilimitado)", ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.5f, FontStyle.Regular) };
            AddAt(lfps, Theme.Px(98), y + Theme.Px(5), 140, 18);

            FlatBtn btnApplyFps = new FlatBtn("Aplicar limite", 1, Ico.Check);
            btnApplyFps.Click += delegate { ApplyFpsLimit(); };
            AddAt(btnApplyFps, Theme.Px(244), y - 1, 140, 28);

            FlatBtn btnDisp = new FlatBtn("Configurações de tela", 0, Ico.External);
            btnDisp.Click += delegate { try { Process.Start(new ProcessStartInfo("ms-settings:display-advanced") { UseShellExecute = true }); } catch { } };
            AddAt(btnDisp, Theme.Px(394), y - 1, 175, 28);
            y += Theme.Px(40);
            Panel spacer = new Panel { BackColor = Theme.Bg }; AddAt(spacer, 0, y, 10, 10);   // folga no fim da rolagem
        }

        void LoadProfilesCombo()
        {
            loadingUi = true;
            cbProfile.Items.Clear();
            foreach (string k in OverlayConfig.LoadProfiles().Keys) cbProfile.Items.Add(k);
            loadingUi = false;
        }

        void SyncFromConfig()
        {
            if (cfg == null) return;
            loadingUi = true;
            cbPreset.SelectedItem = cfg.Preset;
            if (cbPreset.SelectedIndex < 0) cbPreset.SelectedItem = "Personalizada";
            cbCorner.SelectedItem = cfg.Corner;
            cbFont.SelectedItem = cfg.FontFamily;
            cbAccent.SelectedItem = cfg.AccentName;
            { int bi = Array.IndexOf(BgKeys, cfg.BgStyle); cbBg.SelectedIndex = bi < 0 ? 0 : bi; }
            tbHex.Text = cfg.AccentHex ?? "";
            tbCorner.Value = Math.Max(0, Math.Min(20, cfg.CornerRadius)); lblCorner.Text = "Cantos (" + tbCorner.Value + " px)";
            tbScale.Value = Math.Max(70, Math.Min(200, cfg.ScalePct)); lblScale.Text = "Escala geral (" + tbScale.Value + "%)";
            ckBorder.Checked = cfg.ShowBorder; ckHeader.Checked = cfg.ShowHeader; ckDots.Checked = cfg.ShowDots; ckLoadBars.Checked = cfg.ShowLoadBars; ckByLoad.Checked = cfg.ColorByLoad; ckSpark.Checked = cfg.ShowSparklines;
            cbSmooth.SelectedIndex = Math.Max(0, Math.Min(2, cfg.Smoothing));
            ckHoriz.Checked = cfg.Horizontal;
            tbOpacity.Value = Math.Max(40, Math.Min(96, cfg.OpacityPct));
            lblOp.Text = "Opacidade (" + tbOpacity.Value + "%)";
            tbFont.Value = Math.Max(8, Math.Min(16, (int)cfg.FontSize));
            lblFn.Text = "Tamanho da fonte (" + tbFont.Value + ")";
            tbSpacing.Value = Math.Max(0, Math.Min(14, cfg.Spacing));
            lblSp.Text = "Espaçamento (" + tbSpacing.Value + " px)";

            ckFps.Checked = cfg.ShowFps; ckFpsLow.Checked = cfg.ShowFpsLow; ckFt.Checked = cfg.ShowFrameTime; ckClock.Checked = cfg.ShowClock;
            ckGraph.Checked = cfg.ShowFrameGraph; ckHz.Checked = cfg.ShowRefreshFps; ckTarget.Checked = cfg.ShowTarget;
            cbRefresh.SelectedItem = cfg.RefreshMs + " ms"; if (cbRefresh.SelectedIndex < 0) cbRefresh.SelectedItem = "500 ms";
            cbMonitor.SelectedIndex = Math.Min(cbMonitor.Items.Count - 1, Math.Max(0, cfg.MonitorIndex));
            tbHotkey.Text = cfg.Hotkey; ckHotkey.Checked = cfg.HotkeyEnabled; ckElev.Checked = cfg.RunElevated;
            try { ckAuto.Checked = HudHost.IsAutostart(); } catch { }
            ckCpu.Checked = cfg.ShowCpu; ckCpuT.Checked = cfg.ShowCpuTemp; ckCpuC.Checked = cfg.ShowCpuClock;
            ckGpu.Checked = cfg.ShowGpu; ckGpuT.Checked = cfg.ShowGpuTemp; ckGpuC.Checked = cfg.ShowGpuClock;
            ckVram.Checked = cfg.ShowVram; ckRam.Checked = cfg.ShowRam; ckDisk.Checked = cfg.ShowDiskTemp;
            ckUp.Checked = cfg.ShowUptime;
            ckCoreBars.Checked = cfg.ShowCoreBars; ckCoreList.Checked = cfg.ShowCoreList; ckCoreTemp.Checked = cfg.ShowCoreTemp;
            ckGpuPow.Checked = cfg.ShowGpuPower; ckGpuFan.Checked = cfg.ShowGpuFan; ckNet.Checked = cfg.ShowNet; ckDiskAct.Checked = cfg.ShowDiskActivity;
            loadingUi = false;
        }

        void ReadToConfig()
        {
            cfg.ShowFps = ckFps.Checked; cfg.ShowFpsLow = ckFpsLow.Checked; cfg.ShowFrameTime = ckFt.Checked; cfg.ShowClock = ckClock.Checked;
            cfg.ShowFrameGraph = ckGraph.Checked; cfg.ShowRefreshFps = ckHz.Checked; cfg.ShowTarget = ckTarget.Checked;
            cfg.ShowCpu = ckCpu.Checked; cfg.ShowCpuTemp = ckCpuT.Checked; cfg.ShowCpuClock = ckCpuC.Checked;
            cfg.ShowGpu = ckGpu.Checked; cfg.ShowGpuTemp = ckGpuT.Checked; cfg.ShowGpuClock = ckGpuC.Checked;
            cfg.ShowVram = ckVram.Checked; cfg.ShowRam = ckRam.Checked; cfg.ShowDiskTemp = ckDisk.Checked;
            cfg.ShowUptime = ckUp.Checked;
            cfg.ShowCoreBars = ckCoreBars.Checked; cfg.ShowCoreList = ckCoreList.Checked; cfg.ShowCoreTemp = ckCoreTemp.Checked;
            cfg.ShowGpuPower = ckGpuPow.Checked; cfg.ShowGpuFan = ckGpuFan.Checked; cfg.ShowNet = ckNet.Checked; cfg.ShowDiskActivity = ckDiskAct.Checked;
        }

        void ApplyLive()
        {
            cfg.Save();          // o processo da HUD observa o arquivo e reaplica sozinho
            preview.Config = cfg;
            preview.Invalidate();
        }

        void SaveNewProfile()
        {
            using (Form f = new Form())
            {
                f.Text = "Salvar Perfil HUD"; f.StartPosition = FormStartPosition.CenterParent;
                f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MaximizeBox = false; f.MinimizeBox = false;
                f.ClientSize = new Size(Theme.Px(360), Theme.Px(120));
                f.BackColor = Theme.Panel; f.ForeColor = Theme.Text;
                TextBox tb = new TextBox { Text = "Meu Perfil", BackColor = Theme.Panel2, ForeColor = Theme.Text };
                tb.SetBounds(Theme.Px(16), Theme.Px(18), Theme.Px(328), Theme.Px(26));
                Button ok = new Button { Text = "Salvar", DialogResult = DialogResult.OK, FlatStyle = FlatStyle.Flat, BackColor = Theme.Accent, ForeColor = Color.White };
                ok.SetBounds(Theme.Px(254), Theme.Px(68), Theme.Px(90), Theme.Px(30));
                f.Controls.AddRange(new Control[] { tb, ok }); f.AcceptButton = ok;
                if (f.ShowDialog(this) == DialogResult.OK && tb.Text.Trim() != "")
                {
                    OverlayConfig.SaveProfile(tb.Text.Trim(), cfg);
                    LoadProfilesCombo();
                    cbProfile.SelectedItem = tb.Text.Trim();
                }
            }
        }

        void ApplyFpsLimit()
        {
            string raw = cbFps.Text.Trim();
            int fps = 0;
            if (raw.StartsWith("Ilimitado", StringComparison.OrdinalIgnoreCase)) fps = 0;
            else if (!int.TryParse(raw, out fps) || fps < 0 || fps > 1000)
            {
                Info(this, "Digite um limite válido (ex.: 60, 120, 144 ou 0).");
                return;
            }
            string err = FpsLimiter.SetRtssLimit(fps);
            if (err != null) { Info(this, err); return; }
            PollPreview();
            Info(this, "Limite de FPS definido para " + (fps == 0 ? "Ilimitado" : fps + " FPS") + " no RTSS.");
        }
    }
}

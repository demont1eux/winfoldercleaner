using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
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
        public bool HudRunning;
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
                    int ny = Math.Max(Theme.Px(36), Math.Min(Math.Max(Theme.Px(36), Height - lastHudRect.Height), dragOrig.Y + dy));
                    double rx = (double)nx / Math.Max(1, Width - lastHudRect.Width);
                    double ry = (double)(ny - Theme.Px(36)) / Math.Max(1, Height - Theme.Px(36) - lastHudRect.Height);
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
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            Theme.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Theme.RadiusCard, Theme.Panel, Theme.Border);

            int pad = Theme.Px(14);
            Theme.Draw(g, "Prévia interativa", Theme.FSU(9.6f), Theme.Text, new Rectangle(pad, Theme.Px(10), Width / 2, Theme.Px(20)), StringAlignment.Near, StringAlignment.Center);
            string badge = HudRunning ? "Ao vivo" : "Desligada";
            Color bc = HudRunning ? Theme.Green : Theme.Muted;
            int ms = Theme.Px(7);
            using (SolidBrush br = new SolidBrush(bc)) g.FillEllipse(br, Width - pad - Theme.Px(72), Theme.Px(16), ms, ms);
            Theme.Draw(g, badge, Theme.F(8.6f, FontStyle.Regular), bc, new Rectangle(Width - pad - Theme.Px(62), Theme.Px(10), Theme.Px(62), Theme.Px(20)), StringAlignment.Near, StringAlignment.Center);
            Theme.Draw(g, "Arraste para posicionar · Clique na linha para subir", Theme.F(8.2f, FontStyle.Regular), Theme.Muted, new Rectangle(pad, Theme.Px(29), Width - pad * 2, Theme.Px(16)), StringAlignment.Near, StringAlignment.Center);

            if (Config == null) return;
            OverlayForm.BuildLines(Config, Snap, Fps, Reading, FpsError, DateTime.Now - started, lines);
            Size sz = OverlayForm.MeasureHudSize(this, Config, lines);
            int topY = Theme.Px(50);
            int maxW = Math.Max(100, Width - Theme.Px(28));
            int maxH = Math.Max(40, Height - topY - Theme.Px(14));
            int w = Math.Min(sz.Width, maxW);
            int h = Math.Min(sz.Height, maxH);
            int x = pad, y = topY;
            if (Config.Corner == "TopRight") { x = Math.Max(pad, Width - pad - w); y = topY; }
            else if (Config.Corner == "BottomLeft") { x = pad; y = Math.Max(topY, Height - pad - h); }
            else if (Config.Corner == "BottomRight") { x = Math.Max(pad, Width - pad - w); y = Math.Max(topY, Height - pad - h); }
            else if (Config.Corner == "Custom")
            {
                Rectangle area = Screen.PrimaryScreen.WorkingArea;
                double rx = Math.Max(0, Math.Min(1, (double)(Config.PosX - area.Left) / Math.Max(1, area.Width - w)));
                double ry = Math.Max(0, Math.Min(1, (double)(Config.PosY - area.Top) / Math.Max(1, area.Height - h)));
                x = Theme.Px(12) + (int)(rx * Math.Max(0, Width - Theme.Px(24) - w));
                y = topY + (int)(ry * Math.Max(0, maxH - h));
            }
            lastHudRect = new Rectangle(x, y, w, h);
            OverlayForm.PaintHud(g, lastHudRect, Config, lines);
        }
    }

    // Aba exclusiva HUD: prévia interativa à esquerda e painel organizado em 3 sub-abas à direita,
    // com rolagem em bloco (DeferWindowPos + SmoothScroller) sem travamentos.
    public class HudPage : ListPage
    {
        [DllImport("user32.dll")] static extern IntPtr BeginDeferWindowPos(int nNumWindows);
        [DllImport("user32.dll")] static extern IntPtr DeferWindowPos(IntPtr hWinPosInfo, IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")] static extern bool EndDeferWindowPos(IntPtr hWinPosInfo);
        const uint SWP_NOZORDER = 0x0004, SWP_NOSIZE = 0x0001, SWP_NOACTIVATE = 0x0010;

        class ItemSpec { public Control C; public int Tab, X, Y, W, H, CurX, CurY; public bool FullWidth; }

        readonly BufferedPanel host = new BufferedPanel();
        readonly BufferedPanel scrollPane = new BufferedPanel();
        readonly TabStrip subTabs = new TabStrip();
        readonly DarkScrollBar vsb = new DarkScrollBar { Dock = DockStyle.Right };
        readonly List<ItemSpec> items = new List<ItemSpec>();
        int scrollY, contentH, activeTab, lastScrollApplied;
        readonly HudPreviewBox preview = new HudPreviewBox();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer saveDebounce = new System.Windows.Forms.Timer { Interval = 45 };
        OverlayConfig cfg;
        bool loadingUi, polling;
        string lastBtnState = "", lastPreviewSig = "";

        FlatBtn btnToggle, btnDrag, btnSaveProf, btnReset;
        DarkSelect cbPreset, cbProfile, cbCorner, cbFont, cbAccent, cbRefresh, cbMonitor;
        TextBox cbFps, tbHotkey, tbHex;
        CheckBox ckHotkey, ckElev, ckAuto, ckFpsLow, ckGraph, ckHz, ckTarget;
        Label lblHudState, lblOp, lblFn, lblSp, lblFpsInfo, lblCorner, lblScale, lblTempWarn, lblTempCrit;
        DarkSlider tbOpacity, tbFont, tbSpacing, tbCorner, tbScale, tbTempWarn, tbTempCrit;
        DarkSelect cbBg, cbSmooth, cbShadow;
        CheckBox ckBorder, ckHeader, ckDots, ckLoadBars, ckByLoad, ckSpark, ckAccentBar;
        CheckBox ckHoriz, ckFps, ckFt, ckCpu, ckCpuT, ckCpuC, ckGpu, ckGpuT, ckGpuC, ckGpuMemClk, ckVram, ckVramPct, ckRam, ckDisk, ckUp, ckClock;
        CheckBox ckCoreBars, ckCoreList, ckCoreTemp, ckGpuPow, ckGpuFan, ckNet, ckDiskAct;

        static readonly string[] SmoothNames = { "Nenhuma (valores crus)", "Leve", "Média" };
        static readonly string[] ShadowNames = { "Sem sombra", "Sombra leve", "Contorno nítido" };
        static readonly string[] BgNames = { "Vidro", "Sólido", "Sem fundo" }, BgKeys = { "Vidro", "Solido", "SemFundo" };
        static readonly string[] CornerNames = { "Sup. esq.", "Sup. dir.", "Inf. esq.", "Inf. dir.", "Livre" }, CornerKeys = { "TopLeft", "TopRight", "BottomLeft", "BottomRight", "Custom" };
        readonly FlatBtn[] cornerBtns = new FlatBtn[5];
        readonly ToolTip tip = new ToolTip { InitialDelay = 300, AutoPopDelay = 12000 };

        public HudPage() : base("HUD", "Overlay de telemetria em tempo real, perfis e limitador de FPS")
        {
            Search.Visible = false; List.Visible = false; Detail.Visible = false; Chips.Visible = false;
            host.BackColor = Theme.Bg;
            scrollPane.BackColor = Theme.Bg;
            subTabs.Items = new string[] { "Visual & Layout", "Métricas na tela", "Comportamento & FPS" };
            subTabs.Changed += delegate(int i) { activeTab = i; scrollY = 0; vsb.Value = 0; UpdateTabVisibility(); LayoutInner(); };

            vsb.Scroll += delegate { scrollY = vsb.Value; MoveScrolledControls(); };
            scrollPane.Controls.Add(vsb);
            scrollPane.MouseWheel += OnWheel;
            host.Controls.Add(preview);
            host.Controls.Add(subTabs);
            host.Controls.Add(scrollPane);
            Controls.Add(host);

            btnToggle = new FlatBtn("Ligar HUD na tela", 4, Ico.Monitor);
            btnToggle.Click += delegate { ToggleHud(); };
            AddHead(btnToggle);

            btnDrag = new FlatBtn("Destravar posição", 0, Ico.External);
            btnDrag.Tip = "Quando destravado, você pode arrastar a HUD livremente pela tela";
            btnDrag.Click += delegate
            {
                if (cfg == null) return;
                cfg.UnlockedDrag = !cfg.UnlockedDrag;
                cfg.Save();
                SyncToggleBtn();
                Toast(cfg.UnlockedDrag ? "HUD destravada: arraste diretamente na tela" : "Posição da HUD travada (click-through)", ToastKind.Info);
            };
            AddHead(btnDrag);

            BuildUi();
            UpdateTabVisibility();
            preview.ConfigEdited += delegate { if (!loadingUi && cfg != null) { cfg.Save(); SyncFromConfig(); } };
            saveDebounce.Tick += delegate { saveDebounce.Stop(); if (cfg != null) cfg.Save(); };
            timer.Interval = 500;
            timer.Tick += delegate { if (Visible && Activity.Active) { SyncToggleBtn(); PollPreview(); } };
            VisibleChanged += delegate { if (Visible) { BeginInvoke(new Action(delegate { scrollY = 0; vsb.Value = 0; LayoutInner(); })); PollPreview(); timer.Start(); } else timer.Stop(); };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                saveDebounce.Stop(); saveDebounce.Dispose();
                timer.Dispose();
                if (smooth != null) { smooth.Dispose(); smooth = null; }
                tip.Dispose();
            }
            base.Dispose(disposing);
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
            string nextToggleText = on ? "Desligar HUD" : "Ligar HUD na tela";
            string nextDragText = (cfg != null && cfg.UnlockedDrag) ? "Travar HUD (click-through)" : "Destravar p/ arrastar";
            string sig = (on ? "1" : "0") + "|" + (cfg != null && cfg.UnlockedDrag ? "1" : "0");
            if (sig == lastBtnState) return;
            lastBtnState = sig;
            btnToggle.Text = nextToggleText;
            btnToggle.Style = on ? 2 : 4;
            btnToggle.Invalidate();
            btnDrag.Text = nextDragText;
            btnDrag.Style = (cfg != null && cfg.UnlockedDrag) ? 1 : 0;
            btnDrag.Invalidate();
            preview.HudRunning = on;
            preview.Invalidate();
            DoLayout();
        }

        void ToggleHud()
        {
            cfg.Save();
            bool wasOn = HudHost.IsRunning();
            string err = wasOn ? HudHost.Stop() : HudHost.Launch(cfg.RunElevated);
            if (err != null) Info(this, err);
            else Toast(wasOn ? "HUD encerrada" : "HUD iniciada na tela", ToastKind.Info);
            SyncToggleBtn();
        }

        void PollPreview()
        {
            if (polling) return;
            polling = true;
            Work.Run(delegate
            {
                HwSnapshot s = null; FpsLimiterStatus f = null; HudStatus st = null;
                try
                {
                    HwMonitor.CollectDetail = cfg != null && cfg.NeedsDetail();
                    s = HwMonitor.Capture(false);
                    f = FpsLimiter.GetStatus();
                    st = HudHost.ReadStatus();
                }
                finally { polling = false; }
                Work.Post(this, delegate
                {
                    if (IsDisposed) return;
                    preview.Config = cfg;
                    preview.Snap = s;
                    preview.Fps = f;
                    preview.HudRunning = HudHost.IsRunning();
                    FpsReading rd = new FpsReading();
                    if (st != null && st.FpsValid) { rd.Valid = true; rd.Fps = st.Fps; rd.Low1PctFps = st.Low1Pct; rd.AvgFrameMs = st.AvgMs; rd.MaxFrameMs = st.MaxMs; rd.RecentFrameMs = st.Graph ?? new double[0]; rd.Process = st.Target ?? ""; }
                    preview.Reading = rd;
                    preview.FpsError = st != null ? (st.FpsError ?? "") : "";

                    string sig = (s != null ? s.CpuUsagePct + "|" + s.RamUsagePct + "|" + s.GpuUsagePct + "|" + s.CpuTempC : "") + "|" + (st != null ? st.Fps.ToString("0") + "|" + st.Target : "") + "|" + (preview.HudRunning ? 1 : 0);
                    if (sig != lastPreviewSig) { lastPreviewSig = sig; preview.Invalidate(); }

                    if (lblHudState != null)
                        lblHudState.Text = st == null ? (preview.HudRunning ? "HUD ligada, aguardando dados..." : "HUD desligada.")
                            : (st.FpsValid ? "HUD ligada · FPS real ativo: " + st.Target + " a " + st.Fps.ToString("0") + " FPS"
                              : (st.FpsActive ? "HUD ligada · medindo FPS: nenhum jogo apresentando quadros agora."
                                              : "HUD ligada · FPS real INDISPONÍVEL: " + (string.IsNullOrEmpty(st.FpsError) ? "desativado nos itens exibidos." : st.FpsError)));
                    if (lblFpsInfo != null && f != null)
                        lblFpsInfo.Text = f.RtssInstalled
                            ? "RTSS ativo · Limite atual: " + (f.CurrentRtssLimit == 0 ? "Ilimitado" : f.CurrentRtssLimit + " FPS") + " · Monitor: " + f.MonitorHz + " Hz"
                            : "Monitor: " + f.MonitorHz + " Hz · RTSS não detectado (use o limitador do driver ou instale o RTSS).";
                });
            });
        }

        public override void DoLayout()
        {
            base.DoLayout();
            if (host == null || Width < 100 || Height < 100) return;
            int pad = Theme.Px(22);
            int top = Theme.Px(88);
            host.SetBounds(pad, top, Math.Max(200, Width - pad * 2), Math.Max(150, Height - top - Theme.Px(14)));
            LayoutInner();
        }

        SmoothScroller smooth;
        void OnWheel(object sender, MouseEventArgs e)
        {
            if (!vsb.Visible) return;
            if (smooth == null) smooth = new SmoothScroller(delegate(int v) { vsb.Value = v; scrollY = vsb.Value; MoveScrolledControls(); });
            int max = Math.Max(0, vsb.Maximum - vsb.LargeChange + 1);
            if (!smooth.Running) smooth.Reset(vsb.Value, max); else smooth.SetMax(max);
            smooth.Wheel(e.Delta, SmoothScroller.NotchPixels(Theme.Px(44)));
        }

        void UpdateTabVisibility()
        {
            scrollPane.SuspendLayout();
            foreach (ItemSpec it in items) it.C.Visible = (it.Tab == activeTab);
            scrollPane.ResumeLayout(false);
        }

        void LayoutInner()
        {
            int w = host.ClientSize.Width, h = host.ClientSize.Height;
            if (w < 200 || h < 100) return;
            int gap = Theme.Px(18);
            int leftW = Math.Max(Theme.Px(250), Math.Min(Theme.Px(440), (int)(w * 0.36)));
            int rightX = leftW + gap;
            int rightW = Math.Max(Theme.Px(280), w - rightX);

            preview.SetBounds(0, 0, leftW, h);
            int tabH = Theme.Sx(34);
            subTabs.SetBounds(rightX, 0, rightW, tabH);
            scrollPane.SetBounds(rightX, tabH + Theme.Px(10), rightW, Math.Max(60, h - tabH - Theme.Px(10)));

            int availW = Math.Max(Theme.Px(240), scrollPane.ClientSize.Width - Theme.Px(16));
            double sx = availW < Theme.Px(548) ? (double)availW / Theme.Px(548) : 1.0;
            int bottom = 0;
            foreach (ItemSpec it in items)
            {
                if (it.Tab != activeTab) continue;
                it.CurX = (int)Math.Round(it.X * sx);
                it.CurY = it.Y;
                int cw = it.FullWidth ? availW : Math.Max(Theme.Px(48), (int)Math.Round(it.W * sx));
                if (it.CurX + cw > availW) cw = Math.Max(Theme.Px(48), availW - it.CurX);
                it.C.Size = new Size(cw, it.H);
                bottom = Math.Max(bottom, it.Y + it.H);
            }
            contentH = bottom + Theme.Px(14);
            int page = scrollPane.ClientSize.Height;
            bool need = contentH > page;
            if (vsb.Visible != need) vsb.Visible = need;
            vsb.TrackColor = Theme.Bg;
            vsb.Minimum = 0; vsb.Maximum = Math.Max(0, contentH - 1); vsb.LargeChange = Math.Max(1, page); vsb.SmallChange = Theme.Px(40);
            if (!need) scrollY = 0;
            scrollY = Math.Max(0, Math.Min(scrollY, Math.Max(0, contentH - page)));
            vsb.Value = scrollY;
            lastScrollApplied = int.MinValue;
            MoveScrolledControls();
        }

        void MoveScrolledControls()
        {
            if (scrollY == lastScrollApplied) return;
            lastScrollApplied = scrollY;
            List<ItemSpec> vis = items.Where(it => it.Tab == activeTab).ToList();
            if (vis.Count == 0) return;
            if (Ctx.IsWindows && scrollPane.IsHandleCreated)
            {
                IntPtr hdwp = BeginDeferWindowPos(vis.Count);
                if (hdwp != IntPtr.Zero)
                {
                    foreach (ItemSpec it in vis)
                    {
                        if (!it.C.IsHandleCreated) { hdwp = IntPtr.Zero; break; }
                        hdwp = DeferWindowPos(hdwp, it.C.Handle, IntPtr.Zero, it.CurX, it.CurY - scrollY, 0, 0, SWP_NOZORDER | SWP_NOSIZE | SWP_NOACTIVATE);
                        if (hdwp == IntPtr.Zero) break;
                    }
                    if (hdwp != IntPtr.Zero) { EndDeferWindowPos(hdwp); return; }
                }
            }
            scrollPane.SuspendLayout();
            foreach (ItemSpec it in vis) it.C.Location = new Point(it.CurX, it.CurY - scrollY);
            scrollPane.ResumeLayout(false);
        }

        void AddAt(int tab, Control c, int rx, int ry, int w, int h, bool fullWidth = false)
        {
            int sx = Theme.Px(rx), sy = Theme.Px(ry), sw = Theme.Px(w), sh = Theme.Px(h);
            c.SetBounds(sx, sy, sw, sh);
            c.MouseWheel += OnWheel;
            scrollPane.Controls.Add(c);
            items.Add(new ItemSpec { C = c, Tab = tab, X = sx, Y = sy, W = sw, H = sh, FullWidth = fullWidth });
        }

        DarkSelect MakeCombo(int tab, int rx, int ry, int w, string label, string[] opts)
        {
            Label l = new Label { Text = label, ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.5f, FontStyle.Regular), Tag = "muted" };
            AddAt(tab, l, rx, ry, w, 18);
            DarkSelect cb = new DarkSelect();
            cb.Items.AddRange(opts);
            AddAt(tab, cb, rx, ry + 18, w, 28);
            return cb;
        }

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
            cfg.ShowAccentBar = ckAccentBar.Checked;
        }

        void Section(int tab, ref int y, string title, string desc)
        {
            Label h = new Label { Text = Theme.Sentence(title), ForeColor = Theme.Text, BackColor = Theme.Bg, Font = Theme.FSU(10.0f), AutoSize = false };
            AddAt(tab, h, 0, y, 560, 20, true);
            y += 20;
            if (desc != "")
            {
                Label d = new Label { Text = desc, ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.5f, FontStyle.Regular), AutoSize = false, Tag = "muted" };
                AddAt(tab, d, 0, y, 560, 17, true);
                y += 18;
            }
            Panel line = new Panel { BackColor = Theme.Border, Tag = "border" };
            AddAt(tab, line, 0, y + 2, 560, 1, true);
            y += 12;
        }

        CheckBox Ck(string text, string hint)
        {
            CheckBox ck = new DarkCheck { Text = text, ForeColor = Theme.Text, BackColor = Theme.Bg, AutoEllipsis = true };
            ck.CheckedChanged += delegate { if (!loadingUi) { ReadToConfig(); cfg.Preset = "Personalizada"; loadingUi = true; cbPreset.SelectedItem = "Personalizada"; loadingUi = false; ApplyLive(); } };
            if (hint != "") tip.SetToolTip(ck, hint);
            return ck;
        }

        void Grid(int tab, ref int y, params CheckBox[] cks)
        {
            int col = 0, colW = 180;
            foreach (CheckBox ck in cks)
            {
                AddAt(tab, ck, col * colW, y, 174, 24);
                col++;
                if (col == 3) { col = 0; y += 26; }
            }
            if (col != 0) y += 26;
            y += 10;
        }

        void BuildUi()
        {
            // ---- TAB 0: Visual & Layout
            int y = 4;
            Section(0, ref y, "Layout", "Comece por uma predefinição ou carregue um perfil salvo. A prévia ao lado atualiza na hora.");
            cbPreset = MakeCombo(0, 0, y, 134, "Predefinição", new[] { "Completa", "Compacta", "Minimalista", "Streamer", "Competitivo", "Afterburner", "Personalizada" });
            cbPreset.SelectedIndexChanged += delegate
            {
                if (loadingUi) return;
                string s = cbPreset.SelectedItem as string;
                if (s != null && s != "Personalizada") { cfg.ApplyPreset(s); SyncFromConfig(); ApplyLive(); }
            };

            cbProfile = MakeCombo(0, 142, y, 134, "Perfis salvos", new string[0]);
            cbProfile.SelectedIndexChanged += delegate
            {
                if (loadingUi) return;
                string name = cbProfile.SelectedItem as string;
                var d = OverlayConfig.LoadProfiles();
                if (name != null && d.ContainsKey(name)) { cfg = d[name]; SyncFromConfig(); ApplyLive(); Toast("Perfil '" + name + "' carregado", ToastKind.Info); }
            };

            btnSaveProf = new FlatBtn("Salvar perfil", 1, Ico.Plus);
            btnSaveProf.Click += delegate { SaveNewProfile(); };
            AddAt(0, btnSaveProf, 286, y + 17, 142, 30);

            btnReset = new FlatBtn("Padrão", 0, Ico.Refresh);
            btnReset.Tip = "Restaurar configurações padrão da HUD";
            btnReset.Click += delegate { cfg.ResetDefaults(); SyncFromConfig(); ApplyLive(); Toast("HUD restaurada ao padrão", ToastKind.Info); };
            AddAt(0, btnReset, 436, y + 17, 104, 30);
            y += 60;

            Section(0, ref y, "Aparência", "Posição, fonte, cor de destaque e transparência.");
            cbCorner = MakeCombo(0, 0, y, 122, "Posição na tela", CornerNames);
            cbCorner.SelectedIndexChanged += delegate
            {
                if (!loadingUi && cbCorner.SelectedIndex >= 0) { cfg.Corner = CornerKeys[cbCorner.SelectedIndex]; SyncCornerBtns(); ApplyLive(); }
            };

            cbFont = MakeCombo(0, 130, y, 122, "Fonte", new[] { "Consolas", "Segoe UI" });
            cbFont.SelectedIndexChanged += delegate { if (!loadingUi) { cfg.FontFamily = cbFont.SelectedItem.ToString(); ApplyLive(); } };

            cbAccent = MakeCombo(0, 260, y, 128, "Cor de destaque", new[] { "Ciano", "Verde", "Ambar", "Coral", "Branco", "Roxo", "Rosa", "Lima", "Laranja", "Personalizada" });
            cbAccent.SelectedIndexChanged += delegate { if (!loadingUi) { cfg.AccentName = cbAccent.SelectedItem.ToString(); ApplyLive(); } };

            ckHoriz = new DarkCheck { Text = "Horizontal", ForeColor = Theme.Text, BackColor = Theme.Bg };
            AddAt(0, ckHoriz, 398, y + 21, 142, 24);
            ckHoriz.CheckedChanged += delegate { if (!loadingUi) { cfg.Horizontal = ckHoriz.Checked; ApplyLive(); } };
            tip.SetToolTip(ckHoriz, "Uma linha só. Barras e lista por thread só existem no modo vertical.");
            y += 54;

            for (int ci = 0; ci < 5; ci++)
            {
                int k = ci;
                FlatBtn cb = new FlatBtn(CornerNames[ci], 3);
                cb.Font = Theme.F(8.5f, FontStyle.Regular);
                cb.Tip = "Mover HUD para: " + CornerNames[ci] + " (" + CornerKeys[ci] + ")";
                cb.Click += delegate
                {
                    if (cfg == null) return;
                    cfg.Corner = CornerKeys[k];
                    loadingUi = true; cbCorner.SelectedIndex = k; loadingUi = false;
                    SyncCornerBtns();
                    ApplyLive();
                };
                cornerBtns[ci] = cb;
                AddAt(0, cb, ci * 109, y, 103, 28);
            }
            y += 38;

            lblOp = new Label { Text = "Opacidade (86%)", ForeColor = Theme.Muted, BackColor = Theme.Bg, Tag = "muted" };
            AddAt(0, lblOp, 0, y, 168, 18);
            tbOpacity = new DarkSlider { Minimum = 40, Maximum = 96, Value = 86, BackColor = Theme.Bg };
            AddAt(0, tbOpacity, 0, y + 18, 168, 26);
            tbOpacity.ValueChanged += delegate { if (!loadingUi) { cfg.OpacityPct = tbOpacity.Value; lblOp.Text = "Opacidade (" + tbOpacity.Value + "%)"; ApplyLive(); } };

            lblFn = new Label { Text = "Tamanho da fonte (10)", ForeColor = Theme.Muted, BackColor = Theme.Bg, Tag = "muted" };
            AddAt(0, lblFn, 182, y, 168, 18);
            tbFont = new DarkSlider { Minimum = 8, Maximum = 16, Value = 10, BackColor = Theme.Bg };
            AddAt(0, tbFont, 182, y + 18, 168, 26);
            tbFont.ValueChanged += delegate { if (!loadingUi) { cfg.FontSize = tbFont.Value; lblFn.Text = "Tamanho da fonte (" + tbFont.Value + ")"; ApplyLive(); } };

            lblSp = new Label { Text = "Espaçamento (4 px)", ForeColor = Theme.Muted, BackColor = Theme.Bg, Tag = "muted" };
            AddAt(0, lblSp, 364, y, 168, 18);
            tbSpacing = new DarkSlider { Minimum = 0, Maximum = 14, Value = 4, BackColor = Theme.Bg };
            AddAt(0, tbSpacing, 364, y + 18, 168, 26);
            tbSpacing.ValueChanged += delegate { if (!loadingUi) { cfg.Spacing = tbSpacing.Value; lblSp.Text = "Espaçamento (" + tbSpacing.Value + " px)"; ApplyLive(); } };
            y += 58;

            Section(0, ref y, "Estilo", "Fundo, cantos, escala geral e cor personalizada.");
            cbBg = MakeCombo(0, 0, y, 144, "Fundo", BgNames);
            cbBg.SelectedIndexChanged += delegate { if (!loadingUi && cbBg.SelectedIndex >= 0) { cfg.BgStyle = BgKeys[cbBg.SelectedIndex]; ApplyLive(); } };

            Label lHex = new Label { Text = "Cor própria (#RRGGBB)", ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.5f, FontStyle.Regular), Tag = "muted" };
            AddAt(0, lHex, 156, y, 160, 18);
            BufferedPanel hexHost = new BufferedPanel { BackColor = Theme.Bg };
            tbHex = new TextBox { BorderStyle = BorderStyle.None, BackColor = Theme.Panel2, ForeColor = Theme.Text, MaxLength = 7, Font = Theme.F(9.3f, FontStyle.Regular) };
            hexHost.Paint += delegate(object s, PaintEventArgs pe)
            {
                pe.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                pe.Graphics.Clear(Theme.Bg);
                Theme.FillRound(pe.Graphics, new Rectangle(0, 0, hexHost.Width - 1, hexHost.Height - 1), Theme.RadiusControl, Theme.Panel2, tbHex.Focused ? Theme.Accent : Theme.Border);
            };
            tbHex.GotFocus += delegate { hexHost.Invalidate(); };
            tbHex.LostFocus += delegate { hexHost.Invalidate(); };
            hexHost.Controls.Add(tbHex);
            hexHost.Resize += delegate { tbHex.SetBounds(Theme.Px(10), (hexHost.Height - tbHex.Height) / 2, Math.Max(20, hexHost.Width - Theme.Px(20)), tbHex.Height); };
            AddAt(0, hexHost, 156, y + 18, 148, 28);
            tip.SetToolTip(tbHex, "Digite uma cor como #22D3EE e saia do campo para aplicar.");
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

            cbSmooth = MakeCombo(0, 316, y, 224, "Suavização dos percentuais", SmoothNames);
            tip.SetToolTip(cbSmooth, "Evita degraus falsos nos percentuais de uso. FPS e temperaturas nunca são suavizados.");
            cbSmooth.SelectedIndexChanged += delegate { if (!loadingUi && cbSmooth.SelectedIndex >= 0) { cfg.Smoothing = cbSmooth.SelectedIndex; ApplyLive(); } };
            y += 58;

            lblCorner = new Label { Text = "Cantos (8 px)", ForeColor = Theme.Muted, BackColor = Theme.Bg, Tag = "muted" };
            AddAt(0, lblCorner, 0, y, 168, 18);
            tbCorner = new DarkSlider { Minimum = 0, Maximum = 20, Value = 8, BackColor = Theme.Bg };
            AddAt(0, tbCorner, 0, y + 18, 168, 26);
            tbCorner.ValueChanged += delegate { if (!loadingUi) { cfg.CornerRadius = tbCorner.Value; lblCorner.Text = "Cantos (" + tbCorner.Value + " px)"; ApplyLive(); } };

            lblScale = new Label { Text = "Escala geral (100%)", ForeColor = Theme.Muted, BackColor = Theme.Bg, Tag = "muted" };
            AddAt(0, lblScale, 182, y, 168, 18);
            tbScale = new DarkSlider { Minimum = 70, Maximum = 200, Value = 100, BackColor = Theme.Bg };
            AddAt(0, tbScale, 182, y + 18, 168, 26);
            tbScale.ValueChanged += delegate { if (!loadingUi) { cfg.ScalePct = tbScale.Value; lblScale.Text = "Escala geral (" + tbScale.Value + "%)"; ApplyLive(); } };

            cbShadow = MakeCombo(0, 364, y, 176, "Sombra / Contorno", ShadowNames);
            tip.SetToolTip(cbShadow, "Contorno nítido garante leitura no modo Sem fundo sobre qualquer cena clara.");
            cbShadow.SelectedIndexChanged += delegate { if (!loadingUi && cbShadow.SelectedIndex >= 0) { cfg.TextShadow = cbShadow.SelectedIndex; ApplyLive(); } };
            y += 54;

            ckBorder = StyleCk("Borda", "Contorno na cor de destaque.");
            ckHeader = StyleCk("Cabeçalho", "Título \"WFC HUD\" e indicador ao vivo no topo.");
            ckAccentBar = StyleCk("Faixa lateral", "Barra vertical de destaque no modo vertical.");
            ckDots = StyleCk("Pontos de status", "Bolinha colorida antes de cada linha.");
            ckLoadBars = StyleCk("Barras de carga", "Barra fina sob CPU, GPU, VRAM e RAM.");
            ckByLoad = StyleCk("Cores por carga", "Verde, âmbar e vermelho conforme uso e temperatura.");
            ckSpark = StyleCk("Gráficos de histórico", "Mini-gráfico dos últimos segundos (modo vertical).");
            Grid(0, ref y, ckBorder, ckHeader, ckAccentBar, ckDots, ckLoadBars, ckByLoad, ckSpark);

            Section(0, ref y, "Alertas de temperatura", "Define quando os valores de CPU e GPU mudam para âmbar (atenção) e vermelho (crítico).");
            lblTempWarn = new Label { Text = "Atenção (72 °C)", ForeColor = Theme.Muted, BackColor = Theme.Bg, Tag = "muted" };
            AddAt(0, lblTempWarn, 0, y, 250, 18);
            tbTempWarn = new DarkSlider { Minimum = 50, Maximum = 90, Value = 72, BackColor = Theme.Bg };
            AddAt(0, tbTempWarn, 0, y + 18, 250, 26);
            tbTempWarn.ValueChanged += delegate
            {
                if (loadingUi) return;
                cfg.TempWarnC = tbTempWarn.Value;
                if (cfg.TempCritC < cfg.TempWarnC + 5) { cfg.TempCritC = Math.Min(105, cfg.TempWarnC + 5); tbTempCrit.Value = cfg.TempCritC; lblTempCrit.Text = "Crítico (" + cfg.TempCritC + " °C)"; }
                lblTempWarn.Text = "Atenção (" + cfg.TempWarnC + " °C)";
                ApplyLive();
            };

            lblTempCrit = new Label { Text = "Crítico (85 °C)", ForeColor = Theme.Muted, BackColor = Theme.Bg, Tag = "muted" };
            AddAt(0, lblTempCrit, 270, y, 250, 18);
            tbTempCrit = new DarkSlider { Minimum = 60, Maximum = 105, Value = 85, BackColor = Theme.Bg };
            AddAt(0, tbTempCrit, 270, y + 18, 250, 26);
            tbTempCrit.ValueChanged += delegate
            {
                if (loadingUi) return;
                cfg.TempCritC = Math.Max(cfg.TempWarnC + 5, tbTempCrit.Value);
                lblTempCrit.Text = "Crítico (" + cfg.TempCritC + " °C)";
                ApplyLive();
            };
            y += 52;

            // ---- TAB 1: Métricas na tela
            y = 4;
            Section(1, ref y, "Desempenho no jogo", "FPS real medido pelos eventos de apresentação de quadros (requer administrador).");
            ckFps = Ck("FPS", "FPS real medido por ETW (DXGI/D3D9) ou RTSS.");
            ckFpsLow = Ck("1% low", "Média dos 1% piores quadros.");
            ckFt = Ck("Tempo de quadro", "Média e pior quadro, em ms.");
            ckGraph = Ck("Gráfico de quadros", "Últimos quadros; a linha pontilhada marca 60 FPS.");
            ckHz = Ck("Taxa da tela (Hz)", "Taxa de atualização do monitor.");
            ckTarget = Ck("Nome do jogo", "Mostra o processo que está sendo medido.");
            Grid(1, ref y, ckFps, ckFpsLow, ckFt, ckGraph, ckHz, ckTarget);

            Section(1, ref y, "Processador", "Uso e clock por thread vêm do Windows. Temp. por núcleo exige LibreHardwareMonitor.");
            ckCpu = Ck("Uso total (%)", "");
            ckCpuC = Ck("Clock (MHz)", "Frequência real = base x % de desempenho.");
            ckCpuT = Ck("Temperatura", "Sensor do pacote via LibreHardwareMonitor ou zona térmica ACPI (~).");
            ckCoreBars = Ck("Barras por thread", "Uma barra para cada thread lógica.");
            ckCoreList = Ck("Lista por thread", "Uso e clock de cada thread (até 32).");
            ckCoreTemp = Ck("Temp. por núcleo", "Exige LibreHardwareMonitor/OpenHardwareMonitor aberto.");
            Grid(1, ref y, ckCpu, ckCpuC, ckCpuT, ckCoreBars, ckCoreList, ckCoreTemp);

            Section(1, ref y, "Placa de vídeo", "Uso e VRAM vêm do Windows. Sensores extras usam driver NVIDIA (NVML).");
            ckGpu = Ck("Uso (%)", "");
            ckGpuC = Ck("Clock GPU (MHz)", "Somente NVIDIA.");
            ckGpuMemClk = Ck("Clock VRAM (MHz)", "Frequência da memória de vídeo (somente NVIDIA).");
            ckGpuT = Ck("Temperatura", "NVIDIA ou LibreHardwareMonitor.");
            ckVram = Ck("VRAM", "");
            ckVramPct = Ck("VRAM (%)", "Mostra percentual de uso junto com o tamanho da VRAM.");
            ckGpuPow = Ck("Consumo (W)", "Somente NVIDIA com sensor de potência.");
            ckGpuFan = Ck("Ventoinha (%)", "Somente NVIDIA com sensor de ventoinha.");
            Grid(1, ref y, ckGpu, ckGpuC, ckGpuMemClk, ckGpuT, ckVram, ckVramPct, ckGpuPow, ckGpuFan);

            Section(1, ref y, "Sistema", "Memória, armazenamento, rede e relógio.");
            ckRam = Ck("Memória RAM", "");
            ckDisk = Ck("Temp. do SSD/HD", "Quando o disco informa temperatura ao Windows.");
            ckDiskAct = Ck("Atividade do disco", "Percentual de tempo ocupado.");
            ckNet = Ck("Rede (↓ ↑)", "Velocidade de download e upload das interfaces ativas.");
            ckUp = Ck("Tempo de HUD", "");
            ckClock = Ck("Relógio", "");
            Grid(1, ref y, ckRam, ckDisk, ckDiskAct, ckNet, ckUp, ckClock);

            // ---- TAB 2: Comportamento & FPS
            y = 4;
            Section(2, ref y, "Comportamento", "A HUD roda em processo próprio e continua funcionando mesmo após fechar esta janela.");
            lblHudState = new Label { Text = "HUD desligada.", ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.8f, FontStyle.Regular), Tag = "muted" };
            AddAt(2, lblHudState, 0, y, 560, 20, true); y += 26;

            cbRefresh = MakeCombo(2, 0, y, 150, "Atualização", new[] { "100 ms", "200 ms", "250 ms", "500 ms", "1000 ms", "2000 ms" });
            cbRefresh.SelectedIndexChanged += delegate { if (!loadingUi) { cfg.RefreshMs = int.Parse(cbRefresh.SelectedItem.ToString().Replace(" ms", "")); ApplyLive(); } };
            string[] mons = new string[Screen.AllScreens.Length];
            for (int i = 0; i < mons.Length; i++) mons[i] = (i == 0 ? "Principal" : "Monitor " + (i + 1));
            cbMonitor = MakeCombo(2, 162, y, 150, "Monitor da HUD", mons);
            cbMonitor.SelectedIndexChanged += delegate { if (!loadingUi) { cfg.MonitorIndex = Math.Max(0, cbMonitor.SelectedIndex); ApplyLive(); } };

            Label lh = new Label { Text = "Atalho (mostrar/ocultar)", ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.5f, FontStyle.Regular), Tag = "muted" };
            AddAt(2, lh, 324, y, 170, 18);
            Panel hkHost = new Panel { BackColor = Theme.Panel2, Tag = "panel2" };
            hkHost.Paint += delegate(object s, PaintEventArgs pe) { using (Pen p = new Pen(Theme.Border)) pe.Graphics.DrawRectangle(p, 0, 0, hkHost.Width - 1, hkHost.Height - 1); };
            tbHotkey = new TextBox { BorderStyle = BorderStyle.None, BackColor = Theme.Panel2, ForeColor = Theme.Text, Font = Theme.F(9.3f, FontStyle.Regular) };
            hkHost.Controls.Add(tbHotkey);
            hkHost.Resize += delegate { tbHotkey.SetBounds(Theme.Px(8), (hkHost.Height - tbHotkey.Height) / 2, Math.Max(20, hkHost.Width - Theme.Px(16)), tbHotkey.Height); };
            AddAt(2, hkHost, 324, y + 18, 165, 28);
            tbHotkey.Leave += delegate
            {
                uint m, v;
                if (HotkeySpec.TryParse(tbHotkey.Text, out m, out v)) { cfg.Hotkey = tbHotkey.Text.Trim(); ApplyLive(); }
                else { Info(this, "Atalho inválido. Use modificador + tecla, por exemplo: Ctrl+Alt+F10."); tbHotkey.Text = cfg.Hotkey; }
            };
            y += 58;

            ckHotkey = new DarkCheck { Text = "Atalho global ativo", ForeColor = Theme.Text, BackColor = Theme.Bg };
            AddAt(2, ckHotkey, 0, y, 190, 24);
            ckHotkey.CheckedChanged += delegate { if (!loadingUi) { cfg.HotkeyEnabled = ckHotkey.Checked; ApplyLive(); } };
            ckAuto = new DarkCheck { Text = "Iniciar com o Windows", ForeColor = Theme.Text, BackColor = Theme.Bg };
            AddAt(2, ckAuto, 200, y, 210, 24);
            ckAuto.CheckedChanged += delegate
            {
                if (loadingUi) return;
                string err = HudHost.SetAutostart(ckAuto.Checked, cfg.RunElevated);
                if (err != null) { Info(this, err); loadingUi = true; ckAuto.Checked = HudHost.IsAutostart(); loadingUi = false; }
                else { cfg.AutoStart = ckAuto.Checked; cfg.Save(); Toast(ckAuto.Checked ? "HUD configurada para iniciar com o Windows" : "Início automático da HUD removido", ToastKind.Info); }
            };
            y += 28;
            ckElev = new DarkCheck { Text = "Executar como administrador (necessário para medir FPS real)", ForeColor = Theme.Text, BackColor = Theme.Bg };
            AddAt(2, ckElev, 0, y, 460, 24);
            ckElev.CheckedChanged += delegate { if (!loadingUi) { cfg.RunElevated = ckElev.Checked; ApplyLive(); } };
            y += 42;

            Section(2, ref y, "Limitador de FPS (RTSS)", "Define o limite máximo de quadros via RivaTuner Statistics Server.");
            lblFpsInfo = new Label { Text = "Verificando RTSS...", ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.6f, FontStyle.Regular), Tag = "muted" };
            AddAt(2, lblFpsInfo, 0, y, 560, 20, true); y += 26;

            Panel fpsHost = new Panel { BackColor = Theme.Panel2, Tag = "panel2" };
            fpsHost.Paint += delegate(object s, PaintEventArgs pe) { using (Pen p = new Pen(Theme.Border)) pe.Graphics.DrawRectangle(p, 0, 0, fpsHost.Width - 1, fpsHost.Height - 1); };
            cbFps = new TextBox { BorderStyle = BorderStyle.None, BackColor = Theme.Panel2, ForeColor = Theme.Text, Text = "60", Font = Theme.F(9.5f, FontStyle.Regular) };
            fpsHost.Controls.Add(cbFps);
            fpsHost.Resize += delegate { cbFps.SetBounds(Theme.Px(8), (fpsHost.Height - cbFps.Height) / 2, Math.Max(20, fpsHost.Width - Theme.Px(16)), cbFps.Height); };
            tip.SetToolTip(cbFps, "Limite em quadros por segundo. 0 = ilimitado.");
            AddAt(2, fpsHost, 0, y, 90, 28);
            Label lfps = new Label { Text = "FPS (0 = ilimitado)", ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.6f, FontStyle.Regular), Tag = "muted" };
            AddAt(2, lfps, 98, y + 5, 140, 20);

            FlatBtn btnApplyFps = new FlatBtn("Aplicar limite", 1, Ico.Check);
            btnApplyFps.Click += delegate { ApplyFpsLimit(); };
            AddAt(2, btnApplyFps, 244, y - 1, 140, 30);

            FlatBtn btnDisp = new FlatBtn("Configurações de tela", 0, Ico.External);
            btnDisp.Click += delegate { try { Process.Start(new ProcessStartInfo("ms-settings:display-advanced") { UseShellExecute = true }); } catch { } };
            AddAt(2, btnDisp, 394, y - 1, 175, 30);
        }

        void LoadProfilesCombo()
        {
            loadingUi = true;
            cbProfile.Items.Clear();
            foreach (string k in OverlayConfig.LoadProfiles().Keys) cbProfile.Items.Add(k);
            loadingUi = false;
        }

        void SyncCornerBtns()
        {
            if (cfg == null) return;
            for (int i = 0; i < cornerBtns.Length; i++)
                if (cornerBtns[i] != null) { cornerBtns[i].Active = cfg.Corner == CornerKeys[i]; cornerBtns[i].Invalidate(); }
        }

        public override void RefreshTheme() { SyncFromConfig(); SyncCornerBtns(); preview.Invalidate(); base.RefreshTheme(); }

        void SyncFromConfig()
        {
            if (cfg == null) return;
            loadingUi = true;
            cbPreset.SelectedItem = cfg.Preset;
            if (cbPreset.SelectedIndex < 0) cbPreset.SelectedItem = "Personalizada";
            { int ci = Array.IndexOf(CornerKeys, cfg.Corner); cbCorner.SelectedIndex = ci < 0 ? 0 : ci; }
            SyncCornerBtns();
            cbFont.SelectedItem = cfg.FontFamily;
            cbAccent.SelectedItem = cfg.AccentName;
            { int bi = Array.IndexOf(BgKeys, cfg.BgStyle); cbBg.SelectedIndex = bi < 0 ? 0 : bi; }
            tbHex.Text = cfg.AccentHex ?? "";
            tbCorner.Value = Math.Max(0, Math.Min(20, cfg.CornerRadius)); lblCorner.Text = "Cantos (" + tbCorner.Value + " px)";
            tbScale.Value = Math.Max(70, Math.Min(200, cfg.ScalePct)); lblScale.Text = "Escala geral (" + tbScale.Value + "%)";
            ckBorder.Checked = cfg.ShowBorder; ckHeader.Checked = cfg.ShowHeader; ckAccentBar.Checked = cfg.ShowAccentBar; ckDots.Checked = cfg.ShowDots; ckLoadBars.Checked = cfg.ShowLoadBars; ckByLoad.Checked = cfg.ColorByLoad; ckSpark.Checked = cfg.ShowSparklines;
            cbSmooth.SelectedIndex = Math.Max(0, Math.Min(2, cfg.Smoothing));
            cbShadow.SelectedIndex = Math.Max(0, Math.Min(2, cfg.TextShadow));
            tbTempWarn.Value = Math.Max(50, Math.Min(90, cfg.TempWarnC)); lblTempWarn.Text = "Atenção (" + tbTempWarn.Value + " °C)";
            tbTempCrit.Value = Math.Max(60, Math.Min(105, cfg.TempCritC)); lblTempCrit.Text = "Crítico (" + tbTempCrit.Value + " °C)";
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
            ckGpu.Checked = cfg.ShowGpu; ckGpuT.Checked = cfg.ShowGpuTemp; ckGpuC.Checked = cfg.ShowGpuClock; ckGpuMemClk.Checked = cfg.ShowGpuMemClock;
            ckVram.Checked = cfg.ShowVram; ckVramPct.Checked = cfg.ShowVramPct; ckRam.Checked = cfg.ShowRam; ckDisk.Checked = cfg.ShowDiskTemp;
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
            cfg.ShowGpu = ckGpu.Checked; cfg.ShowGpuTemp = ckGpuT.Checked; cfg.ShowGpuClock = ckGpuC.Checked; cfg.ShowGpuMemClock = ckGpuMemClk.Checked;
            cfg.ShowVram = ckVram.Checked; cfg.ShowVramPct = ckVramPct.Checked; cfg.ShowRam = ckRam.Checked; cfg.ShowDiskTemp = ckDisk.Checked;
            cfg.ShowUptime = ckUp.Checked;
            cfg.ShowCoreBars = ckCoreBars.Checked; cfg.ShowCoreList = ckCoreList.Checked; cfg.ShowCoreTemp = ckCoreTemp.Checked;
            cfg.ShowGpuPower = ckGpuPow.Checked; cfg.ShowGpuFan = ckGpuFan.Checked; cfg.ShowNet = ckNet.Checked; cfg.ShowDiskActivity = ckDiskAct.Checked;
        }

        void ApplyLive()
        {
            preview.Config = cfg;
            preview.Invalidate();
            saveDebounce.Stop();
            saveDebounce.Start();
        }

        void SaveNewProfile()
        {
            using (Form f = new Form())
            {
                f.Text = "Salvar Perfil HUD"; f.StartPosition = FormStartPosition.CenterParent;
                f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MaximizeBox = false; f.MinimizeBox = false; f.ShowInTaskbar = false;
                f.ClientSize = new Size(Theme.Px(380), Theme.Px(140));
                f.BackColor = Theme.Panel; f.ForeColor = Theme.Text; f.Font = Theme.F(9.5f, FontStyle.Regular);
                f.KeyPreview = true;
                f.KeyDown += delegate(object s, KeyEventArgs ke) { if (ke.KeyCode == Keys.Escape) { f.DialogResult = DialogResult.Cancel; f.Close(); } };
                Label l = new Label { Text = "Nome do perfil:", BackColor = Theme.Panel, ForeColor = Theme.Text, AutoSize = false };
                l.SetBounds(Theme.Px(18), Theme.Px(14), Theme.Px(344), Theme.Px(20));
                f.Controls.Add(l);
                TextBox tb;
                DialogUi.StyledTextBox(f, Theme.Px(18), Theme.Px(38), Theme.Px(344), Theme.Px(30), "Meu Perfil", out tb);
                FlatBtn ok = new FlatBtn("Salvar", 1, Ico.Check);
                ok.SetBounds(Theme.Px(176), Theme.Px(86), Theme.Px(90), Theme.Px(34));
                ok.Click += delegate { if (tb.Text.Trim() != "") { f.DialogResult = DialogResult.OK; f.Close(); } };
                FlatBtn cancel = new FlatBtn("Cancelar", 0);
                cancel.SetBounds(Theme.Px(274), Theme.Px(86), Theme.Px(88), Theme.Px(34));
                cancel.Click += delegate { f.DialogResult = DialogResult.Cancel; f.Close(); };
                f.Controls.Add(ok); f.Controls.Add(cancel);
                f.HandleCreated += delegate { Theme.DarkTitle(f); };
                if (f.ShowDialog(this) == DialogResult.OK && tb.Text.Trim() != "")
                {
                    string nm = tb.Text.Trim();
                    OverlayConfig.SaveProfile(nm, cfg);
                    LoadProfilesCombo();
                    cbProfile.SelectedItem = nm;
                    Toast("Perfil '" + nm + "' salvo");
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
            Toast("Limite definido: " + (fps == 0 ? "Ilimitado" : fps + " FPS"));
        }
    }
}

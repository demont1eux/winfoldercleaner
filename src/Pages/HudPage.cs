using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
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

        public HudPreviewBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            Theme.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Theme.Px(10), Color.FromArgb(14, 18, 26), Theme.Border);
            Theme.Draw(g, "PRÉVIA DA HUD  ·  FPS vem da HUD ligada", Theme.F(8f, FontStyle.Bold), Theme.Muted, new Rectangle(Theme.Px(14), Theme.Px(10), Width - Theme.Px(28), Theme.Px(18)), StringAlignment.Near, StringAlignment.Center);

            if (Config == null) return;
            OverlayForm.BuildLines(Config, Snap, Fps, Reading, FpsError, DateTime.Now - started, lines);
            Size sz = OverlayForm.MeasureHudSize(this, Config, lines);
            int maxW = Math.Max(100, Width - Theme.Px(28));
            int maxH = Math.Max(40, Height - Theme.Px(44));
            int w = Math.Min(sz.Width, maxW);
            int h = Math.Min(sz.Height, maxH);
            int x = (Width - w) / 2;
            int y = Theme.Px(32) + (maxH - h) / 2;
            OverlayForm.PaintHud(g, new Rectangle(x, y, w, h), Config, lines);
        }
    }

    // Aba exclusiva HUD: configuração completa da sobreposição em tela, perfis,
    // prévia ao vivo, arrastar livremente e limitador de FPS.
    public class HudPage : ListPage
    {
        readonly Panel host = new Panel();
        readonly HudPreviewBox preview = new HudPreviewBox();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        OverlayConfig cfg;
        bool loadingUi;

        FlatBtn btnToggle, btnDrag, btnSaveProf, btnReset;
        ComboBox cbPreset, cbProfile, cbCorner, cbFont, cbAccent, cbFps, cbRefresh, cbMonitor;
        TextBox tbHotkey;
        CheckBox ckHotkey, ckElev, ckAuto, ckFpsLow, ckGraph, ckHz, ckTarget;
        Label lblHudState;
        TrackBar tbOpacity, tbFont, tbSpacing;
        Label lblOp, lblFn, lblSp, lblFpsInfo;
        CheckBox ckHoriz, ckFps, ckFt, ckCpu, ckCpuT, ckCpuC, ckGpu, ckGpuT, ckGpuC, ckVram, ckRam, ckDisk, ckUp, ckClock;

        public HudPage() : base("HUD", "Sobreposição de telemetria configurável em tempo real sobre jogos e aplicativos")
        {
            Search.Visible = false; List.Visible = false; Detail.Visible = false; Chips.Visible = false;   // a faixa de chips vazia cobria o topo da área de opções
            host.BackColor = Theme.Bg;
            host.AutoScroll = true;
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
            timer.Interval = 1000;
            timer.Tick += delegate { if (Visible) { SyncToggleBtn(); PollPreview(); } };
            VisibleChanged += delegate { if (Visible) { BeginInvoke(new Action(delegate { host.AutoScrollPosition = new Point(0, 0); host.PerformLayout(); })); PollPreview(); timer.Start(); } else timer.Stop(); };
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

        void LayoutInner()
        {
            int w = host.ClientSize.Width;
            if (w < 200) return;
            int leftW = Math.Max(Theme.Px(340), (int)(w * 0.42));
            int rightX = leftW + Theme.Px(16);
            preview.SetBounds(0, 0, leftW, Math.Max(Theme.Px(340), host.ClientSize.Height - Theme.Px(8)));
            foreach (Control c in host.Controls)
            {
                if (c != preview && c.Tag is Point)
                {
                    Point p = (Point)c.Tag;
                    c.Location = new Point(rightX + p.X + host.AutoScrollPosition.X, p.Y + host.AutoScrollPosition.Y);   // respeita a rolagem atual
                }
            }
        }

        void AddAt(Control c, int rx, int ry, int w, int h)
        {
            c.Tag = new Point(rx, ry);
            c.Size = new Size(Theme.Px(w), Theme.Px(h));
            host.Controls.Add(c);
        }

        ComboBox MakeCombo(int rx, int ry, int w, string label, string[] items)
        {
            Label l = new Label { Text = label, ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.5f, FontStyle.Regular) };
            AddAt(l, rx, ry, w, 18);
            ComboBox cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Theme.Panel2, ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat };
            cb.Items.AddRange(items);
            AddAt(cb, rx, ry + Theme.Px(18), w, 26);
            return cb;
        }

        CheckBox MakeCk(int rx, int ry, string text)
        {
            CheckBox ck = new CheckBox { Text = text, ForeColor = Theme.Text, BackColor = Theme.Bg };
            AddAt(ck, rx, ry, 160, 22);
            ck.CheckedChanged += delegate { if (!loadingUi) { ReadToConfig(); cfg.Preset = "Personalizada"; cbPreset.SelectedItem = "Personalizada"; ApplyLive(); } };
            return ck;
        }

        void BuildUi()
        {
            host.Controls.Add(preview);
            int y = 0;

            cbPreset = MakeCombo(0, y, 150, "Layout / Predefinição:", new[] { "Completa", "Compacta", "Minimalista", "Personalizada" });
            cbPreset.SelectedIndexChanged += delegate
            {
                if (loadingUi) return;
                string s = cbPreset.SelectedItem as string;
                if (s != null && s != "Personalizada") { cfg.ApplyPreset(s); SyncFromConfig(); ApplyLive(); }
            };

            cbProfile = MakeCombo(Theme.Px(160), y, 150, "Perfis salvos:", new string[0]);
            cbProfile.SelectedIndexChanged += delegate
            {
                if (loadingUi) return;
                string name = cbProfile.SelectedItem as string;
                var d = OverlayConfig.LoadProfiles();
                if (name != null && d.ContainsKey(name)) { cfg = d[name]; SyncFromConfig(); ApplyLive(); }
            };

            btnSaveProf = new FlatBtn("Salvar perfil", 1, Ico.Plus);
            btnSaveProf.Click += delegate { SaveNewProfile(); };
            AddAt(btnSaveProf, Theme.Px(318), y + Theme.Px(16), 112, 28);

            btnReset = new FlatBtn("Restaurar padrão", 0, Ico.Refresh);
            btnReset.Click += delegate { cfg.ResetDefaults(); SyncFromConfig(); ApplyLive(); };
            AddAt(btnReset, Theme.Px(436), y + Theme.Px(16), 148, 28);
            y += Theme.Px(54);

            cbCorner = MakeCombo(0, y, 145, "Posição na tela:", new[] { "TopLeft", "TopRight", "BottomLeft", "BottomRight", "Custom" });
            cbCorner.SelectedIndexChanged += delegate { if (!loadingUi) { cfg.Corner = cbCorner.SelectedItem.ToString(); ApplyLive(); } };

            cbFont = MakeCombo(Theme.Px(156), y, 145, "Fonte:", new[] { "Consolas", "Segoe UI" });
            cbFont.SelectedIndexChanged += delegate { if (!loadingUi) { cfg.FontFamily = cbFont.SelectedItem.ToString(); ApplyLive(); } };

            cbAccent = MakeCombo(Theme.Px(312), y, 145, "Cor de destaque:", new[] { "Ciano", "Verde", "Ambar", "Coral", "Branco", "Roxo" });
            cbAccent.SelectedIndexChanged += delegate { if (!loadingUi) { cfg.AccentName = cbAccent.SelectedItem.ToString(); ApplyLive(); } };

            ckHoriz = new CheckBox { Text = "Horizontal", ForeColor = Theme.Text, BackColor = Theme.Bg };
            AddAt(ckHoriz, Theme.Px(470), y + Theme.Px(20), 120, 22);
            ckHoriz.CheckedChanged += delegate { if (!loadingUi) { cfg.Horizontal = ckHoriz.Checked; ApplyLive(); } };
            y += Theme.Px(56);

            lblOp = new Label { Text = "Opacidade (86%):", ForeColor = Theme.Muted, BackColor = Theme.Bg };
            AddAt(lblOp, 0, y, 180, 18);
            tbOpacity = new TrackBar { AutoSize = false, Minimum = 40, Maximum = 96, Value = 86, TickStyle = TickStyle.None, BackColor = Theme.Bg };
            AddAt(tbOpacity, 0, y + Theme.Px(18), 180, 26);
            tbOpacity.ValueChanged += delegate { if (!loadingUi) { cfg.OpacityPct = tbOpacity.Value; lblOp.Text = "Opacidade (" + tbOpacity.Value + "%):"; ApplyLive(); } };

            lblFn = new Label { Text = "Tamanho fonte (10):", ForeColor = Theme.Muted, BackColor = Theme.Bg };
            AddAt(lblFn, Theme.Px(195), y, 180, 18);
            tbFont = new TrackBar { AutoSize = false, Minimum = 8, Maximum = 16, Value = 10, TickStyle = TickStyle.None, BackColor = Theme.Bg };
            AddAt(tbFont, Theme.Px(195), y + Theme.Px(18), 180, 26);
            tbFont.ValueChanged += delegate { if (!loadingUi) { cfg.FontSize = tbFont.Value; lblFn.Text = "Tamanho fonte (" + tbFont.Value + "):"; ApplyLive(); } };

            lblSp = new Label { Text = "Espaçamento (4px):", ForeColor = Theme.Muted, BackColor = Theme.Bg };
            AddAt(lblSp, Theme.Px(390), y, 180, 18);
            tbSpacing = new TrackBar { AutoSize = false, Minimum = 0, Maximum = 14, Value = 4, TickStyle = TickStyle.None, BackColor = Theme.Bg };
            AddAt(tbSpacing, Theme.Px(390), y + Theme.Px(18), 180, 26);
            tbSpacing.ValueChanged += delegate { if (!loadingUi) { cfg.Spacing = tbSpacing.Value; lblSp.Text = "Espaçamento (" + tbSpacing.Value + "px):"; ApplyLive(); } };
            y += Theme.Px(54);

            Label hElems = new Label { Text = "ELEMENTOS EXIBIDOS NA HUD", ForeColor = Theme.Accent, BackColor = Theme.Bg, Font = Theme.F(8.5f, FontStyle.Bold) };
            AddAt(hElems, 0, y, 400, 18); y += Theme.Px(22);

            ckFps = MakeCk(0, y, "FPS real (Present)");
            ckFpsLow = MakeCk(Theme.Px(170), y, "1% low");
            ckFt = MakeCk(Theme.Px(340), y, "Frame time real"); y += Theme.Px(26);

            ckGraph = MakeCk(0, y, "Gráfico de frame time");
            ckHz = MakeCk(Theme.Px(170), y, "Taxa da tela (Hz)");
            ckTarget = MakeCk(Theme.Px(340), y, "Nome do jogo"); y += Theme.Px(26);

            ckClock = MakeCk(0, y, "Relógio"); y += Theme.Px(26);

            ckCpu = MakeCk(0, y, "Uso da CPU (%)");
            ckCpuT = MakeCk(Theme.Px(170), y, "Temp CPU (°C)");
            ckCpuC = MakeCk(Theme.Px(340), y, "Clock CPU (MHz)"); y += Theme.Px(26);

            ckGpu = MakeCk(0, y, "Uso da GPU (%)");
            ckGpuT = MakeCk(Theme.Px(170), y, "Temp GPU (°C)");
            ckGpuC = MakeCk(Theme.Px(340), y, "Clock GPU (MHz)"); y += Theme.Px(26);

            ckVram = MakeCk(0, y, "VRAM utilizada");
            ckRam = MakeCk(Theme.Px(170), y, "RAM utilizada");
            ckDisk = MakeCk(Theme.Px(340), y, "Temp SSD/Disco"); y += Theme.Px(26);

            ckUp = MakeCk(0, y, "Tempo de execução"); y += Theme.Px(34);

            Label hBeh = new Label { Text = "COMPORTAMENTO DA HUD (PROCESSO INDEPENDENTE)", ForeColor = Theme.Accent, BackColor = Theme.Bg, Font = Theme.F(8.5f, FontStyle.Bold) };
            AddAt(hBeh, 0, y, 520, 18); y += Theme.Px(22);

            lblHudState = new Label { Text = "HUD desligada.", ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.5f, FontStyle.Regular) };
            AddAt(lblHudState, 0, y, 620, 18); y += Theme.Px(24);

            cbRefresh = MakeCombo(0, y, 145, "Atualização:", new[] { "250 ms", "500 ms", "1000 ms", "2000 ms" });
            cbRefresh.SelectedIndexChanged += delegate { if (!loadingUi) { cfg.RefreshMs = int.Parse(cbRefresh.SelectedItem.ToString().Replace(" ms", "")); ApplyLive(); } };
            string[] mons = new string[Screen.AllScreens.Length];
            for (int i = 0; i < mons.Length; i++) mons[i] = (i == 0 ? "Principal" : "Monitor " + (i + 1));
            cbMonitor = MakeCombo(Theme.Px(156), y, 145, "Monitor da HUD:", mons);
            cbMonitor.SelectedIndexChanged += delegate { if (!loadingUi) { cfg.MonitorIndex = Math.Max(0, cbMonitor.SelectedIndex); ApplyLive(); } };
            Label lh = new Label { Text = "Atalho (mostrar/ocultar):", ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.5f, FontStyle.Regular) };
            AddAt(lh, Theme.Px(312), y, 160, 18);
            tbHotkey = new TextBox { BackColor = Theme.Panel2, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
            AddAt(tbHotkey, Theme.Px(312), y + Theme.Px(18), 150, 26);
            tbHotkey.Leave += delegate
            {
                uint m, v;
                if (HotkeySpec.TryParse(tbHotkey.Text, out m, out v)) { cfg.Hotkey = tbHotkey.Text.Trim(); ApplyLive(); }
                else { Info(this, "Atalho inválido. Use modificador + tecla, por exemplo: Ctrl+Alt+F10."); tbHotkey.Text = cfg.Hotkey; }
            };
            y += Theme.Px(54);

            ckHotkey = new CheckBox { Text = "Atalho global ativo", ForeColor = Theme.Text, BackColor = Theme.Bg };
            AddAt(ckHotkey, 0, y, 170, 22);
            ckHotkey.CheckedChanged += delegate { if (!loadingUi) { cfg.HotkeyEnabled = ckHotkey.Checked; ApplyLive(); } };
            ckElev = new CheckBox { Text = "Iniciar como administrador (necessário p/ FPS real)", ForeColor = Theme.Text, BackColor = Theme.Bg };
            AddAt(ckElev, Theme.Px(176), y, 380, 22);
            ckElev.CheckedChanged += delegate { if (!loadingUi) { cfg.RunElevated = ckElev.Checked; ApplyLive(); } };
            y += Theme.Px(26);
            ckAuto = new CheckBox { Text = "Iniciar a HUD com o Windows", ForeColor = Theme.Text, BackColor = Theme.Bg };
            AddAt(ckAuto, 0, y, 260, 22);
            ckAuto.CheckedChanged += delegate
            {
                if (loadingUi) return;
                string err = HudHost.SetAutostart(ckAuto.Checked, cfg.RunElevated);
                if (err != null) { Info(this, err); loadingUi = true; ckAuto.Checked = HudHost.IsAutostart(); loadingUi = false; }
                else { cfg.AutoStart = ckAuto.Checked; cfg.Save(); }
            };
            y += Theme.Px(34);

            Label hFps = new Label { Text = "LIMITADOR DE FPS (RTSS)", ForeColor = Theme.Accent, BackColor = Theme.Bg, Font = Theme.F(8.5f, FontStyle.Bold) };
            AddAt(hFps, 0, y, 400, 18); y += Theme.Px(20);

            lblFpsInfo = new Label { Text = "Verificando RTSS...", ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.5f, FontStyle.Regular) };
            AddAt(lblFpsInfo, 0, y, 560, 18); y += Theme.Px(22);

            cbFps = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, BackColor = Theme.Panel2, ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat };
            cbFps.Items.AddRange(new object[] { "Ilimitado (0)", "30", "60", "90", "120", "144", "165", "240" });
            cbFps.Text = "60";
            AddAt(cbFps, 0, y, 135, 26);

            FlatBtn btnApplyFps = new FlatBtn("Aplicar limite FPS", 1, Ico.Check);
            btnApplyFps.Click += delegate { ApplyFpsLimit(); };
            AddAt(btnApplyFps, Theme.Px(146), y - 1, 150, 28);

            FlatBtn btnDisp = new FlatBtn("Config. Tela Windows", 0, Ico.External);
            btnDisp.Click += delegate { try { Process.Start(new ProcessStartInfo("ms-settings:display-advanced") { UseShellExecute = true }); } catch { } };
            AddAt(btnDisp, Theme.Px(306), y - 1, 165, 28);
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
            ckHoriz.Checked = cfg.Horizontal;
            tbOpacity.Value = Math.Max(40, Math.Min(96, cfg.OpacityPct));
            lblOp.Text = "Opacidade (" + tbOpacity.Value + "%):";
            tbFont.Value = Math.Max(8, Math.Min(16, (int)cfg.FontSize));
            lblFn.Text = "Tamanho fonte (" + tbFont.Value + "):";
            tbSpacing.Value = Math.Max(0, Math.Min(14, cfg.Spacing));
            lblSp.Text = "Espaçamento (" + tbSpacing.Value + "px):";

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

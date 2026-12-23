using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    public class HudLine
    {
        public string Key = "";
        public string Value = "";
        public Color Color = Theme.Text;
        public double Pct = -1;  // 0..100 para barra de carga inline (-1 = sem barra)
        public double[] Bars;    // % de uso por thread lógica (0..100); desenhado como barras verticais
        public double[] Graph;   // frame times (ms) reais; quando preenchido a linha é desenhada como gráfico
        public double[] Spark;   // v3.1: histórico recente do percentual (mini-gráfico sob a linha)
    }

    // Sobreposição (HUD) flutuante transparente. Roda no processo próprio da HUD (HudHost), independente da janela principal.
    // Modo normal: click-through (WS_EX_TRANSPARENT) sobre jogos/apps, sem injetar DLL.
    // Modo desbloqueado: permite arrastar livremente para qualquer ponto da tela.
    public class OverlayForm : Form
    {
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll", SetLastError = true)] static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll", SetLastError = true)] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll", SetLastError = true)] static extern bool DeleteObject(IntPtr hObject);

        [StructLayout(LayoutKind.Sequential)] struct POINT { public int x, y; public POINT(int x, int y) { this.x = x; this.y = y; } }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; public SIZE(int cx, int cy) { this.cx = cx; this.cy = cy; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

        const int GWL_EXSTYLE = -20;
        const int WS_EX_TRANSPARENT = 0x20, WS_EX_LAYERED = 0x80000, WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10;
        const int ULW_ALPHA = 2;

        OverlayConfig cfg;
        HwSnapshot snap;
        FpsLimiterStatus fpsSt;
        FpsReading fps = new FpsReading();
        string fpsError = "";
        DateTime lastRtss = DateTime.MinValue, lastTopmost = DateTime.MinValue;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly List<HudLine> lines = new List<HudLine>();
        readonly DateTime hudStart = DateTime.Now;
        Bitmap cachedBmp;
        Size cachedSize;
        volatile bool busy, pendingTick;
        bool dragging;
        Point dragStart;

        public event Action<HudStatus> StatusChanged;

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                if (cfg == null || !cfg.UnlockedDrag) cp.ExStyle |= WS_EX_TRANSPARENT;
                return cp;
            }
        }

        public OverlayForm(OverlayConfig config)
        {
            cfg = config ?? OverlayConfig.Load();
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            timer.Tick += delegate { Tick(); };
        }

        public OverlayConfig Config { get { return cfg; } }
        public bool NeedsFps(OverlayConfig c) { return c.ShowFps || c.ShowFpsLow || c.ShowFrameTime || c.ShowFrameGraph; }

        public void ApplyConfig(OverlayConfig c)
        {
            bool needFpsBefore = cfg != null && NeedsFps(cfg);
            cfg = c;
            cfg.Sanitize();
            Cursor = cfg.UnlockedDrag ? Cursors.SizeAll : Cursors.Default;
            ApplyClickThrough();
            timer.Interval = cfg.RefreshMs;
            if (NeedsFps(cfg)) StartFps(); else if (needFpsBefore) { FpsMonitor.Stop(); fps = new FpsReading(); }
            if (!timer.Enabled) timer.Start();
            // Redesenha na hora com o último snapshot para qualquer ajuste na aba HUD aparecer imediatamente
            if (snap != null)
            {
                BuildLines(cfg, snap, fpsSt, fps, fpsError, DateTime.Now - hudStart, lines);
                ResizeAndPlace(true);
                RenderLayered();
            }
            if (busy) pendingTick = true; else Tick();
        }

        // ocultar pausa a amostragem e a coleta de FPS (a HUD escondida não consome recursos)
        public void SetShown(bool shown)
        {
            if (shown) { Show(); ApplyConfig(cfg); }
            else { timer.Stop(); try { FpsMonitor.Stop(); } catch { } fps = new FpsReading(); Hide(); }
        }

        void StartFps()
        {
            if (FpsMonitor.Running) { fpsError = ""; return; }
            fpsError = FpsMonitor.Start() ?? "";
        }

        // alterna click-through sem recriar a janela
        void ApplyClickThrough()
        {
            if (!IsHandleCreated) return;
            int ex = GetWindowLong(Handle, GWL_EXSTYLE);
            ex = cfg.UnlockedDrag ? (ex & ~WS_EX_TRANSPARENT) : (ex | WS_EX_TRANSPARENT);
            SetWindowLong(Handle, GWL_EXSTYLE, ex);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); ApplyClickThrough(); }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Stop();
            try { FpsMonitor.Stop(); } catch { }
            if (cachedBmp != null) { cachedBmp.Dispose(); cachedBmp = null; }
            base.OnFormClosed(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (cfg != null && cfg.UnlockedDrag && e.Button == MouseButtons.Left) { dragging = true; dragStart = e.Location; }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging && cfg != null && cfg.UnlockedDrag)
            {
                Location = new Point(Left + e.X - dragStart.X, Top + e.Y - dragStart.Y);
                cfg.Corner = "Custom"; cfg.PosX = Left; cfg.PosY = Top;
                cfg.MonitorIndex = Math.Max(0, Array.IndexOf(Screen.AllScreens, Screen.FromControl(this)));
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (dragging && cfg != null) { dragging = false; cfg.Save(); }
            base.OnMouseUp(e);
        }

        // v3.1: suavização dos percentuais de uso (o FPS e as temperaturas nunca passam por aqui)
        readonly Smoother smCpu = new Smoother(), smGpu = new Smoother();
        readonly List<Smoother> smCores = new List<Smoother>();
        void SmoothSnapshot(HwSnapshot s)
        {
            double a = Smoother.AlphaFor(cfg.Smoothing, cfg.RefreshMs);
            s.CpuUsagePct = Math.Round(smCpu.Next(s.CpuUsagePct, a), 1);
            if (s.GpuUsagePct.HasValue) s.GpuUsagePct = Math.Round(smGpu.Next(s.GpuUsagePct.Value, a), 1);
            if (s.CoreUsage != null)
            {
                while (smCores.Count < s.CoreUsage.Length) smCores.Add(new Smoother());
                for (int i = 0; i < s.CoreUsage.Length; i++) s.CoreUsage[i] = Math.Round(smCores[i].Next(s.CoreUsage[i], a), 1);
            }
        }

        void Tick()
        {
            if (busy || cfg == null) return;
            busy = true;
            bool needFps = NeedsFps(cfg);
            Work.Run(delegate
            {
                try
                {
                    HwMonitor.CollectDetail = cfg != null && cfg.NeedsDetail();
                    HwSnapshot s = HwMonitor.Capture(false);
                    SmoothSnapshot(s);
                    FpsLimiterStatus f = fpsSt;
                    if (f == null || (DateTime.Now - lastRtss).TotalSeconds > 5) { f = FpsLimiter.GetStatus(); lastRtss = DateTime.Now; }
                    FpsReading r = needFps ? FpsMonitor.Read(120) : new FpsReading();
                    // sem leitura própria (sem admin, Vulkan/OpenGL ou tela cheia exclusiva): usa o FPS do RTSS, a mesma fonte do Afterburner
                    if (needFps && !r.Valid) { FpsReading rt = RtssFps.Read(); if (rt.Valid) r = rt; }
                    Work.Post(this, delegate
                    {
                        busy = false;
                        if (IsDisposed) return;
                        snap = s; fpsSt = f; fps = r;
                        BuildLines(cfg, snap, fpsSt, fps, fpsError, DateTime.Now - hudStart, lines);
                        ResizeAndPlace(false);
                        RenderLayered();
                        if (pendingTick) { pendingTick = false; Tick(); }
                        // mantém a HUD acima de janelas que se promovem a topmost sem forçar recomposição todo tick
                        if ((DateTime.Now - lastTopmost).TotalSeconds >= 3)
                        {
                            lastTopmost = DateTime.Now;
                            try { SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE); } catch { }
                        }
                        if (StatusChanged != null)
                            StatusChanged(new HudStatus { FpsActive = FpsMonitor.Running, FpsError = fpsError, FpsValid = fps.Valid, Target = fps.Process,
                                Fps = fps.Valid ? fps.Fps : 0, Low1Pct = fps.Valid ? fps.Low1PctFps : 0, AvgMs = fps.Valid ? fps.AvgFrameMs : 0, MaxMs = fps.Valid ? fps.MaxFrameMs : 0,
                                Graph = fps.Valid ? fps.RecentFrameMs : new double[0] });
                    });
                }
                catch (Exception ex) { busy = false; Crash.Log("HUD", "Tick", ex); }
            });
        }

        static Color TempColor(double? t, Color def, int warnC, int critC)
        {
            if (!t.HasValue) return def;
            if (t.Value >= critC) return Theme.Red;
            if (t.Value >= warnC) return Theme.Amber;
            return Theme.Green;
        }

        public static Color LoadColor(double pct) { return pct >= 90 ? Theme.Red : (pct >= 70 ? Theme.Amber : Theme.Text); }

        public static Color FpsColor(double fps)
        {
            if (fps >= 55) return Theme.Green;
            if (fps >= 30) return Theme.Amber;
            return Theme.Red;
        }

        public static string FpsUnavailableText(string fpsError)
        {
            if (!string.IsNullOrEmpty(fpsError))
                return fpsError.IndexOf("administrador", StringComparison.OrdinalIgnoreCase) >= 0 || fpsError.IndexOf("permiss", StringComparison.OrdinalIgnoreCase) >= 0 ? "N/D (requer admin)" : "N/D (indisponível)";
            return "N/D (sem jogo ativo)";
        }

        // Monta as linhas da HUD. FPS, 1% low e frame time só aparecem com número quando existe medição real;
        // sem medição o texto é "N/D" com o motivo — nunca um valor estimado a partir da taxa do monitor.
        public static void BuildLines(OverlayConfig cfg, HwSnapshot snap, FpsLimiterStatus fpsSt, FpsReading fps, string fpsError, TimeSpan uptime, List<HudLine> outLines)
        {
            outLines.Clear();
            if (cfg == null) return;
            Color acc = cfg.AccentColor();
            Color hudText = Color.FromArgb(240, 244, 250);
            Color hudMuted = Color.FromArgb(165, 178, 198);
            bool ok = fps != null && fps.Valid;
            var blocks = new Dictionary<string, List<HudLine>>(StringComparer.OrdinalIgnoreCase);
            Action<string, HudLine> add = delegate(string key, HudLine ln)
            {
                List<HudLine> lst;
                if (!blocks.TryGetValue(key, out lst)) { lst = new List<HudLine>(); blocks[key] = lst; }
                lst.Add(ln);
            };

            if (cfg.ShowFps)
            {
                if (ok)
                    add("FPS", new HudLine { Key = "FPS", Value = fps.Fps.ToString("0") + (cfg.ShowTarget && fps.Process != "" ? " · " + fps.Process : ""), Color = FpsColor(fps.Fps) });
                else
                    add("FPS", new HudLine { Key = "FPS", Value = FpsUnavailableText(fpsError), Color = hudMuted });
            }
            if (cfg.ShowFpsLow)
                add("FPS", new HudLine { Key = "1% LOW", Value = ok && fps.Low1PctFps > 0 ? fps.Low1PctFps.ToString("0") : "N/D", Color = ok && fps.Low1PctFps > 0 ? FpsColor(fps.Low1PctFps) : hudMuted });
            if (cfg.ShowFrameTime)
                add("FPS", new HudLine { Key = "FRAME", Value = ok && fps.AvgFrameMs > 0 ? fps.AvgFrameMs.ToString("0.0") + " ms (máx " + fps.MaxFrameMs.ToString("0") + ")" : "N/D", Color = ok ? hudText : hudMuted });
            if (cfg.ShowFrameGraph && !cfg.Horizontal)
                add("FPS", new HudLine { Key = "", Value = "", Graph = ok ? fps.RecentFrameMs : new double[0] });
            if (cfg.ShowRefreshFps && fpsSt != null)
                add("FPS", new HudLine { Key = "TELA", Value = fpsSt.MonitorHz + " Hz" + (fpsSt.RtssInstalled && fpsSt.CurrentRtssLimit > 0 ? " · limite " + fpsSt.CurrentRtssLimit : ""), Color = acc });

            if (snap != null)
            {
                if (cfg.ShowGpu || cfg.ShowGpuTemp || cfg.ShowGpuClock || cfg.ShowGpuMemClock || cfg.ShowGpuPower || cfg.ShowGpuFan)
                {
                    List<string> parts = new List<string>();
                    if (cfg.ShowGpu) parts.Add(snap.GpuUsagePct.HasValue ? snap.GpuUsagePct.Value.ToString("0") + "%" : "N/D");
                    if (cfg.ShowGpuClock && snap.GpuClockMhz > 0) parts.Add(snap.GpuClockMhz + " MHz");
                    if (cfg.ShowGpuMemClock && snap.GpuMemClockMhz > 0) parts.Add("mem " + snap.GpuMemClockMhz + " MHz");
                    if (cfg.ShowGpuTemp && snap.GpuTempC.HasValue) parts.Add(snap.GpuTempC.Value.ToString("0") + "°C");
                    if (cfg.ShowGpuPower && snap.GpuPowerW.HasValue) parts.Add(snap.GpuPowerW.Value.ToString("0") + " W");
                    if (cfg.ShowGpuFan && snap.GpuFanPct.HasValue) parts.Add("fan " + snap.GpuFanPct.Value.ToString("0") + "%");
                    if (parts.Count > 0)
                        add("GPU", new HudLine { Key = "GPU", Value = string.Join(" · ", parts.ToArray()), Color = TempColor(snap.GpuTempC, acc, cfg.TempWarnC, cfg.TempCritC), Pct = snap.GpuUsagePct ?? -1 });
                }

                if (cfg.ShowVram && snap.VramTotalBytes > 0)
                {
                    double vpct = Math.Min(100.0, 100.0 * snap.VramUsedBytes / Math.Max(1L, snap.VramTotalBytes));
                    string vtxt = Fmt.Size(snap.VramUsedBytes) + " / " + Fmt.Size(snap.VramTotalBytes) + (cfg.ShowVramPct ? " (" + vpct.ToString("0") + "%)" : "");
                    add("VRAM", new HudLine { Key = "VRAM", Value = vtxt, Color = vpct >= 88 ? Theme.Red : hudText, Pct = vpct });
                }

                if (cfg.ShowCpu || cfg.ShowCpuTemp || cfg.ShowCpuClock)
                {
                    List<string> parts = new List<string>();
                    if (cfg.ShowCpu) parts.Add(snap.CpuUsagePct.ToString("0") + "%");
                    if (cfg.ShowCpuClock && snap.CpuClockMhz > 0) parts.Add(snap.CpuClockMhz + " MHz");
                    if (cfg.ShowCpuTemp)
                    {
                        if (snap.CpuTempC.HasValue) parts.Add((snap.CpuTempApprox ? "~" : "") + snap.CpuTempC.Value.ToString("0") + "°C");
                        else parts.Add("Temp N/D");
                    }
                    if (parts.Count > 0)
                        add("CPU", new HudLine { Key = "CPU", Value = string.Join(" · ", parts.ToArray()), Color = TempColor(snap.CpuTempC, acc, cfg.TempWarnC, cfg.TempCritC), Pct = snap.CpuUsagePct });
                }

                if (!cfg.Horizontal && (cfg.ShowCoreBars || cfg.ShowCoreList))
                {
                    bool has = snap.CoreUsage != null && snap.CoreUsage.Length > 0;
                    if (cfg.ShowCoreBars) add("CPU", has ? new HudLine { Key = "", Value = "", Bars = snap.CoreUsage } : new HudLine { Key = "THREADS", Value = "N/D", Color = hudMuted });
                    if (cfg.ShowCoreList && has)
                        for (int i = 0; i < snap.CoreUsage.Length && i < 32; i++)
                        {
                            int mhz = snap.CoreClockMhz != null && i < snap.CoreClockMhz.Length ? snap.CoreClockMhz[i] : 0;
                            add("CPU", new HudLine { Key = "T" + i, Value = snap.CoreUsage[i].ToString("0") + "%" + (mhz > 0 ? " · " + (mhz / 1000.0).ToString("0.00") + " GHz" : ""), Color = LoadColor(snap.CoreUsage[i]) });
                        }
                }
                if (cfg.ShowCoreTemp)
                {
                    List<string> ct = new List<string>();
                    if (snap.CoreTempC != null) foreach (double? t in snap.CoreTempC) if (t.HasValue) ct.Add(t.Value.ToString("0"));
                    if (ct.Count > 0) add("CPU", new HudLine { Key = "NÚCLEOS", Value = string.Join(" ", ct.ToArray()) + " °C", Color = hudText });
                    else add("CPU", new HudLine { Key = "NÚCLEOS", Value = "N/D (LibreHW)", Color = hudMuted });
                }

                if (cfg.ShowRam)
                    add("RAM", new HudLine { Key = "RAM", Value = Fmt.Size(snap.RamUsedBytes) + " (" + snap.RamUsagePct + "%)", Color = snap.RamUsagePct >= 88 ? Theme.Red : hudText, Pct = snap.RamUsagePct });

                if (cfg.ShowDiskActivity && snap.DiskActivityPct.HasValue)
                    add("DISCO", new HudLine { Key = "DISCO", Value = snap.DiskActivityPct.Value.ToString("0") + "% ativo", Color = LoadColor(snap.DiskActivityPct.Value), Pct = snap.DiskActivityPct.Value });
                if (cfg.ShowNet)
                    add("REDE", new HudLine { Key = "REDE", Value = snap.NetDownBps >= 0 ? "↓ " + Fmt.Size((long)snap.NetDownBps) + "/s  ↑ " + Fmt.Size((long)snap.NetUpBps) + "/s" : "medindo...", Color = hudText });

                if (cfg.ShowDiskTemp)
                {
                    foreach (DiskTempInfo d in snap.Disks)
                        if (d.TempC.HasValue)
                        {
                            add("SSD", new HudLine { Key = "SSD", Value = d.TempC.Value.ToString("0") + "°C", Color = TempColor(d.TempC, Theme.Green, 52, 60) });
                            break;
                        }
                }
            }

            if (cfg.ShowUptime)
                add("TEMPO", new HudLine { Key = "TEMPO", Value = string.Format("{0:00}:{1:00}:{2:00}", (int)uptime.TotalHours, uptime.Minutes, uptime.Seconds), Color = hudMuted });

            if (cfg.ShowClock)
                add("HORA", new HudLine { Key = "HORA", Value = DateTime.Now.ToString("HH:mm:ss"), Color = hudMuted });

            string[] order = (string.IsNullOrEmpty(cfg.MetricOrder) ? "FPS,GPU,VRAM,CPU,RAM,DISCO,REDE,SSD,TEMPO,HORA" : cfg.MetricOrder)
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            HashSet<string> emitted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in order)
            {
                string k = raw.Trim();
                List<HudLine> lst;
                if (emitted.Add(k) && blocks.TryGetValue(k, out lst)) outLines.AddRange(lst);
            }
            foreach (var kv in blocks)
                if (emitted.Add(kv.Key)) outLines.AddRange(kv.Value);

 // v3.1: histórico para os mini-gráficos
            if (cfg.ShowSparklines && !cfg.Horizontal)
                foreach (HudLine ln in outLines) if (ln.Pct >= 0 && ln.Key != "") ln.Spark = PushHistory(ln.Key, ln.Pct);

            // v3.1: sem "cores por carga" todos os valores ficam na cor do texto (as barras seguem a cor de destaque)
            if (!cfg.ColorByLoad)
            {
                int g1 = Theme.Green.ToArgb(), a1 = Theme.Amber.ToArgb(), r1 = Theme.Red.ToArgb();
                foreach (HudLine ln in outLines)
                {
                    int c = ln.Color.ToArgb();
                    if (c == g1 || c == a1 || c == r1) ln.Color = hudText;
                }
            }
        }

        Screen TargetScreen()
        {
            Screen[] all = Screen.AllScreens;
            if (cfg != null && cfg.MonitorIndex > 0 && cfg.MonitorIndex < all.Length) return all[cfg.MonitorIndex];
            return Screen.PrimaryScreen;
        }

        void ResizeAndPlace(bool forceExact = false)
        {
            if (cfg == null) return;
            Size sz = MeasureHudSize(this, cfg, lines);
            int targetW = sz.Width;
            // evita tremor horizontal de largura a cada leitura (só encolhe se diminuir mais de 18 px)
            if (!forceExact && Width > 0 && targetW < Width && Width - targetW < Theme.Px(18)) targetW = Width;
            Size finalSz = new Size(targetW, sz.Height);
            if (Size != finalSz) Size = finalSz;
            if (dragging) return;

            Rectangle area = TargetScreen().WorkingArea;
            if (cfg.Corner == "Custom")
            {
                int cx = Math.Max(area.Left, Math.Min(area.Right - finalSz.Width, cfg.PosX));
                int cy = Math.Max(area.Top, Math.Min(area.Bottom - finalSz.Height, cfg.PosY));
                Point pt = new Point(cx, cy);
                if (Location != pt) Location = pt;
                return;
            }

            int m = Theme.Px(14);
            int x = (cfg.Corner == "TopRight" || cfg.Corner == "BottomRight") ? area.Right - finalSz.Width - m : area.Left + m;
            int y = (cfg.Corner == "BottomLeft" || cfg.Corner == "BottomRight") ? area.Bottom - finalSz.Height - m : area.Top + m;
            Point dst = new Point(x, y);
            if (Location != dst) Location = dst;
        }

        // Renderização por pixel alfa (UpdateLayeredWindow) com um único Bitmap reutilizado:
        // elimina bordas pretas nos cantos arredondados e evita realocações de superfície no DWM/VRAM.
        void RenderLayered()
        {
            if (!IsHandleCreated || IsDisposed || Width <= 0 || Height <= 0 || cfg == null) return;
            if (cachedBmp == null || cachedSize.Width != Width || cachedSize.Height != Height)
            {
                if (cachedBmp != null) cachedBmp.Dispose();
                cachedBmp = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                cachedSize = new Size(Width, Height);
            }
            using (Graphics g = Graphics.FromImage(cachedBmp))
            {
                g.Clear(Color.Transparent);
                PaintHud(g, new Rectangle(0, 0, Width, Height), cfg, lines);
            }
            IntPtr screenDc = IntPtr.Zero, memDc = IntPtr.Zero, hBitmap = IntPtr.Zero, oldBitmap = IntPtr.Zero;
            try
            {
                screenDc = GetDC(IntPtr.Zero);
                memDc = CreateCompatibleDC(screenDc);
                hBitmap = cachedBmp.GetHbitmap(Color.FromArgb(0));
                oldBitmap = SelectObject(memDc, hBitmap);
                SIZE sz = new SIZE(Width, Height);
                POINT src = new POINT(0, 0);
                POINT dst = new POINT(Left, Top);
                BLENDFUNCTION blend = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
                UpdateLayeredWindow(Handle, screenDc, ref dst, ref sz, memDc, ref src, 0, ref blend, ULW_ALPHA);
            }
            catch (Exception ex) { Crash.Log("HUD", "RenderLayered", ex); }
            finally
            {
                if (hBitmap != IntPtr.Zero) { if (oldBitmap != IntPtr.Zero) SelectObject(memDc, oldBitmap); DeleteObject(hBitmap); }
                if (memDc != IntPtr.Zero) DeleteDC(memDc);
                if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        static Bitmap measureBmp;
        static Graphics measureG;
        static Graphics MeasureG()
        {
            if (measureG == null) { measureBmp = new Bitmap(1, 1); measureG = Graphics.FromImage(measureBmp); }
            return measureG;
        }

        public static Size MeasureHudSize(Control c, OverlayConfig cfg, List<HudLine> lines)
        {
            float fs = cfg.Fs();
            float sc = Math.Max(70, Math.Min(200, cfg.ScalePct)) / 100f;
            int pad = Theme.Px((int)Math.Round(Math.Max(4, cfg.Padding) * sc));
            int sp = Theme.Px((int)Math.Round(Math.Max(0, cfg.Spacing) * sc));
            int rowH = (int)(fs * 1.9f) + sp;

            if (cfg.Horizontal)
            {
                int totW = pad * 2;
                try
                {
                    Graphics g = MeasureG();
                    Font fVal = cfg.FontFamily == "Segoe UI" ? Theme.F(fs, FontStyle.Regular) : Theme.Mono(fs);
                    foreach (HudLine it in lines)
                    {
                        if (it.Graph != null || it.Bars != null) continue;
                        string s = it.Key + " " + it.Value + "   ";
                        totW += (int)Math.Ceiling(g.MeasureString(s, fVal).Width);
                    }
                }
                catch { totW = Theme.Px(420); }
                return new Size(Math.Max(Theme.Px(220), totW), rowH + pad);
            }
            else
            {
                int w = Theme.Px((int)(250 + (fs - 9) * 20)) + (cfg.ShowDots ? 0 : -Theme.Px(6));
                try
                {
                    Graphics g = MeasureG();
                    Font fKey = Theme.F(Math.Max(7.5f, fs - 1f), FontStyle.Bold);
                    Font fVal = cfg.FontFamily == "Segoe UI" ? Theme.F(fs, FontStyle.Bold) : Theme.Mono(fs);
                    int maxW = 0;
                    foreach (HudLine it in lines)
                    {
                        if (it.Graph != null || it.Bars != null) continue;
                        int kw = (int)Math.Ceiling(g.MeasureString(it.Key, fKey).Width);
                        int vw = (int)Math.Ceiling(g.MeasureString(it.Value, fVal).Width);
                        maxW = Math.Max(maxW, kw + vw + Theme.Px(34));
                    }
                    w = Math.Max(w, maxW + pad * 2);
                }
                catch { }
                int headH = cfg.ShowHeader ? Theme.Px(20) : 0;
                int h = pad * 2 + headH;
                foreach (HudLine it in lines) h += it.Graph != null ? GraphHeight(rowH) : (it.Bars != null ? BarsHeight(rowH) : (rowH + (it.Spark != null ? SparkHeight(rowH) : (it.Pct >= 0 && cfg.ShowLoadBars ? Theme.Px(4) : 0))));
                return new Size(w, Math.Max(Theme.Px(48), h));
            }
        }

        static int GraphHeight(int rowH) { return (int)(rowH * 2.2f); }
        static int BarsHeight(int rowH) { return (int)(rowH * 1.9f); }

        static int SparkHeight(int rowH) { return Math.Max(Theme.Px(14), (int)(rowH * 0.85)); }

        // histórico recente de cada medidor (60 pontos), guardado por nome da linha
        static readonly Dictionary<string, List<double>> history = new Dictionary<string, List<double>>();
        static double[] PushHistory(string key, double v)
        {
            lock (history)
            {
                List<double> l; if (!history.TryGetValue(key, out l)) { l = new List<double>(); history[key] = l; }
                l.Add(Math.Max(0, Math.Min(100, v)));
                if (l.Count > 60) l.RemoveRange(0, l.Count - 60);
                return l.ToArray();
            }
        }

        static void PaintSpark(Graphics g, Rectangle r, double[] pts, Color c)
        {
            if (pts == null || pts.Length < 2 || r.Width < 10 || r.Height < 6) return;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(40, 255, 255, 255))) g.FillRectangle(bg, r);
            PointF[] p = new PointF[pts.Length];
            for (int i = 0; i < pts.Length; i++) p[i] = new PointF(r.X + r.Width * (float)i / (pts.Length - 1), r.Bottom - 1 - (r.Height - 2) * (float)(pts[i] / 100.0));
            PointF[] fill = new PointF[pts.Length + 2];
            Array.Copy(p, fill, pts.Length); fill[pts.Length] = new PointF(r.Right, r.Bottom - 1); fill[pts.Length + 1] = new PointF(r.X, r.Bottom - 1);
            using (SolidBrush fb = new SolidBrush(Color.FromArgb(70, c))) g.FillPolygon(fb, fill);
            using (Pen pen = new Pen(c, 1.4f)) g.DrawLines(pen, p);
            using (SolidBrush dot = new SolidBrush(c)) g.FillEllipse(dot, p[p.Length - 1].X - 2, p[p.Length - 1].Y - 2, 4, 4);
        }

        static void PaintBars(Graphics g, Rectangle r, double[] pct, Color acc, bool byLoad)
        {
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(34, acc))) g.FillRectangle(bg, r);
            if (pct == null || pct.Length == 0) return;
            int n = pct.Length, gap = n > 24 ? 1 : 2;
            float bw = Math.Max(2f, (r.Width - 4 - gap * (n - 1)) / (float)n);
            for (int i = 0; i < n; i++)
            {
                float h = (float)(Math.Max(0, Math.Min(100, pct[i])) / 100.0) * (r.Height - 4);
                float x = r.X + 2 + i * (bw + gap);
                Color c = !byLoad ? acc : (pct[i] >= 90 ? Theme.Red : (pct[i] >= 70 ? Theme.Amber : acc));
                using (SolidBrush b = new SolidBrush(c)) g.FillRectangle(b, x, r.Bottom - 2 - Math.Max(1f, h), bw, Math.Max(1f, h));
            }
        }

        static void PaintGraph(Graphics g, Rectangle r, double[] ms, Color acc)
        {
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(40, acc))) g.FillRectangle(bg, r);
            if (ms == null || ms.Length < 2) return;
            double max = 0; foreach (double v in ms) if (v > max) max = v;
            double scale = Math.Max(33.3, Math.Min(100.0, max));       // escala 0..máx (mínimo 33 ms) — picos acima de 100 ms são cortados
            PointF[] pts = new PointF[ms.Length];
            for (int i = 0; i < ms.Length; i++)
            {
                float x = r.X + (float)i / (ms.Length - 1) * (r.Width - 1);
                float y = r.Bottom - 1 - (float)(Math.Min(ms[i], scale) / scale) * (r.Height - 2);
                pts[i] = new PointF(x, y);
            }
            using (Pen refPen = new Pen(Color.FromArgb(70, 255, 255, 255)) { DashStyle = DashStyle.Dot })
            {
                float y60 = r.Bottom - 1 - (float)(16.7 / scale) * (r.Height - 2);   // linha de 60 FPS (16,7 ms)
                g.DrawLine(refPen, r.X, y60, r.Right, y60);
            }
            using (Pen p = new Pen(acc, 1.4f)) g.DrawLines(p, pts);
        }

        public static void PaintHud(Graphics g, Rectangle bounds, OverlayConfig cfg, List<HudLine> lines)
        {
            if (g == null || cfg == null) return;
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                Color acc = cfg.AccentColor();
                int bgAlpha = Math.Max(40, Math.Min(255, (int)Math.Round(cfg.OpacityPct * 2.55)));
                bool noBg = cfg.BgStyle == "SemFundo";
                if (cfg.BgStyle == "Solido") bgAlpha = 255;
                int radius = Theme.Px(Math.Max(0, Math.Min(20, cfg.CornerRadius)));
                if (!noBg)
                    Theme.FillRound(g, new Rectangle(bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1), radius, Color.FromArgb(bgAlpha, 14, 17, 24),
                        cfg.ShowBorder ? (Color?)Color.FromArgb(Math.Min(200, bgAlpha), acc) : null);

                float fs = cfg.Fs();
                float sc = Math.Max(70, Math.Min(200, cfg.ScalePct)) / 100f;
                int pad = Theme.Px((int)Math.Round(Math.Max(4, cfg.Padding) * sc));
                int sp = Theme.Px((int)Math.Round(Math.Max(0, cfg.Spacing) * sc));
                int rowH = (int)(fs * 1.9f) + sp;
                Action<string, Font, Color, Rectangle, StringAlignment> txt = delegate(string s, Font f, Color c, Rectangle r, StringAlignment h)
                {
                    if (cfg.TextShadow == 2 || (noBg && cfg.TextShadow >= 1))
                    {
                        Color sh = Color.FromArgb(220, 0, 0, 0);
                        if (cfg.TextShadow == 2)
                        {
                            Theme.Draw(g, s, f, sh, new Rectangle(r.X - 1, r.Y, r.Width, r.Height), h, StringAlignment.Center);
                            Theme.Draw(g, s, f, sh, new Rectangle(r.X + 1, r.Y, r.Width, r.Height), h, StringAlignment.Center);
                            Theme.Draw(g, s, f, sh, new Rectangle(r.X, r.Y - 1, r.Width, r.Height), h, StringAlignment.Center);
                            Theme.Draw(g, s, f, sh, new Rectangle(r.X, r.Y + 1, r.Width, r.Height), h, StringAlignment.Center);
                        }
                        else
                        {
                            Theme.Draw(g, s, f, sh, new Rectangle(r.X + 1, r.Y + 1, r.Width, r.Height), h, StringAlignment.Center);
                        }
                    }
                    Theme.Draw(g, s, f, c, r, h, StringAlignment.Center);
                };

                // IMPORTANTE: nunca usar 'using' em fontes cacheadas de Theme.F / Theme.Mono!
                Font fKey = Theme.F(Math.Max(7.5f, fs - 1f), FontStyle.Bold);
                Font fVal = cfg.FontFamily == "Segoe UI" ? Theme.F(fs, FontStyle.Bold) : Theme.Mono(fs);

                if (cfg.Horizontal)
                {
                    int x = bounds.X + pad;
                    int y = bounds.Y + (bounds.Height - rowH) / 2;
                    foreach (HudLine it in lines)
                    {
                        if (it.Graph != null || it.Bars != null) continue;
                        string kTxt = it.Key + " ";
                        string vTxt = it.Value + "   ";
                        int kw = (int)Math.Ceiling(g.MeasureString(kTxt, fKey).Width);
                        int vw = (int)Math.Ceiling(g.MeasureString(vTxt, fVal).Width);
                        txt(kTxt, fKey, acc, new Rectangle(x, y, kw + 4, rowH), StringAlignment.Near);
                        txt(vTxt, fVal, it.Color, new Rectangle(x + kw, y, vw + 4, rowH), StringAlignment.Near);
                        x += kw + vw;
                    }
                }
                else
                {
                    int headH = cfg.ShowHeader ? Theme.Px(20) : 0;
                    int barLeft = bounds.X + Theme.Px(2);
                    if (!noBg && cfg.ShowAccentBar) Theme.FillRound(g, new Rectangle(barLeft, bounds.Y + Theme.Px(8), Theme.Px(3), bounds.Height - Theme.Px(16)), 2, acc, null);

                    int y = bounds.Y + pad;
                    int x0 = bounds.X + pad + Theme.Px(4);
                    int contentW = Math.Max(40, bounds.Width - pad * 2 - Theme.Px(4));

                    // cabeçalho compacto da HUD
                    if (cfg.ShowHeader)
                    {
                        txt("WFC HUD", Theme.F(7.4f, FontStyle.Bold), Theme.Muted, new Rectangle(x0, y, contentW - Theme.Px(14), Theme.Px(16)), StringAlignment.Near);
                        using (SolidBrush live = new SolidBrush(Theme.Green))
                            g.FillEllipse(live, x0 + contentW - Theme.Px(7), y + Theme.Px(5), Theme.Px(6), Theme.Px(6));
                        using (Pen div = new Pen(Color.FromArgb(45, Theme.Border)))
                            g.DrawLine(div, x0, y + Theme.Px(17), x0 + contentW, y + Theme.Px(17));
                    }
                    y += headH;

                    int keyW = Theme.Px(72);
                    foreach (HudLine it in lines)
                    {
                        if (it.Graph != null)
                        {
                            int gh = GraphHeight(rowH);
                            PaintGraph(g, new Rectangle(x0, y + 2, contentW, gh - 4), it.Graph, acc);
                            y += gh;
                            continue;
                        }
                        if (it.Bars != null)
                        {
                            int bh = BarsHeight(rowH);
                            PaintBars(g, new Rectangle(x0, y + 2, contentW, bh - 4), it.Bars, acc, cfg.ColorByLoad);
                            y += bh;
                            continue;
                        }
                        int dotSz = Theme.Px(5);
                        int kOff = cfg.ShowDots ? Theme.Px(10) : 0;
                        if (cfg.ShowDots)
                            using (SolidBrush db = new SolidBrush(it.Color))
                                g.FillEllipse(db, x0, y + (rowH - dotSz) / 2, dotSz, dotSz);

                        txt(it.Key, fKey, acc, new Rectangle(x0 + kOff, y, keyW - kOff, rowH), StringAlignment.Near);
                        txt(it.Value, fVal, it.Color, new Rectangle(x0 + keyW, y, Math.Max(20, contentW - keyW), rowH), StringAlignment.Far);
                        y += rowH;
                        if (it.Spark != null)
                        {
                            int sh = SparkHeight(rowH);
                            PaintSpark(g, new Rectangle(x0, y, contentW, sh - Theme.Px(3)), it.Spark, cfg.ColorByLoad ? it.Color : acc);
                            y += sh;
                        }
                        else if (it.Pct >= 0 && cfg.ShowLoadBars)
                        {
                            Rectangle tr = new Rectangle(x0 + Theme.Px(10), y - Theme.Px(2), Math.Max(20, contentW - Theme.Px(10)), Theme.Px(2));
                            Theme.FillRound(g, tr, 1, Color.FromArgb(50, Theme.Border), null);
                            int fw = Math.Max(2, (int)(tr.Width * Math.Min(100.0, Math.Max(0.0, it.Pct)) / 100.0));
                            Theme.FillRound(g, new Rectangle(tr.X, tr.Y, fw, tr.Height), 1, it.Color, null);
                            y += Theme.Px(4);
                        }
                    }
                }
            }
            catch (Exception ex) { Crash.Log("HUD", "PaintHud", ex); }
        }

        protected override void OnPaint(PaintEventArgs e) { }
    }
}

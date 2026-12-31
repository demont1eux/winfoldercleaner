using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Regras simples de "está consumindo muito?", usadas na Início e na aba Armazenamento.
    public static class UsageMath
    {
        // quanto uma pasta pesa dentro da pasta onde está (0 pouco, 1 médio, 2 muito)
        public static int ShareLevel(double pct) { return pct >= 40 ? 2 : (pct >= 15 ? 1 : 0); }
        public static string ShareText(int lv) { return lv >= 2 ? "Pesado" : (lv == 1 ? "Médio" : "Leve"); }
        // quanto do disco está cheio (0 tranquilo, 1 atenção, 2 quase cheio)
        public static int DiskLevel(double usedFrac) { return usedFrac >= 0.90 ? 2 : (usedFrac >= 0.75 ? 1 : 0); }
        public static string DiskText(double usedFrac)
        {
            int lv = DiskLevel(usedFrac);
            return lv >= 2 ? "Quase cheio: vale liberar espaço" : (lv == 1 ? "Ficando cheio" : "Espaço tranquilo");
        }
        // quanto da unidade uma pasta ocupa (0 baixo, 1 alto, 2 muito alto)
        public static int FolderOfDiskLevel(double pctOfDisk) { return pctOfDisk >= 25 ? 2 : (pctOfDisk >= 8 ? 1 : 0); }
        public static string FolderOfDiskText(int lv) { return lv >= 2 ? "Consome muito espaço" : (lv == 1 ? "Consome bastante" : "Consumo baixo"); }
        // CPU / RAM / GPU em %
        public static int LoadLevel(double pct) { return pct >= 90 ? 2 : (pct >= 70 ? 1 : 0); }
        public static int TempLevel(double c) { return c >= 85 ? 2 : (c >= 72 ? 1 : 0); }

        // "19,0 GB liberados (32 itens)" -> bytes. Aceita o formato de Fmt.Size (vírgula decimal, ponto de milhar).
        static readonly Regex sizeRx = new Regex(@"^\s*([0-9][0-9\.,]*)\s*(GB|MB|KB|B)\b", RegexOptions.IgnoreCase);
        public static long ParseSize(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            Match m = sizeRx.Match(s);
            if (!m.Success) return 0;
            string num = m.Groups[1].Value;
            num = num.Replace(".", "").Replace(',', '.');   // Fmt.Size escreve em pt-BR: ponto é milhar, vírgula é decimal
            double v;
            if (!double.TryParse(num, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) return 0;
            switch (m.Groups[2].Value.ToUpperInvariant())
            {
                case "GB": return (long)(v * 1073741824);
                case "MB": return (long)(v * 1048576);
                case "KB": return (long)(v * 1024);
                default: return (long)v;
            }
        }

        // soma o que foi liberado em cada um dos últimos 'days' dias (índice days-1 = hoje)
        public static long[] FreedPerDay(List<HistoryEntry> entries, int days, DateTime today)
        {
            long[] r = new long[days];
            foreach (HistoryEntry e in entries)
            {
                if (e == null || e.Category != "Limpeza" || e.Result == "Erro" || e.Result == "Cancelado") continue;
                DateTime t;
                if (!DateTime.TryParse(e.Timestamp, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out t)) continue;
                int ago = (int)(today.Date - t.Date).TotalDays;
                if (ago < 0 || ago >= days) continue;
                r[days - 1 - ago] += ParseSize(e.After);
            }
            return r;
        }
    }

    // Aba Início: central rápida do PC com saúde geral, telemetria clicável, limpeza rápida, otimização de RAM,
    // atalhos úteis em 1 clique, espaço dos discos, especificações e histórico de limpezas.
    public class HomePage : ListPage
    {
        [System.Runtime.InteropServices.DllImport("psapi.dll", SetLastError = true)]
        static extern bool EmptyWorkingSet(IntPtr hProcess);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr h);

        readonly HomeView view = new HomeView();
        readonly System.Windows.Forms.Timer live = new System.Windows.Forms.Timer();
        readonly FlatBtn btnScan, btnStorage, btnHudHead;
        bool polling, measuring, trimming;
        DateTime lastClean = DateTime.MinValue;
        public Action<int> Go;
        public Action<int, int, string> GoClean;   // preenchido pela janela principal: abre outra aba

        public HomePage() : base("Início", "Visão geral em tempo real, atalhos rápidos e saúde do seu computador")
        {
            Chips.Visible = false; Detail.Visible = false; List.Visible = false; Search.Visible = false;
            Controls.Add(view);
            view.Go = delegate(int tab) { if (Go != null) Go(tab); };
            view.GoClean = delegate(int m, int f, string selId) { if (GoClean != null) GoClean(m, f, selId); };
            view.RefreshClean = delegate { MeasureCleanup(true); };
            view.RangeChanged = delegate { LoadHistory(); };
            view.BoostRam = delegate { BoostMemory(); };

            btnScan = new FlatBtn("Procurar o que pesa", 1, Ico.Search); btnScan.Tip = "Abre o Scanner: pastas e arquivos parados";
            btnScan.Click += delegate { if (Go != null) Go(1); };
            btnStorage = new FlatBtn("Armazenamento", 0, Ico.Layers); btnStorage.Tip = "Mapa visual do espaço de cada disco e pasta";
            btnStorage.Click += delegate { if (Go != null) Go(12); };
            btnHudHead = new FlatBtn("Abrir HUD", 0, Ico.Monitor); btnHudHead.Tip = "Abrir ou configurar a HUD de FPS e temperaturas";
            btnHudHead.Click += delegate { if (Go != null) Go(9); };
            AddHead(btnHudHead); AddHead(btnStorage); AddHead(btnScan);

            live.Interval = 2000;
            live.Tick += delegate { if (Visible && Activity.Active) Poll(); };
            VisibleChanged += delegate { if (Visible) live.Start(); else live.Stop(); };
        }

        public override void DoLayout()
        {
            base.DoLayout();
            Chips.Visible = false; Detail.Visible = false; List.Visible = false; Search.Visible = false;
            if (view == null || Width < 100 || Height < 100) return;
            int pad = Theme.Px(22), top = Theme.Px(88);
            view.SetBounds(pad, top, Width - pad * 2, Math.Max(100, Height - top - Theme.Px(14)));
        }

        public void Load()
        {
            view.Device = HomeView.ReadDevice();
            LoadDrives(); LoadHistory(); LoadHealth(); Poll();
            if ((DateTime.Now - lastClean).TotalMinutes > 2) MeasureCleanup(false);
            if (Visible) live.Start();
        }

        void LoadHealth()
        {
            Work.Run(delegate
            {
                int score = -1; string grade = "";
                try { HealthReport hr = HealthScore.Evaluate(); score = hr.TotalScore; grade = hr.Grade; } catch { }
                Work.Post(this, delegate
                {
                    if (IsDisposed) return;
                    view.HealthScore = score;
                    view.HealthGrade = grade;
                    view.Invalidate();
                });
            });
        }

        void BoostMemory()
        {
            if (trimming) return;
            trimming = true;
            view.RamBoosting = true;
            view.Invalidate();
            Work.Run(delegate
            {
                long freedMb = 0; int touched = 0;
                try
                {
                    HwSnapshot before = HwMonitor.Capture(false);
                    foreach (System.Diagnostics.Process p in System.Diagnostics.Process.GetProcesses())
                    {
                        try
                        {
                            if (p.Id <= 4 || p.Id == System.Diagnostics.Process.GetCurrentProcess().Id) continue;
                            string cat = SysInfo.ClassifyApp(p.ProcessName, "");
                            if (cat == "windows") continue;
                            IntPtr h = OpenProcess(0x0500 /* QUERY_INFO | SET_QUOTA */, false, p.Id);
                            if (h != IntPtr.Zero)
                            {
                                try { if (EmptyWorkingSet(h)) touched++; }
                                finally { CloseHandle(h); }
                            }
                        }
                        catch { }
                        finally { try { p.Dispose(); } catch { } }
                    }
                    Thread.Sleep(250);
                    HwSnapshot after = HwMonitor.Capture(false);
                    if (before != null && after != null && before.RamUsedBytes > after.RamUsedBytes)
                        freedMb = (before.RamUsedBytes - after.RamUsedBytes) / 1048576L;
                    HistoryLog.Add("Otimização", "Liberar memória RAM", touched + " processo(s)", "Sucesso",
                        before != null ? Fmt.Size(before.RamUsedBytes) : "—",
                        after != null ? Fmt.Size(after.RamUsedBytes) + (freedMb > 0 ? " (-" + freedMb + " MB)" : "") : "Otimizado", true, "");
                }
                catch (Exception ex) { Crash.Log("Início", "BoostMemory", ex); }
                Work.Post(this, delegate
                {
                    trimming = false;
                    view.RamBoosting = false;
                    Toast(freedMb > 16 ? "Memória otimizada: ~" + freedMb + " MB liberados (" + touched + " apps)" : "Memória de apps em segundo plano otimizada (" + touched + " processos)");
                    Poll();
                });
            });
        }

        void Poll()
        {
            if (polling) return;
            polling = true;
            Work.Run(delegate
            {
                HwSnapshot s = null; bool hudOn = false;
                try { s = HwMonitor.Capture(false); } catch (Exception ex) { Crash.Log("Início", "Sensores", ex); }
                try { hudOn = HudHost.IsRunning(); } catch { }
                polling = false;
                if (s != null) Work.Post(this, delegate
                {
                    if (IsDisposed) return;
                    view.Cpu = s.CpuUsagePct; view.CpuMhz = s.CpuClockMhz;
                    view.Ram = s.RamUsagePct; view.RamUsed = s.RamUsedBytes; view.RamTotal = s.RamTotalBytes;
                    view.Gpu = s.GpuUsagePct; view.GpuTemp = s.GpuTempC;
                    view.VramUsed = s.VramUsedBytes; view.VramTotal = s.VramTotalBytes;
                    view.CpuTemp = s.CpuTempC;
                    view.Temp = s.CpuTempC ?? s.GpuTempC;
                    view.HudOn = hudOn;
                    view.Live = true;
                    bool devChanged = false;
                    string nc = s.CpuName != "" ? s.CpuName + (s.CpuCores > 0 ? " · " + s.CpuCores + " núcleos" : "") : view.Device.Cpu;
                    string ng = s.GpuName != "" ? s.GpuName : view.Device.Gpu;
                    string nr = s.RamTotalBytes > 0 ? Fmt.Size(s.RamTotalBytes) : view.Device.Ram;
                    if (nc != view.Device.Cpu || ng != view.Device.Gpu || nr != view.Device.Ram)
                    {
                        view.Device.Cpu = nc; view.Device.Gpu = ng; view.Device.Ram = nr;
                        devChanged = true;
                    }
                    view.InvalidateLive(devChanged);
                });
            });
        }

        void LoadDrives()
        {
            Work.Run(delegate
            {
                List<DriveCard> d = new List<DriveCard>();
                try { d = DiskSmart.QuickDrives(); } catch (Exception ex) { Crash.Log("Início", "Unidades", ex); }
                Work.Post(this, delegate { view.Drives = d; view.Invalidate(); });
            });
        }

        void LoadHistory()
        {
            int days = view.RangeDays;
            Work.Run(delegate
            {
                long[] v = UsageMath.FreedPerDay(HistoryLog.All(), days, DateTime.Now);
                Work.Post(this, delegate { view.Freed = v; view.FreedDays = days; view.Invalidate(); });
            });
        }

        // lixeira + temporários + cache de shaders do DirectX: o que dá para apagar sem risco
        void MeasureCleanup(bool force)
        {
            if (measuring) return;
            measuring = true; view.CleanBytes = -1; view.Invalidate();
            Work.Run(delegate
            {
                long total = 0;
                try
                {
                    long rb, items; SysInfo.QueryRecycleBin(out rb, out items); total += rb;
                    List<string> paths = new List<string>();
                    Action<string> add = delegate(string p) { try { if (!string.IsNullOrEmpty(p) && Directory.Exists(p) && !paths.Contains(p, StringComparer.OrdinalIgnoreCase)) paths.Add(p); } catch { } };
                    add(Path.GetTempPath().TrimEnd('\\', '/'));
                    string win = Environment.GetEnvironmentVariable("SystemRoot");
                    if (!string.IsNullOrEmpty(win)) add(Path.Combine(win, "Temp"));
                    add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "D3DSCache"));
                    SizeResult[] res = new SizeResult[paths.Count];
                    for (int i = 0; i < res.Length; i++) res[i] = new SizeResult();
                    FastFs.MeasureTrees(paths, res, CancellationToken.None, FastFs.DefaultWorkers());
                    foreach (SizeResult r in res) total += r.Size;
                }
                catch (Exception ex) { Crash.Log("Início", "Limpeza recomendada", ex); }
                Work.Post(this, delegate { measuring = false; lastClean = DateTime.Now; view.CleanBytes = total; view.CleanAt = DateTime.Now; view.Invalidate(); });
            });
        }

        protected override void Dispose(bool disposing) { if (disposing) live.Dispose(); base.Dispose(disposing); }
    }

    public class DeviceInfo { public string Name = "", Cpu = "", Ram = "", Gpu = "", Os = "", Uptime = ""; }

    public class HomeView : Control
    {
        public double Cpu, Ram, FreedMax;
        public int CpuMhz, HealthScore = -1;
        public string HealthGrade = "";
        public double? Gpu, Temp, CpuTemp, GpuTemp;
        public long RamUsed, RamTotal, VramUsed, VramTotal;
        public bool Live, HudOn, RamBoosting;
        public long CleanBytes = -1; public DateTime CleanAt;
        public List<DriveCard> Drives = new List<DriveCard>();
        public long[] Freed = new long[0]; public int FreedDays = 30, RangeDays = 30;
        public DeviceInfo Device = new DeviceInfo();
        public Action<int> Go;
        public Action<int, int, string> GoClean; public Action RefreshClean, RangeChanged, BoostRam;

        class Hit { public Rectangle R; public Action Act; public string Tip = ""; }
        readonly List<Hit> hits = new List<Hit>();
        readonly List<Rectangle> barRects = new List<Rectangle>();
        int hover = -1, hoverBar = -1;
        string lastTip = "";
        static ToolTip ttInst;
        static ToolTip tt { get { if (ttInst == null) ttInst = new ToolTip(); return ttInst; } }

        public HomeView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public static DeviceInfo ReadDevice()
        {
            DeviceInfo d = new DeviceInfo();
            try { d.Name = Environment.MachineName; } catch { }
            try
            {
                string os = "";
                if (Ctx.IsWindows)
                {
                    using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                    {
                        if (k != null)
                        {
                            string pn = Convert.ToString(k.GetValue("ProductName") ?? "");
                            string disp = Convert.ToString(k.GetValue("DisplayVersion") ?? k.GetValue("ReleaseId") ?? "");
                            string bldStr = Convert.ToString(k.GetValue("CurrentBuildNumber") ?? k.GetValue("CurrentBuild") ?? "");
                            int bld = 0; int.TryParse(bldStr, out bld);
                            if (bld >= 22000 && pn.Contains("Windows 10")) pn = pn.Replace("Windows 10", "Windows 11");
                            if (pn != "") os = pn + (disp != "" ? " " + disp : "") + (bld > 0 ? " (Build " + bld + ")" : "");
                        }
                    }
                }
                if (os == "") os = Environment.OSVersion.VersionString.Replace("Microsoft ", "").Replace("Windows NT ", "Windows ");
                d.Os = os + (Environment.Is64BitOperatingSystem ? " · 64 bits" : "");
            }
            catch { }
            try { TimeSpan up = TimeSpan.FromMilliseconds((uint)Environment.TickCount); d.Uptime = up.TotalDays >= 1 ? (int)up.TotalDays + " d " + up.Hours + " h" : up.Hours + " h " + up.Minutes + " min"; } catch { }
            return d;
        }

        public static void RefreshOsTheme() { }

        static void Card(Graphics g, Rectangle r, string title)
        {
            Theme.FillRound(g, r, Theme.RadiusCard, Theme.Panel, Theme.Border);
            if (title != "") Theme.Draw(g, title, Theme.FSU(10.0f), Theme.Text, new Rectangle(r.X + Theme.Px(16), r.Y + Theme.Px(10), r.Width - Theme.Px(32), Theme.Px(22)), StringAlignment.Near, StringAlignment.Center);
        }

        public void InvalidateLive(bool includeDevice)
        {
            if (!IsHandleCreated) return;
            if (includeDevice) { Invalidate(); return; }
            int w = Width, h = Height, gap = Theme.Px(12);
            if (w < 300 || h < 300) { Invalidate(); return; }
            int h1 = Math.Max(Theme.Px(104), Math.Min(Theme.Px(126), h * 18 / 100));
            int h2 = Math.Max(Theme.Px(92), Math.Min(Theme.Px(112), h * 16 / 100));
            Invalidate(new Rectangle(0, 0, w, h1 + gap + h2 + Theme.Px(180)));
        }

        static int MeasureBtnWidth(Graphics g, string text, int icon, int minW)
        {
            Font f = Theme.FSU(9.1f);
            int isz = Theme.Px(15), gap = Theme.Px(7);
            int tw = string.IsNullOrEmpty(text) ? 0 : (int)Math.Ceiling(g.MeasureString(text, f, 10000, StringFormat.GenericTypographic).Width);
            int w = tw + (icon != 0 ? isz + (tw > 0 ? gap : 0) : 0) + Theme.Px(24);
            if (string.IsNullOrEmpty(text) && icon != 0) w = Theme.Px(38);
            return Math.Max(minW, w);
        }

        void Btn(Graphics g, Rectangle r, string text, int kind, int icon, int tab, Action act, string tip)
        {
            Hit h = new Hit { R = r, Tip = tip, Act = act ?? delegate { if (Go != null) Go(tab); } };
            hits.Add(h);
            bool hov = hover == hits.Count - 1;
            Color fill = kind == 1 ? (hov ? Theme.AccentHover : Theme.Accent)
                : (kind == 4 ? (hov ? ControlPaint.Light(Theme.Green, 0.1f) : Theme.Green) : (hov ? Theme.Hover : Theme.Panel2));
            Color txt = kind == 1 ? Theme.OnAccent : (kind == 4 ? Theme.OnColor(Theme.Green) : Theme.Text);
            Color? brd = (kind == 1 || kind == 4) ? (Color?)null : (hov ? Theme.Blend(Theme.Accent, 110, Theme.Border) : Theme.Border);
            Theme.FillRound(g, r, Theme.RadiusControl, fill, brd);
            Font f = Theme.FSU(9.1f);
            int isz = Theme.Px(15), gap = Theme.Px(7);
            int tw = (int)Math.Ceiling(g.MeasureString(text, f, 10000, StringFormat.GenericTypographic).Width);
            int tot = (icon != 0 ? isz + (tw > 0 ? gap : 0) : 0) + tw, x = r.X + (r.Width - tot) / 2;
            if (icon != 0) { Ico.Draw(g, icon, new Rectangle(x, r.Y + (r.Height - isz) / 2, isz, isz), txt); x += isz + (tw > 0 ? gap : 0); }
            if (tw > 0) Theme.Draw(g, text, f, txt, new Rectangle(x - 2, r.Y, tw + 10, r.Height), StringAlignment.Near, StringAlignment.Center);
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            hits.Clear(); barRects.Clear();
            int w = Width - 1, h = Height - 1, gap = Theme.Px(12);
            if (w < 300 || h < 300) return;

            int h1 = Math.Max(Theme.Px(104), Math.Min(Theme.Px(126), h * 18 / 100));
            int h2 = Math.Max(Theme.Px(92), Math.Min(Theme.Px(112), h * 16 / 100));
            int rest = Math.Max(Theme.Px(260), h - h1 - h2 - gap * 3);
            int h3 = Math.Max(Theme.Px(156), Math.Min(Theme.Px(224), rest * 50 / 100));
            int h4 = Math.Max(Theme.Px(148), rest - h3);

            PaintHero(g, new Rectangle(0, 0, w, h1));

            int y = h1 + gap, tw = (w - gap * 3) / 4;
            string cpuSub = CpuMhz > 0 ? (CpuMhz >= 1000 ? (CpuMhz / 1000.0).ToString("0.00") + " GHz" : CpuMhz + " MHz") : "Em tempo real";
            string ramSub = RamTotal > 0 ? Fmt.Size(RamUsed) + " / " + Fmt.Size(RamTotal) : "Memória física";
            string gpuSub = VramTotal > 0 ? "VRAM " + Fmt.Size(VramUsed) + " / " + Fmt.Size(VramTotal) : "Placa gráfica";
            string tmpSub = CpuTemp.HasValue && GpuTemp.HasValue ? "CPU " + CpuTemp.Value.ToString("0") + "°C · GPU " + GpuTemp.Value.ToString("0") + "°C"
                : (GpuTemp.HasValue ? "GPU " + GpuTemp.Value.ToString("0") + "°C" : "Faixa térmica");

            Meter(g, new Rectangle(0, y, tw, h2), "Processador", cpuSub, Live ? (double?)Cpu : null, "%", UsageMath.LoadLevel(Cpu), 8, "Abrir Desempenho");
            Meter(g, new Rectangle(tw + gap, y, tw, h2), "Memória RAM", ramSub, Live ? (double?)Ram : null, "%", UsageMath.LoadLevel(Ram), 5, "Ver processos usando RAM");
            Meter(g, new Rectangle((tw + gap) * 2, y, tw, h2), "Placa de vídeo", gpuSub, Gpu, "%", UsageMath.LoadLevel(Gpu ?? 0), 4, "Abrir GPU e VRAM");
            Meter(g, new Rectangle((tw + gap) * 3, y, w - (tw + gap) * 3, h2), "Temperatura", tmpSub, Temp, " °C", Temp.HasValue ? UsageMath.TempLevel(Temp.Value) : 0, 10, "Abrir Saúde & Diagnóstico");

            y += h2 + gap;
            int wActions = (w - gap) * 58 / 100;
            PaintQuickActions(g, new Rectangle(0, y, wActions, h3));
            PaintDisks(g, new Rectangle(wActions + gap, y, w - wActions - gap, h3));

            y += h3 + gap;
            int wDev = (w - gap) * 46 / 100;
            PaintDevice(g, new Rectangle(0, y, wDev, h4));
            PaintHistory(g, new Rectangle(wDev + gap, y, w - wDev - gap, h4));
        }

        static void Line(Graphics g, string t, Font f, Color c, int x, int y, int w, int h)
        {
            Theme.DrawTrim(g, t, f, c, new Rectangle(x, y, w, h), StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisCharacter);
        }

        void PaintHero(Graphics g, Rectangle r)
        {
            Card(g, r, "");
            string title, hint, badge; Color c = Theme.Green;
            if (!Live) { title = "Analisando o PC…"; hint = "Lendo sensores e recursos disponíveis."; badge = "Verificando"; c = Theme.Muted; }
            else if (UsageMath.LoadLevel(Ram) >= 2) { title = "Memória quase cheia"; hint = "Use \"Liberar RAM\" ao lado ou feche apps pesados em Processos."; badge = "Crítico"; c = Theme.Red; }
            else if (UsageMath.LoadLevel(Cpu) >= 2) { title = "Processador em carga alta"; hint = "Veja em Processos o que está usando mais CPU."; badge = "Crítico"; c = Theme.Red; }
            else if (Temp.HasValue && UsageMath.TempLevel(Temp.Value) >= 2) { title = "Temperatura elevada"; hint = "Confira refrigeração, ventoinhas e alertas em Saúde."; badge = "Crítico"; c = Theme.Red; }
            else if (HealthScore >= 0 && HealthScore < 75) { title = "Há pontos de atenção"; hint = "Nota de saúde " + HealthScore + "/100 (" + HealthGrade + "). Clique em Saúde para ver."; badge = "Atenção"; c = Theme.Amber; }
            else { title = "Seu PC está saudável"; hint = (HealthScore >= 0 ? "Nota " + HealthScore + "/100 · " : "") + "Sensores e recursos operando normalmente."; badge = "Saudável"; }

            int pad = Theme.Px(18), bh = Theme.Px(36);
            string ramTxt = RamBoosting ? "Otimizando..." : "Liberar RAM";
            string cleanBtnTxt = "Revisar e limpar";
            int bw1 = MeasureBtnWidth(g, cleanBtnTxt, Ico.Sparkle, Theme.Px(148));
            int bw2 = MeasureBtnWidth(g, ramTxt, Ico.Activity, Theme.Px(122));
            int rw = Theme.Px(36);
            int rightCluster = bw1 + Theme.Px(8) + bw2 + Theme.Px(8) + rw + pad;

            Theme.FillRound(g, new Rectangle(r.X + Theme.Px(4), r.Y + Theme.Px(16), Theme.Px(3), r.Height - Theme.Px(32)), Theme.Px(2), c, null);
            int tx = r.X + pad + Theme.Px(2);
            if (HealthScore >= 0)
            {
                int rg = Math.Min(Theme.Px(56), r.Height - Theme.Px(26));
                Rectangle gr = new Rectangle(tx, r.Y + (r.Height - rg) / 2, rg, rg);
                using (Pen bgP = new Pen(Theme.Blend(Theme.Text, 24, Theme.Panel), Theme.Px(4))) g.DrawEllipse(bgP, gr);
                using (Pen fgP = new Pen(c, Theme.Px(4)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(fgP, gr, -90f, (float)(360.0 * HealthScore / 100.0));
                Theme.Draw(g, HealthScore.ToString(), Theme.FSU(12.5f), Theme.Text, gr, StringAlignment.Center, StringAlignment.Center);
                tx += rg + Theme.Px(16);
            }

            int textW = Math.Max(80, r.Right - rightCluster - tx - Theme.Px(12));
            int titleY = r.Y + Theme.Px(12);
            Font titleF = Theme.Display(17.0f);
            int titleActualW = Math.Min(textW, (int)Math.Ceiling(g.MeasureString(title, titleF, 10000, StringFormat.GenericTypographic).Width) + Theme.Px(10));

            g.SetClip(new Rectangle(r.X + Theme.Px(2), r.Y + Theme.Px(2), Math.Max(20, r.Width - Theme.Px(4)), Math.Max(20, r.Height - Theme.Px(4))));
            Line(g, title, titleF, Theme.Text, tx, titleY, textW, Theme.Px(28));
            Font bf = Theme.FSU(8.0f);
            int badgeW = (int)Math.Ceiling(g.MeasureString(badge, bf, 10000, StringFormat.GenericTypographic).Width) + Theme.Px(18);
            if (tx + titleActualW + Theme.Px(10) + badgeW <= tx + textW)
            {
                Rectangle br = new Rectangle(tx + titleActualW + Theme.Px(10), titleY + Theme.Px(4), badgeW, Theme.Px(20));
                Theme.FillRound(g, br, br.Height / 2, Theme.Blend(c, Theme.IsLight ? 22 : 26, Theme.Panel), Theme.Alpha(c, 90));
                Theme.Draw(g, badge, bf, Theme.IsLight ? c : Theme.Blend(Color.White, 80, c), br, StringAlignment.Center, StringAlignment.Center);
            }
            Line(g, hint, Theme.F(9.0f, FontStyle.Regular), Theme.Muted, tx, titleY + Theme.Px(31), textW, Theme.Px(20));
            string clean = CleanBytes < 0 ? "Calculando caches e lixeira…"
                : (CleanBytes == 0 ? "Nenhum cache acumulado agora" : Fmt.Size(CleanBytes) + " prontos para liberar (lixeira, temporários e shaders)");
            Line(g, clean, Theme.FSU(9.0f), CleanBytes > 0 ? Theme.Accent : Theme.Muted, tx, titleY + Theme.Px(54), textW, Theme.Px(20));
            g.ResetClip();

            int by = r.Y + (r.Height - bh) / 2;
            int bx1 = r.Right - pad - rw - Theme.Px(8) - bw2 - Theme.Px(8) - bw1;
            int bx2 = bx1 + bw1 + Theme.Px(8);
            Btn(g, new Rectangle(bx1, by, bw1, bh), cleanBtnTxt, 1, Ico.Sparkle, 2, delegate { if (GoClean != null) GoClean(0, 1, ""); else if (Go != null) Go(2); }, "Abre Limpeza › Sistema e caches (Recomendados)");
            Btn(g, new Rectangle(bx2, by, bw2, bh), ramTxt, 4, Ico.Activity, 0, delegate { if (BoostRam != null) BoostRam(); }, "Reduz memória ociosa de apps em 2º plano sem fechá-los");
            Btn(g, new Rectangle(r.Right - pad - rw, by, rw, bh), "", 0, Ico.Refresh, 0, delegate { if (RefreshClean != null) RefreshClean(); }, "Recalcular limpeza recomendada");
        }

        void Meter(Graphics g, Rectangle r, string label, string sub, double? v, string unit, int level, int tab, string tip)
        {
            hits.Add(new Hit { R = r, Tip = tip, Act = delegate { if (Go != null) Go(tab); } });
            bool hov = hover == hits.Count - 1;
            Theme.FillRound(g, r, Theme.RadiusCard, hov ? Theme.Blend(Theme.Hover, 120, Theme.Panel) : Theme.Panel, hov ? Theme.Accent : Theme.Border);
            int pad = Theme.Px(14), iw = r.Width - pad * 2;
            Color lc = v.HasValue ? Theme.Level(level) : Theme.Muted;
            int dot = Theme.Px(6);
            using (SolidBrush db = new SolidBrush(lc)) g.FillEllipse(db, r.X + pad, r.Y + Theme.Px(15), dot, dot);
            Line(g, label, Theme.F(8.9f, FontStyle.Regular), Theme.Muted, r.X + pad + dot + Theme.Px(7), r.Y + Theme.Px(9), iw - dot - Theme.Px(22), Theme.Px(18));
            Theme.Draw(g, "›", Theme.F(10.5f, FontStyle.Regular), hov ? Theme.Accent : Theme.Muted, new Rectangle(r.Right - pad - Theme.Px(14), r.Y + Theme.Px(8), Theme.Px(14), Theme.Px(18)), StringAlignment.Far, StringAlignment.Center);
            Line(g, v.HasValue ? v.Value.ToString("0") + unit : "N/D", Theme.Display(v.HasValue ? 17.5f : 13f), v.HasValue ? Theme.Text : Theme.Muted, r.X + pad, r.Y + Theme.Px(28), iw, Theme.Px(26));
            Line(g, sub, Theme.F(8.1f, FontStyle.Regular), Theme.Muted, r.X + pad, r.Bottom - Theme.Px(32), iw, Theme.Px(16));
            Rectangle tr = new Rectangle(r.X + pad, r.Bottom - Theme.Px(12), iw, Theme.Px(4));
            Theme.FillRound(g, tr, tr.Height / 2, Theme.Blend(Theme.Text, 16, Theme.Panel), null);
            if (v.HasValue) Theme.FillRound(g, new Rectangle(tr.X, tr.Y, Math.Max(tr.Height, (int)(tr.Width * Math.Min(100, Math.Max(0, v.Value)) / 100)), tr.Height), tr.Height / 2, lc, null);
        }

        void PaintQuickActions(Graphics g, Rectangle r)
        {
            Card(g, r, "Ações úteis e atalhos");
            int pad = Theme.Px(14), top = r.Y + Theme.Px(38);
            bool narrow = r.Width < Theme.Px(420);
            int cols = narrow ? 2 : 3, rows = narrow ? 3 : 2;
            int gap = narrow ? Theme.Px(6) : Theme.Px(10);
            int availH = Math.Max(40, r.Bottom - Theme.Px(14) - top);
            int cw = Math.Max(60, (r.Width - pad * 2 - gap * (cols - 1)) / cols);
            int ch = Math.Min(Theme.Px(78), Math.Max(Theme.Px(28), (availH - gap * (rows - 1)) / rows));
            int gridH = rows * ch + (rows - 1) * gap;
            int yStart = top + Math.Max(0, (availH - gridH) / 2);

            string cleanSub = CleanBytes > 0 ? Fmt.Size(CleanBytes) + " recuperáveis" : (CleanBytes == 0 ? "Tudo limpo" : "Calculando…");
            string hudSub = HudOn ? "Ligada agora na tela" : "Desligada · abrir editor";
            string healthSub = HealthScore >= 0 ? "Nota " + HealthScore + "/100 (" + HealthGrade + ")" : "Diagnóstico do PC";

            var tiles = new[] {
                new { T = "Limpar caches", S = cleanSub, I = Ico.Sparkle, Hot = CleanBytes > (512L << 20), C = Theme.Accent, Tab = 2, Tip = "Apagar temporários, Lixeira e caches de shaders" },
                new { T = "Otimizar & Gamer", S = "Ajustes e drivers", I = Ico.Sliders, Hot = false, C = Theme.Accent, Tab = 7, Tip = "Ajustes seguros, Modo Gamer, teste de rede e auditoria de drivers" },
                new { T = "O que mais pesa", S = "Pastas grandes paradas", I = Ico.Search, Hot = false, C = Theme.Accent, Tab = 1, Tip = "Scanner de pastas e arquivos esquecidos" },
                new { T = "Mapa de espaço", S = "Treemap e arquivos", I = Ico.Layers, Hot = false, C = Theme.Accent, Tab = 12, Tip = "Explore visualmente o que ocupa seus discos" },
                new { T = "HUD em jogos", S = hudSub, I = Ico.Monitor, Hot = HudOn, C = Theme.Green, Tab = 9, Tip = "Overlay em tempo real (FPS, 1% low, CPU, GPU, VRAM)" },
                new { T = "Saúde & drivers", S = healthSub, I = Ico.Shield, Hot = HealthScore >= 0 && HealthScore < 75, C = Theme.Amber, Tab = 10, Tip = "Ver diagnóstico completo e drivers" }
            };

            for (int i = 0; i < tiles.Length; i++)
            {
                int col = i % cols, row = i / cols;
                int x = r.X + pad + col * (cw + gap), y = yStart + row * (ch + gap);
                if (y + ch > r.Bottom - Theme.Px(4)) break;
                int w0 = col == cols - 1 ? Math.Max(40, r.Right - pad - x) : cw;
                Rectangle tr = new Rectangle(x, y, w0, ch);
                int targetTab = tiles[i].Tab;
                Action tileAct = targetTab == 2
                    ? (Action)delegate { if (GoClean != null) GoClean(0, 0, "shaders"); else if (Go != null) Go(2); }
                    : delegate { if (Go != null) Go(targetTab); };
                hits.Add(new Hit { R = tr, Tip = tiles[i].Tip, Act = tileAct });
                bool hov = hover == hits.Count - 1;
                Color activeCol = tiles[i].Hot ? tiles[i].C : Theme.Accent;
                Theme.FillRound(g, tr, Theme.RadiusControl, hov ? Theme.Hover : Theme.Panel2, hov ? activeCol : Theme.Blend(Theme.Border, 190, Theme.Panel));

                int ib = Math.Min(Theme.Px(34), Math.Max(Theme.Px(22), ch - Theme.Px(14))), ix = tr.X + Theme.Px(10), iy = tr.Y + (tr.Height - ib) / 2;
                Rectangle iconBox = new Rectangle(ix, iy, ib, ib);
                Color iconTint = tiles[i].Hot ? activeCol : (hov ? Theme.Accent : Theme.Muted);
                Theme.FillRound(g, iconBox, Theme.RadiusSmall, Theme.Blend(tiles[i].Hot || hov ? activeCol : Theme.Text, Theme.IsLight ? 16 : 20, Theme.Panel2), tiles[i].Hot || hov ? (Color?)Theme.Alpha(activeCol, 70) : null);
                int isz = Math.Max(Theme.Px(12), ib - Theme.Px(14));
                Ico.Draw(g, tiles[i].I, new Rectangle(ix + (ib - isz) / 2, iy + (ib - isz) / 2, isz, isz), iconTint);

                int tx = ix + ib + Theme.Px(10), tw = Math.Max(20, tr.Right - Theme.Px(22) - tx);
                Theme.Draw(g, "›", Theme.F(10f, FontStyle.Regular), hov ? activeCol : Theme.Alpha(Theme.Muted, 170), new Rectangle(tr.Right - Theme.Px(18), tr.Y, Theme.Px(10), tr.Height), StringAlignment.Far, StringAlignment.Center);
                if (ch < Theme.Px(46))
                {
                    Line(g, tiles[i].T, Theme.FSU(8.8f), Theme.Text, tx, tr.Y, tw, tr.Height);
                }
                else
                {
                    int cy = tr.Y + tr.Height / 2;
                    Line(g, tiles[i].T, Theme.FSU(9.3f), Theme.Text, tx, cy - Theme.Px(18), tw, Theme.Px(18));
                    Line(g, tiles[i].S, Theme.F(8.2f, FontStyle.Regular), tiles[i].I == Ico.Monitor && HudOn ? Theme.Green : (tiles[i].Hot ? activeCol : Theme.Muted), tx, cy + Theme.Px(1), tw, Theme.Px(17));
                }
            }
        }

        void PaintDisks(Graphics g, Rectangle r)
        {
            Card(g, r, "Espaço em disco");
            int pad = Theme.Px(16);
            Btn(g, new Rectangle(r.Right - pad - Theme.Px(102), r.Y + Theme.Px(8), Theme.Px(102), Theme.Px(26)), "Ver discos ›", 0, 0, 14, null, "Abre a aba Discos (saúde S.M.A.R.T. e detalhes)");
            int y = r.Y + Theme.Px(44), avail = r.Bottom - Theme.Px(12) - y;
            int n = Math.Max(1, Math.Min(4, Drives.Count));
            int rh = Math.Min(Theme.Px(68), avail / n);
            if (Drives.Count == 0) { Theme.Draw(g, "Nenhuma unidade encontrada.", Theme.F(9.2f, FontStyle.Regular), Theme.Muted, new Rectangle(r.X + pad, y, r.Width - pad * 2, Theme.Px(24)), StringAlignment.Near, StringAlignment.Center); return; }
            for (int i = 0; i < Math.Min(4, Drives.Count); i++)
            {
                DriveCard d = Drives[i];
                double used = d.UsedFraction; int lv = UsageMath.DiskLevel(used); Color c = Theme.Level(lv);
                Rectangle dr = new Rectangle(r.X + pad - Theme.Px(4), y, r.Width - pad * 2 + Theme.Px(8), rh - Theme.Px(4));
                hits.Add(new Hit { R = dr, Tip = "Clique para abrir " + d.Title + " no mapa de armazenamento", Act = delegate { if (Go != null) Go(12); } });
                bool hov = hover == hits.Count - 1;
                if (hov) Theme.FillRound(g, dr, Theme.RadiusSmall, Theme.Hover, null);

                int line = Theme.Px(18);
                Theme.DrawTrim(g, d.Title, Theme.FSU(9.3f), Theme.Text, new Rectangle(r.X + pad, y + Theme.Px(3), r.Width / 2 - pad, line), StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisCharacter);
                Theme.Draw(g, Fmt.Size(d.Free) + " livres (" + (used * 100).ToString("0") + "%)", Theme.F(8.6f, FontStyle.Regular), Theme.Muted, new Rectangle(r.X + r.Width / 2, y + Theme.Px(3), r.Width / 2 - pad, line), StringAlignment.Far, StringAlignment.Center);
                Rectangle tr = new Rectangle(r.X + pad, y + line + Theme.Px(7), r.Width - pad * 2, Theme.Px(7));
                Theme.FillRound(g, tr, tr.Height / 2, Theme.Blend(Theme.Text, 16, Theme.Panel), null);
                Theme.FillRound(g, new Rectangle(tr.X, tr.Y, Math.Max(tr.Height, (int)(tr.Width * Math.Max(0.02, used))), tr.Height), tr.Height / 2, c, null);
                if (rh >= Theme.Px(54))
                {
                    int dot = Theme.Px(6), sy = tr.Bottom + Theme.Px(7);
                    using (SolidBrush db = new SolidBrush(c)) g.FillEllipse(db, r.X + pad, sy + Theme.Px(5), dot, dot);
                    Theme.DrawTrim(g, Fmt.Size(d.Total - d.Free) + " usados de " + Fmt.Size(d.Total) + " · " + UsageMath.DiskText(used), Theme.F(8.2f, FontStyle.Regular), Theme.Muted, new Rectangle(r.X + pad + dot + Theme.Px(7), sy, r.Width - pad * 2 - dot - Theme.Px(7), Theme.Px(16)), StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisCharacter);
                }
                y += rh;
            }
        }

        void PaintDevice(Graphics g, Rectangle r)
        {
            Card(g, r, "Seu computador");
            int pad = Theme.Px(16);
            Btn(g, new Rectangle(r.Right - pad - Theme.Px(92), r.Y + Theme.Px(8), Theme.Px(92), Theme.Px(26)), "Meu PC ›", 0, 0, 6, null, "Ver especificações completas do hardware e placa-mãe");
            string[][] rows = {
                new string[] { "Nome", Device.Name }, new string[] { "CPU", Device.Cpu }, new string[] { "Memória", Device.Ram },
                new string[] { "GPU", Device.Gpu }, new string[] { "Sistema", Device.Os }, new string[] { "Ligado", Device.Uptime } };
            int y = r.Y + Theme.Px(38), endY = r.Bottom - Theme.Px(10);
            int rh = Math.Max(Theme.Px(16), (endY - y) / rows.Length);
            int lx = r.X + pad, vx = lx + Theme.Px(74), vw = Math.Max(40, r.Right - pad - vx);
            g.SetClip(new Rectangle(r.X + Theme.Px(4), r.Y + Theme.Px(36), Math.Max(10, r.Width - Theme.Px(8)), Math.Max(10, endY - (r.Y + Theme.Px(36)))));
            Font rf = Theme.F(rh < Theme.Px(20) ? 8.3f : 8.9f, FontStyle.Regular);
            for (int i = 0; i < rows.Length; i++)
            {
                string[] row = rows[i];
                if (y + rh > endY + Theme.Px(2)) break;
                if (i > 0) using (Pen dv = new Pen(Theme.Alpha(Theme.Border, 90))) g.DrawLine(dv, lx, y, r.Right - pad, y);
                Theme.Draw(g, row[0], rf, Theme.Muted, new Rectangle(lx, y, Theme.Px(72), rh), StringAlignment.Near, StringAlignment.Center);
                Theme.DrawTrim(g, string.IsNullOrEmpty(row[1]) ? "—" : row[1], rf, Theme.Text, new Rectangle(vx, y, vw, rh), StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisCharacter);
                y += rh;
            }
            g.ResetClip();
        }

        void PaintHistory(Graphics g, Rectangle r)
        {
            Card(g, r, "Limpezas recentes");
            int pad = Theme.Px(16);
            long sum = 0, max = 0; int count = 0;
            foreach (long v in Freed) { sum += v; if (v > max) max = v; if (v > 0) count++; }
            int[] opts = { 7, 30, 90 }; string[] names = { "7 dias", "30 dias", "90 dias" };
            int x = r.Right - pad;
            for (int i = opts.Length - 1; i >= 0; i--)
            {
                int tw = Theme.Px(58); x -= tw;
                Rectangle tr = new Rectangle(x, r.Y + Theme.Px(8), tw, Theme.Px(26));
                int days = opts[i]; bool on = RangeDays == days;
                hits.Add(new Hit { R = tr, Act = delegate { RangeDays = days; if (RangeChanged != null) RangeChanged(); Invalidate(); } });
                bool hov = hover == hits.Count - 1;
                if (on) Theme.FillRound(g, tr, Theme.RadiusControl, Theme.Blend(Theme.Accent, 34, Theme.Panel), Theme.Alpha(Theme.Accent, 120));
                else if (hov) Theme.FillRound(g, tr, Theme.RadiusControl, Theme.Hover, null);
                Theme.Draw(g, names[i], Theme.F(8.6f, FontStyle.Regular), on ? Theme.Text : Theme.Muted, tr, StringAlignment.Center, StringAlignment.Center);
                x -= Theme.Px(4);
            }
            int titleW = (int)Math.Ceiling(g.MeasureString("Limpezas recentes", Theme.FSU(10.0f), 10000, StringFormat.GenericTypographic).Width) + Theme.Px(14);
            int sumX = r.X + pad + titleW;
            int sumW = x - sumX - Theme.Px(8);
            if (sumW >= Theme.Px(80) && sum > 0)
                Theme.DrawTrim(g, Fmt.Size(sum) + " em " + count + (count == 1 ? " dia" : " dias"),
                    Theme.FSU(8.8f), Theme.Accent,
                    new Rectangle(sumX, r.Y + Theme.Px(10), sumW, Theme.Px(22)), StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisCharacter);

            Rectangle plot = new Rectangle(r.X + pad + Theme.Px(46), r.Y + Theme.Px(44), r.Width - pad * 2 - Theme.Px(46), Math.Max(28, r.Height - Theme.Px(44) - Theme.Px(28)));
            if (plot.Width < 40 || plot.Height < 24) return;
            double top = Math.Max(1.0, max);
            using (Pen grid = new Pen(Theme.Blend(Theme.Text, 14, Theme.Panel)))
                for (int k = 0; k <= 2; k++)
                {
                    int gy = plot.Bottom - plot.Height * k / 2;
                    g.DrawLine(grid, plot.X, gy, plot.Right, gy);
                    Theme.Draw(g, k == 0 ? "0" : (max <= 0 ? "" : Fmt.Size((long)(top * k / 2))), Theme.F(8.0f, FontStyle.Regular), Theme.Muted, new Rectangle(r.X + pad, gy - Theme.Px(8), Theme.Px(42), Theme.Px(16)), StringAlignment.Far, StringAlignment.Center);
                }
            if (sum == 0)
                Theme.Draw(g, "Nenhuma limpeza registrada neste período", Theme.F(8.8f, FontStyle.Regular), Theme.Muted, new Rectangle(plot.X, plot.Y, plot.Width, plot.Height - Theme.Px(6)), StringAlignment.Center, StringAlignment.Center);
            int nb = Freed.Length; if (nb == 0) return;
            double slot = (double)plot.Width / nb; int bw = Math.Max(2, (int)(slot * 0.62));
            for (int i = 0; i < nb; i++)
            {
                int bx = plot.X + (int)(slot * i + (slot - bw) / 2);
                int bhh = Freed[i] <= 0 ? 0 : Math.Max(Theme.Px(3), (int)(plot.Height * Freed[i] / top));
                Rectangle br = new Rectangle(bx, plot.Bottom - bhh, bw, bhh);
                barRects.Add(new Rectangle(plot.X + (int)(slot * i), plot.Y, Math.Max(1, (int)slot), plot.Height));
                if (bhh > 0) Theme.FillRound(g, br, Math.Min(Theme.Px(3), bw / 2), i == hoverBar ? Theme.AccentHover : Theme.Accent, null);
                else using (SolidBrush b = new SolidBrush(Theme.Blend(Theme.Text, 18, Theme.Panel))) g.FillRectangle(b, bx, plot.Bottom - Theme.Px(2), bw, Theme.Px(2));
            }
            DateTime today = DateTime.Now.Date;
            Font lf = Theme.F(8.2f, FontStyle.Regular);
            int[] marks = { 0, nb / 2, nb - 1 };
            for (int m = 0; m < marks.Length; m++)
            {
                string t = today.AddDays(-(nb - 1 - marks[m])).ToString("dd/MM");
                int cx = plot.X + (int)(slot * marks[m] + slot / 2);
                StringAlignment al = m == 0 ? StringAlignment.Near : (m == 2 ? StringAlignment.Far : StringAlignment.Center);
                int rx = al == StringAlignment.Near ? cx - bw / 2 : (al == StringAlignment.Far ? cx + bw / 2 - Theme.Px(54) : cx - Theme.Px(27));
                Theme.Draw(g, t, lf, Theme.Muted, new Rectangle(rx, plot.Bottom + Theme.Px(4), Theme.Px(54), Theme.Px(16)), al, StringAlignment.Center);
            }
        }

        int HitAt(Point p) { for (int i = 0; i < hits.Count; i++) if (hits[i].R.Contains(p)) return i; return -1; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitAt(e.Location), hb = -1;
            for (int i = 0; i < barRects.Count; i++) if (barRects[i].Contains(e.Location)) { hb = i; break; }
            string tip = h >= 0 ? hits[h].Tip : "";
            if (hb >= 0 && Freed.Length > hb)
                tip = DateTime.Now.Date.AddDays(-(Freed.Length - 1 - hb)).ToString("dd/MM/yyyy") + ": " + (Freed[hb] > 0 ? Fmt.Size(Freed[hb]) + " liberados" : "nada limpo");
            if (h != hover || hb != hoverBar) { hover = h; hoverBar = hb; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            if (tip != lastTip) { lastTip = tip; try { tt.SetToolTip(this, tip); } catch { } }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; hoverBar = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            int h = HitAt(e.Location);
            if (h >= 0 && hits[h].Act != null) hits[h].Act();
            base.OnMouseDown(e);
        }
    }
}

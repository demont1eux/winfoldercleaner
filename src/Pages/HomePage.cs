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

    // Aba Início: resumo simples e amigável (inspirada em painéis como o MangoDisk, sem copiar).
    // Estado do PC em anéis, dados do computador, limpeza recomendada, espaço dos discos e histórico de limpezas.
    public class HomePage : ListPage
    {
        readonly HomeView view = new HomeView();
        readonly System.Windows.Forms.Timer live = new System.Windows.Forms.Timer();
        readonly FlatBtn btnScan, btnStorage;
        bool polling, measuring;
        DateTime lastClean = DateTime.MinValue;
        public Action<int> Go;   // preenchido pela janela principal: abre outra aba

        public HomePage() : base("Início", "Um resumo simples do seu computador")
        {
            Chips.Visible = false; Detail.Visible = false; List.Visible = false; Search.Visible = false;
            Controls.Add(view);
            view.Go = delegate(int tab) { if (Go != null) Go(tab); };
            view.RefreshClean = delegate { MeasureCleanup(true); };
            view.RangeChanged = delegate { LoadHistory(); };

            btnScan = new FlatBtn("Procurar o que pesa", 1, Ico.Search); btnScan.Tip = "Abre o Scanner: o que mais pesa no PC e está parado";
            btnScan.Click += delegate { if (Go != null) Go(1); };
            btnStorage = new FlatBtn("Ver armazenamento", 0, Ico.Layers); btnStorage.Tip = "Mapa do espaço de cada disco e pasta";
            btnStorage.Click += delegate { if (Go != null) Go(12); };
            AddHead(btnStorage); AddHead(btnScan);

            live.Interval = 2000;
            live.Tick += delegate { if (Visible && Activity.Active) Poll(); };
            VisibleChanged += delegate { if (Visible) live.Start(); else live.Stop(); };
        }

        public override void DoLayout()
        {
            base.DoLayout();
            Chips.Visible = false; Detail.Visible = false; List.Visible = false; Search.Visible = false;
            if (view == null || Width < 100 || Height < 100) return;
            int pad = Theme.Px(22), top = Theme.Px(68) + Theme.Px(16);
            view.SetBounds(pad, top, Width - pad * 2, Math.Max(100, Height - top - Theme.Px(16)));
        }

        public void Load()
        {
            view.Device = HomeView.ReadDevice();
            LoadDrives(); LoadHistory(); Poll();
            if ((DateTime.Now - lastClean).TotalMinutes > 2) MeasureCleanup(false);
            if (Visible) live.Start();
        }

        void Poll()
        {
            if (polling) return;
            polling = true;
            Work.Run(delegate
            {
                HwSnapshot s = null;
                try { s = HwMonitor.Capture(false); } catch (Exception ex) { Crash.Log("Início", "Sensores", ex); }
                polling = false;
                if (s != null) Work.Post(this, delegate
                {
                    view.Cpu = s.CpuUsagePct; view.Ram = s.RamUsagePct; view.Gpu = s.GpuUsagePct; view.Temp = s.CpuTempC ?? s.GpuTempC;
                    view.Live = true;
                    if (s.CpuName != "") view.Device.Cpu = s.CpuName + (s.CpuCores > 0 ? " · " + s.CpuCores + " núcleos" : "");
                    if (s.GpuName != "") view.Device.Gpu = s.GpuName;
                    if (s.RamTotalBytes > 0) view.Device.Ram = Fmt.Size(s.RamTotalBytes);
                    view.Invalidate();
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

    // Um único controle desenha todos os cartões (menos controles, repintura barata) e trata os cliques.
    public class HomeView : Control
    {
        public double Cpu, Ram, FreedMax; public double? Gpu, Temp; public bool Live;
        public long CleanBytes = -1; public DateTime CleanAt;
        public List<DriveCard> Drives = new List<DriveCard>();
        public long[] Freed = new long[0]; public int FreedDays = 30, RangeDays = 30;
        public DeviceInfo Device = new DeviceInfo();
        public Action<int> Go; public Action RefreshClean, RangeChanged;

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
            try { d.Os = Environment.OSVersion.VersionString.Replace("Microsoft ", "").Replace("Windows NT ", "Windows ") + (Environment.Is64BitOperatingSystem ? " · 64 bits" : ""); } catch { }
            try { TimeSpan up = TimeSpan.FromMilliseconds((uint)Environment.TickCount); d.Uptime = up.TotalDays >= 1 ? (int)up.TotalDays + " d " + up.Hours + " h" : up.Hours + " h " + up.Minutes + " min"; } catch { }
            return d;
        }

        // ---------------------------------------------------------------- pintura
        static void Card(Graphics g, Rectangle r, string title)
        {
            Theme.FillRound(g, r, Theme.Px(14), Theme.Panel, Theme.Border);
            if (title != "") Theme.Draw(g, title, Theme.FSU(10.4f), Theme.Text, new Rectangle(r.X + Theme.Px(18), r.Y + Theme.Px(12), r.Width - Theme.Px(36), Theme.Px(22)), StringAlignment.Near, StringAlignment.Center);
        }

        void Btn(Graphics g, Rectangle r, string text, bool primary, int icon, int tab, Action act, string tip)
        {
            Hit h = new Hit { R = r, Tip = tip, Act = act ?? delegate { if (Go != null) Go(tab); } };
            hits.Add(h);
            bool hov = hover == hits.Count - 1;
            Color fill = primary ? (hov ? Theme.AccentHover : Theme.Accent) : (hov ? Theme.Hover : Theme.Panel2);
            Color txt = primary ? Theme.OnAccent : Theme.Text;
            Theme.FillRound(g, r, Theme.Px(9), fill, primary ? (Color?)null : Theme.Border);
            Font f = Theme.FSU(9.2f);
            int isz = Theme.Px(15), gap = Theme.Px(7);
            int tw = (int)Math.Ceiling(g.MeasureString(text, f, 10000, StringFormat.GenericTypographic).Width);
            int tot = (icon != 0 ? isz + gap : 0) + tw, x = r.X + (r.Width - tot) / 2;
            if (icon != 0) { Ico.Draw(g, icon, new Rectangle(x, r.Y + (r.Height - isz) / 2, isz, isz), txt); x += isz + gap; }
            Theme.Draw(g, text, f, txt, new Rectangle(x - 2, r.Y, tw + 10, r.Height), StringAlignment.Near, StringAlignment.Center);
        }

        void Ring(Graphics g, Rectangle box, string label, double? pct, string valueText, Color col)
        {
            int th = Theme.Px(10);
            Rectangle arc = new Rectangle(box.X + th, box.Y + th, box.Width - th * 2, box.Width - th * 2);
            using (Pen bg = new Pen(Theme.Blend(Theme.Text, 16, Theme.Panel), th) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawArc(bg, arc, 135f, 270f);
            if (pct.HasValue)
            {
                float sweep = 270f * (float)Math.Max(0, Math.Min(100, pct.Value)) / 100f;
                if (sweep > 1f) using (Pen fg = new Pen(col, th) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(fg, arc, 135f, sweep);
            }
            Theme.Draw(g, valueText, Theme.Display(17f), pct.HasValue ? Theme.Text : Theme.Muted, arc, StringAlignment.Center, StringAlignment.Center);
            Theme.Draw(g, label, Theme.F(9.4f, FontStyle.Regular), Theme.Muted, new Rectangle(box.X - Theme.Px(10), arc.Bottom - Theme.Px(2), box.Width + Theme.Px(20), Theme.Px(22)), StringAlignment.Center, StringAlignment.Center);
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            hits.Clear(); barRects.Clear();
            int w = Width, h = Height, gap = Theme.Px(14);
            if (w < 300 || h < 300) return;
            int h1 = Math.Max(Theme.Px(190), (h - gap * 2) * 30 / 100);
            int h2 = Math.Max(Theme.Px(176), (h - gap * 2) * 31 / 100);
            int h3 = Math.Max(Theme.Px(150), h - h1 - h2 - gap * 2);
            int wA = (w - gap) * 58 / 100;
            PaintStatus(g, new Rectangle(0, 0, wA, h1));
            PaintDevice(g, new Rectangle(wA + gap, 0, w - wA - gap, h1));
            int wC = (w - gap) * 42 / 100;
            PaintClean(g, new Rectangle(0, h1 + gap, wC, h2));
            PaintDisks(g, new Rectangle(wC + gap, h1 + gap, w - wC - gap, h2));
            PaintHistory(g, new Rectangle(0, h1 + h2 + gap * 2, w, h3));
        }

        void PaintStatus(Graphics g, Rectangle r)
        {
            Card(g, r, "Estado do PC");
            string verdict; Color vc;
            if (!Live) { verdict = "Lendo os sensores..."; vc = Theme.Muted; }
            else if (UsageMath.LoadLevel(Ram) >= 2) { verdict = "Memória quase cheia"; vc = Theme.Red; }
            else if (UsageMath.LoadLevel(Cpu) >= 2) { verdict = "Processador no limite"; vc = Theme.Red; }
            else if (Temp.HasValue && UsageMath.TempLevel(Temp.Value) >= 2) { verdict = "Temperatura alta"; vc = Theme.Red; }
            else if (UsageMath.LoadLevel(Ram) == 1 || UsageMath.LoadLevel(Cpu) == 1) { verdict = "Em uso, mas tranquilo"; vc = Theme.Amber; }
            else { verdict = "Tudo certo agora"; vc = Theme.Green; }
            int dot = Theme.Px(9);
            Font vf = Theme.F(9.4f, FontStyle.Regular);
            int vw = (int)Math.Ceiling(g.MeasureString(verdict, vf, 10000, StringFormat.GenericTypographic).Width);
            int vx = r.Right - Theme.Px(18) - vw;
            using (SolidBrush b = new SolidBrush(vc)) g.FillEllipse(b, vx - dot - Theme.Px(8), r.Y + Theme.Px(12) + (Theme.Px(22) - dot) / 2, dot, dot);
            Theme.Draw(g, verdict, vf, Theme.Muted, new Rectangle(vx - 2, r.Y + Theme.Px(12), vw + 8, Theme.Px(22)), StringAlignment.Near, StringAlignment.Center);

            int n = 4, availH = r.Height - Theme.Px(44) - Theme.Px(34), ringW = Math.Min(Math.Min(Theme.Px(170), (r.Width - Theme.Px(36)) / n), availH + Theme.Px(16));
            int totalW = ringW * n, x0 = r.X + (r.Width - totalW) / 2;
            int ry = r.Y + Theme.Px(40) + Math.Max(0, (availH - (ringW - Theme.Px(16))) / 2);
            Ring(g, new Rectangle(x0 + Theme.Px(8), ry, ringW - Theme.Px(16), ringW - Theme.Px(16)), "Processador", Live ? (double?)Cpu : null, Live ? Cpu.ToString("0") + "%" : "…", Theme.Level(UsageMath.LoadLevel(Cpu)));
            Ring(g, new Rectangle(x0 + ringW + Theme.Px(8), ry, ringW - Theme.Px(16), ringW - Theme.Px(16)), "Memória", Live ? (double?)Ram : null, Live ? Ram.ToString("0") + "%" : "…", Theme.Level(UsageMath.LoadLevel(Ram)));
            Ring(g, new Rectangle(x0 + ringW * 2 + Theme.Px(8), ry, ringW - Theme.Px(16), ringW - Theme.Px(16)), "Placa de vídeo", Gpu, Gpu.HasValue ? Gpu.Value.ToString("0") + "%" : "N/D", Theme.Level(UsageMath.LoadLevel(Gpu ?? 0)));
            Ring(g, new Rectangle(x0 + ringW * 3 + Theme.Px(8), ry, ringW - Theme.Px(16), ringW - Theme.Px(16)), "Temperatura", Temp.HasValue ? (double?)Math.Min(100, Temp.Value) : null, Temp.HasValue ? Temp.Value.ToString("0") + "°" : "N/D", Theme.Level(Temp.HasValue ? UsageMath.TempLevel(Temp.Value) : 0));
        }

        void PaintDevice(Graphics g, Rectangle r)
        {
            Card(g, r, "Seu computador");
            string[][] rows = {
                new string[] { "Nome", Device.Name }, new string[] { "Processador", Device.Cpu }, new string[] { "Memória", Device.Ram },
                new string[] { "Vídeo", Device.Gpu }, new string[] { "Sistema", Device.Os }, new string[] { "Ligado há", Device.Uptime } };
            int y = r.Y + Theme.Px(46), rh = Math.Max(Theme.Px(22), (r.Bottom - Theme.Px(14) - y) / rows.Length);
            int lx = r.X + Theme.Px(18), vx = lx + Theme.Px(92), vw = r.Right - Theme.Px(18) - vx;
            foreach (string[] row in rows)
            {
                Theme.Draw(g, row[0], Theme.F(9.2f, FontStyle.Regular), Theme.Muted, new Rectangle(lx, y, Theme.Px(90), rh), StringAlignment.Near, StringAlignment.Center);
                Theme.DrawTrim(g, string.IsNullOrEmpty(row[1]) ? "—" : row[1], Theme.F(9.4f, FontStyle.Regular), Theme.Text, new Rectangle(vx, y, vw, rh), StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisCharacter);
                y += rh;
            }
        }

        void PaintClean(Graphics g, Rectangle r)
        {
            Card(g, r, "Limpeza recomendada");
            int pad = Theme.Px(18);
            // ícone redondo, só como enfeite suave
            int isz = Theme.Px(54); Rectangle ic = new Rectangle(r.Right - pad - isz, r.Y + Theme.Px(46), isz, isz);
            using (SolidBrush b = new SolidBrush(Theme.Blend(Theme.Accent, 30, Theme.Panel))) g.FillEllipse(b, ic);
            Ico.Draw(g, Ico.Sparkle, new Rectangle(ic.X + Theme.Px(14), ic.Y + Theme.Px(14), isz - Theme.Px(28), isz - Theme.Px(28)), Theme.Accent);
            Theme.Draw(g, "Dá para liberar", Theme.F(9.4f, FontStyle.Regular), Theme.Muted, new Rectangle(r.X + pad, r.Y + Theme.Px(42), r.Width - pad * 2 - isz, Theme.Px(20)), StringAlignment.Near, StringAlignment.Center);
            string big = CleanBytes < 0 ? "Calculando…" : Fmt.Size(CleanBytes);
            Theme.Draw(g, big, Theme.Display(CleanBytes < 0 ? 20f : 28f), CleanBytes > 0 ? Theme.Accent : Theme.Text, new Rectangle(r.X + pad, r.Y + Theme.Px(62), r.Width - pad * 2 - isz, Theme.Px(50)), StringAlignment.Near, StringAlignment.Center);
            string cap = CleanBytes < 0 ? "Somando lixeira, temporários e cache de vídeo" : (CleanBytes == 0 ? "Nada para limpar agora" : "Lixeira, temporários e cache de vídeo · verificado às " + CleanAt.ToString("HH:mm"));
            Theme.DrawTrim(g, cap, Theme.F(8.8f, FontStyle.Regular), Theme.Muted, new Rectangle(r.X + pad, r.Y + Theme.Px(114), r.Width - pad * 2, Theme.Px(20)), StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisCharacter);
            int bh = Theme.Px(36), by = r.Bottom - pad - bh;
            int rw = Theme.Px(42);
            Btn(g, new Rectangle(r.X + pad, by, r.Width - pad * 2 - rw - Theme.Px(8), bh), "Revisar e limpar", true, Ico.Sparkle, 2, null, "Abre a aba Limpeza para escolher o que apagar");
            Btn(g, new Rectangle(r.Right - pad - rw, by, rw, bh), "", false, Ico.Refresh, 0, delegate { if (RefreshClean != null) RefreshClean(); }, "Calcular de novo");
        }

        void PaintDisks(Graphics g, Rectangle r)
        {
            Card(g, r, "Espaço em disco");
            int pad = Theme.Px(18);
            Btn(g, new Rectangle(r.Right - pad - Theme.Px(128), r.Y + Theme.Px(10), Theme.Px(128), Theme.Px(28)), "Analisar espaço", false, 0, 12, null, "Abre o mapa de armazenamento");
            int y = r.Y + Theme.Px(50), avail = r.Bottom - Theme.Px(12) - y;
            int n = Math.Max(1, Math.Min(4, Drives.Count));
            int rh = Math.Min(Theme.Px(52), avail / n);
            if (Drives.Count == 0) { Theme.Draw(g, "Nenhuma unidade encontrada.", Theme.F(9.4f, FontStyle.Regular), Theme.Muted, new Rectangle(r.X + pad, y, r.Width - pad * 2, Theme.Px(24)), StringAlignment.Near, StringAlignment.Center); return; }
            for (int i = 0; i < Math.Min(4, Drives.Count); i++)
            {
                DriveCard d = Drives[i];
                double used = d.UsedFraction; int lv = UsageMath.DiskLevel(used); Color c = Theme.Level(lv);
                int line = Theme.Px(20);
                Theme.DrawTrim(g, d.Title, Theme.FSU(9.4f), Theme.Text, new Rectangle(r.X + pad, y, r.Width / 2 - pad, line), StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisCharacter);
                Theme.Draw(g, Fmt.Size(d.Free) + " livres de " + Fmt.Size(d.Total), Theme.F(9f, FontStyle.Regular), Theme.Muted, new Rectangle(r.X + r.Width / 2, y, r.Width / 2 - pad, line), StringAlignment.Far, StringAlignment.Center);
                Rectangle tr = new Rectangle(r.X + pad, y + line + Theme.Px(4), r.Width - pad * 2, Theme.Px(10));
                Theme.FillRound(g, tr, tr.Height / 2, Theme.Blend(Theme.Text, 16, Theme.Panel), null);
                Theme.FillRound(g, new Rectangle(tr.X, tr.Y, Math.Max(tr.Height, (int)(tr.Width * Math.Max(0.02, used))), tr.Height), tr.Height / 2, c, null);
                y += rh;
            }
        }

        void PaintHistory(Graphics g, Rectangle r)
        {
            Card(g, r, "Limpezas recentes");
            int pad = Theme.Px(18);
            long sum = 0, max = 0; int count = 0;
            foreach (long v in Freed) { sum += v; if (v > max) max = v; if (v > 0) count++; }
            // períodos à direita
            int[] opts = { 7, 30, 90 }; string[] names = { "7 dias", "30 dias", "90 dias" };
            int x = r.Right - pad;
            for (int i = opts.Length - 1; i >= 0; i--)
            {
                int tw = Theme.Px(66); x -= tw;
                Rectangle tr = new Rectangle(x, r.Y + Theme.Px(10), tw, Theme.Px(28));
                int days = opts[i]; bool on = RangeDays == days;
                hits.Add(new Hit { R = tr, Act = delegate { RangeDays = days; if (RangeChanged != null) RangeChanged(); Invalidate(); } });
                bool hov = hover == hits.Count - 1;
                if (on) Theme.FillRound(g, tr, Theme.Px(8), Theme.Blend(Theme.Accent, 34, Theme.Panel), null);
                else if (hov) Theme.FillRound(g, tr, Theme.Px(8), Theme.Hover, null);
                Theme.Draw(g, names[i], Theme.F(9f, FontStyle.Regular), on ? Theme.Text : Theme.Muted, tr, StringAlignment.Center, StringAlignment.Center);
                x -= Theme.Px(4);
            }
            Theme.Draw(g, sum > 0 ? "Liberado: " + Fmt.Size(sum) + " em " + count + (count == 1 ? " dia" : " dias") : "Nada limpo neste período ainda", Theme.F(9.4f, FontStyle.Regular), sum > 0 ? Theme.Accent : Theme.Muted,
                new Rectangle(r.X + pad + Theme.Px(150), r.Y + Theme.Px(12), Math.Max(50, x - r.X - pad - Theme.Px(160)), Theme.Px(22)), StringAlignment.Near, StringAlignment.Center);

            Rectangle plot = new Rectangle(r.X + pad + Theme.Px(52), r.Y + Theme.Px(52), r.Width - pad * 2 - Theme.Px(52), r.Height - Theme.Px(52) - Theme.Px(34));
            if (plot.Width < 40 || plot.Height < 30) return;
            double top = Math.Max(1.0, max);
            // grade com 3 linhas e rótulos legíveis
            using (Pen grid = new Pen(Theme.Blend(Theme.Text, 14, Theme.Panel)))
                for (int k = 0; k <= 2; k++)
                {
                    int gy = plot.Bottom - plot.Height * k / 2;
                    g.DrawLine(grid, plot.X, gy, plot.Right, gy);
                    Theme.Draw(g, k == 0 ? "0" : (max <= 0 ? "" : Fmt.Size((long)(top * k / 2))), Theme.F(8.4f, FontStyle.Regular), Theme.Muted, new Rectangle(r.X + pad, gy - Theme.Px(9), Theme.Px(48), Theme.Px(18)), StringAlignment.Far, StringAlignment.Center);
                }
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
            Font lf = Theme.F(8.6f, FontStyle.Regular);
            int[] marks = { 0, nb / 2, nb - 1 };
            for (int m = 0; m < marks.Length; m++)
            {
                string t = today.AddDays(-(nb - 1 - marks[m])).ToString("dd/MM");
                int cx = plot.X + (int)(slot * marks[m] + slot / 2);
                StringAlignment al = m == 0 ? StringAlignment.Near : (m == 2 ? StringAlignment.Far : StringAlignment.Center);
                int rx = al == StringAlignment.Near ? cx - bw / 2 : (al == StringAlignment.Far ? cx + bw / 2 - Theme.Px(60) : cx - Theme.Px(30));
                Theme.Draw(g, t, lf, Theme.Muted, new Rectangle(rx, plot.Bottom + Theme.Px(6), Theme.Px(60), Theme.Px(18)), al, StringAlignment.Center);
            }
        }

        // ---------------------------------------------------------------- mouse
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

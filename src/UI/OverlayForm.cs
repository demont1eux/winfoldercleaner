using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Sobreposição (HUD) flutuante transparente e click-through (estilo MSI Afterburner).
    // Nunca injeta DLL em jogos (100% seguro contra anti-cheats).
    public class OverlayForm : Form
    {
        static OverlayForm instance;
        public static bool IsActive { get { return instance != null && !instance.IsDisposed && instance.Visible; } }

        OverlayConfig cfg;
        HwSnapshot snap;
        FpsLimiterStatus fpsSt;
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly List<KeyValuePair<string, KeyValuePair<string, Color>>> items = new List<KeyValuePair<string, KeyValuePair<string, Color>>>();

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x20 | 0x08 | 0x80; // WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOPMOST | WS_EX_TOOLWINDOW
                return cp;
            }
        }

        public static void Toggle(OverlayConfig config)
        {
            if (IsActive) { HideOverlay(); return; }
            ShowOverlay(config);
        }

        public static void ShowOverlay(OverlayConfig config)
        {
            if (instance == null || instance.IsDisposed) instance = new OverlayForm();
            instance.ApplyConfig(config ?? OverlayConfig.Load());
            instance.Show();
            instance.RefreshData();
        }

        public static void HideOverlay()
        {
            if (instance != null && !instance.IsDisposed)
            {
                instance.timer.Stop();
                instance.Close();
                instance.Dispose();
            }
            instance = null;
        }

        public static void UpdateIfActive(OverlayConfig config)
        {
            if (IsActive) instance.ApplyConfig(config);
        }

        OverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(12, 14, 20);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            timer.Interval = 1000;
            timer.Tick += delegate { RefreshData(); };
        }

        public void ApplyConfig(OverlayConfig c)
        {
            cfg = c;
            Opacity = Math.Max(0.45, Math.Min(0.96, cfg.OpacityPct / 100.0));
            timer.Start();
            RefreshData();
        }

        void RefreshData()
        {
            Work.Run(delegate
            {
                HwSnapshot s = HwMonitor.Capture(false);
                FpsLimiterStatus f = FpsLimiter.GetStatus();
                Work.Post(this, delegate
                {
                    if (IsDisposed) return;
                    snap = s;
                    fpsSt = f;
                    BuildItems();
                    ResizeAndPlace();
                    Invalidate();
                });
            });
        }

        static Color TempColor(double? t, Color def)
        {
            if (!t.HasValue) return def;
            if (t.Value >= 85) return Theme.Red;
            if (t.Value >= 72) return Theme.Amber;
            return Theme.Green;
        }

        void BuildItems()
        {
            items.Clear();
            if (cfg == null || snap == null) return;
            Color acc = cfg.AccentColor();

            if (cfg.ShowRefreshFps)
            {
                string fpsVal = (fpsSt != null && fpsSt.RtssInstalled && fpsSt.CurrentRtssLimit > 0)
                    ? fpsSt.CurrentRtssLimit + " FPS (RTSS) / " + fpsSt.MonitorHz + " Hz"
                    : (fpsSt != null ? fpsSt.MonitorHz + " Hz" : "60 Hz");
                items.Add(new KeyValuePair<string, KeyValuePair<string, Color>>("TELA", new KeyValuePair<string, Color>(fpsVal, acc)));
            }
            if (cfg.ShowGpu)
            {
                string g = snap.GpuUsagePct.HasValue ? snap.GpuUsagePct.Value.ToString("0") + "%" : "N/D";
                if (cfg.ShowGpuTemp && snap.GpuTempC.HasValue) g += " · " + snap.GpuTempC.Value.ToString("0") + "°C";
                items.Add(new KeyValuePair<string, KeyValuePair<string, Color>>("GPU", new KeyValuePair<string, Color>(g, TempColor(snap.GpuTempC, acc))));
            }
            else if (cfg.ShowGpuTemp && snap.GpuTempC.HasValue)
            {
                items.Add(new KeyValuePair<string, KeyValuePair<string, Color>>("GPU °C", new KeyValuePair<string, Color>(snap.GpuTempC.Value.ToString("0") + "°C", TempColor(snap.GpuTempC, acc))));
            }

            if (cfg.ShowVram && snap.VramTotalBytes > 0)
            {
                string v = Fmt.Size(snap.VramUsedBytes) + " / " + Fmt.Size(snap.VramTotalBytes);
                items.Add(new KeyValuePair<string, KeyValuePair<string, Color>>("VRAM", new KeyValuePair<string, Color>(v, Theme.Text)));
            }

            if (cfg.ShowCpu)
            {
                string c = snap.CpuUsagePct.ToString("0") + "%";
                if (cfg.ShowCpuClock && snap.CpuClockMhz > 0) c += " · " + snap.CpuClockMhz + "MHz";
                if (cfg.ShowCpuTemp && snap.CpuTempC.HasValue) c += " · " + snap.CpuTempC.Value.ToString("0") + "°C";
                items.Add(new KeyValuePair<string, KeyValuePair<string, Color>>("CPU", new KeyValuePair<string, Color>(c, TempColor(snap.CpuTempC, acc))));
            }
            else if (cfg.ShowCpuTemp && snap.CpuTempC.HasValue)
            {
                items.Add(new KeyValuePair<string, KeyValuePair<string, Color>>("CPU °C", new KeyValuePair<string, Color>(snap.CpuTempC.Value.ToString("0") + "°C", TempColor(snap.CpuTempC, acc))));
            }

            if (cfg.ShowRam)
            {
                items.Add(new KeyValuePair<string, KeyValuePair<string, Color>>("RAM", new KeyValuePair<string, Color>(Fmt.Size(snap.RamUsedBytes) + " (" + snap.RamUsagePct + "%)", snap.RamUsagePct >= 88 ? Theme.Red : Theme.Text)));
            }

            if (cfg.ShowDiskTemp)
            {
                foreach (DiskTempInfo d in snap.Disks)
                {
                    if (d.TempC.HasValue)
                    {
                        items.Add(new KeyValuePair<string, KeyValuePair<string, Color>>("SSD", new KeyValuePair<string, Color>(d.TempC.Value.ToString("0") + "°C", TempColor(d.TempC, Theme.Green))));
                        break;
                    }
                }
            }

            if (cfg.ShowClock)
                items.Add(new KeyValuePair<string, KeyValuePair<string, Color>>("HORA", new KeyValuePair<string, Color>(DateTime.Now.ToString("HH:mm:ss"), Theme.Muted)));
        }

        void ResizeAndPlace()
        {
            if (cfg == null) return;
            float fs = Math.Max(8.5f, Math.Min(15f, cfg.FontSize));
            int pad = Theme.Px(10);
            int rowH = (int)(fs * 2.1f);
            int w, h;

            if (cfg.Horizontal)
            {
                using (Graphics g = CreateGraphics())
                using (Font f = Theme.Mono(fs))
                {
                    int totW = pad * 2;
                    foreach (var it in items)
                    {
                        string s = it.Key + " " + it.Value.Key + "   ";
                        totW += (int)Math.Ceiling(g.MeasureString(s, f).Width);
                    }
                    w = Math.Max(Theme.Px(220), totW);
                }
                h = rowH + pad;
            }
            else
            {
                w = Theme.Px((int)(210 + (fs - 9) * 18));
                h = Math.Max(Theme.Px(40), pad * 2 + items.Count * rowH);
            }

            Size = new Size(w, h);
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int m = Theme.Px(14);
            int x = (cfg.Corner == "TopRight" || cfg.Corner == "BottomRight") ? wa.Right - w - m : wa.Left + m;
            int y = (cfg.Corner == "BottomLeft" || cfg.Corner == "BottomRight") ? wa.Bottom - h - m : wa.Top + m;
            Location = new Point(x, y);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);
            if (cfg == null) return;

            Color acc = cfg.AccentColor();
            using (Pen border = new Pen(Color.FromArgb(90, acc), 1f))
                g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);

            float fs = Math.Max(8.5f, Math.Min(15f, cfg.FontSize));
            int pad = Theme.Px(10);
            int rowH = (int)(fs * 2.1f);

            using (Font fKey = Theme.F(fs - 1f, FontStyle.Bold))
            using (Font fVal = Theme.Mono(fs))
            {
                if (cfg.Horizontal)
                {
                    int x = pad;
                    int y = (Height - rowH) / 2;
                    foreach (var it in items)
                    {
                        string kTxt = it.Key + " ";
                        string vTxt = it.Value.Key + "   ";
                        int kw = (int)Math.Ceiling(g.MeasureString(kTxt, fKey).Width);
                        int vw = (int)Math.Ceiling(g.MeasureString(vTxt, fVal).Width);
                        Theme.Draw(g, kTxt, fKey, acc, new Rectangle(x, y, kw + 4, rowH), StringAlignment.Near, StringAlignment.Center);
                        Theme.Draw(g, vTxt, fVal, it.Value.Value, new Rectangle(x + kw, y, vw + 4, rowH), StringAlignment.Near, StringAlignment.Center);
                        x += kw + vw;
                    }
                }
                else
                {
                    int y = pad;
                    foreach (var it in items)
                    {
                        Theme.Draw(g, it.Key, fKey, acc, new Rectangle(pad, y, Theme.Px(68), rowH), StringAlignment.Near, StringAlignment.Center);
                        Theme.Draw(g, it.Value.Key, fVal, it.Value.Value, new Rectangle(pad + Theme.Px(66), y, Width - pad * 2 - Theme.Px(66), rowH), StringAlignment.Far, StringAlignment.Center);
                        y += rowH;
                    }
                }
            }
        }
    }
}

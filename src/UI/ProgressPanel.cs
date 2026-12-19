using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Tela cheia de andamento: mostra o que o programa está fazendo, em letras grandes, com barra de progresso.
    // Usada ao apagar cache, esvaziar a Lixeira, testar a internet, medir a velocidade e rodar a manutenção.
    public class ProgressPanel : Control
    {
        public static ProgressPanel Instance;
        public static bool Busy { get { return Instance != null && Instance.op != null; } }
        public static bool Working { get { return Instance != null && Instance.op != null && !Instance.done; } }

        Op op; Action<Op> after;
        readonly Timer timer = new Timer();
        readonly FlatBtn btn;
        Bitmap blurBg;
        bool done; int tick;

        public ProgressPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true; Visible = false; BackColor = Theme.Bg;
            btn = new FlatBtn("Cancelar", 0); btn.Click += delegate { Press(); };
            Controls.Add(btn);
            timer.Interval = 40; timer.Tick += delegate { try { Tick(); } catch (Exception ex) { Crash.Log(ex); } };
            Instance = this;
        }

        // Roda "work" em segundo plano e mostra o andamento. "after" é chamado (na tela principal) quando o usuário fecha o painel.
        public static bool Go(Op op, Action<Op> work, Action<Op> after)
        {
            ProgressPanel p = Instance;
            if (p == null || p.op != null) return false;
            p.Start(op, after);
            Work.Run(delegate
            {
                try { work(op); }
                catch (Exception ex) { op.Error = ex.Message; Crash.Log(ex); }
                finally { op.Finished = true; }
            });
            return true;
        }

        public void Start(Op o, Action<Op> afterClose)
        {
            op = o; after = afterClose; done = false; tick = 0;
            CaptureBlurBackdrop();
            if (Parent != null) SetBounds(0, 0, Parent.ClientSize.Width, Parent.ClientSize.Height);
            btn.Text = "Cancelar"; btn.Style = 0; btn.Enabled = o.Cancellable; btn.Visible = true;
            Visible = true; BringToFront(); Layout2(); Focus();
            timer.Start(); Invalidate();
        }

        void CaptureBlurBackdrop()
        {
            if (blurBg != null) { blurBg.Dispose(); blurBg = null; }
            if (Parent == null) return;
            int w = Parent.ClientSize.Width, h = Parent.ClientSize.Height;
            if (w < 64 || h < 64) return;
            try
            {
                using (Bitmap full = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    Parent.DrawToBitmap(full, new Rectangle(0, 0, w, h));
                    int sw = Math.Max(64, w / 2), sh = Math.Max(48, h / 2);
                    Bitmap bmp = new Bitmap(sw, sh, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    using (Graphics gs = Graphics.FromImage(bmp))
                    {
                        gs.InterpolationMode = InterpolationMode.Bilinear;
                        gs.DrawImage(full, new Rectangle(0, 0, sw, sh), new Rectangle(0, 0, w, h), GraphicsUnit.Pixel);
                    }
                    // Box-blur separável em 2 passagens (horizontal + vertical) via LockBits: liso e sem blocos
                    BoxBlur(bmp, 6);
                    BoxBlur(bmp, 4);
                    blurBg = bmp;
                }
            }
            catch { if (blurBg != null) { blurBg.Dispose(); blurBg = null; } }
        }

        static void BoxBlur(Bitmap bmp, int radius)
        {
            int w = bmp.Width, h = bmp.Height;
            var rect = new Rectangle(0, 0, w, h);
            var bd = bmp.LockBits(rect, System.Drawing.Imaging.ImageLockMode.ReadWrite, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                int stride = Math.Abs(bd.Stride);
                byte[] src = new byte[stride * h];
                byte[] tmp = new byte[stride * h];
                System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, src, 0, src.Length);
                int div = radius * 2 + 1;

                // Horizontal
                for (int y = 0; y < h; y++)
                {
                    int row = y * stride;
                    int rSum = 0, gSum = 0, bSum = 0;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int xk = Math.Max(0, Math.Min(w - 1, k)) * 4 + row;
                        bSum += src[xk]; gSum += src[xk + 1]; rSum += src[xk + 2];
                    }
                    for (int x = 0; x < w; x++)
                    {
                        int dst = row + x * 4;
                        tmp[dst] = (byte)(bSum / div);
                        tmp[dst + 1] = (byte)(gSum / div);
                        tmp[dst + 2] = (byte)(rSum / div);
                        tmp[dst + 3] = 255;
                        int xOut = Math.Max(0, x - radius) * 4 + row;
                        int xIn = Math.Min(w - 1, x + radius + 1) * 4 + row;
                        bSum += src[xIn] - src[xOut];
                        gSum += src[xIn + 1] - src[xOut + 1];
                        rSum += src[xIn + 2] - src[xOut + 2];
                    }
                }

                // Vertical
                for (int x = 0; x < w; x++)
                {
                    int col = x * 4;
                    int rSum = 0, gSum = 0, bSum = 0;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int yk = Math.Max(0, Math.Min(h - 1, k)) * stride + col;
                        bSum += tmp[yk]; gSum += tmp[yk + 1]; rSum += tmp[yk + 2];
                    }
                    for (int y = 0; y < h; y++)
                    {
                        int dst = y * stride + col;
                        src[dst] = (byte)(bSum / div);
                        src[dst + 1] = (byte)(gSum / div);
                        src[dst + 2] = (byte)(rSum / div);
                        src[dst + 3] = 255;
                        int yOut = Math.Max(0, y - radius) * stride + col;
                        int yIn = Math.Min(h - 1, y + radius + 1) * stride + col;
                        bSum += tmp[yIn] - tmp[yOut];
                        gSum += tmp[yIn + 1] - tmp[yOut + 1];
                        rSum += tmp[yIn + 2] - tmp[yOut + 2];
                    }
                }

                System.Runtime.InteropServices.Marshal.Copy(src, 0, bd.Scan0, src.Length);
            }
            finally { bmp.UnlockBits(bd); }
        }

        void Press()
        {
            if (op == null) return;
            if (done) { Close(); return; }
            op.Cancel = true; btn.Enabled = false; btn.Text = "Cancelando..."; Invalidate();
        }

        void Close()
        {
            timer.Stop(); Visible = false;
            if (blurBg != null) { blurBg.Dispose(); blurBg = null; }
            Action<Op> a = after; Op o = op; op = null; after = null;
            if (a != null) { try { a(o); } catch (Exception ex) { Crash.Report(ex); } }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
                if (blurBg != null) { blurBg.Dispose(); blurBg = null; }
            }
            base.Dispose(disposing);
        }

        void Tick()
        {
            if (op == null) return;
            tick++;
            if (op.Finished && !done)
            {
                done = true;
                if (op.AutoClose && !op.Failed && !op.Cancel) { Close(); return; }
                btn.Text = "Concluir"; btn.Style = op.Failed ? 2 : 4; btn.Enabled = true; Layout2(); Focus();
            }
            if (Activity.Active) Invalidate();   // v3.1: minimizado não redesenha
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Layout2(); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Escape || k == Keys.Enter || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (op != null && (e.KeyCode == Keys.Escape || (done && e.KeyCode == Keys.Enter))) { Press(); e.Handled = true; return; }
            base.OnKeyDown(e);
        }

        Rectangle Card()
        {
            int w = Math.Min(Theme.Px(720), Math.Max(Theme.Px(420), Width - Theme.Px(60)));
            int h = Theme.Px(op != null && !op.ShowStats ? 372 : 452);
            return new Rectangle((Width - w) / 2, Math.Max(Theme.Px(10), (Height - h) / 2), w, h);
        }

        void Layout2()
        {
            Rectangle c = Card();
            int bw = Theme.Px(150);
            btn.SetBounds(c.Right - Theme.Px(28) - bw, c.Bottom - Theme.Px(66), bw, Theme.Px(40));
        }

        static string Elapsed(TimeSpan t) { int s = (int)t.TotalSeconds; return s >= 60 ? (s / 60) + " min " + (s % 60).ToString("00") + " s" : s + " s"; }

        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            if (blurBg != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(blurBg, ClientRectangle);
                Color veil = Theme.IsLight ? Color.FromArgb(140, 241, 245, 249) : Color.FromArgb(156, 6, 8, 12);
                using (SolidBrush dim = new SolidBrush(veil)) g.FillRectangle(dim, ClientRectangle);
            }
            else g.Clear(Theme.Bg);
            Op o = op; if (o == null) return;
            Rectangle c = Card();
            Theme.FillRound(g, new Rectangle(c.X - 3, c.Y + 6, c.Width + 6, c.Height + 6), Theme.Px(18), Color.FromArgb(Theme.IsLight ? 45 : 110, 0, 0, 0), null);
            Theme.FillRound(g, c, Theme.Px(16), Theme.Panel, Theme.Border);
            int pad = Theme.Px(28), x = c.X + pad, w = c.Width - pad * 2;
            bool fail = o.Failed, cancelled = o.Cancel && done && !fail;
            Color accent = fail ? Theme.Red : (cancelled ? Theme.Amber : (done ? Theme.Green : Theme.Accent));

            // cabeçalho
            int tx = x;
            if (done) { DrawBadge(g, new Rectangle(x, c.Y + Theme.Px(22), Theme.Px(44), Theme.Px(44)), fail ? 2 : (cancelled ? 1 : 0)); tx = x + Theme.Px(58); }
            string title = done ? (fail ? "Algo deu errado" : (cancelled ? "Cancelado" : "Concluído")) : o.Title;
            Theme.Draw(g, title, Theme.F(20f, FontStyle.Bold), Theme.Text, new Rectangle(tx, c.Y + Theme.Px(20), c.Right - pad - tx, Theme.Px(34)), StringAlignment.Near, StringAlignment.Center);
            string step = done ? (fail ? o.Error : (o.Result != "" ? o.Result : o.Title)) : (o.Cancel ? "Cancelando, aguarde só um instante..." : o.Step);
            Theme.Draw(g, step, Theme.F(11f, FontStyle.Regular), done && fail ? Theme.Red : Theme.Muted, new Rectangle(tx, c.Y + Theme.Px(54), c.Right - pad - tx, Theme.Px(26)), StringAlignment.Near, StringAlignment.Center);

            // número grande (porcentagem ou valor medido)
            string big, bigLabel = o.BigLabel;
            double f = done && !fail && !cancelled ? 1.0 : o.Fraction;
            if (fail && done) big = "";
            else if (o.Big != "" && !done) big = o.Big;
            else if (done && o.Big != "") big = o.Big;
            else if (o.Indeterminate && !done) big = "...";
            else if (o.Total > 0) big = Math.Floor(f * 100) + "%";
            else big = "";
            double[] samples = o.SampleCopy();
            bool spark = !(fail && done) && samples.Length > 2 && samples.Any(v => v > 0);
            int bigW = spark ? w * 45 / 100 : w;
            Theme.Draw(g, big, Theme.F(46f, FontStyle.Bold), accent, new Rectangle(x, c.Y + Theme.Px(92), bigW, Theme.Px(78)), StringAlignment.Near, StringAlignment.Center);
            if (!(fail && done) && bigLabel != "") Theme.Draw(g, bigLabel, Theme.F(10f, FontStyle.Regular), Theme.Muted, new Rectangle(x, c.Y + Theme.Px(166), bigW, Theme.Px(20)), StringAlignment.Near, StringAlignment.Center);
            if (spark) DrawSpark(g, new Rectangle(x + bigW + Theme.Px(8), c.Y + Theme.Px(96), w - bigW - Theme.Px(8), Theme.Px(80)), samples, accent, o.SamplesLabel);

            // barra
            Rectangle bar = new Rectangle(x, c.Y + Theme.Px(196), w, Theme.Px(18));
            Theme.FillRound(g, bar, Theme.Px(9), Theme.Panel2, null);
            if (o.Indeterminate && !done)
            {
                int bw = bar.Width / 4, span = bar.Width + bw;
                int bx = bar.X - bw + (tick * Theme.Px(7)) % span;
                Region old = g.Clip;
                using (GraphicsPath cp = Theme.Round(bar, Theme.Px(9))) g.SetClip(cp, CombineMode.Intersect);
                Theme.FillRound(g, new Rectangle(bx, bar.Y, bw, bar.Height), Theme.Px(9), accent, null);
                g.Clip = old;
            }
            else
            {
                int fw = (int)Math.Round(bar.Width * f);
                if (fw > 0)
                {
                    Rectangle fr = new Rectangle(bar.X, bar.Y, Math.Max(Theme.Px(18), fw), bar.Height);
                    using (LinearGradientBrush lg = new LinearGradientBrush(fr, accent, ControlPaint.Light(accent, 0.25f), LinearGradientMode.Horizontal))
                    using (GraphicsPath p = Theme.Round(fr, Theme.Px(9))) g.FillPath(lg, p);
                    if (!done)
                    {   // brilho que corre pela barra
                        Region old = g.Clip;
                        using (GraphicsPath cp = Theme.Round(fr, Theme.Px(9))) g.SetClip(cp, CombineMode.Intersect);
                        int gx = fr.X + (tick * Theme.Px(6)) % Math.Max(1, fr.Width + Theme.Px(80)) - Theme.Px(80);
                        using (SolidBrush sb = new SolidBrush(Color.FromArgb(46, 255, 255, 255))) g.FillRectangle(sb, gx, fr.Y, Theme.Px(60), fr.Height);
                        g.Clip = old;
                    }
                }
            }

            // linha sob a barra: quanto já foi / tempo
            TimeSpan el = done ? FinishedSpan(o) : DateTime.Now - o.Started;
            string left = o.Detail;
            if (left == "" && o.Total > 0 && !o.Indeterminate)
                left = o.Bytes ? Fmt.Size(Math.Min(o.Done, o.Total)) + " de " + Fmt.Size(o.Total) : "etapa " + Math.Min(o.Total, o.Done + (done ? 0 : 1)) + " de " + o.Total;
            string right = "Tempo: " + Elapsed(el);
            if (!done && !o.Indeterminate && f > 0.03 && f < 0.995 && el.TotalSeconds > 2) right += "  ·  falta cerca de " + Elapsed(TimeSpan.FromSeconds(el.TotalSeconds * (1 - f) / f));
            Theme.Draw(g, left, Theme.F(9.5f, FontStyle.Regular), Theme.Muted, new Rectangle(x, bar.Bottom + Theme.Px(8), w / 2, Theme.Px(22)), StringAlignment.Near, StringAlignment.Center);
            Theme.Draw(g, right, Theme.F(9.5f, FontStyle.Regular), Theme.Muted, new Rectangle(x + w / 2, bar.Bottom + Theme.Px(8), w / 2, Theme.Px(22)), StringAlignment.Far, StringAlignment.Center);

            // quadros de números
            if (o.ShowStats)
            {
                int ty = c.Y + Theme.Px(260), th = Theme.Px(64), gap = Theme.Px(10), tw = (w - gap * 2) / 3;
                Tile(g, new Rectangle(x, ty, tw, th), "LIBERADO", Fmt.Size(Interlocked_Read(ref o.Freed)), Theme.Green);
                Tile(g, new Rectangle(x + tw + gap, ty, tw, th), "ITENS APAGADOS", Fmt.Num(o.Items), Theme.Text);
                Tile(g, new Rectangle(x + (tw + gap) * 2, ty, tw, th), "EM USO (PULADOS)", Fmt.Num(o.Skipped), o.Skipped > 0 ? Theme.Amber : Theme.Muted);
            }

            // o que está sendo feito agora
            if (!done)
            {
                string cur = o.Current;
                Theme.Draw(g, cur == "" ? "" : "Agora:  " + cur, Theme.Mono(8.6f), Theme.Muted, new Rectangle(x, c.Y + Theme.Px(o.ShowStats ? 342 : 262), w, Theme.Px(22)), StringAlignment.Near, StringAlignment.Center);
            }
        }

        static long Interlocked_Read(ref long v) { return System.Threading.Interlocked.Read(ref v); }

        static TimeSpan FinishedSpan(Op o)
        {
            if (o.EndedAt == DateTime.MinValue) o.EndedAt = DateTime.Now;
            return o.EndedAt - o.Started;
        }

        static void Tile(Graphics g, Rectangle r, string label, string value, Color vc)
        {
            Theme.FillRound(g, r, Theme.Px(10), Theme.Panel2, null);
            Theme.Draw(g, label, Theme.F(7.8f, FontStyle.Bold), Theme.Muted, new Rectangle(r.X + Theme.Px(14), r.Y + Theme.Px(8), r.Width - Theme.Px(20), Theme.Px(16)), StringAlignment.Near, StringAlignment.Center);
            Theme.Draw(g, value, Theme.F(15f, FontStyle.Bold), vc, new Rectangle(r.X + Theme.Px(14), r.Y + Theme.Px(26), r.Width - Theme.Px(20), Theme.Px(30)), StringAlignment.Near, StringAlignment.Center);
        }

        static void DrawBadge(Graphics g, Rectangle r, int kind)
        {
            Color c = kind == 0 ? Theme.Green : (kind == 1 ? Theme.Amber : Theme.Red);
            Theme.FillRound(g, r, r.Width / 2, Color.FromArgb(38, c), null);
            using (Pen p = new Pen(c, Theme.Px(3)))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, u = r.Width / 8;
                if (kind == 0) g.DrawLines(p, new Point[] { new Point(cx - u * 2, cy), new Point(cx - u / 2, cy + u * 3 / 2), new Point(cx + u * 5 / 2, cy - u * 3 / 2) });
                else if (kind == 1) g.DrawLine(p, cx - u * 2, cy, cx + u * 2, cy);
                else { g.DrawLine(p, cx - u * 3 / 2, cy - u * 3 / 2, cx + u * 3 / 2, cy + u * 3 / 2); g.DrawLine(p, cx + u * 3 / 2, cy - u * 3 / 2, cx - u * 3 / 2, cy + u * 3 / 2); }
            }
        }

        static void DrawSpark(Graphics g, Rectangle r, double[] v, Color c, string label)
        {
            double max = 1; foreach (double d in v) if (d > max) max = d;
            max *= 1.1;
            Theme.FillRound(g, r, Theme.Px(10), Theme.Panel2, null);
            Rectangle a = new Rectangle(r.X + Theme.Px(10), r.Y + Theme.Px(10), r.Width - Theme.Px(20), r.Height - Theme.Px(26));
            if (a.Width < 20 || a.Height < 10) return;
            PointF[] pts = new PointF[v.Length];
            for (int i = 0; i < v.Length; i++)
                pts[i] = new PointF(a.X + (float)i / Math.Max(1, v.Length - 1) * a.Width, a.Bottom - (float)(v[i] / max) * a.Height);
            PointF[] area = new PointF[v.Length + 2];
            Array.Copy(pts, area, v.Length); area[v.Length] = new PointF(a.Right, a.Bottom); area[v.Length + 1] = new PointF(a.X, a.Bottom);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(46, c))) g.FillPolygon(b, area);
            using (Pen p = new Pen(c, 2f)) g.DrawLines(p, pts);
            if (label != "") Theme.Draw(g, label, Theme.F(7.8f, FontStyle.Regular), Theme.Muted, new Rectangle(r.X + Theme.Px(10), r.Bottom - Theme.Px(18), r.Width - Theme.Px(20), Theme.Px(16)), StringAlignment.Near, StringAlignment.Center);
        }
    }
}

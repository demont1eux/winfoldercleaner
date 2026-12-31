using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // ------------------------------------------------------------------ painel de detalhes com cache em bitmap para rolagem instantânea
    public class Detail
    {
        public string Title = "", Pill = "", Advice = "", Path = "", AdviceHead = "O QUE FAZER";
        public Color PillColor = Theme.Muted;
        public List<KeyValuePair<string, string>> Secs = new List<KeyValuePair<string, string>>();
        public List<Part> Parts = new List<Part>();
        public string PartsHead = "DENTRO DESTA PASTA";
        public Bitmap PreviewImage;
        public string PreviewText = "";
        public void Add(string head, string body) { if (!string.IsNullOrEmpty(body)) Secs.Add(new KeyValuePair<string, string>(head, body)); }
    }

    public class DetailView : Control
    {
        Detail d; int scroll, contentH, cachedSig;
        SmoothScroller smooth;
        Bitmap cachedBmp;
        readonly DarkScrollBar sb = new DarkScrollBar { TrackColor = Theme.Panel, Dock = DockStyle.None };

        public DetailView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
            sb.Scroll += delegate { scroll = sb.Value; InvalidateBody(); };
            Controls.Add(sb);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (smooth != null) { smooth.Dispose(); smooth = null; }
                DropCache();
            }
            base.Dispose(disposing);
        }

        void DropCache() { if (cachedBmp != null) { cachedBmp.Dispose(); cachedBmp = null; } cachedSig = 0; }
        void InvalidateBody()
        {
            if (!IsHandleCreated) return;
            Invalidate(new Rectangle(Theme.Px(2), Theme.Px(4), Math.Max(1, Width - Theme.Px(4)), Math.Max(1, Height - Theme.Px(8))));
        }

        static int DetailSig(Detail x, int availW)
        {
            if (x == null) return 0;
            unchecked
            {
                int h = 17;
                h = h * 31 + (x.Title ?? "").GetHashCode();
                h = h * 31 + (x.Pill ?? "").GetHashCode();
                h = h * 31 + (x.Advice ?? "").GetHashCode();
                h = h * 31 + (x.Path ?? "").GetHashCode();
                h = h * 31 + x.PillColor.ToArgb();
                h = h * 31 + x.Secs.Count;
                foreach (var kv in x.Secs) { h = h * 31 + (kv.Key ?? "").GetHashCode(); h = h * 31 + (kv.Value ?? "").GetHashCode(); }
                h = h * 31 + x.Parts.Count;
                foreach (var p in x.Parts) { h = h * 31 + (p.Name ?? "").GetHashCode(); h = h * 31 + p.Size.GetHashCode(); }
                h = h * 31 + availW;
                h = h * 31 + (x.PreviewText ?? "").GetHashCode();
                h = h * 31 + (x.PreviewImage != null ? x.PreviewImage.GetHashCode() : 0);
                h = h * 31 + Theme.Panel.ToArgb();
                h = h * 31 + Theme.Text.ToArgb();
                h = h * 31 + Theme.Accent.ToArgb();
                return h;
            }
        }

        public void Show(Detail x)
        {
            bool same = d != null && x != null && d.Title == x.Title && d.Path == x.Path;
            int availW = Width - Theme.Px(14);
            int ns = DetailSig(x, availW);
            if (same && ns == cachedSig && cachedBmp != null) return;
            d = x;
            if (!same) scroll = 0;
            DropCache();
            if (IsHandleCreated && d != null) RebuildCache();
            else if (d == null) contentH = 0;
            SyncScroll();
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            sb.TrackColor = Theme.Panel;
            sb.SetBounds(Width - Theme.Px(12), Theme.Px(6), Theme.Px(10), Math.Max(10, Height - Theme.Px(12)));
            DropCache();
            if (IsHandleCreated && d != null) RebuildCache();
            SyncScroll();
        }

        void RebuildCache()
        {
            int cw = Math.Max(80, Width - Theme.Px(14));
            using (Graphics mg = CreateGraphics()) contentH = Render(mg, false, cw);
            if (contentH > 0 && contentH <= 4096)
            {
                cachedBmp = new Bitmap(cw, contentH);
                using (Graphics bg = Graphics.FromImage(cachedBmp))
                {
                    bg.Clear(Theme.Panel);
                    bg.SmoothingMode = SmoothingMode.AntiAlias;
                    bg.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                    Render(bg, true, cw);
                }
                cachedSig = DetailSig(d, cw);
            }
        }

        void SyncScroll()
        {
            int max = Math.Max(0, contentH - Height + Theme.Px(12));
            if (scroll > max) scroll = max;
            sb.TrackColor = Theme.Panel;
            sb.Visible = contentH > Height && d != null;
            if (sb.Visible) { sb.Minimum = 0; sb.Maximum = Math.Max(1, contentH); sb.LargeChange = Math.Max(1, Height); sb.SmallChange = Theme.Px(40); sb.Value = scroll; }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (smooth == null) smooth = new SmoothScroller(delegate(int v) { scroll = v; SyncScroll(); InvalidateBody(); });
            int max = Math.Max(0, contentH - Height + Theme.Px(12));
            if (!smooth.Running) smooth.Reset(scroll, max); else smooth.SetMax(max);
            smooth.Wheel(e.Delta, SmoothScroller.NotchPixels(Theme.Px(44)));
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            if (Parent != null) g.Clear(Parent.BackColor);
            Theme.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Theme.RadiusCard, Theme.Panel, Theme.Border);
            int cw = Math.Max(10, Width - (sb.Visible ? Theme.Px(14) : Theme.Px(4)));
            g.SetClip(new Rectangle(Theme.Px(2), Theme.Px(6), cw, Math.Max(10, Height - Theme.Px(12))));
            if (d == null)
            {
                Render(g, true, cw);
            }
            else if (cachedBmp != null && cachedBmp.Width == cw)
            {
                g.DrawImageUnscaled(cachedBmp, Theme.Px(2), Theme.Px(6) - scroll);
            }
            else
            {
                g.TranslateTransform(Theme.Px(2), Theme.Px(6) - scroll);
                Render(g, true, cw);
                g.ResetTransform();
            }
            g.ResetClip();
        }

        int Render(Graphics g, bool draw, int availW)
        {
            int pad = Theme.Px(16);
            float w = Math.Max(80, availW - pad * 2);
            if (d == null)
            {
                if (draw)
                {
                    int bsz = Theme.Px(48), isz = Theme.Px(20);
                    int cy = Math.Max(Theme.Px(36), Height / 2 - Theme.Px(62));
                    Rectangle badge = new Rectangle((availW - bsz) / 2, cy, bsz, bsz);
                    using (SolidBrush sbg = new SolidBrush(Theme.SurfaceSubtle)) g.FillEllipse(sbg, badge);
                    using (Pen bp = new Pen(Theme.Border)) g.DrawEllipse(bp, badge);
                    Ico.Draw(g, Ico.Search, new Rectangle(badge.X + (bsz - isz) / 2, badge.Y + (bsz - isz) / 2, isz, isz), Theme.Alpha(Theme.Muted, 190));
                    Theme.Draw(g, "Selecione um item", Theme.FSU(10.8f), Theme.Text, new Rectangle(pad, badge.Bottom + Theme.Px(14), (int)w, Theme.Px(24)), StringAlignment.Center, StringAlignment.Center);
                    string hint = "Clique em qualquer linha da lista para ver o que é, o impacto e as opções disponíveis.";
                    using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center })
                    using (SolidBrush hb = new SolidBrush(Theme.Muted))
                        g.DrawString(hint, Theme.F(9.2f, FontStyle.Regular), hb, new RectangleF(pad + Theme.Px(8), badge.Bottom + Theme.Px(40), Math.Max(40, w - Theme.Px(16)), Theme.Px(74)), sf);
                }
                return 0;
            }
            float y = pad - Theme.Px(4);
            if (draw) y = Theme.Wrapped(g, d.Title, Theme.FSU(12.8f), Theme.Text, pad, y, w) + Theme.Px(8);
            else y += Theme.Measure(g, d.Title, Theme.FSU(12.8f), w) + Theme.Px(8);

            if (d.Pill != "")
            {
                if (draw)
                {
                    Font pf = Theme.FSU(8.8f);
                    int pw = Math.Min((int)w, (int)Math.Ceiling(g.MeasureString(d.Pill, pf).Width) + Theme.Px(26));
                    Rectangle pr = new Rectangle(pad, (int)y, pw, Theme.Px(24));
                    Theme.FillRound(g, pr, Theme.RadiusSmall, Theme.Blend(d.PillColor, 26, Theme.Panel), Theme.Alpha(d.PillColor, 90));
                    int ms = Theme.Px(6);
                    using (SolidBrush mb = new SolidBrush(d.PillColor)) g.FillEllipse(mb, pr.X + Theme.Px(8), pr.Y + (pr.Height - ms) / 2, ms, ms);
                    Theme.Draw(g, d.Pill, pf, Theme.Text, new Rectangle(pr.X + Theme.Px(19), pr.Y, pr.Width - Theme.Px(24), pr.Height), StringAlignment.Near, StringAlignment.Center);
                }
                y += Theme.Px(34);
            }

            Font fh = Theme.FSU(8.4f), ft = Theme.F(9.3f, FontStyle.Regular);
            if (d.Advice != "")
            {
                float h = Theme.Measure(g, d.Advice, Theme.F(9.4f, FontStyle.Regular), w - Theme.Px(28));
                int boxH = (int)h + Theme.Px(44);
                if (draw)
                {
                    Rectangle box = new Rectangle(pad, (int)y, (int)w, boxH);
                    Theme.FillRound(g, box, Theme.RadiusControl, Theme.Blend(d.PillColor, Theme.IsLight ? 14 : 18, Theme.Panel), Theme.Alpha(d.PillColor, Theme.IsLight ? 60 : 50));
                    Theme.FillRound(g, new Rectangle(box.X + Theme.Px(3), box.Y + Theme.Px(8), Theme.Px(3), box.Height - Theme.Px(16)), Theme.Px(2), d.PillColor, null);
                    Theme.Draw(g, Theme.Sentence(d.AdviceHead), fh, d.PillColor, new Rectangle(box.X + Theme.Px(14), box.Y + Theme.Px(8), box.Width - Theme.Px(24), Theme.Px(16)), StringAlignment.Near, StringAlignment.Center);
                    Theme.Wrapped(g, d.Advice, Theme.F(9.4f, FontStyle.Regular), Theme.Text, box.X + Theme.Px(14), box.Y + Theme.Px(26), w - Theme.Px(26));
                }
                y += boxH + Theme.Px(16);
            }

            foreach (var kv in d.Secs) y = Section(g, kv.Key, kv.Value, pad, y, w, fh, ft, draw);

            if (d.Parts.Count > 0)
            {
                if (draw)
                {
                    using (Pen sp = new Pen(Theme.Divider)) g.DrawLine(sp, pad, (int)y - Theme.Px(5), pad + (int)w, (int)y - Theme.Px(5));
                    Theme.Draw(g, Theme.Sentence(d.PartsHead), fh, Theme.Muted, new Rectangle(pad, (int)y, (int)w, Theme.Px(18)), StringAlignment.Near, StringAlignment.Center);
                }
                y += Theme.Px(22);
                long max = Math.Max(1, d.Parts.Max(p => p.Size));
                foreach (Part p in d.Parts)
                {
                    Color kc = Theme.KindColor(p.Kind);
                    if (draw)
                    {
                        using (SolidBrush b = new SolidBrush(kc)) g.FillEllipse(b, pad, (int)y + Theme.Px(7), Theme.Px(7), Theme.Px(7));
                        Theme.Draw(g, p.Name, Theme.FSU(9.2f), Theme.Text, new Rectangle(pad + Theme.Px(14), (int)y, (int)w - Theme.Px(96), Theme.Px(20)), StringAlignment.Near, StringAlignment.Center);
                        Theme.Draw(g, Fmt.Size(p.Size), Theme.FSU(9.2f), Theme.Text, new Rectangle(pad + (int)w - Theme.Px(82), (int)y, Theme.Px(82), Theme.Px(20)), StringAlignment.Far, StringAlignment.Center);
                    }
                    y += Theme.Px(22);
                    if (draw)
                    {
                        Rectangle br = new Rectangle(pad + Theme.Px(14), (int)y, (int)w - Theme.Px(14), Theme.Px(4));
                        Theme.FillRound(g, br, 2, Theme.Panel2, null);
                        Theme.FillRound(g, new Rectangle(br.X, br.Y, Math.Max(3, (int)(br.Width * Math.Sqrt((double)p.Size / max))), br.Height), 2, kc, null);
                    }
                    y += Theme.Px(8);
                    string kn = Theme.KindName(p.Kind);
                    string line = (kn != "" ? kn : "") + (p.Note != "" ? (kn != "" ? " — " : "") + p.Note : "");
                    if (line != "")
                    {
                        if (draw) y = Theme.Wrapped(g, line, Theme.F(8.3f, FontStyle.Regular), kn != "" ? kc : Theme.Muted, pad + Theme.Px(14), y, w - Theme.Px(14));
                        else y += Theme.Measure(g, line, Theme.F(8.3f, FontStyle.Regular), w - Theme.Px(14));
                    }
                    y += Theme.Px(9);
                }
                y += Theme.Px(6);
            }
            if (d.PreviewImage != null)
            {
                int maxW = Math.Max(60, (int)w);
                int maxH = Theme.Px(160);
                double sc = Math.Min((double)maxW / d.PreviewImage.Width, (double)maxH / d.PreviewImage.Height);
                if (sc > 1.0) sc = 1.0;
                int pw = Math.Max(1, (int)Math.Round(d.PreviewImage.Width * sc));
                int ph = Math.Max(1, (int)Math.Round(d.PreviewImage.Height * sc));
                if (draw)
                {
                    using (Pen sp = new Pen(Theme.Divider)) g.DrawLine(sp, pad, (int)y - Theme.Px(5), pad + (int)w, (int)y - Theme.Px(5));
                    Theme.Draw(g, "Prévia de imagem", fh, Theme.Muted, new Rectangle(pad, (int)y, (int)w, Theme.Px(18)), StringAlignment.Near, StringAlignment.Center);
                    Rectangle box = new Rectangle(pad, (int)y + Theme.Px(22), pw + Theme.Px(8), ph + Theme.Px(8));
                    Theme.FillRound(g, box, Theme.RadiusSmall, Theme.Panel2, Theme.Border);
                    g.DrawImage(d.PreviewImage, new Rectangle(box.X + Theme.Px(4), box.Y + Theme.Px(4), pw, ph));
                }
                y += Theme.Px(22) + ph + Theme.Px(20);
            }
            else if (!string.IsNullOrEmpty(d.PreviewText))
            {
                Font mf = Theme.Mono(8.0f);
                float th = Theme.Measure(g, d.PreviewText, mf, w - Theme.Px(20));
                int boxH = Math.Min(Theme.Px(220), (int)th + Theme.Px(16));
                if (draw)
                {
                    using (Pen sp = new Pen(Theme.Divider)) g.DrawLine(sp, pad, (int)y - Theme.Px(5), pad + (int)w, (int)y - Theme.Px(5));
                    Theme.Draw(g, "Prévia de texto", fh, Theme.Muted, new Rectangle(pad, (int)y, (int)w, Theme.Px(18)), StringAlignment.Near, StringAlignment.Center);
                    Rectangle box = new Rectangle(pad, (int)y + Theme.Px(22), (int)w, boxH);
                    Theme.FillRound(g, box, Theme.RadiusSmall, Theme.Panel2, Theme.Border);
                    GraphicsState ps = g.Save();
                    g.SetClip(new Rectangle(box.X + Theme.Px(6), box.Y + Theme.Px(6), box.Width - Theme.Px(12), box.Height - Theme.Px(12)));
                    Theme.Wrapped(g, d.PreviewText, mf, Theme.Text, box.X + Theme.Px(8), box.Y + Theme.Px(8), w - Theme.Px(20));
                    g.Restore(ps);
                }
                y += Theme.Px(22) + boxH + Theme.Px(14);
            }

            if (d.Path != "") y = Section(g, "Caminho", d.Path, pad, y, w, fh, Theme.Mono(8.3f), draw);
            return (int)y + Theme.Px(14);
        }

        float Section(Graphics g, string head, string body, int pad, float y, float w, Font fh, Font fb, bool draw)
        {
            if (draw)
            {
                using (Pen sp = new Pen(Theme.Divider)) g.DrawLine(sp, pad, (int)y - Theme.Px(5), pad + (int)w, (int)y - Theme.Px(5));
                Theme.Draw(g, Theme.Sentence(head), fh, Theme.Muted, new Rectangle(pad, (int)y, (int)w, Theme.Px(18)), StringAlignment.Near, StringAlignment.Center);
            }
            y += Theme.Px(19);
            if (draw) return Theme.Wrapped(g, body, fb, Theme.Text, pad, y, w) + Theme.Px(14);
            return y + Theme.Measure(g, body, fb, w) + Theme.Px(14);
        }
    }
}

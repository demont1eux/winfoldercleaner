using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // ------------------------------------------------------------------ painel de detalhes (card arredondado + clip + scrollbar)
    public class Detail
    {
        public string Title = "", Pill = "", Advice = "", Path = "", AdviceHead = "O QUE FAZER";
        public Color PillColor = Theme.Muted;
        public List<KeyValuePair<string, string>> Secs = new List<KeyValuePair<string, string>>();
        public List<Part> Parts = new List<Part>();
        public string PartsHead = "DENTRO DESTA PASTA";
        public void Add(string head, string body) { if (!string.IsNullOrEmpty(body)) Secs.Add(new KeyValuePair<string, string>(head, body)); }
    }

    public class DetailView : Control
    {
        Detail d; int scroll, contentH;
        readonly DarkScrollBar sb = new DarkScrollBar { TrackColor = Theme.Panel, Dock = DockStyle.None };
        public DetailView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            sb.Scroll += delegate { scroll = sb.Value; Invalidate(); };
            Controls.Add(sb);
        }
        public void Show(Detail x)
        {
            bool same = d != null && x != null && d.Title == x.Title && d.Path == x.Path;
            d = x; if (!same) scroll = 0;
            if (IsHandleCreated) { using (Graphics g = CreateGraphics()) contentH = Render(g, false); }
            SyncScroll();
            Invalidate();
        }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            sb.SetBounds(Width - Theme.Px(12), Theme.Px(6), Theme.Px(10), Math.Max(10, Height - Theme.Px(12)));
            if (IsHandleCreated && d != null) { using (Graphics g = CreateGraphics()) contentH = Render(g, false); }
            SyncScroll();
        }
        void SyncScroll()
        {
            int max = Math.Max(0, contentH - Height + Theme.Px(12));
            if (scroll > max) scroll = max;
            sb.Visible = contentH > Height && d != null;
            if (sb.Visible) { sb.Minimum = 0; sb.Maximum = Math.Max(1, contentH); sb.LargeChange = Math.Max(1, Height); sb.SmallChange = Theme.Px(40); sb.Value = scroll; }
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            scroll = Math.Max(0, Math.Min(Math.Max(0, contentH - Height + Theme.Px(12)), scroll - Math.Sign(e.Delta) * Theme.Px(65)));
            SyncScroll();
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            if (Parent != null) g.Clear(Parent.BackColor);
            Theme.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Theme.Px(10), Theme.Panel, Theme.Border);
            g.SetClip(new Rectangle(Theme.Px(2), Theme.Px(6), Math.Max(10, Width - (sb.Visible ? Theme.Px(14) : Theme.Px(4))), Math.Max(10, Height - Theme.Px(12))));
            Render(g, true);
            g.ResetClip();
        }
        int Render(Graphics g, bool draw)
        {
            int pad = Theme.Px(16);
            int availW = Width - (sb.Visible ? Theme.Px(14) : Theme.Px(4));
            float w = Math.Max(80, availW - pad * 2);
            if (d == null)
            {
                if (draw)
                {
                    int cy = Math.Max(Theme.Px(60), Height / 2 - Theme.Px(46));
                    int sz = Theme.Px(44);
                    Rectangle circle = new Rectangle((Width - sz) / 2, cy, sz, sz);
                    Theme.FillRound(g, circle, sz / 2, Theme.Panel2, Theme.Border);
                    Ico.Draw(g, Ico.Search, new Rectangle(circle.X + Theme.Px(12), circle.Y + Theme.Px(12), Theme.Px(20), Theme.Px(20)), Theme.Muted);
                    Theme.Draw(g, "Selecione um item", Theme.F(11f, FontStyle.Bold), Theme.Text, new Rectangle(pad, circle.Bottom + Theme.Px(14), (int)w, Theme.Px(24)), StringAlignment.Center, StringAlignment.Center);
                    string hint = "Clique em qualquer linha da lista para ver o que é, se dá para limpar e os detalhes.";
                    using (StringFormat sf = new StringFormat())
                    using (SolidBrush hb = new SolidBrush(Theme.Muted))
                    {
                        sf.Alignment = StringAlignment.Center;
                        g.DrawString(hint, Theme.F(9.2f, FontStyle.Regular), hb, new RectangleF(pad + Theme.Px(8), circle.Bottom + Theme.Px(42), w - Theme.Px(16), Theme.Px(60)), sf);
                    }
                }
                return 0;
            }
            if (draw) g.TranslateTransform(0, -scroll);
            float y = pad;
            if (draw) y = Theme.Wrapped(g, d.Title, Theme.F(12.5f, FontStyle.Bold), Theme.Text, pad, y, w) + Theme.Px(8);
            else y += Theme.Measure(g, d.Title, Theme.F(12.5f, FontStyle.Bold), w) + Theme.Px(8);

            if (d.Pill != "")
            {
                int pw = (int)Math.Min(w, g.MeasureString(d.Pill, Theme.F(8.8f, FontStyle.Bold)).Width + Theme.Px(26));
                if (draw)
                {
                    Rectangle pr = new Rectangle(pad, (int)y, pw, Theme.Px(26));
                    Theme.FillRound(g, pr, Theme.Px(13), Color.FromArgb(32, d.PillColor), null);
                    Theme.Draw(g, d.Pill, Theme.F(8.8f, FontStyle.Bold), d.PillColor, pr, StringAlignment.Center, StringAlignment.Center);
                }
                y += Theme.Px(36);
            }
            Font fh = Theme.F(8.3f, FontStyle.Bold), ft = Theme.F(9.3f, FontStyle.Regular);
            if (d.Advice != "")
            {
                float h = Theme.Measure(g, d.Advice, Theme.F(9.5f, FontStyle.Regular), w - Theme.Px(28));
                int boxH = (int)h + Theme.Px(46);
                if (draw)
                {
                    Rectangle box = new Rectangle(pad, (int)y, (int)w, boxH);
                    Theme.FillRound(g, box, Theme.Px(8), Color.FromArgb(24, d.PillColor), Color.FromArgb(70, d.PillColor));
                    using (SolidBrush ab = new SolidBrush(d.PillColor)) g.FillRectangle(ab, box.X + 1, box.Y + Theme.Px(8), Theme.Px(3), box.Height - Theme.Px(16));
                    Theme.Draw(g, d.AdviceHead, fh, d.PillColor, new Rectangle(box.X + Theme.Px(14), box.Y + Theme.Px(8), box.Width - Theme.Px(26), Theme.Px(16)), StringAlignment.Near, StringAlignment.Center);
                    Theme.Wrapped(g, d.Advice, Theme.F(9.5f, FontStyle.Regular), Theme.Text, box.X + Theme.Px(14), box.Y + Theme.Px(26), w - Theme.Px(28));
                }
                y += boxH + Theme.Px(16);
            }
            foreach (var kv in d.Secs) y = Section(g, kv.Key, kv.Value, pad, y, w, fh, ft, draw);
            if (d.Parts.Count > 0)
            {
                if (draw) Theme.Draw(g, d.PartsHead, fh, Theme.Muted, new Rectangle(pad, (int)y, (int)w, Theme.Px(18)), StringAlignment.Near, StringAlignment.Center);
                y += Theme.Px(22);
                long max = Math.Max(1, d.Parts.Max(p => p.Size));
                foreach (Part p in d.Parts)
                {
                    Color kc = Theme.KindColor(p.Kind);
                    if (draw)
                    {
                        using (SolidBrush b = new SolidBrush(kc)) g.FillEllipse(b, pad, (int)y + Theme.Px(7), Theme.Px(7), Theme.Px(7));
                        Theme.Draw(g, p.Name, Theme.F(9.2f, FontStyle.Bold), Theme.Text, new Rectangle(pad + Theme.Px(14), (int)y, (int)w - Theme.Px(96), Theme.Px(20)), StringAlignment.Near, StringAlignment.Center);
                        Theme.Draw(g, Fmt.Size(p.Size), Theme.F(9.2f, FontStyle.Bold), Theme.Text, new Rectangle(pad + (int)w - Theme.Px(82), (int)y, Theme.Px(82), Theme.Px(20)), StringAlignment.Far, StringAlignment.Center);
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
            if (d.Path != "") y = Section(g, "CAMINHO", d.Path, pad, y, w, fh, Theme.Mono(8.3f), draw);
            if (draw) g.ResetTransform();
            return (int)y + Theme.Px(14);
        }
        float Section(Graphics g, string head, string body, int pad, float y, float w, Font fh, Font fb, bool draw)
        {
            if (draw)
            {
                using (Pen sp = new Pen(Color.FromArgb(35, Theme.Border))) g.DrawLine(sp, pad, (int)y - Theme.Px(5), pad + (int)w, (int)y - Theme.Px(5));
                Theme.Draw(g, head, fh, Theme.Muted, new Rectangle(pad, (int)y, (int)w, Theme.Px(18)), StringAlignment.Near, StringAlignment.Center);
            }
            y += Theme.Px(19);
            if (draw) return Theme.Wrapped(g, body, fb, Theme.Text, pad, y, w) + Theme.Px(14);
            return y + Theme.Measure(g, body, fb, w) + Theme.Px(14);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // v4.0.1: peças da aba Armazenamento, em cartões. Cada controle faz uma coisa só:
    //   DiskCardView - o disco: quanto está livre e se está ficando cheio (troca de unidade por botões)
    //   CrumbBar     - onde estou (trilha clicável)
    //   SummaryView  - a pasta: quanto ocupa, se pesa muito no disco e em quê (barra por pasta ou por tipo)
    //   TabStrip     - como quero ver (pastas e arquivos / maiores arquivos / mapa)
    //   InspectorBar - o que fazer com o item escolhido

    // ------------------------------------------------------------------------------------------------ tabs de texto
    public class TabStrip : Control
    {
        public string[] Items = new string[0];
        public int Active;
        public bool Hairline = true, Small, OnPanel;   // OnPanel: fundo do cartão (Panel) em vez do fundo da página
        public event Action<int> Changed;
        readonly List<Rectangle> rects = new List<Rectangle>();
        int hover = -1;

        public TabStrip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        Font TabFont { get { return Theme.FS(Small ? 9f : 9.8f); } }
        int Gap { get { return Theme.Px(Small ? 16 : 24); } }

        public int PreferredWidth()
        {
            int w = 0;
            try
            {
                using (Graphics g = CreateGraphics())
                    foreach (string s in Items) w += (int)Math.Ceiling(g.MeasureString(s, TabFont).Width) + Theme.Px(4) + Gap;
            }
            catch { w = Items.Length * Theme.Px(110); }
            return Math.Max(0, w - Gap);
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Color bg = OnPanel ? Theme.Panel : (Parent != null ? Parent.BackColor : Theme.Bg);
            g.Clear(bg);
            rects.Clear();
            int x = 0, lineY = Height - Theme.Px(2);
            if (Hairline) using (Pen p = new Pen(Theme.Border)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
            Font f = TabFont;
            for (int i = 0; i < Items.Length; i++)
            {
                int tw = (int)Math.Ceiling(g.MeasureString(Items[i], f).Width) + Theme.Px(6);
                Rectangle r = new Rectangle(x, 0, tw, Height);
                rects.Add(r);
                bool on = i == Active, hov = i == hover && !on;
                if (hov)
                    Theme.FillRound(g, new Rectangle(r.X, Theme.Px(3), r.Width, Height - Theme.Px(8)), Theme.RadiusSmall, Theme.Blend(Theme.Hover, 160, bg), null);
                Theme.Draw(g, Items[i], on ? Theme.FS(Small ? 9f : 9.8f) : f, on ? Theme.Text : (hov ? Theme.Text : Theme.Muted), new Rectangle(r.X + Theme.Px(1), 0, r.Width + Theme.Px(4), Height - Theme.Px(2)), StringAlignment.Near, StringAlignment.Center);
                if (on) Theme.FillRound(g, new Rectangle(r.X + Theme.Px(1), lineY, Math.Max(Theme.Px(12), tw - Theme.Px(4)), Theme.Px(2)), 1, Theme.Accent, null);
                x += tw + Gap;
            }
        }

        int Hit(Point p)
        {
            for (int i = 0; i < rects.Count; i++)
            {
                Rectangle r = rects[i]; r.Inflate(Gap / 2, 0);
                if (r.Contains(p)) return i;
            }
            return -1;
        }
        protected override void OnMouseMove(MouseEventArgs e) { int h = Hit(e.Location); if (h != hover) { hover = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h >= 0 && h != Active) { Active = h; Invalidate(); if (Changed != null) Changed(h); }
            base.OnMouseDown(e);
        }
    }

    // ------------------------------------------------------------------------------------------------ trilha
    public class CrumbBar : Control
    {
        public event Action<string> PathClicked;
        string path = "";
        readonly List<KeyValuePair<Rectangle, string>> hits = new List<KeyValuePair<Rectangle, string>>();
        int hover = -1;

        public CrumbBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        public void SetPath(string p) { path = p ?? ""; Invalidate(); }

        // pedaços do caminho com o caminho acumulado de cada um
        public static List<KeyValuePair<string, string>> Crumbs(string p)
        {
            List<KeyValuePair<string, string>> r = new List<KeyValuePair<string, string>>();
            if (string.IsNullOrEmpty(p)) return r;
            string norm = p.Replace('/', '\\').TrimEnd('\\');
            string[] parts = norm.Split(new char[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            string acc = "";
            for (int i = 0; i < parts.Length; i++)
            {
                acc = i == 0 ? parts[0] + "\\" : (acc.EndsWith("\\") ? acc : acc + "\\") + parts[i];
                r.Add(new KeyValuePair<string, string>(i == 0 ? parts[0] : parts[i], acc));
            }
            return r;
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            hits.Clear();
            List<KeyValuePair<string, string>> cr = Crumbs(path);
            if (cr.Count == 0) return;
            Font f = Theme.F(9.4f, FontStyle.Regular), fb = Theme.FS(9.4f);
            int sep = Theme.Px(18);
            int[] w = new int[cr.Count];
            for (int i = 0; i < cr.Count; i++)
                w[i] = (int)Math.Ceiling(g.MeasureString(cr[i].Key, i == cr.Count - 1 ? fb : f).Width) + Theme.Px(4);
            // se não couber, some o começo do caminho (a pasta atual e as de cima dela são o que importa)
            int first = 0, total = 0;
            for (int i = cr.Count - 1; i >= 0; i--)
            {
                int add = w[i] + (i < cr.Count - 1 ? sep : 0);
                if (total + add > Width - Theme.Px(24) && i < cr.Count - 1) { first = i + 1; break; }
                total += add;
            }
            int x = 0;
            if (first > 0) { Theme.Draw(g, "…", f, Theme.Muted, new Rectangle(x, 0, Theme.Px(16), Height), StringAlignment.Near, StringAlignment.Center); x += Theme.Px(20); }
            for (int i = first; i < cr.Count; i++)
            {
                bool last = i == cr.Count - 1;
                Rectangle r = new Rectangle(x, 0, w[i], Height);
                int idx = hits.Count;
                hits.Add(new KeyValuePair<Rectangle, string>(r, cr[i].Value));
                bool hov = idx == hover && !last;
                if (hov) Theme.FillRound(g, new Rectangle(r.X - Theme.Px(4), Theme.Px(1), r.Width + Theme.Px(6), Height - Theme.Px(2)), Theme.RadiusSmall, Theme.Hover, null);
                Color c = last ? Theme.Text : (hov ? Theme.Accent : Theme.Muted);
                Theme.Draw(g, cr[i].Key, last ? fb : f, c, r, StringAlignment.Near, StringAlignment.Center);
                x += w[i];
                if (!last)
                {
                    using (Pen p = new Pen(Theme.Alpha(Theme.Muted, 140), 1.2f)) { int cx = x + sep / 2, cy = Height / 2, d = Theme.Px(3); g.DrawLines(p, new Point[] { new Point(cx - d / 2, cy - d), new Point(cx + d / 2, cy), new Point(cx - d / 2, cy + d) }); }
                    x += sep;
                }
            }
        }

        int Hit(Point p) { for (int i = 0; i < hits.Count; i++) if (hits[i].Key.Contains(p)) return i; return -1; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h != hover) { hover = h; Cursor = h >= 0 && h < hits.Count - 1 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h >= 0 && h < hits.Count - 1 && PathClicked != null) PathClicked(hits[h].Value);
            base.OnMouseDown(e);
        }
    }

    // ------------------------------------------------------------------------------------------------ cartão do disco
    public class DiskCardView : Control
    {
        public event Action<string> DriveClicked;
        List<DriveCard> drives = new List<DriveCard>();
        string current = "";
        readonly List<KeyValuePair<Rectangle, string>> chips = new List<KeyValuePair<Rectangle, string>>();
        int hover = -1;

        public DiskCardView() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }

        public void SetDrives(List<DriveCard> d) { drives = d ?? new List<DriveCard>(); Invalidate(); }
        public void SetCurrent(string p) { current = p ?? ""; Invalidate(); }

        static bool Inside(string root, string p)
        {
            if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(p)) return false;
            string r = root.TrimEnd('\\', '/');
            return p.StartsWith(r, StringComparison.OrdinalIgnoreCase) && (p.Length == r.Length || p[r.Length] == '\\' || p[r.Length] == '/');
        }
        public DriveCard Active()
        {
            return drives.Where(d => Inside(d.Letter, current)).OrderByDescending(d => d.Letter.Length).FirstOrDefault();
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            chips.Clear();
            Theme.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Theme.RadiusCard, Theme.Panel, Theme.Border);
            int pad = Theme.Px(18);
            DriveCard dc = Active();
            if (dc == null && drives.Count > 0) dc = drives[0];

            // botões das unidades (C:, D:...) no topo do cartão
            int x = pad, cy = Theme.Px(12), chh = Theme.Px(26);
            Font cf = Theme.FS(9.2f);
            for (int i = 0; i < drives.Count && i < 6; i++)
            {
                DriveCard d = drives[i];
                string t = d.Letter.TrimEnd('\\');
                int tw = (int)Math.Ceiling(g.MeasureString(t, cf, 10000, StringFormat.GenericTypographic).Width) + Theme.Px(22);
                if (x + tw > Width - pad) break;
                Rectangle r = new Rectangle(x, cy, tw, chh);
                chips.Add(new KeyValuePair<Rectangle, string>(r, d.Letter.EndsWith("\\") || d.Letter == "/" ? d.Letter : d.Letter + "\\"));
                bool on = d == dc, hov = hover == chips.Count - 1;
                Theme.FillRound(g, r, chh / 2, on ? Theme.Blend(Theme.Accent, 40, Theme.Panel) : (hov ? Theme.Hover : Theme.Panel2), on ? (Color?)Theme.Alpha(Theme.Accent, 150) : null);
                Theme.Draw(g, t, cf, on ? Theme.Text : Theme.Muted, r, StringAlignment.Center, StringAlignment.Center);
                x += tw + Theme.Px(6);
            }
            if (dc == null) { Theme.Draw(g, "Nenhuma unidade encontrada.", Theme.F(9.6f, FontStyle.Regular), Theme.Muted, new Rectangle(pad, Theme.Px(46), Width - pad * 2, Theme.Px(30)), StringAlignment.Near, StringAlignment.Center); return; }

            double used = dc.UsedFraction; int lv = UsageMath.DiskLevel(used); Color c = Theme.Level(lv);
            int ny = Theme.Px(44);
            Theme.Draw(g, Fmt.Size(dc.Free), Theme.Display(26f), Theme.Text, new Rectangle(pad, ny, Width / 2, Theme.Px(44)), StringAlignment.Near, StringAlignment.Center);
            Theme.Draw(g, "livres", Theme.F(9.6f, FontStyle.Regular), Theme.Muted, new Rectangle(pad, ny, Width - pad * 2, Theme.Px(44)), StringAlignment.Far, StringAlignment.Center);
            Rectangle tr = new Rectangle(pad, ny + Theme.Px(50), Width - pad * 2, Theme.Px(12));
            Theme.FillRound(g, tr, tr.Height / 2, Theme.Blend(Theme.Text, 16, Theme.Panel), null);
            Theme.FillRound(g, new Rectangle(tr.X, tr.Y, Math.Max(tr.Height, (int)(tr.Width * Math.Max(0.02, used))), tr.Height), tr.Height / 2, c, null);
            string meta = Fmt.Size(dc.Total - dc.Free) + " usados de " + Fmt.Size(dc.Total) + "  ·  " + (used * 100).ToString("0") + "%";
            Theme.DrawTrim(g, meta, Theme.F(9f, FontStyle.Regular), Theme.Muted, new Rectangle(pad, tr.Bottom + Theme.Px(6), Width - pad * 2, Theme.Px(20)), StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisCharacter);
            int dot = Theme.Px(8);
            int vy = tr.Bottom + Theme.Px(28);
            using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, pad, vy + (Theme.Px(20) - dot) / 2, dot, dot);
            Theme.DrawTrim(g, UsageMath.DiskText(used), Theme.FS(9.2f), Theme.Text, new Rectangle(pad + dot + Theme.Px(8), vy, Width - pad * 2 - dot - Theme.Px(8), Theme.Px(20)), StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisCharacter);
        }

        int Hit(Point p) { for (int i = 0; i < chips.Count; i++) if (chips[i].Key.Contains(p)) return i; return -1; }
        protected override void OnMouseMove(MouseEventArgs e) { int h = Hit(e.Location); if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h >= 0 && DriveClicked != null) DriveClicked(chips[h].Value);
            base.OnMouseDown(e);
        }
    }

    // ------------------------------------------------------------------------------------------------ resumo da pasta
    public class Seg { public string Name = ""; public long Size; public Color Color; public string Key = ""; public int Kind = -1; public int Count; }

    public class SummaryView : Control
    {
        public readonly TabStrip Mode = new TabStrip();
        public event Action<Seg> SegClicked;
        long total; string caption = "", empty = "Escolha uma unidade ou pasta.";
        double pctOfDisk = -1; string diskName = "";
        List<Seg> segs = new List<Seg>();
        int hover = -1, dimExcept = -2;
        readonly List<Rectangle> segRects = new List<Rectangle>(), legendRects = new List<Rectangle>();
        readonly List<int> legendIdx = new List<int>();
        static ToolTip ttInst;
        static ToolTip tt { get { if (ttInst == null) ttInst = new ToolTip(); return ttInst; } }
        string lastTip = "";

        public SummaryView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Mode.Hairline = false; Mode.Small = true; Mode.OnPanel = true; Mode.Items = new string[] { "Por pasta", "Por tipo" };
            Controls.Add(Mode);
        }

        public int PreferredHeight { get { return Theme.Sx(160); } }

        // pctOfDriveTotal < 0 quando não se sabe a unidade
        public void SetData(long totalBytes, string cap, List<Seg> list, int dimExceptKind, double pctOfDriveTotal, string drive)
        {
            total = totalBytes; caption = cap ?? ""; segs = list ?? new List<Seg>(); dimExcept = dimExceptKind; hover = -1; pctOfDisk = pctOfDriveTotal; diskName = drive ?? "";
            Invalidate();
        }
        public void Clear() { total = -1; caption = ""; segs = new List<Seg>(); pctOfDisk = -1; Invalidate(); }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int mw = Mode.PreferredWidth() + Theme.Px(2);
            Mode.SetBounds(Width - mw - Theme.Px(18), Theme.Px(12), mw, Theme.Px(26));
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            Theme.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Theme.RadiusCard, Theme.Panel, Theme.Border);
            segRects.Clear(); legendRects.Clear(); legendIdx.Clear();
            int pad = Theme.Px(18);
            Theme.Draw(g, "Esta pasta", Theme.FSU(10.4f), Theme.Text, new Rectangle(pad, Theme.Px(12), Theme.Px(200), Theme.Px(26)), StringAlignment.Near, StringAlignment.Center);
            if (total < 0) { Theme.Draw(g, empty, Theme.F(9.6f, FontStyle.Regular), Theme.Muted, new Rectangle(pad, Theme.Px(44), Width - pad * 2, Theme.Px(40)), StringAlignment.Near, StringAlignment.Center); return; }

            // número grande, legenda e o veredito "pesa muito no disco?"
            Font big = Theme.Display(26f);
            string num = Fmt.Size(total);
            int ny = Theme.Px(40), nh = Theme.Px(44);
            int nw = (int)Math.Ceiling(g.MeasureString(num, big).Width) + Theme.Px(4);
            Theme.Draw(g, num, big, Theme.Text, new Rectangle(pad, ny, nw, nh), StringAlignment.Near, StringAlignment.Center);
            int cx = pad + nw + Theme.Px(14);
            int room = Math.Max(10, Width - cx - pad);
            Theme.DrawTrim(g, caption, Theme.F(9.4f, FontStyle.Regular), Theme.Muted, new Rectangle(cx, ny, room, nh / 2 + Theme.Px(2)), StringAlignment.Near, StringAlignment.Far, StringTrimming.EllipsisCharacter);
            if (pctOfDisk >= 0)
            {
                int lv = UsageMath.FolderOfDiskLevel(pctOfDisk); Color c = Theme.Level(lv);
                string txt = UsageMath.FolderOfDiskText(lv) + "  ·  " + (pctOfDisk < 0.1 ? "menos de 0,1" : (pctOfDisk >= 10 ? pctOfDisk.ToString("0") : pctOfDisk.ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")))) + "% do disco " + diskName;
                int dot = Theme.Px(8), ty = ny + nh / 2 + Theme.Px(4);
                using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, cx, ty + (Theme.Px(20) - dot) / 2, dot, dot);
                Theme.DrawTrim(g, txt, Theme.FS(9.2f), Theme.Text, new Rectangle(cx + dot + Theme.Px(8), ty, Math.Max(10, room - dot - Theme.Px(8)), Theme.Px(20)), StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisCharacter);
            }

            // barra de camadas: cantos arredondados só nas pontas, 2 px de respiro entre os blocos
            int by = ny + nh + Theme.Px(10), bh = Theme.Px(16);
            long sum = 0; foreach (Seg s in segs) sum += s.Size;
            Rectangle bar = new Rectangle(pad, by, Width - pad * 2, bh);
            if (sum <= 0) { Theme.FillRound(g, bar, bh / 2, Theme.Blend(Theme.Text, 16, Theme.Panel), null); return; }
            int x = bar.X, usable = bar.Width;
            using (GraphicsPath clip = Theme.Round(bar, bh / 2))
            {
                GraphicsState st = g.Save();
                g.SetClip(clip, CombineMode.Intersect);
                for (int i = 0; i < segs.Count; i++)
                {
                    Seg s = segs[i];
                    int w = i == segs.Count - 1 ? bar.Right - x : (int)Math.Round((double)usable * s.Size / sum);
                    w = Math.Max(3, Math.Min(w, bar.Right - x));
                    Rectangle r = new Rectangle(x, by, w, bh);
                    segRects.Add(r);
                    bool dim = dimExcept >= 0 && s.Kind != dimExcept;
                    Color c = dim ? Theme.Blend(s.Color, 70, Theme.Panel) : (i == hover ? Theme.Blend(Color.White, 28, s.Color) : s.Color);
                    using (SolidBrush b = new SolidBrush(c)) g.FillRectangle(b, r.X, r.Y, Math.Max(1, r.Width - (i < segs.Count - 1 ? 2 : 0)), r.Height);
                    x += w;
                }
                g.Restore(st);
            }

            // legenda: o que cabe em uma linha; o resto aparece na dica ao passar o mouse na barra
            int ly = by + bh + Theme.Px(10), lh = Theme.Px(22), lx = pad;
            Font fl = Theme.F(9f, FontStyle.Regular), fv = Theme.FS(9f);
            for (int i = 0; i < segs.Count; i++)
            {
                Seg s = segs[i];
                string sz = Fmt.Size(s.Size);
                int nameW = (int)Math.Ceiling(g.MeasureString(s.Name, fl, 10000, StringFormat.GenericTypographic).Width);
                int szW = (int)Math.Ceiling(g.MeasureString(sz, fv, 10000, StringFormat.GenericTypographic).Width);
                int item = Theme.Px(16) + nameW + Theme.Px(6) + szW;
                if (lx + item > Width - pad) break;
                Rectangle r = new Rectangle(lx, ly, item, lh);
                legendRects.Add(r); legendIdx.Add(i);
                bool dim = dimExcept >= 0 && s.Kind != dimExcept;
                using (SolidBrush b = new SolidBrush(dim ? Theme.Blend(s.Color, 90, Theme.Panel) : s.Color)) g.FillEllipse(b, lx, ly + (lh - Theme.Px(9)) / 2, Theme.Px(9), Theme.Px(9));
                Theme.Draw(g, s.Name, fl, i == hover ? Theme.Text : Theme.Muted, new Rectangle(lx + Theme.Px(16), ly, nameW + 6, lh), StringAlignment.Near, StringAlignment.Center);
                Theme.Draw(g, sz, fv, Theme.Text, new Rectangle(lx + Theme.Px(16) + nameW + Theme.Px(6), ly, szW + 6, lh), StringAlignment.Near, StringAlignment.Center);
                lx += item + Theme.Px(22);
            }
        }

        int Hit(Point p)
        {
            for (int i = 0; i < segRects.Count; i++) { Rectangle r = segRects[i]; if (p.X >= r.X && p.X < r.Right && p.Y >= r.Y - 2 && p.Y < r.Bottom + 2) return i; }
            for (int k = 0; k < legendRects.Count; k++) if (legendRects[k].Contains(p)) return legendIdx[k];
            return -1;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h != hover)
            {
                hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
                string tip = "";
                if (h >= 0 && h < segs.Count)
                {
                    Seg s = segs[h];
                    tip = s.Name + "\n" + Fmt.Size(s.Size) + (total > 0 ? "  (" + (100.0 * s.Size / total).ToString("0.0") + "%)" : "") + (s.Count > 1 ? "\n" + s.Count + " itens" : "");
                }
                if (tip != lastTip) { lastTip = tip; try { tt.SetToolTip(this, tip); } catch { } }
                Invalidate();
            }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h >= 0 && h < segs.Count && SegClicked != null) SegClicked(segs[h]);
            base.OnMouseDown(e);
        }
    }

    // ------------------------------------------------------------------------------------------------ inspetor
    public class InspectorBar : Control
    {
        public readonly FlatBtn BtnOpen, BtnExplorer, BtnCopy, BtnTrash;
        string title = "", path = "", meta = "", note = "";
        bool has;

        public InspectorBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
            BtnOpen = new FlatBtn("Abrir pasta", 1, Ico.Enter);
            BtnExplorer = new FlatBtn("No Explorer", 0, Ico.External);
            BtnCopy = new FlatBtn("Copiar caminho", 0, Ico.Export);
            BtnTrash = new FlatBtn("Lixeira", 2, Ico.Trash);
            Controls.Add(BtnOpen); Controls.Add(BtnExplorer); Controls.Add(BtnCopy); Controls.Add(BtnTrash);
            Clear();
        }

        public void Clear()
        {
            has = false; title = path = meta = note = "";
            BtnOpen.Visible = BtnExplorer.Visible = BtnCopy.Visible = BtnTrash.Visible = false;
            Invalidate();
        }

        public void Show(string t, string p, string m, string n, bool isDir, bool canTrash)
        {
            has = true; title = t; path = p; meta = m; note = n;
            BtnOpen.Visible = isDir; BtnExplorer.Visible = true; BtnCopy.Visible = true; BtnTrash.Visible = true; BtnTrash.Enabled = canTrash;
            BtnCopy.Text = "Copiar caminho";
            LayoutButtons();
            Invalidate();
        }

        int ButtonsLeft;
        void LayoutButtons()
        {
            int bh = Theme.Px(34), y = (Height - bh) / 2, x = Width - Theme.Px(16);
            FlatBtn[] order = { BtnTrash, BtnCopy, BtnExplorer, BtnOpen };
            foreach (FlatBtn b in order)
            {
                if (!b.Visible) continue;
                int bw = Math.Max(Theme.Px(84), b.Measure());
                x -= bw; b.SetBounds(x, y, bw, bh); x -= Theme.Px(8);
            }
            ButtonsLeft = x;
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutButtons(); Invalidate(); }

        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            Theme.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Theme.RadiusCard, Theme.Panel, Theme.Border);
            int pad = Theme.Px(18);
            if (!has)
            {
                Theme.Draw(g, "Clique numa pasta ou arquivo da lista para ver os detalhes e as opções.", Theme.F(9.6f, FontStyle.Regular), Theme.Muted, new Rectangle(pad, 0, Width - pad * 2, Height), StringAlignment.Near, StringAlignment.Center);
                return;
            }
            int tw = Math.Max(60, ButtonsLeft - pad - Theme.Px(8));
            int line = (Height - Theme.Px(12)) / 3;
            Theme.DrawTrim(g, title, Theme.FS(10.6f), Theme.Text, new Rectangle(pad, Theme.Px(6), tw, line), StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisCharacter);
            Theme.DrawTrim(g, path, Theme.F(8.8f, FontStyle.Regular), Theme.Muted, new Rectangle(pad, Theme.Px(6) + line, tw, line), StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisPath);
            Theme.DrawTrim(g, meta + (note != "" ? "   " + note : ""), Theme.F(9f, FontStyle.Regular), note != "" ? Theme.Green : Theme.Text, new Rectangle(pad, Theme.Px(6) + line * 2, tw, line), StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisCharacter);
        }
    }
}

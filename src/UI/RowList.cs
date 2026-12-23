using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // ------------------------------------------------------------------ linha da lista (com ícones reais)
    public class Row
    {
        public string Title = "", Sub = "", SizeText = "", M1 = "", M1Sub = "", M2 = "", M2Sub = "", Pill = "", IconPath = "";
        public Color M1Color = Theme.Text, M2Color = Theme.Text, PillColor = Theme.Muted, BarColor = Theme.Accent, StripeColor = Color.Empty;
        public double Bar, Pct = -1; public bool Locked, Shield, Checkable, Checked; public int Icon;  // 0 pasta, 1 arquivo, 2 pasta de cache, 3 exe/letra
        public int VectorIcon;  // se > 0, desenha um ícone vetorial (Ico.*) em destaque
        public int Level = -1;   // nível de consumo (0 leve, 1 médio, 2 pesado) para a coluna de uso
        public object Tag; public Func<Detail> DetailFn;
    }

    // Lista virtualizada com cache LRU de bitmaps por linha:
    //  - Evita ClearCache() completo ao passar de 160 itens (descarta apenas os 40 mais antigos).
    //  - Preserva bitmaps em atualizações periódicas (SetItems com keepScroll=true) quando o conteúdo não mudou.
    //  - Não aloca Graphics nem mede strings durante MouseMove (tooltip pré-calculada ao desenhar a linha).
    //  - Rolagem repinta apenas o miolo (HeadH..Height) sem reconstruir GraphicsPath nem cabeçalho.
    public class RowList : Control
    {
        public List<Row> Items = new List<Row>();
        public Row Selected;
        public event EventHandler CheckedChanged, SelectionChanged, OpenRequested;
        public string EmptyText = "Nada aqui.";
        public bool ToggleOnRowClick;
        public bool DataBars = true;
        public bool ShowUsage;
        public string ColTitle = "ITEM", ColM1 = "", ColM2 = "", ColSize = "TAMANHO", ColPill = "STATUS";
        readonly DarkScrollBar sb = new DarkScrollBar { TrackColor = Theme.Panel, Dock = DockStyle.None };
        readonly SmoothScroller smooth;
        int top, hoverIdx = -1, lastMouseY = -1;
        bool anyChecks, anyIcons;
        string lastTip = "";
        int lastTipIdx = -1;
        bool lastInText;
        static ToolTip tipInst;
        static ToolTip Tip { get { if (tipInst == null) { tipInst = new ToolTip(); tipInst.InitialDelay = 450; tipInst.AutoPopDelay = 14000; tipInst.ReshowDelay = 120; } return tipInst; } }

        class Cached
        {
            public Bitmap[] Bmp = new Bitmap[3];
            public int[] Sig = new int[3];
            public string TipText = "";
            public bool TipMeasured;
            public long Stamp;
        }
        readonly Dictionary<Row, Cached> cache = new Dictionary<Row, Cached>();
        readonly Dictionary<object, Cached> tagCache = new Dictionary<object, Cached>();
        int cacheKey;
        long stampSeq;
        public static int PaintedRows;

        int HeadH { get { return Theme.Sx(34); } }
        int RowH { get { return Theme.Sx(56); } }

        public RowList()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = Theme.Panel;
            smooth = new SmoothScroller(delegate(int v) { top = v; if (sb.Value != v) sb.Value = v; RefreshHover(false); InvalidateBody(); });
            sb.Scroll += delegate { top = sb.Value; smooth.Reset(top, MaxTop()); RefreshHover(false); InvalidateBody(); };
            Controls.Add(sb);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { smooth.Dispose(); ClearCache(); }
            base.Dispose(disposing);
        }

        void ClearCache()
        {
            foreach (Cached c in cache.Values)
                for (int i = 0; i < 3; i++) if (c.Bmp[i] != null) { c.Bmp[i].Dispose(); c.Bmp[i] = null; }
            cache.Clear();
            tagCache.Clear();
        }

        void TrimCache()
        {
            if (cache.Count <= 160) return;
            var oldest = cache.OrderBy(kv => kv.Value.Stamp).Take(48).ToList();
            foreach (var kv in oldest)
            {
                for (int i = 0; i < 3; i++) if (kv.Value.Bmp[i] != null) { kv.Value.Bmp[i].Dispose(); kv.Value.Bmp[i] = null; }
                cache.Remove(kv.Key);
                if (kv.Key.Tag != null) tagCache.Remove(kv.Key.Tag);
            }
        }

        void InvalidateBody()
        {
            if (!IsHandleCreated) return;
            int w = Width - (sb.Visible ? Theme.Px(20) : 2);
            if (w > 0 && Height > HeadH) Invalidate(new Rectangle(1, HeadH, w, Height - HeadH - 1));
        }

        void InvalidateRow(int i)
        {
            if (i < 0 || i >= Items.Count || !IsHandleCreated) return;
            Rectangle rr = RowRect(i);
            if (rr.Bottom <= HeadH || rr.Top >= Height) return;
            int y0 = Math.Max(HeadH, rr.Top), y1 = Math.Min(Height - 1, rr.Bottom);
            if (y1 > y0) Invalidate(new Rectangle(1, y0, Math.Max(1, Width - (sb.Visible ? Theme.Px(20) : 2)), y1 - y0));
        }

        int PageH() { return Math.Max(1, Height - HeadH - Theme.Px(2)); }
        int MaxTop() { return Math.Max(0, Items.Count * RowH - PageH()); }

        public void SetItems(List<Row> rows, bool keepScroll)
        {
            if (rows == null) rows = new List<Row>();
            object selTag = Selected != null ? Selected.Tag : null;
            Row oldSel = Selected;
            Items = rows;
            Row ns = null;
            if (selTag != null) ns = rows.FirstOrDefault(r => object.Equals(r.Tag, selTag));
            else if (oldSel != null && rows.Contains(oldSel)) ns = oldSel;
            Selected = ns;

            bool newChecks = rows.Any(r => r.Checkable || r.Locked || r.Shield);
            bool newIcons = rows.Any(r => r.VectorIcon > 0 || r.Icon != 3 || !string.IsNullOrEmpty(r.IconPath));

            if (keepScroll && newChecks == anyChecks && newIcons == anyIcons && cache.Count > 0)
            {
                // Preserva bitmaps compatíveis pela Tag (evita repintar 300 linhas em atualizações ao vivo)
                Dictionary<Row, Cached> next = new Dictionary<Row, Cached>();
                Dictionary<object, Cached> nextTag = new Dictionary<object, Cached>();
                HashSet<Cached> kept = new HashSet<Cached>();
                foreach (Row r in rows)
                {
                    Cached ch = null;
                    if (cache.TryGetValue(r, out ch) || (r.Tag != null && tagCache.TryGetValue(r.Tag, out ch)))
                    {
                        next[r] = ch;
                        if (r.Tag != null) nextTag[r.Tag] = ch;
                        kept.Add(ch);
                    }
                }
                foreach (Cached oldCh in cache.Values)
                {
                    if (!kept.Contains(oldCh))
                        for (int i = 0; i < 3; i++) if (oldCh.Bmp[i] != null) { oldCh.Bmp[i].Dispose(); oldCh.Bmp[i] = null; }
                }
                cache.Clear(); tagCache.Clear();
                foreach (var kv in next) cache[kv.Key] = kv.Value;
                foreach (var kv in nextTag) tagCache[kv.Key] = kv.Value;
            }
            else
            {
                ClearCache();
            }

            anyChecks = newChecks;
            anyIcons = newIcons;
            Relayout(keepScroll);
        }

        void Relayout(bool keepScroll)
        {
            sb.TrackColor = Theme.Panel;
            sb.SetBounds(Width - Theme.Px(16), HeadH + Theme.Px(6), Theme.Px(12), Math.Max(10, Height - HeadH - Theme.Px(12)));
            int total = Items.Count * RowH, page = PageH();
            sb.Minimum = 0; sb.Maximum = Math.Max(0, total - 1); sb.LargeChange = page; sb.SmallChange = RowH;
            int maxTop = Math.Max(0, total - page);
            if (!keepScroll) top = 0;
            if (top > maxTop) top = maxTop;
            smooth.Reset(top, maxTop);
            sb.Value = top;
            sb.Visible = total > page;
            Invalidate();
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(true); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            smooth.SetMax(MaxTop());
            smooth.Wheel(e.Delta, SmoothScroller.NotchPixels(RowH / 2));
        }
        int IndexAt(int y) { if (y < HeadH) return -1; int i = (y - HeadH + top) / RowH; return (i >= 0 && i < Items.Count) ? i : -1; }
        Rectangle RowRect(int i) { return new Rectangle(0, HeadH + i * RowH - top, Width, RowH); }
        int CheckSize { get { return Theme.Sx(16); } }
        Rectangle CheckRectAt(int y) { int s = CheckSize; return new Rectangle(Theme.Px(18), y + (RowH - s) / 2, s, s); }

        void RefreshHover(bool invalidate = true)
        {
            if (lastMouseY >= 0)
            {
                int nh = IndexAt(lastMouseY);
                if (nh != hoverIdx)
                {
                    int old = hoverIdx;
                    hoverIdx = nh;
                    if (invalidate) { InvalidateRow(old); InvalidateRow(hoverIdx); }
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            lastMouseY = e.Y;
            int i = IndexAt(e.Y);
            if (i != hoverIdx)
            {
                int old = hoverIdx;
                hoverIdx = i;
                InvalidateRow(old);
                InvalidateRow(hoverIdx);
            }
            UpdateTip(i, e.Location);
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            int old = hoverIdx;
            hoverIdx = -1; lastMouseY = -1;
            InvalidateRow(old);
            UpdateTip(-1, Point.Empty);
            base.OnMouseLeave(e);
        }

        struct Cols { public int W, WPill, WSize, WM2, WM1, XPill, XSize, XM2, XM1, TextX; public bool ShowM2, ShowM1; }
        Cols GetCols()
        {
            Cols c = new Cols();
            c.W = Width - (sb.Visible ? Theme.Px(20) : Theme.Px(2));
            c.WPill = ShowUsage ? Theme.Sx(150) : Theme.Sx(124); c.WSize = Theme.Sx(116); c.WM2 = Theme.Sx(96); c.WM1 = Theme.Sx(108);
            c.ShowM2 = c.W > Theme.Sx(590) && ColM2 != ""; c.ShowM1 = c.W > Theme.Sx(760) && ColM1 != "";
            int right = c.W - Theme.Px(16);
            c.XPill = right - c.WPill; c.XSize = c.XPill - c.WSize - Theme.Px(8);
            c.XM2 = c.ShowM2 ? c.XSize - c.WM2 - Theme.Px(8) : c.XSize;
            c.XM1 = c.ShowM1 ? c.XM2 - c.WM1 - Theme.Px(8) : c.XM2;
            int x = Theme.Px(18);
            if (anyChecks) x += CheckSize + Theme.Px(12);
            if (anyIcons) x += Theme.Sx(26) + Theme.Px(10);
            c.TextX = x;
            return c;
        }
        int TextWidth(Row r, Cols c)
        {
            int leftLimit = (c.ShowM1 && r.M1 != "" ? c.XM1 : (c.ShowM2 ? c.XM2 : c.XSize)) - Theme.Px(12);
            return Math.Max(40, leftLimit - c.TextX);
        }

        // Zero alocação GDI no MouseMove: usa o texto pré-calculado ao desenhar a linha.
        void UpdateTip(int i, Point p)
        {
            Cols c = GetCols();
            bool inText = i >= 0 && i < Items.Count && p.X >= c.TextX && p.X <= c.TextX + TextWidth(Items[i], c);
            if (i == lastTipIdx && inText == lastInText) return;
            lastTipIdx = i; lastInText = inText;
            string tip = "";
            if (inText)
            {
                Cached ch;
                if (cache.TryGetValue(Items[i], out ch) && ch.TipMeasured) tip = ch.TipText;
            }
            if (tip != lastTip) { lastTip = tip; try { Tip.SetToolTip(this, tip); } catch { } }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            int i = IndexAt(e.Y); if (i < 0) return;
            Row r = Items[i];
            Rectangle cr = CheckRectAt(RowRect(i).Y); cr.Inflate(Theme.Px(8), Theme.Px(8));
            if (r.Checkable && (ToggleOnRowClick || cr.Contains(e.Location))) Toggle(r);
            Select(r);
            base.OnMouseDown(e);
        }
        protected override void OnDoubleClick(EventArgs e)
        {
            Point p = PointToClient(Cursor.Position); int i = IndexAt(p.Y);
            if (i >= 0 && !CheckRectAt(RowRect(i).Y).Contains(p) && OpenRequested != null) OpenRequested(this, EventArgs.Empty);
            base.OnDoubleClick(e);
        }
        public void Toggle(Row r)
        {
            if (!r.Checkable) return;
            r.Checked = !r.Checked;
            if (CheckedChanged != null) CheckedChanged(r, EventArgs.Empty);
            int idx = Items.IndexOf(r);
            if (idx >= 0) InvalidateRow(idx);
        }
        public void Select(Row r)
        {
            if (Selected == r) return;
            int oldIdx = Selected != null ? Items.IndexOf(Selected) : -1;
            Selected = r;
            int i = Items.IndexOf(r);
            if (oldIdx >= 0) InvalidateRow(oldIdx);
            if (i >= 0)
            {
                InvalidateRow(i);
                int y = i * RowH, page = PageH();
                smooth.SetMax(MaxTop());
                if (y < top) smooth.To(y, true); else if (y + RowH > top + page) smooth.To(y + RowH - page, true);
            }
            if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || k == Keys.PageUp || k == Keys.PageDown || k == Keys.Home || k == Keys.End || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int i = Selected == null ? -1 : Items.IndexOf(Selected);
            int pg = Math.Max(1, (Height - HeadH) / RowH);
            if (e.KeyCode == Keys.Down) i = Math.Min(Items.Count - 1, i + 1);
            else if (e.KeyCode == Keys.Up) i = Math.Max(0, i - 1);
            else if (e.KeyCode == Keys.PageDown) i = Math.Min(Items.Count - 1, i + pg);
            else if (e.KeyCode == Keys.PageUp) i = Math.Max(0, i - pg);
            else if (e.KeyCode == Keys.Home) i = 0;
            else if (e.KeyCode == Keys.End) i = Items.Count - 1;
            else if (e.KeyCode == Keys.Space && Selected != null) { Toggle(Selected); e.Handled = true; return; }
            else if (e.KeyCode == Keys.Enter && Selected != null && OpenRequested != null) { OpenRequested(this, EventArgs.Empty); return; }
            else { base.OnKeyDown(e); return; }
            if (i >= 0 && i < Items.Count) Select(Items[i]);
            e.Handled = true;
        }

        static int H(int h, object o) { return unchecked(h * 31 + (o == null ? 0 : o.GetHashCode())); }
        static int Sig(Row r, int state, int w)
        {
            int h = 17;
            h = H(h, r.Title); h = H(h, r.Sub); h = H(h, r.M1); h = H(h, r.M1Sub); h = H(h, r.M2); h = H(h, r.M2Sub); h = H(h, r.SizeText); h = H(h, r.Pill);
            h = H(h, r.Checked); h = H(h, r.Checkable); h = H(h, r.Locked); h = H(h, r.Shield); h = H(h, r.Icon); h = H(h, r.VectorIcon); h = H(h, r.IconPath);
            h = H(h, (int)(r.Bar * 1000)); h = H(h, (int)(r.Pct * 10)); h = H(h, r.M1Color.ToArgb()); h = H(h, r.M2Color.ToArgb()); h = H(h, r.PillColor.ToArgb()); h = H(h, r.BarColor.ToArgb()); h = H(h, r.StripeColor.ToArgb());
            h = H(h, r.Level); h = H(h, state); h = H(h, w);
            return h;
        }

        Font fName, fSub, fNum, fNumSub, fStat, fHead;
        void PrepareStyle(int w)
        {
            int key = unchecked(Theme.Panel.ToArgb() * 31 + Theme.Accent.ToArgb() * 17 + (int)(Theme.TextScale * 100) * 7 + w * 3 + (DataBars ? 1 : 0) + (ShowUsage ? 8 : 0) + (anyChecks ? 2 : 0) + (anyIcons ? 4 : 0) + Theme.Text.ToArgb() + Theme.Muted.ToArgb() + Theme.Border.ToArgb());
            if (key == cacheKey && fName != null) return;
            cacheKey = key; ClearCache();
            fName = Theme.FS(10.2f); fSub = Theme.FT(9.0f, FontStyle.Regular); fNum = Theme.FT(9.6f, FontStyle.Regular); fNumSub = Theme.FT(8.4f, FontStyle.Regular); fStat = Theme.FS(8.5f); fHead = Theme.FS(8.6f);
        }

        Bitmap RowBitmap(Row r, int state, Cols c)
        {
            Cached ch;
            if (!cache.TryGetValue(r, out ch))
            {
                TrimCache();
                ch = new Cached();
                cache[r] = ch;
                if (r.Tag != null) tagCache[r.Tag] = ch;
            }
            ch.Stamp = ++stampSeq;
            int sig = Sig(r, state, c.W);
            if (ch.Bmp[state] != null && ch.Sig[state] == sig && ch.Bmp[state].Width == c.W && ch.Bmp[state].Height == RowH) return ch.Bmp[state];
            if (ch.Bmp[state] != null) ch.Bmp[state].Dispose();
            Bitmap bmp = new Bitmap(Math.Max(1, c.W), RowH);
            using (Graphics g = Graphics.FromImage(bmp)) DrawRow(g, r, state, c, ch);
            ch.Bmp[state] = bmp; ch.Sig[state] = sig; PaintedRows++;
            return bmp;
        }

        void DrawRow(Graphics g, Row r, int state, Cols c, Cached ch)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            int w = c.W, h = RowH;
            Color bg = state == 2 ? Theme.Blend(Theme.Accent, Theme.IsLight ? 24 : 30, Theme.Panel) : (state == 1 ? Theme.Blend(Theme.Hover, 255, Theme.Panel) : Theme.Panel);
            using (SolidBrush b = new SolidBrush(bg)) g.FillRectangle(b, 0, 0, w, h);

            using (Pen dv = new Pen(Theme.Blend(Theme.Border, 190, Theme.Panel))) g.DrawLine(dv, Theme.Px(12), h - 1, w - Theme.Px(12), h - 1);
            if (state == 2) Theme.FillRound(g, new Rectangle(Theme.Px(2), Theme.Px(10), Theme.Px(3), h - Theme.Px(20)), Theme.Px(2), Theme.Accent, null);

            Rectangle cr = CheckRectAt(0);
            if (r.Shield) { Rectangle sr = cr; sr.Inflate(Theme.Px(2), Theme.Px(2)); Ico.Draw(g, Ico.Shield, sr, Theme.Green); }
            else if (r.Locked) DrawLock(g, cr);
            else if (r.Checkable)
            {
                Theme.FillRound(g, cr, Theme.RadiusSmall, r.Checked ? Theme.Accent : Theme.Blend(Theme.Panel2, 255, bg), r.Checked ? (Color?)null : Theme.Muted);
                if (r.Checked) using (Pen p = new Pen(Theme.OnAccent, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                        g.DrawLines(p, new Point[] { new Point(cr.X + Theme.Px(3), cr.Y + cr.Height / 2), new Point(cr.X + cr.Width / 2 - 1, cr.Bottom - Theme.Px(4)), new Point(cr.Right - Theme.Px(3), cr.Y + Theme.Px(4)) });
            }

            if (anyIcons)
            {
                int isz = Theme.Sx(24), ix = Theme.Px(18) + (anyChecks ? CheckSize + Theme.Px(12) : 0);
                DrawIcon(g, r, new Rectangle(ix, (h - isz) / 2, isz, isz));
            }

            int tw = TextWidth(r, c);
            if (!ch.TipMeasured)
            {
                float wt = g.MeasureString(r.Title ?? "", fName).Width, ws = g.MeasureString(r.Sub ?? "", fSub).Width;
                ch.TipText = (wt > tw || ws > tw) ? (r.Title ?? "") + ((r.Sub ?? "") != "" ? "\n" + r.Sub : "") : "";
                ch.TipMeasured = true;
            }
            int l1 = h * 11 / 100, l2 = h * 51 / 100, lh = h * 38 / 100;
            Theme.Draw(g, r.Title, fName, Theme.Text, new Rectangle(c.TextX, l1, tw, lh), StringAlignment.Near, StringAlignment.Center);
            bool path = (r.Sub ?? "").IndexOf('\\') >= 0 || (r.Sub ?? "").IndexOf('/') >= 0;
            Theme.DrawTrim(g, r.Sub, fSub, Theme.Muted, new Rectangle(c.TextX, l2, tw, lh), StringAlignment.Near, StringAlignment.Center, path ? StringTrimming.EllipsisPath : StringTrimming.EllipsisCharacter);

            if (c.ShowM1 && r.M1 != "")
            {
                bool single = string.IsNullOrEmpty(r.M1Sub);
                Theme.Draw(g, r.M1, fNum, r.M1Color, new Rectangle(c.XM1, single ? 0 : l1, c.WM1, single ? h : lh), StringAlignment.Far, StringAlignment.Center);
                if (!single) Theme.Draw(g, r.M1Sub, fNumSub, Theme.Muted, new Rectangle(c.XM1, l2, c.WM1, lh), StringAlignment.Far, StringAlignment.Center);
            }
            if (c.ShowM2 && r.M2 != "")
            {
                bool single = string.IsNullOrEmpty(r.M2Sub);
                Theme.Draw(g, r.M2, fNum, r.M2Color, new Rectangle(c.XM2, single ? 0 : l1, c.WM2, single ? h : lh), StringAlignment.Far, StringAlignment.Center);
                if (!single) Theme.Draw(g, r.M2Sub, fNumSub, Theme.Muted, new Rectangle(c.XM2, l2, c.WM2, lh), StringAlignment.Far, StringAlignment.Center);
            }
            if (DataBars && !ShowUsage && (r.Bar > 0 || r.Pct >= 0) && r.SizeText != "" && r.SizeText != "…" && r.SizeText != "—")
            {
                Theme.Draw(g, r.SizeText, fName, Theme.Text, new Rectangle(c.XSize, l1, c.WSize, lh), StringAlignment.Far, StringAlignment.Center);
                double pct = r.Pct >= 0 ? Math.Min(100.0, Math.Max(0.0, r.Pct)) : Math.Min(100.0, Math.Max(0.0, r.Bar * 100.0));
                string pctStr = pct >= 99.5 ? "100%" : (pct >= 10 ? pct.ToString("0") + "%" : (pct >= 0.5 ? pct.ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) + "%" : "<1%"));
                int pctW = Theme.Sx(38);
                Theme.Draw(g, pctStr, fNumSub, Theme.Muted, new Rectangle(c.XSize + c.WSize - pctW, l2, pctW, lh), StringAlignment.Far, StringAlignment.Center);
                int barW = Math.Max(Theme.Px(24), c.WSize - pctW - Theme.Px(6));
                int barH = Theme.Px(5), barY = l2 + (lh - barH) / 2;
                Rectangle tr = new Rectangle(c.XSize, barY, barW, barH);
                Theme.FillRound(g, tr, barH / 2, Theme.Blend(Theme.Text, state == 2 ? 28 : 20, bg), null);
                double fillFrac = r.Bar > 0 ? Math.Min(1.0, r.Bar) : Math.Min(1.0, pct / 100.0);
                int fw = (int)Math.Round(barW * fillFrac);
                if (fillFrac > 0) Theme.FillRound(g, new Rectangle(tr.X, tr.Y, Math.Max(barH, fw), barH), barH / 2, r.BarColor, null);
            }
            else
            {
                Theme.Draw(g, r.SizeText, fName, Theme.Text, new Rectangle(c.XSize, 0, c.WSize, h), StringAlignment.Far, StringAlignment.Center);
            }
            if (ShowUsage && r.Level >= 0)
            {
                Color lc = Theme.Level(r.Level);
                int ux = c.XPill + Theme.Px(8), uw = c.WPill - Theme.Px(12);
                Theme.Draw(g, r.Pill, fNum, Theme.Text, new Rectangle(ux, l1, uw / 2, lh), StringAlignment.Near, StringAlignment.Center);
                Theme.Draw(g, UsageMath.ShareText(r.Level), fNumSub, lc, new Rectangle(ux + uw / 2, l1, uw - uw / 2, lh), StringAlignment.Far, StringAlignment.Center);
                int bh2 = Theme.Px(8), by2 = l2 + (lh - bh2) / 2;
                Theme.FillRound(g, new Rectangle(ux, by2, uw, bh2), bh2 / 2, Theme.Blend(Theme.Text, state == 2 ? 24 : 16, bg), null);
                int fw = (int)Math.Round(uw * Math.Max(0.0, Math.Min(1.0, r.Bar)));
                if (r.Bar > 0) Theme.FillRound(g, new Rectangle(ux, by2, Math.Max(bh2, fw), bh2), bh2 / 2, lc, null);
            }
            else if (r.Pill != "")
            {
                int pH = Theme.Sx(22);
                Rectangle pr = new Rectangle(c.XPill + Theme.Px(4), (h - pH) / 2, Math.Max(Theme.Px(40), c.WPill - Theme.Px(8)), pH);
                bool neutral = r.Pill == "Padrão" || r.Pill == "Fechado" || r.Pill == "Desativado" || r.Pill == "Desconectado" || r.Pill == "Revisar" || r.Pill == "Inativo" || r.Pill == "Essencial" || r.Pill == "Com janela" || r.Pill == "OK";
                Color pillBg = neutral ? Theme.Blend(Theme.Text, Theme.IsLight ? 10 : 12, bg) : Theme.Blend(r.PillColor, Theme.IsLight ? 20 : 22, bg);
                Color pillBorder = neutral ? Theme.Blend(Theme.Border, 160, bg) : Theme.Blend(r.PillColor, Theme.IsLight ? 52 : 48, bg);
                Theme.FillRound(g, pr, pH / 2, pillBg, pillBorder);
                Color pillTxt = neutral ? (r.Pill == "OK" ? Theme.Green : Theme.Muted) : (Theme.IsLight ? r.PillColor : Theme.Blend(Color.White, 80, r.PillColor));
                Theme.Draw(g, r.Pill, fStat, pillTxt, pr, StringAlignment.Center, StringAlignment.Center);
            }
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics;
            Cols c = GetCols();
            PrepareStyle(c.W);

            bool bodyOnly = pe.ClipRectangle.Top >= HeadH && Items.Count > 0;
            if (!bodyOnly)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
                Rectangle card = new Rectangle(0, 0, Width - 1, Height - 1);
                Theme.FillRound(g, card, Theme.RadiusCard, Theme.Panel, Theme.Border);

                using (GraphicsPath cardClip = Theme.Round(new Rectangle(1, 1, Math.Max(2, Width - 2), Math.Max(2, Height - 2)), Theme.RadiusCard - 1))
                {
                    GraphicsState hs = g.Save();
                    g.SetClip(cardClip, CombineMode.Intersect);
                    using (SolidBrush hb = new SolidBrush(Theme.SurfaceHeader)) g.FillRectangle(hb, 1, 1, Width - 2, HeadH - 2);
                    g.Restore(hs);
                }

                using (Pen pen = new Pen(Theme.Border)) g.DrawLine(pen, 1, HeadH - 1, Width - 2, HeadH - 1);
                int hx = c.TextX;
                Theme.Draw(g, Theme.Sentence(ColTitle), fHead, Theme.Muted, new Rectangle(hx, 0, Theme.Sx(300), HeadH), StringAlignment.Near, StringAlignment.Center);
                if (c.ShowM1 && ColM1 != "") Theme.Draw(g, Theme.Sentence(ColM1), fHead, Theme.Muted, new Rectangle(c.XM1, 0, c.WM1, HeadH), StringAlignment.Far, StringAlignment.Center);
                if (c.ShowM2 && ColM2 != "") Theme.Draw(g, Theme.Sentence(ColM2), fHead, Theme.Muted, new Rectangle(c.XM2, 0, c.WM2, HeadH), StringAlignment.Far, StringAlignment.Center);
                Theme.Draw(g, Theme.Sentence(ColSize), fHead, Theme.Muted, new Rectangle(c.XSize, 0, c.WSize, HeadH), StringAlignment.Far, StringAlignment.Center);
                Theme.Draw(g, Theme.Sentence(ColPill), fHead, Theme.Muted, new Rectangle(c.XPill + Theme.Px(8), 0, c.WPill, HeadH), StringAlignment.Near, StringAlignment.Center);
            }

            if (Items.Count == 0)
            {
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                int ew = Math.Max(60, Width - Theme.Px(2));
                int midY = HeadH + Math.Max(48, (Height - HeadH) / 2 - Theme.Px(16));
                int bsz = Theme.Px(46), isz = Theme.Px(20);
                Rectangle badge = new Rectangle((ew - bsz) / 2, midY - bsz - Theme.Px(14), bsz, bsz);
                using (SolidBrush sbBg = new SolidBrush(Theme.SurfaceSubtle)) g.FillEllipse(sbBg, badge);
                using (Pen bp = new Pen(Theme.Border)) g.DrawEllipse(bp, badge);
                Ico.Draw(g, Ico.Search, new Rectangle(badge.X + (bsz - isz) / 2, badge.Y + (bsz - isz) / 2, isz, isz), Theme.Alpha(Theme.Muted, 190));
                string[] parts = (EmptyText ?? "Nada aqui.").Split(new[] { '\n' }, 2);
                Theme.Draw(g, parts[0], Theme.FSU(10.6f), Theme.Text, new Rectangle(Theme.Px(24), midY, Math.Max(60, ew - Theme.Px(48)), Theme.Px(24)), StringAlignment.Center, StringAlignment.Center);
                if (parts.Length > 1) Theme.Draw(g, parts[1], Theme.F(9.2f, FontStyle.Regular), Theme.Muted, new Rectangle(Theme.Px(36), midY + Theme.Px(28), Math.Max(60, ew - Theme.Px(72)), Theme.Px(46)), StringAlignment.Center, StringAlignment.Near);
                return;
            }

            Rectangle bodyClip = new Rectangle(1, HeadH, Math.Max(1, c.W - 1), Math.Max(1, Height - HeadH - Theme.Px(6)));
            g.SetClip(bodyClip);
            int first = Math.Max(0, top / RowH);
            int last = Math.Min(Items.Count - 1, (top + Height - HeadH) / RowH);
            int drawnBottom = HeadH;
            for (int i = first; i <= last; i++)
            {
                Row r = Items[i];
                int state = r == Selected ? 2 : (i == hoverIdx ? 1 : 0);
                int ry = HeadH + i * RowH - top;
                g.DrawImageUnscaled(RowBitmap(r, state, c), 1, ry);
                drawnBottom = ry + RowH;
            }
            if (drawnBottom < bodyClip.Bottom)
            {
                using (SolidBrush pb = new SolidBrush(Theme.Panel))
                    g.FillRectangle(pb, 1, Math.Max(HeadH, drawnBottom), Math.Max(1, c.W - 1), bodyClip.Bottom - Math.Max(HeadH, drawnBottom));
            }
            g.ResetClip();
            if (bodyOnly)
            {
                using (Pen borderPen = new Pen(Theme.Border))
                    g.DrawLine(borderPen, 0, Math.Max(HeadH, pe.ClipRectangle.Top), 0, Math.Min(Height - Theme.Px(6), pe.ClipRectangle.Bottom));
            }
        }

        static void DrawIcon(Graphics g, Row r, Rectangle rc)
        {
            if (r.VectorIcon > 0)
            {
                Color ic = r.StripeColor != Color.Empty ? r.StripeColor : (r.PillColor != Theme.Muted ? r.PillColor : Theme.Accent);
                Theme.FillRound(g, rc, Theme.RadiusSmall, Theme.Blend(ic, 32, Theme.Panel), null);
                int pad = Theme.Px(4);
                Ico.Draw(g, r.VectorIcon, new Rectangle(rc.X + pad, rc.Y + pad, rc.Width - pad * 2, rc.Height - pad * 2), ic);
                return;
            }
            Bitmap real = null;
            if (r.Icon == 0) real = IconCache.Get(r.IconPath, true);
            else if (r.Icon == 1 || (r.Icon == 3 && r.IconPath != "")) real = IconCache.Get(r.IconPath, false);
            if (real != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(real, rc);
                return;
            }
            if (r.Icon == 3)
            {
                Color bc = Theme.BadgeColor(r.Title);
                Theme.FillRound(g, rc, Theme.RadiusSmall, Theme.Blend(bc, Theme.IsLight ? 28 : 34, Theme.Panel), Theme.Alpha(bc, 90));
                string letter = "";
                foreach (char ch in (r.Title ?? "").Trim()) if (char.IsLetterOrDigit(ch)) { letter = char.ToUpperInvariant(ch).ToString(); break; }
                if (letter != "") Theme.Draw(g, letter, Theme.FSU(9.4f), Theme.IsLight ? bc : Theme.Blend(Color.White, 90, bc), rc, StringAlignment.Center, StringAlignment.Center);
                else Ico.Draw(g, Ico.Monitor, new Rectangle(rc.X + Theme.Px(4), rc.Y + Theme.Px(4), Math.Max(4, rc.Width - Theme.Px(8)), Math.Max(4, rc.Height - Theme.Px(8))), bc);
                return;
            }
            Rectangle ir = new Rectangle(rc.X, rc.Y + Theme.Px(2), Theme.Px(20), Theme.Px(15));
            if (r.Icon != 1)
            {
                Color c = r.Icon == 2 ? Theme.Green : Theme.Accent;
                using (SolidBrush b = new SolidBrush(c)) g.FillRectangle(b, ir.X, ir.Y, ir.Width * 45 / 100, Math.Max(3, ir.Height / 4));
                Theme.FillRound(g, new Rectangle(ir.X, ir.Y + ir.Height / 5, ir.Width, ir.Height - ir.Height / 5), 2, c, null);
            }
            else
            {
                Rectangle f = new Rectangle(ir.X + ir.Width / 5, ir.Y - 2, ir.Width * 3 / 5, ir.Height + 4);
                Theme.FillRound(g, f, 2, Theme.Muted, null);
            }
        }
        static void DrawLock(Graphics g, Rectangle cr)
        {
            Rectangle body = new Rectangle(cr.X + 2, cr.Y + cr.Height / 2 - 1, cr.Width - 4, cr.Height / 2 + 1);
            using (Pen p = new Pen(Theme.Muted, 1.6f)) g.DrawArc(p, cr.X + cr.Width / 4, cr.Y + 1, cr.Width / 2, cr.Height / 2, 180, 180);
            Theme.FillRound(g, body, 2, Theme.Muted, null);
        }
    }
}

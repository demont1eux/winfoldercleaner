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
    // ------------------------------------------------------------------ linha da lista (com ícones reais)
    public class Row
    {
        public string Title = "", Sub = "", SizeText = "", M1 = "", M1Sub = "", M2 = "", M2Sub = "", Pill = "", IconPath = "";
        public Color M1Color = Theme.Text, M2Color = Theme.Text, PillColor = Theme.Muted, BarColor = Theme.Accent, StripeColor = Color.Empty;
        public double Bar; public bool Locked, Shield, Checkable, Checked; public int Icon;  // 0 pasta, 1 arquivo, 2 pasta de cache, 3 exe/letra
        public int VectorIcon;  // se > 0, desenha um ícone vetorial (Ico.*) em destaque
        public int Level = -1;   // nível de consumo (0 leve, 1 médio, 2 pesado) para a coluna de uso
        public object Tag; public Func<Detail> DetailFn;
    }

    // v4.1: lista refeita.
    //  - Cada linha é desenhada UMA vez num bitmap (normal / passando o mouse / selecionada) e a rolagem só copia bitmaps.
    //    Antes cada quadro refazia ~12 linhas com dezenas de pincéis, formatos e caminhos de recorte, e a rolagem engasgava.
    //  - O texto começa sempre no mesmo ponto (reserva a coluna da caixa de seleção e do ícone para a lista toda).
    //  - Sem pílulas e sem cartões dentro de cartões: divisores finos, seleção por barra lateral, status como marcador + texto
    //    e barra de proporção ATRÁS da linha (como em analisadores de disco), em vez de uma barrinha solta na coluna.
    public class RowList : Control
    {
        public List<Row> Items = new List<Row>();
        public Row Selected;
        public event EventHandler CheckedChanged, SelectionChanged, OpenRequested;
        public string EmptyText = "Nada aqui.";
        public bool ToggleOnRowClick;
        public bool DataBars = true;   // barra de proporção atrás da linha (Row.Bar)
        public bool ShowUsage;         // v4.0.1: coluna final vira medidor visível: % + barra colorida pelo nível (Row.Bar = fração, Row.Level)
        public string ColTitle = "ITEM", ColM1 = "", ColM2 = "", ColSize = "TAMANHO", ColPill = "STATUS";
        readonly DarkScrollBar sb = new DarkScrollBar { TrackColor = Theme.Panel, Dock = DockStyle.None };
        readonly SmoothScroller smooth;
        int top, hoverIdx = -1, lastMouseY = -1;
        bool anyChecks, anyIcons;
        string lastTip = "";
        static ToolTip tipInst;
        static ToolTip Tip { get { if (tipInst == null) { tipInst = new ToolTip(); tipInst.InitialDelay = 450; tipInst.AutoPopDelay = 14000; tipInst.ReshowDelay = 120; } return tipInst; } }   // criado só quando preciso (o construtor falha em ambientes sem tela, como o CI)

        // cache de linhas já desenhadas
        class Cached { public Bitmap[] Bmp = new Bitmap[3]; public int[] Sig = new int[3]; }
        readonly Dictionary<Row, Cached> cache = new Dictionary<Row, Cached>();
        int cacheKey;
        public static int PaintedRows;   // contador (diagnóstico/testes): quantas linhas foram realmente redesenhadas

        int HeadH { get { return Theme.Sx(32); } }
        int RowH { get { return Theme.Sx(56); } }

        public RowList()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            smooth = new SmoothScroller(delegate(int v) { top = v; if (sb.Value != v) sb.Value = v; RefreshHover(); InvalidateBody(); });
            sb.Scroll += delegate { top = sb.Value; smooth.Reset(top, MaxTop()); RefreshHover(); InvalidateBody(); };
            Controls.Add(sb);
        }

        protected override void Dispose(bool disposing) { if (disposing) { smooth.Dispose(); ClearCache(); } base.Dispose(disposing); }

        void ClearCache() { foreach (Cached c in cache.Values) for (int i = 0; i < 3; i++) if (c.Bmp[i] != null) c.Bmp[i].Dispose(); cache.Clear(); }
        void InvalidateBody() { Invalidate(new Rectangle(0, HeadH, Width, Math.Max(1, Height - HeadH))); }

        int PageH() { return Math.Max(1, Height - HeadH - Theme.Px(2)); }
        int MaxTop() { return Math.Max(0, Items.Count * RowH - PageH()); }

        public void SetItems(List<Row> rows, bool keepScroll)
        {
            object selTag = Selected != null ? Selected.Tag : null;
            Items = rows;
            Row ns = null;
            if (selTag != null) ns = rows.FirstOrDefault(r => object.Equals(r.Tag, selTag));
            Selected = ns;
            ClearCache();
            anyChecks = rows.Any(r => r.Checkable || r.Locked || r.Shield);
            anyIcons = rows.Any(r => r.VectorIcon > 0 || r.Icon != 3 || !string.IsNullOrEmpty(r.IconPath));
            Relayout(keepScroll);
        }

        void Relayout(bool keepScroll)
        {
            sb.SetBounds(Width - Theme.Px(18), HeadH + Theme.Px(6), Theme.Px(12), Math.Max(10, Height - HeadH - Theme.Px(12)));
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

        // quando a lista rola com o mouse parado, o item sob o cursor muda
        void RefreshHover() { if (lastMouseY >= 0) hoverIdx = IndexAt(lastMouseY); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            lastMouseY = e.Y;
            int i = IndexAt(e.Y);
            if (i != hoverIdx)
            {
                if (hoverIdx >= 0 && hoverIdx < Items.Count) Invalidate(RowRect(hoverIdx));
                hoverIdx = i;
                if (i >= 0) Invalidate(RowRect(i));
            }
            UpdateTip(i, e.Location);
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            if (hoverIdx >= 0 && hoverIdx < Items.Count) Invalidate(RowRect(hoverIdx));
            hoverIdx = -1; lastMouseY = -1; UpdateTip(-1, Point.Empty); base.OnMouseLeave(e);
        }

        // ---- colunas (as mesmas para desenhar e para saber onde o texto é cortado)
        struct Cols { public int W, WPill, WSize, WM2, WM1, XPill, XSize, XM2, XM1, TextX; public bool ShowM2, ShowM1; }
        Cols GetCols()
        {
            Cols c = new Cols();
            c.W = Width - (sb.Visible ? Theme.Px(22) : Theme.Px(2));
            c.WPill = ShowUsage ? Theme.Sx(150) : Theme.Sx(112); c.WSize = Theme.Sx(92); c.WM2 = Theme.Sx(92); c.WM1 = Theme.Sx(108);
            c.ShowM2 = c.W > Theme.Sx(600); c.ShowM1 = c.W > Theme.Sx(780) && ColM1 != "";
            int right = c.W - Theme.Px(16);
            c.XPill = right - c.WPill; c.XSize = c.XPill - c.WSize - Theme.Px(6);
            c.XM2 = c.ShowM2 ? c.XSize - c.WM2 - Theme.Px(6) : c.XSize;
            c.XM1 = c.ShowM1 ? c.XM2 - c.WM1 - Theme.Px(6) : c.XM2;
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

        // Quando o nome ou o caminho não cabe, mostra tudo numa dica ao parar o mouse em cima.
        void UpdateTip(int i, Point p)
        {
            string tip = "";
            if (i >= 0 && i < Items.Count)
            {
                try
                {
                    Row r = Items[i]; Cols c = GetCols(); int tw = TextWidth(r, c);
                    if (p.X >= c.TextX && p.X <= c.TextX + tw)
                        using (Graphics g = CreateGraphics())
                        {
                            float wt = g.MeasureString(r.Title ?? "", Theme.FS(10.4f)).Width, ws = g.MeasureString(r.Sub ?? "", Theme.FT(9.2f, FontStyle.Regular)).Width;
                            if (wt > tw || ws > tw) tip = (r.Title ?? "") + ((r.Sub ?? "") != "" ? "\n" + r.Sub : "");
                        }
                }
                catch { }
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
            Invalidate();
        }
        public void Select(Row r)
        {
            if (Selected == r) { Invalidate(); return; }
            Selected = r;
            int i = Items.IndexOf(r);
            if (i >= 0)
            {
                int y = i * RowH, page = PageH();
                smooth.SetMax(MaxTop());
                if (y < top) smooth.To(y, true); else if (y + RowH > top + page) smooth.To(y + RowH - page, true);
            }
            if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
            Invalidate();
        }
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

        // ---- assinatura do conteúdo visual de uma linha: se não mudou, o bitmap em cache serve
        static int H(int h, object o) { return unchecked(h * 31 + (o == null ? 0 : o.GetHashCode())); }
        static int Sig(Row r, int state, int w)
        {
            int h = 17;
            h = H(h, r.Title); h = H(h, r.Sub); h = H(h, r.M1); h = H(h, r.M1Sub); h = H(h, r.M2); h = H(h, r.M2Sub); h = H(h, r.SizeText); h = H(h, r.Pill);
            h = H(h, r.Checked); h = H(h, r.Checkable); h = H(h, r.Locked); h = H(h, r.Shield); h = H(h, r.Icon); h = H(h, r.VectorIcon); h = H(h, r.IconPath);
            h = H(h, (int)(r.Bar * 1000)); h = H(h, r.M1Color.ToArgb()); h = H(h, r.M2Color.ToArgb()); h = H(h, r.PillColor.ToArgb()); h = H(h, r.BarColor.ToArgb()); h = H(h, r.StripeColor.ToArgb());
            h = H(h, r.Level); h = H(h, state); h = H(h, w);
            return h;
        }

        // fontes e cores da lista; recalculadas só quando tema, escala ou largura mudam
        Font fName, fSub, fNum, fNumSub, fStat, fHead;
        void PrepareStyle(int w)
        {
            int key = unchecked(Theme.Panel.ToArgb() * 31 + Theme.Accent.ToArgb() * 17 + (int)(Theme.TextScale * 100) * 7 + w * 3 + (DataBars ? 1 : 0) + (ShowUsage ? 8 : 0) + (anyChecks ? 2 : 0) + (anyIcons ? 4 : 0) + Theme.Text.ToArgb());
            if (key == cacheKey && fName != null) return;
            cacheKey = key; ClearCache();
            fName = Theme.FS(10.4f); fSub = Theme.FT(9.2f, FontStyle.Regular); fNum = Theme.FT(9.8f, FontStyle.Regular); fNumSub = Theme.FT(8.6f, FontStyle.Regular); fStat = Theme.FT(9.4f, FontStyle.Regular); fHead = Theme.FS(8.8f);
        }

        Bitmap RowBitmap(Row r, int state, Cols c)
        {
            Cached ch;
            if (!cache.TryGetValue(r, out ch)) { if (cache.Count > 150) ClearCache(); ch = new Cached(); cache[r] = ch; }
            int sig = Sig(r, state, c.W);
            if (ch.Bmp[state] != null && ch.Sig[state] == sig && ch.Bmp[state].Width == c.W && ch.Bmp[state].Height == RowH) return ch.Bmp[state];
            if (ch.Bmp[state] != null) ch.Bmp[state].Dispose();
            Bitmap bmp = new Bitmap(Math.Max(1, c.W), RowH);
            using (Graphics g = Graphics.FromImage(bmp)) DrawRow(g, r, state, c);
            ch.Bmp[state] = bmp; ch.Sig[state] = sig; PaintedRows++;
            return bmp;
        }

        // state: 0 normal, 1 sob o mouse, 2 selecionada
        void DrawRow(Graphics g, Row r, int state, Cols c)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            int w = c.W, h = RowH;
            Color bg = state == 2 ? Theme.Blend(Theme.Accent, 30, Theme.Panel) : (state == 1 ? Theme.Blend(Theme.Hover, 255, Theme.Panel) : Theme.Panel);
            using (SolidBrush b = new SolidBrush(bg)) g.FillRectangle(b, 0, 0, w, h);

            if (DataBars && r.Bar > 0)
            {
                // neutra: a cor fica no marcador de status; a barra só mostra a proporção, a partir do início do texto
                int bx = c.TextX - Theme.Px(10), span = Math.Max(10, w - bx - Theme.Px(2));
                int bw = (int)Math.Max(2, span * Math.Min(1.0, r.Bar));
                using (SolidBrush b = new SolidBrush(Theme.Blend(state == 2 ? Theme.Accent : Theme.Text, state == 2 ? 30 : 11, bg))) g.FillRectangle(b, bx, Theme.Px(1), bw, h - Theme.Px(2));
            }
            using (Pen dv = new Pen(Theme.Blend(Theme.Border, 255, Theme.Panel))) g.DrawLine(dv, 0, h - 1, w, h - 1);
            if (state == 2) using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, 0, Theme.Px(8), Theme.Px(3), h - Theme.Px(16));

            // caixa de seleção / escudo / cadeado
            Rectangle cr = CheckRectAt(0);
            if (r.Shield) { Rectangle sr = cr; sr.Inflate(Theme.Px(2), Theme.Px(2)); Ico.Draw(g, Ico.Shield, sr, Theme.Green); }
            else if (r.Locked) DrawLock(g, cr);
            else if (r.Checkable)
            {
                Theme.FillRound(g, cr, Theme.Px(3), r.Checked ? Theme.Accent : Theme.Blend(Theme.Panel2, 255, bg), r.Checked ? (Color?)null : Theme.Muted);
                if (r.Checked) using (Pen p = new Pen(Theme.OnAccent, 2f))
                        g.DrawLines(p, new Point[] { new Point(cr.X + Theme.Px(3), cr.Y + cr.Height / 2), new Point(cr.X + cr.Width / 2 - 1, cr.Bottom - Theme.Px(4)), new Point(cr.Right - Theme.Px(3), cr.Y + Theme.Px(4)) });
            }
            // ícone
            if (anyIcons)
            {
                int isz = Theme.Sx(24), ix = Theme.Px(18) + (anyChecks ? CheckSize + Theme.Px(12) : 0);
                DrawIcon(g, r, new Rectangle(ix, (h - isz) / 2, isz, isz));
            }

            int tw = TextWidth(r, c);
            int l1 = h * 11 / 100, l2 = h * 51 / 100, lh = h * 38 / 100;
            Theme.Draw(g, r.Title, fName, Theme.Text, new Rectangle(c.TextX, l1, tw, lh), StringAlignment.Near, StringAlignment.Center);
            bool path = (r.Sub ?? "").IndexOf('\\') >= 0 || (r.Sub ?? "").IndexOf('/') >= 0;
            Theme.DrawTrim(g, r.Sub, fSub, Theme.Muted, new Rectangle(c.TextX, l2, tw, lh), StringAlignment.Near, StringAlignment.Center, path ? StringTrimming.EllipsisPath : StringTrimming.EllipsisCharacter);

            if (c.ShowM1 && r.M1 != "")
            {
                Theme.Draw(g, r.M1, fNum, r.M1Color, new Rectangle(c.XM1, l1, c.WM1, lh), StringAlignment.Far, StringAlignment.Center);
                Theme.Draw(g, r.M1Sub, fNumSub, Theme.Muted, new Rectangle(c.XM1, l2, c.WM1, lh), StringAlignment.Far, StringAlignment.Center);
            }
            if (c.ShowM2 && r.M2 != "")
            {
                Theme.Draw(g, r.M2, fNum, r.M2Color, new Rectangle(c.XM2, l1, c.WM2, lh), StringAlignment.Far, StringAlignment.Center);
                Theme.Draw(g, r.M2Sub, fNumSub, Theme.Muted, new Rectangle(c.XM2, l2, c.WM2, lh), StringAlignment.Far, StringAlignment.Center);
            }
            Theme.Draw(g, r.SizeText, fName, Theme.Text, new Rectangle(c.XSize, 0, c.WSize, h), StringAlignment.Far, StringAlignment.Center);
            if (ShowUsage && r.Level >= 0)
            {
                // medidor: porcentagem + nível em cima, barra arredondada embaixo (cor = quanto pesa)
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
                int ms = Theme.Px(7);   // marcador quadrado + texto, no lugar da pílula
                using (SolidBrush b = new SolidBrush(r.PillColor)) g.FillRectangle(b, c.XPill + Theme.Px(8), (h - ms) / 2, ms, ms);
                Theme.Draw(g, r.Pill, fStat, Theme.Text, new Rectangle(c.XPill + Theme.Px(8) + ms + Theme.Px(8), 0, c.WPill - ms - Theme.Px(16), h), StringAlignment.Near, StringAlignment.Center);
            }
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Cols c = GetCols();
            PrepareStyle(c.W);
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            Theme.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Theme.MaxRadius, Theme.Panel, Theme.Border);

            // cabeçalho: sem faixa colorida, só texto discreto e um divisor
            using (Pen pen = new Pen(Theme.Border)) g.DrawLine(pen, 1, HeadH - 1, Width - 2, HeadH - 1);
            int hx = c.TextX;
            Theme.Draw(g, Theme.Sentence(ColTitle), fHead, Theme.Muted, new Rectangle(hx, 0, Theme.Sx(300), HeadH), StringAlignment.Near, StringAlignment.Center);
            if (c.ShowM1 && ColM1 != "") Theme.Draw(g, Theme.Sentence(ColM1), fHead, Theme.Muted, new Rectangle(c.XM1, 0, c.WM1, HeadH), StringAlignment.Far, StringAlignment.Center);
            if (c.ShowM2 && ColM2 != "") Theme.Draw(g, Theme.Sentence(ColM2), fHead, Theme.Muted, new Rectangle(c.XM2, 0, c.WM2, HeadH), StringAlignment.Far, StringAlignment.Center);
            Theme.Draw(g, Theme.Sentence(ColSize), fHead, Theme.Muted, new Rectangle(c.XSize, 0, c.WSize, HeadH), StringAlignment.Far, StringAlignment.Center);
            Theme.Draw(g, Theme.Sentence(ColPill), fHead, Theme.Muted, new Rectangle(c.XPill + Theme.Px(8), 0, c.WPill, HeadH), StringAlignment.Near, StringAlignment.Center);

            if (Items.Count == 0)
            {
                Theme.Draw(g, EmptyText, Theme.FT(10.6f, FontStyle.Regular), Theme.Muted, new Rectangle(0, HeadH, c.W, Math.Max(40, Height - HeadH)), StringAlignment.Center, StringAlignment.Center);
                return;
            }

            g.SetClip(new Rectangle(1, HeadH, Math.Max(1, c.W - 1), Math.Max(1, Height - HeadH - 1)));
            int first = Math.Max(0, top / RowH), last = Math.Min(Items.Count - 1, (top + Height - HeadH) / RowH);
            for (int i = first; i <= last; i++)
            {
                Row r = Items[i];
                int state = r == Selected ? 2 : (i == hoverIdx ? 1 : 0);
                g.DrawImageUnscaled(RowBitmap(r, state, c), 0, HeadH + i * RowH - top);
            }
            g.ResetClip();
        }

        static void DrawIcon(Graphics g, Row r, Rectangle rc)
        {
            if (r.VectorIcon > 0)
            {
                Color ic = r.StripeColor != Color.Empty ? r.StripeColor : (r.PillColor != Theme.Muted ? r.PillColor : Theme.Accent);
                Theme.FillRound(g, rc, Theme.Px(3), Color.FromArgb(34, ic), null);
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
            if (r.Icon == 3) return;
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

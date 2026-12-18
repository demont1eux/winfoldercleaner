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
        public Color M1Color = Theme.Green, M2Color = Theme.Text, PillColor = Theme.Muted, BarColor = Theme.Accent, StripeColor = Color.Empty;
        public double Bar; public bool Locked, Shield, Checkable, Checked; public int Icon;  // 0 pasta, 1 arquivo, 2 pasta de cache, 3 exe/letra
        public int VectorIcon;  // se > 0, desenha um ícone vetorial (Ico.*) em destaque
        public object Tag; public Func<Detail> DetailFn;
    }

    public class RowList : Control
    {
        public List<Row> Items = new List<Row>();
        public Row Selected;
        public event EventHandler CheckedChanged, SelectionChanged, OpenRequested;
        public string EmptyText = "Nada aqui.";
        public bool ToggleOnRowClick;
        public string ColTitle = "ITEM", ColM1 = "", ColM2 = "", ColSize = "TAMANHO", ColPill = "STATUS";
        readonly DarkScrollBar sb = new DarkScrollBar { TrackColor = Theme.Panel, Dock = DockStyle.None };
        int top, hoverIdx = -1;
        int HeadH { get { return Theme.Px(32); } }
        int RowH { get { return Theme.Px(58); } }

        public RowList()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            sb.Scroll += delegate { top = sb.Value; Invalidate(); };
            Controls.Add(sb);
        }

        public void SetItems(List<Row> rows, bool keepScroll)
        {
            object selTag = Selected != null ? Selected.Tag : null;
            Items = rows;
            Row ns = null;
            if (selTag != null) ns = rows.FirstOrDefault(r => object.Equals(r.Tag, selTag));
            Selected = ns;
            Relayout(keepScroll);
        }

        void Relayout(bool keepScroll)
        {
            sb.SetBounds(Width - Theme.Px(12), HeadH + Theme.Px(4), Theme.Px(10), Math.Max(10, Height - HeadH - Theme.Px(8)));
            int total = Items.Count * RowH, page = Math.Max(1, Height - HeadH - Theme.Px(4));
            sb.Minimum = 0; sb.Maximum = Math.Max(0, total - 1); sb.LargeChange = page; sb.SmallChange = RowH;
            int maxTop = Math.Max(0, total - page);
            if (!keepScroll) top = 0;
            if (top > maxTop) top = maxTop;
            sb.Value = top;
            sb.Visible = total > page;
            Invalidate();
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(true); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int page = Math.Max(1, Height - HeadH);
            int total = Items.Count * RowH, maxTop = Math.Max(0, total - page);
            top = Math.Max(0, Math.Min(maxTop, top - Math.Sign(e.Delta) * RowH * 2));
            sb.Value = top;
            Invalidate();
        }
        int IndexAt(int y) { if (y < HeadH) return -1; int i = (y - HeadH + top) / RowH; return (i >= 0 && i < Items.Count) ? i : -1; }
        Rectangle CheckRect(int row) { int s = Theme.Px(17); return new Rectangle(Theme.Px(14), HeadH + row * RowH - top + (RowH - s) / 2, s, s); }
        protected override void OnMouseMove(MouseEventArgs e) { int i = IndexAt(e.Y); if (i != hoverIdx) { hoverIdx = i; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hoverIdx = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            int i = IndexAt(e.Y); if (i < 0) return;
            Row r = Items[i];
            Rectangle cr = CheckRect(i); cr.Inflate(Theme.Px(6), Theme.Px(6));
            if (r.Checkable && (ToggleOnRowClick || cr.Contains(e.Location))) Toggle(r);
            Select(r);
            base.OnMouseDown(e);
        }
        protected override void OnDoubleClick(EventArgs e)
        {
            Point p = PointToClient(Cursor.Position); int i = IndexAt(p.Y);
            if (i >= 0 && !CheckRect(i).Contains(p) && OpenRequested != null) OpenRequested(this, EventArgs.Empty);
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
                int y = i * RowH, page = Math.Max(1, Height - HeadH);
                if (y < top) top = y; else if (y + RowH > top + page) top = y + RowH - page;
                sb.Value = top;
            }
            if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty);
            Invalidate();
        }
        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || k == Keys.PageUp || k == Keys.PageDown || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int i = Selected == null ? -1 : Items.IndexOf(Selected);
            int pg = Math.Max(1, (Height - HeadH) / RowH);
            if (e.KeyCode == Keys.Down) i = Math.Min(Items.Count - 1, i + 1);
            else if (e.KeyCode == Keys.Up) i = Math.Max(0, i - 1);
            else if (e.KeyCode == Keys.PageDown) i = Math.Min(Items.Count - 1, i + pg);
            else if (e.KeyCode == Keys.PageUp) i = Math.Max(0, i - pg);
            else if (e.KeyCode == Keys.Space && Selected != null) { Toggle(Selected); e.Handled = true; return; }
            else if (e.KeyCode == Keys.Enter && Selected != null && OpenRequested != null) { OpenRequested(this, EventArgs.Empty); return; }
            else { base.OnKeyDown(e); return; }
            if (i >= 0 && i < Items.Count) Select(Items[i]);
            e.Handled = true;
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            Theme.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Theme.Px(10), Theme.Panel, Theme.Border);

            int w = Width - (sb.Visible ? Theme.Px(14) : Theme.Px(4));
            int wPill = Theme.Px(106), wSize = Theme.Px(88), wM2 = Theme.Px(98), wM1 = Theme.Px(96);
            bool showM2 = w > Theme.Px(540), showM1 = w > Theme.Px(700) && ColM1 != "";
            int right = w - Theme.Px(14);
            int xPill = right - wPill, xSize = xPill - wSize - Theme.Px(8);
            int xM2 = showM2 ? xSize - wM2 - Theme.Px(8) : xSize;
            int xM1 = showM1 ? xM2 - wM1 - Theme.Px(6) : xM2;

            using (GraphicsPath cardPath = Theme.Round(new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3)), Theme.Px(9)))
            {
                g.SetClip(cardPath);
                using (SolidBrush hb = new SolidBrush(Theme.Panel2)) g.FillRectangle(hb, 0, 0, Width, HeadH);
                using (Pen pen = new Pen(Theme.Border)) g.DrawLine(pen, 0, HeadH - 1, Width, HeadH - 1);

                Font fHead = Theme.F(7.9f, FontStyle.Bold);
                Theme.Draw(g, ColTitle, fHead, Theme.Muted, new Rectangle(Theme.Px(16), 0, Theme.Px(240), HeadH), StringAlignment.Near, StringAlignment.Center);
                if (showM1 && ColM1 != "") Theme.Draw(g, ColM1, fHead, Theme.Muted, new Rectangle(xM1, 0, wM1, HeadH), StringAlignment.Far, StringAlignment.Center);
                if (showM2 && ColM2 != "") Theme.Draw(g, ColM2, fHead, Theme.Muted, new Rectangle(xM2, 0, wM2, HeadH), StringAlignment.Far, StringAlignment.Center);
                Theme.Draw(g, ColSize, fHead, Theme.Muted, new Rectangle(xSize, 0, wSize, HeadH), StringAlignment.Far, StringAlignment.Center);
                Theme.Draw(g, ColPill, fHead, Theme.Muted, new Rectangle(xPill, 0, wPill, HeadH), StringAlignment.Center, StringAlignment.Center);

                if (Items.Count == 0)
                {
                    Theme.Draw(g, EmptyText, Theme.F(10.5f, FontStyle.Regular), Theme.Muted, new Rectangle(0, HeadH, w, Math.Max(40, Height - HeadH)), StringAlignment.Center, StringAlignment.Center);
                    g.ResetClip();
                    return;
                }

                g.SetClip(new Rectangle(Theme.Px(2), HeadH, Math.Max(1, w - Theme.Px(2)), Math.Max(1, Height - HeadH - Theme.Px(3))));
                int first = Math.Max(0, top / RowH), last = Math.Min(Items.Count - 1, (top + Height - HeadH) / RowH);
                Font fName = Theme.F(10f, FontStyle.Bold), fSub = Theme.F(8.8f, FontStyle.Regular), fSm = Theme.F(9.2f, FontStyle.Regular);
                for (int i = first; i <= last; i++)
                {
                    Row r = Items[i];
                    int y = HeadH + i * RowH - top;
                    Rectangle row = new Rectangle(Theme.Px(6), y + Theme.Px(2), w - Theme.Px(10), RowH - Theme.Px(4));
                    bool sel = r == Selected;
                    if (sel) Theme.FillRound(g, row, Theme.Px(7), Color.FromArgb(24, Theme.Accent), Color.FromArgb(50, Theme.Accent));
                    else if (i == hoverIdx) Theme.FillRound(g, row, Theme.Px(7), Theme.Hover, null);
                    if (!sel && i != hoverIdx) using (Pen dv = new Pen(Color.FromArgb(35, Theme.Border))) g.DrawLine(dv, Theme.Px(16), y + RowH - 1, w - Theme.Px(14), y + RowH - 1);
                    if (sel) Theme.FillRound(g, new Rectangle(row.X + Theme.Px(2), row.Y + Theme.Px(10), Theme.Px(3), row.Height - Theme.Px(20)), 2, Theme.Accent, null);

                int x = Theme.Px(14);
                if (r.Checkable || r.Locked || r.Shield)
                {
                    Rectangle cr = CheckRect(i);
                    if (r.Shield) { Rectangle sr = cr; sr.Inflate(Theme.Px(2), Theme.Px(2)); Ico.Draw(g, Ico.Shield, sr, Theme.Green); }
                    else if (r.Locked) DrawLock(g, cr);
                    else
                    {
                        Theme.FillRound(g, cr, Theme.Px(4), r.Checked ? Theme.Accent : Theme.Panel2, r.Checked ? (Color?)null : Theme.Border);
                        if (r.Checked) using (Pen p = new Pen(Color.White, 2f))
                                g.DrawLines(p, new Point[] { new Point(cr.X + Theme.Px(4), cr.Y + cr.Height / 2), new Point(cr.X + cr.Width / 2 - 1, cr.Bottom - Theme.Px(4)), new Point(cr.Right - Theme.Px(4), cr.Y + Theme.Px(5)) });
                    }
                    x = cr.Right + Theme.Px(12);
                }
                int leftLimit = (showM1 && r.M1 != "" ? xM1 : (showM2 ? xM2 : xSize)) - Theme.Px(10);
                bool hasIcon = r.VectorIcon > 0 || r.Icon != 3 || (!string.IsNullOrEmpty(r.IconPath) && IconCache.Get(r.IconPath, false) != null);   // sem ícone real: sem o "selo" de letra colorida
                int tx = x + (hasIcon ? Theme.Px(32) : Theme.Px(2));
                int tw = Math.Max(40, leftLimit - tx);
                DrawIcon(g, r, new Rectangle(x, row.Y + (row.Height - Theme.Px(22)) / 2, Theme.Px(22), Theme.Px(22)));
                Theme.Draw(g, r.Title, fName, Theme.Text, new Rectangle(tx, row.Y + Theme.Px(7), tw, Theme.Px(20)), StringAlignment.Near, StringAlignment.Center);
                Theme.Draw(g, r.Sub, fSub, Theme.Muted, new Rectangle(tx, row.Y + Theme.Px(27), tw, Theme.Px(19)), StringAlignment.Near, StringAlignment.Center);

                if (showM1 && r.M1 != "")
                {
                    Theme.Draw(g, r.M1, Theme.F(9.2f, FontStyle.Bold), r.M1Color, new Rectangle(xM1, row.Y + Theme.Px(8), wM1, Theme.Px(19)), StringAlignment.Far, StringAlignment.Center);
                    Theme.Draw(g, r.M1Sub, Theme.F(7.8f, FontStyle.Regular), Theme.Muted, new Rectangle(xM1, row.Y + Theme.Px(27), wM1, Theme.Px(17)), StringAlignment.Far, StringAlignment.Center);
                }
                if (showM2 && r.M2 != "")
                {
                    Theme.Draw(g, r.M2, fSm, r.M2Color, new Rectangle(xM2, row.Y + Theme.Px(8), wM2, Theme.Px(19)), StringAlignment.Far, StringAlignment.Center);
                    Theme.Draw(g, r.M2Sub, Theme.F(7.8f, FontStyle.Regular), Theme.Muted, new Rectangle(xM2, row.Y + Theme.Px(27), wM2, Theme.Px(17)), StringAlignment.Far, StringAlignment.Center);
                }
                Theme.Draw(g, r.SizeText, Theme.F(9.8f, FontStyle.Bold), Theme.Text, new Rectangle(xSize, row.Y + Theme.Px(7), wSize, Theme.Px(20)), StringAlignment.Far, StringAlignment.Center);
                if (r.Bar > 0)
                {
                    int bw = wSize - Theme.Px(12); int fw = (int)Math.Max(2, bw * Math.Min(1.0, r.Bar));
                    Rectangle br = new Rectangle(xSize + wSize - bw, row.Y + Theme.Px(34), bw, Theme.Px(4));
                    Theme.FillRound(g, br, 2, Theme.Panel2, null);
                    Theme.FillRound(g, new Rectangle(br.Right - fw, br.Y, fw, br.Height), 2, r.BarColor, null);
                }
                Rectangle pr = new Rectangle(xPill, row.Y + (row.Height - Theme.Px(24)) / 2, wPill, Theme.Px(24));
                if (r.Pill != "")
                {
                    Theme.FillRound(g, pr, Theme.Px(12), Color.FromArgb(22, r.PillColor), Color.FromArgb(70, r.PillColor));
                    Theme.Draw(g, r.Pill, Theme.F(8.3f, FontStyle.Bold), r.PillColor, pr, StringAlignment.Center, StringAlignment.Center);
                }
                }
                g.ResetClip();
            }
        }

        static void DrawIcon(Graphics g, Row r, Rectangle rc)
        {
            if (r.VectorIcon > 0)
            {
                Color ic = r.StripeColor != Color.Empty ? r.StripeColor : (r.PillColor != Theme.Muted ? r.PillColor : Theme.Accent);
                Theme.FillRound(g, rc, Theme.Px(6), Color.FromArgb(26, ic), Color.FromArgb(60, ic));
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
                Color c = r.Icon == 2 ? Color.FromArgb(64, 194, 168) : Color.FromArgb(222, 178, 86);
                using (SolidBrush b = new SolidBrush(c)) g.FillRectangle(b, ir.X, ir.Y, ir.Width * 45 / 100, Math.Max(3, ir.Height / 4));
                Theme.FillRound(g, new Rectangle(ir.X, ir.Y + ir.Height / 5, ir.Width, ir.Height - ir.Height / 5), 2, c, null);
            }
            else
            {
                Rectangle f = new Rectangle(ir.X + ir.Width / 5, ir.Y - 2, ir.Width * 3 / 5, ir.Height + 4);
                Theme.FillRound(g, f, 2, Color.FromArgb(120, 132, 156), null);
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

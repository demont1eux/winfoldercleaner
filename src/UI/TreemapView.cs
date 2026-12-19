using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    public class TreemapNode
    {
        public string Name = "", Path = "";
        public long Size;
        public bool IsDir;
        public Color Color = Theme.Accent;
        public RectangleF Rect;
        public double Pct;
        public object Tag;
    }

    // Visualização Treemap interativa (squarified/slice-and-dice) para mapa de armazenamento.
    public class TreemapView : Control
    {
        List<TreemapNode> nodes = new List<TreemapNode>();
        TreemapNode hover, selected;
        static ToolTip ttInst;
        static ToolTip tt { get { if (ttInst == null) ttInst = new ToolTip(); return ttInst; } }   // criado só quando preciso (o construtor falha em ambientes sem tela, como o CI)
        public string EmptyText = "Escolha uma pasta ou disco para mapear o armazenamento.";
        public event Action<TreemapNode> NodeSelected;
        public event Action<TreemapNode> NodeActivated;

        static readonly Color[] Palette = {
            Color.FromArgb(14, 165, 233),
            Color.FromArgb(34, 197, 94),
            Color.FromArgb(245, 158, 11),
            Color.FromArgb(168, 85, 247),
            Color.FromArgb(56, 189, 248),
            Color.FromArgb(236, 72, 153),
            Color.FromArgb(20, 184, 166),
            Color.FromArgb(249, 115, 22)
        };

        public TreemapView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        public void SetNodes(List<TreemapNode> items)
        {
            nodes = items != null ? items.Where(n => n.Size > 0).OrderByDescending(n => n.Size).Take(48).ToList() : new List<TreemapNode>();
            long total = nodes.Sum(n => n.Size);
            for (int i = 0; i < nodes.Count; i++)
            {
                nodes[i].Pct = total > 0 ? (100.0 * nodes[i].Size / total) : 0;
                if (nodes[i].Color == Theme.Accent) nodes[i].Color = Palette[i % Palette.Length];
            }
            hover = null;
            selected = null;
            ComputeLayout();
            Invalidate();
        }

        public static void LayoutSquarified(List<TreemapNode> list, RectangleF bounds)
        {
            if (list == null || list.Count == 0 || bounds.Width <= 2 || bounds.Height <= 2) return;
            long total = 0;
            foreach (TreemapNode n in list) total += Math.Max(0, n.Size);
            if (total <= 0) return;
            SplitSlice(list, 0, list.Count, bounds, total);
        }

        static void SplitSlice(List<TreemapNode> list, int start, int end, RectangleF r, long total)
        {
            if (start >= end || r.Width <= 1 || r.Height <= 1 || total <= 0) return;
            if (end - start == 1) { list[start].Rect = r; return; }

            long halfTarget = total / 2;
            long acc = 0;
            int split = start + 1;
            for (int i = start; i < end - 1; i++)
            {
                acc += list[i].Size;
                split = i + 1;
                if (acc >= halfTarget) break;
            }
            if (acc <= 0) acc = list[start].Size;
            double ratio = Math.Max(0.05, Math.Min(0.95, (double)acc / total));

            RectangleF r1, r2;
            if (r.Width >= r.Height)
            {
                float w1 = (float)(r.Width * ratio);
                r1 = new RectangleF(r.X, r.Y, w1, r.Height);
                r2 = new RectangleF(r.X + w1, r.Y, r.Width - w1, r.Height);
            }
            else
            {
                float h1 = (float)(r.Height * ratio);
                r1 = new RectangleF(r.X, r.Y, r.Width, h1);
                r2 = new RectangleF(r.X, r.Y + h1, r.Width, r.Height - h1);
            }
            SplitSlice(list, start, split, r1, acc);
            SplitSlice(list, split, end, r2, total - acc);
        }

        void ComputeLayout()
        {
            int pad = Theme.Px(8);
            RectangleF bounds = new RectangleF(pad, pad, Math.Max(10, Width - pad * 2), Math.Max(10, Height - pad * 2));
            LayoutSquarified(nodes, bounds);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); ComputeLayout(); }

        TreemapNode Hit(Point p)
        {
            for (int i = 0; i < nodes.Count; i++)
                if (nodes[i].Rect.Contains(p)) return nodes[i];
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            TreemapNode n = Hit(e.Location);
            if (n != hover)
            {
                hover = n;
                try { tt.SetToolTip(this, n != null ? n.Name + "\n" + Fmt.Size(n.Size) + " (" + n.Pct.ToString("0.0") + "%)" + (n.IsDir ? "\nDuplo clique para abrir pasta" : "") : ""); } catch { }
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hover = null; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            TreemapNode n = Hit(e.Location);
            if (n != null)
            {
                selected = n;
                Invalidate();
                if (NodeSelected != null) NodeSelected(n);
            }
            base.OnMouseDown(e);
        }

        protected override void OnDoubleClick(EventArgs e)
        {
            Point p = PointToClient(Cursor.Position);
            TreemapNode n = Hit(p);
            if (n != null && NodeActivated != null) NodeActivated(n);
            base.OnDoubleClick(e);
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            Theme.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Theme.Px(10), Theme.Panel, Theme.Border);

            if (nodes.Count == 0)
            {
                Theme.Draw(g, EmptyText, Theme.F(9.8f, FontStyle.Regular), Theme.Muted, ClientRectangle, StringAlignment.Center, StringAlignment.Center);
                return;
            }

            Font fName = Theme.F(8.6f, FontStyle.Bold);
            Font fSize = Theme.F(7.8f, FontStyle.Regular);
            foreach (TreemapNode n in nodes)
            {
                Rectangle r = new Rectangle((int)Math.Round(n.Rect.X) + 1, (int)Math.Round(n.Rect.Y) + 1, Math.Max(1, (int)Math.Round(n.Rect.Width) - 2), Math.Max(1, (int)Math.Round(n.Rect.Height) - 2));
                if (r.Width < 3 || r.Height < 3) continue;
                bool isSel = n == selected, isHov = n == hover;
                int aTop = isSel ? 125 : (isHov ? 105 : 74);
                int aBot = isSel ? 75 : (isHov ? 60 : 38);
                Color cTop = Color.FromArgb(aTop, n.Color);
                Color cBot = Color.FromArgb(aBot, n.Color);
                Color border = isSel ? n.Color : (isHov ? Color.FromArgb(220, n.Color) : Color.FromArgb(115, n.Color));

                using (GraphicsPath gp = Theme.Round(r, Theme.Px(5)))
                {
                    using (LinearGradientBrush lg = new LinearGradientBrush(r, cTop, cBot, LinearGradientMode.Vertical))
                        g.FillPath(lg, gp);
                    using (Pen pen = new Pen(border, isSel ? 1.8f : 1f))
                        g.DrawPath(pen, gp);
                }

                if (r.Width >= Theme.Px(68) && r.Height >= Theme.Px(36))
                {
                    if (n.IsDir && r.Height >= Theme.Px(46))
                        Theme.FillRound(g, new Rectangle(r.X + Theme.Px(6), r.Y + Theme.Px(6), Theme.Px(3), r.Height - Theme.Px(12)), 2, n.Color, null);
                    int tx = r.X + (n.IsDir && r.Height >= Theme.Px(46) ? Theme.Px(14) : Theme.Px(7));
                    int tw = Math.Max(10, r.Right - tx - Theme.Px(6));
                    Theme.Draw(g, n.Name, fName, Theme.Text, new Rectangle(tx, r.Y + Theme.Px(5), tw, Theme.Px(17)), StringAlignment.Near, StringAlignment.Center);
                    Theme.Draw(g, Fmt.Size(n.Size) + " · " + n.Pct.ToString("0.0") + "%", fSize, Theme.Muted, new Rectangle(tx, r.Y + Theme.Px(22), tw, Theme.Px(14)), StringAlignment.Near, StringAlignment.Center);
                }
                else if (r.Width >= Theme.Px(38) && r.Height >= Theme.Px(20))
                {
                    Theme.Draw(g, n.Name, fSize, Theme.Text, new Rectangle(r.X + Theme.Px(4), r.Y + 1, r.Width - Theme.Px(8), r.Height - 2), StringAlignment.Near, StringAlignment.Center);
                }
            }
        }
    }
}

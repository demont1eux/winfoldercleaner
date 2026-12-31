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
                if (nodes[i].Color == Theme.Accent) nodes[i].Color = FileKinds.Pigment(i);
            }
            hover = null;
            selected = null;
            ComputeLayout();
            Invalidate();
        }

        // v4: treemap "squarified" (Bruls, Huizing e van Wijk): enche o retângulo em fileiras e só coloca mais um item
        // na fileira enquanto o pior retângulo dela fica mais quadrado. Antes era uma divisão binária que gerava
        // faixas finas e compridas, difíceis de ler. A área de cada item é proporcional ao tamanho; nada se sobrepõe.
        public static void LayoutSquarified(List<TreemapNode> list, RectangleF bounds)
        {
            if (list == null || list.Count == 0) return;
            foreach (TreemapNode z in list) z.Rect = RectangleF.Empty;
            if (bounds.Width <= 2 || bounds.Height <= 2) return;
            List<TreemapNode> items = list.Where(n => n.Size > 0).OrderByDescending(n => n.Size).ToList();
            double total = 0;
            foreach (TreemapNode n in items) total += n.Size;
            if (items.Count == 0 || total <= 0) return;
            double scale = (double)bounds.Width * bounds.Height / total;   // área (px²) por byte

            double x = bounds.X, y = bounds.Y, w = bounds.Width, h = bounds.Height;
            int i = 0;
            while (i < items.Count)
            {
                bool column = w >= h;                  // retângulo largo: fileira vira uma coluna na esquerda
                double side = column ? h : w;          // lado curto, onde a fileira é esticada
                int j = i;
                double sum = 0, best = double.MaxValue;
                while (j < items.Count)
                {
                    double a = items[j].Size * scale, max = items[i].Size * scale;
                    double s2 = sum + a;
                    double worst = Math.Max(side * side * max / (s2 * s2), s2 * s2 / (side * side * a));
                    if (j > i && worst > best) break;
                    best = worst; sum = s2; j++;
                }
                if (j == i) j = i + 1;                 // segurança: ao menos um item por fileira
                double thick = side > 0 ? sum / side : 0;
                double pos = 0;
                for (int k = i; k < j; k++)
                {
                    double len = sum > 0 ? items[k].Size * scale / thick : 0;
                    if (k == j - 1) len = Math.Max(0, side - pos);   // o último fecha a fileira sem sobra por arredondamento
                    items[k].Rect = column
                        ? new RectangleF((float)x, (float)(y + pos), (float)thick, (float)len)
                        : new RectangleF((float)(x + pos), (float)y, (float)len, (float)thick);
                    pos += len;
                }
                if (column) { x += thick; w -= thick; } else { y += thick; h -= thick; }
                i = j;
                if (w <= 0.5 || h <= 0.5) break;
            }
        }

        public void SelectTag(object tag)
        {
            selected = tag == null ? null : nodes.FirstOrDefault(n => n.Tag == tag);
            Invalidate();
        }

        void ComputeLayout()
        {
            int pad = 0;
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
                string extra = FileInspect.FindSpecialWindowsItem(n.Path) != null ? "\nItem do Windows (bloqueado — método oficial no painel)" : (n.IsDir ? "\nDuplo clique para abrir pasta" : "");
                try { tt.SetToolTip(this, n != null ? n.Name + "\n" + Fmt.Size(n.Size) + " (" + Fmt.Pct(n.Pct) + ")" + extra : ""); } catch { }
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
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);

            if (nodes.Count == 0)
            {
                Theme.Draw(g, EmptyText, Theme.F(9.8f, FontStyle.Regular), Theme.Muted, ClientRectangle, StringAlignment.Center, StringAlignment.Center);
                return;
            }

            // peças planas, 1 px de respiro entre elas; a cor diz o tipo (arquivos) ou a posição (pastas), o resto é texto
            Font fName = Theme.FS(8.8f);
            Font fSize = Theme.F(8f, FontStyle.Regular);
            foreach (TreemapNode n in nodes)
            {
                Rectangle r = new Rectangle((int)Math.Round(n.Rect.X), (int)Math.Round(n.Rect.Y), Math.Max(1, (int)Math.Round(n.Rect.Width) - 1), Math.Max(1, (int)Math.Round(n.Rect.Height) - 1));
                if (r.Width < 3 || r.Height < 3) continue;
                bool isSel = n == selected, isHov = n == hover;
                Color fill = Theme.Blend(n.Color, isSel ? 255 : (isHov ? 235 : 205), Theme.Bg);
                using (SolidBrush b = new SolidBrush(fill)) g.FillRectangle(b, r);
                if (isSel)
                {
                    using (Pen pen = new Pen(Theme.Text, 2f)) g.DrawRectangle(pen, r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
                }
                Color ink = Theme.OnColor(fill);
                if (r.Width >= Theme.Px(70) && r.Height >= Theme.Px(38))
                {
                    int tx = r.X + Theme.Px(8), tw = Math.Max(10, r.Right - tx - Theme.Px(6));
                    Theme.Draw(g, n.Name, fName, ink, new Rectangle(tx, r.Y + Theme.Px(5), tw, Theme.Px(17)), StringAlignment.Near, StringAlignment.Center);
                    Theme.Draw(g, Fmt.Size(n.Size) + "  " + Fmt.Pct(n.Pct), fSize, Theme.Alpha(ink, 200), new Rectangle(tx, r.Y + Theme.Px(22), tw, Theme.Px(14)), StringAlignment.Near, StringAlignment.Center);
                }
                else if (r.Width >= Theme.Px(40) && r.Height >= Theme.Px(20))
                {
                    Theme.Draw(g, n.Name, fSize, ink, new Rectangle(r.X + Theme.Px(4), r.Y + 1, r.Width - Theme.Px(8), r.Height - 2), StringAlignment.Near, StringAlignment.Center);
                }
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Base de todas as abas: cabeçalho estruturado, filtros, busca, lista, painel de detalhes e botões de ação
    public class ListPage : Control
    {
        readonly Panel header = new Panel();
        public Label Title = new Label(), Sub = new Label();
        public FlowLayoutPanel Chips = new FlowLayoutPanel();
        public SearchBox Search = new SearchBox("Buscar...");
        public RowList List = new RowList();
        public DetailView Detail = new DetailView();
        public List<FlatBtn> Btns = new List<FlatBtn>(), Head = new List<FlatBtn>();
        public Control Extra, BottomCtl; public int ExtraH, BottomH;
        public readonly BusyBar Busy = new BusyBar();

        public ListPage(string title, string sub)
        {
            BackColor = Theme.Bg; DoubleBuffered = true;
            header.BackColor = Theme.Panel; header.Tag = "panel";
            header.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (Pen p = new Pen(Theme.Border)) pe.Graphics.DrawLine(p, 0, header.Height - 1, header.Width, header.Height - 1);
            };
            Title.Text = title; Title.Font = Theme.F(15.5f, FontStyle.Bold); Title.ForeColor = Theme.Text; Title.BackColor = Theme.Panel; Title.AutoSize = false;
            Sub.Text = sub; Sub.Font = Theme.F(9.2f, FontStyle.Regular); Sub.ForeColor = Theme.Muted; Sub.BackColor = Theme.Panel; Sub.AutoSize = false; Sub.Tag = "muted";
            header.Controls.Add(Title); header.Controls.Add(Sub); header.Controls.Add(Busy);

            Chips.BackColor = Theme.Bg; Chips.WrapContents = true; Chips.AutoScroll = false; Chips.Padding = new Padding(0); Chips.Margin = new Padding(0);
            Controls.Add(header); Controls.Add(Chips); Controls.Add(Search); Controls.Add(List); Controls.Add(Detail);
            List.SelectionChanged += delegate { OnSelected(); };
            Search.Changed += delegate { OnSearch(); };
        }
        protected virtual void OnSelected() { ShowDetail(); }
        protected virtual void OnSearch() { }
        // Mostra uma faixa animada bem visível enquanto a página trabalha em segundo plano (texto == null desliga).
        public void SetBusy(string text)
        {
            if (text == null) { Busy.Running = false; Sub.ForeColor = Theme.Muted; Sub.Font = Theme.F(9.2f, FontStyle.Regular); return; }
            Busy.Running = true; Sub.Text = text; Sub.ForeColor = Theme.Accent; Sub.Font = Theme.F(9.6f, FontStyle.Bold);
        }
        public void ShowDetail() { Row r = List.Selected; Detail.Show(r != null && r.DetailFn != null ? r.DetailFn() : null); }

        public void AddBtn(FlatBtn b, bool wide) { b.Tag = wide ? "wide" : null; Btns.Add(b); Controls.Add(b); }
        public void AddHead(FlatBtn b) { Head.Add(b); header.Controls.Add(b); }
        public void ClearChips() { foreach (Control c in Chips.Controls.Cast<Control>().ToList()) { Chips.Controls.Remove(c); c.Dispose(); } }
        public FlatBtn Chip(string text, bool active, EventHandler click)
        {
            FlatBtn c = new FlatBtn(text, 3); c.Font = Theme.F(8.8f, FontStyle.Regular); c.Height = Theme.Px(30); c.Width = c.Measure();
            c.Margin = new Padding(0, 0, Theme.Px(6), Theme.Px(6)); c.Active = active; c.Click += click; Chips.Controls.Add(c); return c;
        }
        public void ChipLabel(string text)
        {
            Label l = new Label(); l.Text = text; l.ForeColor = Theme.Muted; l.BackColor = Theme.Bg; l.Font = Theme.F(8.8f, FontStyle.Regular);
            int lw = Theme.Px(68);
            try { using (Graphics g = CreateGraphics()) lw = (int)Math.Ceiling(g.MeasureString(text, l.Font).Width) + Theme.Px(10); } catch { }
            l.AutoSize = false; l.Width = lw; l.Height = Theme.Px(30); l.TextAlign = ContentAlignment.MiddleLeft; l.Margin = new Padding(Theme.Px(2), 0, Theme.Px(6), Theme.Px(6)); Chips.Controls.Add(l);
        }

        public void DoLayout()
        {
            int pad = Theme.Px(22), w = Width, h = Height;
            if (w < 100 || h < 100) return;
            if (Extra != null && Extra.Parent != this) Controls.Add(Extra);
            if (BottomCtl != null && BottomCtl.Parent != this) Controls.Add(BottomCtl);

            int headH = Theme.Px(68);
            header.SetBounds(0, 0, w, headH);
            int x = w - pad;
            for (int i = Head.Count - 1; i >= 0; i--)
            {
                FlatBtn b = Head[i];
                if (!b.Visible) continue;
                int bw = Math.Max(b.Text == "" ? Theme.Px(38) : Theme.Px(90), b.Measure());
                x -= bw; b.SetBounds(x, (headH - Theme.Px(34)) / 2, bw, Theme.Px(34)); x -= Theme.Px(8);
            }
            Title.SetBounds(pad, Theme.Px(10), Math.Max(100, x - pad), Theme.Px(28));
            Sub.SetBounds(pad, Theme.Px(39), Math.Max(100, x - pad), Theme.Px(19));
            Busy.SetBounds(0, headH - Theme.Px(3), w, Theme.Px(3));

            int cy = headH + Theme.Px(14), sw = Theme.Px(240);
            int chipsW = Math.Max(120, w - pad * 2 - sw - Theme.Px(14));
            Search.SetBounds(w - pad - sw, cy, sw, Theme.Px(34));
            // calcula quebra de linha exata dos chips
            int cx = 0, cyRow = 0, rowH = Theme.Px(36);
            foreach (Control c in Chips.Controls)
            {
                int cw = c.Width + c.Margin.Left + c.Margin.Right;
                if (cx > 0 && cx + cw > chipsW) { cx = 0; cyRow += rowH; }
                cx += cw;
            }
            int chipsH = Chips.Controls.Count > 0 ? cyRow + rowH : Theme.Px(34);
            Chips.SetBounds(pad, cy, chipsW, chipsH);
            Chips.PerformLayout();

            int top = cy + chipsH + Theme.Px(8);
            if (Extra != null) { Extra.SetBounds(pad, top, w - pad * 2, ExtraH); top += ExtraH + Theme.Px(10); }
            int bottomH = 0;
            if (BottomCtl != null) { bottomH = BottomH + Theme.Px(10); BottomCtl.SetBounds(pad, h - Theme.Px(14) - BottomH, w - pad * 2, BottomH); }
            int bodyH = Math.Max(100, h - top - Theme.Px(14) - bottomH);
            int dw = w > Theme.Px(1040) ? Theme.Px(380) : Theme.Px(330);
            int rx = w - pad - dw;

            List<Rectangle> pos = new List<Rectangle>(); List<FlatBtn> vis = Btns.Where(b => b.Visible).ToList();
            int bh = Theme.Px(35), gap = Theme.Px(6), half = (dw - gap) / 2, rowN = 0, col = 0;
            foreach (FlatBtn b in vis)
            {
                bool wide = (b.Tag as string) == "wide";
                if (wide) { if (col != 0) { rowN++; col = 0; } pos.Add(new Rectangle(0, rowN, dw, 0)); rowN++; }
                else { pos.Add(new Rectangle(col * (half + gap), rowN, half, 0)); col++; if (col == 2) { col = 0; rowN++; } }
            }
            if (col != 0) rowN++;
            int total = rowN * (bh + gap);
            int by = top + bodyH - total + gap;
            for (int i = 0; i < vis.Count; i++) vis[i].SetBounds(rx + pos[i].X, by + pos[i].Y * (bh + gap), pos[i].Width, bh);
            Detail.SetBounds(rx, top, dw, Math.Max(50, bodyH - total - gap));
            List.SetBounds(pad, top, Math.Max(220, rx - pad - Theme.Px(14)), Math.Max(50, bodyH));
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); DoLayout(); }

        public static void Info(IWin32Window o, string msg) { MessageBox.Show(o, msg, "WinFolderCleaner", MessageBoxButtons.OK, MessageBoxIcon.Information); }
        public static void OpenInExplorer(string path)
        {
            try
            {
                if (Ctx.IsWindows) Process.Start("explorer.exe", (Directory.Exists(path) ? "" : "/select,") + "\"" + path + "\"");
                else Process.Start("xdg-open", "\"" + (Directory.Exists(path) ? path : Path.GetDirectoryName(path)) + "\"");
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "WinFolderCleaner"); }
        }
    }
}

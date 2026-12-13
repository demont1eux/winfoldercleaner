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
    // ------------------------------------------------------------------ botão com ícone vetorial opcional
    public class FlatBtn : Control
    {
        public int Style;   // 0 normal, 1 primário, 2 perigo, 3 chip, 4 verde, 5 aba
        public int BtnIcon; // ver Ico (0 = nenhum)
        public bool Dropdown; // mostra seta ▾ desenhada à direita
        public bool Active; bool hover, down;
        static readonly ToolTip tt = new ToolTip();
        public string Tip { set { try { tt.SetToolTip(this, value); } catch { } } }
        public FlatBtn(string text, int style) : this(text, style, 0) { }
        public FlatBtn(string text, int style, int icon)
        {
            Text = text; Style = style; BtnIcon = icon;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand; Font = Theme.F(9.2f, FontStyle.Regular); Height = Theme.Px(34);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        static int TextW(Graphics g, string s, Font f) { return string.IsNullOrEmpty(s) ? 0 : (int)Math.Ceiling(g.MeasureString(s, f, 10000, StringFormat.GenericTypographic).Width); }
        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            if (Parent != null) g.Clear(Parent.BackColor);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Color fill, txt = Theme.Text; Color? border = null;
            switch (Style)
            {
                case 1: fill = hover ? Theme.AccentHover : Theme.Accent; txt = Color.White; break;
                case 2: fill = hover ? Color.FromArgb(244, 130, 139) : Theme.Red; txt = Color.FromArgb(30, 14, 16); break;
                case 4: fill = hover ? Color.FromArgb(78, 228, 154) : Theme.Green; txt = Color.FromArgb(10, 36, 24); break;
                case 3: fill = Active ? Color.FromArgb(40, 48, 108) : (hover ? Theme.Hover : Theme.Panel2); border = Active ? Theme.Accent : (Color?)Theme.Border; break;
                case 5: fill = Active ? Color.FromArgb(28, 32, 46) : (hover ? Color.FromArgb(26, 30, 38) : Color.Transparent); txt = Active ? Theme.Text : Theme.Muted; break;
                default: fill = hover ? Theme.Hover : Theme.Panel2; border = hover ? Theme.Muted : Theme.Border; break;
            }
            if (down) fill = ControlPaint.Dark(fill, 0.05f);
            if (!Enabled) { fill = Style == 5 ? Color.Transparent : Theme.Panel; txt = Color.FromArgb(88, 94, 108); border = Theme.Border; }
            if (fill != Color.Transparent) Theme.FillRound(g, r, Style == 5 ? Theme.Px(7) : Theme.Px(8), fill, border);
            if (Style == 5 && Active) using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, Theme.Px(12), Height - Theme.Px(3), Width - Theme.Px(24), Theme.Px(2));

            Font f = Style == 5 ? Theme.F(9.6f, Active ? FontStyle.Bold : FontStyle.Regular) : Font;
            if (BtnIcon == 0 && !Dropdown)
            {
                Theme.Draw(g, Text, f, txt, new Rectangle(Theme.Px(6), 0, Width - Theme.Px(12), Height), StringAlignment.Center, StringAlignment.Center);
                return;
            }
            int isz = Theme.Px(Style == 5 ? 17 : 16), gap = Theme.Px(7), csz = Theme.Px(12);
            int tw = TextW(g, Text, f);
            int tot = (BtnIcon != 0 ? isz + (tw > 0 ? gap : 0) : 0) + tw + (Dropdown ? gap - Theme.Px(2) + csz : 0);
            int sx = Math.Max(Theme.Px(8), (Width - tot) / 2), x = sx;
            Color ic = (Style == 5 && Active && Enabled) ? Theme.Accent : txt;
            if (BtnIcon != 0) { Ico.Draw(g, BtnIcon, new Rectangle(x, (Height - isz) / 2, isz, isz), ic); x += isz + (tw > 0 ? gap : 0); }
            if (tw > 0) { Theme.Draw(g, Text, f, txt, new Rectangle(x - Theme.Px(2), 0, tw + Theme.Px(10), Height), StringAlignment.Near, StringAlignment.Center); x += tw; }
            if (Dropdown) Ico.Draw(g, Ico.Chevron, new Rectangle(x + gap - Theme.Px(2), (Height - csz) / 2, csz, csz), txt);
        }
        public int Measure()
        {
            using (Graphics g = CreateGraphics())
            {
                Font f = Style == 5 ? Theme.F(9.6f, FontStyle.Bold) : Font;
                int w = TextW(g, Text, f) + Theme.Px(Style == 5 ? 26 : 24);
                if (BtnIcon != 0) w += Theme.Px(Text == "" ? 0 : 23);
                if (Text == "" && BtnIcon != 0) w = Theme.Px(42);
                if (Dropdown) w += Theme.Px(17);
                return w;
            }
        }
    }

    // ------------------------------------------------------------------ campo de busca
    public class SearchBox : Control
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        public readonly TextBox Box = new TextBox();
        readonly string hintText;
        public SearchBox(string hint)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Box.BorderStyle = BorderStyle.None; Box.BackColor = Theme.Panel2; Box.ForeColor = Theme.Text; Box.Font = Theme.F(9.5f, FontStyle.Regular);
            Controls.Add(Box); Height = Theme.Px(32); hintText = hint;
            Box.HandleCreated += delegate { if (Ctx.IsWindows) try { SendMessage(Box.Handle, 0x1501, (IntPtr)1, hintText); } catch { } };
            Box.TextChanged += delegate { Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); };
            Box.GotFocus += delegate { Invalidate(); };
            Box.LostFocus += delegate { Invalidate(); };
            Cursor = Cursors.IBeam;
        }
        bool OverClear(Point p) { return Box.Text.Length > 0 && p.X >= Width - Theme.Px(30); }
        protected override void OnMouseDown(MouseEventArgs e) { if (OverClear(e.Location)) { Box.Clear(); Box.Focus(); } else Box.Focus(); base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { Cursor = OverClear(e.Location) ? Cursors.Hand : Cursors.IBeam; base.OnMouseMove(e); }
        public event EventHandler Changed;
        public override string Text { get { return Box.Text; } set { Box.Text = value; } }
        protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Box.Location = new Point(Theme.Px(34), (Height - Box.Height) / 2); Box.Width = Math.Max(40, Width - Theme.Px(34) - Theme.Px(32)); }
        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Parent != null) g.Clear(Parent.BackColor);
            Theme.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Theme.Px(8), Theme.Panel2, Box.Focused ? (Color?)Theme.Accent : Theme.Border);
            int isz = Theme.Px(15);
            Ico.Draw(g, Ico.Search, new Rectangle(Theme.Px(11), (Height - isz) / 2, isz, isz), Box.Focused ? Theme.Accent : Theme.Muted);
            if (Box.Text.Length > 0) { int cs = Theme.Px(12); Ico.Draw(g, Ico.Close, new Rectangle(Width - Theme.Px(24), (Height - cs) / 2, cs, cs), Theme.Muted); }
        }
    }

    // ------------------------------------------------------------------ card de categoria
    public class SegCard : Control
    {
        public Bucket B; public int Count; public long Bytes; public double Frac; public bool Active; bool hover;
        public SegCard(Bucket b)
        {
            B = b;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            if (Parent != null) g.Clear(Parent.BackColor);
            Color c = Theme.BucketColor(B);
            Theme.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Theme.Px(10), Active ? Color.FromArgb(30, c) : (hover ? Theme.Panel2 : Theme.Panel), Active ? c : Theme.Border);
            int pad = Theme.Px(14), ds = Theme.Px(8);
            using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, pad, Theme.Px(14), ds, ds);
            Theme.Draw(g, Theme.BucketName(B), Theme.F(9.5f, FontStyle.Bold), Theme.Text, new Rectangle(pad + ds + Theme.Px(8), Theme.Px(8), Width - pad * 2 - ds - Theme.Px(8), Theme.Px(20)), StringAlignment.Near, StringAlignment.Center);
            Theme.Draw(g, Fmt.Size(Bytes), Theme.F(15.5f, FontStyle.Bold), c, new Rectangle(pad, Theme.Px(28), Width - pad * 2, Theme.Px(28)), StringAlignment.Near, StringAlignment.Center);
            Theme.Draw(g, Fmt.Num(Count) + (Count == 1 ? " item" : " itens") + " · " + Theme.BucketHint(B), Theme.F(8.3f, FontStyle.Regular), Theme.Muted, new Rectangle(pad, Theme.Px(54), Width - pad * 2, Theme.Px(20)), StringAlignment.Near, StringAlignment.Center);
            Rectangle tr = new Rectangle(pad, Height - Theme.Px(11), Width - pad * 2, Theme.Px(3));
            Theme.FillRound(g, tr, 1, Theme.Panel2, null);
            if (Frac > 0) Theme.FillRound(g, new Rectangle(tr.X, tr.Y, Math.Max(3, (int)(tr.Width * Math.Min(1.0, Frac))), tr.Height), 1, c, null);
        }
    }

    // Faixa fina animada que indica "trabalhando..." no topo da página
    public class BusyBar : Control
    {
        readonly Timer t = new Timer(); int tick; bool running;
        public bool Running
        {
            get { return running; }
            set { running = value; Visible = value; if (value) t.Start(); else t.Stop(); Invalidate(); }
        }
        public BusyBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Visible = false; t.Interval = 30; t.Tick += delegate { tick++; Invalidate(); };
        }
        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.Clear(Theme.Panel2);
            int bw = Math.Max(40, Width / 4), span = Width + bw, x = -bw + (tick * Theme.Px(9)) % span;
            using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, x, 0, bw, Height);
        }
        protected override void Dispose(bool d) { if (d) t.Dispose(); base.Dispose(d); }
    }
}

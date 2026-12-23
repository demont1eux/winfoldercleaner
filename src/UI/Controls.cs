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
    // Painel com buffer duplo e ResizeRedraw: evita artefatos e "bordas fantasmas" ao maximizar/redimensionar.
    public class BufferedPanel : Panel
    {
        public BufferedPanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
    }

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
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)) { OnClick(EventArgs.Empty); e.Handled = true; return; }
            base.OnKeyDown(e);
        }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        static int TextW(Graphics g, string s, Font f) { return string.IsNullOrEmpty(s) ? 0 : (int)Math.Ceiling(g.MeasureString(s, f, 10000, StringFormat.GenericTypographic).Width); }
        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            Color bgc = (Parent is InspectorBar || Parent is ProgressPanel || (Parent != null && string.Equals(Parent.Tag as string, "panel", StringComparison.OrdinalIgnoreCase)))
                ? Theme.Panel
                : (Parent != null && Parent.BackColor != Color.Transparent ? Parent.BackColor : Theme.Bg);
            g.Clear(bgc);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Color fill, txt = Theme.Text; Color? border = null;
            switch (Style)
            {
                case 1: fill = hover ? Theme.AccentHover : Theme.Accent; txt = Theme.OnAccent; break;
                case 2: fill = hover ? ControlPaint.Light(Theme.Red, 0.12f) : Theme.Red; txt = Theme.OnColor(Theme.Red); break;
                case 4: fill = hover ? ControlPaint.Light(Theme.Green, 0.12f) : Theme.Green; txt = Theme.OnColor(Theme.Green); break;
                case 3: fill = Active ? Theme.Blend(Theme.Accent, Theme.IsLight ? 28 : 34, bgc) : (hover ? Theme.Hover : Color.Transparent); border = Active ? Theme.Alpha(Theme.Accent, 175) : (hover ? (Color?)Theme.Muted : Theme.Border); txt = Active || hover ? Theme.Text : Theme.Muted; break;
                case 5: fill = Active ? Theme.Panel2 : (hover ? Theme.Hover : Color.Transparent); txt = Active || hover ? Theme.Text : Theme.Muted; break;
                default: fill = hover ? Theme.Hover : Theme.Panel2; border = hover ? Theme.Blend(Theme.Accent, 110, Theme.Border) : Theme.Blend(Theme.Border, 220, bgc); break;
            }
            if (down) fill = fill == Color.Transparent ? Theme.Panel2 : ControlPaint.Dark(fill, 0.06f);
            if (!Enabled)
            {
                bool chipOrTab = (Style == 5 || Style == 3);
                fill = chipOrTab ? Color.Transparent : Theme.Blend(Theme.Panel2, 160, bgc);
                txt = Theme.Blend(Theme.Muted, 170, bgc);
                border = chipOrTab ? Theme.Blend(Theme.Border, 140, bgc) : (Color?)Theme.Blend(Theme.Border, 165, bgc);
            }
            if (fill != Color.Transparent || border.HasValue) Theme.FillRound(g, r, Theme.RadiusControl, fill, border);
            if (Style == 5 && Active) using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, Theme.Px(12), Height - Theme.Px(3), Width - Theme.Px(24), Theme.Px(2));
            if (Focused && ShowFocusCues && Enabled) Theme.DrawFocusRing(g, r, Theme.RadiusControl);

            Font f = Style == 5 ? Theme.F(9.6f, Active ? FontStyle.Bold : FontStyle.Regular) : (Style == 1 || Style == 2 || Style == 4 ? Theme.FSU(9.2f) : Font);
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
                Font f = Style == 5 ? Theme.F(9.6f, FontStyle.Bold) : (Style == 1 || Style == 2 || Style == 4 ? Theme.FSU(9.2f) : Font);
                int w = TextW(g, Text, f) + Theme.Px(Style == 5 ? 26 : 24);
                if (BtnIcon != 0) w += Theme.Px(Text == "" ? 0 : 23);
                if (Text == "" && BtnIcon != 0) w = Theme.Px(42);
                if (Dropdown) w += Theme.Px(17);
                return w;
            }
        }
    }

    // ------------------------------------------------------------------ item de navegação lateral (sidebar)
    public class SidebarNavBtn : Control
    {
        public int BtnIcon;
        public bool Active;
        public string BadgeText = "";
        public Color BadgeColor = Theme.Accent;
        bool hover, down;
        static readonly ToolTip tt = new ToolTip();
        public string Tip { set { try { tt.SetToolTip(this, value); } catch { } } }

        public SidebarNavBtn(string text, int icon)
        {
            Text = text; BtnIcon = icon;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            Font = Theme.F(9.4f, FontStyle.Regular);
            Height = Theme.Px(34);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)) { OnClick(EventArgs.Empty); e.Handled = true; return; }
            base.OnKeyDown(e);
        }
        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Panel);

            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Color bgc = Parent != null ? Parent.BackColor : Theme.Panel;
            Color fill = Active ? Theme.Blend(Theme.Accent, Theme.IsLight ? 22 : 28, bgc) : (down ? Theme.Panel2 : (hover ? Theme.Blend(Theme.Hover, 190, bgc) : Color.Transparent));
            Color? border = Active ? (Color?)Theme.Alpha(Theme.Accent, Theme.IsLight ? 70 : 55) : null;
            if (fill != Color.Transparent) Theme.FillRound(g, r, Theme.RadiusControl, fill, border);
            if (Active) Theme.FillRound(g, new Rectangle(Theme.Px(3), Theme.Px(6), Theme.Px(3), Height - Theme.Px(12)), Theme.Px(2), Theme.Accent, null);
            if (Focused && ShowFocusCues) Theme.DrawFocusRing(g, r, Theme.RadiusControl);

            int isz = Theme.Px(16);
            int ix = Theme.Px(14);
            Color ic = Active ? Theme.Accent : (hover ? Theme.Text : Theme.Muted);
            if (BtnIcon != 0) Ico.Draw(g, BtnIcon, new Rectangle(ix, (Height - isz) / 2, isz, isz), ic);

            int rightPad = Theme.Px(10);
            if (!string.IsNullOrEmpty(BadgeText))
            {
                Font bf = Theme.F(7.8f, FontStyle.Bold);
                int bw = (int)Math.Ceiling(g.MeasureString(BadgeText, bf).Width) + Theme.Px(10);
                Rectangle br = new Rectangle(Width - bw - Theme.Px(8), (Height - Theme.Px(17)) / 2, bw, Theme.Px(17));
                Theme.FillRound(g, br, Theme.Px(3), BadgeColor, null);
                Theme.Draw(g, BadgeText, bf, Theme.OnColor(BadgeColor), br, StringAlignment.Center, StringAlignment.Center);
                rightPad = bw + Theme.Px(14);
            }

            int tx = ix + isz + Theme.Px(10);
            Font f = Active ? Theme.FSU(9.4f) : Theme.F(9.4f, FontStyle.Regular);
            Color tc = Active || hover ? Theme.Text : Theme.Blend(Theme.Text, 200, bgc);
            Theme.Draw(g, Text, f, tc, new Rectangle(tx, 0, Math.Max(20, Width - tx - rightPad), Height), StringAlignment.Near, StringAlignment.Center);
        }
    }

    // ------------------------------------------------------------------ campo de busca
    public class SearchBox : Control
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        public readonly TextBox Box = new TextBox();
        readonly string hintText;
        bool hoverClear;
        public SearchBox(string hint)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Box.BorderStyle = BorderStyle.None; Box.BackColor = Theme.Panel2; Box.ForeColor = Theme.Text; Box.Font = Theme.F(9.5f, FontStyle.Regular);
            Controls.Add(Box); Height = Theme.Px(34); hintText = hint;
            Box.HandleCreated += delegate { if (Ctx.IsWindows) try { SendMessage(Box.Handle, 0x1501, (IntPtr)1, hintText); } catch { } };
            Box.TextChanged += delegate { Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); };
            Box.GotFocus += delegate { Invalidate(); };
            Box.LostFocus += delegate { Invalidate(); };
            Cursor = Cursors.IBeam;
        }
        bool OverClear(Point p) { return Box.Text.Length > 0 && p.X >= Width - Theme.Px(30); }
        protected override void OnMouseDown(MouseEventArgs e) { if (OverClear(e.Location)) { Box.Clear(); Box.Focus(); } else Box.Focus(); base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool oc = OverClear(e.Location);
            if (oc != hoverClear) { hoverClear = oc; Invalidate(); }
            Cursor = oc ? Cursors.Hand : Cursors.IBeam;
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { if (hoverClear) { hoverClear = false; Invalidate(); } base.OnMouseLeave(e); }
        public event EventHandler Changed;
        public override string Text { get { return Box.Text; } set { Box.Text = value; } }
        protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Box.Location = new Point(Theme.Px(34), (Height - Box.Height) / 2); Box.Width = Math.Max(40, Width - Theme.Px(34) - Theme.Px(32)); }
        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Parent != null) g.Clear(Parent.BackColor);
            Theme.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Theme.RadiusControl, Theme.Panel2, Box.Focused ? (Color?)Theme.Accent : Theme.Border);
            int isz = Theme.Px(15);
            Ico.Draw(g, Ico.Search, new Rectangle(Theme.Px(11), (Height - isz) / 2, isz, isz), Box.Focused ? Theme.Accent : Theme.Muted);
            if (Box.Text.Length > 0)
            {
                int cs = Theme.Px(11);
                if (hoverClear) Theme.FillRound(g, new Rectangle(Width - Theme.Px(27), (Height - Theme.Px(20)) / 2, Theme.Px(20), Theme.Px(20)), Theme.RadiusSmall, Theme.Hover, null);
                Ico.Draw(g, Ico.Close, new Rectangle(Width - Theme.Px(22), (Height - cs) / 2, cs, cs), hoverClear ? Theme.Text : Theme.Muted);
            }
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
            Color fill = Active ? Theme.Blend(c, Theme.IsLight ? 24 : 28, Theme.Panel) : (hover ? Theme.Panel2 : Theme.Panel);
            Theme.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Theme.RadiusCard, fill, Active ? c : (hover ? Theme.Muted : Theme.Border));
            int pad = Theme.Px(14), ds = Theme.Px(8);
            using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, pad, Theme.Px(15), ds, ds);
            Theme.Draw(g, Theme.BucketName(B), Theme.FSU(9.5f), Theme.Text, new Rectangle(pad + ds + Theme.Px(8), Theme.Px(9), Width - pad * 2 - ds - Theme.Px(8), Theme.Px(20)), StringAlignment.Near, StringAlignment.Center);
            Theme.Draw(g, Fmt.Size(Bytes), Theme.Display(15f), c, new Rectangle(pad, Theme.Px(29), Width - pad * 2, Theme.Px(26)), StringAlignment.Near, StringAlignment.Center);
            Theme.Draw(g, Fmt.Num(Count) + (Count == 1 ? " item" : " itens") + " · " + Theme.BucketHint(B), Theme.F(8.3f, FontStyle.Regular), Theme.Muted, new Rectangle(pad, Theme.Px(54), Width - pad * 2, Theme.Px(18)), StringAlignment.Near, StringAlignment.Center);
            Rectangle tr = new Rectangle(pad, Height - Theme.Px(10), Width - pad * 2, Theme.Px(3));
            Theme.FillRound(g, tr, 1, Theme.Blend(Theme.Text, 16, fill), null);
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
            Visible = false; t.Interval = 30; t.Tick += delegate { if (!Activity.Active) return; tick++; Invalidate(); };
        }
        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.Clear(Theme.Panel2);
            int bw = Math.Max(40, Width / 4), span = Width + bw, x = -bw + (tick * Theme.Px(9)) % span;
            using (SolidBrush b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, x, 0, bw, Height);
        }
        protected override void Dispose(bool d) { if (d) t.Dispose(); base.Dispose(d); }
    }

    // ------------------------------------------------------------------ caixa de seleção no tema escuro
    public class DarkCheck : CheckBox
    {
        bool hover;
        public DarkCheck()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand; Font = Theme.F(9.2f, FontStyle.Regular);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            int s = Theme.Px(16), y = (Height - s) / 2;
            Rectangle box = new Rectangle(2, y, s, s);
            if (Checked)
            {
                Theme.FillRound(g, box, Theme.RadiusSmall, Enabled ? Theme.Accent : Theme.Border, null);
                using (Pen p = new Pen(Theme.OnAccent, Math.Max(1.6f, Theme.Px(2))) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(p, new PointF[] { new PointF(box.X + s * 0.24f, box.Y + s * 0.52f), new PointF(box.X + s * 0.43f, box.Y + s * 0.71f), new PointF(box.X + s * 0.77f, box.Y + s * 0.30f) });
            }
            else Theme.FillRound(g, box, Theme.RadiusSmall, hover ? Theme.Hover : Theme.Panel2, Focused ? Theme.Accent : (hover ? Theme.Muted : Theme.Border));
            if (Focused && ShowFocusCues) { Rectangle fr = box; fr.Inflate(2, 2); Theme.DrawFocusRing(g, fr, Theme.RadiusSmall + 1); }
            Theme.Draw(g, Text, Font, Enabled ? Theme.Text : Theme.Muted, new Rectangle(s + Theme.Px(10), 0, Width - s - Theme.Px(10), Height), StringAlignment.Near, StringAlignment.Center);
        }
    }

    // ------------------------------------------------------------------ controle deslizante no tema escuro
    public class DarkSlider : Control
    {
        int min, max = 100, val; bool drag, hover;
        public event EventHandler ValueChanged;
        public bool AutoSize_ { get { return false; } }
        public int Minimum { get { return min; } set { min = value; Invalidate(); } }
        public int Maximum { get { return max; } set { max = value; Invalidate(); } }
        public int Value { get { return val; } set { int v = Math.Max(min, Math.Min(max, value)); if (v == val) return; val = v; Invalidate(); if (ValueChanged != null) ValueChanged(this, EventArgs.Empty); } }
        public DarkSlider() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true); TabStop = true; Cursor = Cursors.Hand; }
        int TrackX0 { get { return Theme.Px(9); } }
        int TrackX1 { get { return Width - Theme.Px(9); } }
        void SetFromX(int x) { double t = (double)(x - TrackX0) / Math.Max(1, TrackX1 - TrackX0); Value = min + (int)Math.Round(Math.Max(0, Math.Min(1, t)) * (max - min)); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); drag = true; Capture = true; SetFromX(e.X); base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (drag) SetFromX(e.X); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { drag = false; Capture = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || k == Keys.Home || k == Keys.End || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) { Value = val - 1; e.Handled = true; }
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) { Value = val + 1; e.Handled = true; }
            else if (e.KeyCode == Keys.Home) { Value = min; e.Handled = true; }
            else if (e.KeyCode == Keys.End) { Value = max; e.Handled = true; }
            else base.OnKeyDown(e);
        }
        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            int cy = Height / 2, h = Theme.Px(4);
            double t = max > min ? (double)(val - min) / (max - min) : 0;
            int tx = TrackX0 + (int)(t * (TrackX1 - TrackX0));
            Theme.FillRound(g, new Rectangle(TrackX0, cy - h / 2, TrackX1 - TrackX0, h), h / 2, Theme.Border, null);
            if (tx > TrackX0) Theme.FillRound(g, new Rectangle(TrackX0, cy - h / 2, tx - TrackX0, h), h / 2, Theme.Accent, null);
            int r = Theme.Px(7);
            Color ring = drag || hover || Focused ? Theme.AccentHover : Theme.Accent;
            using (SolidBrush b = new SolidBrush(Theme.Panel)) g.FillEllipse(b, tx - r, cy - r, r * 2, r * 2);
            using (Pen p = new Pen(ring, 2.2f)) g.DrawEllipse(p, tx - r, cy - r, r * 2, r * 2);
            int innerR = drag ? Theme.Px(4) : Theme.Px(3);
            using (SolidBrush c = new SolidBrush(ring)) g.FillEllipse(c, tx - innerR, cy - innerR, innerR * 2, innerR * 2);
        }
    }

    // ------------------------------------------------------------------ lista suspensa no tema escuro (substitui o ComboBox claro do Windows)
    public class DarkSelect : Control
    {
        public readonly List<object> Items = new List<object>();
        int sel = -1; bool hover;
        public event EventHandler SelectedIndexChanged;
        public int SelectedIndex
        {
            get { return sel; }
            set { int v = value < 0 || value >= Items.Count ? -1 : value; if (v == sel) return; sel = v; Invalidate(); if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty); }
        }
        public object SelectedItem
        {
            get { return sel >= 0 && sel < Items.Count ? Items[sel] : null; }
            set { int i = -1; for (int k = 0; k < Items.Count; k++) if (object.Equals(Items[k], value) || string.Equals(Convert.ToString(Items[k]), Convert.ToString(value), StringComparison.Ordinal)) { i = k; break; } SelectedIndex = i; }
        }
        public DarkSelect() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true); TabStop = true; Cursor = Cursors.Hand; Font = Theme.F(9.2f, FontStyle.Regular); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space || e.KeyCode == Keys.Down) { OnClick(EventArgs.Empty); e.Handled = true; return; }
            base.OnKeyDown(e);
        }
        protected override void OnClick(EventArgs e)
        {
            Focus();
            base.OnClick(e);
            if (Items.Count == 0) return;
            ContextMenuStrip m = Theme.Menu(); m.MinimumSize = new Size(Width, 0);
            for (int i = 0; i < Items.Count; i++)
            {
                int k = i; ToolStripMenuItem it = Theme.Item(m, Convert.ToString(Items[i]), delegate { SelectedIndex = k; });
                if (i == sel) it.Font = Theme.F(9.5f, FontStyle.Bold);
            }
            m.Show(this, new Point(0, Height + 2));
        }
        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Theme.FillRound(g, r, Theme.RadiusControl, hover ? Theme.Hover : Theme.Panel2, Focused ? Theme.Accent : (hover ? Theme.Muted : Theme.Border));
            Theme.Draw(g, Convert.ToString(SelectedItem), Font, Theme.Text, new Rectangle(Theme.Px(10), 0, Width - Theme.Px(34), Height), StringAlignment.Near, StringAlignment.Center);
            int cx = Width - Theme.Px(16), cy = Height / 2, a = Theme.Px(4);
            using (Pen p = new Pen(hover || Focused ? Theme.Text : Theme.Muted, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(p, new PointF[] { new PointF(cx - a, cy - a / 2f), new PointF(cx, cy + a / 2f), new PointF(cx + a, cy - a / 2f) });
        }
    }

    // ------------------------------------------------------------------ notificação discreta (Toast) para feedback imediato
    public enum ToastKind { Info, Success, Warning, Error }

    public class ToastBar : Control
    {
        public static ToastBar Instance;
        readonly Timer timer = new Timer();
        string msg = "";
        ToastKind kind = ToastKind.Info;

        public ToastBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Visible = false;
            Cursor = Cursors.Hand;
            timer.Interval = 3400;
            timer.Tick += delegate { timer.Stop(); Visible = false; };
            Instance = this;
        }

        public static void Show(string text, ToastKind k = ToastKind.Success)
        {
            ToastBar t = Instance;
            if (t == null || t.IsDisposed || string.IsNullOrWhiteSpace(text)) return;
            t.Display(text, k);
        }

        void Display(string text, ToastKind k)
        {
            msg = text.Trim(); kind = k;
            int w = Theme.Px(380);
            try
            {
                using (Graphics g = CreateGraphics())
                    w = Math.Max(Theme.Px(220), Math.Min(Theme.Px(540), (int)Math.Ceiling(g.MeasureString(msg, Theme.FSU(9.3f)).Width) + Theme.Px(68)));
            }
            catch { }
            int h = Theme.Px(38);
            if (Parent != null)
            {
                int leftSide = Theme.Px(236);
                foreach (Control ch in Parent.Controls)
                    if (ch is Panel && ch.Dock == DockStyle.Left && ch.Visible) { leftSide = ch.Width; break; }
                int availW = Math.Max(w, Parent.ClientSize.Width - leftSide);
                SetBounds(leftSide + (availW - w) / 2, Math.Max(Theme.Px(12), Parent.ClientSize.Height - h - Theme.Px(18)), w, h);
            }
            Visible = true;
            BringToFront();
            Invalidate();
            timer.Stop();
            timer.Start();
        }

        protected override void OnMouseDown(MouseEventArgs e) { timer.Stop(); Visible = false; base.OnMouseDown(e); }
        protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }

        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            if (Parent != null) g.Clear(Parent.BackColor);
            Color c = kind == ToastKind.Success ? Theme.Green : (kind == ToastKind.Warning ? Theme.Amber : (kind == ToastKind.Error ? Theme.Red : Theme.Accent));
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Theme.FillRound(g, r, Theme.RadiusControl, Theme.Panel2, Theme.Alpha(c, 180));
            Theme.FillRound(g, new Rectangle(Theme.Px(3), Theme.Px(8), Theme.Px(3), Height - Theme.Px(16)), Theme.Px(2), c, null);
            int ico = kind == ToastKind.Success ? Ico.Check : (kind == ToastKind.Error ? Ico.Close : Ico.Shield);
            int isz = Theme.Px(15);
            Ico.Draw(g, ico, new Rectangle(Theme.Px(14), (Height - isz) / 2, isz, isz), c);
            Theme.Draw(g, msg, Theme.FSU(9.2f), Theme.Text, new Rectangle(Theme.Px(38), 0, Width - Theme.Px(52), Height), StringAlignment.Near, StringAlignment.Center);
        }
    }
}

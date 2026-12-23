using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // v4.1: rolagem suave por TEMPO. A roda do mouse move um alvo e o conteúdo chega nele com desaceleração exponencial
    // calculada pelo relógio (Stopwatch), não por número de quadros: se um quadro demora, o próximo anda mais e a
    // velocidade percebida é a mesma. No Windows o timer sobe para 1 ms (timeBeginPeriod) só enquanto anima, porque o
    // padrão de 15,6 ms dá quadros irregulares e a rolagem parece travar.
    public class SmoothScroller : IDisposable
    {
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);

        readonly Timer timer = new Timer();
        readonly Action<int> apply;
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        double cur, target, lastMs;
        int maxPos, lastApplied = int.MinValue;
        bool periodOn;
        public const double TauMs = 16.0;   // resposta rápida (~50 ms) sem sensação de arrasto

        public SmoothScroller(Action<int> apply)
        {
            this.apply = apply;
            timer.Interval = 4;
            timer.Tick += delegate { Step(); };
        }

        // pixels por "clique" da roda: linhas do Windows × altura de uma linha de texto
        public static int NotchPixels(int lineHeight)
        {
            int lines = 3;
            try { lines = SystemInformation.MouseWheelScrollLines; } catch { }
            if (lines <= 0) lines = 3;   // -1 = "uma tela por vez": usa o padrão
            return (int)Math.Round(Math.Max(1, lines) * Math.Max(1, lineHeight) * 2.4);
        }

        public double Target { get { return target; } }
        public bool Running { get { return timer.Enabled; } }
        public void Reset(int value, int max) { cur = target = value; maxPos = max; lastApplied = value; StopTimer(); }
        public void SetMax(int max) { maxPos = max; if (target > max) target = max; if (cur > max) { cur = max; Emit(); } }

        // wheelDelta no padrão do Windows (120 por clique; positivo = para cima)
        public void Wheel(int wheelDelta, int notchPixels) { By(-(int)Math.Round(wheelDelta / 120.0 * notchPixels)); }

        public void By(int delta) { target = Math.Max(0, Math.Min(maxPos, target + delta)); bool idle = !timer.Enabled; StartTimer(); if (idle) { lastMs -= 16; Step(); } }   // 1º quadro imediato

        public void To(int pos, bool animate)
        {
            target = Math.Max(0, Math.Min(maxPos, pos));
            if (!animate) { cur = target; StopTimer(); Emit(); return; }
            StartTimer();
        }

        void StartTimer()
        {
            if (timer.Enabled) return;
            if (!periodOn && Ctx.IsWindows) { try { timeBeginPeriod(1); periodOn = true; } catch { } }
            lastMs = clock.Elapsed.TotalMilliseconds;
            timer.Start();
        }
        void StopTimer()
        {
            timer.Stop();
            if (periodOn) { try { timeEndPeriod(1); } catch { } periodOn = false; }
        }

        void Emit()
        {
            int v = (int)Math.Round(cur);
            if (v == lastApplied) return;   // sem mudança de pixel: não repinta
            lastApplied = v; apply(v);
        }

        void Step()
        {
            double now = clock.Elapsed.TotalMilliseconds, dt = Math.Max(1.0, Math.Min(100.0, now - lastMs));
            lastMs = now;
            double d = target - cur;
            if (Math.Abs(d) < 1.0) { cur = target; StopTimer(); }
            else cur += d * (1.0 - Math.Exp(-dt / TauMs));
            Emit();
        }

        public void Dispose() { StopTimer(); timer.Dispose(); }
    }

    // Lista escura com barra de rolagem própria (substitui a ListBox do Windows, que mostrava a barra clara).
    // Mesma ideia da ListBox: Items, SelectedIndex, DrawItem (owner-draw) e SelectedIndexChanged.
    public class DarkListView : Control
    {
        public readonly List<object> Items = new List<object>();
        public int ItemHeight = 50;
        public event EventHandler SelectedIndexChanged;
        public event DrawItemEventHandler DrawItem;
        readonly DarkScrollBar sb = new DarkScrollBar { TrackColor = Theme.Panel, Dock = DockStyle.None };
        readonly SmoothScroller smooth;
        int sel = -1, top, hoverIdx = -1;

        public DarkListView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = Theme.Panel;
            smooth = new SmoothScroller(delegate(int v) { top = v; if (sb.Value != v) sb.Value = v; Invalidate(); });
            sb.Scroll += delegate { top = sb.Value; smooth.Reset(top, MaxTop()); Invalidate(); };
            Controls.Add(sb);
        }

        protected override void Dispose(bool disposing) { if (disposing) smooth.Dispose(); base.Dispose(disposing); }

        int MaxTop() { return Math.Max(0, Items.Count * ItemHeight - Height); }

        public int SelectedIndex
        {
            get { return sel; }
            set
            {
                int v = value < 0 || value >= Items.Count ? -1 : value;
                if (v == sel) return;
                int old = sel;
                sel = v;
                if (old >= 0) InvalidateItem(old);
                if (sel >= 0) { InvalidateItem(sel); EnsureVisible(sel, false); }
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        void InvalidateItem(int i)
        {
            if (i < 0 || i >= Items.Count) return;
            int y = i * ItemHeight - top;
            if (y + ItemHeight < 0 || y > Height) return;
            Invalidate(new Rectangle(0, Math.Max(0, y), Width - (sb.Visible ? Theme.Px(12) : 0), ItemHeight));
        }

        // Chame depois de mexer em Items.
        public void RefreshItems()
        {
            if (sel >= Items.Count) sel = -1;
            Relayout();
        }

        void Relayout()
        {
            sb.SetBounds(Width - Theme.Px(12), Theme.Px(4), Theme.Px(10), Math.Max(10, Height - Theme.Px(8)));
            int total = Items.Count * ItemHeight;
            sb.Minimum = 0; sb.Maximum = Math.Max(0, total - 1); sb.LargeChange = Math.Max(1, Height); sb.SmallChange = ItemHeight;
            int max = MaxTop();
            if (top > max) top = max;
            smooth.Reset(top, max);
            sb.Value = top;
            sb.Visible = total > Height;
            Invalidate();
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }

        void EnsureVisible(int i, bool animate)
        {
            int y = i * ItemHeight;
            if (y < top) smooth.To(y, animate);
            else if (y + ItemHeight > top + Height) smooth.To(y + ItemHeight - Height, animate);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            smooth.SetMax(MaxTop());
            smooth.Wheel(e.Delta, SmoothScroller.NotchPixels(Math.Max(20, ItemHeight / 2)));
        }
        int IndexAt(int y) { int i = (y + top) / Math.Max(1, ItemHeight); return (y >= 0 && i >= 0 && i < Items.Count) ? i : -1; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = IndexAt(e.Y);
            if (i != hoverIdx)
            {
                int prev = hoverIdx;
                hoverIdx = i;
                InvalidateItem(prev);
                InvalidateItem(hoverIdx);
            }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { int prev = hoverIdx; hoverIdx = -1; InvalidateItem(prev); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            int i = IndexAt(e.Y);
            if (i >= 0) SelectedIndex = i;
            base.OnMouseDown(e);
        }
        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || k == Keys.PageUp || k == Keys.PageDown || k == Keys.Home || k == Keys.End || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int page = Math.Max(1, Height / Math.Max(1, ItemHeight)), i = sel < 0 ? 0 : sel;
            if (e.KeyCode == Keys.Down) i++;
            else if (e.KeyCode == Keys.Up) i--;
            else if (e.KeyCode == Keys.PageDown) i += page;
            else if (e.KeyCode == Keys.PageUp) i -= page;
            else if (e.KeyCode == Keys.Home) i = 0;
            else if (e.KeyCode == Keys.End) i = Items.Count - 1;
            else { base.OnKeyDown(e); return; }
            if (Items.Count > 0) SelectedIndex = Math.Max(0, Math.Min(Items.Count - 1, i));
            e.Handled = true;
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics;
            g.Clear(Theme.Panel);
            int first = Math.Max(0, top / Math.Max(1, ItemHeight));
            int last = Math.Min(Items.Count - 1, (top + Height) / Math.Max(1, ItemHeight));
            for (int i = first; i <= last; i++)
            {
                Rectangle b = new Rectangle(0, i * ItemHeight - top, Width - (sb.Visible ? Theme.Px(12) : 0), ItemHeight);
                DrawItemState st = DrawItemState.None;
                if (i == sel) st |= DrawItemState.Selected;
                if (i == hoverIdx) st |= DrawItemState.HotLight;
                if (DrawItem != null) DrawItem(this, new DrawItemEventArgs(g, Font, b, i, st));
            }
        }
    }

    // Caixa de texto formatado (RichTextBox) com a MESMA barra de rolagem escura do resto do programa.
    // A barra nativa do Windows fica fora da área visível e é sincronizada com a nossa; a roda do mouse rola suave.
    public class DarkRichBox : Control
    {
        class Rich : RichTextBox
        {
            public Action<int> Wheel;
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x020A && Wheel != null) { Wheel((short)(((long)m.WParam >> 16) & 0xFFFF)); return; }   // WM_MOUSEWHEEL
                base.WndProc(ref m);
            }
        }

        [StructLayout(LayoutKind.Sequential)] struct PT { public int X, Y; }
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref PT lParam);
        const int EM_GETSCROLLPOS = 0x0400 + 221, EM_SETSCROLLPOS = 0x0400 + 222;

        public readonly RichTextBox Box;
        readonly DarkScrollBar sb = new DarkScrollBar { TrackColor = Theme.Panel, Dock = DockStyle.None };
        readonly SmoothScroller smooth;
        int contentH;
        bool syncing;

        public DarkRichBox()
        {
            BackColor = Theme.Panel;
            SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
            Rich r = new Rich();
            r.ReadOnly = true; r.BorderStyle = BorderStyle.None; r.DetectUrls = false; r.WordWrap = true;
            r.ScrollBars = RichTextBoxScrollBars.Vertical; r.BackColor = Theme.Panel; r.ForeColor = Theme.Text;
            r.TabStop = false; r.Cursor = Cursors.Arrow;
            Box = r;
            smooth = new SmoothScroller(delegate(int v) { SetPos(v); SyncBar(); });
            r.Wheel = delegate(int delta) { smooth.SetMax(MaxPos()); smooth.Wheel(delta, SmoothScroller.NotchPixels(Theme.Px(22))); };
            r.ContentsResized += delegate(object s, ContentsResizedEventArgs e) { contentH = e.NewRectangle.Height; SyncBar(); };
            r.VScroll += delegate { if (!syncing) { smooth.Reset(GetPos(), MaxPos()); SyncBar(); } };   // teclado, arrastar, PageDown...
            sb.Scroll += delegate { smooth.Reset(sb.Value, MaxPos()); SetPos(sb.Value); };
            Controls.Add(r);
            Controls.Add(sb);
            sb.BringToFront();
        }

        protected override void Dispose(bool disposing) { if (disposing) smooth.Dispose(); base.Dispose(disposing); }

        int PageH() { return Math.Max(1, Box.Height - Theme.Px(16)); }
        int MaxPos() { return Math.Max(0, contentH - PageH()); }

        int GetPos()
        {
            if (!Ctx.IsWindows || !Box.IsHandleCreated) return 0;
            try { PT p = new PT(); SendMessage(Box.Handle, EM_GETSCROLLPOS, IntPtr.Zero, ref p); return Math.Max(0, p.Y); } catch { return 0; }
        }
        void SetPos(int y)
        {
            if (!Ctx.IsWindows || !Box.IsHandleCreated) return;
            try { syncing = true; PT p = new PT(); p.Y = Math.Max(0, y); SendMessage(Box.Handle, EM_SETSCROLLPOS, IntPtr.Zero, ref p); }
            catch { }
            finally { syncing = false; }
        }

        void SyncBar()
        {
            int page = PageH(), total = Math.Max(contentH, page);
            sb.Visible = total > page + 2;
            if (!sb.Visible) return;
            sb.Minimum = 0; sb.Maximum = total; sb.LargeChange = page; sb.SmallChange = Theme.Px(22);
            sb.Value = Math.Min(GetPos(), MaxPos());
        }

        public void ScrollToTop() { smooth.Reset(0, MaxPos()); SetPos(0); SyncBar(); }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int vsw = 24;
            try { vsw = SystemInformation.VerticalScrollBarWidth + 4; } catch { }
            int padL = Theme.Px(16), padT = Theme.Px(10);
            // a caixa fica mais larga que a área visível: a barra nativa cai para fora e é cortada
            Box.SetBounds(padL, padT, Math.Max(50, Width - padL) + vsw, Math.Max(20, Height - padT * 2));
            try { Box.RightMargin = Math.Max(60, Width - padL - Theme.Px(26)); } catch { }
            sb.SetBounds(Width - Theme.Px(12), Theme.Px(6), Theme.Px(10), Math.Max(10, Height - Theme.Px(12)));
            smooth.SetMax(MaxPos());
            SyncBar();
        }
    }
}

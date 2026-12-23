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
    // ------------------------------------------------------------------ scrollbar escuro moderno
    public class DarkScrollBar : Control
    {
        public int Minimum = 0, Maximum = 100, LargeChange = 20, SmallChange = 10;
        int val;
        public int Value
        {
            get { return val; }
            set
            {
                int max = Math.Max(Minimum, Maximum - LargeChange + 1);
                int nv = Math.Max(Minimum, Math.Min(max, value));
                if (nv == val) return;
                val = nv;
                Invalidate();
            }
        }
        public Color TrackColor = Theme.Bg;
        public event EventHandler Scroll;
        bool hover, dragging; int dragY, dragStartVal;

        public DarkScrollBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Width = Theme.Px(12); Dock = DockStyle.Right; Cursor = Cursors.Default;
        }
        Rectangle ThumbRect()
        {
            int range = Math.Max(1, Maximum - Minimum + 1);
            int h = Math.Max(Theme.Px(44), (int)((double)LargeChange / range * (Height - 6)));
            h = Math.Min(Height - 6, h);
            int maxVal = Math.Max(1, Maximum - LargeChange + 1 - Minimum);
            int track = Math.Max(1, Height - 6 - h);
            int y = 3 + (int)((double)(val - Minimum) / maxVal * track);
            int tw = (hover || dragging) ? Math.Max(8, Width - Theme.Px(2)) : Math.Max(6, Width - Theme.Px(4));
            return new Rectangle((Width - tw) / 2, y, tw, h);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Rectangle tr = ThumbRect();
            if (tr.Contains(e.Location)) { dragging = true; dragY = e.Y; dragStartVal = val; Capture = true; }
            else
            {
                if (e.Y < tr.Y) Value = val - Math.Max(1, LargeChange);
                else Value = val + Math.Max(1, LargeChange);
                if (Scroll != null) Scroll(this, EventArgs.Empty);
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging)
            {
                Rectangle tr = ThumbRect();
                int track = Math.Max(1, Height - 6 - tr.Height);
                int maxVal = Math.Max(1, Maximum - LargeChange + 1 - Minimum);
                int dv = (int)((double)(e.Y - dragY) / track * maxVal);
                Value = dragStartVal + dv;
                if (Scroll != null) Scroll(this, EventArgs.Empty);
            }
            base.OnMouseMove(e);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            Value = val - Math.Sign(e.Delta) * Math.Max(1, SmallChange) * 3;
            if (Scroll != null) Scroll(this, EventArgs.Empty);
            base.OnMouseWheel(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { dragging = false; Capture = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(TrackColor);
            if (Maximum <= LargeChange) return;
            // v4.0.1: trilho e alça bem visíveis (antes a alça era quase da cor do fundo)
            Rectangle track = new Rectangle(Math.Max(0, (Width - Math.Max(6, Width - Theme.Px(4))) / 2), 2, Math.Max(6, Width - Theme.Px(4)), Math.Max(1, Height - 4));
            Theme.FillRound(g, track, track.Width / 2, Theme.Blend(Theme.Text, 14, TrackColor), null);
            Rectangle tr = ThumbRect();
            Color c = dragging ? Theme.AccentHover : (hover ? Theme.Accent : Theme.Blend(Theme.Accent, 150, TrackColor));
            Theme.FillRound(g, tr, tr.Width / 2, c, null);
        }
    }
}

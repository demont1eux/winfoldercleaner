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
            set { int max = Math.Max(Minimum, Maximum - LargeChange + 1); val = Math.Max(Minimum, Math.Min(max, value)); Invalidate(); }
        }
        public Color TrackColor = Theme.Bg;
        public event EventHandler Scroll;
        bool hover, dragging; int dragY, dragStartVal;

        public DarkScrollBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Width = Theme.Px(10); Dock = DockStyle.Right; Cursor = Cursors.Default;
        }
        Rectangle ThumbRect()
        {
            int range = Math.Max(1, Maximum - Minimum + 1);
            int h = Math.Max(Theme.Px(28), (int)((double)LargeChange / range * (Height - 6)));
            h = Math.Min(Height - 6, h);
            int maxVal = Math.Max(1, Maximum - LargeChange + 1 - Minimum);
            int track = Math.Max(1, Height - 6 - h);
            int y = 3 + (int)((double)(val - Minimum) / maxVal * track);
            return new Rectangle(Theme.Px(2), y, Math.Max(4, Width - Theme.Px(4)), h);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Rectangle tr = ThumbRect();
            if (tr.Contains(e.Location)) { dragging = true; dragY = e.Y; dragStartVal = val; Capture = true; }
            else
            {
                int range = Math.Max(1, Maximum - Minimum + 1);
                int maxVal = Math.Max(0, Maximum - LargeChange + 1);
                Value = Minimum + (int)((double)e.Y / Math.Max(1, Height) * range);
                if (Value > maxVal) Value = maxVal;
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
        protected override void OnMouseUp(MouseEventArgs e) { dragging = false; Capture = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(TrackColor);
            if (Maximum <= LargeChange) return;
            Rectangle tr = ThumbRect();
            Color c = dragging ? Theme.Accent : (hover ? Theme.Muted : Color.FromArgb(66, 74, 92));
            Theme.FillRound(g, tr, tr.Width / 2, c, null);
        }
    }
}

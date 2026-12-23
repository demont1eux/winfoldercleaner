using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    public class ScoreGauge : Control
    {
        public int Score;
        public string LabelText = "Saúde do PC";
        public string GradeText = "—";

        public ScoreGauge()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);

            Rectangle card = new Rectangle(0, 0, Width - 1, Height - 1);
            Theme.FillRound(g, card, Theme.RadiusCard, Theme.Panel, Theme.Border);

            int pad = Theme.Px(14);
            int sz = Math.Min(Width - pad * 2, Height - Theme.Px(48));
            if (sz < 40) return;
            Rectangle arc = new Rectangle((Width - sz) / 2, Theme.Px(10), sz, sz);

            Color col = Score >= 85 ? Theme.Green : (Score >= 65 ? Theme.Amber : Theme.Red);
            float thick = Math.Max(6f, sz * 0.11f);
            RectangleF arcf = new RectangleF(arc.X + thick / 2f, arc.Y + thick / 2f, arc.Width - thick, arc.Height - thick);

            using (Pen bgPen = new Pen(Theme.Blend(Theme.Text, 18, Theme.Panel), thick) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (Pen fgPen = new Pen(col, thick) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawArc(bgPen, arcf, 135f, 270f);
                float sweep = 270f * Math.Max(0, Math.Min(100, Score)) / 100f;
                if (sweep > 0.5f) g.DrawArc(fgPen, arcf, 135f, sweep);
            }

            Rectangle numRect = new Rectangle(arc.X, arc.Y + Theme.Px(2), arc.Width, (int)(arc.Height * 0.84f));
            Theme.Draw(g, Score.ToString(), Theme.Display(21f), col, numRect, StringAlignment.Center, StringAlignment.Center);
            int gradeY = Math.Min(Height - Theme.Px(38), arc.Bottom - Theme.Px(14));
            Theme.Draw(g, GradeText, Theme.FSU(9.6f), Theme.Text, new Rectangle(pad, gradeY, Width - pad * 2, Theme.Px(18)), StringAlignment.Center, StringAlignment.Center);
            Theme.Draw(g, LabelText, Theme.F(8.4f, FontStyle.Regular), Theme.Muted, new Rectangle(pad, Math.Min(Height - Theme.Px(20), gradeY + Theme.Px(18)), Width - pad * 2, Theme.Px(18)), StringAlignment.Center, StringAlignment.Center);
        }
    }

    public class SparkChart : Control
    {
        public string Title = "";
        public string RightText = "";
        public Color LineColor = Theme.Accent;
        public double MaxValue = 100.0;
        readonly List<double> values = new List<double>();

        public SparkChart()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
        }

        public void SetData(IEnumerable<double> data)
        {
            values.Clear();
            if (data != null) values.AddRange(data);
            Invalidate();
        }

        public void Push(double val, int maxPoints)
        {
            values.Add(val);
            while (values.Count > maxPoints) values.RemoveAt(0);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);

            Theme.FillRound(g, new Rectangle(0, 0, Width - 1, Height - 1), Theme.RadiusCard, Theme.Panel, Theme.Border);

            int pad = Theme.Px(14);
            Theme.Draw(g, Title, Theme.FSU(9.4f), Theme.Text, new Rectangle(pad, Theme.Px(10), Width * 60 / 100, Theme.Px(20)), StringAlignment.Near, StringAlignment.Center);
            Theme.Draw(g, RightText, Theme.FSU(9.4f), LineColor, new Rectangle(Width * 55 / 100, Theme.Px(10), Width * 45 / 100 - pad, Theme.Px(20)), StringAlignment.Far, StringAlignment.Center);

            Rectangle plot = new Rectangle(pad, Theme.Px(36), Math.Max(20, Width - pad * 2), Math.Max(20, Height - Theme.Px(48)));
            using (Pen grid = new Pen(Theme.Blend(Theme.Text, 16, Theme.Panel), 1f))
            {
                g.DrawLine(grid, plot.Left, plot.Top, plot.Right, plot.Top);
                g.DrawLine(grid, plot.Left, plot.Top + plot.Height / 2, plot.Right, plot.Top + plot.Height / 2);
                g.DrawLine(grid, plot.Left, plot.Bottom, plot.Right, plot.Bottom);
            }

            if (values.Count < 2)
            {
                Theme.Draw(g, "Aguardando amostras…", Theme.F(8.6f, FontStyle.Regular), Theme.Muted, plot, StringAlignment.Center, StringAlignment.Center);
                return;
            }
            double max = MaxValue > 0 ? MaxValue : 100.0;
            PointF[] pts = new PointF[values.Count];
            for (int i = 0; i < values.Count; i++)
            {
                float x = plot.Left + (float)i / (values.Count - 1) * plot.Width;
                double clamped = Math.Max(0, Math.Min(max, values[i]));
                float y = plot.Bottom - (float)(clamped / max) * plot.Height;
                pts[i] = new PointF(x, y);
            }

            PointF[] area = new PointF[pts.Length + 2];
            area[0] = new PointF(pts[0].X, plot.Bottom);
            Array.Copy(pts, 0, area, 1, pts.Length);
            area[area.Length - 1] = new PointF(pts[pts.Length - 1].X, plot.Bottom);

            using (SolidBrush br = new SolidBrush(Theme.Blend(LineColor, 34, Theme.Panel))) g.FillPolygon(br, area);
            using (Pen pen = new Pen(LineColor, 2f) { LineJoin = LineJoin.Round }) g.DrawLines(pen, pts);
            PointF lastPt = pts[pts.Length - 1];
            int dr = Theme.Px(3);
            using (SolidBrush dotBr = new SolidBrush(LineColor)) g.FillEllipse(dotBr, lastPt.X - dr, lastPt.Y - dr, dr * 2, dr * 2);
        }
    }
}

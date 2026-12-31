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
    // ------------------------------------------------------------------ biblioteca de ícones vetoriais (grade 24x24, traço 2, pontas arredondadas)
    public static class Ico
    {
        public const int Back = 1, Folder = 2, Sort = 3, Refresh = 4, Export = 5, Trash = 6, Chevron = 7, Shield = 8, Sparkle = 9, Enter = 10,
            Search = 11, Close = 12, External = 13, Pencil = 14, CheckAll = 15, Plus = 16, Up = 17, FolderMinus = 18, ShieldOff = 19,
            Power = 20, Monitor = 21, Chip = 22, Activity = 23, Check = 24,
            Sliders = 25, Gauge = 26, History = 27, Layers = 28, Crosshair = 29;

        static PointF[] P(params float[] v)
        {
            PointF[] r = new PointF[v.Length / 2];
            for (int i = 0; i < r.Length; i++) r[i] = new PointF(v[i * 2], v[i * 2 + 1]);
            return r;
        }
        static GraphicsPath ShieldPath()
        {
            GraphicsPath sp = new GraphicsPath();
            sp.AddLine(12f, 2.5f, 19.5f, 5.5f);
            sp.AddBezier(19.5f, 5.5f, 19.5f, 14f, 16.5f, 18.8f, 12f, 21.5f);
            sp.AddBezier(12f, 21.5f, 7.5f, 18.8f, 4.5f, 14f, 4.5f, 5.5f);
            sp.CloseFigure();
            return sp;
        }
        static void Star(Graphics g, Pen p, float cx, float cy, float r)
        {
            float k = r * 0.28f;
            g.DrawPolygon(p, P(cx, cy - r, cx + k, cy - k, cx + r, cy, cx + k, cy + k, cx, cy + r, cx - k, cy + k, cx - r, cy, cx - k, cy - k));
        }

        public static void Draw(Graphics g, int id, Rectangle rc, Color c)
        {
            if (rc.Width <= 0 || rc.Height <= 0) return;
            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TranslateTransform(rc.X, rc.Y); g.ScaleTransform(rc.Width / 24f, rc.Height / 24f);
            using (Pen p = new Pen(c, 2f))
            using (SolidBrush soft = new SolidBrush(Color.FromArgb(46, c)))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                switch (id)
                {
                    case Back: g.DrawLine(p, 19, 12, 5, 12); g.DrawLines(p, P(12, 19, 5, 12, 12, 5)); break;
                    case Up: g.DrawLine(p, 12, 19, 12, 5); g.DrawLines(p, P(5, 12, 12, 5, 19, 12)); break;
                    case Enter: g.DrawLine(p, 5, 12, 19, 12); g.DrawLines(p, P(12, 5, 19, 12, 12, 19)); break;
                    case Chevron: g.DrawLines(p, P(6, 9, 12, 15, 18, 9)); break;
                    case Folder:
                        { PointF[] f = P(3, 6, 9, 6, 11.5f, 9, 21, 9, 21, 19, 3, 19); g.FillPolygon(soft, f); g.DrawPolygon(p, f); }
                        break;
                    case FolderMinus:
                        { PointF[] f = P(3, 6, 9, 6, 11.5f, 9, 21, 9, 21, 19, 3, 19); g.DrawPolygon(p, f); g.DrawLine(p, 9, 14, 15, 14); }
                        break;
                    case Sort:
                        g.DrawLine(p, 7, 4, 7, 20); g.DrawLines(p, P(3, 16, 7, 20, 11, 16));
                        g.DrawLine(p, 17, 20, 17, 4); g.DrawLines(p, P(13, 8, 17, 4, 21, 8));
                        break;
                    case Refresh:
                        g.DrawArc(p, 3, 3, 18, 18, 0, 270);
                        g.DrawBezier(p, 12, 3, 14.5f, 3, 17, 4, 18.7f, 5.7f); g.DrawLine(p, 18.7f, 5.7f, 21, 8);
                        g.DrawLines(p, P(21, 3, 21, 8, 16, 8));
                        break;
                    case Export:
                        g.DrawLines(p, P(3, 15, 3, 21, 21, 21, 21, 15)); g.DrawLines(p, P(7, 10, 12, 15, 17, 10)); g.DrawLine(p, 12, 15, 12, 3);
                        break;
                    case Trash:
                        g.DrawLine(p, 3, 6, 21, 6);
                        g.DrawLines(p, P(5, 6, 5, 20, 6, 21, 18, 21, 19, 20, 19, 6));
                        g.DrawLines(p, P(8, 6, 8, 4, 9, 3, 15, 3, 16, 4, 16, 6));
                        g.DrawLine(p, 10, 11, 10, 17); g.DrawLine(p, 14, 11, 14, 17);
                        break;
                    case Shield:
                        using (GraphicsPath sp = ShieldPath()) { g.FillPath(soft, sp); g.DrawPath(p, sp); }
                        g.DrawLines(p, P(9, 12, 11.2f, 14.2f, 15, 9.8f));
                        break;
                    case ShieldOff:
                        using (GraphicsPath sp = ShieldPath()) g.DrawPath(p, sp);
                        g.DrawLine(p, 9.5f, 9.5f, 14.5f, 14.5f); g.DrawLine(p, 14.5f, 9.5f, 9.5f, 14.5f);
                        break;
                    case Sparkle: Star(g, p, 10, 13, 8); Star(g, p, 19, 5, 3); break;
                    case Search: g.DrawEllipse(p, 3, 3, 14, 14); g.DrawLine(p, 15.5f, 15.5f, 21, 21); break;
                    case Close: g.DrawLine(p, 6, 6, 18, 18); g.DrawLine(p, 18, 6, 6, 18); break;
                    case Plus: g.DrawLine(p, 12, 5, 12, 19); g.DrawLine(p, 5, 12, 19, 12); break;
                    case Check: g.DrawLines(p, P(5, 12.5f, 10, 17.5f, 19, 7)); break;
                    case External:
                        g.DrawLines(p, P(15, 3, 21, 3, 21, 9)); g.DrawLine(p, 10, 14, 21, 3);
                        g.DrawLines(p, P(11, 6, 5, 6, 4, 7, 4, 20, 5, 21, 17, 21, 18, 20, 18, 13));
                        break;
                    case Pencil:
                        g.DrawPolygon(p, P(17, 3, 21, 7, 8, 20, 3, 21, 4, 16)); g.DrawLine(p, 14, 6, 18, 10);
                        break;
                    case CheckAll:
                        using (GraphicsPath rp = Theme.Round(new Rectangle(3, 3, 18, 18), 4)) g.DrawPath(p, rp);
                        g.DrawLines(p, P(8, 12, 11, 15, 16, 9));
                        break;
                    case Power: g.DrawArc(p, 3, 4, 18, 18, -60, 300); g.DrawLine(p, 12, 2, 12, 12); break;
                    case Monitor:
                        using (GraphicsPath rp = Theme.Round(new Rectangle(2, 3, 20, 14), 3)) g.DrawPath(p, rp);
                        g.DrawLine(p, 8, 21, 16, 21); g.DrawLine(p, 12, 17, 12, 21);
                        break;
                    case Chip:
                        using (GraphicsPath rp = Theme.Round(new Rectangle(6, 6, 12, 12), 2)) g.DrawPath(p, rp);
                        g.DrawLine(p, 9, 2, 9, 6); g.DrawLine(p, 15, 2, 15, 6); g.DrawLine(p, 9, 18, 9, 22); g.DrawLine(p, 15, 18, 15, 22);
                        g.DrawLine(p, 2, 9, 6, 9); g.DrawLine(p, 2, 15, 6, 15); g.DrawLine(p, 18, 9, 22, 9); g.DrawLine(p, 18, 15, 22, 15);
                        break;
                    case Activity: g.DrawLines(p, P(22, 12, 18, 12, 15, 21, 9, 3, 6, 12, 2, 12)); break;
                    case Sliders:
                        g.DrawLine(p, 4, 6, 20, 6); g.DrawLine(p, 4, 12, 20, 12); g.DrawLine(p, 4, 18, 20, 18);
                        g.FillEllipse(soft, 7, 3.5f, 5, 5); g.DrawEllipse(p, 7, 3.5f, 5, 5);
                        g.FillEllipse(soft, 13, 9.5f, 5, 5); g.DrawEllipse(p, 13, 9.5f, 5, 5);
                        g.FillEllipse(soft, 6, 15.5f, 5, 5); g.DrawEllipse(p, 6, 15.5f, 5, 5);
                        break;
                    case Gauge:
                        g.DrawArc(p, 3, 4, 18, 18, 150, 240);
                        g.DrawLine(p, 12, 13, 16.5f, 8.5f);
                        g.FillEllipse(soft, 10, 11, 4, 4); g.DrawEllipse(p, 10, 11, 4, 4);
                        break;
                    case History:
                        g.DrawArc(p, 4, 4, 16, 16, 45, 290);
                        g.DrawLines(p, P(4, 4, 4, 9, 9, 9));
                        g.DrawLines(p, P(12, 8, 12, 12.5f, 15.5f, 14.5f));
                        break;
                    case Layers:
                        g.DrawPolygon(p, P(12, 3, 21, 7.5f, 12, 12, 3, 7.5f));
                        g.DrawLines(p, P(3, 12, 12, 16.5f, 21, 12));
                        g.DrawLines(p, P(3, 16.5f, 12, 21, 21, 16.5f));
                        break;
                    case Crosshair:
                        g.DrawEllipse(p, 5, 5, 14, 14);
                        g.DrawLine(p, 12, 2, 12, 6);
                        g.DrawLine(p, 12, 18, 12, 22);
                        g.DrawLine(p, 2, 12, 6, 12);
                        g.DrawLine(p, 18, 12, 22, 12);
                        g.FillEllipse(soft, 10, 10, 4, 4);
                        break;
                }
            }
            g.Restore(st);
        }
    }
}

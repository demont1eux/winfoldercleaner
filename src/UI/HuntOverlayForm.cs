using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Moldura visual flutuante que contorna a janela alvo em tempo real durante o Modo Caça.
    // Usa WS_EX_TRANSPARENT | WS_EX_NOACTIVATE para nunca roubar foco nem atrapalhar o WindowFromPoint.
    class HuntHighlightForm : Form
    {
        Color borderColor = Theme.Accent;
        string badgeText = "";

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // WS_EX_LAYERED (0x80000) | WS_EX_TRANSPARENT (0x20) | WS_EX_TOOLWINDOW (0x80) | WS_EX_NOACTIVATE (0x08000000)
                cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        public HuntHighlightForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ShowInTaskbar = false;
            BackColor = Color.Magenta;
            TransparencyKey = Color.Magenta;
            DoubleBuffered = true;
        }

        public void ShowTarget(Rectangle bounds, string label, bool blocked)
        {
            if (bounds.Width < 24 || bounds.Height < 24) { if (Visible) Hide(); return; }
            borderColor = blocked ? Theme.Red : Theme.Accent;
            badgeText = label ?? "";
            Bounds = bounds;
            if (!Visible) Show();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Color.Magenta);

            int t = 4;
            Rectangle outer = new Rectangle(t / 2, t / 2, Math.Max(4, Width - t), Math.Max(4, Height - t));
            using (Pen outerDark = new Pen(Color.FromArgb(180, 0, 0, 0), t + 2))
                g.DrawRectangle(outerDark, outer);
            using (Pen p = new Pen(borderColor, t))
                g.DrawRectangle(p, outer);

            // Cantoneiras de mira
            int arm = Math.Min(28, Math.Min(Width, Height) / 4);
            using (Pen cp = new Pen(Color.White, 2f))
            {
                g.DrawLine(cp, 2, 2, 2 + arm, 2); g.DrawLine(cp, 2, 2, 2, 2 + arm);
                g.DrawLine(cp, Width - 3, 2, Width - 3 - arm, 2); g.DrawLine(cp, Width - 3, 2, Width - 3, 2 + arm);
                g.DrawLine(cp, 2, Height - 3, 2 + arm, Height - 3); g.DrawLine(cp, 2, Height - 3, 2, Height - 3 - arm);
                g.DrawLine(cp, Width - 3, Height - 3, Width - 3 - arm, Height - 3); g.DrawLine(cp, Width - 3, Height - 3, Width - 3, Height - 3 - arm);
            }

            if (badgeText != "")
            {
                Font f = Theme.FSU(8.8f);
                SizeF sz = g.MeasureString(badgeText, f);
                int bw = Math.Min(Width - 16, (int)Math.Ceiling(sz.Width) + 20);
                int bh = 26;
                Rectangle br = new Rectangle(8, 8, Math.Max(60, bw), bh);
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(235, 16, 22, 32))) g.FillRectangle(bg, br);
                using (Pen bp = new Pen(borderColor, 1.5f)) g.DrawRectangle(bp, br);
                Theme.DrawTrim(g, badgeText, f, Color.White, new Rectangle(br.X + 8, br.Y, br.Width - 16, br.Height), StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisCharacter);
            }
        }
    }

    // Janela compacta flutuante do Modo Caça: arraste a mira até uma janela (com destaque visual em tempo real)
    // ou solte um atalho (.lnk/.exe). Esc ou botão direito cancelam imediatamente.
    public class HuntOverlayForm : Form
    {
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);

        readonly IList<InstalledProgram> installed;
        readonly Label lblLive = new Label();
        readonly PictureBox picLive = new PictureBox();
        readonly Control targetBox;
        readonly HuntHighlightForm highlight = new HuntHighlightForm();
        Cursor crossCursor;
        IntPtr crossIconHandle = IntPtr.Zero;
        bool dragging;
        public HuntTarget Result;

        public HuntOverlayForm(IList<InstalledProgram> programs)
        {
            installed = programs;
            Text = "Modo Caça";
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ShowInTaskbar = false;
            KeyPreview = true;
            AllowDrop = true;
            BackColor = Theme.Panel;
            ForeColor = Theme.Text;
            Font = Theme.F(9.3f, FontStyle.Regular);
            ClientSize = new Size(Theme.Px(360), Theme.Px(206));

            crossCursor = BuildCrosshairCursor(out crossIconHandle);

            Label title = new Label();
            title.Text = "Arraste a mira sobre qualquer janela";
            title.Font = Theme.FSU(10.5f);
            title.ForeColor = Theme.Text;
            title.BackColor = Theme.Panel;
            title.SetBounds(Theme.Px(18), Theme.Px(14), Theme.Px(324), Theme.Px(22));
            Controls.Add(title);

            Label sub = new Label();
            sub.Text = "A janela alvo ficará destacada. Ou solte um atalho (.lnk / .exe) aqui. Esc cancela.";
            sub.Font = Theme.F(8.4f, FontStyle.Regular);
            sub.ForeColor = Theme.Muted;
            sub.BackColor = Theme.Panel;
            sub.SetBounds(Theme.Px(18), Theme.Px(38), Theme.Px(324), Theme.Px(32));
            Controls.Add(sub);

            targetBox = new BufferedPanel { BackColor = Theme.Panel };
            targetBox.SetBounds(Theme.Px(142), Theme.Px(76), Theme.Px(76), Theme.Px(76));
            targetBox.Cursor = crossCursor ?? Cursors.Cross;
            targetBox.Paint += delegate(object s, PaintEventArgs pe)
            {
                Graphics g = pe.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Theme.Panel);
                Rectangle r = new Rectangle(2, 2, targetBox.Width - 5, targetBox.Height - 5);
                Theme.FillRound(g, r, Theme.RadiusCard, Theme.Blend(Theme.Accent, dragging ? 55 : 22, Theme.Panel), Theme.Accent);
                int isz = Theme.Px(36);
                Ico.Draw(g, Ico.Crosshair, new Rectangle((targetBox.Width - isz) / 2, (targetBox.Height - isz) / 2, isz, isz), dragging ? Theme.Text : Theme.Accent);
            };
            targetBox.MouseDown += OnTargetDown;
            targetBox.MouseMove += OnTargetMove;
            targetBox.MouseUp += OnTargetUp;
            Controls.Add(targetBox);

            picLive.BackColor = Theme.Panel;
            picLive.SizeMode = PictureBoxSizeMode.Zoom;
            picLive.SetBounds(Theme.Px(18), Theme.Px(164), Theme.Px(24), Theme.Px(24));
            picLive.Visible = false;
            Controls.Add(picLive);

            lblLive.Text = "Segure a mira e arraste até o programa...";
            lblLive.Font = Theme.F(8.8f, FontStyle.Regular);
            lblLive.ForeColor = Theme.Accent;
            lblLive.BackColor = Theme.Panel;
            lblLive.TextAlign = ContentAlignment.MiddleLeft;
            lblLive.AutoEllipsis = true;
            lblLive.SetBounds(Theme.Px(18), Theme.Px(164), Theme.Px(324), Theme.Px(24));
            Controls.Add(lblLive);

            KeyDown += delegate(object s, KeyEventArgs ke)
            {
                if (ke.KeyCode == Keys.Escape) CancelHunt();
            };
            FormClosed += delegate
            {
                try { highlight.Hide(); highlight.Dispose(); } catch { }
                if (crossCursor != null) { try { crossCursor.Dispose(); } catch { } crossCursor = null; }
                if (crossIconHandle != IntPtr.Zero) { try { DestroyIcon(crossIconHandle); } catch { } crossIconHandle = IntPtr.Zero; }
            };

            DragEnter += delegate(object s, DragEventArgs de)
            {
                if (de.Data.GetDataPresent(DataFormats.FileDrop)) de.Effect = DragDropEffects.Link;
            };
            DragDrop += delegate(object s, DragEventArgs de)
            {
                string[] files = de.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0)
                {
                    Result = HuntEngine.InspectFileOrShortcut(files[0], installed);
                    DialogResult = DialogResult.OK;
                    Close();
                }
            };

            HandleCreated += delegate { Theme.DarkTitle(this); };
        }

        static Cursor BuildCrosshairCursor(out IntPtr hIcon)
        {
            hIcon = IntPtr.Zero;
            try
            {
                using (Bitmap bmp = new Bitmap(32, 32))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    Color acc = Theme.Accent;
                    using (Pen dark = new Pen(Color.FromArgb(230, 0, 0, 0), 4f))
                    using (Pen light = new Pen(acc, 2f))
                    {
                        g.DrawEllipse(dark, 6, 6, 20, 20);
                        g.DrawLine(dark, 16, 1, 16, 9);
                        g.DrawLine(dark, 16, 23, 16, 31);
                        g.DrawLine(dark, 1, 16, 9, 16);
                        g.DrawLine(dark, 23, 16, 31, 16);

                        g.DrawEllipse(light, 6, 6, 20, 20);
                        g.DrawLine(light, 16, 1, 16, 9);
                        g.DrawLine(light, 16, 23, 16, 31);
                        g.DrawLine(light, 1, 16, 9, 16);
                        g.DrawLine(light, 23, 16, 31, 16);
                    }
                    using (SolidBrush dot = new SolidBrush(Color.White)) g.FillEllipse(dot, 14, 14, 4, 4);
                    hIcon = bmp.GetHicon();
                    return new Cursor(hIcon);
                }
            }
            catch { return Cursors.Cross; }
        }

        void CancelHunt()
        {
            dragging = false;
            targetBox.Capture = false;
            Cursor.Current = Cursors.Default;
            try { highlight.Hide(); } catch { }
            DialogResult = DialogResult.Cancel;
            Close();
        }

        void OnTargetDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { CancelHunt(); return; }
            if (e.Button != MouseButtons.Left) return;
            dragging = true;
            targetBox.Capture = true;
            Cursor.Current = crossCursor ?? Cursors.Cross;
            targetBox.Invalidate();
        }

        void OnTargetMove(object sender, MouseEventArgs e)
        {
            if (!dragging) return;
            Point pt = Cursor.Position;
            HuntTarget probe = HuntEngine.InspectPoint(pt, null);

            if (probe.WindowHandle == Handle || probe.WindowHandle == highlight.Handle)
            {
                highlight.Hide();
                picLive.Visible = false;
                lblLive.SetBounds(Theme.Px(18), Theme.Px(164), Theme.Px(324), Theme.Px(24));
                lblLive.ForeColor = Theme.Muted;
                lblLive.Text = "Arraste para fora desta janela...";
                return;
            }

            if (probe.IsTrayOrTaskbar)
            {
                highlight.ShowTarget(probe.WindowBounds, "Barra/bandeja do Windows", true);
                picLive.Visible = false;
                lblLive.SetBounds(Theme.Px(18), Theme.Px(164), Theme.Px(324), Theme.Px(24));
                lblLive.ForeColor = Theme.Amber;
                lblLive.Text = "Barra/bandeja — use Processos / Inicialização";
                return;
            }

            string badge = probe.ProcessName != ""
                ? probe.ProcessName + (probe.Pid > 0 ? "  ·  PID " + probe.Pid : "") + (probe.IsBlocked ? "  [Protegido]" : "")
                : "Janela";
            highlight.ShowTarget(probe.WindowBounds, badge, probe.IsBlocked);

            Bitmap ic = !string.IsNullOrEmpty(probe.ExePath) ? IconCache.Get(probe.ExePath, false) : null;
            if (ic != null)
            {
                picLive.Image = ic;
                picLive.Visible = true;
                lblLive.SetBounds(Theme.Px(48), Theme.Px(164), Theme.Px(294), Theme.Px(24));
            }
            else
            {
                picLive.Visible = false;
                lblLive.SetBounds(Theme.Px(18), Theme.Px(164), Theme.Px(324), Theme.Px(24));
            }

            lblLive.ForeColor = probe.IsBlocked ? Theme.Amber : Theme.Accent;
            if (probe.ProcessName != "")
                lblLive.Text = probe.ProcessName + (probe.WindowTitle != "" ? " — " + probe.WindowTitle : "");
            else
                lblLive.Text = "Apontando...";
        }

        void OnTargetUp(object sender, MouseEventArgs e)
        {
            if (!dragging) return;
            dragging = false;
            targetBox.Capture = false;
            Cursor.Current = Cursors.Default;
            try { highlight.Hide(); } catch { }
            targetBox.Invalidate();

            Point pt = Cursor.Position;
            HuntTarget final = HuntEngine.InspectPoint(pt, installed);
            if (final.WindowHandle == Handle || final.WindowHandle == highlight.Handle)
            {
                DialogResult = DialogResult.Cancel;
                Close();
                return;
            }
            Result = final;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Grade visual de temas: desenha miniaturas reais de cada paleta (incluindo "Padrão" e "AMOLED")
    public class ThemeGallery : Control
    {
        public event Action<ThemeMode> Picked;
        int hover = -1;
        readonly List<Rectangle> rects = new List<Rectangle>();

        struct Item { public ThemeMode Mode; public string Title, Sub; public Color Bg, Panel, Text, Accent; }
        static readonly Item[] Entries = {
            new Item { Mode = ThemeMode.Padrao,  Title = "Padrão",     Sub = "Azul-noite",       Bg = Color.FromArgb(11, 13, 18),   Panel = Color.FromArgb(19, 22, 30),   Text = Color.FromArgb(238, 241, 246), Accent = Color.FromArgb(66, 165, 232) },
            new Item { Mode = ThemeMode.Branco,  Title = "Branco",     Sub = "Tema claro",       Bg = Color.FromArgb(243, 246, 250), Panel = Color.FromArgb(255, 255, 255), Text = Color.FromArgb(15, 23, 42),    Accent = Color.FromArgb(2, 132, 199) },
            new Item { Mode = ThemeMode.Preto,   Title = "Preto",      Sub = "Escuro neutro",    Bg = Color.FromArgb(9, 9, 11),     Panel = Color.FromArgb(17, 17, 20),   Text = Color.FromArgb(244, 244, 245), Accent = Color.FromArgb(14, 165, 233) },
            new Item { Mode = ThemeMode.Amoled,  Title = "AMOLED",     Sub = "Preto #000000",    Bg = Color.FromArgb(0, 0, 0),      Panel = Color.FromArgb(10, 10, 13),   Text = Color.FromArgb(255, 255, 255), Accent = Color.FromArgb(14, 165, 233) },
            new Item { Mode = ThemeMode.Grafite, Title = "Grafite",    Sub = "Cinza fosco",      Bg = Color.FromArgb(24, 25, 28),   Panel = Color.FromArgb(32, 33, 37),   Text = Color.FromArgb(233, 234, 238), Accent = Color.FromArgb(14, 165, 233) },
            new Item { Mode = ThemeMode.Oceano,  Title = "Oceano",     Sub = "Azul profundo",    Bg = Color.FromArgb(6, 16, 28),    Panel = Color.FromArgb(10, 25, 42),   Text = Color.FromArgb(226, 240, 252), Accent = Color.FromArgb(34, 211, 238) },
            new Item { Mode = ThemeMode.Nord,    Title = "Nord",       Sub = "Ártico suave",     Bg = Color.FromArgb(36, 41, 51),   Panel = Color.FromArgb(46, 52, 64),   Text = Color.FromArgb(236, 239, 244), Accent = Color.FromArgb(136, 192, 208) },
            new Item { Mode = ThemeMode.Auto,    Title = "Automático", Sub = "Segue o Windows",  Bg = Color.FromArgb(28, 32, 42),   Panel = Color.FromArgb(235, 240, 246),Text = Color.FromArgb(236, 239, 244), Accent = Color.FromArgb(66, 165, 232) }
        };

        public ThemeGallery()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        int Hit(Point p) { for (int i = 0; i < rects.Count; i++) if (rects[i].Contains(p)) return i; return -1; }
        protected override void OnMouseMove(MouseEventArgs e) { int h = Hit(e.Location); if (h != hover) { hover = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { int h = Hit(e.Location); if (h >= 0 && Picked != null) Picked(Entries[h].Mode); base.OnMouseDown(e); }

        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            rects.Clear();
            int w = Width - 1, h = Height - 1, gap = Theme.Px(10);
            int cols = w < Theme.Px(560) ? 2 : 4, rows = (Entries.Length + cols - 1) / cols;
            int cw = Math.Max(80, (w - gap * (cols - 1)) / cols);
            int ch = Math.Max(Theme.Px(68), (h - gap * (rows - 1)) / rows);

            for (int i = 0; i < Entries.Length; i++)
            {
                Item it = Entries[i];
                int col = i % cols, row = i / cols;
                int x = col * (cw + gap), y = row * (ch + gap);
                int w0 = col == cols - 1 ? Math.Max(60, w - x) : cw;
                Rectangle r = new Rectangle(x, y, w0, ch);
                rects.Add(r);

                bool on = Theme.CurrentMode == it.Mode;
                bool hov = hover == i;
                Theme.FillRound(g, r, Theme.RadiusCard, on ? Theme.Blend(Theme.Accent, Theme.IsLight ? 20 : 24, Theme.Panel) : (hov ? Theme.Panel2 : Theme.Panel), on ? Theme.Accent : (hov ? Theme.Muted : Theme.Border));

                // miniatura à esquerda
                int pw = Theme.Px(46), ph = Math.Max(Theme.Px(28), r.Height - Theme.Px(18));
                Rectangle pr = new Rectangle(r.X + Theme.Px(10), r.Y + (r.Height - ph) / 2, pw, ph);
                Theme.FillRound(g, pr, Theme.RadiusSmall, it.Bg, Theme.Blend(Theme.Text, 36, it.Bg));
                int sideW = Theme.Px(12);
                Theme.FillRound(g, new Rectangle(pr.X + Theme.Px(2), pr.Y + Theme.Px(2), sideW, ph - Theme.Px(4)), Theme.Px(2), it.Panel, null);
                Color dotC = on ? Theme.Accent : it.Accent;
                using (SolidBrush ab = new SolidBrush(dotC)) g.FillEllipse(ab, pr.X + sideW + Theme.Px(6), pr.Y + Theme.Px(6), Theme.Px(7), Theme.Px(7));
                using (SolidBrush lb = new SolidBrush(Theme.Alpha(it.Mode == ThemeMode.Auto ? Theme.Accent : it.Text, 140)))
                    g.FillRectangle(lb, pr.X + sideW + Theme.Px(6), pr.Y + Theme.Px(17), pw - sideW - Theme.Px(12), Theme.Px(3));

                int tx = pr.Right + Theme.Px(10), tw = Math.Max(20, r.Right - Theme.Px(8) - tx);
                Theme.DrawTrim(g, it.Title, Theme.FSU(9.3f), Theme.Text, new Rectangle(tx, r.Y + r.Height / 2 - Theme.Px(16), tw, Theme.Px(18)), StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisCharacter);
                Theme.DrawTrim(g, it.Sub, Theme.F(8.0f, FontStyle.Regular), on ? Theme.Accent : Theme.Muted, new Rectangle(tx, r.Y + r.Height / 2 + Theme.Px(1), tw, Theme.Px(16)), StringAlignment.Near, StringAlignment.Center, StringTrimming.EllipsisCharacter);
            }
        }
    }

    // Seletor visual das 9 cores prontas + cor personalizada escolhida pelo usuário
    public class AccentBar : Control
    {
        public event Action<AccentMode> Picked;
        int hover = -1;
        readonly List<Rectangle> rects = new List<Rectangle>();

        struct Swatch { public AccentMode Mode; public string Name; public Color Col; }
        static readonly Swatch[] Swatches = {
            new Swatch { Mode = AccentMode.Ciano,         Name = "Ciano",      Col = Color.FromArgb(66, 165, 232) },
            new Swatch { Mode = AccentMode.Azul,          Name = "Azul",       Col = Color.FromArgb(59, 130, 246) },
            new Swatch { Mode = AccentMode.Esmeralda,     Name = "Esmeralda",  Col = Color.FromArgb(16, 185, 129) },
            new Swatch { Mode = AccentMode.Roxo,          Name = "Roxo",       Col = Color.FromArgb(168, 85, 247) },
            new Swatch { Mode = AccentMode.Ambar,         Name = "Âmbar",      Col = Color.FromArgb(245, 158, 11) },
            new Swatch { Mode = AccentMode.Coral,         Name = "Coral",      Col = Color.FromArgb(239, 68, 68) },
            new Swatch { Mode = AccentMode.Rosa,          Name = "Rosa",       Col = Color.FromArgb(236, 72, 153) },
            new Swatch { Mode = AccentMode.Lima,          Name = "Lima",       Col = Color.FromArgb(132, 204, 22) },
            new Swatch { Mode = AccentMode.Laranja,       Name = "Laranja",    Col = Color.FromArgb(249, 115, 22) },
            new Swatch { Mode = AccentMode.Personalizada, Name = "Sua cor",    Col = Color.Empty }
        };

        static readonly ToolTip tt = new ToolTip();
        string lastTip = "";

        public AccentBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        int Hit(Point p) { for (int i = 0; i < rects.Count; i++) if (rects[i].Contains(p)) return i; return -1; }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = Hit(e.Location);
            if (h != hover) { hover = h; Invalidate(); }
            string tip = h >= 0 ? Swatches[h].Name : "";
            if (tip != lastTip) { lastTip = tip; try { tt.SetToolTip(this, tip); } catch { } }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { int h = Hit(e.Location); if (h >= 0 && Picked != null) Picked(Swatches[h].Mode); base.OnMouseDown(e); }

        protected override void OnPaint(PaintEventArgs pe)
        {
            Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            rects.Clear();
            int sz = Theme.Px(26), gap = Theme.Px(8), x = 0, y = (Height - sz) / 2;
            Color customCol;
            if (!Theme.TryParseHex(Theme.CustomAccentHex, out customCol)) customCol = Theme.Accent;

            for (int i = 0; i < Swatches.Length; i++)
            {
                Rectangle r = new Rectangle(x, y, sz, sz);
                rects.Add(r);
                Color col = Swatches[i].Mode == AccentMode.Personalizada ? customCol : Swatches[i].Col;
                bool on = Theme.CurrentAccent == Swatches[i].Mode;
                bool hov = hover == i;
                if (on || hov)
                {
                    using (Pen p = new Pen(on ? Theme.Text : Theme.Muted, 2f)) g.DrawEllipse(p, r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
                }
                Rectangle inner = new Rectangle(r.X + Theme.Px(4), r.Y + Theme.Px(4), r.Width - Theme.Px(8), r.Height - Theme.Px(8));
                using (SolidBrush b = new SolidBrush(col)) g.FillEllipse(b, inner);
                if (on)
                {
                    Color ck = Theme.OnColor(col);
                    using (Pen p = new Pen(ck, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                        g.DrawLines(p, new PointF[] { new PointF(inner.X + inner.Width * 0.25f, inner.Y + inner.Height * 0.54f), new PointF(inner.X + inner.Width * 0.44f, inner.Y + inner.Height * 0.72f), new PointF(inner.X + inner.Width * 0.76f, inner.Y + inner.Height * 0.30f) });
                }
                x += sz + gap;
            }
        }
    }

    // Aba Configurações: Temas + Cor personalizada (#RRGGBB / seletor), Inicialização com o Windows, Aba inicial, Atualizações e Dados.
    public class SettingsPage : ListPage
    {
        [DllImport("user32.dll")] static extern IntPtr BeginDeferWindowPos(int nNumWindows);
        [DllImport("user32.dll")] static extern IntPtr DeferWindowPos(IntPtr hWinPosInfo, IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")] static extern bool EndDeferWindowPos(IntPtr hWinPosInfo);
        const uint SWP_NOZORDER = 0x0004, SWP_NOSIZE = 0x0001, SWP_NOACTIVATE = 0x0010;

        class Spec { public Control C; public int X, Y, W, H, CurX, CurY; public bool FullWidth; }

        readonly BufferedPanel scrollPane = new BufferedPanel();
        readonly DarkScrollBar vsb = new DarkScrollBar { Dock = DockStyle.Right };
        readonly List<Spec> items = new List<Spec>();
        readonly ThemeGallery gallery = new ThemeGallery();
        readonly AccentBar accentBar = new AccentBar();
        readonly FlatBtn[] scaleBtns = new FlatBtn[3];
        readonly int[] StartTabs = { 15, 0, 1, 2, 17, 10, 8, 9 };
        readonly string[] StartTabNames = { "Início (Resumo)", "Pastas", "Scanner", "Limpeza", "Desinstalador", "Saúde & Diagnóstico", "Desempenho", "HUD" };

        DarkCheck ckAppAuto, ckMinAuto, ckHudAuto, ckAutoUpd, ckAtcSyncTheme, ckAtcSafeMode;
        DarkSelect cbStartTab;
        TextBox tbHex;
        FlatBtn btnPickColor, btnApplyHex, btnElevate, btnOpenData, btnClearLogs, btnResetDefaults, btnCheckUpd;
        FlatBtn btnAtcPrimary, btnAtcUpdate, btnAtcGitHub, btnAtcExport, btnAtcImport, btnAtcFolder;
        BufferedPanel atcCard;
        Label lblHexPrev, lblAtcStatus, lblAtcMeta;
        AutoTeskStatus lastAtcStatus;
        SmoothScroller smooth;
        int scrollY, contentH, lastScrollApplied;
        bool loadingUi, atcChecking;

        public Action ThemeChanged;
        public Action LanguageChanged;
        public Action OpenUpdatesRequested;
        readonly FlatBtn[] langBtns = new FlatBtn[3];

        public SettingsPage() : base("Configurações", "Aparência, temas, cor personalizada, inicialização com o Windows e preferências do programa")
        {
            Search.Visible = false; List.Visible = false; Detail.Visible = false; Chips.Visible = false;
            scrollPane.BackColor = Theme.Bg;
            vsb.Scroll += delegate { scrollY = vsb.Value; MoveControls(); };
            scrollPane.Controls.Add(vsb);
            scrollPane.MouseWheel += OnWheel;
            Controls.Add(scrollPane);

            btnCheckUpd = new FlatBtn("Verificar atualizações", 0, Ico.Refresh);
            btnCheckUpd.Click += delegate { if (OpenUpdatesRequested != null) OpenUpdatesRequested(); };
            AddHead(btnCheckUpd);

            BuildUi();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && smooth != null) { smooth.Dispose(); smooth = null; }
            base.Dispose(disposing);
        }

        void AddAt(Control c, int rx, int ry, int w, int h, bool fullWidth = false)
        {
            int sx = Theme.Px(rx), sy = Theme.Px(ry), sw = Theme.Px(w), sh = Theme.Px(h);
            c.SetBounds(sx, sy, sw, sh);
            c.MouseWheel += OnWheel;
            scrollPane.Controls.Add(c);
            items.Add(new Spec { C = c, X = sx, Y = sy, W = sw, H = sh, FullWidth = fullWidth });
        }

        void Section(ref int y, string title, string desc)
        {
            Label h = new Label { Text = title, ForeColor = Theme.Text, BackColor = Theme.Bg, Font = Theme.FSU(10.8f), AutoSize = false, UseMnemonic = false };
            AddAt(h, 0, y, 760, 22, true);
            y += 22;
            if (desc != "")
            {
                Label d = new Label { Text = desc, ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.6f, FontStyle.Regular), AutoSize = false, Tag = "muted", UseMnemonic = false };
                AddAt(d, 0, y, 760, 18, true);
                y += 19;
            }
            Panel line = new Panel { BackColor = Theme.Border, Tag = "border" };
            AddAt(line, 0, y + 2, 760, 1, true);
            y += 14;
        }

        void BuildUi()
        {
            int y = 4;
            Section(ref y, Lang.T("lang_section"), Lang.T("lang_desc"));
            AppLang[] langs = new AppLang[] { AppLang.En, AppLang.Pt, AppLang.Es };
            string[] lNames = new string[] { "English", "Português", "Español" };
            for (int i = 0; i < 3; i++)
            {
                AppLang lg = langs[i];
                FlatBtn lb = new FlatBtn(lNames[i], 3);
                lb.Click += delegate
                {
                    Lang.Set(lg, true);
                    SyncLangButtons();
                    Lang.TranslateTree(this);
                    if (LanguageChanged != null) LanguageChanged();
                    Toast(Lang.T("lang_changed") + ": " + Lang.DisplayName(lg), ToastKind.Success);
                };
                langBtns[i] = lb;
                AddAt(lb, i * 150, y, 140, 32);
            }
            y += 46;

            Section(ref y, "Temas e aparência", "Escolha o tema visual do programa ou defina qualquer cor de destaque personalizada.");

            gallery.Picked += delegate(ThemeMode m)
            {
                Theme.Apply(m, Theme.CurrentAccent, true);
                NotifyThemeChanged();
            };
            AddAt(gallery, 0, y, 760, 166, true);
            y += 180;

            Label la = new Label { Text = "Cor de destaque (escolha uma pronta ou qualquer cor personalizada):", ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.8f, FontStyle.Regular), Tag = "muted" };
            AddAt(la, 0, y, 760, 18, true);
            y += 22;

            accentBar.Picked += delegate(AccentMode a)
            {
                Theme.Apply(Theme.CurrentMode, a, true);
                NotifyThemeChanged();
            };
            AddAt(accentBar, 0, y, 360, 32);

            lblHexPrev = new Label { Text = "", BackColor = Theme.Bg, AutoSize = false };
            lblHexPrev.Paint += delegate(object s, PaintEventArgs pe)
            {
                pe.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                pe.Graphics.Clear(Theme.Bg);
                Theme.FillRound(pe.Graphics, new Rectangle(0, 0, lblHexPrev.Width - 1, lblHexPrev.Height - 1), Theme.RadiusSmall, Theme.Accent, Theme.Border);
            };
            AddAt(lblHexPrev, 366, y + 3, 26, 26);

            BufferedPanel hexBox = new BufferedPanel { BackColor = Theme.Bg };
            tbHex = new TextBox { BorderStyle = BorderStyle.None, BackColor = Theme.Panel2, ForeColor = Theme.Text, MaxLength = 7, Font = Theme.F(9.3f, FontStyle.Regular), Text = Theme.ColorToHex(Theme.Accent) };
            hexBox.Paint += delegate(object s, PaintEventArgs pe)
            {
                pe.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                pe.Graphics.Clear(Theme.Bg);
                Theme.FillRound(pe.Graphics, new Rectangle(0, 0, hexBox.Width - 1, hexBox.Height - 1), Theme.RadiusControl, Theme.Panel2, tbHex.Focused ? Theme.Accent : Theme.Border);
            };
            tbHex.GotFocus += delegate { hexBox.Invalidate(); };
            tbHex.LostFocus += delegate { hexBox.Invalidate(); };
            hexBox.Controls.Add(tbHex);
            hexBox.Resize += delegate { tbHex.SetBounds(Theme.Px(10), (hexBox.Height - tbHex.Height) / 2, Math.Max(20, hexBox.Width - Theme.Px(20)), tbHex.Height); };
            AddAt(hexBox, 400, y + 1, 96, 30);

            btnApplyHex = new FlatBtn("Aplicar HEX", 0, Ico.Check);
            btnApplyHex.Click += delegate { ApplyHexText(); };
            AddAt(btnApplyHex, 504, y, 120, 32);

            btnPickColor = new FlatBtn("Cor personalizada...", 1, Ico.Pencil);
            btnPickColor.Click += delegate { OpenColorPicker(); };
            AddAt(btnPickColor, 632, y, 176, 32);
            y += 44;

            Label ls = new Label { Text = "Tamanho do texto nas listas:", ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.8f, FontStyle.Regular), Tag = "muted" };
            AddAt(ls, 0, y + 6, 185, 20);
            float[] scales = { 1f, 1.12f, 1.25f };
            string[] sNames = { "Normal (100%)", "Grande (112%)", "Extra (125%)" };
            for (int i = 0; i < 3; i++)
            {
                float sc = scales[i];
                FlatBtn sb = new FlatBtn(sNames[i], 3);
                sb.Font = Theme.F(8.6f, FontStyle.Regular);
                sb.Click += delegate
                {
                    Theme.SetTextScale(sc);
                    NotifyThemeChanged();
                };
                scaleBtns[i] = sb;
                AddAt(sb, 192 + i * 144, y, 136, 32);
            }
            y += 50;

            Section(ref y, "Inicialização e comportamento", "Controle se o programa ou a HUD abrem junto com o Windows e qual aba aparece primeiro.");

            ckAppAuto = new DarkCheck { Text = "Iniciar o WinFolderCleaner automaticamente ao entrar no Windows", ForeColor = Theme.Text, BackColor = Theme.Bg };
            ckAppAuto.CheckedChanged += delegate
            {
                if (loadingUi) return;
                string err = AppPrefs.SetAppAutostart(ckAppAuto.Checked, ckMinAuto.Checked);
                if (err != null) { Info(this, err); SyncUi(); return; }
                ckMinAuto.Enabled = ckAppAuto.Checked;
                Toast(ckAppAuto.Checked ? "Programa configurado para iniciar com o Windows" : "Início automático do programa removido", ToastKind.Info);
            };
            AddAt(ckAppAuto, 0, y, 520, 26, true);
            y += 28;

            ckMinAuto = new DarkCheck { Text = "Abrir minimizado quando iniciar automaticamente com o Windows", ForeColor = Theme.Text, BackColor = Theme.Bg };
            ckMinAuto.CheckedChanged += delegate
            {
                if (loadingUi) return;
                AppPrefs.StartMinimized = ckMinAuto.Checked;
                AppPrefs.Save();
                if (ckAppAuto.Checked) AppPrefs.SetAppAutostart(true, ckMinAuto.Checked);
                Toast("Preferência de inicialização salva", ToastKind.Info);
            };
            AddAt(ckMinAuto, 20, y, 500, 26, true);
            y += 30;

            ckHudAuto = new DarkCheck { Text = "Iniciar a HUD de FPS e temperaturas automaticamente ao entrar no Windows", ForeColor = Theme.Text, BackColor = Theme.Bg };
            ckHudAuto.CheckedChanged += delegate
            {
                if (loadingUi) return;
                OverlayConfig c = OverlayConfig.Load();
                string err = HudHost.SetAutostart(ckHudAuto.Checked, c.RunElevated);
                if (err != null) { Info(this, err); SyncUi(); return; }
                c.AutoStart = ckHudAuto.Checked; c.Save();
                Toast(ckHudAuto.Checked ? "HUD configurada para iniciar com o Windows" : "Início automático da HUD removido", ToastKind.Info);
            };
            AddAt(ckHudAuto, 0, y, 560, 26, true);
            y += 36;

            Label lt = new Label { Text = "Aba inicial ao abrir o programa:", ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.F(8.8f, FontStyle.Regular), Tag = "muted" };
            AddAt(lt, 0, y + 6, 210, 20);
            cbStartTab = new DarkSelect();
            cbStartTab.Items.AddRange(StartTabNames);
            cbStartTab.SelectedIndexChanged += delegate
            {
                if (loadingUi || cbStartTab.SelectedIndex < 0) return;
                AppPrefs.StartTab = StartTabs[cbStartTab.SelectedIndex];
                AppPrefs.Save();
                Toast("Aba inicial definida para: " + StartTabNames[cbStartTab.SelectedIndex], ToastKind.Info);
            };
            AddAt(cbStartTab, 216, y, 220, 30);
            y += 48;

            Section(ref y, "AutoTeskClicker — Auto Clicker, Teclas & Macros", "Baixe, atualize e gerencie as configurações (JSON / AutoClickerPro.ini) direto pelo WinFolderCleaner.");

            atcCard = new BufferedPanel { BackColor = Theme.Panel, Tag = "panel" };
            atcCard.Paint += delegate(object s, PaintEventArgs pe)
            {
                Graphics g = pe.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Theme.Bg);
                Theme.FillRound(g, new Rectangle(0, 0, atcCard.Width - 1, atcCard.Height - 1), Theme.RadiusCard, Theme.Panel, Theme.Border);
                Color strip = lastAtcStatus != null && lastAtcStatus.Installed
                    ? (lastAtcStatus.HasUpdate ? Theme.Amber : Theme.Green)
                    : Theme.Accent;
                Theme.FillRound(g, new Rectangle(Theme.Px(3), Theme.Px(12), Theme.Px(3), Math.Max(10, atcCard.Height - Theme.Px(24))), Theme.Px(2), strip, null);
            };
            lblAtcStatus = new Label { Text = "AutoTeskClicker — verificando...", ForeColor = Theme.Text, BackColor = Theme.Panel, Font = Theme.FSU(10.0f), AutoSize = false, UseMnemonic = false };
            lblAtcStatus.SetBounds(Theme.Px(18), Theme.Px(12), Theme.Px(540), Theme.Px(22));
            atcCard.Controls.Add(lblAtcStatus);

            lblAtcMeta = new Label { Text = "Pasta integrada: %APPDATA%\\WinFolderCleaner\\AutoTeskClicker", ForeColor = Theme.Muted, BackColor = Theme.Panel, Font = Theme.F(8.4f, FontStyle.Regular), AutoSize = false, Tag = "muted", UseMnemonic = false };
            lblAtcMeta.SetBounds(Theme.Px(18), Theme.Px(34), Theme.Px(680), Theme.Px(20));
            atcCard.Controls.Add(lblAtcMeta);

            AddAt(atcCard, 0, y, 760, 64, true);
            y += 74;

            btnAtcPrimary = new FlatBtn("Baixar AutoTeskClicker", 1, Ico.Sparkle);
            btnAtcPrimary.Click += delegate { HandleAtcPrimaryAction(); };
            AddAt(btnAtcPrimary, 0, y, 224, 34);

            btnAtcUpdate = new FlatBtn("Atualizar / Verificar", 0, Ico.Refresh);
            btnAtcUpdate.Click += delegate { HandleAtcCheckOrUpdate(true); };
            AddAt(btnAtcUpdate, 234, y, 196, 34);

            btnAtcGitHub = new FlatBtn("Página no GitHub", 0, Ico.External);
            btnAtcGitHub.Click += delegate
            {
                try { Process.Start(AutoTeskBridge.GitHubUrl); }
                catch (Exception ex) { Info(this, ex.Message); }
            };
            AddAt(btnAtcGitHub, 440, y, 174, 34);
            y += 42;

            ckAtcSyncTheme = new DarkCheck { Text = "Sincronizar tema do AutoTeskClicker com o WinFolderCleaner", ForeColor = Theme.Text, BackColor = Theme.Bg };
            ckAtcSyncTheme.CheckedChanged += delegate
            {
                if (loadingUi) return;
                AutoTeskBridge.SetQuickOption("SyncThemeWithWinFolder", ckAtcSyncTheme.Checked);
                Toast(ckAtcSyncTheme.Checked ? "Sincronização de tema ativada" : "Sincronização de tema desativada", ToastKind.Info);
            };
            AddAt(ckAtcSyncTheme, 0, y, 540, 26, true);
            y += 26;

            ckAtcSafeMode = new DarkCheck { Text = "Pausar cliques sobre o AutoTeskClicker (Recomendado)", ForeColor = Theme.Text, BackColor = Theme.Bg };
            ckAtcSafeMode.CheckedChanged += delegate
            {
                if (loadingUi) return;
                AutoTeskBridge.SetQuickOption("PauseOverOwnWindow", ckAtcSafeMode.Checked);
                Toast(ckAtcSafeMode.Checked ? "Pausa sobre o app ativada (Recomendado)" : "Pausa sobre o app desativada", ToastKind.Info);
            };
            AddAt(ckAtcSafeMode, 0, y, 540, 26, true);
            y += 34;

            btnAtcExport = new FlatBtn("Exportar config (.json)", 0, Ico.Export);
            btnAtcExport.Click += delegate { ExportAtcConfig(); };
            AddAt(btnAtcExport, 0, y, 210, 34);

            btnAtcImport = new FlatBtn("Importar (.json / .ini)", 0, Ico.Refresh);
            btnAtcImport.Click += delegate { ImportAtcConfig(); };
            AddAt(btnAtcImport, 220, y, 210, 34);

            btnAtcFolder = new FlatBtn("Abrir pasta de config", 0, Ico.Folder);
            btnAtcFolder.Click += delegate
            {
                try { Directory.CreateDirectory(AutoTeskBridge.Dir()); Process.Start("explorer.exe", "\"" + AutoTeskBridge.Dir() + "\""); }
                catch (Exception ex) { Info(this, ex.Message); }
            };
            AddAt(btnAtcFolder, 440, y, 194, 34);
            y += 48;

            Section(ref y, "Atualizações, permissões e dados", "Verificação de novas versões no GitHub, permissão de administrador e arquivos locais.");

            ckAutoUpd = new DarkCheck { Text = "Verificar atualizações automaticamente ao abrir o programa", ForeColor = Theme.Text, BackColor = Theme.Bg };
            ckAutoUpd.CheckedChanged += delegate
            {
                if (loadingUi) return;
                Updater.SetAutoCheck(ckAutoUpd.Checked);
                Toast(ckAutoUpd.Checked ? "Verificação automática ativada" : "Verificação automática desativada", ToastKind.Info);
            };
            AddAt(ckAutoUpd, 0, y, 520, 26, true);
            y += 36;

            btnOpenData = new FlatBtn("Abrir pasta de configurações e logs", 0, Ico.Folder);
            btnOpenData.Click += delegate
            {
                try { Directory.CreateDirectory(AppPaths.Dir()); Process.Start("explorer.exe", "\"" + AppPaths.Dir() + "\""); }
                catch (Exception ex) { Info(this, ex.Message); }
            };
            AddAt(btnOpenData, 0, y, 268, 34);

            btnClearLogs = new FlatBtn("Limpar logs do programa", 0, Ico.Trash);
            btnClearLogs.Tip = "Apaga os arquivos de registro (app.log e erro.log) sem afetar suas preferências ou protegidos";
            btnClearLogs.Click += delegate { ClearProgramLogs(); };
            AddAt(btnClearLogs, 278, y, 224, 34);
            y += 42;

            bool elev = HwMonitor.IsElevated();
            btnElevate = new FlatBtn(elev ? "Executando como Administrador" : "Reiniciar como Administrador", elev ? 4 : 1, Ico.Shield);
            btnElevate.Enabled = !elev;
            btnElevate.Click += delegate
            {
                try
                {
                    Process.Start(new ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = true, Verb = "runas" });
                    Application.Exit();
                }
                catch { }
            };
            AddAt(btnElevate, 0, y, 268, 34);

            btnResetDefaults = new FlatBtn("Restaurar configurações padrão", 2, Ico.Refresh);
            btnResetDefaults.Tip = "Volta o tema (Azul-noite), cor, tamanho de texto e preferências de abertura ao padrão";
            btnResetDefaults.Click += delegate { ResetToDefaults(); };
            AddAt(btnResetDefaults, 278, y, 240, 34);
            y += 46;
        }

        void ClearProgramLogs()
        {
            if (!Confirm(this, "Apagar os logs do programa (app.log e erro.log)?\n\nSuas configurações, pastas protegidas e histórico de limpezas não serão apagados.", "Limpar logs", true, "Limpar logs", "Cancelar")) return;
            int n = Crash.ClearLogs();
            Toast(n > 0 ? "Logs do programa apagados (" + n + (n == 1 ? " arquivo)" : " arquivos)") : "Os arquivos de log já estavam vazios", ToastKind.Success);
        }

        void ResetToDefaults()
        {
            if (!Confirm(this, "Restaurar todas as configurações do programa ao padrão?\n\nO tema voltará para Azul-noite (Ciano), texto Normal (100%), aba inicial Início e verificação de atualizações ligada.", "Restaurar padrão", true, "Restaurar padrão", "Cancelar")) return;
            Theme.CustomAccentHex = "#38BDF8";
            Theme.TextScale = 1f;
            Theme.Apply(ThemeMode.Padrao, AccentMode.Ciano, true);
            AppPrefs.StartTab = 15;
            AppPrefs.StartMinimized = false;
            AppPrefs.Save();
            Updater.SetAutoCheck(true);
            NotifyThemeChanged();
            Toast("Configurações restauradas ao padrão", ToastKind.Success);
        }

        void ApplyHexText()
        {
            Color c;
            if (!Theme.TryParseHex(tbHex.Text, out c)) { Info(this, "Digite um código HEX válido no formato #RRGGBB (exemplo: #38BDF8 ou #FF55AA)."); return; }
            Theme.ApplyCustomAccent(Theme.ColorToHex(c), true);
            NotifyThemeChanged();
            Toast("Cor personalizada aplicada (" + Theme.CustomAccentHex + ")");
        }

        void OpenColorPicker()
        {
            using (ColorDialog dlg = new ColorDialog())
            {
                dlg.FullOpen = true;
                dlg.AnyColor = true;
                dlg.Color = Theme.Accent;
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    string hex = Theme.ColorToHex(dlg.Color);
                    Theme.ApplyCustomAccent(hex, true);
                    NotifyThemeChanged();
                    Toast("Cor personalizada aplicada (" + hex + ")");
                }
            }
        }

        void NotifyThemeChanged()
        {
            SyncUi();
            if (ThemeChanged != null) ThemeChanged();
        }

        public void Load()
        {
            AppPrefs.Load();
            SyncUi();
            CheckAtcStatusAsync(false);
        }

        void HandleAtcPrimaryAction()
        {
            if (AutoTeskBridge.IsInstalled())
            {
                string err = AutoTeskBridge.Launch();
                if (err != null) Info(this, err);
                else Toast("AutoTeskClicker aberto!", ToastKind.Success);
                return;
            }
            HandleAtcCheckOrUpdate(true);
        }

        void HandleAtcCheckOrUpdate(bool downloadIfAvailable)
        {
            if (atcChecking) return;
            atcChecking = true;
            btnAtcUpdate.Enabled = false;
            lblAtcStatus.Text = "Consultando GitHub (" + AutoTeskBridge.Repo + ")...";
            Work.Run(delegate
            {
                AutoTeskStatus st = AutoTeskBridge.CheckStatus(true);
                Work.Post(this, delegate
                {
                    atcChecking = false;
                    btnAtcUpdate.Enabled = true;
                    lastAtcStatus = st;
                    SyncAtcUi();
                    if (!downloadIfAvailable) return;
                    if (st.Offline)
                    {
                        Info(this, string.IsNullOrEmpty(st.Error) ? "Não foi possível consultar o GitHub agora." : st.Error);
                        return;
                    }
                    if (st.Latest == null || string.IsNullOrEmpty(st.Latest.ExeUrl))
                    {
                        Info(this, "Nenhuma release com executável publicada em github.com/" + AutoTeskBridge.Repo + " ainda.");
                        return;
                    }
                    if (st.Installed && !st.HasUpdate)
                    {
                        Toast("AutoTeskClicker já está atualizado (v" + st.InstalledVersion + ").", ToastKind.Success);
                        return;
                    }
                    string verb = st.Installed ? ("Atualizar para v" + st.Latest.VersionStr + "?") : ("Baixar e instalar AutoTeskClicker v" + st.Latest.VersionStr + "?");
                    if (!Confirm(this, verb + "\n\nO arquivo será salvo em:\n" + AutoTeskBridge.Dir() + "\ncom verificação de integridade PE + SHA-256.", "AutoTeskClicker", false, st.Installed ? "Atualizar" : "Baixar", "Cancelar"))
                        return;
                    ReleaseItem rel = st.Latest;
                    Op op = new Op { Title = "Baixando AutoTeskClicker v" + rel.VersionStr, Cancellable = true };
                    ProgressPanel.Go(op, delegate(Op o)
                    {
                        string err = AutoTeskBridge.DownloadOrUpdate(rel, o);
                        if (err != null) o.Error = err;
                    }, delegate
                    {
                        lastAtcStatus = new AutoTeskStatus { Installed = AutoTeskBridge.IsInstalled(), InstalledVersion = AutoTeskBridge.InstalledVersion(), CheckedOnline = true, Latest = rel, HasUpdate = false };
                        SyncAtcUi();
                    });
                });
            });
        }

        void CheckAtcStatusAsync(bool force)
        {
            if (atcChecking) return;
            atcChecking = true;
            Work.Run(delegate
            {
                AutoTeskStatus st = AutoTeskBridge.CheckStatus(force);
                Work.Post(this, delegate
                {
                    atcChecking = false;
                    lastAtcStatus = st;
                    if (!IsDisposed) SyncAtcUi();
                });
            });
        }

        void ExportAtcConfig()
        {
            using (SaveFileDialog dlg = new SaveFileDialog { Filter = "Backup AutoTeskClicker (*.json)|*.json", FileName = "AutoTeskClicker-config.json" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    AutoTeskBridge.ExportConfig(dlg.FileName);
                    Toast("Configuração do AutoTeskClicker exportada!", ToastKind.Success);
                }
                catch (Exception ex) { Info(this, "Erro ao exportar: " + ex.Message); }
            }
        }

        void ImportAtcConfig()
        {
            using (OpenFileDialog dlg = new OpenFileDialog { Filter = "AutoTeskClicker / AutoClickerPro (*.json;*.ini)|*.json;*.ini|Todos (*.*)|*.*" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                AutoTeskImportResult res = AutoTeskBridge.ImportConfig(dlg.FileName);
                if (!res.Ok) { Info(this, res.Message); return; }
                SyncAtcUi();
                Toast(res.Message, ToastKind.Success);
            }
        }

        void SyncAtcUi()
        {
            bool prev = loadingUi;
            loadingUi = true;
            bool installed = AutoTeskBridge.IsInstalled();
            string ver = installed ? AutoTeskBridge.InstalledVersion() : "";
            AutoTeskConfigSummary sum = AutoTeskBridge.ReadConfigSummary();
            ckAtcSyncTheme.Checked = sum.SyncTheme;
            ckAtcSafeMode.Checked = sum.PauseOverOwnWindow;

            if (!installed)
            {
                lblAtcStatus.Text = lastAtcStatus != null && lastAtcStatus.Latest != null
                    ? "AutoTeskClicker não instalado · disponível v" + lastAtcStatus.Latest.VersionStr
                    : "AutoTeskClicker não instalado";
                lblAtcStatus.ForeColor = Theme.Text;
                btnAtcPrimary.Text = Lang.Tr("Baixar AutoTeskClicker");
                btnAtcPrimary.Style = 1;
                btnAtcPrimary.BtnIcon = Ico.Sparkle;
            }
            else if (lastAtcStatus != null && lastAtcStatus.HasUpdate && lastAtcStatus.Latest != null)
            {
                lblAtcStatus.Text = "Instalado v" + ver + " · Nova versão disponível: v" + lastAtcStatus.Latest.VersionStr;
                lblAtcStatus.ForeColor = Theme.Amber;
                btnAtcPrimary.Text = Lang.Tr("Abrir AutoTeskClicker");
                btnAtcPrimary.Style = 4;
                btnAtcPrimary.BtnIcon = Ico.External;
            }
            else
            {
                lblAtcStatus.Text = "AutoTeskClicker v" + (ver != "" ? ver : "1.0.0") + " instalado" + (lastAtcStatus != null && lastAtcStatus.CheckedOnline ? " · Atualizado" : "");
                lblAtcStatus.ForeColor = Theme.Green;
                btnAtcPrimary.Text = Lang.Tr("Abrir AutoTeskClicker");
                btnAtcPrimary.Style = 4;
                btnAtcPrimary.BtnIcon = Ico.External;
            }
            lblAtcMeta.Text = "Pausa sobre app: " + (sum.PauseOverOwnWindow ? "Sim (Recomendado)" : "Não") + " · Macros: " + sum.MacrosCount + " · Teclas: " + sum.RulesCount + " · " + AutoTeskBridge.Dir();
            atcCard.Invalidate();
            btnAtcPrimary.Invalidate();
            loadingUi = prev;
        }

        void SyncLangButtons()
        {
            AppLang[] langs = new AppLang[] { AppLang.En, AppLang.Pt, AppLang.Es };
            for (int i = 0; i < 3; i++)
            {
                if (langBtns[i] != null) { langBtns[i].Active = (Lang.Current == langs[i]); langBtns[i].Invalidate(); }
            }
        }

        void SyncUi()
        {
            loadingUi = true;
            SyncLangButtons();
            tbHex.Text = Theme.ColorToHex(Theme.Accent);
            lblHexPrev.BackColor = Theme.Bg;
            lblHexPrev.Invalidate();
            gallery.Invalidate();
            accentBar.Invalidate();

            float[] scales = { 1f, 1.12f, 1.25f };
            for (int i = 0; i < 3; i++)
            {
                scaleBtns[i].Active = Math.Abs(Theme.TextScale - scales[i]) < 0.02f;
                scaleBtns[i].Invalidate();
            }

            bool appAuto = AppPrefs.IsAppAutostart();
            ckAppAuto.Checked = appAuto;
            ckMinAuto.Checked = AppPrefs.StartMinimized;
            ckMinAuto.Enabled = appAuto;
            try { ckHudAuto.Checked = HudHost.IsAutostart(); } catch { }
            int idx = Array.IndexOf(StartTabs, AppPrefs.StartTab);
            cbStartTab.SelectedIndex = idx >= 0 ? idx : 0;
            ckAutoUpd.Checked = Updater.AutoCheckEnabled();
            SyncAtcUi();
            loadingUi = false;
        }

        public override void RefreshTheme()
        {
            SyncUi();
            base.RefreshTheme();
        }

        void OnWheel(object sender, MouseEventArgs e)
        {
            if (!vsb.Visible) return;
            if (smooth == null) smooth = new SmoothScroller(delegate(int v) { vsb.Value = v; scrollY = vsb.Value; MoveControls(); });
            int max = Math.Max(0, vsb.Maximum - vsb.LargeChange + 1);
            if (!smooth.Running) smooth.Reset(vsb.Value, max); else smooth.SetMax(max);
            smooth.Wheel(e.Delta, SmoothScroller.NotchPixels(Theme.Px(44)));
        }

        public override void DoLayout()
        {
            base.DoLayout();
            if (scrollPane == null || Width < 100 || Height < 100) return;
            int pad = Theme.Px(22), top = Theme.Px(88);
            scrollPane.SetBounds(pad, top, Math.Max(200, Width - pad * 2), Math.Max(150, Height - top - Theme.Px(14)));

            int availW = Math.Max(Theme.Px(300), scrollPane.ClientSize.Width - Theme.Px(18));
            double sx = availW < Theme.Px(812) ? (double)availW / Theme.Px(812) : 1.0;
            int bottom = 0;
            foreach (Spec it in items)
            {
                it.CurX = (int)Math.Round(it.X * sx);
                it.CurY = it.Y;
                int cw = it.FullWidth ? availW : Math.Max(Theme.Px(24), (int)Math.Round(it.W * sx));
                if (it.CurX + cw > availW) cw = Math.Max(Theme.Px(24), availW - it.CurX);
                it.C.Size = new Size(cw, it.H);
                bottom = Math.Max(bottom, it.Y + it.H);
            }
            contentH = bottom + Theme.Px(16);
            int page = scrollPane.ClientSize.Height;
            bool need = contentH > page;
            if (vsb.Visible != need) vsb.Visible = need;
            vsb.TrackColor = Theme.Bg;
            vsb.Minimum = 0; vsb.Maximum = Math.Max(0, contentH - 1); vsb.LargeChange = Math.Max(1, page); vsb.SmallChange = Theme.Px(40);
            if (!need) scrollY = 0;
            scrollY = Math.Max(0, Math.Min(scrollY, Math.Max(0, contentH - page)));
            vsb.Value = scrollY;
            lastScrollApplied = int.MinValue;
            MoveControls();
        }

        void MoveControls()
        {
            if (scrollY == lastScrollApplied) return;
            lastScrollApplied = scrollY;
            if (items.Count == 0) return;
            if (Ctx.IsWindows && scrollPane.IsHandleCreated)
            {
                IntPtr hdwp = BeginDeferWindowPos(items.Count);
                if (hdwp != IntPtr.Zero)
                {
                    foreach (Spec it in items)
                    {
                        if (!it.C.IsHandleCreated) { hdwp = IntPtr.Zero; break; }
                        hdwp = DeferWindowPos(hdwp, it.C.Handle, IntPtr.Zero, it.CurX, it.CurY - scrollY, 0, 0, SWP_NOZORDER | SWP_NOSIZE | SWP_NOACTIVATE);
                        if (hdwp == IntPtr.Zero) break;
                    }
                    if (hdwp != IntPtr.Zero) { EndDeferWindowPos(hdwp); return; }
                }
            }
            scrollPane.SuspendLayout();
            foreach (Spec it in items) it.C.Location = new Point(it.CurX, it.CurY - scrollY);
            scrollPane.ResumeLayout(false);
        }
    }
}

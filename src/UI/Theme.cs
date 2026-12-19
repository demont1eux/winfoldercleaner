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
    public enum ThemeMode { Padrao, Branco, Preto, Amoled, Grafite, Oceano, Nord, Auto }
    public enum AccentMode { Ciano, Azul, Esmeralda, Roxo, Ambar, Coral, Rosa, Lima, Laranja }

    public static class Theme
    {
        public static float S = 1f;
        public static int Px(int v) { return (int)Math.Round(v * S); }
        public static ThemeMode CurrentMode = ThemeMode.Padrao;
        public static AccentMode CurrentAccent = AccentMode.Ciano;
        // Efetivo: no modo Auto segue o aplicativo do Windows (claro/escuro); nos demais é o próprio modo.
        public static ThemeMode Effective { get { return CurrentMode == ThemeMode.Auto ? (WindowsPrefersLight() ? ThemeMode.Branco : ThemeMode.Preto) : CurrentMode; } }
        public static bool IsLight { get { return Effective == ThemeMode.Branco; } }

        public static bool WindowsPrefersLight()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    return v is int && (int)v == 1;
                }
            }
            catch { return false; }
        }

        public static Color Bg = Color.FromArgb(11, 13, 18);
        public static Color Panel = Color.FromArgb(18, 21, 29);
        public static Color Panel2 = Color.FromArgb(26, 31, 42);
        public static Color Hover = Color.FromArgb(34, 40, 54);
        public static Color Border = Color.FromArgb(42, 49, 64);
        public static Color Text = Color.FromArgb(238, 241, 246);
        public static Color Muted = Color.FromArgb(139, 148, 166);
        public static Color Accent = Color.FromArgb(14, 165, 233);
        public static Color AccentHover = Color.FromArgb(56, 189, 248);
        public static readonly Color Green = Color.FromArgb(34, 197, 94);
        public static readonly Color Amber = Color.FromArgb(245, 158, 11);
        public static readonly Color Blue = Color.FromArgb(56, 189, 248);
        public static readonly Color Red = Color.FromArgb(239, 68, 68);
        public static readonly Color Purple = Color.FromArgb(168, 85, 247);

        static Theme() { LoadSaved(); }

        public static string ModeName(ThemeMode m)
        {
            switch (m)
            {
                case ThemeMode.Branco: return "Branco";
                case ThemeMode.Preto: return "Preto";
                case ThemeMode.Amoled: return "AMOLED";
                case ThemeMode.Grafite: return "Grafite";
                case ThemeMode.Oceano: return "Oceano";
                case ThemeMode.Nord: return "Nord";
                case ThemeMode.Auto: return "Automático";
                default: return "Padrão";
            }
        }

        public static string AccentName(AccentMode a)
        {
            switch (a)
            {
                case AccentMode.Azul: return "Azul";
                case AccentMode.Esmeralda: return "Esmeralda";
                case AccentMode.Roxo: return "Roxo";
                case AccentMode.Ambar: return "Âmbar";
                case AccentMode.Coral: return "Coral";
                case AccentMode.Rosa: return "Rosa";
                case AccentMode.Lima: return "Lima";
                case AccentMode.Laranja: return "Laranja";
                default: return "Ciano";
            }
        }

        public static void LoadSaved()
        {
            try
            {
                string f = AppPaths.File("theme.txt");
                if (File.Exists(f))
                {
                    string[] parts = File.ReadAllText(f).Trim().Split('|');
                    ThemeMode m;
                    AccentMode a = AccentMode.Ciano;
                    if (parts.Length > 1) Enum.TryParse(parts[1].Trim(), true, out a);
                    if (parts.Length > 0 && Enum.TryParse(parts[0].Trim(), true, out m)) { Apply(m, a, false); return; }
                }
            }
            catch { }
            Apply(ThemeMode.Padrao, AccentMode.Ciano, false);
        }

        public static void Apply(ThemeMode m, bool save = true) { Apply(m, CurrentAccent, save); }

        public static void Apply(ThemeMode m, AccentMode a, bool save = true)
        {
            CurrentMode = m;
            CurrentAccent = a;
            ThemeMode pal = Effective;
            switch (pal)
            {
                case ThemeMode.Grafite:
                    Bg = Color.FromArgb(24, 25, 28);
                    Panel = Color.FromArgb(32, 33, 37);
                    Panel2 = Color.FromArgb(42, 44, 49);
                    Hover = Color.FromArgb(54, 56, 63);
                    Border = Color.FromArgb(58, 60, 67);
                    Text = Color.FromArgb(233, 234, 238);
                    Muted = Color.FromArgb(150, 154, 164);
                    Accent = Color.FromArgb(14, 165, 233);
                    AccentHover = Color.FromArgb(56, 189, 248);
                    break;
                case ThemeMode.Oceano:
                    Bg = Color.FromArgb(6, 16, 28);
                    Panel = Color.FromArgb(10, 25, 42);
                    Panel2 = Color.FromArgb(16, 36, 58);
                    Hover = Color.FromArgb(24, 50, 78);
                    Border = Color.FromArgb(30, 58, 88);
                    Text = Color.FromArgb(226, 240, 252);
                    Muted = Color.FromArgb(122, 154, 184);
                    Accent = Color.FromArgb(34, 211, 238);
                    AccentHover = Color.FromArgb(103, 232, 249);
                    break;
                case ThemeMode.Nord:
                    Bg = Color.FromArgb(36, 41, 51);
                    Panel = Color.FromArgb(46, 52, 64);
                    Panel2 = Color.FromArgb(59, 66, 82);
                    Hover = Color.FromArgb(67, 76, 94);
                    Border = Color.FromArgb(76, 86, 106);
                    Text = Color.FromArgb(236, 239, 244);
                    Muted = Color.FromArgb(158, 169, 189);
                    Accent = Color.FromArgb(136, 192, 208);
                    AccentHover = Color.FromArgb(163, 209, 222);
                    break;
                case ThemeMode.Branco:
                    Bg = Color.FromArgb(241, 245, 249);
                    Panel = Color.FromArgb(255, 255, 255);
                    Panel2 = Color.FromArgb(226, 232, 240);
                    Hover = Color.FromArgb(212, 220, 232);
                    Border = Color.FromArgb(203, 213, 225);
                    Text = Color.FromArgb(15, 23, 42);
                    Muted = Color.FromArgb(71, 85, 105);
                    Accent = Color.FromArgb(2, 132, 199);
                    AccentHover = Color.FromArgb(14, 165, 233);
                    break;
                case ThemeMode.Preto:
                    Bg = Color.FromArgb(9, 9, 11);
                    Panel = Color.FromArgb(17, 17, 20);
                    Panel2 = Color.FromArgb(24, 24, 28);
                    Hover = Color.FromArgb(36, 36, 42);
                    Border = Color.FromArgb(39, 39, 44);
                    Text = Color.FromArgb(244, 244, 245);
                    Muted = Color.FromArgb(161, 161, 170);
                    Accent = Color.FromArgb(14, 165, 233);
                    AccentHover = Color.FromArgb(56, 189, 248);
                    break;
                case ThemeMode.Amoled:
                    Bg = Color.FromArgb(0, 0, 0);
                    Panel = Color.FromArgb(8, 8, 10);
                    Panel2 = Color.FromArgb(18, 18, 22);
                    Hover = Color.FromArgb(28, 28, 34);
                    Border = Color.FromArgb(32, 32, 40);
                    Text = Color.FromArgb(255, 255, 255);
                    Muted = Color.FromArgb(156, 163, 175);
                    Accent = Color.FromArgb(14, 165, 233);
                    AccentHover = Color.FromArgb(56, 189, 248);
                    break;
                default:
                    Bg = Color.FromArgb(11, 13, 18);
                    Panel = Color.FromArgb(18, 21, 29);
                    Panel2 = Color.FromArgb(26, 31, 42);
                    Hover = Color.FromArgb(34, 40, 54);
                    Border = Color.FromArgb(42, 49, 64);
                    Text = Color.FromArgb(238, 241, 246);
                    Muted = Color.FromArgb(139, 148, 166);
                    Accent = Color.FromArgb(14, 165, 233);
                    AccentHover = Color.FromArgb(56, 189, 248);
                    break;
            }
            switch (a)
            {
                case AccentMode.Azul: Accent = Color.FromArgb(59, 130, 246); AccentHover = Color.FromArgb(96, 165, 250); break;
                case AccentMode.Esmeralda: Accent = Color.FromArgb(16, 185, 129); AccentHover = Color.FromArgb(52, 211, 153); break;
                case AccentMode.Roxo: Accent = Color.FromArgb(168, 85, 247); AccentHover = Color.FromArgb(192, 132, 252); break;
                case AccentMode.Ambar: Accent = Color.FromArgb(245, 158, 11); AccentHover = Color.FromArgb(251, 191, 36); break;
                case AccentMode.Coral: Accent = Color.FromArgb(239, 68, 68); AccentHover = Color.FromArgb(248, 113, 113); break;
                case AccentMode.Rosa: Accent = Color.FromArgb(236, 72, 153); AccentHover = Color.FromArgb(244, 114, 182); break;
                case AccentMode.Lima: Accent = Color.FromArgb(132, 204, 22); AccentHover = Color.FromArgb(163, 230, 53); break;
                case AccentMode.Laranja: Accent = Color.FromArgb(249, 115, 22); AccentHover = Color.FromArgb(251, 146, 60); break;
                default:
                    if (pal == ThemeMode.Branco) { Accent = Color.FromArgb(2, 132, 199); AccentHover = Color.FromArgb(14, 165, 233); }
                    else if (pal == ThemeMode.Oceano) { Accent = Color.FromArgb(34, 211, 238); AccentHover = Color.FromArgb(103, 232, 249); }
                    else if (pal == ThemeMode.Nord) { Accent = Color.FromArgb(136, 192, 208); AccentHover = Color.FromArgb(163, 209, 222); }
                    else { Accent = Color.FromArgb(14, 165, 233); AccentHover = Color.FromArgb(56, 189, 248); }
                    break;
            }
            if (save)
            {
                try
                {
                    string f = AppPaths.File("theme.txt");
                    Directory.CreateDirectory(Path.GetDirectoryName(f));
                    File.WriteAllText(f, m.ToString() + "|" + a.ToString());
                }
                catch { }
            }
        }

        public static void ApplyRecursive(Control c)
        {
            if (c == null) return;
            if (c is Form || c is ListPage || c is FlowLayoutPanel) c.BackColor = Bg;
            else if (c is Panel)
            {
                string tag = c.Tag as string;
                c.BackColor = (tag == "panel") ? Panel : Bg;
            }
            else if (c is Label)
            {
                Label l = (Label)c;
                if (l.Parent != null) l.BackColor = l.Parent.BackColor;
                string role = l.Tag as string;
                if (role == "muted") l.ForeColor = Muted;
                else if (role == "accent") l.ForeColor = Accent;
                else l.ForeColor = Text;
            }
            else if (c is TextBox || c is SearchBox)
            {
                c.BackColor = Panel2;
                c.ForeColor = Text;
            }
            else if (c is DarkScrollBar)
            {
                DarkScrollBar sb = (DarkScrollBar)c;
                if (c.Parent is DetailView || c.Parent is RowList) sb.TrackColor = Panel;
                else sb.TrackColor = Bg;
            }
            c.Invalidate();
            foreach (Control ch in c.Controls) ApplyRecursive(ch);
        }
        static readonly Color[] badge = new Color[] { Color.FromArgb(88, 102, 242), Color.FromArgb(64, 201, 160), Color.FromArgb(232, 160, 74), Color.FromArgb(180, 120, 240), Color.FromArgb(235, 104, 120), Color.FromArgb(80, 180, 230), Color.FromArgb(150, 160, 80) };
        public static Color BadgeColor(string s) { int h = 0; foreach (char c in s ?? "") h = (h * 31 + c) & 0x7fffffff; return badge[h % badge.Length]; }
        public static Color KindColor(string k) { switch (k) { case "cache": return Green; case "regen": return Amber; case "user": return Red; case "config": return Accent; default: return Color.FromArgb(110, 118, 134); } }
        public static string KindName(string k) { switch (k) { case "cache": return "cache · pode limpar"; case "regen": return "recriável"; case "user": return "seus dados / saves"; case "config": return "config / login"; default: return ""; } }
        public static Color CatColor(string c) { switch (c) { case "windows": return Muted; case "driver": return Purple; case "game": return Green; default: return Accent; } }

        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        public static Font F(float pt, FontStyle st)
        {
            string key = pt + "|" + (int)st;
            lock (fonts)
            {
                Font f;
                if (!fonts.TryGetValue(key, out f))
                {
                    try { f = new Font("Segoe UI", pt, st, GraphicsUnit.Point); } catch { f = new Font(FontFamily.GenericSansSerif, pt, st, GraphicsUnit.Point); }
                    fonts[key] = f;
                }
                return f;
            }
        }
        public static Font Mono(float pt)
        {
            string key = "MONO|" + pt;
            lock (fonts)
            {
                Font f;
                if (!fonts.TryGetValue(key, out f))
                {
                    try { f = new Font("Consolas", pt, FontStyle.Regular, GraphicsUnit.Point); } catch { f = F(pt, FontStyle.Regular); }
                    fonts[key] = f;
                }
                return f;
            }
        }

        public static Color BucketColor(Bucket b) { switch (b) { case Bucket.Useless: return Green; case Bucket.Review: return Amber; case Bucket.InUse: return Accent; default: return Red; } }
        public static string BucketName(Bucket b) { switch (b) { case Bucket.Useless: return "Pode apagar"; case Bucket.Review: return "Revisar"; case Bucket.InUse: return "Em uso"; default: return "Não mexa"; } }
        public static string BucketHint(Bucket b) { switch (b) { case Bucket.Useless: return "Cache e vazias"; case Bucket.Review: return "Sem uso ou sem dono"; case Bucket.InUse: return "Usados há pouco"; default: return "Sistema, saves e senhas"; } }

        public static GraphicsPath Round(Rectangle r, int rad)
        {
            GraphicsPath p = new GraphicsPath();
            int d = Math.Max(1, rad * 2);
            if (r.Width < d) d = Math.Max(1, r.Width);
            if (r.Height < d) d = Math.Max(1, r.Height);
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }
        public static void FillRound(Graphics g, Rectangle r, int rad, Color fill, Color? border)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (GraphicsPath p = Round(r, rad))
            {
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, p);
                if (border.HasValue) using (Pen pen = new Pen(border.Value)) g.DrawPath(pen, p);
            }
        }
        public static void Draw(Graphics g, string s, Font f, Color c, Rectangle r, StringAlignment h, StringAlignment v)
        {
            if (g == null || f == null || r.Width <= 0 || r.Height <= 0) return;
            try
            {
                using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
                using (SolidBrush b = new SolidBrush(c))
                {
                    sf.Alignment = h; sf.LineAlignment = v; sf.Trimming = StringTrimming.EllipsisCharacter;
                    g.DrawString(s ?? "", f, b, r, sf);
                }
            }
            catch { }
        }
        public static float Wrapped(Graphics g, string s, Font f, Color c, float x, float y, float w)
        {
            if (string.IsNullOrEmpty(s) || w <= 10) return y;
            using (SolidBrush b = new SolidBrush(c))
            {
                SizeF sz = g.MeasureString(s, f, (int)w);
                g.DrawString(s, f, b, new RectangleF(x, y, w, sz.Height + 4));
                return y + sz.Height;
            }
        }
        public static float Measure(Graphics g, string s, Font f, float w) { return string.IsNullOrEmpty(s) || w <= 10 ? 0 : g.MeasureString(s, f, (int)w).Height; }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        public static void DarkTitle(Form f) { if (!Ctx.IsWindows) return; try { int v = IsLight ? 0 : 1; DwmSetWindowAttribute(f.Handle, 20, ref v, 4); } catch { } }

        class DarkColors : ProfessionalColorTable
        {
            public override Color MenuItemSelected { get { return Hover; } }
            public override Color MenuItemBorder { get { return Hover; } }
            public override Color MenuBorder { get { return Border; } }
            public override Color ToolStripDropDownBackground { get { return Panel2; } }
            public override Color ImageMarginGradientBegin { get { return Panel2; } }
            public override Color ImageMarginGradientMiddle { get { return Panel2; } }
            public override Color ImageMarginGradientEnd { get { return Panel2; } }
            public override Color SeparatorDark { get { return Border; } }
            public override Color SeparatorLight { get { return Border; } }
            public override Color MenuItemSelectedGradientBegin { get { return Hover; } }
            public override Color MenuItemSelectedGradientEnd { get { return Hover; } }
        }
        public static ContextMenuStrip Menu()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            m.Renderer = new ToolStripProfessionalRenderer(new DarkColors());
            m.BackColor = Panel2; m.ForeColor = Text; m.Font = F(9.5f, FontStyle.Regular); m.ShowImageMargin = false;
            return m;
        }
        public static ToolStripMenuItem Item(ContextMenuStrip m, string text, EventHandler click)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(text, null, click); it.ForeColor = Text; it.BackColor = Panel2; m.Items.Add(it); return it;
        }
    }

    // ------------------------------------------------------------------ ícones reais do Windows (Shell)
    public static class IconCache
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO { public IntPtr hIcon; public int iIcon; public uint dwAttributes; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr hIcon);

        static readonly Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

        public static Bitmap Get(string path, bool isDir)
        {
            if (!Ctx.IsWindows) return null;
            string key;
            uint attrs = 0;
            uint flags = 0x100 | 0x1; // SHGFI_ICON | SHGFI_SMALLICON
            if (isDir)
            {
                key = "::DIR::";
                attrs = 0x10; // FILE_ATTRIBUTE_DIRECTORY
                flags |= 0x10; // SHGFI_USEFILEATTRIBUTES
            }
            else if (!string.IsNullOrEmpty(path) && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
            {
                key = path;
            }
            else
            {
                string ext = "";
                try { ext = Path.GetExtension(path ?? ""); } catch { }
                key = "::EXT::" + (ext != "" ? ext.ToLowerInvariant() : ".bin");
                attrs = 0x80; // FILE_ATTRIBUTE_NORMAL
                flags |= 0x10;
                path = "dummy" + (ext != "" ? ext : ".bin");
            }

            lock (cache)
            {
                Bitmap bmp;
                if (cache.TryGetValue(key, out bmp)) return bmp;
                try
                {
                    SHFILEINFO sh = new SHFILEINFO();
                    if (SHGetFileInfo(path, attrs, ref sh, (uint)Marshal.SizeOf(sh), flags) != IntPtr.Zero && sh.hIcon != IntPtr.Zero)
                    {
                        using (Icon ic = Icon.FromHandle(sh.hIcon)) bmp = ic.ToBitmap();
                        DestroyIcon(sh.hIcon);
                        cache[key] = bmp;
                        return bmp;
                    }
                }
                catch { }
                cache[key] = null;
                return null;
            }
        }
    }
}

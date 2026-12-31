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
    public enum AccentMode { Ciano, Azul, Esmeralda, Roxo, Ambar, Coral, Rosa, Lima, Laranja, Personalizada }

    public static class AppPrefs
    {
        public static int StartTab = 15;
        public static bool StartMinimized;
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "WinFolderCleaner";
        static bool loaded;

        static string PrefPath() { return AppPaths.File("app-prefs.txt"); }

        public static void Load()
        {
            if (loaded) return;
            loaded = true;
            try
            {
                string f = PrefPath();
                if (!File.Exists(f)) return;
                foreach (string line in File.ReadAllLines(f))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    if (k == "StartTab") { int t; if (int.TryParse(v, out t) && t >= 0 && t <= 17) StartTab = t; }
                    else if (k == "StartMinimized") StartMinimized = (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase));
                }
            }
            catch { }
        }

        public static void Save()
        {
            try
            {
                string f = PrefPath();
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.WriteAllText(f, "StartTab=" + StartTab + "\nStartMinimized=" + (StartMinimized ? "1" : "0") + "\n");
            }
            catch { }
        }

        public static bool IsAppAutostart()
        {
            try { using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(RunName) != null; }
            catch { return false; }
        }

        public static string SetAppAutostart(bool on, bool minimized)
        {
            try
            {
                if (!on)
                {
                    using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true)) if (k != null) k.DeleteValue(RunName, false);
                    return null;
                }
                string cmd = "\"" + Application.ExecutablePath + "\"" + (minimized ? " --minimized" : "");
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey)) k.SetValue(RunName, cmd);
                return null;
            }
            catch (Exception ex) { return "Não foi possível alterar a inicialização: " + ex.Message; }
        }
    }

    public static class Theme
    {
        public static float S = 1f;
        // v4: tamanho do texto das listas e janelas (1 = normal, 1.12 = grande, 1.25 = muito grande). Fica salvo em theme.txt.
        public static float TextScale = 1f;
        public static float ClampScale(float v) { return v < 1f ? 1f : (v > 1.4f ? 1.4f : v); }
        public static string TextScaleName(float v) { return v >= 1.2f ? "Muito grande" : (v >= 1.05f ? "Grande" : "Normal"); }
        public static void SetTextScale(float v) { TextScale = ClampScale(v); Apply(CurrentMode, CurrentAccent, true); }
        // texto das listas: o tamanho em pt já considera a escala escolhida
        public static Font FT(float pt, FontStyle st) { return F((float)Math.Round(pt * TextScale, 1), st); }
        public static int Sx(int v) { return (int)Math.Round(v * S * TextScale); }
        // cor 'top' com transparência 'alpha' sobre uma base opaca, já misturada (texto ClearType precisa de fundo opaco)
        public static Color Blend(Color top, int alpha, Color under) { return Mix(under, Color.FromArgb(top.R, top.G, top.B), Math.Max(0, Math.Min(255, alpha)) / 255.0); }
        static Color Mix(Color a, Color b, double t) { return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t)); }
        public static int Px(int v) { return (int)Math.Round(v * S); }
        public static ThemeMode CurrentMode = ThemeMode.Padrao;
        public static AccentMode CurrentAccent = AccentMode.Ciano;
        public static string CustomAccentHex = "#38BDF8";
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

        public static Color Bg = Color.FromArgb(15, 17, 23);
        public static Color Panel = Color.FromArgb(24, 27, 36);
        public static Color Panel2 = Color.FromArgb(26, 31, 42);
        public static Color Hover = Color.FromArgb(34, 40, 54);
        public static Color Border = Color.FromArgb(42, 49, 64);
        public static Color Text = Color.FromArgb(238, 241, 246);
        public static Color Muted = Color.FromArgb(139, 148, 166);
        public static Color Accent = Color.FromArgb(14, 165, 233);
        public static Color AccentHover = Color.FromArgb(56, 189, 248);
        // cores de status: mudam com o tema
        public static Color Green = SoftGreen;
        public static Color Amber = SoftAmber;
        public static Color Blue = SoftBlue;
        public static Color Red = SoftRed;
        public static Color Purple = SoftPurple;
        // v4.0.1: tons de status mais suaves (menos saturados) nos temas escuros
        static readonly Color SoftGreen = Color.FromArgb(94, 190, 136), SoftAmber = Color.FromArgb(232, 170, 80), SoftBlue = Color.FromArgb(100, 178, 232), SoftRed = Color.FromArgb(228, 106, 104), SoftPurple = Color.FromArgb(164, 132, 214);
        // cor do nível de consumo: 0 baixo, 1 médio, 2 alto
        public static Color Level(int lv) { return lv >= 2 ? Red : (lv == 1 ? Amber : Green); }

        // v4.2: tokens unificados inspirados no Windows 11 Fluent (limpos, sem exagero decorativo)
        public static int MaxRadius { get { return Px(10); } }
        public static int RadiusCard { get { return Px(10); } }
        public static int RadiusControl { get { return Px(7); } }
        public static int RadiusSmall { get { return Px(4); } }
        public static Color Divider { get { return Blend(Border, 175, Panel); } }
        public static Color BorderSubtle { get { return Blend(Border, 150, Panel); } }
        public static Color SurfaceSubtle { get { return Blend(Panel2, 145, Panel); } }
        public static Color SurfaceHeader { get { return Blend(Panel2, IsLight ? 140 : 120, Panel); } }
        public static Color SuccessBg { get { return Blend(Green, IsLight ? 24 : 26, Panel); } }
        public static Color WarnBg { get { return Blend(Amber, IsLight ? 24 : 26, Panel); } }
        public static Color DangerBg { get { return Blend(Red, IsLight ? 24 : 26, Panel); } }
        public static Color InfoBg { get { return Blend(Accent, IsLight ? 22 : 24, Panel); } }

        public static void DrawFocusRing(Graphics g, Rectangle r, int rad)
        {
            if (r.Width <= 4 || r.Height <= 4) return;
            Rectangle fr = new Rectangle(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
            using (GraphicsPath p = Round(fr, Math.Max(1, rad - 1)))
            using (Pen pen = new Pen(Alpha(Accent, 200), 1.5f))
                g.DrawPath(pen, p);
        }

        // texto sobre a cor de destaque (escuro quando o destaque é claro, como o ocre)
        public static Color OnAccent { get { return Luma(Accent) > 0.46 ? Color.FromArgb(24, 26, 27) : Color.White; } }
        public static double Luma(Color c) { return (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0; }
        public static Color OnColor(Color c) { return Luma(c) > 0.5 ? Color.FromArgb(24, 26, 27) : Color.White; }
        public static Color Alpha(Color c, int a) { return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c); }

        // "PASTA / ARQUIVO" -> "Pasta / arquivo". Texto que já tem minúsculas não é mexido.
        public static string Sentence(string s)
        {
            if (string.IsNullOrEmpty(s)) return s ?? "";
            bool anyLower = false;
            foreach (char ch in s) if (char.IsLower(ch)) { anyLower = true; break; }
            if (anyLower) return s;
            string l = s.ToLower(System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
            return char.ToUpper(l[0]) + l.Substring(1);
        }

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
                default: return "Azul-noite";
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
                case AccentMode.Personalizada: return "Personalizada";
                default: return "Ciano";
            }
        }

        public static string ColorToHex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

        public static bool TryParseHex(string raw, out Color c)
        {
            c = Color.Empty;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length != 6) return false;
            int rgb;
            if (!int.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out rgb)) return false;
            c = Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
            return true;
        }

        public static void ApplyCustomAccent(string hex, bool save = true)
        {
            Color c;
            if (!TryParseHex(hex, out c)) return;
            CustomAccentHex = ColorToHex(c);
            Apply(CurrentMode, AccentMode.Personalizada, save);
        }

        public static void LoadSaved()
        {
            try
            {
                string f = AppPaths.File("theme.txt");
                if (File.Exists(f))
                {
                    string[] parts = File.ReadAllText(f).Trim().Split('|');
                    ThemeMode m = ThemeMode.Padrao;
                    AccentMode a = AccentMode.Ciano;
                    if (parts.Length > 1) Enum.TryParse(parts[1].Trim(), true, out a);
                    float sc;
                    if (parts.Length > 2 && float.TryParse(parts[2].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out sc)) TextScale = ClampScale(sc);
                    if (parts.Length > 3) { Color cc; if (TryParseHex(parts[3], out cc)) CustomAccentHex = ColorToHex(cc); }
                    // tema salvo que não existe mais (o "Estratos" da 4.1) volta para o padrão, Azul-noite
                    if (parts.Length > 0 && Enum.TryParse(parts[0].Trim(), true, out m) && Enum.IsDefined(typeof(ThemeMode), m)) { Apply(m, a, false); return; }
                    Apply(ThemeMode.Padrao, a, true);
                    return;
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
            Green = SoftGreen; Amber = SoftAmber; Blue = SoftBlue; Red = SoftRed; Purple = SoftPurple;
            if (pal == ThemeMode.Branco) { Green = Color.FromArgb(22, 128, 61); Amber = Color.FromArgb(180, 95, 6); Blue = Color.FromArgb(3, 105, 161); Red = Color.FromArgb(185, 28, 28); Purple = Color.FromArgb(126, 34, 206); }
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
                    Bg = Color.FromArgb(243, 246, 250);
                    Panel = Color.FromArgb(255, 255, 255);
                    Panel2 = Color.FromArgb(234, 239, 246);
                    Hover = Color.FromArgb(224, 231, 240);
                    Border = Color.FromArgb(211, 219, 230);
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
                    Panel = Color.FromArgb(10, 10, 13);
                    Panel2 = Color.FromArgb(20, 20, 25);
                    Hover = Color.FromArgb(30, 30, 38);
                    Border = Color.FromArgb(38, 38, 46);
                    Text = Color.FromArgb(255, 255, 255);
                    Muted = Color.FromArgb(160, 167, 179);
                    Accent = Color.FromArgb(14, 165, 233);
                    AccentHover = Color.FromArgb(56, 189, 248);
                    break;
                default:
                    Bg = Color.FromArgb(11, 13, 18);
                    Panel = Color.FromArgb(19, 22, 30);
                    Panel2 = Color.FromArgb(27, 32, 43);
                    Hover = Color.FromArgb(36, 42, 56);
                    Border = Color.FromArgb(43, 50, 66);
                    Text = Color.FromArgb(238, 241, 246);
                    Muted = Color.FromArgb(142, 151, 169);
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
                case AccentMode.Personalizada:
                    Color customCol;
                    if (TryParseHex(CustomAccentHex, out customCol))
                    {
                        Accent = customCol;
                        AccentHover = Luma(customCol) > 0.56 ? Mix(customCol, Color.Black, 0.14) : Mix(customCol, Color.White, 0.20);
                    }
                    else
                    {
                        Accent = Color.FromArgb(66, 165, 232); AccentHover = Color.FromArgb(108, 188, 240);
                    }
                    break;
                default:
                    if (pal == ThemeMode.Branco) { Accent = Color.FromArgb(2, 132, 199); AccentHover = Color.FromArgb(14, 165, 233); }
                    else if (pal == ThemeMode.Oceano) { Accent = Color.FromArgb(34, 211, 238); AccentHover = Color.FromArgb(103, 232, 249); }
                    else if (pal == ThemeMode.Nord) { Accent = Color.FromArgb(136, 192, 208); AccentHover = Color.FromArgb(163, 209, 222); }
                    else { Accent = Color.FromArgb(66, 165, 232); AccentHover = Color.FromArgb(108, 188, 240); }
                    break;
            }
            // v4: texto secundário (legendas, caminhos) um pouco mais claro nos temas escuros, para ler melhor em fonte pequena
            if (pal != ThemeMode.Branco) Muted = Mix(Muted, Color.White, 0.09);
            if (save)
            {
                try
                {
                    string f = AppPaths.File("theme.txt");
                    Directory.CreateDirectory(Path.GetDirectoryName(f));
                    File.WriteAllText(f, m.ToString() + "|" + a.ToString() + "|" + TextScale.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + CustomAccentHex);
                }
                catch { }
            }
        }

        public static void ApplyRecursive(Control c)
        {
            if (c == null) return;
            if (c is ListPage)
            {
                ListPage lp = (ListPage)c;
                c.BackColor = Bg;
                if (lp.Extra != null && lp.Extra.Parent != lp) ApplyRecursive(lp.Extra);
                if (lp.BottomCtl != null && lp.BottomCtl.Parent != lp) ApplyRecursive(lp.BottomCtl);
            }
            else if (c is Form || c is FlowLayoutPanel) c.BackColor = Bg;
            else if (c is Panel)
            {
                string tag = c.Tag as string;
                c.BackColor = (tag == "panel") ? Panel : (tag == "panel2" ? Panel2 : (tag == "border" ? Border : Bg));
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
            else if (c is TextBox)
            {
                c.BackColor = Panel2;
                c.ForeColor = Text;
            }
            else if (c is SearchBox)
            {
                SearchBox sb0 = (SearchBox)c;
                sb0.BackColor = Panel2;
                sb0.ForeColor = Text;
                sb0.Box.BackColor = Panel2;
                sb0.Box.ForeColor = Text;
            }
            else if (c is DarkCheck || c is DarkSlider || c is DarkSelect || c is ThemeGallery || c is AccentBar || c is TabStrip || c is CrumbBar || c is SegCard || c is HomeView)
            {
                c.BackColor = c.Parent != null ? c.Parent.BackColor : Bg;
                c.ForeColor = Text;
            }
            else if (c is DarkRichBox)
            {
                c.BackColor = Panel; ((DarkRichBox)c).Box.BackColor = Panel; ((DarkRichBox)c).Box.ForeColor = Text;
            }
            else if (c is DarkListView || c is DetailView || c is RowList || c is ScoreGauge || c is SparkChart || c is HudPreviewBox || c is InspectorBar || c is DiskCardView || c is SummaryView)
            {
                c.BackColor = Panel;
            }
            else if (c is TreemapView || c is ToastBar || c is BusyBar)
            {
                c.BackColor = Bg;
            }
            else if (c is DarkScrollBar)
            {
                DarkScrollBar sb = (DarkScrollBar)c;
                if (c.Parent is DetailView || c.Parent is RowList || c.Parent is DarkListView || c.Parent is DarkRichBox) sb.TrackColor = Panel;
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
        static string family, displayFamily;
        static bool Installed(string name)
        {
            try { using (InstalledFontCollection fc = new InstalledFontCollection()) foreach (FontFamily ff in fc.Families) if (string.Equals(ff.Name, name, StringComparison.OrdinalIgnoreCase)) return true; }
            catch { }
            return false;
        }
        // Segoe UI Variable (Windows 11) tem desenho óptico próprio para texto pequeno; no Windows 10 cai no Segoe UI.
        public static string Family
        {
            get { if (family == null) family = Installed("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI"; return family; }
        }
        static string semi;
        // semibold de verdade (o FontStyle só tem regular e bold); dá hierarquia sem o peso pesado do negrito
        public static Font FS(float pt) { return FSU((float)Math.Round(pt * TextScale, 1)); }   // acompanha o "tamanho do texto"
        public static Font FSU(float pt)   // tamanho fixo (títulos, botões)
        {
            if (semi == null) semi = Installed("Segoe UI Semibold") ? "Segoe UI Semibold" : "";
            if (semi == "") return F(pt, FontStyle.Bold);
            string key = "SEMI|" + pt;
            lock (fonts)
            {
                Font f;
                if (!fonts.TryGetValue(key, out f)) { try { f = new Font(semi, pt, FontStyle.Regular, GraphicsUnit.Point); } catch { f = F(pt, FontStyle.Bold); } fonts[key] = f; }
                return f;
            }
        }
        // números grandes: peso leve, como em gráficos de revista
        public static Font Display(float pt)
        {
            if (displayFamily == null) displayFamily = Installed("Segoe UI Semibold") ? "Segoe UI Semibold" : (Installed("Segoe UI Variable Display") ? "Segoe UI Variable Display" : Family);
            string key = "DISP|" + pt;
            lock (fonts)
            {
                Font f;
                if (!fonts.TryGetValue(key, out f)) { try { f = new Font(displayFamily, pt, FontStyle.Regular, GraphicsUnit.Point); } catch { f = F(pt, FontStyle.Regular); } fonts[key] = f; }
                return f;
            }
        }
        public static Font F(float pt, FontStyle st)
        {
            string key = pt + "|" + (int)st;
            lock (fonts)
            {
                Font f;
                if (!fonts.TryGetValue(key, out f))
                {
                    try { f = new Font(Family, pt, st, GraphicsUnit.Point); } catch { f = new Font(FontFamily.GenericSansSerif, pt, st, GraphicsUnit.Point); }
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
            if (rad > MaxRadius && Math.Min(r.Width, r.Height) > Px(20)) rad = MaxRadius;   // v4.1: cantos quase retos; só itens pequenos (pontos, interruptores) ficam redondos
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
        // igual ao Draw, mas escolhe como cortar: caminhos perdem o meio (C:\Users\...\Pasta), nomes perdem o fim
        public static void DrawTrim(Graphics g, string s, Font f, Color c, Rectangle r, StringAlignment h, StringAlignment v, StringTrimming trim)
        {
            if (g == null || f == null || r.Width <= 0 || r.Height <= 0) return;
            try
            {
                using (StringFormat sf = new StringFormat(StringFormatFlags.NoWrap))
                using (SolidBrush b = new SolidBrush(c))
                {
                    sf.Alignment = h; sf.LineAlignment = v; sf.Trimming = trim;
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
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern uint ExtractIconEx(string lpszFile, int nIconIndex, IntPtr[] phiconLarge, IntPtr[] phiconSmall, uint nIcons);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr hIcon);

        static readonly Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

        static Bitmap ExtractIndexed(string raw)
        {
            string iconPath;
            int iconIndex;
            if (!UninstallRegistry.ParseDisplayIcon(raw, out iconPath, out iconIndex)) return null;
            if (string.IsNullOrEmpty(iconPath) || !File.Exists(iconPath)) return null;
            string ext = (Path.GetExtension(iconPath) ?? "").ToLowerInvariant();
            if (ext != ".exe" && ext != ".dll" && ext != ".ico" && ext != ".icl" && ext != ".cpl" && ext != ".mun") return null;

            IntPtr[] large = new IntPtr[1];
            IntPtr[] small = new IntPtr[1];
            try
            {
                uint count = ExtractIconEx(iconPath, iconIndex, large, small, 1);
                IntPtr chosen = large[0] != IntPtr.Zero ? large[0] : small[0];
                if (count > 0 && chosen != IntPtr.Zero)
                {
                    using (Icon ic = Icon.FromHandle(chosen)) return ic.ToBitmap();
                }
            }
            catch { }
            finally
            {
                if (large[0] != IntPtr.Zero) try { DestroyIcon(large[0]); } catch { }
                if (small[0] != IntPtr.Zero) try { DestroyIcon(small[0]); } catch { }
            }
            return null;
        }

        static Bitmap LoadImageIcon(string imgPath)
        {
            try
            {
                FileInfo fi = new FileInfo(imgPath);
                if (!fi.Exists || fi.Length <= 0 || fi.Length > 4L * 1048576L) return null;
                byte[] bytes;
                using (FileStream fs = new FileStream(imgPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    bytes = new byte[fi.Length];
                    int read = 0;
                    while (read < bytes.Length)
                    {
                        int n = fs.Read(bytes, read, bytes.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                }
                using (MemoryStream ms = new MemoryStream(bytes))
                using (Image img = Image.FromStream(ms))
                {
                    int sz = 32;
                    Bitmap bmp = new Bitmap(sz, sz);
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.Clear(Color.Transparent);
                        double scale = Math.Min((double)sz / img.Width, (double)sz / img.Height);
                        int dw = Math.Max(1, (int)Math.Round(img.Width * scale));
                        int dh = Math.Max(1, (int)Math.Round(img.Height * scale));
                        g.DrawImage(img, (sz - dw) / 2, (sz - dh) / 2, dw, dh);
                    }
                    return bmp;
                }
            }
            catch { return null; }
        }

        public static Bitmap Get(string path, bool isDir)
        {
            if (!Ctx.IsWindows) return null;
            if (!isDir && !string.IsNullOrEmpty(path))
            {
                string cleanImg = path.Trim().Trim('"');
                try
                {
                    string ext = (Path.GetExtension(cleanImg) ?? "").ToLowerInvariant();
                    if ((ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp") && File.Exists(cleanImg))
                    {
                        string imgKey = "::IMG::" + cleanImg;
                        lock (cache)
                        {
                            Bitmap cachedImg;
                            if (cache.TryGetValue(imgKey, out cachedImg)) return cachedImg;
                            Bitmap loaded = LoadImageIcon(cleanImg);
                            cache[imgKey] = loaded;
                            return loaded;
                        }
                    }
                }
                catch { }

                string parsedPath = ""; int parsedIdx = 0;
                bool hasIndex = path.IndexOf(',') >= 0 && UninstallRegistry.ParseDisplayIcon(path, out parsedPath, out parsedIdx);
                if (hasIndex)
                {
                    string idxKey = "::IDX::" + parsedPath + "," + parsedIdx;
                    lock (cache)
                    {
                        Bitmap cachedBmp;
                        if (cache.TryGetValue(idxKey, out cachedBmp)) return cachedBmp;
                        Bitmap extracted = ExtractIndexed(path);
                        if (extracted != null) { cache[idxKey] = extracted; return extracted; }
                        cache[idxKey] = null;
                    }
                    path = parsedPath;
                }
            }
            string key;
            uint attrs = 0;
            uint flags = 0x100 | 0x0; // SHGFI_ICON | SHGFI_LARGEICON
            bool realFile = false;
            if (isDir)
            {
                key = "::DIR::";
                attrs = 0x10; // FILE_ATTRIBUTE_DIRECTORY
                flags |= 0x10; // SHGFI_USEFILEATTRIBUTES
            }
            else
            {
                string resolved = ResolveFile(path);
                if (!string.IsNullOrEmpty(resolved))
                {
                    key = resolved;
                    path = resolved;
                    realFile = true;
                }
                else
                {
                    string ext = "";
                    try { ext = Path.GetExtension(path ?? ""); } catch { }
                    key = "::EXT::" + (ext != "" ? ext.ToLowerInvariant() : ".bin");
                    attrs = 0x80; // FILE_ATTRIBUTE_NORMAL
                    flags |= 0x10 | 0x1; // SHGFI_USEFILEATTRIBUTES | SHGFI_SMALLICON
                    path = "dummy" + (ext != "" ? ext : ".bin");
                }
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
                    if (realFile)
                    {
                        SHFILEINFO sh2 = new SHFILEINFO();
                        if (SHGetFileInfo(path, 0, ref sh2, (uint)Marshal.SizeOf(sh2), 0x100 | 0x1) != IntPtr.Zero && sh2.hIcon != IntPtr.Zero)
                        {
                            using (Icon ic = Icon.FromHandle(sh2.hIcon)) bmp = ic.ToBitmap();
                            DestroyIcon(sh2.hIcon);
                            cache[key] = bmp;
                            return bmp;
                        }
                        try
                        {
                            using (Icon assoc = Icon.ExtractAssociatedIcon(path))
                            {
                                if (assoc != null) { bmp = assoc.ToBitmap(); cache[key] = bmp; return bmp; }
                            }
                        }
                        catch { }
                    }
                }
                catch { }
                cache[key] = null;
                return null;
            }
        }

        static string ResolveFile(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            string p = raw.Trim().Trim('"');
            try { if (p.IndexOf('%') >= 0) p = Environment.ExpandEnvironmentVariables(p); } catch { }
            try
            {
                if (File.Exists(p))
                {
                    string ext = (Path.GetExtension(p) ?? "").ToLowerInvariant();
                    if (ext == ".exe" || ext == ".lnk" || ext == ".ico" || ext == ".cpl" || ext == ".msc" || ext == ".scr" || ext == ".bat" || ext == ".cmd" || ext == ".url")
                        return p;
                }
                if (p.IndexOf('\\') < 0 && p.IndexOf('/') < 0)
                {
                    string name = p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? p : p + ".exe";
                    string[] dirs = {
                        Environment.SystemDirectory,
                        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps")
                    };
                    foreach (string d in dirs)
                    {
                        if (string.IsNullOrEmpty(d)) continue;
                        string cand = Path.Combine(d, name);
                        if (File.Exists(cand)) return cand;
                    }
                }
            }
            catch { }
            return null;
        }
    }
}

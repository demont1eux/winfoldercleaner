using System;
using System.IO;

namespace WinFolderCleanerApp
{
    // Travas fixas: o que o Windows precisa para funcionar nunca é apagado, não importa o que a tela mande.
    public static class Guard
    {
        static string F(Environment.SpecialFolder f) { return Norm(Environment.GetFolderPath(f)); }
        static string Norm(string p) { return string.IsNullOrEmpty(p) ? "" : p.Trim().Replace('/', '\\').TrimEnd(new[] { '\\' }); }
        static bool Same(string a, string b) { return b != "" && a.Equals(b, StringComparison.OrdinalIgnoreCase); }
        static bool Under(string a, string b) { return b != "" && (Same(a, b) || a.StartsWith(b + "\\", StringComparison.OrdinalIgnoreCase)); }
        static string Join(string a, string b) { return a == "" ? "" : a + "\\" + b; }

        static string Local() { return F(Environment.SpecialFolder.LocalApplicationData); }
        static string Roaming() { return F(Environment.SpecialFolder.ApplicationData); }
        static string LocalLow() { string l = Local(); int i = l.LastIndexOf('\\'); return i > 0 ? l.Substring(0, i) + "\\LocalLow" : ""; }

        // pastas do sistema e dados críticos: nem elas nem nada dentro delas pode ser apagado pela análise de pastas
        public static bool IsSystem(string path)
        {
            string p = Norm(path);
            if (p == "") return false;
            if (Under(p, Join(Local(), "Packages")) || Under(p, Join(Local(), "Microsoft")) || Under(p, Join(Roaming(), "Microsoft")) || Under(p, Join(LocalLow(), "Microsoft"))) return true;
            if (Under(p, Join(F(Environment.SpecialFolder.UserProfile), ".ssh"))) return true;
            if (Under(p, Norm(Environment.GetEnvironmentVariable("ProgramFiles"))) || Under(p, Norm(Environment.GetEnvironmentVariable("ProgramFiles(x86)")))) return true;
            string pd = Norm(Environment.GetEnvironmentVariable("ProgramData"));
            if (Under(p, Join(pd, "Microsoft")) || Under(p, Join(pd, "Package Cache"))) return true;
            string win = Norm(Environment.GetEnvironmentVariable("SystemRoot"));
            if (Under(p, win) && !Under(p, Join(win, "Temp"))) return true;
            string sysDrive = win.Length >= 2 ? win.Substring(0, 2) : "C:";
            if (Under(p, sysDrive + "\\Recovery") || Under(p, sysDrive + "\\$Recycle.Bin") || Under(p, sysDrive + "\\System Volume Information") || Under(p, sysDrive + "\\Boot") || Under(p, sysDrive + "\\Users\\Default")) return true;
            return false;
        }

        // pastas-raiz: o conteúdo pode ser limpo, mas a pasta em si precisa continuar existindo
        public static bool IsRoot(string path)
        {
            string p = Norm(path);
            if (p.Length <= 2) return true; // raiz de disco
            string win = Norm(Environment.GetEnvironmentVariable("SystemRoot"));
            string sysDrive = win.Length >= 2 ? win.Substring(0, 2) : "C:";
            string[] roots = {
                Norm(Path.GetTempPath()), Join(Local(), "Temp"), Join(win, "Temp"),
                Local(), Roaming(), LocalLow(), F(Environment.SpecialFolder.UserProfile), F(Environment.SpecialFolder.DesktopDirectory),
                F(Environment.SpecialFolder.MyDocuments), F(Environment.SpecialFolder.MyPictures), F(Environment.SpecialFolder.MyVideos),
                F(Environment.SpecialFolder.MyMusic), F(Environment.SpecialFolder.Recent),
                sysDrive + "\\Users", Norm(Environment.GetEnvironmentVariable("ProgramData")),
                Norm(Environment.GetEnvironmentVariable("ProgramFiles")), Norm(Environment.GetEnvironmentVariable("ProgramFiles(x86)")), win };
            foreach (string r in roots) if (Same(p, r)) return true;
            return false;
        }

        public static bool IsLink(string path)
        {
            try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; } catch { return false; }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Lista permanente de pastas que o programa NUNCA apaga nem limpa (ex.: cache de um app que você quer manter).
    public static class Protect
    {
        static readonly string Sep = Path.DirectorySeparatorChar.ToString();
        static readonly HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static volatile string[] snap = new string[0];

        public static string FilePath() { return AppPaths.File("protegidos.txt"); }
        static Protect() { Load(); }

        static string Norm(string p)
        {
            if (string.IsNullOrEmpty(p)) return "";
            p = p.Trim().Trim(new[] { '"' }).Replace('/', Path.DirectorySeparatorChar);
            return p.TrimEnd(new[] { Path.DirectorySeparatorChar });
        }
        public static void Load()
        {
            lock (set)
            {
                set.Clear();
                try { if (File.Exists(FilePath())) foreach (string l in File.ReadAllLines(FilePath())) { string n = Norm(l); if (n != "") set.Add(n); } } catch { }
                snap = set.ToArray();
            }
        }
        static void Save()
        {
            try { Directory.CreateDirectory(Path.GetDirectoryName(FilePath())); File.WriteAllLines(FilePath(), snap.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray()); } catch { }
        }
        public static bool Add(string path)
        {
            string n = Norm(path); if (n == "") return false;
            bool added; lock (set) { added = set.Add(n); snap = set.ToArray(); }
            if (added) Save();
            return added;
        }
        public static bool Remove(string path)
        {
            string n = Norm(path); bool rem;
            lock (set) { rem = set.Remove(n); snap = set.ToArray(); }
            if (rem) Save();
            return rem;
        }
        public static string[] All() { return snap.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray(); }
        public static int Count { get { return snap.Length; } }
        public static bool Has(string path) { string n = Norm(path); foreach (string s in snap) if (string.Equals(s, n, StringComparison.OrdinalIgnoreCase)) return true; return false; }
        // o caminho é protegido ou está dentro de uma pasta protegida
        public static bool Covers(string path)
        {
            string[] a = snap; if (a.Length == 0) return false;
            string n = Norm(path); if (n == "") return false;
            foreach (string s in a) if (n.Equals(s, StringComparison.OrdinalIgnoreCase) || n.StartsWith(s + Sep, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        // existe algo protegido DENTRO do caminho (apagar o caminho apagaria o protegido)
        public static bool Inside(string path)
        {
            string[] a = snap; if (a.Length == 0) return false;
            string n = Norm(path); if (n == "") return false;
            foreach (string s in a) if (s.StartsWith(n + Sep, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        public static bool Blocks(string path) { return Covers(path) || Inside(path); }
    }
}

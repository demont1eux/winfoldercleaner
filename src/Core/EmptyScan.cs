using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    public class CachePick { public Entry E; public CacheDir Dir; }

    // Procura pastas que não têm nenhum arquivo (nem nas subpastas)
    public static class EmptyScan
    {
        public class Result { public List<string> Dirs = new List<string>(); public int Skipped; }

        sealed class Cx { public string Win = "", Pf = "", Pf86 = ""; public HashSet<string> AppRoots; public int Skipped; }

        public static Result Find(string[] roots)
        {
            Cx c = new Cx();
            c.Win = (Environment.GetEnvironmentVariable("SystemRoot") ?? "").ToLowerInvariant();
            c.Pf = (Environment.GetEnvironmentVariable("ProgramFiles") ?? "").ToLowerInvariant();
            c.Pf86 = (Environment.GetEnvironmentVariable("ProgramFiles(x86)") ?? "").ToLowerInvariant();
            c.AppRoots = new HashSet<string>(Scanner.AppDataRoots().Select(x => x.TrimEnd('\\', '/')), StringComparer.OrdinalIgnoreCase);
            Result res = new Result();
            foreach (string root in roots)
            {
                if (!Directory.Exists(root)) continue;
                Walk(new DirectoryInfo(root), res.Dirs, c, 0, true);
            }
            res.Skipped = c.Skipped;
            res.Dirs = res.Dirs.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList();
            return res;
        }

        static bool IsSystem(string path, Cx c)
        {
            string l = path.ToLowerInvariant().TrimEnd('\\', '/');
            // Guard.IsSystem já protege Windows, Program Files, AppData\Local\Microsoft, AppData\Local\Packages, etc.
            // Não bloqueamos \appdata\ inteiro para permitir limpar pastas vazias em Temp/caches específicos.
            if (Guard.IsSystem(path) || Guard.IsRoot(path)) return true;
            if (c.Win != "" && (l == c.Win || l.StartsWith(c.Win + "\\")) && !l.StartsWith(c.Win + "\\temp\\")) return true;
            if (c.Pf != "" && (l == c.Pf || l.StartsWith(c.Pf + "\\"))) return true;
            if (c.Pf86 != "" && (l == c.Pf86 || l.StartsWith(c.Pf86 + "\\"))) return true;
            if (l.Contains("system volume information") || l.Contains("$recycle.bin")) return true;
            try
            {
                string par = Path.GetDirectoryName(path);
                if (par != null && c.AppRoots.Contains(par.TrimEnd('\\', '/')))
                {
                    string n = Path.GetFileName(l);
                    if (n == "microsoft" || n == "packages" || n == "windowsapps") return true;
                }
            }
            catch { }
            return false;
        }

        // devolve true se a árvore inteira não tem arquivos. Adiciona em "found" as pastas vazias mais altas.
        static bool Walk(DirectoryInfo d, List<string> found, Cx c, int depth, bool isRoot)
        {
            if (depth > 60) return false;
            FileSystemInfo[] kids;
            try { kids = d.GetFileSystemInfos(); } catch { return false; }
            bool empty = true;
            List<string> emptyKids = new List<string>();
            foreach (FileSystemInfo k in kids)
            {
                FileAttributes at;
                try { at = k.Attributes; } catch { empty = false; continue; }
                if ((at & FileAttributes.Directory) == 0 || (at & FileAttributes.ReparsePoint) != 0) { empty = false; continue; }
                DirectoryInfo sub = (DirectoryInfo)k;
                bool subEmpty = Walk(sub, found, c, depth + 1, false);
                if (subEmpty && (IsSystem(sub.FullName, c) || Protect.Blocks(sub.FullName))) { subEmpty = false; c.Skipped++; }
                if (subEmpty) emptyKids.Add(sub.FullName); else empty = false;
            }
            if (empty && !isRoot) return true;
            found.AddRange(emptyKids);
            return false;
        }

        // apaga de baixo para cima, sem recursão cega (se alguém criou um arquivo no meio tempo, a pasta fica)
        public static int DeleteTree(string dir)
        {
            int n = 0;
            try
            {
                // reverificação no momento de apagar: o que foi listado pode ter mudado (ou ter sido protegido) desde a busca
                if (Guard.IsSystem(dir) || Guard.IsRoot(dir) || Protect.Blocks(dir) || Guard.IsLink(dir)) return 0;
                foreach (string s in Directory.GetDirectories(dir))
                {
                    try { if ((File.GetAttributes(s) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                    n += DeleteTree(s);
                }
                try { File.SetAttributes(dir, FileAttributes.Normal); } catch { }
                Directory.Delete(dir);
                n++;
            }
            catch { }
            return n;
        }
    }
}

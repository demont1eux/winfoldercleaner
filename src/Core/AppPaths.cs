using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace WinFolderCleanerApp
{
    // Pasta de configuração do app (%APPDATA%\WinFolderCleaner). Migra automaticamente os arquivos
    // da pasta antiga "AppDataAudit" (protegidos, apps ensinados, pastas recentes) na primeira execução.
    public static class AppPaths
    {
        const string Name = "WinFolderCleaner", OldName = "AppDataAudit";
        public static string OverrideDir = "";
        static string Root() { return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData); }
        static bool migrated;

        public static string Dir()
        {
            if (!string.IsNullOrEmpty(OverrideDir))
            {
                try { Directory.CreateDirectory(OverrideDir); } catch { }
                return OverrideDir;
            }
            Migrate();
            return Path.Combine(Root(), Name);
        }
        public static string File(string name) { return Path.Combine(Dir(), name); }

        static void Migrate()
        {
            if (migrated) return; migrated = true;
            try
            {
                string oldDir = Path.Combine(Root(), OldName), newDir = Path.Combine(Root(), Name);
                if (!Directory.Exists(oldDir)) return;
                Directory.CreateDirectory(newDir);
                foreach (string f in Directory.GetFiles(oldDir, "*.txt"))
                {
                    string dest = Path.Combine(newDir, Path.GetFileName(f));
                    if (!System.IO.File.Exists(dest)) System.IO.File.Copy(f, dest);
                }
            }
            catch { }
        }
    }
}

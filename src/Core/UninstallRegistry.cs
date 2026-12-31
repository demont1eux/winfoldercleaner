using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace WinFolderCleanerApp
{
    // Leitura completa das chaves Uninstall do Registro (HKLM/HKCU × 64/32 bits),
    // parsing seguro de UninstallString / DisplayIcon / InstallDate e detecção de entradas quebradas.
    public static class UninstallRegistry
    {
        const string UninstallSubKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        static readonly Regex MsiGuidRegex = new Regex(@"\{[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\}");

        public static List<InstalledProgram> LoadAll()
        {
            List<InstalledProgram> result = new List<InstalledProgram>();
            if (!Ctx.IsWindows) return result;

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ScanHive(RegistryHive.LocalMachine, RegistryView.Registry64, ProgramOrigin.Hklm64, result, seen);
            ScanHive(RegistryHive.LocalMachine, RegistryView.Registry32, ProgramOrigin.Hklm32, result, seen);
            ScanHive(RegistryHive.CurrentUser, RegistryView.Registry64, ProgramOrigin.Hkcu64, result, seen);
            ScanHive(RegistryHive.CurrentUser, RegistryView.Registry32, ProgramOrigin.Hkcu32, result, seen);

            return result.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static void ScanHive(RegistryHive hive, RegistryView view, ProgramOrigin origin, List<InstalledProgram> into, HashSet<string> seen)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey root = baseKey.OpenSubKey(UninstallSubKey, false))
                {
                    if (root == null) return;
                    string[] subNames = root.GetSubKeyNames();
                    for (int i = 0; i < subNames.Length; i++)
                    {
                        string keyName = subNames[i];
                        try
                        {
                            using (RegistryKey s = root.OpenSubKey(keyName, false))
                            {
                                if (s == null) continue;
                                string name = Convert.ToString(s.GetValue("DisplayName") ?? "").Trim();
                                if (name == "") continue;

                                InstalledProgram p = new InstalledProgram();
                                p.Name = name;
                                p.Publisher = Convert.ToString(s.GetValue("Publisher") ?? "").Trim();
                                p.Version = Convert.ToString(s.GetValue("DisplayVersion") ?? "").Trim();
                                p.InstallDateRaw = Convert.ToString(s.GetValue("InstallDate") ?? "").Trim();
                                p.InstallDate = ParseInstallDate(p.InstallDateRaw);
                                p.InstallLocation = NormalizeDir(Convert.ToString(s.GetValue("InstallLocation") ?? ""));
                                p.UninstallString = Convert.ToString(s.GetValue("UninstallString") ?? "").Trim();
                                p.QuietUninstallString = Convert.ToString(s.GetValue("QuietUninstallString") ?? "").Trim();
                                p.DisplayIcon = Convert.ToString(s.GetValue("DisplayIcon") ?? "").Trim();
                                p.ParentKeyName = Convert.ToString(s.GetValue("ParentKeyName") ?? "").Trim();
                                p.ReleaseType = Convert.ToString(s.GetValue("ReleaseType") ?? "").Trim();
                                p.RegistryKeyName = keyName;
                                p.RegistrySubKey = UninstallSubKey + "\\" + keyName;
                                p.Hive = hive;
                                p.View = view;
                                p.Origin = origin;
                                p.Is64Bit = (view == RegistryView.Registry64);
                                p.IsUserScope = (hive == RegistryHive.CurrentUser);
                                p.FullRegistryPath = RegBackup.BuildDisplayPath(hive, view, p.RegistrySubKey);
                                p.Id = p.FullRegistryPath;

                                object estObj = s.GetValue("EstimatedSize");
                                if (estObj != null)
                                {
                                    long kb = 0;
                                    try { kb = Convert.ToInt64(estObj); } catch { }
                                    if (kb > 0) p.EstimatedSizeBytes = kb * 1024L;
                                }

                                p.IsSystemComponent = ReadDwordBool(s, "SystemComponent");
                                p.WindowsInstaller = ReadDwordBool(s, "WindowsInstaller");
                                p.NoRemove = ReadDwordBool(s, "NoRemove");
                                p.IsUpdate = !string.IsNullOrEmpty(p.ParentKeyName) || IsUpdateReleaseType(p.ReleaseType);

                                // HKCU pode espelhar a mesma entrada entre visões 64 e 32 bits
                                string dedupKey = (p.IsUserScope ? "U|" : "M|") + p.RegistryKeyName + "|" + p.Name + "|" + p.Version + "|" + p.UninstallString;
                                if (!seen.Add(dedupKey)) continue;

                                p.InferredLocation = InferInstallFolder(p.UninstallString, p.DisplayIcon);
                                DetectBroken(p, File.Exists, Directory.Exists);
                                into.Add(p);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        static bool ReadDwordBool(RegistryKey k, string valueName)
        {
            object o = k.GetValue(valueName);
            if (o == null) return false;
            try { return Convert.ToInt32(o) == 1; } catch { return false; }
        }

        static bool IsUpdateReleaseType(string rt)
        {
            if (string.IsNullOrEmpty(rt)) return false;
            return rt.Equals("Update", StringComparison.OrdinalIgnoreCase) ||
                   rt.Equals("Hotfix", StringComparison.OrdinalIgnoreCase) ||
                   rt.Equals("Security Update", StringComparison.OrdinalIgnoreCase) ||
                   rt.Equals("ServicePack", StringComparison.OrdinalIgnoreCase) ||
                   rt.Equals("Update Rollup", StringComparison.OrdinalIgnoreCase);
        }

        static string NormalizeDir(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string s = raw.Trim().Trim(new[] { '"' });
            try { if (s.IndexOf('%') >= 0) s = Environment.ExpandEnvironmentVariables(s); } catch { }
            s = s.Replace('/', '\\');
            while (s.EndsWith("\\") && s.Length > 3) s = s.TrimEnd('\\');
            return s;
        }

        public static DateTime? ParseInstallDate(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            string s = raw.Trim();
            if (s.Length == 8)
            {
                int y, m, d;
                if (int.TryParse(s.Substring(0, 4), out y) &&
                    int.TryParse(s.Substring(4, 2), out m) &&
                    int.TryParse(s.Substring(6, 2), out d))
                {
                    if (y >= 1990 && y <= 2100 && m >= 1 && m <= 12 && d >= 1 && d <= 31)
                    {
                        try { return new DateTime(y, m, d); } catch { }
                    }
                }
            }
            DateTime dt;
            if (DateTime.TryParse(s, out dt) && dt.Year >= 1990 && dt.Year <= 2100) return dt.Date;
            return null;
        }

        public static bool ParseDisplayIcon(string raw, out string path, out int index)
        {
            path = "";
            index = 0;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim();
            if (s.StartsWith("\""))
            {
                int q = s.IndexOf('"', 1);
                if (q > 1)
                {
                    path = s.Substring(1, q - 1).Trim();
                    string rest = s.Substring(q + 1).Trim();
                    if (rest.StartsWith(",")) int.TryParse(rest.Substring(1).Trim(), out index);
                }
                else
                {
                    path = s.Trim(new[] { '"' });
                }
            }
            else
            {
                int comma = s.LastIndexOf(',');
                if (comma > 0)
                {
                    int parsed;
                    if (int.TryParse(s.Substring(comma + 1).Trim(), out parsed))
                    {
                        path = s.Substring(0, comma).Trim();
                        index = parsed;
                    }
                    else
                    {
                        path = s;
                    }
                }
                else
                {
                    path = s;
                }
            }
            try { if (path.IndexOf('%') >= 0) path = Environment.ExpandEnvironmentVariables(path); } catch { }
            return path != "";
        }

        public static UninstallCommand SplitCommand(string raw, bool isWindowsInstaller)
        {
            UninstallCommand cmd = new UninstallCommand();
            cmd.Raw = raw ?? "";
            if (string.IsNullOrWhiteSpace(raw)) return cmd;

            string s = raw.Trim();
            try { if (s.IndexOf('%') >= 0) s = Environment.ExpandEnvironmentVariables(s); } catch { }

            if (s.StartsWith("\""))
            {
                int q = s.IndexOf('"', 1);
                if (q > 1)
                {
                    cmd.Exe = s.Substring(1, q - 1).Trim();
                    cmd.Args = s.Substring(q + 1).Trim();
                }
                else
                {
                    cmd.Exe = s.Trim(new[] { '"' });
                }
            }
            else
            {
                int splitAt = -1;
                string[] exts = new string[] { ".exe", ".msi", ".bat", ".cmd", ".com" };
                for (int i = 0; i < exts.Length; i++)
                {
                    int idx = s.IndexOf(exts[i], StringComparison.OrdinalIgnoreCase);
                    while (idx >= 0)
                    {
                        int end = idx + exts[i].Length;
                        if (end == s.Length || char.IsWhiteSpace(s[end]))
                        {
                            splitAt = end;
                            break;
                        }
                        idx = s.IndexOf(exts[i], end, StringComparison.OrdinalIgnoreCase);
                    }
                    if (splitAt > 0) break;
                }

                if (splitAt > 0)
                {
                    cmd.Exe = s.Substring(0, splitAt).Trim();
                    cmd.Args = s.Substring(splitAt).Trim();
                }
                else
                {
                    int sp = s.IndexOf(' ');
                    if (sp > 0)
                    {
                        cmd.Exe = s.Substring(0, sp).Trim();
                        cmd.Args = s.Substring(sp + 1).Trim();
                    }
                    else
                    {
                        cmd.Exe = s;
                    }
                }
            }

            string exeName = "";
            try { exeName = Path.GetFileName(cmd.Exe); } catch { }
            if (isWindowsInstaller ||
                exeName.Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase) ||
                exeName.Equals("msiexec", StringComparison.OrdinalIgnoreCase))
            {
                Match m = MsiGuidRegex.Match(s);
                if (m.Success)
                {
                    cmd.IsMsi = true;
                    cmd.MsiProductCode = m.Value;
                    cmd.Exe = "msiexec.exe";
                    cmd.Args = "/X " + m.Value;
                    cmd.ExeExists = true;
                    return cmd;
                }
            }

            try
            {
                cmd.ExeExists = !string.IsNullOrEmpty(cmd.Exe) && File.Exists(cmd.Exe);
            }
            catch { cmd.ExeExists = false; }

            return cmd;
        }

        public static string InferInstallFolder(string uninstallString, string displayIcon)
        {
            string[] candidates = new string[2];
            UninstallCommand uc = SplitCommand(uninstallString, false);
            if (!uc.IsMsi && !string.IsNullOrEmpty(uc.Exe)) candidates[0] = uc.Exe;

            string iconPath;
            int iconIdx;
            if (ParseDisplayIcon(displayIcon, out iconPath, out iconIdx))
                candidates[1] = iconPath;

            for (int i = 0; i < candidates.Length; i++)
            {
                string f = candidates[i];
                if (string.IsNullOrEmpty(f)) continue;
                if (f.IndexOf(':') < 0) continue;
                string dir = "";
                try { dir = Path.GetDirectoryName(f); } catch { }
                if (string.IsNullOrEmpty(dir)) continue;
                string norm = UninstallGuard.NormalizePath(dir);
                if (norm == "") continue;
                if (!UninstallGuard.IsBlockedSystemOrRoot(norm))
                    return norm;
            }
            return "";
        }

        public static void DetectBroken(InstalledProgram app, Func<string, bool> fileExists, Func<string, bool> dirExists)
        {
            if (app == null) return;
            app.IsBroken = false;
            app.BrokenReason = "";

            string primaryCmd = !string.IsNullOrWhiteSpace(app.UninstallString) ? app.UninstallString : app.QuietUninstallString;
            if (string.IsNullOrWhiteSpace(primaryCmd))
            {
                if (!app.NoRemove && !app.IsSystemComponent)
                {
                    app.IsBroken = true;
                    app.BrokenReason = "Nenhum comando de desinstalação registrado.";
                }
                return;
            }

            UninstallCommand cmd = SplitCommand(primaryCmd, app.WindowsInstaller);
            if (cmd.IsMsi) return;

            bool exeFound = false;
            if (!string.IsNullOrEmpty(cmd.Exe))
            {
                if (cmd.Exe.IndexOf('\\') < 0 && cmd.Exe.IndexOf('/') < 0)
                {
                    // Comando simples (ex.: "msiexec" ou exe no PATH): não marca como quebrado só por não ter caminho completo
                    exeFound = true;
                }
                else
                {
                    try { exeFound = fileExists != null && fileExists(cmd.Exe); } catch { exeFound = false; }
                }
            }

            bool hasLoc = !string.IsNullOrWhiteSpace(app.InstallLocation);
            bool locExists = !hasLoc || (dirExists != null && dirExists(app.InstallLocation));

            if (!exeFound)
            {
                app.IsBroken = true;
                if (!locExists)
                    app.BrokenReason = "O desinstalador e a pasta de instalação não existem mais.";
                else
                    app.BrokenReason = "Executável do desinstalador não encontrado: " + cmd.Exe;
            }
            else if (hasLoc && !locExists && !app.IsSystemComponent)
            {
                // Pasta sumiu mas o exe ainda pode existir (ex.: cache) — sinaliza revisão
                app.BrokenReason = "A pasta de instalação registrada não existe mais.";
            }
        }

        public static bool EntryStillExists(InstalledProgram app)
        {
            if (app == null || !Ctx.IsWindows) return false;
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(app.Hive, app.View))
                using (RegistryKey k = baseKey.OpenSubKey(app.RegistrySubKey, false))
                {
                    return k != null;
                }
            }
            catch { return false; }
        }
    }
}

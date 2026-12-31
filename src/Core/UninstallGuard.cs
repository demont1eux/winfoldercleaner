using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace WinFolderCleanerApp
{
    // Validador próprio e restrito para o Desinstalador.
    // NÃO afrouxa nem altera Core/Guard.cs: as abas Pastas/Scanner/Armazenamento continuam bloqueando Program Files.
    // Aqui, pastas diretas de aplicativos (ex.: C:\Program Files\NomeDoApp, %LOCALAPPDATA%\NomeDoApp,
    // %ProgramData%\NomeDoApp) são permitidas APENAS quando estritamente vinculadas ao app escolhido,
    // sem links/junções, sem proteção do usuário e sem compartilhamento com outro programa instalado.
    public static class UninstallGuard
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHFileOperation(ref SHFILEOPSTRUCT FileOp);

        static readonly string[] ProtectedPfChildren = new string[]
        {
            "WindowsApps",
            "ModifiableWindowsApps",
            "Windows Defender",
            "Windows Defender Advanced Threat Protection",
            "Windows NT",
            "Windows Mail",
            "Windows Media Player",
            "Windows Multimedia Platform",
            "Windows Photo Viewer",
            "Windows Portable Devices",
            "Windows Security",
            "WindowsPowerShell",
            "Internet Explorer",
            "Uninstall Information",
            "Reference Assemblies",
            "MSBuild"
        };

        static readonly string[] ProtectedCommonChildren = new string[]
        {
            "Microsoft Shared",
            "System",
            "Services"
        };

        static string Env(string name)
        {
            try { return Environment.GetEnvironmentVariable(name) ?? ""; } catch { return ""; }
        }

        static string Folder(Environment.SpecialFolder f)
        {
            try { return Environment.GetFolderPath(f) ?? ""; } catch { return ""; }
        }

        public static string NormalizePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            string p = path.Trim().Trim(new[] { '"' });
            try { if (p.IndexOf('%') >= 0) p = Environment.ExpandEnvironmentVariables(p); } catch { }
            p = p.Replace('/', '\\');
            if (p.StartsWith(@"\\?\")) p = p.Substring(4);
            try
            {
                if (IsDriveRootOrAbsoluteWindows(p) && !p.StartsWith(@"\\") && !ContainsParentTraversal(p))
                    p = Path.GetFullPath(p);
            }
            catch { }
            while (p.EndsWith("\\") && p.Length > 3)
                p = p.TrimEnd('\\');
            if (p.Length == 2 && char.IsLetter(p[0]) && p[1] == ':')
                p = p + "\\";
            return p;
        }

        static bool IsDriveRootOrAbsoluteWindows(string p)
        {
            return p.Length >= 3 && char.IsLetter(p[0]) && p[1] == ':' && p[2] == '\\';
        }

        static bool ContainsParentTraversal(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return false;
            string[] parts = raw.Replace('/', '\\').Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
                if (parts[i] == "..") return true;
            return false;
        }

        static string StripSlash(string p)
        {
            if (string.IsNullOrEmpty(p)) return "";
            return p.TrimEnd('\\');
        }

        static bool Same(string a, string b)
        {
            string na = StripSlash(a), nb = StripSlash(b);
            return nb != "" && na.Equals(nb, StringComparison.OrdinalIgnoreCase);
        }

        static bool Under(string a, string b)
        {
            string na = StripSlash(a), nb = StripSlash(b);
            return nb != "" && (na.Equals(nb, StringComparison.OrdinalIgnoreCase) || na.StartsWith(nb + "\\", StringComparison.OrdinalIgnoreCase));
        }

        static bool StrictlyUnder(string a, string b)
        {
            string na = StripSlash(a), nb = StripSlash(b);
            return nb != "" && na.StartsWith(nb + "\\", StringComparison.OrdinalIgnoreCase);
        }

        static int RelativeDepth(string child, string parent)
        {
            string nc = StripSlash(child), np = StripSlash(parent);
            if (np == "" || !nc.StartsWith(np + "\\", StringComparison.OrdinalIgnoreCase)) return -1;
            string rel = nc.Substring(np.Length + 1);
            if (rel == "") return 0;
            return rel.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries).Length;
        }

        static string Join(string a, string b)
        {
            string na = StripSlash(a);
            return na == "" ? "" : na + "\\" + b;
        }

        static string SystemDriveOf(string win)
        {
            string w = StripSlash(win);
            if (w.Length >= 2 && char.IsLetter(w[0]) && w[1] == ':') return w.Substring(0, 2);
            return "C:";
        }

        static string LocalAppData() { return NormalizePath(Folder(Environment.SpecialFolder.LocalApplicationData)); }
        static string RoamingAppData() { return NormalizePath(Folder(Environment.SpecialFolder.ApplicationData)); }
        static string LocalLowAppData()
        {
            string l = StripSlash(LocalAppData());
            int idx = l.LastIndexOf('\\');
            return idx > 2 ? l.Substring(0, idx) + "\\LocalLow" : "";
        }

        static string[] ProgramFilesRoots()
        {
            List<string> roots = new List<string>();
            AddUnique(roots, NormalizePath(Env("ProgramFiles")));
            AddUnique(roots, NormalizePath(Env("ProgramW6432")));
            AddUnique(roots, NormalizePath(Env("ProgramFiles(x86)")));
            string sd = SystemDriveOf(NormalizePath(Env("SystemRoot")));
            AddUnique(roots, sd + "\\Program Files");
            AddUnique(roots, sd + "\\Program Files (x86)");
            return roots.ToArray();
        }

        static void AddUnique(List<string> list, string val)
        {
            string n = StripSlash(val);
            if (n == "") return;
            foreach (string s in list) if (StripSlash(s).Equals(n, StringComparison.OrdinalIgnoreCase)) return;
            list.Add(n);
        }

        public static bool HasLinkInPath(string path)
        {
            string p = NormalizePath(path);
            if (p == "") return false;
            try
            {
                string cur = StripSlash(p);
                while (cur.Length > 3)
                {
                    if ((Directory.Exists(cur) || File.Exists(cur)) && Guard.IsLink(cur))
                        return true;
                    int idx = cur.LastIndexOf('\\');
                    if (idx <= 2) break;
                    cur = cur.Substring(0, idx);
                }
            }
            catch { }
            return false;
        }

        // Verifica se o caminho é uma raiz, pasta de sistema ou área protegida que NUNCA pode ser removida,
        // mesmo em uma desinstalação. Permite pastas de apps diretas (ex.: C:\Program Files\MeuApp,
        // %LOCALAPPDATA%\MeuApp, %APPDATA%\MeuApp, %ProgramData%\MeuApp).
        public static bool IsBlockedSystemOrRoot(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath)) return true;
            string cleaned = rawPath.Trim().Trim(new[] { '"' }).Replace('/', '\\');
            if (cleaned.StartsWith(@"\\") && !cleaned.StartsWith(@"\\?\")) return true; // UNC bloqueado
            if (ContainsParentTraversal(cleaned)) return true;

            string p = NormalizePath(rawPath);
            if (p == "") return true;

            // Somente caminhos absolutos do Windows (X:\...) ou caminhos absolutos POSIX nos testes não-Windows
            bool isWinAbs = IsDriveRootOrAbsoluteWindows(p);
            if (!isWinAbs)
            {
                if (Ctx.IsWindows) return true;
                return true;
            }

            // Raiz de disco (C:\)
            if (StripSlash(p).Length <= 2) return true;

            // Pastas-raiz do Guard
            if (Guard.IsRoot(p)) return true;

            string win = NormalizePath(Env("SystemRoot"));
            if (win == "") win = @"C:\Windows";
            string sd = SystemDriveOf(win);
            string userProfile = NormalizePath(Folder(Environment.SpecialFolder.UserProfile));
            string local = LocalAppData();
            string roaming = RoamingAppData();
            string localLow = LocalLowAppData();
            string pd = NormalizePath(Env("ProgramData"));
            if (pd == "") pd = sd + "\\ProgramData";

            // Windows e tudo dentro dele (System32, SysWOW64, WinSxS, Installer, etc.)
            if (Under(p, win)) return true;

            // Áreas críticas do disco do sistema
            string[] sysAreas = new string[]
            {
                sd + "\\Recovery",
                sd + "\\$Recycle.Bin",
                sd + "\\System Volume Information",
                sd + "\\Boot",
                sd + "\\Users\\Default",
                sd + "\\EFI",
                sd + "\\PerfLogs",
                Join(userProfile, ".ssh"),
                Join(local, "Packages"),
                Join(local, "Microsoft"),
                Join(roaming, "Microsoft"),
                Join(localLow, "Microsoft"),
                Join(pd, "Microsoft"),
                Join(pd, "Package Cache")
            };
            for (int i = 0; i < sysAreas.Length; i++)
                if (Under(p, sysAreas[i])) return true;

            // Raízes exatas que nunca podem ser apagadas (mas suas subpastas de app podem)
            string appDataBase = "";
            if (StripSlash(local).Length > 0)
            {
                int li = StripSlash(local).LastIndexOf('\\');
                if (li > 2) appDataBase = StripSlash(local).Substring(0, li);
            }
            string[] containerRoots = new string[]
            {
                sd + "\\Users",
                userProfile,
                appDataBase,
                local,
                roaming,
                localLow,
                Join(local, "Programs"),
                pd,
                NormalizePath(Folder(Environment.SpecialFolder.DesktopDirectory)),
                NormalizePath(Folder(Environment.SpecialFolder.MyDocuments)),
                NormalizePath(Folder(Environment.SpecialFolder.MyPictures)),
                NormalizePath(Folder(Environment.SpecialFolder.MyVideos)),
                NormalizePath(Folder(Environment.SpecialFolder.MyMusic)),
                NormalizePath(Folder(Environment.SpecialFolder.Recent)),
                Join(userProfile, "Downloads"),
                Join(userProfile, "Saved Games")
            };
            for (int i = 0; i < containerRoots.Length; i++)
                if (Same(p, containerRoots[i])) return true;

            // Program Files / Program Files (x86):
            // - A própria raiz é bloqueada.
            // - Subpastas do próprio Windows são bloqueadas.
            // - Common Files e Common Files\<Fabricante> são bloqueados (Common Files\Microsoft Shared etc. também).
            // - Program Files\<NomeDoApp> (profundidade >= 1) é PERMITIDO!
            string[] pfRoots = ProgramFilesRoots();
            for (int i = 0; i < pfRoots.Length; i++)
            {
                string pf = pfRoots[i];
                if (Same(p, pf)) return true;

                string common = Join(pf, "Common Files");
                if (Same(p, common)) return true;
                if (StrictlyUnder(p, common))
                {
                    for (int c = 0; c < ProtectedCommonChildren.Length; c++)
                        if (Under(p, Join(common, ProtectedCommonChildren[c]))) return true;
                    // Common Files\<Fabricante> sem pasta de app específica não pode ser apagado inteiro
                    if (RelativeDepth(p, common) < 2) return true;
                    return false;
                }

                if (StrictlyUnder(p, pf))
                {
                    for (int c = 0; c < ProtectedPfChildren.Length; c++)
                        if (Under(p, Join(pf, ProtectedPfChildren[c]))) return true;
                    return false;
                }
            }

            // Garantia explícita: se estiver sob Local, Roaming, LocalLow, Local\Programs ou ProgramData
            // (profundidade >= 1 e já passou pelos bloqueios de Microsoft/Packages/Package Cache acima), é permitido.
            return false;
        }

        public static bool IsSharedWithOtherApp(string candidatePath, InstalledProgram current, IEnumerable<InstalledProgram> allPrograms)
        {
            if (allPrograms == null) return false;
            string cand = NormalizePath(candidatePath);
            if (cand == "") return false;
            string curId = current != null ? (current.Id ?? "") : "";
            string curReg = current != null ? (current.FullRegistryPath ?? "") : "";

            foreach (InstalledProgram other in allPrograms)
            {
                if (other == null) continue;
                if (curId != "" && string.Equals(other.Id, curId, StringComparison.OrdinalIgnoreCase)) continue;
                if (curReg != "" && string.Equals(other.FullRegistryPath, curReg, StringComparison.OrdinalIgnoreCase)) continue;

                string otherFolder = NormalizePath(other.EffectiveFolder);
                if (otherFolder == "") continue;
                if (Under(otherFolder, cand)) return true;
            }
            return false;
        }

        public static GuardCheck ValidateTarget(string targetPath, string allowedAppRoot, InstalledProgram current, IEnumerable<InstalledProgram> allPrograms)
        {
            string target = NormalizePath(targetPath);
            if (target == "") return GuardCheck.Deny("Caminho vazio ou inválido.");

            if (IsBlockedSystemOrRoot(target))
                return GuardCheck.Deny("Bloqueado: esta pasta faz parte do Windows, é uma raiz ou é uma área protegida.");

            if (Protect.Blocks(target))
                return GuardCheck.Deny("Bloqueado: você protegeu esta pasta (ou algo dentro dela) na lista Protegidos.");

            if (HasLinkInPath(target))
                return GuardCheck.Deny("Bloqueado: o caminho contém atalho/junção do sistema (ReparsePoint).");

            if (!string.IsNullOrWhiteSpace(allowedAppRoot))
            {
                string root = NormalizePath(allowedAppRoot);
                if (root == "" || IsBlockedSystemOrRoot(root))
                    return GuardCheck.Deny("Bloqueado: a pasta raiz do programa é inválida ou protegida.");
                if (!Under(target, root))
                    return GuardCheck.Deny("Bloqueado: o caminho está fora da pasta do programa selecionado.");
            }

            if (IsSharedWithOtherApp(target, current, allPrograms))
                return GuardCheck.Deny("Bloqueado: esta pasta é compartilhada com outro programa instalado.");

            return GuardCheck.Allow();
        }

        // Move a pasta/arquivo validado para a Lixeira sem usar Recycle.Trash (que usa Guard.IsSystem).
        public static string TrashValidated(string targetPath, string allowedAppRoot, InstalledProgram current, IEnumerable<InstalledProgram> allPrograms, out bool needsElevation)
        {
            needsElevation = false;
            GuardCheck check = ValidateTarget(targetPath, allowedAppRoot, current, allPrograms);
            if (!check.Allowed) return check.Reason;

            string p = NormalizePath(targetPath);
            if (!Directory.Exists(p) && !File.Exists(p)) return null;

            if (!Ctx.IsWindows)
            {
                try
                {
                    if (Directory.Exists(p)) Directory.Delete(p, true);
                    else File.Delete(p);
                    return null;
                }
                catch (Exception ex) { return ex.Message; }
            }

            try
            {
                SHFILEOPSTRUCT op = new SHFILEOPSTRUCT();
                op.wFunc = 3; // FO_DELETE
                op.pFrom = p + "\0\0";
                // ALLOWUNDO | NOCONFIRMATION | SILENT | NOERRORUI | WANTNUKEWARNING
                op.fFlags = 0x0040 | 0x0010 | 0x0004 | 0x0400 | 0x4000;
                int res = SHFileOperation(ref op);
                if (res == 0 && !op.fAnyOperationsAborted) return null;
                if (res == 5 || res == 0x78)
                {
                    needsElevation = true;
                    return "Sem permissão para mover para a Lixeira (código " + res + "). É necessário administrador.";
                }
                return "Não foi possível mover para a Lixeira (em uso ou bloqueado, código " + res + ").";
            }
            catch (UnauthorizedAccessException)
            {
                needsElevation = true;
                return "Sem permissão para mover para a Lixeira. É necessário administrador.";
            }
            catch (Exception ex) { return ex.Message; }
        }

        public static string TrashValidatedElevated(string targetPath, string allowedAppRoot, InstalledProgram current, IEnumerable<InstalledProgram> allPrograms)
        {
            GuardCheck check = ValidateTarget(targetPath, allowedAppRoot, current, allPrograms);
            if (!check.Allowed) return check.Reason;

            string p = NormalizePath(targetPath);
            if (!Directory.Exists(p) && !File.Exists(p)) return null;
            if (!Ctx.IsWindows) return "Elevação disponível apenas no Windows.";

            string dir = Path.Combine(Path.GetTempPath(), "wfc-trash-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                Directory.CreateDirectory(dir);
                string ps1 = Path.Combine(dir, "lixeira.ps1");
                string rep = Path.Combine(dir, "status.txt");
                string escPath = p.Replace("'", "''");
                string escRep = rep.Replace("'", "''");
                string script =
                    "$ErrorActionPreference = 'Stop'\r\n" +
                    "try {\r\n" +
                    "  Add-Type -AssemblyName Microsoft.VisualBasic\r\n" +
                    "  $target = '" + escPath + "'\r\n" +
                    "  if (Test-Path -LiteralPath $target -PathType Container) {\r\n" +
                    "    [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteDirectory($target, 'OnlyErrorDialogs', 'SendToRecycleBin')\r\n" +
                    "  } elseif (Test-Path -LiteralPath $target -PathType Leaf) {\r\n" +
                    "    [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteFile($target, 'OnlyErrorDialogs', 'SendToRecycleBin')\r\n" +
                    "  }\r\n" +
                    "  Set-Content -LiteralPath '" + escRep + "' -Value 'OK' -Encoding UTF8\r\n" +
                    "} catch {\r\n" +
                    "  Set-Content -LiteralPath '" + escRep + "' -Value ('ERR|' + $_.Exception.Message) -Encoding UTF8\r\n" +
                    "}\r\n";
                File.WriteAllText(ps1, script, new UTF8Encoding(true));

                ProcessStartInfo si = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + ps1 + "\"");
                si.UseShellExecute = true;
                si.Verb = "runas";
                using (Process proc = Process.Start(si))
                {
                    if (proc != null) proc.WaitForExit(120000);
                }

                string status = File.Exists(rep) ? File.ReadAllText(rep).Trim() : "";
                if (status.StartsWith("OK", StringComparison.Ordinal)) return null;
                if (status.StartsWith("ERR|", StringComparison.Ordinal)) return status.Substring(4);
                return "Não foi possível confirmar se a pasta foi movida para a Lixeira.";
            }
            catch (Win32Exception wex) { return Maintenance.Explain(wex); }
            catch (Exception ex) { return ex.Message; }
            finally { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { } }
        }
    }
}

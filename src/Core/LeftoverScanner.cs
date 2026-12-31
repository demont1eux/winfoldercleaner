using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace WinFolderCleanerApp
{
    public enum LeftoverLevel
    {
        Safe = 0,
        Moderate = 1,
        Advanced = 2
    }

    public enum LeftoverKind
    {
        Folder,
        File,
        RegistryKey,
        Service,
        ScheduledTask,
        StartupEntry,
        Shortcut
    }

    public enum ConfidenceLevel
    {
        Low = 0,
        Medium = 1,
        High = 2
    }

    public class LeftoverItem
    {
        public LeftoverKind Kind;
        public LeftoverLevel Level;
        public ConfidenceLevel Confidence;
        public string Target = "";
        public string Title = "";
        public string Reason = "";
        public long SizeBytes;
        public bool Checked;

        public RegistryHive Hive = RegistryHive.CurrentUser;
        public RegistryView View = RegistryView.Registry64;
        public string RegistrySubKey = "";
        public string ServiceName = "";
        public string ServiceImagePath = "";
        public string TaskPath = "";
        public StartupItem StartupRef;

        public string KindLabel
        {
            get
            {
                switch (Kind)
                {
                    case LeftoverKind.Folder: return "Pasta";
                    case LeftoverKind.File: return "Arquivo";
                    case LeftoverKind.RegistryKey: return "Registro";
                    case LeftoverKind.Service: return "Serviço";
                    case LeftoverKind.ScheduledTask: return "Tarefa agendada";
                    case LeftoverKind.StartupEntry: return "Inicialização";
                    case LeftoverKind.Shortcut: return "Atalho";
                    default: return "Item";
                }
            }
        }

        public string ConfidenceLabel
        {
            get
            {
                switch (Confidence)
                {
                    case ConfidenceLevel.High: return "Alta";
                    case ConfidenceLevel.Medium: return "Média";
                    default: return "Baixa";
                }
            }
        }
    }

    // Busca de sobras em 3 níveis (Seguro, Moderado, Avançado): arquivos, registro, serviços,
    // tarefas agendadas, inicialização e atalhos. Só itens de Alta confiança vêm pré-marcados.
    // Nunca segue junções e nunca sugere pasta ou chave compartilhada do mesmo editor.
    public static class LeftoverScanner
    {
        static readonly HashSet<string> GenericContainers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "microsoft", "windows", "google", "adobe", "valve", "steam", "common files", "programs",
            "packages", "temp", "tmp", "cache", "caches", "data", "app", "apps", "software",
            "system", "local", "roaming", "locallow", "programdata", "mozilla", "apple", "intel",
            "nvidia", "amd", "realtek", "oracle", "python", "dotnet", "jetbrains", "autodesk"
        };

        public static string NormToken(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            StringBuilder sb = new StringBuilder();
            foreach (char ch in s.ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            }
            return sb.ToString();
        }

        public static bool IsSharedPublisherContainer(string folderOrKeyName, string publisher, InstalledProgram current, IEnumerable<InstalledProgram> allPrograms)
        {
            string normName = NormToken(folderOrKeyName);
            if (normName == "" || normName.Length < 3) return true;
            if (GenericContainers.Contains(folderOrKeyName.Trim())) return true;

            string normPub = NormToken(publisher);
            string curId = current != null ? (current.Id ?? "") : "";
            string curReg = current != null ? (current.FullRegistryPath ?? "") : "";

            bool looksLikePublisher = normPub.Length >= 4 && (normName == normPub || normPub.Contains(normName) || normName.Contains(normPub));
            if (allPrograms == null) return looksLikePublisher;

            foreach (InstalledProgram other in allPrograms)
            {
                if (other == null) continue;
                if (curId != "" && string.Equals(other.Id, curId, StringComparison.OrdinalIgnoreCase)) continue;
                if (curReg != "" && string.Equals(other.FullRegistryPath, curReg, StringComparison.OrdinalIgnoreCase)) continue;

                string otherPub = NormToken(other.Publisher);
                string otherName = NormToken(other.Name);
                string otherFolder = (other.EffectiveFolder ?? "").ToLowerInvariant();

                if (looksLikePublisher && otherPub.Length >= 4 && otherPub == normPub) return true;
                if (normName.Length >= 4 && (otherName == normName || otherFolder.Contains("\\" + folderOrKeyName.Trim().ToLowerInvariant() + "\\")))
                    return true;
            }
            return false;
        }

        static bool StrictlyInside(string candidatePath, string appRoot)
        {
            string c = UninstallGuard.NormalizePath(candidatePath).TrimEnd('\\');
            string r = UninstallGuard.NormalizePath(appRoot).TrimEnd('\\');
            if (c == "" || r == "") return false;
            return c.Equals(r, StringComparison.OrdinalIgnoreCase) || c.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase);
        }

        static void AddUnique(List<LeftoverItem> list, HashSet<string> seen, LeftoverItem item)
        {
            string key = item.Kind + "|" + item.Target.ToLowerInvariant();
            if (!seen.Add(key)) return;
            item.Checked = (item.Confidence == ConfidenceLevel.High);
            list.Add(item);
        }

        public static List<LeftoverItem> Scan(InstalledProgram app, IList<InstalledProgram> allPrograms, LeftoverLevel maxLevel, Op op)
        {
            List<LeftoverItem> items = new List<LeftoverItem>();
            if (app == null || !Ctx.IsWindows) return items;

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string appNorm = NormToken(app.Name);
            string pubNorm = NormToken(app.Publisher);
            string appFolder = UninstallGuard.NormalizePath(app.EffectiveFolder);
            string exeName = "";
            try
            {
                UninstallCommand uc = UninstallRegistry.SplitCommand(app.UninstallString, app.WindowsInstaller);
                if (!uc.IsMsi && !string.IsNullOrEmpty(uc.Exe)) exeName = Path.GetFileName(uc.Exe);
            }
            catch { }

            if (op != null) { op.Step = "Procurando pastas e arquivos residuais..."; op.Indeterminate = true; }
            ScanFolders(app, allPrograms, appNorm, pubNorm, appFolder, maxLevel, items, seen, op);

            if (op != null && !op.Cancel) { op.Step = "Procurando chaves do Registro..."; }
            ScanRegistry(app, allPrograms, appNorm, pubNorm, exeName, maxLevel, items, seen, op);

            if (op != null && !op.Cancel) { op.Step = "Procurando inicialização e atalhos..."; }
            ScanStartup(app, appFolder, items, seen);
            ScanShortcuts(app, appFolder, items, seen);

            if (maxLevel >= LeftoverLevel.Moderate && op != null && !op.Cancel)
            {
                op.Step = "Procurando serviços e tarefas agendadas...";
                ScanServices(appFolder, items, seen);
                ScanScheduledTasks(appFolder, items, seen);
            }

            return items
                .OrderByDescending(x => (int)x.Confidence)
                .ThenBy(x => (int)x.Level)
                .ThenBy(x => (int)x.Kind)
                .ThenByDescending(x => x.SizeBytes)
                .ToList();
        }

        static void ScanFolders(InstalledProgram app, IList<InstalledProgram> allPrograms, string appNorm, string pubNorm, string appFolder, LeftoverLevel maxLevel, List<LeftoverItem> items, HashSet<string> seen, Op op)
        {
            // Pasta principal residual
            if (!string.IsNullOrEmpty(appFolder) && Directory.Exists(appFolder))
            {
                GuardCheck gc = UninstallGuard.ValidateTarget(appFolder, appFolder, app, allPrograms);
                if (gc.Allowed)
                {
                    AddUnique(items, seen, new LeftoverItem
                    {
                        Kind = LeftoverKind.Folder,
                        Level = LeftoverLevel.Safe,
                        Confidence = ConfidenceLevel.High,
                        Title = Path.GetFileName(appFolder.TrimEnd('\\')),
                        Target = appFolder,
                        Reason = "Pasta de instalação registrada do programa ainda existe.",
                        SizeBytes = QuickDirSize(appFolder, 12000)
                    });
                }
            }

            List<string> roots = new List<string>();
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string pd = Environment.GetEnvironmentVariable("ProgramData") ?? "";
            string localLow = "";
            if (!string.IsNullOrEmpty(local))
            {
                try { localLow = Path.Combine(Path.GetDirectoryName(local), "LocalLow"); } catch { }
            }
            if (!string.IsNullOrEmpty(local) && Directory.Exists(local)) roots.Add(local);
            if (!string.IsNullOrEmpty(local) && Directory.Exists(Path.Combine(local, "Programs"))) roots.Add(Path.Combine(local, "Programs"));
            if (!string.IsNullOrEmpty(roaming) && Directory.Exists(roaming)) roots.Add(roaming);
            if (!string.IsNullOrEmpty(localLow) && Directory.Exists(localLow)) roots.Add(localLow);
            if (!string.IsNullOrEmpty(pd) && Directory.Exists(pd)) roots.Add(pd);

            foreach (string root in roots)
            {
                if (op != null && op.Cancel) return;
                string[] dirs;
                try { dirs = Directory.GetDirectories(root); } catch { continue; }
                foreach (string d in dirs)
                {
                    if (op != null && op.Cancel) return;
                    if (Guard.IsLink(d)) continue;
                    string leaf = Path.GetFileName(d);
                    string leafNorm = NormToken(leaf);
                    if (leafNorm.Length < 4) continue;

                    // Se o nome da pasta coincide exatamente com o app e não é container compartilhado
                    bool exactApp = (appNorm.Length >= 4 && leafNorm == appNorm);
                    bool partialApp = (maxLevel >= LeftoverLevel.Moderate && appNorm.Length >= 6 && (leafNorm.Contains(appNorm) || appNorm.Contains(leafNorm)));

                    if (exactApp || partialApp)
                    {
                        if (IsSharedPublisherContainer(leaf, app.Publisher, app, allPrograms)) continue;
                        GuardCheck gc = UninstallGuard.ValidateTarget(d, d, app, allPrograms);
                        if (!gc.Allowed) continue;
                        AddUnique(items, seen, new LeftoverItem
                        {
                            Kind = LeftoverKind.Folder,
                            Level = exactApp ? LeftoverLevel.Safe : LeftoverLevel.Moderate,
                            Confidence = exactApp ? ConfidenceLevel.High : ConfidenceLevel.Medium,
                            Title = leaf,
                            Target = d,
                            Reason = exactApp
                                ? "Pasta com nome exato do programa em " + Path.GetFileName(root) + "."
                                : "Nome parecido com \"" + app.Name + "\" em " + Path.GetFileName(root) + ".",
                            SizeBytes = QuickDirSize(d, 8000)
                        });
                    }
                    else if (maxLevel >= LeftoverLevel.Moderate && pubNorm.Length >= 4 && leafNorm == pubNorm && !GenericContainers.Contains(leaf))
                    {
                        // Nunca remove a pasta do editor — procura apenas subpasta exata do app dentro dela!
                        string[] subDirs;
                        try { subDirs = Directory.GetDirectories(d); } catch { continue; }
                        foreach (string sd in subDirs)
                        {
                            if (Guard.IsLink(sd)) continue;
                            string subLeaf = Path.GetFileName(sd);
                            string subNorm = NormToken(subLeaf);
                            if (appNorm.Length >= 4 && subNorm == appNorm)
                            {
                                GuardCheck gc = UninstallGuard.ValidateTarget(sd, sd, app, allPrograms);
                                if (!gc.Allowed) continue;
                                AddUnique(items, seen, new LeftoverItem
                                {
                                    Kind = LeftoverKind.Folder,
                                    Level = LeftoverLevel.Moderate,
                                    Confidence = ConfidenceLevel.High,
                                    Title = leaf + "\\" + subLeaf,
                                    Target = sd,
                                    Reason = "Subpasta exata do app dentro da pasta do editor (o pai é preservado).",
                                    SizeBytes = QuickDirSize(sd, 8000)
                                });
                            }
                        }
                    }
                }
            }

            if (maxLevel >= LeftoverLevel.Advanced && appNorm.Length >= 5)
            {
                string tmp = Path.GetTempPath();
                if (!string.IsNullOrEmpty(tmp) && Directory.Exists(tmp))
                {
                    try
                    {
                        foreach (string entry in Directory.GetFileSystemEntries(tmp))
                        {
                            if (op != null && op.Cancel) return;
                            if (Guard.IsLink(entry)) continue;
                            string leaf = Path.GetFileName(entry);
                            string ln = NormToken(leaf);
                            if (ln.Length < 5 || !ln.Contains(appNorm)) continue;
                            bool isDir = Directory.Exists(entry);
                            long sz = 0;
                            if (isDir) sz = QuickDirSize(entry, 3000);
                            else { try { sz = new FileInfo(entry).Length; } catch { } }
                            AddUnique(items, seen, new LeftoverItem
                            {
                                Kind = isDir ? LeftoverKind.Folder : LeftoverKind.File,
                                Level = LeftoverLevel.Advanced,
                                Confidence = ConfidenceLevel.Low,
                                Title = leaf,
                                Target = entry,
                                Reason = "Item em %TEMP% cujo nome contém o nome do app.",
                                SizeBytes = sz
                            });
                        }
                    }
                    catch { }
                }
            }
        }

        static void ScanRegistry(InstalledProgram app, IList<InstalledProgram> allPrograms, string appNorm, string pubNorm, string exeName, LeftoverLevel maxLevel, List<LeftoverItem> items, HashSet<string> seen, Op op)
        {
            if (UninstallRegistry.EntryStillExists(app) && !RegBackup.IsProtectedRegistryKey(app.FullRegistryPath))
            {
                AddUnique(items, seen, new LeftoverItem
                {
                    Kind = LeftoverKind.RegistryKey,
                    Level = LeftoverLevel.Safe,
                    Confidence = ConfidenceLevel.High,
                    Title = app.RegistryKeyName,
                    Target = app.FullRegistryPath,
                    Reason = "Chave de desinstalação ainda presente no Registro.",
                    Hive = app.Hive,
                    View = app.View,
                    RegistrySubKey = app.RegistrySubKey
                });
            }

            Tuple<RegistryHive, RegistryView, string>[] bases = new Tuple<RegistryHive, RegistryView, string>[]
            {
                Tuple.Create(RegistryHive.CurrentUser, RegistryView.Registry64, "Software"),
                Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry64, "SOFTWARE"),
                Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry32, "SOFTWARE")
            };

            foreach (Tuple<RegistryHive, RegistryView, string> b in bases)
            {
                if (op != null && op.Cancel) return;
                try
                {
                    using (RegistryKey bk = RegistryKey.OpenBaseKey(b.Item1, b.Item2))
                    using (RegistryKey sw = bk.OpenSubKey(b.Item3, false))
                    {
                        if (sw == null) continue;
                        foreach (string kn in sw.GetSubKeyNames())
                        {
                            string knNorm = NormToken(kn);
                            if (knNorm.Length < 4) continue;

                            if (appNorm.Length >= 4 && knNorm == appNorm && !IsSharedPublisherContainer(kn, app.Publisher, app, allPrograms))
                            {
                                string sub = b.Item3 + "\\" + kn;
                                string full = RegBackup.BuildDisplayPath(b.Item1, b.Item2, sub);
                                if (!RegBackup.IsProtectedRegistryKey(full))
                                {
                                    AddUnique(items, seen, new LeftoverItem
                                    {
                                        Kind = LeftoverKind.RegistryKey,
                                        Level = LeftoverLevel.Safe,
                                        Confidence = ConfidenceLevel.Medium,
                                        Title = kn,
                                        Target = full,
                                        Reason = "Chave de configuração com o nome exato do programa.",
                                        Hive = b.Item1,
                                        View = b.Item2,
                                        RegistrySubKey = sub
                                    });
                                }
                            }
                            else if (maxLevel >= LeftoverLevel.Moderate && pubNorm.Length >= 4 && knNorm == pubNorm && !GenericContainers.Contains(kn))
                            {
                                using (RegistryKey pubKey = sw.OpenSubKey(kn, false))
                                {
                                    if (pubKey == null) continue;
                                    foreach (string sk in pubKey.GetSubKeyNames())
                                    {
                                        if (NormToken(sk) != appNorm) continue;
                                        string sub = b.Item3 + "\\" + kn + "\\" + sk;
                                        string full = RegBackup.BuildDisplayPath(b.Item1, b.Item2, sub);
                                        if (!RegBackup.IsProtectedRegistryKey(full))
                                        {
                                            AddUnique(items, seen, new LeftoverItem
                                            {
                                                Kind = LeftoverKind.RegistryKey,
                                                Level = LeftoverLevel.Moderate,
                                                Confidence = ConfidenceLevel.High,
                                                Title = kn + "\\" + sk,
                                                Target = full,
                                                Reason = "Subchave exata do programa dentro da chave do editor (a chave pai é preservada).",
                                                Hive = b.Item1,
                                                View = b.Item2,
                                                RegistrySubKey = sub
                                            });
                                        }
                                    }
                                }
                            }
                        }

                        if (maxLevel >= LeftoverLevel.Moderate && !string.IsNullOrEmpty(exeName))
                        {
                            string apSub = b.Item3 + @"\Microsoft\Windows\CurrentVersion\App Paths\" + exeName;
                            using (RegistryKey ap = bk.OpenSubKey(apSub, false))
                            {
                                if (ap != null)
                                {
                                    string full = RegBackup.BuildDisplayPath(b.Item1, b.Item2, apSub);
                                    AddUnique(items, seen, new LeftoverItem
                                    {
                                        Kind = LeftoverKind.RegistryKey,
                                        Level = LeftoverLevel.Moderate,
                                        Confidence = ConfidenceLevel.Medium,
                                        Title = @"App Paths\" + exeName,
                                        Target = full,
                                        Reason = "Atalho de execução associado a " + exeName + ".",
                                        Hive = b.Item1,
                                        View = b.Item2,
                                        RegistrySubKey = apSub
                                    });
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            if (maxLevel >= LeftoverLevel.Advanced && !string.IsNullOrEmpty(exeName))
            {
                string clSub = @"Software\Classes\Applications\" + exeName;
                try
                {
                    using (RegistryKey bk = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
                    using (RegistryKey k = bk.OpenSubKey(clSub, false))
                    {
                        if (k != null)
                        {
                            string full = RegBackup.BuildDisplayPath(RegistryHive.CurrentUser, RegistryView.Registry64, clSub);
                            AddUnique(items, seen, new LeftoverItem
                            {
                                Kind = LeftoverKind.RegistryKey,
                                Level = LeftoverLevel.Advanced,
                                Confidence = ConfidenceLevel.Low,
                                Title = @"Classes\Applications\" + exeName,
                                Target = full,
                                Reason = "Associação opcional de arquivo/execução para " + exeName + ".",
                                Hive = RegistryHive.CurrentUser,
                                View = RegistryView.Registry64,
                                RegistrySubKey = clSub
                            });
                        }
                    }
                }
                catch { }
            }
        }

        static void ScanStartup(InstalledProgram app, string appFolder, List<LeftoverItem> items, HashSet<string> seen)
        {
            if (string.IsNullOrEmpty(appFolder)) return;
            try
            {
                foreach (StartupItem s in SysInfo.Startup())
                {
                    if (string.IsNullOrEmpty(s.Exe)) continue;
                    if (StrictlyInside(s.Exe, appFolder))
                    {
                        AddUnique(items, seen, new LeftoverItem
                        {
                            Kind = LeftoverKind.StartupEntry,
                            Level = LeftoverLevel.Safe,
                            Confidence = ConfidenceLevel.High,
                            Title = s.Name,
                            Target = s.Command,
                            Reason = "Entrada de inicialização aponta para dentro da pasta do app.",
                            StartupRef = s
                        });
                    }
                }
            }
            catch { }
        }

        static void ScanShortcuts(InstalledProgram app, string appFolder, List<LeftoverItem> items, HashSet<string> seen)
        {
            if (string.IsNullOrEmpty(appFolder)) return;
            string[] roots = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)
            };

            foreach (string r in roots)
            {
                if (string.IsNullOrEmpty(r) || !Directory.Exists(r)) continue;
                Stack<string> st = new Stack<string>();
                st.Push(r);
                while (st.Count > 0)
                {
                    string d = st.Pop();
                    if (Guard.IsLink(d)) continue;
                    try { foreach (string sub in Directory.GetDirectories(d)) if (!Guard.IsLink(sub)) st.Push(sub); } catch { }
                    string[] lnks;
                    try { lnks = Directory.GetFiles(d, "*.lnk"); } catch { continue; }
                    foreach (string lnk in lnks)
                    {
                        string tgt = ShellLink.ResolveTarget(lnk);
                        if (string.IsNullOrEmpty(tgt)) continue;
                        if (StrictlyInside(tgt, appFolder))
                        {
                            AddUnique(items, seen, new LeftoverItem
                            {
                                Kind = LeftoverKind.Shortcut,
                                Level = LeftoverLevel.Safe,
                                Confidence = ConfidenceLevel.High,
                                Title = Path.GetFileName(lnk),
                                Target = lnk,
                                Reason = "Destino do atalho aponta para " + tgt,
                                SizeBytes = 0
                            });
                        }
                    }
                }
            }
        }

        static void ScanServices(string appFolder, List<LeftoverItem> items, HashSet<string> seen)
        {
            if (string.IsNullOrEmpty(appFolder)) return;
            try
            {
                using (RegistryKey bk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey svcs = bk.OpenSubKey(@"SYSTEM\CurrentControlSet\Services", false))
                {
                    if (svcs == null) return;
                    foreach (string sn in svcs.GetSubKeyNames())
                    {
                        try
                        {
                            using (RegistryKey sk = svcs.OpenSubKey(sn, false))
                            {
                                if (sk == null) continue;
                                string img = Convert.ToString(sk.GetValue("ImagePath") ?? "").Trim();
                                if (img == "") continue;
                                if (RegBackup.IsProtectedService(sn, img)) continue;
                                UninstallCommand cmd = UninstallRegistry.SplitCommand(img, false);
                                if (!string.IsNullOrEmpty(cmd.Exe) && StrictlyInside(cmd.Exe, appFolder))
                                {
                                    AddUnique(items, seen, new LeftoverItem
                                    {
                                        Kind = LeftoverKind.Service,
                                        Level = LeftoverLevel.Moderate,
                                        Confidence = ConfidenceLevel.High,
                                        Title = sn,
                                        Target = sn + " (" + cmd.Exe + ")",
                                        Reason = "Serviço aponta para executável dentro da pasta do app (backup .reg antes de remover).",
                                        ServiceName = sn,
                                        ServiceImagePath = img
                                    });
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        static void ScanScheduledTasks(string appFolder, List<LeftoverItem> items, HashSet<string> seen)
        {
            if (string.IsNullOrEmpty(appFolder)) return;
            try
            {
                ProcessStartInfo si = new ProcessStartInfo("schtasks.exe", "/Query /FO CSV /V");
                si.UseShellExecute = false;
                si.RedirectStandardOutput = true;
                si.CreateNoWindow = true;
                using (Process p = Process.Start(si))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(15000);
                    string[] lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    if (lines.Length < 2) return;
                    List<string> header = ParseCsvLine(lines[0]);
                    int iName = FindCol(header, "TaskName", "Nome da tarefa");
                    int iCmd = FindCol(header, "Task To Run", "Tarefa a ser executada");
                    if (iName < 0 || iCmd < 0) return;

                    for (int i = 1; i < lines.Length; i++)
                    {
                        List<string> cols = ParseCsvLine(lines[i]);
                        if (cols.Count <= Math.Max(iName, iCmd)) continue;
                        string taskName = cols[iName].Trim();
                        string taskRun = cols[iCmd].Trim();
                        if (taskName == "" || taskName.StartsWith(@"\Microsoft\Windows\", StringComparison.OrdinalIgnoreCase)) continue;
                        UninstallCommand cmd = UninstallRegistry.SplitCommand(taskRun, false);
                        if (!string.IsNullOrEmpty(cmd.Exe) && StrictlyInside(cmd.Exe, appFolder))
                        {
                            AddUnique(items, seen, new LeftoverItem
                            {
                                Kind = LeftoverKind.ScheduledTask,
                                Level = LeftoverLevel.Moderate,
                                Confidence = ConfidenceLevel.High,
                                Title = taskName,
                                Target = taskName,
                                Reason = "Tarefa agendada executa arquivo dentro da pasta do app (backup XML antes de remover).",
                                TaskPath = taskName
                            });
                        }
                    }
                }
            }
            catch { }
        }

        static int FindCol(List<string> header, string en, string pt)
        {
            for (int i = 0; i < header.Count; i++)
            {
                string h = header[i].Trim();
                if (h.Equals(en, StringComparison.OrdinalIgnoreCase) || h.Equals(pt, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }

        static List<string> ParseCsvLine(string line)
        {
            List<string> res = new List<string>();
            StringBuilder cur = new StringBuilder();
            bool inQuotes = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (c == '"')
                {
                    if (inQuotes && i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; }
                    else inQuotes = !inQuotes;
                }
                else if (c == ',' && !inQuotes)
                {
                    res.Add(cur.ToString());
                    cur.Length = 0;
                }
                else cur.Append(c);
            }
            res.Add(cur.ToString());
            return res;
        }

        static long QuickDirSize(string root, int maxFiles)
        {
            long sum = 0;
            int seen = 0;
            try
            {
                Stack<string> st = new Stack<string>();
                st.Push(root);
                while (st.Count > 0 && seen < maxFiles)
                {
                    string d = st.Pop();
                    if (Guard.IsLink(d)) continue;
                    try { foreach (string sub in Directory.GetDirectories(d)) if (!Guard.IsLink(sub)) st.Push(sub); } catch { }
                    try
                    {
                        foreach (string f in Directory.GetFiles(d))
                        {
                            seen++;
                            try { sum += new FileInfo(f).Length; } catch { }
                            if (seen >= maxFiles) break;
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return sum;
        }
    }
}

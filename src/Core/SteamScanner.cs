using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace WinFolderCleanerApp
{
    public class SteamGame
    {
        public string AppId = "";
        public string Name = "";
        public string InstallDir = "";
        public string LibraryPath = "";
        public string ManifestPath = "";
        public string GameFolder = "";
        public string ShaderCacheFolder = "";
        public long SizeOnDisk;
        public long ShaderCacheBytes;
        public DateTime? LastUpdated;
        public string IconPath = "";
    }

    // Detecção de jogos Steam via libraryfolders.vdf e appmanifest_*.acf (todas as bibliotecas).
    // Desinstalação oficial via steam://uninstall/<appid>, com limpeza pós-desinstalação apenas se o
    // appmanifest realmente desaparecer. Saves (userdata, Documentos, Saved Games) ficam preservados.
    public static class SteamScanner
    {
        public static string FindSteamPath()
        {
            if (!Ctx.IsWindows) return "";
            Tuple<RegistryHive, RegistryView, string, string>[] lookups = new Tuple<RegistryHive, RegistryView, string, string>[]
            {
                Tuple.Create(RegistryHive.CurrentUser, RegistryView.Registry64, @"Software\Valve\Steam", "SteamPath"),
                Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Valve\Steam", "InstallPath"),
                Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Valve\Steam", "InstallPath")
            };
            for (int i = 0; i < lookups.Length; i++)
            {
                try
                {
                    using (RegistryKey bk = RegistryKey.OpenBaseKey(lookups[i].Item1, lookups[i].Item2))
                    using (RegistryKey k = bk.OpenSubKey(lookups[i].Item3, false))
                    {
                        string val = k == null ? "" : Convert.ToString(k.GetValue(lookups[i].Item4) ?? "").Trim();
                        if (val != "")
                        {
                            val = val.Replace('/', '\\').TrimEnd('\\');
                            if (Directory.Exists(val)) return val;
                        }
                    }
                }
                catch { }
            }
            return "";
        }

        public static List<string> ParseLibraryFolders(string vdfContent, string steamRoot)
        {
            List<string> libs = new List<string>();
            AddLib(libs, steamRoot);

            if (!string.IsNullOrWhiteSpace(vdfContent))
            {
                VdfNode root = VdfParser.Parse(vdfContent);
                VdfNode lf = root.Get("libraryfolders");
                if (lf == null) lf = root;

                for (int i = 0; i < lf.Children.Count; i++)
                {
                    VdfNode child = lf.Children[i];
                    if (child.IsObject)
                    {
                        string path = child.GetString("path");
                        AddLib(libs, path);
                    }
                    else
                    {
                        int idx;
                        if (int.TryParse(child.Name, out idx) && !string.IsNullOrWhiteSpace(child.Value))
                            AddLib(libs, child.Value);
                    }
                }
            }
            return libs;
        }

        static void AddLib(List<string> libs, string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return;
            string p = raw.Trim().Replace('/', '\\').TrimEnd('\\');
            if (p == "") return;
            foreach (string existing in libs)
                if (existing.Equals(p, StringComparison.OrdinalIgnoreCase)) return;
            libs.Add(p);
        }

        // Correção #4: nunca aceitar installdir vazio, "." ou contendo separadores / ".."
        public static string ResolveSafeGameFolder(string libraryPath, string installDir)
        {
            if (string.IsNullOrWhiteSpace(libraryPath) || string.IsNullOrWhiteSpace(installDir)) return "";
            string idir = installDir.Trim();
            if (idir == "." || idir == ".." || idir.IndexOf('\\') >= 0 || idir.IndexOf('/') >= 0 || idir.IndexOf("..") >= 0)
                return "";
            string lib = libraryPath.Trim().Replace('/', '\\').TrimEnd('\\');
            return lib + @"\steamapps\common\" + idir;
        }

        public static SteamGame ParseAppManifest(string acfContent, string libraryPath, string manifestPath)
        {
            if (string.IsNullOrWhiteSpace(acfContent)) return null;
            VdfNode root = VdfParser.Parse(acfContent);
            VdfNode state = root.Get("AppState");
            if (state == null) return null;

            string appId = state.GetString("appid").Trim();
            string name = state.GetString("name").Trim();
            if (appId == "" || name == "") return null;

            SteamGame g = new SteamGame();
            g.AppId = appId;
            g.Name = name;
            g.InstallDir = state.GetString("installdir").Trim();
            g.LibraryPath = (libraryPath ?? "").Trim().Replace('/', '\\').TrimEnd('\\');
            g.ManifestPath = manifestPath ?? "";
            g.GameFolder = ResolveSafeGameFolder(g.LibraryPath, g.InstallDir);
            if (g.LibraryPath != "")
                g.ShaderCacheFolder = g.LibraryPath + @"\steamapps\shadercache\" + appId;

            long sizeVal;
            if (long.TryParse(state.GetString("SizeOnDisk"), out sizeVal) && sizeVal > 0)
                g.SizeOnDisk = sizeVal;

            long unix;
            if (long.TryParse(state.GetString("LastUpdated"), out unix) && unix > 0)
            {
                try { g.LastUpdated = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(unix).ToLocalTime(); }
                catch { }
            }
            return g;
        }

        // Correção #4: só permite limpeza pós-desinstalação se o appmanifest realmente sumiu.
        public static bool CanCleanPostUninstall(string manifestPath)
        {
            if (string.IsNullOrWhiteSpace(manifestPath)) return false;
            return !File.Exists(manifestPath);
        }

        public static bool IsProtectedSavePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            string p = path.Replace('/', '\\').ToLowerInvariant();
            if (p.Contains(@"\steam\userdata")) return true;
            if (p.Contains(@"\documents\") || p.EndsWith(@"\documents")) return true;
            if (p.Contains(@"\documentos\") || p.EndsWith(@"\documentos")) return true;
            if (p.Contains(@"\saved games\") || p.EndsWith(@"\saved games")) return true;
            if (p.Contains(@"\my games\") || p.EndsWith(@"\my games")) return true;
            return false;
        }

        public static bool IsSteamClientProgram(InstalledProgram app)
        {
            if (app == null) return false;
            string name = (app.Name ?? "").Trim();
            string pub = (app.Publisher ?? "").Trim();
            if (name.Equals("Steam", StringComparison.OrdinalIgnoreCase)) return true;
            if (name.Equals("Steam Client", StringComparison.OrdinalIgnoreCase)) return true;
            if (pub.IndexOf("Valve", StringComparison.OrdinalIgnoreCase) >= 0 && name.Equals("Steam", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static List<SteamGame> LoadGames()
        {
            List<SteamGame> result = new List<SteamGame>();
            if (!Ctx.IsWindows) return result;

            string steamRoot = FindSteamPath();
            if (steamRoot == "") return result;

            string vdfPath = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
            string vdfText = "";
            try { if (File.Exists(vdfPath)) vdfText = File.ReadAllText(vdfPath); } catch { }

            List<string> libs = ParseLibraryFolders(vdfText, steamRoot);
            HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string lib in libs)
            {
                string saDir = Path.Combine(lib, "steamapps");
                if (!Directory.Exists(saDir)) continue;
                string[] manifests;
                try { manifests = Directory.GetFiles(saDir, "appmanifest_*.acf"); } catch { continue; }
                foreach (string mf in manifests)
                {
                    try
                    {
                        string acf = File.ReadAllText(mf);
                        SteamGame g = ParseAppManifest(acf, lib, mf);
                        if (g == null) continue;
                        if (!seenIds.Add(g.AppId)) continue;
                        if (g.ShaderCacheFolder != "" && Directory.Exists(g.ShaderCacheFolder))
                            g.ShaderCacheBytes = SafeDirSize(g.ShaderCacheFolder);
                        string exeCandidate = FindMainIcon(steamRoot, g);
                        if (exeCandidate != "") g.IconPath = exeCandidate;
                        result.Add(g);
                    }
                    catch { }
                }
            }

            return result.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static string FindMainIcon(string steamRoot, SteamGame g)
        {
            if (g.GameFolder != "" && Directory.Exists(g.GameFolder))
            {
                try
                {
                    string[] exes = Directory.GetFiles(g.GameFolder, "*.exe");
                    foreach (string e in exes)
                    {
                        string fn = Path.GetFileName(e).ToLowerInvariant();
                        if (fn.Contains("crash") || fn.Contains("unins") || fn.Contains("redist")) continue;
                        return e;
                    }
                }
                catch { }
            }
            string cacheIcon = Path.Combine(steamRoot, "appcache", "librarycache", g.AppId + "_icon.jpg");
            if (File.Exists(cacheIcon)) return cacheIcon;
            return "";
        }

        public static string LaunchSteamUninstall(string appId)
        {
            if (string.IsNullOrWhiteSpace(appId)) return "AppID inválido.";
            string clean = appId.Trim();
            for (int i = 0; i < clean.Length; i++)
                if (!char.IsDigit(clean[i])) return "AppID inválido.";
            if (!Ctx.IsWindows) return "Disponível apenas no Windows.";
            try
            {
                Process.Start(new ProcessStartInfo("steam://uninstall/" + clean) { UseShellExecute = true });
                return null;
            }
            catch (Exception ex) { return "Não foi possível acionar o cliente Steam: " + ex.Message; }
        }

        public static string CleanShaderCache(SteamGame game, out long freed)
        {
            freed = 0;
            if (game == null || string.IsNullOrWhiteSpace(game.ShaderCacheFolder) || string.IsNullOrWhiteSpace(game.AppId))
                return "Pasta de shadercache inválida.";

            string folder = UninstallGuard.NormalizePath(game.ShaderCacheFolder);
            string expectedSuffix = @"\steamapps\shadercache\" + game.AppId;
            if (!folder.EndsWith(expectedSuffix, StringComparison.OrdinalIgnoreCase))
                return "Bloqueado: o caminho não corresponde ao shadercache esperado deste jogo.";

            if (!Directory.Exists(folder)) return null;
            if (UninstallGuard.HasLinkInPath(folder))
                return "Bloqueado: o caminho contém atalho/junção.";

            freed = SafeDirSize(folder);
            bool needsElev;
            string err = UninstallGuard.TrashValidated(folder, folder, null, null, out needsElev);
            if (err == null)
                HistoryLog.Add("Desinstalador", "Limpar shadercache Steam", game.Name, "Sucesso", Fmt.Size(freed), "Movido para a Lixeira (saves preservados)", true, "", "recycle_bin");
            return err;
        }

        static long SafeDirSize(string root)
        {
            long total = 0;
            try
            {
                Stack<string> st = new Stack<string>();
                st.Push(root);
                int files = 0;
                while (st.Count > 0 && files < 15000)
                {
                    string d = st.Pop();
                    if (Guard.IsLink(d)) continue;
                    try { foreach (string sub in Directory.GetDirectories(d)) if (!Guard.IsLink(sub)) st.Push(sub); } catch { }
                    try
                    {
                        foreach (string f in Directory.GetFiles(d))
                        {
                            files++;
                            try { total += new FileInfo(f).Length; } catch { }
                            if (files >= 15000) break;
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return total;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace WinFolderCleanerApp
{
    public enum BrowserItemKind
    {
        Cache,
        ServiceWorkerCache,
        Cookies,
        History
    }

    public class BrowserCleanItem
    {
        public string Id = "";
        public string BrowserName = "";
        public string ProfileName = "";
        public BrowserItemKind Kind;
        public string Title = "";
        public string Warning = "";
        public string[] Paths = new string[0];
        public string[] ProcessNames = new string[0];
        public string IconPath = "";
        public long SizeBytes;
        public int Files;
        public bool DefaultChecked;
        public bool Checked;
        public bool IsOpen;
        public bool Measured;

        public string CategoryLabel
        {
            get
            {
                switch (Kind)
                {
                    case BrowserItemKind.Cache: return "Cache";
                    case BrowserItemKind.ServiceWorkerCache: return "Dados offline";
                    case BrowserItemKind.Cookies: return "Cookies";
                    default: return "Histórico";
                }
            }
        }
    }

    public class FirefoxProfileInfo
    {
        public string Name = "";
        public string RoamingPath = "";
        public string LocalCachePath = "";
    }

    // Limpador de navegadores (Fase 6): Chrome, Edge, Brave, Opera, Opera GX, Vivaldi e Firefox com todos os perfis.
    // Padrão: só Cache marcado. Service Worker\CacheStorage, Cookies e Histórico ficam desmarcados e com aviso.
    // Senhas, favoritos, extensões e places.sqlite (Firefox) são explicitamente protegidos.
    // Navegador aberto: avisa e nunca encerra sozinho.
    public static class BrowserCleaner
    {
        static readonly HashSet<string> ProtectedFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Login Data", "Login Data For Account", "Web Data", "Bookmarks", "Bookmarks.bak",
            "Preferences", "Secure Preferences", "key4.db", "key3.db", "logins.json",
            "places.sqlite", "places.sqlite-wal", "places.sqlite-shm",
            "extensions.json", "addons.json", "favicons.sqlite", "favicons.sqlite-wal", "favicons.sqlite-shm"
        };

        static readonly string[] ProtectedDirMarkers = new string[]
        {
            @"\Extensions",
            @"\Local Extension Settings",
            @"\Sync Extension Settings",
            @"\Managed Extension Settings"
        };

        public static bool IsProtectedBrowserFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return true;
            string p = path.Replace('/', '\\');
            string leaf = "";
            try { leaf = Path.GetFileName(p); } catch { }
            if (ProtectedFileNames.Contains(leaf)) return true;
            for (int i = 0; i < ProtectedDirMarkers.Length; i++)
            {
                string m = ProtectedDirMarkers[i];
                if (p.EndsWith(m, StringComparison.OrdinalIgnoreCase) || p.IndexOf(m + "\\", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        public static Dictionary<string, string> ParseChromiumProfiles(string localStateJson)
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(localStateJson)) return result;
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(localStateJson);
                if (root == null || !root.ContainsKey("profile")) return result;
                Dictionary<string, object> prof = root["profile"] as Dictionary<string, object>;
                if (prof == null || !prof.ContainsKey("info_cache")) return result;
                Dictionary<string, object> cache = prof["info_cache"] as Dictionary<string, object>;
                if (cache == null) return result;
                foreach (KeyValuePair<string, object> kv in cache)
                {
                    Dictionary<string, object> meta = kv.Value as Dictionary<string, object>;
                    string name = kv.Key;
                    if (meta != null && meta.ContainsKey("name") && meta["name"] != null)
                    {
                        string n = Convert.ToString(meta["name"]).Trim();
                        if (n != "") name = n;
                    }
                    result[kv.Key] = name;
                }
            }
            catch { }
            return result;
        }

        public static List<FirefoxProfileInfo> ParseFirefoxProfilesIni(string iniText, string appDataFirefoxDir, string localAppDataFirefoxDir)
        {
            List<FirefoxProfileInfo> list = new List<FirefoxProfileInfo>();
            if (string.IsNullOrWhiteSpace(iniText)) return list;

            string curName = "", curPath = "";
            bool isRelative = true, inProfile = false;

            Action flush = delegate
            {
                if (!inProfile || string.IsNullOrWhiteSpace(curPath)) return;
                string norm = curPath.Replace('/', '\\').Trim();
                string roaming = isRelative ? Path.Combine(appDataFirefoxDir ?? "", norm) : norm;
                string leaf = Path.GetFileName(roaming.TrimEnd('\\'));
                string local = !string.IsNullOrEmpty(localAppDataFirefoxDir) && leaf != ""
                    ? Path.Combine(localAppDataFirefoxDir, "Profiles", leaf)
                    : roaming;
                list.Add(new FirefoxProfileInfo
                {
                    Name = string.IsNullOrWhiteSpace(curName) ? leaf : curName,
                    RoamingPath = roaming,
                    LocalCachePath = local
                });
            };

            string[] lines = iniText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    flush();
                    inProfile = line.StartsWith("[Profile", StringComparison.OrdinalIgnoreCase);
                    curName = ""; curPath = ""; isRelative = true;
                    continue;
                }
                if (!inProfile) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim();
                string v = line.Substring(eq + 1).Trim();
                if (k.Equals("Name", StringComparison.OrdinalIgnoreCase)) curName = v;
                else if (k.Equals("Path", StringComparison.OrdinalIgnoreCase)) curPath = v;
                else if (k.Equals("IsRelative", StringComparison.OrdinalIgnoreCase)) isRelative = (v == "1");
            }
            flush();
            return list;
        }

        public static bool IsBrowserRunning(string[] processNames)
        {
            if (processNames == null || processNames.Length == 0 || !Ctx.IsWindows) return false;
            for (int i = 0; i < processNames.Length; i++)
            {
                try
                {
                    Process[] ps = Process.GetProcessesByName(processNames[i]);
                    bool any = ps != null && ps.Length > 0;
                    if (ps != null) foreach (Process p in ps) try { p.Dispose(); } catch { }
                    if (any) return true;
                }
                catch { }
            }
            return false;
        }

        class BrowserDef
        {
            public string Name;
            public string UserDataDir;
            public string LocalCacheRoot; // usado pelo Opera
            public string[] ProcNames;
            public bool SingleProfile;
        }

        public static string ResolveBrowserExe(string browserName, string[] procNames)
        {
            if (procNames != null)
            {
                for (int i = 0; i < procNames.Length; i++)
                {
                    if (string.IsNullOrWhiteSpace(procNames[i])) continue;
                    string resolved = SysInfo.ResolveAppExe(procNames[i] + ".exe");
                    if (!string.IsNullOrEmpty(resolved) && File.Exists(resolved)) return resolved;
                }
            }

            string pf = Environment.GetEnvironmentVariable("ProgramFiles") ?? "";
            string pf86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)") ?? "";
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) ?? "";
            string[] bases = new string[] { pf, pf86, local, Path.Combine(local, "Programs") };

            string n = (browserName ?? "").ToLowerInvariant();
            string[] rels;
            if (n.Contains("chrome")) rels = new string[] { @"Google\Chrome\Application\chrome.exe" };
            else if (n.Contains("edge")) rels = new string[] { @"Microsoft\Edge\Application\msedge.exe" };
            else if (n.Contains("brave")) rels = new string[] { @"BraveSoftware\Brave-Browser\Application\brave.exe" };
            else if (n.Contains("vivaldi")) rels = new string[] { @"Vivaldi\Application\vivaldi.exe" };
            else if (n.Contains("opera gx")) rels = new string[] { @"Opera GX\opera.exe", @"Opera GX\launcher.exe" };
            else if (n.Contains("opera")) rels = new string[] { @"Opera\opera.exe", @"Opera\launcher.exe" };
            else if (n.Contains("firefox")) rels = new string[] { @"Mozilla Firefox\firefox.exe" };
            else return "";

            for (int i = 0; i < bases.Length; i++)
            {
                if (string.IsNullOrEmpty(bases[i])) continue;
                for (int j = 0; j < rels.Length; j++)
                {
                    try
                    {
                        string cand = Path.Combine(bases[i], rels[j]);
                        if (File.Exists(cand)) return cand;
                    }
                    catch { }
                }
            }
            return "";
        }

        public static List<BrowserCleanItem> DiscoverAndMeasure()
        {
            List<BrowserCleanItem> items = new List<BrowserCleanItem>();
            if (!Ctx.IsWindows) return items;

            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

            BrowserDef[] defs = new BrowserDef[]
            {
                new BrowserDef { Name = "Google Chrome", UserDataDir = Path.Combine(local, "Google", "Chrome", "User Data"), ProcNames = new string[] { "chrome" } },
                new BrowserDef { Name = "Microsoft Edge", UserDataDir = Path.Combine(local, "Microsoft", "Edge", "User Data"), ProcNames = new string[] { "msedge" } },
                new BrowserDef { Name = "Brave", UserDataDir = Path.Combine(local, "BraveSoftware", "Brave-Browser", "User Data"), ProcNames = new string[] { "brave" } },
                new BrowserDef { Name = "Vivaldi", UserDataDir = Path.Combine(local, "Vivaldi", "User Data"), ProcNames = new string[] { "vivaldi" } },
                new BrowserDef { Name = "Opera", UserDataDir = Path.Combine(roaming, "Opera Software", "Opera Stable"), LocalCacheRoot = Path.Combine(local, "Opera Software", "Opera Stable"), ProcNames = new string[] { "opera" }, SingleProfile = true },
                new BrowserDef { Name = "Opera GX", UserDataDir = Path.Combine(roaming, "Opera Software", "Opera GX Stable"), LocalCacheRoot = Path.Combine(local, "Opera Software", "Opera GX Stable"), ProcNames = new string[] { "opera" }, SingleProfile = true }
            };

            foreach (BrowserDef b in defs)
            {
                if (!Directory.Exists(b.UserDataDir)) continue;
                bool isOpen = IsBrowserRunning(b.ProcNames);

                if (b.SingleProfile)
                {
                    AddChromiumProfileItems(items, b, b.UserDataDir, b.LocalCacheRoot, "Padrão", isOpen);
                    continue;
                }

                Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                string ls = Path.Combine(b.UserDataDir, "Local State");
                try { if (File.Exists(ls)) names = ParseChromiumProfiles(File.ReadAllText(ls, Encoding.UTF8)); } catch { }

                List<string> profDirs = new List<string>();
                string defDir = Path.Combine(b.UserDataDir, "Default");
                if (Directory.Exists(defDir)) profDirs.Add(defDir);
                try
                {
                    foreach (string d in Directory.GetDirectories(b.UserDataDir, "Profile *"))
                        profDirs.Add(d);
                }
                catch { }

                foreach (string pd in profDirs)
                {
                    string folderName = Path.GetFileName(pd);
                    string display;
                    if (!names.TryGetValue(folderName, out display)) display = folderName;
                    AddChromiumProfileItems(items, b, pd, pd, display, isOpen);
                }
            }

            // Firefox
            string ffRoaming = Path.Combine(roaming, "Mozilla", "Firefox");
            string ffLocal = Path.Combine(local, "Mozilla", "Firefox");
            string iniPath = Path.Combine(ffRoaming, "profiles.ini");
            if (File.Exists(iniPath))
            {
                bool ffOpen = IsBrowserRunning(new string[] { "firefox" });
                try
                {
                    List<FirefoxProfileInfo> fps = ParseFirefoxProfilesIni(File.ReadAllText(iniPath, Encoding.UTF8), ffRoaming, ffLocal);
                    foreach (FirefoxProfileInfo fp in fps)
                        AddFirefoxProfileItems(items, fp, ffOpen);
                }
                catch { }
            }

            foreach (BrowserCleanItem it in items)
                MeasureItem(it);

            return items.Where(x => x.SizeBytes > 0 || x.Kind == BrowserItemKind.Cache).ToList();
        }

        static void AddChromiumProfileItems(List<BrowserCleanItem> items, BrowserDef b, string profDir, string cacheBase, string profName, bool isOpen)
        {
            string cb = !string.IsNullOrEmpty(cacheBase) && Directory.Exists(cacheBase) ? cacheBase : profDir;
            List<string> cachePaths = new List<string>();
            string[] cacheSubs = new string[] { @"Cache\Cache_Data", "Cache", "Code Cache", "GPUCache", "GrShaderCache", "DawnCache", "DawnGraphiteCache", "ShaderCache" };
            foreach (string s in cacheSubs) AddIfExists(cachePaths, Path.Combine(cb, s));
            if (cb != profDir)
                foreach (string s in cacheSubs) AddIfExists(cachePaths, Path.Combine(profDir, s));

            string iconPath = ResolveBrowserExe(b.Name, b.ProcNames);
            if (cachePaths.Count > 0)
            {
                items.Add(new BrowserCleanItem
                {
                    Id = b.Name + "|" + profName + "|cache",
                    BrowserName = b.Name,
                    ProfileName = profName,
                    Kind = BrowserItemKind.Cache,
                    Title = "Cache de navegação",
                    Warning = "Seguro limpar. O navegador recria ao abrir páginas. Senhas, favoritos e extensões não são tocados.",
                    Paths = cachePaths.ToArray(),
                    ProcessNames = b.ProcNames,
                    IconPath = iconPath,
                    DefaultChecked = true,
                    Checked = true,
                    IsOpen = isOpen
                });
            }

            // Correção #5: Service Worker\CacheStorage desmarcado por padrão, com aviso!
            string swCache = Path.Combine(profDir, @"Service Worker\CacheStorage");
            if (Directory.Exists(swCache))
            {
                items.Add(new BrowserCleanItem
                {
                    Id = b.Name + "|" + profName + "|sw",
                    BrowserName = b.Name,
                    ProfileName = profName,
                    Kind = BrowserItemKind.ServiceWorkerCache,
                    Title = "Service Worker (CacheStorage)",
                    Warning = "Pode apagar dados offline de sites e aplicativos web (PWAs). Fica desmarcado por padrão.",
                    Paths = new string[] { swCache },
                    ProcessNames = b.ProcNames,
                    IconPath = iconPath,
                    DefaultChecked = false,
                    Checked = false,
                    IsOpen = isOpen
                });
            }

            List<string> cookies = new List<string>();
            AddIfFileExists(cookies, Path.Combine(profDir, @"Network\Cookies"));
            AddIfFileExists(cookies, Path.Combine(profDir, "Cookies"));
            if (cookies.Count > 0)
            {
                items.Add(new BrowserCleanItem
                {
                    Id = b.Name + "|" + profName + "|cookies",
                    BrowserName = b.Name,
                    ProfileName = profName,
                    Kind = BrowserItemKind.Cookies,
                    Title = "Cookies e sessões",
                    Warning = "Atenção: desconecta suas contas e sessões abertas nos sites. Desmarcado por padrão.",
                    Paths = cookies.ToArray(),
                    ProcessNames = b.ProcNames,
                    IconPath = iconPath,
                    DefaultChecked = false,
                    Checked = false,
                    IsOpen = isOpen
                });
            }

            List<string> hist = new List<string>();
            AddIfFileExists(hist, Path.Combine(profDir, "History"));
            AddIfFileExists(hist, Path.Combine(profDir, "Visited Links"));
            AddIfFileExists(hist, Path.Combine(profDir, "Top Sites"));
            if (hist.Count > 0)
            {
                items.Add(new BrowserCleanItem
                {
                    Id = b.Name + "|" + profName + "|history",
                    BrowserName = b.Name,
                    ProfileName = profName,
                    Kind = BrowserItemKind.History,
                    Title = "Histórico de navegação",
                    Warning = "Remove a lista de sites visitados neste perfil. Desmarcado por padrão.",
                    Paths = hist.ToArray(),
                    ProcessNames = b.ProcNames,
                    IconPath = iconPath,
                    DefaultChecked = false,
                    Checked = false,
                    IsOpen = isOpen
                });
            }
        }

        static void AddFirefoxProfileItems(List<BrowserCleanItem> items, FirefoxProfileInfo fp, bool isOpen)
        {
            string iconPath = ResolveBrowserExe("Firefox", new string[] { "firefox" });
            List<string> cachePaths = new List<string>();
            AddIfExists(cachePaths, Path.Combine(fp.LocalCachePath, "cache2"));
            AddIfExists(cachePaths, Path.Combine(fp.LocalCachePath, "startupCache"));
            AddIfExists(cachePaths, Path.Combine(fp.LocalCachePath, "jumpListCache"));
            if (cachePaths.Count > 0)
            {
                items.Add(new BrowserCleanItem
                {
                    Id = "Firefox|" + fp.Name + "|cache",
                    BrowserName = "Firefox",
                    ProfileName = fp.Name,
                    Kind = BrowserItemKind.Cache,
                    Title = "Cache de navegação",
                    Warning = "Seguro limpar. Senhas (key4.db/logins.json), extensões e favoritos (places.sqlite) nunca são tocados.",
                    Paths = cachePaths.ToArray(),
                    ProcessNames = new string[] { "firefox" },
                    IconPath = iconPath,
                    DefaultChecked = true,
                    Checked = true,
                    IsOpen = isOpen
                });
            }

            List<string> cookies = new List<string>();
            AddIfFileExists(cookies, Path.Combine(fp.RoamingPath, "cookies.sqlite"));
            AddIfFileExists(cookies, Path.Combine(fp.RoamingPath, "cookies.sqlite-wal"));
            AddIfFileExists(cookies, Path.Combine(fp.RoamingPath, "cookies.sqlite-shm"));
            if (cookies.Count > 0)
            {
                items.Add(new BrowserCleanItem
                {
                    Id = "Firefox|" + fp.Name + "|cookies",
                    BrowserName = "Firefox",
                    ProfileName = fp.Name,
                    Kind = BrowserItemKind.Cookies,
                    Title = "Cookies e sessões",
                    Warning = "Atenção: desconecta suas contas e sessões nos sites. Desmarcado por padrão.\nNota: o histórico do Firefox fica junto aos favoritos (places.sqlite) e é mantido protegido.",
                    Paths = cookies.ToArray(),
                    ProcessNames = new string[] { "firefox" },
                    IconPath = iconPath,
                    DefaultChecked = false,
                    Checked = false,
                    IsOpen = isOpen
                });
            }
        }

        static void AddIfExists(List<string> list, string dir)
        {
            if (Directory.Exists(dir) && !list.Contains(dir, StringComparer.OrdinalIgnoreCase)) list.Add(dir);
        }

        static void AddIfFileExists(List<string> list, string file)
        {
            if (File.Exists(file) && !IsProtectedBrowserFile(file) && !list.Contains(file, StringComparer.OrdinalIgnoreCase)) list.Add(file);
        }

        static void MeasureItem(BrowserCleanItem it)
        {
            long total = 0; int count = 0;
            foreach (string p in it.Paths)
            {
                if (File.Exists(p))
                {
                    count++;
                    try { total += new FileInfo(p).Length; } catch { }
                }
                else if (Directory.Exists(p))
                {
                    Stack<string> st = new Stack<string>();
                    st.Push(p);
                    while (st.Count > 0)
                    {
                        string d = st.Pop();
                        if (Guard.IsLink(d)) continue;
                        try { foreach (string sub in Directory.GetDirectories(d)) if (!Guard.IsLink(sub)) st.Push(sub); } catch { }
                        try
                        {
                            foreach (string f in Directory.GetFiles(d))
                            {
                                if (IsProtectedBrowserFile(f)) continue;
                                count++;
                                try { total += new FileInfo(f).Length; } catch { }
                            }
                        }
                        catch { }
                    }
                }
            }
            it.SizeBytes = total;
            it.Files = count;
            it.Measured = true;
        }

        public static void CleanItems(IList<BrowserCleanItem> chosen, Op op, out long freed, out int skippedOpen, out int skippedErr)
        {
            freed = 0;
            skippedOpen = 0;
            skippedErr = 0;
            if (chosen == null) return;

            foreach (BrowserCleanItem it in chosen)
            {
                if (op != null && op.Cancel) break;
                if (op != null) { op.Step = it.BrowserName + " (" + it.ProfileName + ")"; op.Current = it.Title; }

                // Nunca encerrar navegador sozinho: se aberto, avisa e pula.
                if (IsBrowserRunning(it.ProcessNames))
                {
                    it.IsOpen = true;
                    skippedOpen++;
                    if (op != null) op.Skipped++;
                    continue;
                }

                foreach (string p in it.Paths)
                {
                    if (op != null && op.Cancel) break;
                    if (IsProtectedBrowserFile(p)) continue;

                    if (File.Exists(p))
                    {
                        try
                        {
                            long sz = new FileInfo(p).Length;
                            File.Delete(p);
                            freed += sz;
                            if (op != null) { op.Freed += sz; op.Items++; op.Done += sz; }
                        }
                        catch { skippedErr++; if (op != null) op.Skipped++; }
                    }
                    else if (Directory.Exists(p))
                    {
                        int lk; long fr;
                        Recycle.DeleteCache(p, out lk, out fr, op);
                        freed += fr;
                        skippedErr += lk;
                    }
                }
            }

            HistoryLog.Add("Limpeza", "Limpeza de navegadores", chosen.Count + " item(ns)",
                skippedOpen > 0 ? "Parcial" : "Sucesso", "—",
                Fmt.Size(freed) + " liberados" + (skippedOpen > 0 ? " (" + skippedOpen + " pulados: navegador aberto)" : ""),
                false, "");
        }
    }
}

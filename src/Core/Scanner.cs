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
    public static class Scanner
    {
        // Discos fixos (HD/SSD) prontos para uso. Ignora pen drives, unidades de rede e leitores sem mídia.
        public static DriveInfo[] LocalDrives()
        {
            List<DriveInfo> r = new List<DriveInfo>();
            try { foreach (DriveInfo d in DriveInfo.GetDrives()) { try { if (d.DriveType == DriveType.Fixed && d.IsReady) r.Add(d); } catch { } } } catch { }
            return r.ToArray();
        }
        public static bool IsDriveRoot(string p)
        {
            if (string.IsNullOrEmpty(p)) return false;
            string t = p.TrimEnd('\\', '/');
            return t.Length == 2 && t[1] == ':' && char.IsLetter(t[0]);
        }
        public static string DescribeRoots(string[] roots)
        {
            if (roots.Length > 0 && roots.All(IsDriveRoot))
                return roots.Length == 1 ? "Disco " + roots[0].TrimEnd('\\', '/') + "\\ inteiro" : "Computador inteiro (" + string.Join(", ", roots.Select(r => r.TrimEnd('\\', '/')).ToArray()) + ")";
            return roots.Length == 1 ? roots[0] : "AppData completo (Roaming + Local + LocalLow)";
        }

        public static string[] AppDataRoots()
        {
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            List<string> r = new List<string>();
            if (roaming != "") r.Add(roaming);
            if (local != "") { r.Add(local); try { r.Add(Path.Combine(Path.GetDirectoryName(local), "LocalLow")); } catch { } }
            return r.Where(p => !string.IsNullOrEmpty(p) && Directory.Exists(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        static Profile Detect(string root, Ctx c)
        {
            string l = root.ToLowerInvariant().TrimEnd('\\', '/');
            if (c.Win != "" && (l == c.Win.ToLowerInvariant() || l.StartsWith(c.Win.ToLowerInvariant() + "\\"))) return Profile.System;
            string leaf = Path.GetFileName(l);
            if (l.Contains("appdata") || leaf == "roaming" || leaf == "local" || leaf == "locallow") return Profile.AppData;
            return Profile.Generic;
        }

        public static ScanJob Start(string[] roots, Entry parent)
        {
            ScanJob job = new ScanJob();
            job.Roots = roots; job.Parent = parent;
            Thread t = new Thread(delegate () { try { Run(job); } catch (Exception ex) { job.Error = ex.Message; job.Finished = true; } });
            t.IsBackground = true; t.Priority = ThreadPriority.BelowNormal; t.Start();
            return job;
        }

        static void Run(ScanJob job)
        {
            Stopwatch sw = Stopwatch.StartNew();
            job.Ctx = Ctx.Build();
            Ctx c = job.Ctx;
            job.Profile = Detect(job.Roots[0], c);
            foreach (string root in job.Roots)
            {
                if (job.Cancel) return;
                Profile prof = Detect(root, c);
                string label = job.Roots.Length > 1 || prof == Profile.AppData && job.Parent == null ? Path.GetFileName(root.TrimEnd('\\', '/')) : "";
                IEnumerable<FileSystemInfo> kids;
                try { kids = new DirectoryInfo(root).EnumerateFileSystemInfos().ToList(); }
                catch (Exception ex) { job.Error = ex.Message; continue; }
                foreach (FileSystemInfo fi in kids)
                {
                    Entry e = new Entry();
                    e.Name = fi.Name; e.Path = fi.FullName; e.Base = label; e.Prof = prof;
                    FileAttributes at = 0; try { at = fi.Attributes; } catch { }
                    e.IsJunction = (at & FileAttributes.ReparsePoint) != 0;
                    e.IsDir = (at & FileAttributes.Directory) != 0;
                    try { DateTime w = fi.LastWriteTime; if (w.Year > 1980) { e.LastAny = w; e.Days = Math.Max(0, (int)(DateTime.Now - w).TotalDays); } } catch { }
                    if (!e.IsDir)
                    {
                        try { e.Size = ((FileInfo)fi).Length; } catch { }
                        e.Files = 1;
                    }
                    Identify(e, job);
                    lock (job.Items) job.Items.Add(e);
                }
            }
            Entry[] all = job.Snapshot();
            job.Total = all.Length; job.Listed = true;
            job.Status = "Calculando tamanhos...";
            List<Entry> queue = new List<Entry>(all);
            foreach (Entry e in all.Where(x => !x.IsDir || x.IsJunction)) { queue.Remove(e); Classify(e); e.Done = true; Interlocked.Increment(ref job.DoneCount); }
            int next = 0;
            int workers = Math.Max(2, Math.Min(6, Environment.ProcessorCount));
            List<Thread> ts = new List<Thread>();
            for (int i = 0; i < workers; i++)
            {
                Thread t = new Thread(delegate ()
                {
                    while (!job.Cancel)
                    {
                        Entry e;
                        lock (queue) { if (next >= queue.Count) return; e = queue[next++]; }
                        try { Measure(e, job); Classify(e); } catch { }
                        e.Done = true;
                        Interlocked.Increment(ref job.DoneCount);
                    }
                });
                t.IsBackground = true; t.Start(); ts.Add(t);
            }
            foreach (Thread t in ts) t.Join();
            sw.Stop(); job.Seconds = sw.Elapsed.TotalSeconds;
            job.Status = "Pronto";
            job.Finished = true;
        }

        public static void Remeasure(Entry e, ScanJob job)
        {
            e.Done = false;
            Measure(e, job); Classify(e);
            e.Done = true;
        }

        // ------------------------------------------------------------ identificação
        static bool IsProtected(Entry e, Ctx c)
        {
            string l = e.Path.ToLowerInvariant();
            if (Guard.IsSystem(e.Path) || (e.IsDir && Guard.IsRoot(e.Path))) return true;
            if (c.Win != "" && l.StartsWith(c.Win.ToLowerInvariant())) return true;
            if (c.Pf != "" && l.StartsWith(c.Pf.ToLowerInvariant())) return true;
            if (c.Pf86 != "" && l.StartsWith(c.Pf86.ToLowerInvariant())) return true;
            if (l.Contains("system volume information") || l.Contains("$recycle.bin")) return true;
            if (e.Base != "" && e.IsDir)
            {
                string n = e.Name.ToLowerInvariant();
                if (n == "microsoft" || n == "packages" || n == "windowsapps") return true;
            }
            return false;
        }

        static void Identify(Entry e, ScanJob job)
        {
            Ctx c = job.Ctx; Entry par = job.Parent;
            string nl = e.Name.ToLowerInvariant();
            e.Protected = IsProtected(e, c);
            if (e.Prof == Profile.System)
            {
                e.Protected = true; e.Matched = true; e.App = "Windows"; e.Desc = "Parte do Windows. Não mexa.";
                e.Source = "Pasta do Windows"; return;
            }
            if (e.IsDir && !e.IsJunction)
            {
                if (nl == "node_modules") { e.Regen = true; e.Matched = true; e.Desc = "Dependências de um projeto JavaScript. Recriáveis com npm install."; e.Source = "Nome da pasta"; e.Risk = "Baixo"; }
                else if (ChildKb.IsCacheName(nl)) { e.IsCache = true; e.Kind = "cache"; e.Risk = "Baixo"; e.Matched = true; e.Desc = "Cache ou arquivos temporários. O app recria quando precisar."; e.Source = "Nome da pasta"; }
                else if (ChildKb.IsSaveName(nl)) { e.Kind = "user"; e.Risk = "Alto"; e.Matched = true; e.Desc = "Saves de jogo, mundos ou perfis. NÃO apague sem backup."; e.Source = "Nome da pasta (save)"; }
                else if (ChildKb.IsConfigName(nl)) { e.Kind = "user"; e.Risk = "Alto"; e.Matched = true; e.Desc = "Configurações, preferências ou perfil de programa."; e.Source = "Nome da pasta (config)"; }
            }

            if (par != null)
            {
                string pkey = par.KbKey != "" ? par.KbKey : par.Name.ToLowerInvariant();
                ChildRule cr = ChildKb.Find(pkey, e.Name);
                e.KbKey = par.KbKey; e.App = par.App; e.Owner = par.Owner;
                if (cr != null && e.IsDir)
                {
                    e.Matched = true; e.Desc = cr.Note; e.Source = "Regra de subpasta" + (par.App != "" ? " (" + par.App + ")" : "");
                    switch (cr.Kind)
                    {
                        case "cache": e.IsCache = true; e.Kind = "cache"; e.Risk = "Baixo"; break;
                        case "regen": e.Regen = true; e.Risk = "Baixo"; break;
                        default: e.Risk = "Alto"; e.Kind = "user"; e.IsCache = false; break;
                    }
                }
                else if (par.IsCache) { e.IsCache = true; e.Matched = true; e.Kind = "cache"; e.Risk = "Baixo"; e.Desc = "Fica dentro de uma pasta de cache (" + par.Name + ")."; e.Source = "Herdado de " + par.Name; }
                else if (par.Regen && !e.IsCache) { e.Regen = true; e.Matched = true; e.Risk = "Baixo"; e.Desc = par.Desc; e.Source = "Herdado de " + par.Name; }
                else if (!e.Matched && par.Matched) { e.Matched = true; e.Risk = par.Risk; e.Kind = par.Kind; e.Desc = par.Desc; e.Source = "Herdado de " + par.Name; }
                e.InstalledState = par.InstalledState; e.InstalledName = par.InstalledName; e.AppLastRun = par.AppLastRun; e.UsedBy = par.UsedBy;
                e.Running = par.Running;
                return;
            }

            Known k = (e.Prof == Profile.AppData && e.IsDir) ? KB.Find(nl) : null;
            if (k != null)
            {
                e.App = k.App; e.Desc = k.Desc; e.Risk = k.Risk; e.Kind = k.Kind; e.Matched = true; e.KbKey = k.Key; e.Taught = k.User;
                e.Source = k.User ? "Sua base (você ensinou)" : "Base de conhecimento (" + KB.Count + " apps)";
                if (k.Kind == "cache") e.IsCache = true;
                if (k.Kind == "regen") e.Regen = true;
            }
            if (e.IsDir && !e.IsJunction)
            {
                InstalledApp ia = c.FindInstalled(e, k);
                if (ia != null)
                {
                    e.InstalledState = "yes"; e.InstalledName = ia.Name;
                    if (!e.Matched) { e.App = ia.Name; e.Matched = true; e.Source = "Aplicativos instalados"; }
                    else e.Source += " + app instalado";
                }
                else if (c.Apps.Count > 0 && e.Prof == Profile.AppData && (k != null || !e.Matched)) e.InstalledState = "no";
                string run = c.FindRunning(e, k);
                if (run != "") { e.Running = run; e.Source += (e.Source == "" ? "" : " + ") + "processo em execução"; }
                RunInfo ri = c.FindRun(e, k, ia);
                if (ri != null) { e.AppLastRun = ri.Last; e.UsedBy = ri.Exe; }
            }
        }

        // ------------------------------------------------------------ medição
        class PartAcc { public string Name = "", Path = ""; public bool IsDir; public long Size; public int Files; public long Latest; }
        class MFrame { public DirectoryInfo D; public CacheDir Cache; public int Depth; public PartAcc Part; public bool NoUse; }

        static void Measure(Entry e, ScanJob job)
        {
            long size = 0, cache = 0, latest = 0, latestNc = 0; int files = 0, folders = 0;
            Dictionary<string, PartAcc> parts = new Dictionary<string, PartAcc>(StringComparer.OrdinalIgnoreCase);
            List<CacheDir> cacheDirs = new List<CacheDir>();
            List<string> exes = new List<string>();
            bool rootCache = e.IsCache;
            string pkey = e.KbKey != "" ? e.KbKey : e.Name.ToLowerInvariant();
            e.AccessError = false; e.Measured = false; e.SkippedLinks = 0;
            int skippedLinks = 0;
            List<MFrame> st = new List<MFrame>();
            DirectoryInfo root = new DirectoryInfo(e.Path);
            st.Add(new MFrame { D = root, Cache = null, Depth = 0, Part = null });
            while (st.Count > 0)
            {
                if (job.Cancel) return;
                MFrame f = st[st.Count - 1]; st.RemoveAt(st.Count - 1);
                IEnumerable<FileSystemInfo> items;
                try { items = f.D.EnumerateFileSystemInfos(); } catch { e.AccessError = true; continue; }
                try
                {
                    foreach (FileSystemInfo fi in items)
                    {
                        FileAttributes at;
                        try { at = fi.Attributes; } catch { continue; }
                        if ((at & FileAttributes.ReparsePoint) != 0) { skippedLinks++; continue; }
                        if ((at & FileAttributes.Directory) != 0)
                        {
                            folders++;
                            PartAcc pa = f.Part;
                            if (f.Depth == 0) { pa = new PartAcc(); pa.Name = fi.Name; pa.Path = fi.FullName; pa.IsDir = true; parts[fi.Name] = pa; }
                            CacheDir ca = f.Cache;
                            if (ca == null)
                            {
                                ChildRule cr = f.Depth == 0 ? ChildKb.Find(pkey, fi.Name) : (ChildKb.IsCacheName(fi.Name.ToLowerInvariant()) ? ChildKb.Find(null, fi.Name) : null);
                                if (cr != null && cr.Kind == "cache") { ca = new CacheDir(); ca.Path = fi.FullName; cacheDirs.Add(ca); }
                            }
                            bool noUse = f.NoUse;
                            if (f.Depth == 0) { ChildRule r0 = ChildKb.Find(pkey, fi.Name); noUse = r0 != null && r0.Kind == "regen"; }
                            st.Add(new MFrame { D = (DirectoryInfo)fi, Cache = ca, Depth = f.Depth + 1, Part = pa, NoUse = noUse });
                        }
                        else
                        {
                            FileInfo file = (FileInfo)fi;
                            long len = 0; try { len = file.Length; } catch { }
                            files++; size += len;
                            PartAcc pa = f.Part;
                            if (f.Depth == 0) { pa = new PartAcc(); pa.Name = file.Name; pa.Path = file.FullName; pa.IsDir = false; parts[file.Name] = pa; }
                            if (pa != null) { pa.Size += len; pa.Files++; }
                            if (f.Cache != null) { cache += len; f.Cache.Size += len; }
                            long t = 0;
                            try { DateTime w = file.LastWriteTimeUtc; if (w.Year > 1980) t = w.Ticks; } catch { }
                            if (t > latest) latest = t;
                            if (f.Cache == null && !rootCache && !f.NoUse && t > latestNc) latestNc = t;
                            if (pa != null && t > pa.Latest) pa.Latest = t;
                            if (f.Depth <= 1 && file.Extension.ToLowerInvariant() == ".exe" && exes.Count < 3) exes.Add(file.FullName);
                        }
                    }
                }
                catch { e.AccessError = true; }
            }
            e.Size = size; e.Files = files; e.Folders = folders; e.SkippedLinks = skippedLinks; e.Measured = true;
            e.CacheBytes = rootCache ? size : cache;
            e.CacheDirs = cacheDirs.Where(x => x.Size > 0).OrderByDescending(x => x.Size).ToList();
            if (latest > 0) { try { e.LastAny = new DateTime(latest, DateTimeKind.Utc).ToLocalTime(); } catch { } }
            e.NcWrite = null;
            if (latestNc > 0) { try { e.NcWrite = new DateTime(latestNc, DateTimeKind.Utc).ToLocalTime(); } catch { } }
            if (e.LastAny.HasValue) e.Days = Math.Max(0, (int)(DateTime.Now - e.LastAny.Value).TotalDays);

            List<Part> plist = new List<Part>(); long regen = 0, user = 0;
            foreach (PartAcc pa in parts.Values.OrderByDescending(x => x.Size))
            {
                Part p = new Part(); p.Name = pa.Name; p.Path = pa.Path; p.Size = pa.Size; p.Files = pa.Files; p.IsDir = pa.IsDir;
                if (pa.Latest > 0) { try { p.Days = Math.Max(0, (int)(DateTime.Now - new DateTime(pa.Latest, DateTimeKind.Utc).ToLocalTime()).TotalDays); } catch { } }
                ChildRule cr = pa.IsDir ? ChildKb.Find(pkey, pa.Name) : null;
                if (cr != null) { p.Kind = cr.Kind; p.Note = cr.Note; }
                else if (!pa.IsDir && (pa.Name.EndsWith(".log", StringComparison.OrdinalIgnoreCase) || pa.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) || pa.Name.EndsWith(".dmp", StringComparison.OrdinalIgnoreCase))) { p.Kind = "cache"; p.Note = "Log ou temporário."; }
                else if (!pa.IsDir && (pa.Name.EndsWith(".sav", StringComparison.OrdinalIgnoreCase) || pa.Name.EndsWith(".mca", StringComparison.OrdinalIgnoreCase))) { p.Kind = "user"; p.Note = "Arquivo de save de jogo."; }
                else if (!pa.IsDir && (pa.Name.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) || pa.Name.EndsWith(".cfg", StringComparison.OrdinalIgnoreCase) || pa.Name.Equals("settings.json", StringComparison.OrdinalIgnoreCase) || pa.Name.Equals("config.json", StringComparison.OrdinalIgnoreCase))) { p.Kind = "config"; p.Note = "Arquivo de configuração."; }
                else if (rootCache) { p.Kind = "cache"; p.Note = "Dentro de uma pasta de cache."; }
                if (p.Kind == "regen") regen += p.Size;
                if (p.Kind == "user" || p.Kind == "config") user += p.Size;
                plist.Add(p);
            }
            if (plist.Count > 9)
            {
                long rest = plist.Skip(8).Sum(x => x.Size); int n = plist.Count - 8;
                plist = plist.Take(8).ToList();
                Part o = new Part(); o.Name = "(outros " + n + " itens)"; o.Size = rest; plist.Add(o);
            }
            e.Parts = plist; e.RegenBytes = regen; e.UserBytes = user;

            if (!e.Matched && exes.Count > 0)
            {
                foreach (string x in exes)
                {
                    try
                    {
                        FileVersionInfo vi = FileVersionInfo.GetVersionInfo(x);
                        string name = !string.IsNullOrWhiteSpace(vi.ProductName) ? vi.ProductName : vi.FileDescription;
                        if (!string.IsNullOrWhiteSpace(name))
                        {
                            e.App = name.Trim(); e.Matched = true;
                            string co = string.IsNullOrWhiteSpace(vi.CompanyName) ? "" : " de " + vi.CompanyName.Trim();
                            e.Desc = "Pasta de programa" + co + " (identificado pelo arquivo " + Path.GetFileName(x) + ").";
                            e.Source = "Conteúdo dos .exe"; break;
                        }
                    }
                    catch { }
                }
            }
        }

        // ------------------------------------------------------------ classificação
        const long MB = 1048576;

        // "uso" de verdade: ignora cache (muda sempre) e considera quando o app foi aberto
        static void ComputeUse(Entry e)
        {
            e.UseDays = null; e.UseSrc = "";
            if (e.Running != "") { e.UseDays = 0; e.UseSrc = "app aberto"; return; }
            if (!e.IsDir) { e.UseDays = e.Days; e.UseSrc = e.Days.HasValue ? "alterado" : ""; return; }
            int? w = e.NcWrite.HasValue ? Math.Max(0, (int)(DateTime.Now - e.NcWrite.Value).TotalDays) : (int?)null;
            int? a = e.AppLastRun.HasValue ? Math.Max(0, (int)(DateTime.Now - e.AppLastRun.Value).TotalDays) : (int?)null;
            if (a.HasValue && (!w.HasValue || a.Value <= w.Value)) { e.UseDays = a; e.UseSrc = "app usado"; }
            else if (w.HasValue) { e.UseDays = w; e.UseSrc = "alterado"; }
            else if (e.IsCache || (e.Size > 0 && e.CacheBytes * 100 >= e.Size * 90)) { e.UseSrc = "só cache"; }
            else if (e.Days.HasValue) { e.UseDays = e.Days; e.UseSrc = "alterado"; }
        }

        static void Set(Entry e, Bucket b, string conf, params string[] reasons)
        {
            e.Bucket = b; e.Confidence = conf;
            e.Recommendation = b == Bucket.Useless ? "Pode apagar" : b == Bucket.Review ? "Revisar" : b == Bucket.InUse ? "Em uso" : "Não mexa";
            foreach (string r in reasons) if (!string.IsNullOrEmpty(r)) e.Reasons.Add(r);
        }

        public static void Classify(Entry e)
        {
            e.Reasons.Clear(); e.Advice = "";
            e.UserProtected = Protect.Covers(e.Path); e.ProtectedInside = !e.UserProtected && Protect.Inside(e.Path);
            ComputeUse(e);
            int d = e.Idle;
            string ago = d >= 0 ? Fmt.Ago(d) : "";
            double frac = e.Size > 0 ? (double)e.CacheBytes / e.Size : 0;

            if (e.IsJunction) Set(e, Bucket.Keep, "Alta", "Atalho do sistema (junção). Ignore.");
            else if (e.Protected) Set(e, Bucket.Keep, "Alta", "Pasta do sistema ou de programas instalados: protegida.");
            else if (e.UserProtected) Set(e, Bucket.Keep, "Alta", "Você protegeu esta pasta: o programa não vai apagar nem limpar.");
            else if (e.ProtectedInside) Set(e, Bucket.Keep, "Alta", "Dentro desta pasta há algo que você protegeu: a pasta inteira não pode ser apagada.");
            else if (e.VerifiedEmpty) Set(e, Bucket.Useless, "Alta", "Pasta vazia: só bagunça.");
            else if (e.LooksEmptyButUnverified) Set(e, Bucket.Review, "Baixa", e.AccessError ? "Parece vazia, mas o Windows negou acesso a parte dela: não dá para garantir que esteja vazia." : "Parece vazia, mas contém atalhos/junções ou arquivos de nuvem que não foram abertos: confira antes de apagar.");
            else if (e.Running != "") Set(e, Bucket.InUse, "Alta", "O processo \"" + e.Running + "\" está rodando agora.");
            else if (e.IsCache) Set(e, Bucket.Useless, "Alta", "É cache/temporário: o app recria quando precisar.", e.Source.StartsWith("Herdado") ? "Todo o conteúdo fica dentro de uma pasta de cache." : "");
            else if (e.Risk == "Alto" || e.Kind == "user" || e.Kind == "system")
                Set(e, Bucket.Keep, "Alta", "Tem dados que não voltam (login, configurações, saves ou o próprio programa).");
            else if (e.Regen)
                Set(e, Bucket.Review, "Alta", "Recriável: o app baixa/gera de novo, sem perder dados seus.");
            else if (!e.IsDir)
            {
                if (d >= 0 && d <= 14) Set(e, Bucket.InUse, "Média", "Alterado " + ago + ".");
                else Set(e, Bucket.Review, "Baixa", d >= 0 ? "Sem alteração " + ago + "." : "");
            }
            else if (frac >= 0.9 && e.UserBytes == 0 && e.CacheBytes >= 5 * MB)
                Set(e, Bucket.Useless, "Média", Math.Round(frac * 100) + "% do conteúdo é cache: dá para limpar tudo.");
            else if (d >= 0 && d <= 14 && !(e.InstalledState == "no" && e.Matched && e.UseSrc == "alterado"))
                Set(e, Bucket.InUse, "Média", "Em uso (" + e.UseSrc + ") " + ago + ".");
            else if (e.Matched && e.InstalledState == "no" && d >= 90)
                Set(e, Bucket.Review, "Média", "O app não aparece entre os instalados e a pasta está parada " + ago + ": provável sobra.");
            else if (!e.Matched)
                Set(e, Bucket.Review, "Baixa", "Não consegui identificar o dono desta pasta.", d >= 0 ? "Sem uso " + ago + "." : "");
            else
                Set(e, Bucket.Review, "Média", d >= 0 ? "Sem uso " + ago + " (" + e.UseSrc + ")." : "Sem informação de uso.");

            if (!e.Protected && e.IsDir && e.Size > 0 && !e.IsCache && e.Files > 0)
            {
                if (e.CanClean) e.Reasons.Add(Fmt.Size(e.CleanBytes) + " (" + (e.CleanBytes * 100 / e.Size) + "%) é cache: dá para limpar só essa parte, sem perder nada.");
                if (e.RegenBytes >= 200 * MB && !e.Regen) e.Reasons.Add(Fmt.Size(e.RegenBytes) + " são recriáveis: o app baixa de novo.");
                Part big = e.Parts.FirstOrDefault(p => !p.Name.StartsWith("("));
                if (big != null && e.Size >= 500 * MB && big.Size * 100 / e.Size >= 40 && (big.Kind == "user" || big.Kind == "config"))
                    e.Reasons.Add("A maior parte (" + Fmt.Size(big.Size) + ") é \"" + big.Name + "\": " + big.Note);
            }
            e.Advice = Advice(e);
        }

        static string Advice(Entry e)
        {
            if (e.IsJunction) return "Atalho do sistema: ignore.";
            if (e.Protected) return "Deixe como está. Para remover um programa, use \"Aplicativos instalados\" do Windows.";
            if (e.UserProtected) return "Protegido por você: nada daqui será apagado ou limpo. Use \"Desproteger\" para liberar.";
            if (e.ProtectedInside && !e.CanClean) return "Tem uma pasta protegida por você dentro: não dá para apagar a pasta inteira.";
            string clean = e.CanClean ? "limpe só o cache de dentro (" + Fmt.Size(e.CleanBytes) + "): é seguro e o app recria" : "";
            string regen = e.RegenBytes >= 200 * MB && !e.Regen ? Fmt.Size(e.RegenBytes) + " são recriáveis (baixam de novo)" : "";
            string s;
            switch (e.Bucket)
            {
                case Bucket.Useless:
                    if (e.VerifiedEmpty) return "Pasta vazia: pode apagar.";
                    return e.IsDir ? "Pode mover tudo para a Lixeira: o app recria quando precisar. Feche o app antes." : "Pode mover para a Lixeira.";
                case Bucket.Keep:
                    s = "Não apague a pasta: tem dados que não voltam.";
                    return clean != "" ? s + " Se precisar de espaço, " + clean + "." : s;
                case Bucket.InUse:
                    s = "Em uso: deixe a pasta como está.";
                    if (clean != "") s += " Se precisar de espaço, feche o app e " + clean + ".";
                    return s;
                default:
                    s = e.Regen ? "Recriável: só apague se precisar de espaço; o app vai baixar de novo." : (e.Matched ? "Confira se ainda usa o app antes de apagar." : "Confira o conteúdo antes de apagar.");
                    if (clean != "") s += " Melhor opção: " + clean + ".";
                    if (regen != "") s += " " + char.ToUpperInvariant(regen[0]) + regen.Substring(1) + ".";
                    return s;
            }
        }
    }
}

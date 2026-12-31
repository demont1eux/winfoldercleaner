using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Aba Armazenamento (v4.0.1, em cartões). De cima para baixo, cada coisa no seu lugar:
    //   Disco     cartão com o espaço livre e se está ficando cheio (troca de unidade pelos botões C: D: ...)
    //   Pasta     cartão com o tamanho da pasta atual, se ela pesa muito no disco e a barra por pasta ou por tipo
    //   Lista     pastas e arquivos com a coluna "Uso" (barra colorida + %), maiores arquivos ou mapa
    //   Ações     painel embaixo com Abrir, Explorer, Copiar caminho e Lixeira
    // Medição pela FastFs (listagem nativa + fila compartilhada entre threads), com progresso e cache curto.
    public class StorageMapPage : ListPage
    {
        class MapItem
        {
            public string Name = "", Path = "", Parent = "";
            public long Size;
            public int Files, Kind = -1;   // Kind -1 = pasta
            public bool IsDir;
            public double Pct;
            public long Newest;            // última modificação (ticks UTC)
            public Color Tint = Color.Empty;
        }

        class CacheEntry
        {
            public List<MapItem> Items, Top; public long[] Kinds; public DateTime At; public double Secs;
            public int Files, Dirs;
        }

        const int CacheSeconds = 120;
        readonly DiskCardView diskCard = new DiskCardView();
        readonly CrumbBar crumb = new CrumbBar();
        readonly SummaryView summary = new SummaryView();
        readonly TabStrip tabs = new TabStrip();
        readonly InspectorBar inspector = new InspectorBar();
        readonly TreemapView treemap = new TreemapView();
        readonly FlatBtn btnWho, btnTrashMulti, btnOfficialWin;
        readonly HashSet<string> checkedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Stack<string> history = new Stack<string>();
        readonly Dictionary<string, CacheEntry> cache = new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);
        readonly FlatBtn btnPick, btnBack, btnUp, btnRefresh, btnCsv;
        List<DriveCard> drives = new List<DriveCard>();
        string currentDir = "", selectedPath = "";
        int inspectSeq;
        SpecialWinItem currentSpecial;
        Bitmap lastPreviewBmp;
        int view;                  // 0 pastas e arquivos, 1 maiores arquivos, 2 mapa
        int kindFilter = -1;       // tipo escolhido na barra "Por tipo" (só vale na visão de maiores arquivos)
        List<MapItem> currentItems = new List<MapItem>(), currentTop = new List<MapItem>();
        long[] currentKinds = new long[FileKinds.Count];
        int currentFiles, currentDirs;
        CancellationTokenSource cts;
        bool scanning, drivesLoading;
        List<KeyValuePair<string, string>> shortcuts = new List<KeyValuePair<string, string>>();

        public StorageMapPage() : base("Armazenamento", "Escolha uma unidade ou pasta para ver o que ocupa espaço")
        {
            // a base oferece filtros e painel de detalhes; aqui mostramos o DetailView à direita com prévia e metadados
            Chips.Visible = false; Detail.Visible = true;
            List.DataBars = false; List.ShowUsage = true;
            List.EmptyText = "Nada para mostrar aqui.";

            btnWho = new FlatBtn("Quem usa?", 0, Ico.Search); btnWho.Tip = "Descobrir quais programas estão segurando este arquivo ou pasta";
            btnWho.Click += delegate { WhoUsesSelected(); };
            btnTrashMulti = new FlatBtn("Excluir marcados", 2, Ico.Trash); btnTrashMulti.Visible = false;
            btnTrashMulti.Click += delegate { TrashMultiSelected(); };
            btnOfficialWin = new FlatBtn("Método oficial", 1, Ico.Shield); btnOfficialWin.Visible = false;
            btnOfficialWin.Click += delegate { if (currentSpecial != null && currentSpecial.ActionId != "") FileInspect.RunOfficialAction(currentSpecial.ActionId); };
            Controls.Add(btnWho); Controls.Add(btnTrashMulti); Controls.Add(btnOfficialWin);

            Controls.Add(diskCard); Controls.Add(crumb); Controls.Add(summary); Controls.Add(tabs); Controls.Add(inspector); Controls.Add(treemap);
            treemap.Visible = false;
            tabs.Items = new string[] { "Pastas e arquivos", "Maiores arquivos", "Mapa" };
            Search.Box.Text = "";

            List.CheckedChanged += delegate(object s, EventArgs ev)
            {
                Row r = (Row)s; MapItem m = r.Tag as MapItem;
                if (m == null) return;
                if (r.Checked) checkedPaths.Add(m.Path); else checkedPaths.Remove(m.Path);
                UpdateMultiBar();
            };

            btnPick = new FlatBtn("Trocar pasta", 1, Ico.Folder); btnPick.Dropdown = true; btnPick.Tip = "Atalhos (Downloads, Documentos...) ou escolher outra pasta";
            btnPick.Click += delegate { ShowPlacesMenu(); };
            btnBack = new FlatBtn("", 0, Ico.Back); btnBack.Tip = "Voltar"; btnBack.Enabled = false;
            btnBack.Click += delegate { GoBack(); };
            btnUp = new FlatBtn("", 0, Ico.Up); btnUp.Tip = "Pasta acima"; btnUp.Enabled = false;
            btnUp.Click += delegate { GoUp(); };
            btnRefresh = new FlatBtn("", 0, Ico.Refresh); btnRefresh.Tip = "Medir de novo (ignora o resultado guardado)";
            btnRefresh.Click += delegate { if (currentDir != "") { cache.Remove(currentDir); ScanDir(currentDir, false); } };
            btnCsv = new FlatBtn("CSV", 0, Ico.Export); btnCsv.Tip = "Exportar esta pasta para planilha";
            btnCsv.Click += delegate { ExportCsv(); };
            AddHead(btnCsv); AddHead(btnRefresh); AddHead(btnUp); AddHead(btnBack); AddHead(btnPick);

            diskCard.DriveClicked += delegate(string p) { ScanDir(p, true); };
            crumb.PathClicked += delegate(string p) { ScanDir(p, true); };
            tabs.Changed += delegate(int i) { view = i; ApplyView(); };
            summary.Mode.Changed += delegate { RefreshSummary(); };
            summary.SegClicked += OnSegClicked;
            List.OpenRequested += delegate { MapItem m = Sel(); if (m != null && m.IsDir) ScanDir(m.Path, true); };
            treemap.NodeSelected += delegate(TreemapNode n) { MapItem m = n.Tag as MapItem; if (m != null) { selectedPath = m.Path; SelectInList(m.Path); UpdateInspector(); } };
            treemap.NodeActivated += delegate(TreemapNode n) { MapItem m = n.Tag as MapItem; if (m != null && m.IsDir) ScanDir(m.Path, true); };

            inspector.BtnOpen.Click += delegate { MapItem m = Sel(); if (m != null && m.IsDir) ScanDir(m.Path, true); };
            inspector.BtnExplorer.Click += delegate { MapItem m = Sel(); if (m != null) OpenInExplorer(m.Path); };
            inspector.BtnCopy.Click += delegate { MapItem m = Sel(); if (m != null) { try { Clipboard.SetText(m.Path); inspector.BtnCopy.Text = "Copiado"; Toast("Caminho copiado", ToastKind.Info); } catch { } } };
            inspector.BtnTrash.Click += delegate { TrashSelected(); };
            UpdateBtns();
        }

        // ------------------------------------------------------------------ layout
        public override void DoLayout()
        {
            base.DoLayout();
            if (diskCard == null || inspector == null) return;
            Chips.Visible = false; Detail.Visible = true;
            int pad = Theme.Px(22), w = Width, h = Height;
            if (w < 100 || h < 100) return;
            int top = Theme.Px(78) + Theme.Px(10), bottom = h - Theme.Px(14);
            int cw = Math.Max(200, w - pad * 2), y = top;
            crumb.SetBounds(pad, y, cw, Theme.Sx(22)); y += Theme.Sx(22) + Theme.Px(8);
            int sh = summary.PreferredHeight, gap = Theme.Px(14);
            int dw = Math.Max(Theme.Px(250), Math.Min(Theme.Sx(340), cw * 36 / 100));
            diskCard.SetBounds(pad, y, dw, sh);
            summary.SetBounds(pad + dw + gap, y, cw - dw - gap, sh);
            y += sh + gap;
            int th = Theme.Sx(34), sw = Math.Min(Theme.Px(240), cw / 3);
            tabs.SetBounds(pad, y, cw, th);
            Search.SetBounds(pad + cw - sw, y + (th - Theme.Px(30)) / 2 - Theme.Px(1), sw, Theme.Px(30));
            Search.BringToFront();
            y += th + Theme.Px(8);
            int ih = Theme.Sx(80);
            inspector.SetBounds(pad, bottom - ih, cw, ih);
            int bodyH = Math.Max(60, bottom - ih - Theme.Px(10) - y);
            int detW = w > Theme.Px(1100) ? Theme.Px(330) : Math.Max(Theme.Px(240), cw * 30 / 100);
            int listW = Math.Max(220, cw - detW - gap);
            List.SetBounds(pad, y, listW, bodyH);
            treemap.SetBounds(pad, y, listW, bodyH);
            int actH = Theme.Px(34);
            Detail.SetBounds(pad + listW + gap, y, detW, Math.Max(60, bodyH - actH - Theme.Px(8)));
            int ax = pad + listW + gap, ay = bottom - ih - Theme.Px(10) - actH;
            int halfW = (detW - Theme.Px(6)) / 2;
            btnWho.SetBounds(ax, ay, halfW, actH);
            btnOfficialWin.SetBounds(ax + halfW + Theme.Px(6), ay, detW - halfW - Theme.Px(6), actH);
            btnTrashMulti.SetBounds(ax + halfW + Theme.Px(6), ay, detW - halfW - Theme.Px(6), actH);
            btnOfficialWin.BringToFront();
            btnTrashMulti.BringToFront();
        }

        // ------------------------------------------------------------------ carga
        public void Load()
        {
            LoadPlaces();
            if (currentDir == "" && !scanning)
            {
                string def = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!Directory.Exists(def)) { DriveInfo[] ds = Scanner.LocalDrives(); if (ds.Length > 0) def = ds[0].RootDirectory.FullName; }
                if (Directory.Exists(def)) ScanDir(def, false);
            }
        }

        static List<KeyValuePair<string, string>> Shortcuts()
        {
            List<KeyValuePair<string, string>> l = new List<KeyValuePair<string, string>>();
            string prof = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            Action<string, string> add = delegate(string name, string p)
            {
                try { if (!string.IsNullOrEmpty(p) && Directory.Exists(p) && !l.Any(k => string.Equals(k.Value, p, StringComparison.OrdinalIgnoreCase))) l.Add(new KeyValuePair<string, string>(name, p)); } catch { }
            };
            add("Usuário", prof);
            add("Downloads", Path.Combine(prof, "Downloads"));
            add("Documentos", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            add("Área de trabalho", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            add("AppData local", Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            try { add("Temporários", Path.GetTempPath().TrimEnd('\\', '/')); } catch { }
            return l;
        }

        // QuickDrives não usa WMI, mas uma unidade de rede fora do ar pode demorar: vai em segundo plano
        void LoadPlaces()
        {
            if (drivesLoading) return;
            drivesLoading = true;
            Work.Run(delegate
            {
                List<DriveCard> list = new List<DriveCard>();
                try { list = DiskSmart.QuickDrives(); } catch (Exception ex) { Crash.Log("Armazenamento", "Unidades", ex); }
                List<KeyValuePair<string, string>> sc = Shortcuts();
                Work.Post(this, delegate { drivesLoading = false; drives = list; shortcuts = sc; diskCard.SetDrives(list); diskCard.SetCurrent(currentDir); RefreshSummary(); });
            });
        }

        MapItem Sel()
        {
            if (selectedPath == "") return null;
            MapItem m = currentItems.FirstOrDefault(x => x.Path == selectedPath);
            return m ?? currentTop.FirstOrDefault(x => x.Path == selectedPath);
        }

        protected override void OnSearch() { Rebuild(); }
        protected override void OnSelected()
        {
            Row r = List.Selected; MapItem m = r != null ? r.Tag as MapItem : null;
            selectedPath = m != null ? m.Path : "";
            if (view == 2) treemap.SelectTag(m);
            UpdateInspector();
        }

        void ShowPlacesMenu()
        {
            ContextMenuStrip m = Theme.Menu();
            foreach (DriveCard d in drives)
            {
                DriveCard dd = d;
                Theme.Item(m, "Disco " + d.Title + "   (" + Fmt.Size(d.Free) + " livres)", delegate { ScanDir(dd.Letter.EndsWith("\\") ? dd.Letter : dd.Letter + "\\", true); });
            }
            if (drives.Count > 0 && shortcuts.Count > 0) m.Items.Add(new ToolStripSeparator());
            foreach (KeyValuePair<string, string> k in shortcuts)
            {
                string p = k.Value;
                Theme.Item(m, k.Key, delegate { ScanDir(p, true); });
            }
            m.Items.Add(new ToolStripSeparator());
            Theme.Item(m, "Escolher outra pasta...", delegate { PickFolder(); });
            m.Show(btnPick, new Point(0, btnPick.Height + 2));
        }

        void PickFolder()
        {
            using (FolderBrowserDialog fbd = new FolderBrowserDialog())
            {
                fbd.Description = "Escolha a pasta ou o disco que quer medir";
                if (!string.IsNullOrEmpty(currentDir) && Directory.Exists(currentDir)) fbd.SelectedPath = currentDir;
                if (fbd.ShowDialog(this) == DialogResult.OK) ScanDir(fbd.SelectedPath, true);
            }
        }

        void GoBack() { if (history.Count > 0) ScanDir(history.Pop(), false); }

        void GoUp()
        {
            if (string.IsNullOrEmpty(currentDir)) return;
            try
            {
                DirectoryInfo p = Directory.GetParent(currentDir.TrimEnd('\\', '/'));
                if (p != null && p.Exists) ScanDir(p.FullName, true);
            }
            catch { }
        }

        // ------------------------------------------------------------------ medição
        public void ScanDir(string dir, bool pushHistory)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            if (cts != null) { try { cts.Cancel(); } catch { } }
            if (pushHistory && currentDir != "" && !string.Equals(currentDir, dir, StringComparison.OrdinalIgnoreCase))
                history.Push(currentDir);
            currentDir = dir; selectedPath = ""; kindFilter = -1; checkedPaths.Clear();
            btnBack.Enabled = history.Count > 0;
            try { btnUp.Enabled = Directory.GetParent(currentDir.TrimEnd('\\', '/')) != null; } catch { btnUp.Enabled = false; }
            crumb.SetPath(dir); diskCard.SetCurrent(dir);
            inspector.Clear();

            CacheEntry hit;
            if (cache.TryGetValue(dir, out hit) && (DateTime.Now - hit.At).TotalSeconds < CacheSeconds)
            {
                scanning = false; SetBusy(null);
                Show(hit, true);
                return;
            }

            CancellationTokenSource myCts = new CancellationTokenSource();
            cts = myCts;
            scanning = true;
            SetBusy("Medindo " + dir + "...");
            summary.Clear();

            Work.Run(delegate
            {
                List<MapItem> items = new List<MapItem>(), top = new List<MapItem>();
                long[] kinds = new long[FileKinds.Count];
                List<FsEntry> entries = new List<FsEntry>();
                FastFs.List(dir, entries);
                List<string> dirPaths = new List<string>();
                foreach (FsEntry e in entries)
                {
                    if (myCts.IsCancellationRequested) return;
                    if (e.IsLink) continue;   // nunca atravessa symlinks/junctions
                    string full = Path.Combine(dir, e.Name);
                    if (e.IsDir) { dirPaths.Add(full); continue; }
                    int k = FileKinds.Of(e.Name);
                    items.Add(new MapItem { Name = e.Name, Path = full, Parent = dir, Size = e.Size, Files = 1, IsDir = false, Kind = k, Newest = e.WriteTicks });
                    kinds[k] += e.Size;
                }

                SizeResult[] res = new SizeResult[dirPaths.Count];
                for (int i = 0; i < res.Length; i++) res[i] = new SizeResult();
                System.Threading.Timer tick = null;
                DateTime t0 = DateTime.Now;
                tick = new System.Threading.Timer(delegate
                {
                    if (myCts.IsCancellationRequested) return;
                    long sz = 0; int fl = 0, done = 0;
                    foreach (SizeResult r in res) { sz += r.Size; fl += r.Files; if (r.Done) done++; }
                    string msg = "Medindo " + dir + ": " + Fmt.Size(sz) + " em " + Fmt.Num(fl) + " arquivos (" + done + " de " + res.Length + " pastas)";
                    Work.Post(this, delegate { if (!myCts.IsCancellationRequested && scanning) Sub.Text = msg; });
                }, null, 400, 400);
                try { FastFs.MeasureTrees(dirPaths, res, myCts.Token, FastFs.DefaultWorkers()); }
                finally { tick.Dispose(); }
                if (myCts.IsCancellationRequested) return;

                int totalFiles = items.Count;
                for (int i = 0; i < dirPaths.Count; i++)
                {
                    SizeResult r = res[i];
                    items.Add(new MapItem { Name = Path.GetFileName(dirPaths[i]), Path = dirPaths[i], Parent = dir, Size = r.Size, Files = r.Files, IsDir = true, Newest = r.Newest });
                    for (int k = 0; k < kinds.Length; k++) kinds[k] += r.Kinds[k];
                    totalFiles += r.Files;
                    foreach (BigFile b in r.Top)
                        top.Add(new MapItem { Name = Path.GetFileName(b.Path), Path = b.Path, Parent = Path.GetDirectoryName(b.Path) ?? dir, Size = b.Size, Files = 1, Kind = FileKinds.Of(b.Path), Newest = b.Ticks });
                }
                foreach (MapItem f in items.Where(x => !x.IsDir && x.Size >= 1024 * 1024)) top.Add(f);

                items = items.OrderByDescending(x => x.Size).ToList();
                top = top.OrderByDescending(x => x.Size).Take(SizeResult.TopKeep).ToList();
                long total = Math.Max(1L, items.Sum(x => x.Size));
                foreach (MapItem m in items) m.Pct = 100.0 * m.Size / total;
                foreach (MapItem m in top) m.Pct = 100.0 * m.Size / total;
                int rank = 0;
                foreach (MapItem m in items) if (m.IsDir) m.Tint = FileKinds.Pigment(rank++);
                double secs = (DateTime.Now - t0).TotalSeconds;

                CacheEntry ce = new CacheEntry { Items = items, Top = top, Kinds = kinds, At = DateTime.Now, Secs = secs, Files = totalFiles, Dirs = dirPaths.Count };
                Work.Post(this, delegate
                {
                    if (myCts.IsCancellationRequested || IsDisposed) return;
                    scanning = false;
                    SetBusy(null);
                    cache[dir] = ce;
                    Show(ce, false);
                    Crash.Info("Armazenamento", "Mapa", dir + " medida em " + secs.ToString("0.0") + " s (" + (FastFs.UsingNative ? "nativo" : "gerenciado") + ")");
                });
            });
        }

        void Show(CacheEntry ce, bool fromCache)
        {
            currentItems = ce.Items; currentTop = ce.Top; currentKinds = ce.Kinds; currentFiles = ce.Files; currentDirs = ce.Dirs;
            if (fromCache) Sub.Text = "Resultado de " + Fmt.Dur(DateTime.Now - ce.At) + " atrás. Use Medir de novo para atualizar.";
            else Sub.Text = "Medido em " + ce.Secs.ToString("0.0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR")) + " s";
            RefreshSummary();
            Rebuild();
        }

        // ------------------------------------------------------------------ resumo
        void RefreshSummary()
        {
            if (currentDir == "" || (currentItems.Count == 0 && currentFiles == 0 && scanning)) { summary.Clear(); return; }
            long total = currentItems.Sum(x => x.Size);
            string cap = Fmt.Num(currentFiles) + " arquivos em " + Fmt.Num(currentDirs) + (currentDirs == 1 ? " subpasta" : " subpastas");
            DriveCard dc = drives.Where(d => d.Total > 0 && currentDir.StartsWith(d.Letter, StringComparison.OrdinalIgnoreCase)).OrderByDescending(d => d.Letter.Length).FirstOrDefault();
            double pctDisk = dc != null && total > 0 ? 100.0 * total / dc.Total : -1;
            List<Seg> segs = new List<Seg>();
            bool byKind = summary.Mode.Active == 1;
            if (byKind)
            {
                for (int k = 0; k < FileKinds.Count; k++)
                    if (currentKinds[k] > 0) segs.Add(new Seg { Name = FileKinds.Names[k], Size = currentKinds[k], Color = FileKinds.Colors[k], Kind = k });
                segs = segs.OrderByDescending(s => s.Size).ToList();
            }
            else
            {
                long loose = 0; int looseN = 0, shown = 0;
                long sum = Math.Max(1L, total);
                List<MapItem> dirs = currentItems.Where(x => x.IsDir && x.Size > 0).ToList();
                long rest = 0; int restN = 0;
                foreach (MapItem d in dirs)
                {
                    if (shown < 7 && 100.0 * d.Size / sum >= 2.0) { segs.Add(new Seg { Name = d.Name, Size = d.Size, Color = d.Tint.IsEmpty ? FileKinds.Pigment(shown) : d.Tint, Key = d.Path, Count = d.Files }); shown++; }
                    else { rest += d.Size; restN++; }
                }
                foreach (MapItem f in currentItems.Where(x => !x.IsDir)) { loose += f.Size; looseN++; }
                if (rest > 0) segs.Add(new Seg { Name = restN == 1 ? "Outra pasta" : restN + " pastas menores", Size = rest, Color = FileKinds.Colors[FileKinds.Other], Count = restN });
                if (loose > 0) segs.Add(new Seg { Name = "Arquivos soltos aqui", Size = loose, Color = Theme.Alpha(Theme.Muted, 255), Key = "", Count = looseN });
            }
            summary.SetData(total, cap, segs, byKind ? kindFilter : -2, pctDisk, dc != null ? dc.Letter.TrimEnd('\\') : "");
        }

        void OnSegClicked(Seg s)
        {
            if (summary.Mode.Active == 1)
            {
                // por tipo: abre a lista dos maiores arquivos daquele tipo; clicar de novo limpa
                kindFilter = kindFilter == s.Kind ? -1 : s.Kind;
                if (kindFilter >= 0) { view = 1; tabs.Active = 1; }
                RefreshSummary(); ApplyView();
            }
            else if (!string.IsNullOrEmpty(s.Key) && Directory.Exists(s.Key)) ScanDir(s.Key, true);
        }

        // ------------------------------------------------------------------ lista / mapa
        void ApplyView()
        {
            tabs.Items = new string[] { "Pastas e arquivos", kindFilter >= 0 ? "Maiores: " + FileKinds.Names[kindFilter] : "Maiores arquivos", "Mapa" };
            tabs.Invalidate();
            List.Visible = view != 2; treemap.Visible = view == 2;
            Rebuild();
        }

        Row MakeRow(MapItem item, long max, bool showParent)
        {
            bool prot = Guard.IsSystem(item.Path) || Guard.IsRoot(item.Path) || Protect.Has(item.Path);
            int days = item.Newest > 0 ? (int)Math.Max(0, (DateTime.UtcNow - new DateTime(item.Newest, DateTimeKind.Utc)).TotalDays) : -1;
            Color kc = item.IsDir ? Theme.Muted : FileKinds.Colors[Math.Max(0, item.Kind)];
            Row r = new Row
            {
                Title = item.Name,
                Sub = showParent ? item.Parent : (item.IsDir ? "Pasta" : FileKinds.Names[Math.Max(0, item.Kind)]),
                Icon = item.IsDir ? 0 : 1,
                IconPath = item.Path,
                M1 = item.IsDir ? Fmt.Num(item.Files) + (item.Files == 1 ? " arquivo" : " arquivos") : (showParent ? Path.GetFileName(item.Parent.TrimEnd('\\', '/')) : "—"),
                M1Color = item.IsDir ? Theme.Text : Theme.Muted,
                M1Sub = "",
                M2 = days >= 0 ? Fmt.Ago(days) : "—",
                M2Color = Theme.Muted,
                SizeText = Fmt.Size(item.Size),
                Bar = Math.Min(1.0, item.Pct / 100.0),
                Level = UsageMath.ShareLevel(item.Pct),
                Pill = item.Pct >= 10 ? Fmt.Pct(item.Pct) : (item.Pct >= 0.1 ? Fmt.Pct(item.Pct) : "< 0,1%"),
                PillColor = Theme.Level(UsageMath.ShareLevel(item.Pct)),
                Shield = prot,
                Checkable = !prot,
                Checked = !prot && checkedPaths.Contains(item.Path),
                Tag = item,
                DetailFn = null
            };
            return r;
        }

        void Rebuild()
        {
            string q = Search.Text.Trim().ToLowerInvariant();
            bool big = view == 1;
            IEnumerable<MapItem> src = big ? currentTop : currentItems;
            if (big && kindFilter >= 0) src = src.Where(x => x.Kind == kindFilter);
            if (q != "") src = src.Where(x => x.Name.ToLowerInvariant().Contains(q));
            List<MapItem> list = src.OrderByDescending(x => x.Size).ToList();

            if (view == 2)
            {
                List<TreemapNode> nodes = new List<TreemapNode>();
                foreach (MapItem m in list.Where(x => x.Size > 0).Take(48))
                    nodes.Add(new TreemapNode { Name = m.Name, Path = m.Path, Size = m.Size, IsDir = m.IsDir, Color = m.IsDir ? (m.Tint.IsEmpty ? FileKinds.Colors[FileKinds.Other] : m.Tint) : FileKinds.Colors[Math.Max(0, m.Kind)], Tag = m });
                treemap.SetNodes(nodes);
                MapItem keep = Sel();
                if (keep != null) treemap.SelectTag(keep);
            }

            long max = list.Count > 0 ? Math.Max(1L, list.Max(x => x.Size)) : 1L;
            List.ColTitle = big ? "Arquivo" : "Nome";
            List.ColM1 = big ? "Pasta" : "Conteúdo"; List.ColM2 = "Modificado"; List.ColSize = "Tamanho"; List.ColPill = "Quanto pesa";
            List.EmptyText = big
                ? (currentTop.Count == 0 && !scanning ? "Nenhum arquivo acima de 1 MB nesta pasta." : "Nenhum arquivo corresponde ao filtro.")
                : "Nada para mostrar aqui.";
            List<Row> rows = new List<Row>();
            foreach (MapItem m in list) rows.Add(MakeRow(m, max, big));
            List.SetItems(rows, false);
            Row sel = rows.FirstOrDefault(r => ((MapItem)r.Tag).Path == selectedPath);
            if (sel != null) List.Select(sel);
            else { selectedPath = ""; }
            UpdateInspector();
            UpdateBtns();
        }

        void SelectInList(string path)
        {
            Row r = List.Items.FirstOrDefault(x => x.Tag is MapItem && ((MapItem)x.Tag).Path == path);
            if (r != null) List.Select(r);
        }

        // ------------------------------------------------------------------ inspetor e botões
        bool Protected(MapItem m) { return Guard.IsSystem(m.Path) || Guard.IsRoot(m.Path) || Protect.Has(m.Path) || FileInspect.FindSpecialWindowsItem(m.Path) != null; }

        void UpdateMultiBar()
        {
            if (checkedPaths.Count == 0)
            {
                btnTrashMulti.Visible = false;
                UpdateInspector();
                return;
            }
            long totalSel = 0;
            foreach (MapItem m in currentItems) if (checkedPaths.Contains(m.Path)) totalSel += m.Size;
            foreach (MapItem m in currentTop) if (checkedPaths.Contains(m.Path) && !currentItems.Any(x => x.Path == m.Path)) totalSel += m.Size;
            btnTrashMulti.Text = "Lixeira (" + checkedPaths.Count + ")";
            btnTrashMulti.Visible = true;
            btnOfficialWin.Visible = false;
            inspector.Show(checkedPaths.Count + " item(ns) selecionado(s)", Fmt.Size(totalSel) + " no total", "Clique em \"Lixeira (" + checkedPaths.Count + ")\" para revisar e confirmar antes de excluir", "", false, false);
        }

        void UpdateInspector()
        {
            MapItem m = Sel();
            currentSpecial = m != null ? FileInspect.FindSpecialWindowsItem(m.Path) : null;
            if (m == null)
            {
                inspector.Clear();
                Detail.Show(null);
                btnWho.Enabled = false;
                btnOfficialWin.Visible = false;
                return;
            }
            string mod = m.Newest > 0 ? "modificado em " + new DateTime(m.Newest, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM/yyyy") : "";
            List<string> parts = new List<string>();
            parts.Add(Fmt.Size(m.Size));
            if (m.Pct > 0) parts.Add(Fmt.Pct(m.Pct) + " da pasta");
            parts.Add(m.IsDir ? Fmt.Num(m.Files) + (m.Files == 1 ? " arquivo" : " arquivos") : FileKinds.Names[Math.Max(0, m.Kind)]);
            if (mod != "") parts.Add(mod);
            bool prot = Protected(m);
            if (checkedPaths.Count == 0)
                inspector.Show(m.Name, m.Path, string.Join("  |  ", parts.ToArray()), prot ? (currentSpecial != null ? "Item do Windows — veja o método oficial ao lado" : "Protegido: não pode ser apagado por aqui") : "", m.IsDir, !prot);

            btnWho.Enabled = true;
            if (currentSpecial != null && currentSpecial.ActionId != "" && checkedPaths.Count == 0)
            {
                btnOfficialWin.Text = currentSpecial.ActionLabel != "" ? currentSpecial.ActionLabel : "Método oficial";
                btnOfficialWin.Visible = true;
            }
            else
            {
                btnOfficialWin.Visible = false;
            }

            // Carrega metadados completos e prévia de forma assíncrona
            int seq = ++inspectSeq;
            Work.Run(delegate
            {
                FileMetadata meta = FileInspect.Inspect(m.Path, m.IsDir);
                Work.Post(this, delegate
                {
                    if (seq != inspectSeq || IsDisposed) { if (meta.ImagePreview != null) meta.ImagePreview.Dispose(); return; }
                    if (lastPreviewBmp != null) { lastPreviewBmp.Dispose(); lastPreviewBmp = null; }
                    lastPreviewBmp = meta.ImagePreview;

                    Detail d = new Detail();
                    d.Title = meta.Special != null ? meta.Special.Title : m.Name;
                    d.Pill = meta.Special != null ? "Item do Windows · bloqueado" : (prot ? "Protegido" : meta.TypeName);
                    d.PillColor = meta.Special != null ? Theme.Amber : (prot ? Theme.Muted : Theme.Accent);
                    d.AdviceHead = meta.Special != null ? "MÉTODO OFICIAL (SEM EXCLUSÃO MANUAL)" : "O QUE É E RISCO";
                    d.Advice = meta.Special != null
                        ? meta.Special.WhatIsIt + "\n\nPor que ocupa espaço: " + meta.Special.WhyBig + "\n\nRisco: " + meta.Special.Risk + "\n\nComo limpar: " + meta.Special.OfficialMethod
                        : (meta.WhatIsIt != "" ? meta.WhatIsIt + "\n\nRisco: " + meta.Risk : "Risco estimado: " + meta.Risk);
                    d.Add("TIPO E TAMANHO", meta.TypeName + "  ·  " + Fmt.Size(m.Size) + (m.Pct > 0 ? " (" + Fmt.Pct(m.Pct) + ")" : ""));
                    if (meta.Owner != "") d.Add("DONO (NTFS)", meta.Owner);
                    if (meta.Publisher != "" || meta.FileVersion != "") d.Add("EDITOR / VERSÃO", (meta.Publisher != "" ? meta.Publisher : "—") + (meta.FileVersion != "" ? " · v" + meta.FileVersion : ""));
                    if (meta.SignatureStatus != "") d.Add("ASSINATURA DIGITAL", meta.SignatureStatus + (meta.SignerName != "" ? "\n" + meta.SignerName : ""));
                    string dates = "";
                    if (meta.Created.HasValue) dates += "Criado: " + meta.Created.Value.ToString("dd/MM/yyyy HH:mm");
                    if (meta.Modified.HasValue) dates += (dates != "" ? "\n" : "") + "Modificado: " + meta.Modified.Value.ToString("dd/MM/yyyy HH:mm");
                    if (meta.Accessed.HasValue) dates += (dates != "" ? "\n" : "") + "Acesso: " + meta.Accessed.Value.ToString("dd/MM/yyyy HH:mm");
                    if (dates != "") d.Add("DATAS", dates);
                    d.PreviewImage = meta.ImagePreview;
                    d.PreviewText = meta.TextPreview;
                    d.Path = m.Path;
                    Detail.Show(d);
                });
            });
        }

        void WhoUsesSelected()
        {
            MapItem m = Sel();
            if (m == null) return;
            int checkedFiles = 0; bool trunc = false;
            List<Locker> lockers = new List<Locker>();
            Op op = new Op { Title = "Quem está usando?", Step = m.Name, Indeterminate = true, AutoClose = true, ShowStats = false };
            ProgressPanel.Go(op, delegate { lockers = FileLock.Find(m.Path, out checkedFiles, out trunc); }, delegate
            {
                using (LockDialog dlg = new LockDialog(m.Path, lockers, checkedFiles, trunc))
                    dlg.ShowDialog(this);
            });
        }

        void TrashMultiSelected()
        {
            if (checkedPaths.Count == 0) return;
            List<CleanPickItem> picks = new List<CleanPickItem>();
            foreach (string p in checkedPaths)
            {
                MapItem m = currentItems.FirstOrDefault(x => x.Path == p) ?? currentTop.FirstOrDefault(x => x.Path == p);
                if (m == null || Protected(m)) continue;
                picks.Add(new CleanPickItem { Label = m.Name, Sub = m.Path, Size = m.Size, Icon = m.IsDir ? 0 : 1, Checked = true, Tag = m });
            }
            if (picks.Count == 0) return;
            using (ConfirmCleanDialog dlg = new ConfirmCleanDialog("Mover itens selecionados para a Lixeira", picks, "Total selecionado será enviado para a Lixeira do Windows.", true))
            {
                dlg.OkText = "Mover para Lixeira";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                int ok = 0; long freed = 0;
                foreach (CleanPickItem it in dlg.Items.Where(x => x.Checked))
                {
                    MapItem m = it.Tag as MapItem;
                    if (m == null) continue;
                    if (Recycle.Trash(m.Path) == null) { ok++; freed += m.Size; }
                }
                HistoryLog.Add("Limpeza", "Exclusão múltipla (Armazenamento)", ok + " item(ns)", "Sucesso", Fmt.Size(freed), "Movido para Lixeira", true, "", "recycle_bin");
                checkedPaths.Clear();
                cache.Clear();
                ScanDir(currentDir, false);
                LoadPlaces();
                Toast(ok + " item(ns) movido(s) para a Lixeira (" + Fmt.Size(freed) + ")", ToastKind.Success);
            }
        }

        void UpdateBtns() { btnCsv.Enabled = currentItems.Count > 0; }

        // ------------------------------------------------------------------ exportar e apagar
        // CSV com ponto e vírgula e UTF-8 com BOM: o Excel em português abre direto, com acentos certos
        public static string CsvEscape(string s)
        {
            if (s == null) return "";
            if (s.IndexOfAny(new char[] { ';', '"', '\n', '\r' }) >= 0) return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
        }

        void ExportCsv()
        {
            if (currentItems.Count == 0) return;
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = "Planilha CSV (*.csv)|*.csv";
                sfd.FileName = "armazenamento-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".csv";
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    System.Text.StringBuilder sb = new System.Text.StringBuilder();
                    sb.AppendLine("Nome;Tipo;Tamanho (bytes);Tamanho;% da pasta;Arquivos;Modificado;Caminho");
                    foreach (MapItem m in currentItems)
                        sb.AppendLine(string.Join(";", new string[] {
                            CsvEscape(m.Name), m.IsDir ? "Pasta" : FileKinds.Names[Math.Max(0, m.Kind)], m.Size.ToString(), CsvEscape(Fmt.Size(m.Size)), m.Pct.ToString("0.0"), m.Files.ToString(),
                            m.Newest > 0 ? new DateTime(m.Newest, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "", CsvEscape(m.Path) }));
                    File.WriteAllText(sfd.FileName, sb.ToString(), new System.Text.UTF8Encoding(true));
                    Info(this, "Exportado: " + sfd.FileName);
                }
                catch (Exception ex) { Info(this, "Não foi possível salvar: " + ex.Message); }
            }
        }

        public override void RefreshTheme() { Rebuild(); base.RefreshTheme(); }

        void TrashSelected()
        {
            MapItem m = Sel();
            if (m == null) return;
            if (Protected(m)) { Info(this, "Este item é protegido ou faz parte do sistema."); return; }
            if (!Confirm(this, "Mover para a Lixeira?\n\n" + m.Path + "\n(" + Fmt.Size(m.Size) + ")", "Confirmar Lixeira", true, "Mover para Lixeira", "Cancelar")) return;
            string err = Recycle.Trash(m.Path);
            if (err != null) { Info(this, err); return; }
            HistoryLog.Add("Limpeza", "Mapa de Armazenamento", m.Name, "Sucesso", Fmt.Size(m.Size), "Movido para Lixeira", true, "", "recycle_bin");
            cache.Clear(); selectedPath = "";
            ScanDir(currentDir, false);
            LoadPlaces();
        }
    }
}

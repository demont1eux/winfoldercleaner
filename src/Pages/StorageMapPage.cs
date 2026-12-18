using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Nova aba: Mapa de Armazenamento com visualização Treemap, grandes arquivos e navegação por diretórios.
    public class StorageMapPage : ListPage
    {
        class MapItem
        {
            public string Name = "", Path = "";
            public long Size;
            public int Files;
            public bool IsDir;
            public double Pct;
        }

        readonly TreemapView treemap = new TreemapView();
        readonly Stack<string> history = new Stack<string>();
        readonly FlatBtn btnPick, btnBack, btnUp, btnRefresh, btnInto, btnOpen, btnTrash;
        string currentDir = "";
        List<MapItem> currentItems = new List<MapItem>();
        CancellationTokenSource cts;
        bool scanning;

        public StorageMapPage() : base("Armazenamento", "Mapa visual (Treemap) de pastas e arquivos grandes — clique para inspecionar, duplo clique para entrar")
        {
            List.ColTitle = "PASTA / ARQUIVO"; List.ColM1 = "ITENS"; List.ColM2 = "% DO TOTAL"; List.ColSize = "TAMANHO"; List.ColPill = "TIPO";
            Extra = treemap;
            ExtraH = Theme.Px(250);

            btnPick = new FlatBtn("Escolher pasta / disco", 1, Ico.Folder); btnPick.Dropdown = true;
            btnPick.Click += delegate { ShowPickMenu(); };
            btnBack = new FlatBtn("", 0, Ico.Back); btnBack.Tip = "Voltar"; btnBack.Enabled = false;
            btnBack.Click += delegate { GoBack(); };
            btnUp = new FlatBtn("", 0, Ico.Up); btnUp.Tip = "Pasta acima"; btnUp.Enabled = false;
            btnUp.Click += delegate { GoUp(); };
            btnRefresh = new FlatBtn("", 0, Ico.Refresh); btnRefresh.Tip = "Reescanear";
            btnRefresh.Click += delegate { if (currentDir != "") ScanDir(currentDir, false); };
            AddHead(btnRefresh); AddHead(btnUp); AddHead(btnBack); AddHead(btnPick);

            btnInto = new FlatBtn("Abrir no mapa", 1, Ico.Enter);
            btnInto.Click += delegate { MapItem m = Sel(); if (m != null && m.IsDir) ScanDir(m.Path, true); };
            btnOpen = new FlatBtn("Abrir no Explorer", 0, Ico.External);
            btnOpen.Click += delegate { MapItem m = Sel(); if (m != null) OpenInExplorer(m.Path); };
            btnTrash = new FlatBtn("Mover para Lixeira", 2, Ico.Trash);
            btnTrash.Click += delegate { TrashSelected(); };
            AddBtn(btnInto, true); AddBtn(btnOpen, false); AddBtn(btnTrash, false);

            treemap.NodeSelected += delegate(TreemapNode n)
            {
                MapItem m = n.Tag as MapItem;
                if (m == null) return;
                Row r = List.Items.FirstOrDefault(x => x.Tag == m);
                if (r != null) List.Select(r);
            };
            treemap.NodeActivated += delegate(TreemapNode n)
            {
                MapItem m = n.Tag as MapItem;
                if (m != null && m.IsDir) ScanDir(m.Path, true);
            };
            List.OpenRequested += delegate { MapItem m = Sel(); if (m != null && m.IsDir) ScanDir(m.Path, true); };
            List.EmptyText = "Nenhum item encontrado nesta pasta.";
            UpdateBtns();
        }

        public void Load()
        {
            if (currentDir == "" && !scanning)
            {
                string def = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!Directory.Exists(def)) { DriveInfo[] ds = Scanner.LocalDrives(); if (ds.Length > 0) def = ds[0].RootDirectory.FullName; }
                if (Directory.Exists(def)) ScanDir(def, false);
            }
        }

        MapItem Sel() { return List.Selected != null ? List.Selected.Tag as MapItem : null; }
        protected override void OnSearch() { Rebuild(); }
        protected override void OnSelected() { ShowDetail(); UpdateBtns(); }

        void ShowPickMenu()
        {
            ContextMenuStrip m = Theme.Menu();
            foreach (DriveInfo d in Scanner.LocalDrives())
            {
                string root = d.RootDirectory.FullName;
                string label = root + " (" + Fmt.Size(d.TotalSize - d.TotalFreeSpace) + " usados)";
                Theme.Item(m, label, delegate { ScanDir(root, true); });
            }
            m.Items.Add(new ToolStripSeparator());
            Theme.Item(m, "Pasta do Usuário", delegate { ScanDir(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), true); });
            Theme.Item(m, "Escolher outra pasta...", delegate
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog())
                {
                    if (fbd.ShowDialog(this) == DialogResult.OK) ScanDir(fbd.SelectedPath, true);
                }
            });
            m.Show(btnPick, new Point(0, btnPick.Height + 2));
        }

        void GoBack()
        {
            if (history.Count == 0) return;
            ScanDir(history.Pop(), false);
        }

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

        public void ScanDir(string dir, bool pushHistory)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            if (cts != null) { try { cts.Cancel(); } catch { } }
            if (pushHistory && currentDir != "" && !string.Equals(currentDir, dir, StringComparison.OrdinalIgnoreCase))
                history.Push(currentDir);
            currentDir = dir;
            btnBack.Enabled = history.Count > 0;
            btnUp.Enabled = Directory.GetParent(currentDir.TrimEnd('\\', '/')) != null;

            CancellationTokenSource myCts = new CancellationTokenSource();
            cts = myCts;
            scanning = true;
            SetBusy("Mapeando armazenamento em " + dir + "...");

            Work.Run(delegate
            {
                List<MapItem> items = new List<MapItem>();
                try
                {
                    DirectoryInfo di = new DirectoryInfo(dir);
                    var raw = di.EnumerateFileSystemInfos().ToList();
                    var dirTasks = new List<FileSystemInfo>();
                    foreach (FileSystemInfo fsi in raw)
                    {
                        if (myCts.IsCancellationRequested) return;
                        FileAttributes at = 0;
                        try { at = fsi.Attributes; } catch { continue; }
                        if ((at & FileAttributes.ReparsePoint) != 0) continue; // nunca atravessa symlinks/junctions
                        if ((at & FileAttributes.Directory) != 0) dirTasks.Add(fsi);
                        else
                        {
                            long sz = 0; try { sz = ((FileInfo)fsi).Length; } catch { }
                            items.Add(new MapItem { Name = fsi.Name, Path = fsi.FullName, Size = sz, Files = 1, IsDir = false });
                        }
                    }

                    // Medição paralela de subpastas (até 6 threads) para carregamento muito mais rápido
                    int idx = -1;
                    int workers = Math.Max(1, Math.Min(6, dirTasks.Count));
                    var threads = new Thread[workers];
                    for (int w = 0; w < workers; w++)
                    {
                        threads[w] = new Thread(delegate()
                        {
                            while (!myCts.IsCancellationRequested)
                            {
                                int k = Interlocked.Increment(ref idx);
                                if (k >= dirTasks.Count) break;
                                FileSystemInfo df = dirTasks[k];
                                long sz = 0; int fc = 0;
                                DirSizeSafe(df.FullName, myCts.Token, ref sz, ref fc);
                                lock (items) items.Add(new MapItem { Name = df.Name, Path = df.FullName, Size = sz, Files = fc, IsDir = true });
                            }
                        });
                        threads[w].IsBackground = true;
                        threads[w].Start();
                    }
                    foreach (Thread th in threads) th.Join();
                }
                catch { }
                if (myCts.IsCancellationRequested) return;

                items = items.OrderByDescending(x => x.Size).ToList();
                long total = Math.Max(1L, items.Sum(x => x.Size));
                foreach (MapItem m in items) m.Pct = 100.0 * m.Size / total;

                Work.Post(this, delegate
                {
                    if (myCts.IsCancellationRequested || IsDisposed) return;
                    scanning = false;
                    SetBusy(null);
                    currentItems = items;
                    MapItem top = items.FirstOrDefault();
                    Sub.Text = dir + "  ·  " + Fmt.Size(items.Sum(x => x.Size)) + " em " + items.Count + " itens" + (top != null ? "  ·  Maior: " + top.Name + " (" + Fmt.Size(top.Size) + ")" : "");
                    Rebuild();
                });
            });
        }

        static void DirSizeSafe(string dir, CancellationToken ct, ref long size, ref int files)
        {
            Stack<string> st = new Stack<string>();
            st.Push(dir);
            while (st.Count > 0)
            {
                if (ct.IsCancellationRequested) return;
                string cur = st.Pop();
                try
                {
                    foreach (string f in Directory.GetFiles(cur))
                    {
                        if (ct.IsCancellationRequested) return;
                        try { size += new FileInfo(f).Length; files++; } catch { }
                    }
                    foreach (string d in Directory.GetDirectories(cur))
                    {
                        try
                        {
                            if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue;
                            st.Push(d);
                        }
                        catch { }
                    }
                }
                catch { }
            }
        }

        void Rebuild()
        {
            string q = Search.Text.Trim().ToLowerInvariant();
            IEnumerable<MapItem> filtered = currentItems;
            if (q != "") filtered = filtered.Where(x => x.Name.ToLowerInvariant().Contains(q));
            List<MapItem> list = filtered.OrderByDescending(x => x.Size).ToList();

            List<TreemapNode> tnodes = new List<TreemapNode>();
            foreach (MapItem m in list.Where(x => x.Size > 0).Take(40))
            {
                tnodes.Add(new TreemapNode
                {
                    Name = m.Name,
                    Path = m.Path,
                    Size = m.Size,
                    IsDir = m.IsDir,
                    Color = m.IsDir ? Theme.Accent : Theme.Green,
                    Tag = m
                });
            }
            treemap.SetNodes(tnodes);

            long max = list.Count > 0 ? Math.Max(1L, list.Max(x => x.Size)) : 1L;
            List<Row> rows = new List<Row>();
            foreach (MapItem x in list)
            {
                MapItem item = x;
                bool prot = Guard.IsSystem(item.Path) || Guard.IsRoot(item.Path) || Protect.Has(item.Path);
                rows.Add(new Row
                {
                    Title = item.Name,
                    Sub = item.Path,
                    Icon = item.IsDir ? 0 : 1,
                    IconPath = item.Path,
                    M1 = item.IsDir ? Fmt.Num(item.Files) + " arq." : "Arquivo",
                    M2 = item.Pct.ToString("0.0") + "%",
                    M2Color = item.Pct >= 25 ? Theme.Amber : Theme.Text,
                    SizeText = Fmt.Size(item.Size),
                    Bar = (double)item.Size / max,
                    BarColor = item.IsDir ? Theme.Accent : Theme.Green,
                    Pill = prot ? "Protegido" : (item.IsDir ? "Pasta" : "Arquivo"),
                    PillColor = prot ? Theme.Green : (item.IsDir ? Theme.Blue : Theme.Muted),
                    Tag = item,
                    DetailFn = delegate
                    {
                        Detail d = new Detail { Title = item.Name, Path = item.Path, Pill = item.IsDir ? "Pasta" : "Arquivo", PillColor = item.IsDir ? Theme.Blue : Theme.Green };
                        d.AdviceHead = "RESUMO";
                        d.Advice = (item.IsDir ? "Pasta com " + Fmt.Num(item.Files) + " arquivos, ocupando " : "Arquivo ocupando ") + Fmt.Size(item.Size) + " (" + item.Pct.ToString("0.0") + "% do diretório atual).";
                        if (prot) d.Advice += "\n\nItem protegido ou do sistema: não pode ser apagado por aqui.";
                        return d;
                    }
                });
            }
            List.SetItems(rows, false);
            UpdateBtns();
        }

        void UpdateBtns()
        {
            MapItem m = Sel();
            btnInto.Enabled = m != null && m.IsDir;
            btnOpen.Enabled = m != null;
            bool canTrash = m != null && !Guard.IsSystem(m.Path) && !Guard.IsRoot(m.Path) && !Protect.Has(m.Path);
            btnTrash.Enabled = canTrash;
        }

        void TrashSelected()
        {
            MapItem m = Sel();
            if (m == null) return;
            if (Guard.IsSystem(m.Path) || Guard.IsRoot(m.Path) || Protect.Has(m.Path))
            {
                Info(this, "Este item é protegido ou faz parte do sistema.");
                return;
            }
            if (MessageBox.Show(this, "Mover para a Lixeira?\n\n" + m.Path + "\n(" + Fmt.Size(m.Size) + ")", "Confirmar Lixeira", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            string err = Recycle.Trash(m.Path);
            if (err != null) { Info(this, err); return; }
            HistoryLog.Add("Limpeza", "Mapa de Armazenamento", m.Name, "Sucesso", Fmt.Size(m.Size), "Movido para Lixeira", true, "", "recycle_bin");
            ScanDir(currentDir, false);
        }
    }
}

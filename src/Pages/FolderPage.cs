using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Aba "Pastas" (navega e analisa qualquer pasta) e aba "Scanner" (o que mais pesa e está parado)
    public class FolderPage : ListPage
    {
        class BackItem { public string[] Roots; public Entry Parent; }
        readonly bool scanner; readonly MainForm owner;
        ScanJob job; string[] curRoots; Entry curParent;
        readonly List<BackItem> back = new List<BackItem>();
        readonly HashSet<Entry> checkedSet = new HashSet<Entry>(), removed = new HashSet<Entry>();
        Bucket? bucketFilter; string kindFilter = ""; int sortMode = 1, idleMin; string chipSig = "";
        bool finalized, busy; DateTime lastRefill = DateTime.MinValue;
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
        readonly Label hero = new Label(); readonly SegCard[] cards = new SegCard[4];
        readonly Label selInfo = new Label();
        readonly FlatBtn btnLock, btnPick, btnBack, btnUp, btnSort, btnSelAll, btnSafe, btnClear, btnTrash, btnOpen, btnInto, btnTeach, btnClean, btnCleanAllCaches, btnProtect, btnProtList, btnEmpty;
        readonly ContextMenuStrip pickMenu = Theme.Menu();
        readonly List<string> recent = new List<string>();

        public FolderPage(MainForm o, bool scannerMode)
            : base(scannerMode ? "Scanner" : "Pastas", scannerMode ? "O que mais pesa no PC e está há mais tempo sem uso" : "")
        {
            owner = o; scanner = scannerMode; tick.Interval = 250; tick.Tick += delegate { OnTick(); };
            List.ColTitle = "PASTA / ARQUIVO"; List.ColM1 = ""; List.ColM2 = ""; List.ColSize = "TAMANHO"; List.ColPill = "CATEGORIA";
            Panel extra = new BufferedPanel(); extra.BackColor = Theme.Bg; Extra = extra; ExtraH = Theme.Px(126);
            hero.Font = Theme.Display(14.5f); hero.ForeColor = Theme.Text; hero.BackColor = Theme.Bg; hero.AutoSize = false; extra.Controls.Add(hero);
            for (int i = 0; i < 4; i++)
            {
                SegCard c = new SegCard((Bucket)i); cards[i] = c; extra.Controls.Add(c);
                Bucket bk = (Bucket)i;
                c.Click += delegate { bucketFilter = bucketFilter.HasValue && bucketFilter.Value == bk ? (Bucket?)null : bk; Refill(false); };
            }
            extra.Resize += delegate
            {
                hero.SetBounds(0, 0, extra.Width, Theme.Px(28));
                int gap = Theme.Px(10), cw = (extra.Width - gap * 3) / 4;
                for (int i = 0; i < 4; i++)
                {
                    int w0 = (i == 3) ? Math.Max(40, extra.Width - 3 * (cw + gap)) : cw;
                    cards[i].SetBounds(i * (cw + gap), Theme.Px(34), w0, Theme.Px(86));
                }
            };

            Panel bar = new BufferedPanel(); bar.BackColor = Theme.Panel; bar.Tag = "panel"; BottomCtl = bar; BottomH = Theme.Px(54);
            selInfo.Tag = "muted";
            bar.Paint += delegate(object s, PaintEventArgs pe)
            {
                pe.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                pe.Graphics.Clear(Theme.Bg);
                Theme.FillRound(pe.Graphics, new Rectangle(0, 0, bar.Width - 1, bar.Height - 1), Theme.RadiusCard, Theme.Panel, Theme.Border);
            };
            selInfo.ForeColor = Theme.Muted; selInfo.BackColor = Theme.Panel; selInfo.Font = Theme.F(9.2f, FontStyle.Regular); selInfo.TextAlign = ContentAlignment.MiddleLeft; selInfo.AutoSize = false;
            btnSelAll = new FlatBtn("Selecionar tudo", 0, Ico.CheckAll); btnSafe = new FlatBtn("Marcar \"Pode apagar\"", 0, Ico.Sparkle); btnClear = new FlatBtn("Limpar seleção", 0, Ico.Close); btnTrash = new FlatBtn("Mover para a Lixeira", 2, Ico.Trash);
            btnSelAll.Click += delegate { SelectAll(); };
            btnSafe.Click += delegate { SelectSafe(); }; btnClear.Click += delegate { checkedSet.Clear(); Refill(true); };
            btnTrash.Click += delegate { TrashEntries(checkedSet.ToList()); };
            bar.Controls.Add(selInfo); bar.Controls.Add(btnSelAll); bar.Controls.Add(btnSafe); bar.Controls.Add(btnClear); bar.Controls.Add(btnTrash);
            bar.Resize += delegate
            {
                int h = Theme.Px(34), y = (bar.Height - h) / 2, x = bar.Width - Theme.Px(12);
                int wTrash = Math.Max(Theme.Px(150), btnTrash.Measure());
                int wClear = Math.Max(Theme.Px(110), btnClear.Measure());
                int wSafe = Math.Max(Theme.Px(150), btnSafe.Measure());
                int wAll = Math.Max(Theme.Px(120), btnSelAll.Measure());
                btnTrash.SetBounds(x - wTrash, y, wTrash, h); x -= wTrash + Theme.Px(6);
                btnClear.SetBounds(x - wClear, y, wClear, h); x -= wClear + Theme.Px(6);
                btnSafe.SetBounds(x - wSafe, y, wSafe, h); x -= wSafe + Theme.Px(6);
                btnSelAll.SetBounds(x - wAll, y, wAll, h); x -= wAll + Theme.Px(8);
                selInfo.SetBounds(Theme.Px(14), Theme.Px(4), Math.Max(50, x - Theme.Px(14)), bar.Height - Theme.Px(8));
            };

            btnOpen = new FlatBtn("Abrir no Explorer", 0, Ico.External); btnInto = new FlatBtn(scanner ? "Ver em Pastas" : "Analisar por dentro", 0, Ico.Enter);
            btnTeach = new FlatBtn("Ensinar app", 0, Ico.Pencil); btnTeach.Tip = "Ensinar: de qual app é esta pasta?";
            btnClean = new FlatBtn("Limpar cache de dentro", 4, Ico.Sparkle);
            btnProtect = new FlatBtn("Proteger", 0, Ico.Shield); btnProtect.Tip = "Proteger: o programa nunca apaga nem limpa esta pasta";
            btnProtect.Click += delegate { ToggleProtect(Sel()); };
            btnProtList = new FlatBtn("Protegidos", 0, Ico.Shield); btnProtList.Tip = "Ver e gerenciar as pastas protegidas";
            btnProtList.Click += delegate { OpenProtected(); };
            btnOpen.Click += delegate { Entry e = Sel(); if (e != null) OpenInExplorer(e.Path); };
            btnInto.Click += delegate { EnterSelected(); };
            btnTeach.Click += delegate { Teach(); };
            btnClean.Click += delegate { CleanCache(Sel()); };
            btnLock = new FlatBtn("Quem está usando?", 0, Ico.Search); btnLock.Tip = "Mostra os programas que estão com este arquivo ou pasta aberto (por isso não dá para apagar)";
            btnLock.Click += delegate { WhoUses(Sel()); };
            AddBtn(btnClean, true); AddBtn(btnOpen, false); AddBtn(btnInto, false); AddBtn(btnTeach, false); AddBtn(btnProtect, false); AddBtn(btnLock, false);

            btnCleanAllCaches = new FlatBtn("Limpar todos os caches", 4, Ico.Sparkle);
            btnCleanAllCaches.Visible = false;
            btnCleanAllCaches.Click += delegate { CleanAllCaches(); };

            if (!scanner)
            {
                btnPick = new FlatBtn("Pasta", 1, Ico.Folder); btnPick.Dropdown = true;
                btnBack = new FlatBtn("", 0, Ico.Back); btnBack.Tip = "Voltar para a pasta anterior";
                btnUp = new FlatBtn("", 0, Ico.Up); btnUp.Tip = "Subir para a pasta de cima";
                btnSort = new FlatBtn("Ordenar", 0, Ico.Sort); btnSort.Dropdown = true;
                FlatBtn btnRe = new FlatBtn("", 0, Ico.Refresh), btnCsv = new FlatBtn("", 0, Ico.Export);
                btnRe.Tip = "Atualizar (escanear de novo)"; btnCsv.Tip = "Exportar a lista para CSV (Excel)";
                btnEmpty = new FlatBtn("Pastas vazias", 0, Ico.FolderMinus); btnEmpty.Tip = "Procurar pastas vazias aqui dentro e apagar as que você marcar";
                btnPick.Click += delegate { ShowPickMenu(); }; btnBack.Click += delegate { GoBack(); }; btnUp.Click += delegate { GoUp(); }; btnSort.Click += delegate { SortMenu(); };
                btnRe.Click += delegate { if (curRoots != null) StartScan(curRoots, curParent, false); }; btnCsv.Click += delegate { ExportCsv(); };
                btnEmpty.Click += delegate { EmptyFolders(); };
                AddHead(btnCleanAllCaches); AddHead(btnProtList); AddHead(btnEmpty); AddHead(btnRe); AddHead(btnCsv); AddHead(btnSort); AddHead(btnUp); AddHead(btnBack); AddHead(btnPick);
                btnBack.Enabled = false; btnUp.Enabled = false;
                LoadRecent();
            }
            else
            {
                FlatBtn btnRe = new FlatBtn("Escanear de novo", 1, Ico.Refresh); btnRe.Click += delegate { Begin(); };
                AddHead(btnCleanAllCaches); AddHead(btnProtList); AddHead(btnRe);
            }
            List.OpenRequested += delegate { EnterSelected(); };
            List.CheckedChanged += delegate(object s, EventArgs ev) { Row r = (Row)s; Entry e = r.Tag as Entry; if (e == null) return; if (r.Checked) checkedSet.Add(e); else checkedSet.Remove(e); UpdateSel(); };
            List.EmptyText = scanner ? "Nada pesado e parado por aqui." : "Nada aqui.";
            UpdateSel(); UpdateProtBtn();
        }

        Entry Sel() { return List.Selected != null ? List.Selected.Tag as Entry : null; }
        protected override void OnSearch() { Refill(false); }
        protected override void OnSelected() { ShowDetail(); UpdateButtons(); }

        // ------------------------------------------------------------------ varredura
        public void Begin()
        {
            if (scanner) { string[] r = Scanner.AppDataRoots(); if (r.Length == 0) { Info(this, "Não encontrei a pasta AppData neste computador."); return; } StartScan(r, null, false); }
        }

        public void StartScan(string[] roots, Entry parent, bool pushBack)
        {
            if (busy) return;
            if (roots == null || roots.Length == 0) { Info(this, "Nenhuma pasta encontrada para analisar."); return; }
            if (job != null) job.Cancel = true;
            if (pushBack && curRoots != null && !SameRoots(curRoots, roots)) back.Add(new BackItem { Roots = curRoots, Parent = curParent });
            if (!scanner) { btnBack.Enabled = back.Count > 0; btnUp.Enabled = ParentOf(roots) != null; AddRecent(roots); }
            curRoots = roots; curParent = parent;
            checkedSet.Clear(); removed.Clear(); List.SetItems(new List<Row>(), false); Detail.Show(null);
            bucketFilter = null; kindFilter = ""; chipSig = ""; Search.Text = "";
            finalized = false; lastRefill = DateTime.MinValue;
            job = Scanner.Start(roots, parent);
            if (!scanner) Sub.Text = Scanner.DescribeRoots(roots) + "  ·  nada é apagado sem você confirmar";
            else Sub.Text = "Escaneando o AppData inteiro...";
            hero.Text = "Analisando...";
            tick.Start(); UpdateSel();
        }
        static bool SameRoots(string[] a, string[] b) { return a.Length == b.Length && a.Zip(b, (x, y) => string.Equals(x, y, StringComparison.OrdinalIgnoreCase)).All(x => x); }

        void OnTick()
        {
            if (job == null) return;
            bool fin = job.Finished;
            if (!fin)
            {
                Sub.Text = (job.Listed && job.Total > 0 ? "Analisando... " + Fmt.Num(job.DoneCount) + " de " + Fmt.Num(job.Total) + " itens  ·  " : "") + job.Status;
                if (job.Listed && (DateTime.Now - lastRefill).TotalMilliseconds < 800 && lastRefill != DateTime.MinValue) return;
            }
            if (fin && finalized) return;
            lastRefill = DateTime.Now;
            Refill(true);
            if (fin)
            {
                finalized = true; tick.Stop();
                Entry[] all = job.Snapshot().Except(removed).ToArray();
                Sub.Text = Fmt.Num(all.Length) + " itens em " + job.Seconds.ToString("0.0") + "s  ·  " + Fmt.Size(all.Sum(x => x.Size)) + " no total" + (scanner ? "" : "  ·  duplo clique entra na pasta");
                if (job.Error != "") Sub.Text = "Aviso: " + job.Error.Split(new[] { '\n' })[0];
            }
        }

        // ------------------------------------------------------------------ lista / filtros
        IEnumerable<Entry> Base()
        {
            if (job == null) return new Entry[0];
            IEnumerable<Entry> q = job.Snapshot().Except(removed);
            if (scanner) q = q.Where(e => e.Done && e.IsDir && !e.Protected && !e.IsJunction && e.Size >= 50L * 1048576);
            return q;
        }
        IEnumerable<Entry> VisibleItems()
        {
            IEnumerable<Entry> q = Base();
            if (scanner && idleMin > 0) q = q.Where(e => e.Idle >= idleMin);
            if (bucketFilter.HasValue) q = q.Where(e => e.Done && e.Bucket == bucketFilter.Value);
            switch (kindFilter)
            {
                case "clean": q = q.Where(e => e.Done && (e.IsCache || e.CanClean)); break;
                case "orphan": q = q.Where(e => e.IsDir && !e.Matched); break;
                case "dirs": q = q.Where(e => e.IsDir); break;
                case "files": q = q.Where(e => !e.IsDir); break;
            }
            string s = (Search.Text ?? "").Trim().ToLowerInvariant();
            if (s != "") q = q.Where(e => (e.Name + " " + e.App + " " + e.Desc + " " + e.Path).ToLowerInvariant().Contains(s));
            return q;
        }

        static double Score(Entry e) { return e.Size * (1.0 + Math.Min(720, Math.Max(0, e.Idle)) / 30.0); }

        void Refill(bool keepScroll)
        {
            if (job == null) return;
            List<Entry> items = VisibleItems().ToList();
            Comparison<Entry> cmp;
            if (scanner) cmp = (a, b) => Score(b).CompareTo(Score(a));
            else switch (sortMode)
                {
                    case 1: cmp = (a, b) => b.Size.CompareTo(a.Size); break;
                    case 2: cmp = (a, b) => b.Idle.CompareTo(a.Idle); break;
                    case 3: cmp = (a, b) => b.CleanBytes.CompareTo(a.CleanBytes); break;
                    case 4: cmp = (a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); break;
                    default:
                        cmp = (a, b) =>
                        {
                            int pa = a.Done ? (int)a.Bucket : 9, pb = b.Done ? (int)b.Bucket : 9;
                            int c = pa.CompareTo(pb); return c != 0 ? c : b.Size.CompareTo(a.Size);
                        };
                        break;
                }
            items.Sort(cmp);
            long totalSize = Math.Max(1, items.Where(x => x.Done).Sum(x => x.Size));
            List<Row> rows = new List<Row>(items.Count);
            foreach (Entry e in items) rows.Add(BuildRow(e, totalSize));
            List.SetItems(rows, keepScroll);
            BuildChips();
            UpdateHero();
            ShowDetail(); UpdateSel();
        }

        Row BuildRow(Entry e, long totalSize)
        {
            Row r = new Row(); Color bc = Theme.BucketColor(e.Bucket);
            r.Title = e.Name; r.Tag = e; r.Icon = e.IsDir ? (e.IsCache ? 2 : 0) : 1; r.IconPath = e.Path;
            List<string> p = new List<string>();
            if (e.Base != "" && !scanner) p.Add(e.Base); else if (scanner && e.Base != "") p.Add(e.Base);
            if (e.App != "" && !string.Equals(e.App, e.Name, StringComparison.OrdinalIgnoreCase)) p.Add(e.App); else if (e.App == "" && e.Done && e.IsDir) p.Add("sem dono");
            if (e.Taught) p.Add("ensinado");
            if (e.UserProtected) p.Add("protegido por você"); else if (e.ProtectedInside) p.Add("tem item protegido");
            if (e.Running != "") p.Add("rodando"); else if (e.InstalledState == "no" && e.Done) p.Add("não instalado");
            if (e.IsCache) p.Add("cache"); else if (e.Regen) p.Add("recriável");
            if (e.Done && e.IsDir) p.Add(Fmt.Num(e.Files) + (e.Files == 1 ? " arquivo" : " arquivos"));
            if (e.Done && e.UseDays.HasValue) p.Add(Fmt.Ago(e.UseDays));
            if (e.Done && e.CanClean) p.Add("↓ " + Fmt.Size(e.CleanBytes) + " cache");
            r.Sub = string.Join("  ·  ", p.ToArray());
            if (e.Done)
            {
                r.SizeText = Fmt.Size(e.Size);
                r.Pct = totalSize > 0 && e.Size > 0 ? Math.Min(100.0, 100.0 * e.Size / totalSize) : -1;
                r.Bar = r.Pct >= 0 ? r.Pct / 100.0 : 0; r.BarColor = bc;
                r.Pill = Theme.BucketName(e.Bucket); r.PillColor = bc; r.StripeColor = bc;
                if (e.UserProtected) { r.Pill = "Protegido"; r.PillColor = Theme.Green; r.StripeColor = Theme.Green; }
            }
            else { r.SizeText = "…"; r.Pill = "analisando"; r.PillColor = Theme.Muted; }
            r.Locked = e.Protected; r.Shield = !e.Protected && (e.UserProtected || e.ProtectedInside);
            r.Checkable = !e.Untouchable; r.Checked = !e.Untouchable && checkedSet.Contains(e);
            r.DetailFn = delegate { return BuildDetail(e); };
            return r;
        }

        void BuildChips()
        {
            if (job == null) return;
            if (scanner)
            {
                string sg = "s" + idleMin; if (sg == chipSig) return; chipSig = sg; ClearChips();
                ChipLabel("Parado há:");
                int[] vals = new int[] { 0, 30, 90, 180, 365 }; string[] names = new string[] { "Qualquer tempo", "+30 dias", "+90 dias", "+180 dias", "+1 ano" };
                for (int i = 0; i < vals.Length; i++) { int v = vals[i]; Chip(names[i], idleMin == v, delegate { idleMin = v; chipSig = ""; Refill(false); }); }
                DoLayout();
                return;
            }
            Entry[] all = Base().ToArray();
            int clean = all.Count(x => x.Done && (x.IsCache || x.CanClean)), orphan = all.Count(x => x.IsDir && !x.Matched), dirs = all.Count(x => x.IsDir), files = all.Count(x => !x.IsDir);
            string sig = kindFilter + "|" + all.Length + "," + clean + "," + orphan + "," + dirs + "," + files;
            if (sig == chipSig) return; chipSig = sig; ClearChips();
            Chip("Todos (" + all.Length + ")", kindFilter == "", delegate { kindFilter = ""; chipSig = ""; Refill(false); });
            if (clean > 0) Chip("Com cache (" + clean + ")", kindFilter == "clean", delegate { kindFilter = "clean"; chipSig = ""; Refill(false); });
            if (orphan > 0) Chip("Sem dono (" + orphan + ")", kindFilter == "orphan", delegate { kindFilter = "orphan"; chipSig = ""; Refill(false); });
            if (dirs > 0 && files > 0) { Chip("Pastas (" + dirs + ")", kindFilter == "dirs", delegate { kindFilter = "dirs"; chipSig = ""; Refill(false); }); Chip("Arquivos (" + files + ")", kindFilter == "files", delegate { kindFilter = "files"; chipSig = ""; Refill(false); }); }
            DoLayout();
        }

        void UpdateHero()
        {
            if (job == null) return;
            Entry[] all = Base().Where(e => e.Done).ToArray();
            long[] sz = new long[4]; int[] ct = new int[4];
            foreach (Entry e in all) { sz[(int)e.Bucket] += e.Size; ct[(int)e.Bucket]++; }
            long szTot = Math.Max(1, sz.Sum());
            for (int i = 0; i < 4; i++) { cards[i].Count = ct[i]; cards[i].Bytes = sz[i]; cards[i].Frac = (double)sz[i] / szTot; cards[i].Active = bucketFilter.HasValue && bucketFilter.Value == (Bucket)i; cards[i].Invalidate(); }
            long cacheIn = all.Where(e => e.CanClean).Sum(e => e.CleanBytes);
            bool showAllClean = job.Finished && cacheIn >= 20L * 1048576;
            if (btnCleanAllCaches.Visible != showAllClean) { btnCleanAllCaches.Visible = showAllClean; DoLayout(); }
            if (showAllClean) btnCleanAllCaches.Text = "Limpar caches (" + Fmt.Size(cacheIn) + ")";
            if (scanner)
            {
                long idle = all.Where(e => e.Idle >= 90).Sum(e => e.Size);
                hero.Text = !job.Finished ? "Escaneando..." : Fmt.Size(idle) + " parados há mais de 90 dias";
                if (job.Finished) Sub.Text = Fmt.Size(all.Sum(e => e.Size)) + " em pastas acima de 50 MB  ·  " + Fmt.Size(cacheIn) + " são cache que dá para limpar sem perder nada";
                return;
            }
            if (!job.Finished) { hero.Text = "Analisando..."; return; }
            long free = sz[0] + cacheIn;
            if (free > 0) hero.Text = "Dá para liberar até " + Fmt.Size(free) + " com segurança";
            else hero.Text = "Esta pasta está limpa";
        }

        // v3.5: descobre quais programas estão segurando o item (Restart Manager), em segundo plano
        void WhoUses(Entry e)
        {
            if (e == null || busy) return;
            busy = true; Sub.Text = "Procurando quem está usando \"" + e.Name + "\"...";
            List<Locker> found = new List<Locker>(); int n = 0; bool trunc = false;
            Work.Run(delegate
            {
                try { found = FileLock.Find(e.Path, out n, out trunc); } catch (Exception ex) { Crash.Log(ex); }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        busy = false; Sub.Text = found.Count == 0 ? "Nada está segurando \"" + e.Name + "\"." : found.Count + " programa(s) usando \"" + e.Name + "\".";
                        UpdateButtons();
                        using (LockDialog d = new LockDialog(e.Path, found, n, trunc)) d.ShowDialog(this);
                    });
                }
                catch { busy = false; }
            });
        }

        void UpdateButtons()
        {
            Entry e = Sel();
            btnOpen.Enabled = e != null; btnLock.Enabled = e != null && Ctx.IsWindows; btnInto.Enabled = e != null && e.IsDir && !e.IsJunction;
            btnTeach.Enabled = e != null && e.IsDir && !e.IsJunction;
            bool has = e != null && Protect.Has(e.Path), byParent = e != null && !has && Protect.Covers(e.Path);
            btnProtect.Enabled = e != null && !e.Protected && !byParent;
            btnProtect.Text = has ? "Desproteger" : (byParent ? "Protegida (pai)" : "Proteger"); btnProtect.BtnIcon = has ? Ico.ShieldOff : Ico.Shield; btnProtect.Invalidate();
            bool showClean = e != null && e.Done && e.CanClean;
            if (btnClean.Visible != showClean) { btnClean.Visible = showClean; DoLayout(); }
            if (showClean) btnClean.Text = "Limpar cache de dentro  ·  " + Fmt.Size(e.CleanBytes);
            btnClean.Enabled = !busy;
        }

        void UpdateSel()
        {
            List<Entry> sel = checkedSet.ToList();
            long b = sel.Sum(x => x.Size);
            selInfo.Text = sel.Count == 0 ? "Marque as caixinhas dos itens que quer mover para a Lixeira."
                : sel.Count + (sel.Count == 1 ? " item selecionado" : " itens selecionados") + "  ·  " + Fmt.Size(b) + (job != null && !job.Finished ? "  ·  aguarde a análise terminar" : "");
            btnTrash.Enabled = sel.Count > 0 && !busy && job != null && job.Finished;
            btnClear.Enabled = sel.Count > 0; btnSafe.Enabled = job != null; btnSelAll.Enabled = job != null && List.Items.Count > 0;
            UpdateButtons();
        }

        void SelectAll()
        {
            foreach (Row r in List.Items) { Entry e = r.Tag as Entry; if (e != null && !e.Untouchable) { checkedSet.Add(e); r.Checked = true; } }
            List.Invalidate(); UpdateSel();
        }

        void SelectSafe()
        {
            foreach (Row r in List.Items) { Entry e = r.Tag as Entry; if (e != null && e.Done && e.Bucket == Bucket.Useless && !e.Untouchable) { checkedSet.Add(e); r.Checked = true; } }
            List.Invalidate(); UpdateSel();
        }

        // ------------------------------------------------------------------ detalhes
        Detail BuildDetail(Entry e)
        {
            Detail d = new Detail(); d.Title = e.Name; d.Path = e.Path; Color bc = Theme.BucketColor(e.Bucket); d.PillColor = bc;
            if (!e.Done) { d.Pill = "Analisando..."; d.PillColor = Theme.Muted; d.Add("AGUARDE", "Estou calculando o tamanho e o que há dentro desta pasta."); return d; }
            d.Pill = e.Recommendation + (e.Confidence != "" ? "  ·  confiança " + e.Confidence.ToLowerInvariant() : "");
            if (e.UserProtected) { d.Pill = "Protegido por você"; d.PillColor = Theme.Green; }
            d.Advice = e.Advice;
            d.Add("O QUE É", e.App != "" ? e.App + (e.Desc != "" ? ". " + e.Desc : "") : (e.Desc != "" ? e.Desc : "Não consegui identificar o dono desta pasta pelo nome, pelos apps instalados nem pelos programas abertos. Se você sabe de qual app é, use \"Ensinar\"."));
            List<string> who = new List<string>();
            if (e.IsDir)
            {
                who.Add(e.InstalledState == "yes" ? "App instalado: sim" + (e.InstalledName != "" ? " (" + e.InstalledName + ")" : "") : (e.InstalledState == "no" ? "App instalado: não encontrado" : "App instalado: sem informação"));
                who.Add("Rodando agora: " + (e.Running != "" ? "sim (" + e.Running + ")" : "não"));
                if (e.AppLastRun.HasValue) who.Add("Último uso do app: " + Fmt.Ago(Math.Max(0, (int)(DateTime.Now - e.AppLastRun.Value).TotalDays)) + (e.UsedBy != "" ? " (" + e.UsedBy + ")" : ""));
                who.Add("Última alteração fora do cache: " + (e.NcWrite.HasValue ? e.NcWrite.Value.ToString("dd/MM/yyyy") : (e.CacheBytes >= e.Size ? "só tem cache" : "desconhecida")));
                d.Add("QUEM USA", string.Join("\n", who.ToArray()));
            }
            if (e.Reasons.Count > 0) d.Add("POR QUE ESTÁ NESSA CATEGORIA", string.Join("\n", e.Reasons.Select(r => "•  " + r).ToArray()));
            if (e.Source != "") d.Add("COMO FOI IDENTIFICADA", e.Source);
            List<string> f = new List<string>();
            f.Add("Tamanho: " + Fmt.Size(e.Size) + (e.IsDir ? "  (" + Fmt.Num(e.Files) + " arquivos, " + Fmt.Num(e.Folders) + " subpastas)" : ""));
            f.Add("Última alteração: " + (e.LastAny.HasValue ? e.LastAny.Value.ToString("dd/MM/yyyy") + " (" + Fmt.Ago(e.Days) + ")" : "desconhecida"));
            if (e.CacheBytes > 0 && !e.IsCache) f.Add("Cache dentro: " + Fmt.Size(e.CacheBytes) + (e.CleanBytes < e.CacheBytes ? "  (" + Fmt.Size(e.CleanBytes) + " liberáveis, o resto está protegido)" : ""));
            if (e.AccessError) f.Add("Aviso: algumas subpastas negaram acesso; o tamanho pode estar menor que o real.");
            if (e.SkippedLinks > 0) f.Add("Aviso: " + e.SkippedLinks + " atalho(s)/junção(ões)/arquivo(s) de nuvem não foram contados (o programa não segue atalhos por segurança).");
            d.Add("DETALHES", string.Join("\n", f.ToArray()));
            if (e.IsDir && !e.IsCache && e.CacheDirs.Count > 0)
            {
                List<string> cl = new List<string>();
                foreach (CacheDir c in e.CacheDirs.Take(14))
                {
                    string rel = c.Path.StartsWith(e.Path, StringComparison.OrdinalIgnoreCase) ? c.Path.Substring(e.Path.Length).TrimStart('\\', '/') : c.Path;
                    cl.Add(Fmt.Size(c.Size).PadLeft(8) + "   " + rel + (Protect.Blocks(c.Path) ? "   (protegido)" : ""));
                }
                if (e.CacheDirs.Count > 14) cl.Add("... e mais " + (e.CacheDirs.Count - 14));
                d.Add("PASTAS DE CACHE DENTRO", string.Join("\n", cl.ToArray()));
            }
            if (e.IsDir && e.Parts.Count > 0 && e.Size > 0) d.Parts = e.Parts;
            return d;
        }

        // ------------------------------------------------------------------ ações
        void EnterSelected()
        {
            Entry e = Sel(); if (e == null || !e.IsDir || e.IsJunction) return;
            if (scanner) { owner.OpenFolder(e); return; }
            StartScan(new string[] { e.Path }, e, true);
        }
        public void GoBack()
        {
            if (back.Count == 0) return;
            BackItem b = back[back.Count - 1]; back.RemoveAt(back.Count - 1);
            StartScan(b.Roots, b.Parent, false); btnBack.Enabled = back.Count > 0;
        }

        public override void RefreshTheme() { Refill(true); base.RefreshTheme(); }

        void Teach()
        {
            Entry e = Sel(); if (e == null || !e.IsDir) return;
            using (TeachDialog dlg = new TeachDialog(e.Name, e.App))
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    try { KB.Teach(e.Name, dlg.AppBox.Text.Trim(), dlg.DescBox.Text.Trim(), dlg.KindValue); }
                    catch (Exception ex) { AppDialog.Info(this, ex.Message, "Erro ao salvar", Ico.Close, Theme.Red); return; }
                    if (curRoots != null) StartScan(curRoots, curParent, false);
                }
        }

        // ---- itens para o diálogo de seleção (cada pasta de cache pode ser desmarcada)
        static string RelCache(Entry e, CacheDir c)
        {
            string rel = c.Path.StartsWith(e.Path, StringComparison.OrdinalIgnoreCase) ? c.Path.Substring(e.Path.Length).TrimStart('\\', '/') : c.Path;
            return e.Name + "  ›  " + rel;
        }
        static List<CleanPickItem> CachePickItems(IEnumerable<Entry> targets)
        {
            List<CleanPickItem> items = new List<CleanPickItem>();
            foreach (Entry e in targets)
                foreach (CacheDir c in e.CleanDirs)
                    items.Add(new CleanPickItem { Label = RelCache(e, c), Sub = c.Path, Size = c.Size, Icon = 2, Tag = new CachePick { E = e, Dir = c } });
            items.Sort((a, b) => b.Size.CompareTo(a.Size));
            return items;
        }

        // limpa as pastas escolhidas (em segundo plano) e atualiza a lista
        void RunCacheClean(List<CachePick> chosen, string doneTitle)
        {
            busy = true; UpdateSel(); Sub.Text = "Limpando caches...";
            long freedTotal = 0; int lockedFiles = 0;
            Work.Run(delegate
            {
                foreach (IGrouping<Entry, CachePick> grp in chosen.GroupBy(x => x.E))
                {
                    Entry e = grp.Key; long before = e.Size;
                    foreach (CachePick cp in grp)
                    {
                        int lock0; long f0;
                        Recycle.DeleteCache(cp.Dir.Path, out lock0, out f0);
                        lockedFiles += lock0;
                        try { Directory.Delete(cp.Dir.Path); } catch { }
                    }
                    try { Scanner.Remeasure(e, job); } catch { }
                    freedTotal += Math.Max(0, before - e.Size);
                }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        busy = false; Refill(true);
                        Sub.Text = doneTitle + "  ·  " + Fmt.Size(freedTotal) + " liberados" + (lockedFiles > 0 ? "  ·  " + lockedFiles + " arquivos em uso pulados" : ".");
                        if (lockedFiles > 0)
                        {
                            string msg = Fmt.Size(freedTotal) + " de cache foram apagados.\n\n" +
                                lockedFiles + (lockedFiles == 1 ? " arquivo estava em uso" : " arquivos estavam em uso") + " pelo driver/app e foram pulados com segurança.\n\n" +
                                "Dica: se quiser limpar esses últimos arquivos também, feche jogos/navegadores ou faça a limpeza logo após reiniciar o PC.";
                            AppDialog.Info(this, msg, "Cache limpo parcialmente", Ico.Sparkle, Theme.Amber);
                        }
                    });
                }
                catch { busy = false; }
            });
        }

        // mostra o diálogo; devolve o que ficou marcado (null se cancelou). Desmarcados viram protegidos se o usuário deixar a opção ligada.
        List<CachePick> AskCaches(string title, List<CleanPickItem> items, string foot)
        {
            using (ConfirmCleanDialog dlg = new ConfirmCleanDialog(title, items, foot, false))
            {
                dlg.OfferRemember = true; dlg.OkText = "Limpar selecionados";
                if (dlg.ShowDialog(this) != DialogResult.OK) return null;
                if (dlg.RememberUnchecked)
                {
                    foreach (CleanPickItem it in items.Where(x => !x.Checked)) Protect.Add(((CachePick)it.Tag).Dir.Path);
                    UpdateProtBtn();
                }
            }
            return items.Where(x => x.Checked).Select(x => (CachePick)x.Tag).ToList();
        }

        void CleanAllCaches()
        {
            if (busy || job == null) return;
            List<CleanPickItem> items = CachePickItems(Base().Where(e => e.Done && e.CanClean));
            if (items.Count == 0) { Info(this, "Não há cache para limpar" + (Protect.Count > 0 ? " (o que você protegeu fica de fora)." : ".")); return; }
            string foot = "Seus dados, logins, saves e configurações NÃO serão tocados. Arquivos em uso serão pulados." + (Protect.Count > 0 ? "  Itens protegidos (" + Protect.Count + ") não aparecem aqui." : "");
            List<CachePick> chosen = AskCaches("Limpar todos os caches", items, foot);
            if (chosen == null || chosen.Count == 0) { if (chosen != null) ReclassifyAll(); return; }
            RunCacheClean(chosen, "Caches limpos");
        }

        void CleanCache(Entry e)
        {
            if (e == null || !e.CanClean || busy) return;
            List<CleanPickItem> items = CachePickItems(new Entry[] { e });
            if (items.Count == 0) return;
            string foot = "Seus dados, logins e configurações NÃO são tocados. " + (e.Running != "" ? "⚠ \"" + e.Running + "\" está aberto: arquivos travados serão pulados." : "Arquivos em uso serão pulados.");
            List<CachePick> chosen = AskCaches("Limpar cache de " + e.Name, items, foot);
            if (chosen == null || chosen.Count == 0) { if (chosen != null) ReclassifyAll(); return; }
            RunCacheClean(chosen, "Cache de " + e.Name + " limpo");
        }

        // ------------------------------------------------------------------ proteção
        void UpdateProtBtn()
        {
            btnProtList.Text = Protect.Count > 0 ? "Protegidos (" + Protect.Count + ")" : "Protegidos";
            DoLayout();
        }
        void ReclassifyAll()
        {
            if (job != null && job.Finished) foreach (Entry e in job.Snapshot()) if (e.Done) { try { Scanner.Classify(e); } catch { } }
            Refill(true);
        }
        void ToggleProtect(Entry e)
        {
            if (e == null) return;
            if (Protect.Has(e.Path)) { Protect.Remove(e.Path); Toast("Proteção removida: " + e.Name, ToastKind.Info); }
            else if (e.Protected) { Info(this, "Esta pasta já é protegida pelo sistema."); return; }
            else { Protect.Add(e.Path); Toast("Pasta protegida: " + e.Name); }
            UpdateProtBtn(); ReclassifyAll();
        }
        void OpenProtected()
        {
            using (ProtectedDialog d = new ProtectedDialog()) d.ShowDialog(this);
            UpdateProtBtn(); ReclassifyAll();
        }

        // ------------------------------------------------------------------ pastas vazias
        void EmptyFolders()
        {
            if (busy || curRoots == null) return;
            string[] roots = curRoots;
            busy = true; UpdateSel(); Sub.Text = "Procurando pastas vazias...";
            Work.Run(delegate
            {
                EmptyScan.Result res;
                try { res = EmptyScan.Find(roots); } catch { res = new EmptyScan.Result(); }
                try { BeginInvoke((MethodInvoker)delegate { busy = false; UpdateSel(); ShowEmpty(res); }); }
                catch { busy = false; }
            });
        }

        void ShowEmpty(EmptyScan.Result res)
        {
            if (res.Dirs.Count == 0)
            {
                Sub.Text = "Nenhuma pasta vazia encontrada.";
                Info(this, "Nenhuma pasta vazia encontrada aqui" + (res.Skipped > 0 ? " (" + res.Skipped + " vazias do sistema ou protegidas foram ignoradas)." : "."));
                return;
            }
            List<CleanPickItem> items = new List<CleanPickItem>();
            foreach (string d in res.Dirs)
            {
                string nm = Path.GetFileName(d); if (nm == "") nm = d;
                string par = ""; try { par = Path.GetDirectoryName(d) ?? ""; } catch { }
                items.Add(new CleanPickItem { Label = nm, Sub = par, Size = 0, Icon = 0, Tag = d });
            }
            string foot = "Só entram pastas sem nenhum arquivo (nem nas subpastas). Pastas do Windows, de programas e as protegidas ficam de fora. Elas são apagadas direto, não vão para a Lixeira.";
            List<string> chosen;
            using (ConfirmCleanDialog dlg = new ConfirmCleanDialog("Pastas vazias", items, foot, false))
            {
                dlg.OfferRemember = true; dlg.OkText = "Apagar pastas vazias";
                if (dlg.ShowDialog(this) != DialogResult.OK) { Sub.Text = res.Dirs.Count + " pastas vazias encontradas (nada foi apagado)."; return; }
                if (dlg.RememberUnchecked) { foreach (CleanPickItem it in items.Where(x => !x.Checked)) Protect.Add((string)it.Tag); UpdateProtBtn(); }
                chosen = items.Where(x => x.Checked).Select(x => (string)x.Tag).ToList();
            }
            if (chosen.Count == 0) return;
            busy = true; UpdateSel(); Sub.Text = "Apagando pastas vazias...";
            int removed = 0;
            Work.Run(delegate
            {
                foreach (string d in chosen) removed += EmptyScan.DeleteTree(d);
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        busy = false;
                        string[] roots = curRoots; Entry par = curParent;
                        if (roots != null) StartScan(roots, par, false);
                        Sub.Text = removed + (removed == 1 ? " pasta vazia apagada" : " pastas vazias apagadas") + ".";
                    });
                }
                catch { busy = false; }
            });
        }

        // ------------------------------------------------------------------ subir um nível
        static string ParentOf(string[] roots)
        {
            if (roots == null || roots.Length != 1) return null;
            try { DirectoryInfo di = Directory.GetParent(roots[0].TrimEnd('\\', '/')); return di != null ? di.FullName : null; } catch { return null; }
        }
        void GoUp()
        {
            string p = ParentOf(curRoots);
            if (p != null && Directory.Exists(p)) StartScan(new string[] { p }, null, true);
        }

        void TrashEntries(List<Entry> sel)
        {
            if (busy || sel.Count == 0) return;
            sel = sel.Where(e => !e.Untouchable).ToList();
            if (sel.Count == 0) { Info(this, "Os itens escolhidos são protegidos (pelo sistema ou por você) e não podem ser movidos."); return; }
            List<CleanPickItem> items = new List<CleanPickItem>();
            foreach (Entry e in sel.OrderByDescending(x => x.Size))
            {
                bool danger = e.Bucket == Bucket.Keep || e.Bucket == Bucket.InUse;
                items.Add(new CleanPickItem { Label = e.Name, Sub = (danger ? "⚠ " : "") + Theme.BucketName(e.Bucket) + "  ·  " + e.Path, Size = e.Size, Icon = e.IsDir ? 0 : 1, IconPath = e.Path, Checked = !danger, Tag = e });
            }
            string foot = "Vai para a Lixeira. Itens com ⚠ começam desmarcados: podem ter logins, configurações ou saves. Feche os apps relacionados antes.";
            using (ConfirmCleanDialog dlg = new ConfirmCleanDialog("Mover para a Lixeira", items, foot, false))
            {
                dlg.OkText = "Mover selecionados";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                sel = items.Where(x => x.Checked).Select(x => (Entry)x.Tag).ToList();
            }
            if (sel.Count == 0) return;
            int risky = sel.Count(x => x.Bucket == Bucket.Keep || x.Bucket == Bucket.InUse);
            if (risky > 0 && !Confirm(this, "Você marcou " + risky + " item(ns) importante(s) ou em uso. Mover mesmo assim?", "Confirmar exclusão", true, "Mover assim mesmo", "Cancelar")) return;
            busy = true; UpdateSel(); Sub.Text = "Movendo para a Lixeira...";
            List<Entry> ok = new List<Entry>(); List<string> fail = new List<string>();
            Work.Run(delegate
            {
                foreach (Entry e in sel) { string err = Recycle.Trash(e.Path); lock (ok) { if (err == null) ok.Add(e); else fail.Add(e.Name + ": " + err); } }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        busy = false;
                        foreach (Entry e in ok) { removed.Add(e); checkedSet.Remove(e); }
                        Refill(true);
                        Sub.Text = ok.Count + (ok.Count == 1 ? " item movido" : " itens movidos") + " para a Lixeira  ·  " + Fmt.Size(ok.Sum(x => x.Size)) + " liberados.";
                        if (fail.Count > 0) AppDialog.Info(this, "Alguns itens não puderam ser movidos:\n\n" + string.Join("\n", fail.Take(12).ToArray()) + "\n\nFeche o app dono da pasta e tente de novo (use \"Quem está usando?\" para descobrir qual é).", "Não foi possível mover", Ico.Close, Theme.Amber);
                    });
                }
                catch { }
            });
        }

        // ------------------------------------------------------------------ menus
        void SortMenu()
        {
            ContextMenuStrip m = Theme.Menu();
            string[] n = new string[] { "Por categoria (pode apagar primeiro)", "Maior tamanho", "Mais tempo sem uso", "Mais cache limpável", "Nome" };
            for (int i = 0; i < n.Length; i++) { int k = i; Theme.Item(m, (sortMode == k ? "✓  " : "     ") + n[i], delegate { sortMode = k; Refill(false); }); }
            m.Show(btnSort, new Point(0, btnSort.Height));
        }

        void AddPreset(string text, params string[] paths)
        {
            string[] ok = paths.Where(p => !string.IsNullOrEmpty(p) && Directory.Exists(p)).ToArray();
            if (ok.Length == 0) return;
            Theme.Item(pickMenu, text, delegate { StartScan(ok, null, true); });
        }
        void ShowPickMenu()
        {
            pickMenu.Items.Clear();
            Theme.Item(pickMenu, "Escolher outra pasta...", delegate { BrowseFolder(); });
            pickMenu.Items.Add(new ToolStripSeparator());
            DriveInfo[] drives = Scanner.LocalDrives();
            if (drives.Length > 0)
            {
                string[] allRoots = drives.Select(d => d.RootDirectory.FullName).ToArray();
                Theme.Item(pickMenu, "Computador inteiro (" + drives.Length + (drives.Length == 1 ? " disco local)" : " discos locais)"), delegate { ScanWhole(allRoots); });
                foreach (DriveInfo d in drives)
                {
                    DriveInfo dd = d; string root = dd.RootDirectory.FullName; long used = 0; try { used = dd.TotalSize - dd.TotalFreeSpace; } catch { }
                    string label = ""; try { label = dd.VolumeLabel; } catch { }
                    Theme.Item(pickMenu, "Disco " + root.TrimEnd('\\') + (label != "" ? " (" + label + ")" : "") + " inteiro  ·  " + Fmt.Size(used) + " usados", delegate { ScanWhole(new string[] { root }); });
                }
                pickMenu.Items.Add(new ToolStripSeparator());
            }
            string[] ad = Scanner.AppDataRoots();
            AddPreset("AppData completo (Roaming + Local + LocalLow)", ad);
            foreach (string p in ad) AddPreset("AppData › " + Path.GetFileName(p), p);
            pickMenu.Items.Add(new ToolStripSeparator());
            string prof = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            AddPreset("Downloads", Path.Combine(prof, "Downloads"));
            AddPreset("Vídeos", Environment.GetFolderPath(Environment.SpecialFolder.MyVideos));
            AddPreset("Documentos", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            AddPreset("Imagens", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
            AddPreset("Área de trabalho", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            AddPreset("Pasta do usuário", prof);
            pickMenu.Items.Add(new ToolStripSeparator());
            string win = Environment.GetEnvironmentVariable("SystemRoot") ?? "";
            if (win != "") AddPreset("Windows › Temp", Path.Combine(win, "Temp"));
            AddPreset("Temp do usuário", Path.GetTempPath());
            AddPreset("ProgramData", Environment.GetEnvironmentVariable("ProgramData"));
            if (recent.Count > 0)
            {
                pickMenu.Items.Add(new ToolStripSeparator());
                ToolStripMenuItem rm = new ToolStripMenuItem("Recentes"); rm.ForeColor = Theme.Text; rm.BackColor = Theme.Panel2;
                foreach (string r in recent.ToList()) { string rr = r; ToolStripMenuItem it = new ToolStripMenuItem(rr, null, delegate { StartScan(new string[] { rr }, null, true); }); it.ForeColor = Theme.Text; it.BackColor = Theme.Panel2; rm.DropDownItems.Add(it); }
                pickMenu.Items.Add(rm);
            }
            pickMenu.Show(btnPick, new Point(0, btnPick.Height));
        }
        // Análise de disco inteiro / PC todo: demora mais e lê pastas do sistema. As do Windows e dos programas já vêm marcadas como
        // "Não mexa" (Guard/Protect) e continuam protegidas na hora de apagar.
        void ScanWhole(string[] roots)
        {
            if (!Confirm(this, "Analisar " + Scanner.DescribeRoots(roots) + "?\n\n•  Só lê e mede o tamanho; nada é apagado sem você marcar e confirmar.\n•  Pode levar vários minutos (você pode cancelar trocando de pasta).\n•  Pastas do Windows, Arquivos de Programas e outras do sistema aparecem como \"Não mexa\".\n•  Atalhos e junções não são seguidos (para não contar duas vezes).", "Analisar disco inteiro", false, "Iniciar análise", "Cancelar")) return;
            StartScan(roots, null, true);
        }
        void BrowseFolder()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "Escolha a pasta que você quer analisar"; d.ShowNewFolderButton = false;
                if (d.ShowDialog(this) == DialogResult.OK && Directory.Exists(d.SelectedPath)) StartScan(new string[] { d.SelectedPath }, null, true);
            }
        }
        string RecentPath() { return AppPaths.File("recent.txt"); }
        void LoadRecent() { try { if (File.Exists(RecentPath())) recent.AddRange(File.ReadAllLines(RecentPath()).Where(x => x.Trim().Length > 0).Take(8)); } catch { } }
        void AddRecent(string[] roots)
        {
            if (roots.Length != 1) return;
            string p = roots[0];
            recent.RemoveAll(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase)); recent.Insert(0, p);
            if (recent.Count > 8) recent.RemoveRange(8, recent.Count - 8);
            try { Directory.CreateDirectory(Path.GetDirectoryName(RecentPath())); File.WriteAllLines(RecentPath(), recent.ToArray()); } catch { }
        }

        void ExportCsv()
        {
            if (job == null) return;
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Filter = "CSV (Excel)|*.csv"; d.FileName = "WinFolderCleaner_" + DateTime.Now.ToString("yyyy-MM-dd_HHmm") + ".csv";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("Categoria;Pasta;Local;App;TamanhoMB;CacheLimpavelMB;DiasSemUso;FonteDoUso;Recomendacao;Confianca;Conselho;Motivos;Instalado;Rodando;Caminho");
                    var pt = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
                    foreach (Row r in List.Items)
                    {
                        Entry e = r.Tag as Entry; if (e == null) continue;
                        string[] f = new string[] { Theme.BucketName(e.Bucket), e.Name, e.Base, e.App, (e.Size / 1048576.0).ToString("0.0", pt), (e.CacheBytes / 1048576.0).ToString("0.0", pt),
                            e.UseDays.HasValue ? e.UseDays.Value.ToString() : "", e.UseSrc, e.Recommendation, e.Confidence, e.Advice, string.Join(" | ", e.Reasons.ToArray()),
                            e.InstalledState == "yes" ? "sim" : (e.InstalledState == "no" ? "não" : ""), e.Running, e.Path };
                        sb.AppendLine(string.Join(";", f.Select(x => "\"" + (x ?? "").Replace("\"", "\"\"") + "\"").ToArray()));
                    }
                    File.WriteAllText(d.FileName, sb.ToString(), new UTF8Encoding(true));
                    Sub.Text = "Lista exportada: " + d.FileName;
                    Toast("CSV exportado com sucesso");
                }
                catch (Exception ex) { AppDialog.Info(this, ex.Message, "Erro ao exportar", Ico.Close, Theme.Red); }
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    public class CleanTarget
    {
        public string Id = "", Title = "", Sub = "", Category = "", Advice = "";
        public string[] Paths = new string[0];
        public bool IsRecycleBin, DefaultChecked, IsFileList, PickByRoot;
        public long Size; public int Files; public bool Measured, Checked;
    }

    // Aba "Limpeza": Lixeira, Temp do Windows/usuário, Recentes, CrashDumps e Caches de Shaders (NVIDIA + AMD + DirectX)
    public class CleanPage : ListPage
    {
        readonly List<CleanTarget> targets = new List<CleanTarget>();
        readonly FlatBtn btnCleanAll, btnCleanOne, btnOpen, btnEmptyBin, btnProt;
        bool busy, measuring;

        public CleanPage() : base("Limpeza", "Limpe Lixeira, arquivos temporários, recentes e cache de shaders (NVIDIA / AMD) em um clique")
        {
            List.ColTitle = "ALVO DE LIMPEZA"; List.ColM1 = "ITENS"; List.ColM2 = "TIPO"; List.ColSize = "TAMANHO"; List.ColPill = "SEGURANÇA";
            btnCleanAll = new FlatBtn("Limpar selecionados", 4, Ico.Sparkle); btnCleanAll.Click += delegate { RunClean(targets.Where(t => t.Checked).ToList()); };
            btnCleanOne = new FlatBtn("Limpar este item", 1, Ico.Sparkle); btnCleanOne.Click += delegate { CleanTarget t = Sel(); if (t != null) RunClean(new List<CleanTarget> { t }); };
            btnOpen = new FlatBtn("Abrir pasta", 0, Ico.External); btnOpen.Click += delegate { CleanTarget t = Sel(); if (t != null && t.Paths.Length > 0 && Directory.Exists(t.Paths[0])) OpenInExplorer(t.Paths[0]); };
            AddBtn(btnCleanAll, true); AddBtn(btnCleanOne, false); AddBtn(btnOpen, false);
            btnEmptyBin = new FlatBtn("Esvaziar Lixeira", 2, Ico.Trash); btnEmptyBin.Click += delegate { var rb = targets.FirstOrDefault(x => x.IsRecycleBin); if (rb != null) RunClean(new List<CleanTarget> { rb }); };
            FlatBtn re = new FlatBtn("", 0, Ico.Refresh); re.Tip = "Atualizar"; re.Click += delegate { Load(); };
            btnProt = new FlatBtn("Protegidos", 0, Ico.Shield); btnProt.Tip = "Ver e gerenciar as pastas protegidas";
            btnProt.Click += delegate { using (ProtectedDialog d = new ProtectedDialog()) d.ShowDialog(this); UpdateProtBtn(); Load(); };
            AddHead(re); AddHead(btnProt); AddHead(btnEmptyBin);
            List.CheckedChanged += delegate(object s, EventArgs ev)
            {
                Row r = (Row)s; CleanTarget t = r.Tag as CleanTarget;
                if (t != null) { t.Checked = r.Checked; UpdateBtns(); }
            };
            List.EmptyText = "Nada para limpar.";
            UpdateProtBtn();
        }

        void UpdateProtBtn() { btnProt.Text = Protect.Count > 0 ? "Protegidos (" + Protect.Count + ")" : "Protegidos"; DoLayout(); }
        CleanTarget Sel() { return List.Selected != null ? List.Selected.Tag as CleanTarget : null; }
        protected override void OnSearch() { Rebuild(); }
        protected override void OnSelected() { ShowDetail(); UpdateBtns(); }

        public void Load()
        {
            if (measuring || busy) return;
            measuring = true;
            BuildTargets();
            Sub.Text = "Calculando espaço que pode ser liberado...";
            Rebuild();

            ThreadPool.QueueUserWorkItem(delegate
            {
                foreach (CleanTarget t in targets) MeasureTarget(t);
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        measuring = false;
                        Rebuild();
                    });
                }
                catch { measuring = false; }
            });
        }

        void BuildTargets()
        {
            targets.Clear();
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string localLow = ""; try { localLow = Path.Combine(Path.GetDirectoryName(local), "LocalLow"); } catch { }
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string win = Environment.GetEnvironmentVariable("SystemRoot") ?? "C:\\Windows";

            targets.Add(new CleanTarget
            {
                Id = "recycle", Title = "Lixeira do Windows", Sub = "Arquivos que você já apagou, mas ainda ocupam espaço no disco",
                Category = "Sistema", IsRecycleBin = true, DefaultChecked = true, Checked = true,
                Advice = "Esvazia a Lixeira do Windows permanentemente. Confira antes se não há nada lá que você ainda queira restaurar."
            });

            List<string> tempPaths = new List<string>();
            string userTemp = Path.GetTempPath(); if (!string.IsNullOrEmpty(userTemp) && Directory.Exists(userTemp)) tempPaths.Add(userTemp);
            string winTemp = Path.Combine(win, "Temp"); if (Directory.Exists(winTemp)) tempPaths.Add(winTemp);
            targets.Add(new CleanTarget
            {
                Id = "temp", Title = "Arquivos Temporários (Temp)", Sub = "%TEMP% do usuário e Windows\\Temp",
                Category = "Temporários", Paths = tempPaths.ToArray(), DefaultChecked = true, Checked = true,
                Advice = "Arquivos temporários criados por instaladores e programas. O que estiver em uso por algum app aberto é pulado automaticamente com segurança."
            });

            List<string> shaderPaths = new List<string>();
            AddIfDir(shaderPaths, Path.Combine(local, "NVIDIA", "DXCache"));
            AddIfDir(shaderPaths, Path.Combine(local, "NVIDIA", "GLCache"));
            AddIfDir(shaderPaths, Path.Combine(local, "NVIDIA", "ComputeCache"));
            AddIfDir(shaderPaths, Path.Combine(localLow, "NVIDIA", "PerDriverVersion", "DXCache"));
            AddIfDir(shaderPaths, Path.Combine(localLow, "NVIDIA", "PerDriverVersion", "GLCache"));
            AddIfDir(shaderPaths, Path.Combine(roaming, "NVIDIA", "ComputeCache"));
            AddIfDir(shaderPaths, Path.Combine(local, "AMD", "DxCache"));
            AddIfDir(shaderPaths, Path.Combine(local, "AMD", "DxcCache"));
            AddIfDir(shaderPaths, Path.Combine(local, "AMD", "GLCache"));
            AddIfDir(shaderPaths, Path.Combine(local, "AMD", "VkCache"));
            AddIfDir(shaderPaths, Path.Combine(local, "AMD", "OclCache"));
            AddIfDir(shaderPaths, Path.Combine(localLow, "AMD", "DxCache"));
            AddIfDir(shaderPaths, Path.Combine(local, "D3DSCache"));
            targets.Add(new CleanTarget
            {
                Id = "shaders", Title = "Cache de Shaders (NVIDIA / AMD / DirectX)", Sub = "DXCache, GLCache, ComputeCache, AMD DxCache/VkCache e D3DSCache",
                Category = "GPU / Drivers", Paths = shaderPaths.ToArray(), DefaultChecked = false, Checked = false, PickByRoot = true,
                Advice = "Cache de shaders compilados pelos drivers NVIDIA, AMD e DirectX. Limpar libera vários GBs sem perder configurações; os jogos apenas recompilam os shaders na próxima abertura. Arquivos travados pelo driver são pulados automaticamente."
            });

            string recent = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
            if (!string.IsNullOrEmpty(recent) && Directory.Exists(recent))
            {
                targets.Add(new CleanTarget
                {
                    Id = "recent", Title = "Arquivos Recentes do Windows (Recent)", Sub = "Atalhos de arquivos abertos recentemente no Explorer",
                    Category = "Histórico", Paths = new string[] { recent }, DefaultChecked = true, Checked = true,
                    Advice = "Apaga apenas os atalhos (.lnk) do histórico de 'Arquivos Recentes' do Windows. Nenhum arquivo real seu (documentos, fotos, vídeos) é apagado."
                });
            }

            List<string> dumpPaths = new List<string>();
            AddIfDir(dumpPaths, Path.Combine(local, "CrashDumps"));
            AddIfDir(dumpPaths, Path.Combine(win, "Minidump"));
            if (dumpPaths.Count > 0)
            {
                targets.Add(new CleanTarget
                {
                    Id = "dumps", Title = "Relatórios de Travamento (CrashDumps)", Sub = "Despejos de memória de programas que fecharam com erro",
                    Category = "Diagnóstico", Paths = dumpPaths.ToArray(), DefaultChecked = true, Checked = true,
                    Advice = "Arquivos criados quando algum app ou o sistema trava. Não servem para o uso diário e podem ser apagados com segurança."
                });
            }
        }

        static void AddIfDir(List<string> list, string p) { if (!string.IsNullOrEmpty(p) && Directory.Exists(p)) list.Add(p); }

        static void MeasureTarget(CleanTarget t)
        {
            if (t.IsRecycleBin)
            {
                long b, c; SysInfo.QueryRecycleBin(out b, out c);
                t.Size = b; t.Files = (int)Math.Min(int.MaxValue, c); t.Measured = true;
                return;
            }
            long sz = 0; int fl = 0;
            foreach (string root in t.Paths)
            {
                Stack<string> st = new Stack<string>();
                st.Push(root);
                while (st.Count > 0)
                {
                    string d = st.Pop();
                    try { foreach (string sub in Directory.GetDirectories(d)) st.Push(sub); } catch { }
                    try { foreach (string f in Directory.GetFiles(d)) { fl++; try { sz += new FileInfo(f).Length; } catch { } } } catch { }
                }
            }
            t.Size = sz; t.Files = fl; t.Measured = true;
        }

        public void Rebuild()
        {
            long total = targets.Where(t => t.Measured).Sum(t => t.Size);
            long selSize = targets.Where(t => t.Measured && t.Checked).Sum(t => t.Size);
            if (!measuring) Sub.Text = Fmt.Size(total) + " encontrados para limpeza  ·  " + Fmt.Size(selSize) + " marcados";

            string q = Search.Text.Trim().ToLowerInvariant();
            IEnumerable<CleanTarget> v = targets;
            if (q != "") v = v.Where(t => (t.Title + " " + t.Sub + " " + t.Category).ToLowerInvariant().Contains(q));

            long max = Math.Max(1, targets.Max(t => t.Size));
            List<Row> rows = new List<Row>();
            foreach (CleanTarget t0 in v)
            {
                CleanTarget t = t0;
                Row r = new Row(); r.Title = t.Title; r.Sub = t.Sub; r.Icon = t.IsRecycleBin ? 2 : 0; r.Tag = t;
                r.Checkable = true; r.Checked = t.Checked;
                r.M1 = t.Measured ? Fmt.Num(t.Files) : "…"; r.M1Sub = t.Files == 1 ? "item" : "itens"; r.M1Color = Theme.Muted;
                r.M2 = t.Category; r.M2Sub = ""; r.M2Color = Theme.Blue;
                r.SizeText = t.Measured ? Fmt.Size(t.Size) : "…";
                r.Bar = t.Measured && t.Size > 0 ? Math.Sqrt((double)t.Size / max) : 0;
                r.BarColor = Theme.Green;
                r.Pill = t.IsRecycleBin ? "Permanente" : "Seguro";
                r.PillColor = t.IsRecycleBin ? Theme.Amber : Theme.Green;
                r.DetailFn = delegate { return BuildDetail(t); };
                rows.Add(r);
            }
            List.SetItems(rows, true);
            ShowDetail(); UpdateBtns();
        }

        Detail BuildDetail(CleanTarget t)
        {
            Detail d = new Detail(); d.Title = t.Title;
            d.Pill = t.IsRecycleBin ? "Limpeza permanente" : "Seguro · arquivos em uso são pulados";
            d.PillColor = t.IsRecycleBin ? Theme.Amber : Theme.Green;
            d.AdviceHead = "O QUE FAZ"; d.Advice = t.Advice;
            d.Add("TAMANHO ATUAL", t.Measured ? Fmt.Size(t.Size) + " (" + Fmt.Num(t.Files) + " itens)" : "Calculando...");
            if (t.Paths.Length > 0) d.Add("PASTAS VERIFICADAS", string.Join("\n", t.Paths));
            return d;
        }

        void UpdateBtns()
        {
            long selBytes = targets.Where(t => t.Checked).Sum(t => t.Size);
            int selCount = targets.Count(t => t.Checked);
            btnCleanAll.Enabled = !busy && selCount > 0;
            btnCleanAll.Text = selCount > 0 ? "Limpar selecionados (" + Fmt.Size(selBytes) + ")" : "Limpar selecionados";
            CleanTarget s = Sel();
            btnCleanOne.Enabled = !busy && s != null;
            btnOpen.Enabled = s != null && s.Paths.Length > 0 && Directory.Exists(s.Paths[0]);
            var rb = targets.FirstOrDefault(x => x.IsRecycleBin);
            btnEmptyBin.Enabled = !busy && rb != null && rb.Size > 0;
        }

        class PathTag { public CleanTarget T; public string Path; public bool IsDir, IsRoot; }
        class RestTag { public CleanTarget T; public string Root; public HashSet<string> Shown; }
        class Prep { public List<CleanPickItem> Items = new List<CleanPickItem>(); public int Protected; }

        static long DirSize(string root)
        {
            long sz = 0; Stack<string> st = new Stack<string>(); st.Push(root);
            while (st.Count > 0)
            {
                string d = st.Pop();
                try { foreach (string sub in Directory.GetDirectories(d)) st.Push(sub); } catch { }
                try { foreach (string f in Directory.GetFiles(d)) { try { sz += new FileInfo(f).Length; } catch { } } } catch { }
            }
            return sz;
        }

        // monta a lista que o usuário vai poder marcar/desmarcar (em segundo plano)
        static Prep BuildItems(List<CleanTarget> list)
        {
            Prep pr = new Prep();
            foreach (CleanTarget t in list)
            {
                if (t.IsRecycleBin)
                {
                    pr.Items.Add(new CleanPickItem { Label = "Lixeira do Windows", Sub = Fmt.Num(t.Files) + " itens (esvaziar apaga de vez)", Size = t.Size, Icon = 2, Tag = t });
                    continue;
                }
                foreach (string root in t.Paths)
                {
                    if (!Directory.Exists(root)) continue;
                    if (t.PickByRoot)
                    {
                        if (Protect.Blocks(root)) { pr.Protected++; continue; }
                        string nm = Path.GetFileName(root.TrimEnd('\\', '/')), par = "";
                        try { par = Path.GetFileName(Path.GetDirectoryName(root.TrimEnd('\\', '/'))); } catch { }
                        pr.Items.Add(new CleanPickItem { Label = (par != "" ? par + "  ›  " : "") + nm, Sub = root, Size = DirSize(root), Icon = 2, Tag = new PathTag { T = t, Path = root, IsDir = true, IsRoot = true } });
                        continue;
                    }
                    List<CleanPickItem> kids = new List<CleanPickItem>();
                    string[] dirs = new string[0], files = new string[0];
                    try { dirs = Directory.GetDirectories(root); } catch { }
                    try { files = Directory.GetFiles(root); } catch { }
                    foreach (string d in dirs)
                    {
                        if (Protect.Blocks(d)) { pr.Protected++; continue; }
                        kids.Add(new CleanPickItem { Label = Path.GetFileName(d), Sub = "pasta  ·  " + root, Size = DirSize(d), Icon = 0, Tag = new PathTag { T = t, Path = d, IsDir = true } });
                    }
                    foreach (string f in files)
                    {
                        if (Protect.Blocks(f)) { pr.Protected++; continue; }
                        long len = 0; try { len = new FileInfo(f).Length; } catch { }
                        kids.Add(new CleanPickItem { Label = Path.GetFileName(f), Sub = "arquivo  ·  " + root, Size = len, Icon = 1, IconPath = f, Tag = new PathTag { T = t, Path = f, IsDir = false } });
                    }
                    kids.Sort((a, b) => b.Size.CompareTo(a.Size));
                    const int Max = 300;
                    HashSet<string> shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < kids.Count && i < Max; i++) { pr.Items.Add(kids[i]); shown.Add(((PathTag)kids[i].Tag).Path); }
                    if (kids.Count > Max)
                    {
                        long rest = 0; for (int i = Max; i < kids.Count; i++) rest += kids[i].Size;
                        pr.Items.Add(new CleanPickItem { Label = "(+ " + (kids.Count - Max) + " itens menores)", Sub = "o restante de " + root, Size = rest, Icon = 0, Tag = new RestTag { T = t, Root = root, Shown = shown } });
                    }
                }
            }
            return pr;
        }

        void RunClean(List<CleanTarget> list)
        {
            if (busy || list.Count == 0) return;
            busy = true; UpdateBtns(); Sub.Text = "Preparando a lista de limpeza...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                Prep pr;
                try { pr = BuildItems(list); } catch { pr = new Prep(); }
                try { BeginInvoke((MethodInvoker)delegate { busy = false; AfterPrepare(list, pr); }); }
                catch { busy = false; }
            });
        }

        void AfterPrepare(List<CleanTarget> list, Prep pr)
        {
            if (pr.Items.Count == 0)
            {
                Rebuild();
                Info(this, "Não há nada para limpar" + (pr.Protected > 0 ? " (" + pr.Protected + " itens protegidos ficaram de fora)." : "."));
                return;
            }
            bool hasBin = list.Any(x => x.IsRecycleBin);
            string foot = (hasBin ? "⚠ A Lixeira será esvaziada permanentemente. " : "") + "Arquivos em uso serão pulados com segurança." + (pr.Protected > 0 ? "  " + pr.Protected + " itens protegidos ficam de fora." : "");
            List<CleanPickItem> chosen;
            using (ConfirmCleanDialog dlg = new ConfirmCleanDialog("Confirmar limpeza", pr.Items, foot, hasBin))
            {
                dlg.OfferRemember = true;
                if (dlg.ShowDialog(this) != DialogResult.OK) { Rebuild(); return; }
                if (dlg.RememberUnchecked)
                {
                    foreach (CleanPickItem it in pr.Items.Where(x => !x.Checked)) { PathTag pt = it.Tag as PathTag; if (pt != null) Protect.Add(pt.Path); }
                    UpdateProtBtn();
                }
                chosen = pr.Items.Where(x => x.Checked).ToList();
            }
            if (chosen.Count == 0) return;

            busy = true; UpdateBtns(); Sub.Text = "Limpando...";
            long freedTotal = 0; int skippedTotal = 0;
            ThreadPool.QueueUserWorkItem(delegate
            {
                HashSet<CleanTarget> touched = new HashSet<CleanTarget>();
                foreach (CleanPickItem it in chosen)
                {
                    CleanTarget bin = it.Tag as CleanTarget; PathTag pt = it.Tag as PathTag; RestTag rt = it.Tag as RestTag;
                    long f0; int l0;
                    if (bin != null) { touched.Add(bin); long b = bin.Size; if (SysInfo.EmptyRecycleBin() == null) freedTotal += b; }
                    else if (pt != null) { touched.Add(pt.T); DeleteItem(pt.Path, pt.IsDir, pt.IsRoot, out f0, out l0); freedTotal += f0; skippedTotal += l0; }
                    else if (rt != null)
                    {
                        touched.Add(rt.T);
                        List<string> all = new List<string>();
                        try { all.AddRange(Directory.GetDirectories(rt.Root)); } catch { }
                        try { all.AddRange(Directory.GetFiles(rt.Root)); } catch { }
                        foreach (string p in all)
                        {
                            if (rt.Shown.Contains(p) || Protect.Blocks(p)) continue;
                            DeleteItem(p, Directory.Exists(p), false, out f0, out l0); freedTotal += f0; skippedTotal += l0;
                        }
                    }
                }
                foreach (CleanTarget t in touched) MeasureTarget(t);
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        busy = false;
                        Rebuild();
                        Sub.Text = "Limpeza concluída  ·  " + Fmt.Size(freedTotal) + " liberados" + (skippedTotal > 0 ? "  ·  " + skippedTotal + " arquivos em uso pulados" : "");
                    });
                }
                catch { busy = false; }
            });
        }

        static void DeleteItem(string path, bool isDir, bool isRoot, out long freed, out int locked)
        {
            freed = 0; locked = 0;
            if (Protect.Blocks(path)) return;
            if (!isDir)
            {
                try { long sz = new FileInfo(path).Length; File.Delete(path); freed = sz; } catch { locked = 1; }
                return;
            }
            int ok0, lock0; long f0;
            DeleteDirectInside(path, out ok0, out lock0, out f0);
            freed = f0; locked = lock0;
            if (!isRoot) { try { if (Directory.GetFileSystemEntries(path).Length == 0) Directory.Delete(path); } catch { } }
        }

        // Apaga arquivos temporários/recentes/cache diretamente (sem mandar Temp/Recent de volta para a Lixeira). Respeita os protegidos.
        static void DeleteDirectInside(string dir, out int ok, out int locked, out long freed)
        {
            ok = 0; locked = 0; freed = 0;
            if (!Directory.Exists(dir)) return;
            List<string> dirs = new List<string>();
            Stack<string> st = new Stack<string>();
            st.Push(dir);
            while (st.Count > 0)
            {
                string d = st.Pop();
                if (Protect.Covers(d)) continue;
                dirs.Add(d);
                try { foreach (string sub in Directory.GetDirectories(d)) st.Push(sub); } catch { }
                string[] files = null;
                try { files = Directory.GetFiles(d); } catch { continue; }
                foreach (string f in files)
                {
                    if (Protect.Covers(f)) continue;
                    long sz = 0;
                    try { sz = new FileInfo(f).Length; File.Delete(f); ok++; freed += sz; }
                    catch { locked++; }
                }
            }
            for (int i = dirs.Count - 1; i >= 1; i--)
            {
                try { if (Directory.GetFileSystemEntries(dirs[i]).Length == 0) Directory.Delete(dirs[i]); } catch { }
            }
        }
    }
}

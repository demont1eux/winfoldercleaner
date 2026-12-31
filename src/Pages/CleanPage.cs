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
        public string Pattern = "";   // se preenchido, só estes arquivos (separados por ;) são limpos; pastas de dentro são ignoradas
        public long Size; public int Files; public bool Measured, Checked;
    }

    // Aba "Limpeza": Lixeira, Temp do Windows/usuário, Recentes, CrashDumps e Caches de Shaders (NVIDIA + AMD + DirectX)
    public class CleanPage : ListPage
    {
        readonly List<CleanTarget> targets = new List<CleanTarget>();
        readonly List<BrowserCleanItem> browserItems = new List<BrowserCleanItem>();
        readonly TabStrip modeTabs = new TabStrip();
        readonly FlatBtn btnCleanAll, btnCleanOne, btnOpen, btnEmptyBin, btnProt;
        bool busy, measuring;
        int mode; // 0 Sistema e caches, 1 Navegadores
        int filter;
        string chipSig = "";

        public CleanPage() : base("Limpeza", "Limpe Lixeira, temporários, cache de shaders e navegadores com segurança")
        {
            List.ColTitle = "ALVO DE LIMPEZA"; List.ColM1 = ""; List.ColM2 = ""; List.ColSize = "TAMANHO"; List.ColPill = "SEGURANÇA";

            modeTabs.Items = new string[] { "Sistema e caches", "Navegadores" };
            modeTabs.Changed += delegate(int i)
            {
                mode = i;
                filter = 0;
                chipSig = "";
                if (mode == 1 && browserItems.Count == 0) LoadBrowsers();
                else Rebuild();
            };
            Extra = modeTabs;
            ExtraH = Theme.Sx(34);
            ExtraAboveChips = true;

            btnCleanAll = new FlatBtn("Limpar selecionados", 4, Ico.Sparkle); btnCleanAll.Click += delegate { if (mode == 1) RunBrowserClean(browserItems.Where(b => b.Checked).ToList()); else RunClean(targets.Where(t => t.Checked).ToList()); };
            btnCleanOne = new FlatBtn("Limpar este item", 1, Ico.Sparkle); btnCleanOne.Click += delegate { if (mode == 1) { BrowserCleanItem b = SelBrowser(); if (b != null) RunBrowserClean(new List<BrowserCleanItem> { b }); } else { CleanTarget t = Sel(); if (t != null) RunClean(new List<CleanTarget> { t }); } };
            btnOpen = new FlatBtn("Abrir pasta", 0, Ico.External); btnOpen.Click += delegate
            {
                if (mode == 1)
                {
                    BrowserCleanItem b = SelBrowser();
                    if (b != null && b.Paths.Length > 0)
                    {
                        string p = Directory.Exists(b.Paths[0]) ? b.Paths[0] : Path.GetDirectoryName(b.Paths[0]);
                        if (!string.IsNullOrEmpty(p) && Directory.Exists(p)) OpenInExplorer(p);
                    }
                    return;
                }
                CleanTarget t = Sel(); if (t != null && t.Paths.Length > 0 && Directory.Exists(t.Paths[0])) OpenInExplorer(t.Paths[0]);
            };
            AddBtn(btnCleanAll, true); AddBtn(btnCleanOne, false); AddBtn(btnOpen, false);
            btnEmptyBin = new FlatBtn("Esvaziar Lixeira", 2, Ico.Trash); btnEmptyBin.Click += delegate { var rb = targets.FirstOrDefault(x => x.IsRecycleBin); if (rb != null) RunClean(new List<CleanTarget> { rb }); };
            FlatBtn re = new FlatBtn("", 0, Ico.Refresh); re.Tip = "Atualizar"; re.Click += delegate { if (mode == 1) LoadBrowsers(); else Load(); };
            btnProt = new FlatBtn("Protegidos", 0, Ico.Shield); btnProt.Tip = "Ver e gerenciar as pastas protegidas";
            btnProt.Click += delegate { using (ProtectedDialog d = new ProtectedDialog()) d.ShowDialog(this); UpdateProtBtn(); Load(); };
            AddHead(re); AddHead(btnProt); AddHead(btnEmptyBin);
            List.CheckedChanged += delegate(object s, EventArgs ev)
            {
                Row r = (Row)s;
                CleanTarget t = r.Tag as CleanTarget;
                if (t != null) { t.Checked = r.Checked; UpdateBtns(); return; }
                BrowserCleanItem b = r.Tag as BrowserCleanItem;
                if (b != null) { b.Checked = r.Checked; UpdateBtns(); }
            };
            List.EmptyText = "Nada para limpar.";
            UpdateProtBtn();
        }

        void UpdateProtBtn() { btnProt.Text = Protect.Count > 0 ? "Protegidos (" + Protect.Count + ")" : "Protegidos"; DoLayout(); }
        public override void RefreshTheme() { Rebuild(); base.RefreshTheme(); }
        CleanTarget Sel() { return List.Selected != null ? List.Selected.Tag as CleanTarget : null; }
        BrowserCleanItem SelBrowser() { return List.Selected != null ? List.Selected.Tag as BrowserCleanItem : null; }
        protected override void OnSearch() { Rebuild(); }
        protected override void OnSelected() { ShowDetail(); UpdateBtns(); }

        void LoadBrowsers()
        {
            if (measuring || busy || ProgressPanel.Busy) return;
            measuring = true;
            SetBusy("Analisando perfis e caches de navegadores...");
            Work.Run(delegate
            {
                List<BrowserCleanItem> found = new List<BrowserCleanItem>();
                try { found = BrowserCleaner.DiscoverAndMeasure(); }
                catch (Exception ex) { Crash.Log("Limpeza", "Navegadores", ex); }
                Work.Post(this, delegate
                {
                    browserItems.Clear();
                    browserItems.AddRange(found);
                    measuring = false;
                    SetBusy(null);
                    chipSig = "";
                    Rebuild();
                });
            });
        }

        public int ActiveMode { get { return mode; } }
        public int ActiveFilter { get { return filter; } }

        // Garante que atalhos como "Limpar caches" ou "Revisar e limpar" abram sempre a aba e filtro certos.
        public void OpenMode(int targetMode, int targetFilter, string selectTargetId)
        {
            mode = targetMode == 1 ? 1 : 0;
            filter = Math.Max(0, targetFilter);
            chipSig = "";
            Search.Text = "";
            if (mode == 1)
            {
                if (browserItems.Count == 0) LoadBrowsers();
                else Rebuild();
                return;
            }
            if (targets.Count == 0)
            {
                Load();
            }
            else
            {
                Rebuild();
                if (!string.IsNullOrEmpty(selectTargetId))
                    SelectTargetById(selectTargetId);
                else if (List.Items.Count > 0)
                    List.Select(List.Items[0]);
            }
        }

        void SelectTargetById(string id)
        {
            Row match = List.Items.FirstOrDefault(r => r.Tag is CleanTarget && string.Equals(((CleanTarget)r.Tag).Id, id, StringComparison.OrdinalIgnoreCase));
            if (match != null) List.Select(match);
            else if (List.Items.Count > 0) List.Select(List.Items[0]);
        }

        public void Load()
        {
            if (mode == 1) { LoadBrowsers(); return; }
            if (measuring || busy || ProgressPanel.Busy) return;
            measuring = true;
            BuildTargets();
            SetBusy("Calculando o espaço que pode ser liberado...");
            Rebuild();
            List<CleanTarget> snap = targets.ToList();   // a thread mexe numa cópia: a lista da tela nunca muda por baixo dela

            Work.Run(delegate
            {
                try { foreach (CleanTarget t in snap) { try { MeasureTarget(t); } catch (Exception ex) { Crash.Log(ex); t.Measured = true; } } }
                finally
                {
                    Work.Post(this, delegate { measuring = false; SetBusy(null); Rebuild(); });
                    measuring = false;
                }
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

            AddExtraTargets(local, win);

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

        // v3.5: alvos extras (miniaturas, relatórios de erro, cache do Windows Update e do Delivery Optimization)
        void AddExtraTargets(string local, string win)
        {
            string progData = Environment.GetEnvironmentVariable("ProgramData") ?? "";
            string explorer = Path.Combine(local, "Microsoft", "Windows", "Explorer");
            if (Directory.Exists(explorer))
                targets.Add(new CleanTarget
                {
                    Id = "thumbs", Title = "Cache de miniaturas e ícones", Sub = "thumbcache e iconcache do Explorer",
                    Category = "Miniaturas", Paths = new string[] { explorer }, Pattern = "thumbcache_*.db;iconcache_*.db",
                    Advice = "O Explorer guarda miniaturas de fotos e vídeos para abrir pastas mais rápido. Apagar libera espaço e conserta miniaturas erradas ou em branco; o Windows recria aos poucos. Alguns arquivos ficam em uso pelo Explorer e são pulados: use Manutenção > Reiniciar o Explorer antes para limpar tudo."
                });

            List<string> wer = new List<string>();
            AddIfDir(wer, Path.Combine(local, "Microsoft", "Windows", "WER"));
            if (progData != "") { AddIfDir(wer, Path.Combine(progData, "Microsoft", "Windows", "WER", "ReportArchive")); AddIfDir(wer, Path.Combine(progData, "Microsoft", "Windows", "WER", "ReportQueue")); }
            if (wer.Count > 0)
                targets.Add(new CleanTarget
                {
                    Id = "wer", Title = "Relatórios de erro do Windows (WER)", Sub = "Relatórios de programas que travaram, guardados para envio à Microsoft",
                    Category = "Diagnóstico", Paths = wer.ToArray(), DefaultChecked = true, Checked = true,
                    Advice = "Cada travamento gera um relatório que só serve para diagnóstico. Podem ocupar centenas de MB. Os da pasta de todos os usuários precisam de administrador; sem ele são pulados."
                });

            string wu = Path.Combine(win, "SoftwareDistribution", "Download");
            if (Directory.Exists(wu))
                targets.Add(new CleanTarget
                {
                    Id = "wu", Title = "Cache do Windows Update (já baixado)", Sub = "SoftwareDistribution\\Download",
                    Category = "Windows Update", Paths = new string[] { wu },
                    Advice = "Pacotes de atualização que o Windows já baixou. Depois de instalados não servem mais, e o Windows baixa de novo o que precisar. Precisa de administrador; arquivos de uma atualização em andamento são pulados. Não rode no meio de uma atualização."
                });

            List<string> dop = new List<string>();
            AddIfDir(dop, Path.Combine(win, "ServiceProfiles", "NetworkService", "AppData", "Local", "Microsoft", "Windows", "DeliveryOptimization", "Cache"));
            AddIfDir(dop, Path.Combine(win, "SoftwareDistribution", "DeliveryOptimization"));
            if (dop.Count > 0)
                targets.Add(new CleanTarget
                {
                    Id = "delivery", Title = "Cache do Delivery Optimization", Sub = "Partes de atualizações guardadas para compartilhar com outros PCs",
                    Category = "Windows Update", Paths = dop.ToArray(),
                    Advice = "O Windows guarda pedaços de atualizações e de apps da Store para entregar a outros PCs e acelerar downloads. Apagar libera espaço sem efeito no uso. Precisa de administrador."
                });
        }

        // lista arquivos de uma pasta por padrões separados por ";" (ex.: "thumbcache_*.db;iconcache_*.db")
        public static string[] FilesFor(string root, string patterns)
        {
            List<string> r = new List<string>();
            foreach (string pat in (patterns ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                try { foreach (string f in Directory.GetFiles(root, pat.Trim())) if (!r.Contains(f, StringComparer.OrdinalIgnoreCase)) r.Add(f); } catch { }
            }
            return r.ToArray();
        }
        static string FilePattern(CleanTarget t) { return t.Id == "recent" ? "*.lnk" : (t.Pattern ?? ""); }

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
            string pat = FilePattern(t);
            if (pat != "")
            {
                foreach (string root in t.Paths) { foreach (string f in FilesFor(root, pat)) { fl++; try { sz += new FileInfo(f).Length; } catch { } } }
                t.Size = sz; t.Files = fl; t.Measured = true;
                return;
            }
            foreach (string root in t.Paths)
            {
                Stack<string> st = new Stack<string>();
                st.Push(root);
                while (st.Count > 0)
                {
                    string d = st.Pop();
                    try { foreach (string sub in Directory.GetDirectories(d)) if (!Guard.IsLink(sub)) st.Push(sub); } catch { }
                    try { foreach (string f in Directory.GetFiles(d)) { fl++; try { sz += new FileInfo(f).Length; } catch { } } } catch { }
                }
            }
            t.Size = sz; t.Files = fl; t.Measured = true;
        }

        static int IconFor(CleanTarget t)
        {
            if (t.IsRecycleBin) return Ico.Trash;
            if (t.Id == "shaders") return Ico.Chip;
            if (t.Id == "wu" || t.Id == "delivery") return Ico.Layers;
            if (t.Id == "recent") return Ico.History;
            if (t.Id == "wer" || t.Id == "dumps") return Ico.Shield;
            return Ico.Sparkle;
        }

        public void Rebuild()
        {
            if (modeTabs.Active != mode) { modeTabs.Active = mode; modeTabs.Invalidate(); }
            if (mode == 1) { RebuildBrowsers(); return; }

            long total = targets.Where(t => t.Measured).Sum(t => t.Size);
            long selSize = targets.Where(t => t.Measured && t.Checked).Sum(t => t.Size);
            if (!measuring) Sub.Text = Fmt.Size(total) + " encontrados para limpeza  ·  " + Fmt.Size(selSize) + " marcados";

            int rec = targets.Count(t => t.DefaultChecked);
            int sh = targets.Count(t => t.Id == "shaders");
            int sys = targets.Count(t => t.Category == "Windows Update" || t.Category == "Sistema");
            string sig = filter + "|" + targets.Count + "," + rec + "," + sh + "," + sys;
            if (sig != chipSig)
            {
                chipSig = sig;
                ClearChips();
                Chip("Todos (" + targets.Count + ")", filter == 0, delegate { filter = 0; Rebuild(); });
                Chip("Recomendados (" + rec + ")", filter == 1, delegate { filter = 1; Rebuild(); });
                if (sh > 0) Chip("Shaders GPU", filter == 2, delegate { filter = 2; Rebuild(); });
                if (sys > 0) Chip("Sistema / Update", filter == 3, delegate { filter = 3; Rebuild(); });
                DoLayout();
            }

            string q = Search.Text.Trim().ToLowerInvariant();
            IEnumerable<CleanTarget> v = targets.OrderByDescending(t => t.Size);
            if (filter == 1) v = v.Where(t => t.DefaultChecked);
            else if (filter == 2) v = v.Where(t => t.Id == "shaders");
            else if (filter == 3) v = v.Where(t => t.Category == "Windows Update" || t.Category == "Sistema");
            if (q != "") v = v.Where(t => (t.Title + " " + t.Sub + " " + t.Category).ToLowerInvariant().Contains(q));

            long totalClean = Math.Max(1, total);
            List<Row> rows = new List<Row>();
            foreach (CleanTarget t0 in v)
            {
                CleanTarget t = t0;
                Row r = new Row(); r.Title = t.Title;
                r.Sub = t.Category + (t.Measured ? "  ·  " + Fmt.Num(t.Files) + (t.Files == 1 ? " item" : " itens") : "") + (t.Sub != "" ? "  ·  " + t.Sub : "");
                r.Icon = 3; r.VectorIcon = IconFor(t); r.Tag = t;
                r.Checkable = true; r.Checked = t.Checked;
                r.SizeText = t.Measured ? Fmt.Size(t.Size) : "…";
                r.Pct = t.Measured && t.Size > 0 ? Math.Min(100.0, 100.0 * t.Size / totalClean) : -1;
                r.Bar = r.Pct >= 0 ? r.Pct / 100.0 : 0;
                r.BarColor = Theme.Green;
                r.Pill = t.IsRecycleBin ? "Permanente" : "Seguro";
                r.PillColor = t.IsRecycleBin ? Theme.Amber : Theme.Green;
                r.StripeColor = r.PillColor;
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

        void RebuildBrowsers()
        {
            long total = browserItems.Sum(b => b.SizeBytes);
            long sel = browserItems.Where(b => b.Checked).Sum(b => b.SizeBytes);
            int openCount = browserItems.Where(b => b.IsOpen).Select(b => b.BrowserName).Distinct().Count();
            if (!measuring)
                Sub.Text = Fmt.Size(total) + " encontrados  ·  " + Fmt.Size(sel) + " marcados" + (openCount > 0 ? "  ·  " + openCount + " navegador(es) aberto(s)" : "");

            int cCache = browserItems.Count(b => b.Kind == BrowserItemKind.Cache);
            int cOpt = browserItems.Count(b => b.Kind != BrowserItemKind.Cache);
            string sig = "B|" + filter + "|" + browserItems.Count + "," + cCache + "," + cOpt;
            if (sig != chipSig)
            {
                chipSig = sig;
                ClearChips();
                Chip("Todos (" + browserItems.Count + ")", filter == 0, delegate { filter = 0; Rebuild(); });
                Chip("Só cache (" + cCache + ")", filter == 1, delegate { filter = 1; Rebuild(); });
                Chip("Opcionais (" + cOpt + ")", filter == 2, delegate { filter = 2; Rebuild(); });
                DoLayout();
            }

            string q = Search.Text.Trim().ToLowerInvariant();
            IEnumerable<BrowserCleanItem> v = browserItems.OrderBy(b => b.BrowserName).ThenBy(b => b.ProfileName).ThenBy(b => (int)b.Kind);
            if (filter == 1) v = v.Where(b => b.Kind == BrowserItemKind.Cache);
            else if (filter == 2) v = v.Where(b => b.Kind != BrowserItemKind.Cache);
            if (q != "") v = v.Where(b => (b.BrowserName + " " + b.ProfileName + " " + b.Title).ToLowerInvariant().Contains(q));

            List<Row> rows = new List<Row>();
            foreach (BrowserCleanItem b0 in v)
            {
                BrowserCleanItem b = b0;
                Row r = new Row();
                r.Title = b.BrowserName + " — " + b.Title;
                r.Sub = "Perfil: " + b.ProfileName + "  ·  " + Fmt.Num(b.Files) + " arquivo(s)" + (b.IsOpen ? "  ·  ABERTO (feche antes)" : "");
                r.M1 = b.CategoryLabel;
                r.M1Color = Theme.Muted;
                r.SizeText = Fmt.Size(b.SizeBytes);
                r.Checkable = true;
                r.Checked = b.Checked;
                r.Icon = 3;
                r.IconPath = b.IconPath;
                r.VectorIcon = b.IsOpen ? Ico.Close : (b.Kind == BrowserItemKind.Cache ? Ico.Sparkle : Ico.Shield);
                r.Tag = b;
                r.Pill = b.IsOpen ? "Aberto" : (b.Kind == BrowserItemKind.Cache ? "Seguro" : "Opcional");
                r.PillColor = b.IsOpen ? Theme.Red : (b.Kind == BrowserItemKind.Cache ? Theme.Green : Theme.Amber);
                r.StripeColor = r.PillColor;
                r.DetailFn = delegate { return BuildBrowserDetail(b); };
                rows.Add(r);
            }
            List.EmptyText = measuring ? "Analisando navegadores..." : "Nenhum perfil de navegador encontrado.";
            List.SetItems(rows, true);
            ShowDetail();
            UpdateBtns();
        }

        Detail BuildBrowserDetail(BrowserCleanItem b)
        {
            Detail d = new Detail();
            d.Title = b.BrowserName + " · " + b.Title;
            d.Pill = b.IsOpen ? "Navegador aberto — feche antes de limpar" : (b.Kind == BrowserItemKind.Cache ? "Cache seguro" : "Opcional (desmarcado por padrão)");
            d.PillColor = b.IsOpen ? Theme.Red : (b.Kind == BrowserItemKind.Cache ? Theme.Green : Theme.Amber);
            d.AdviceHead = "AVISO DE SEGURANÇA";
            d.Advice = b.Warning + "\n\nEste programa nunca encerra navegadores sozinho e nunca apaga senhas, favoritos ou extensões.";
            d.Add("PERFIL", b.ProfileName);
            d.Add("TAMANHO", Fmt.Size(b.SizeBytes) + " (" + Fmt.Num(b.Files) + " itens)");
            if (b.Paths.Length > 0) d.Add("CAMINHOS", string.Join("\n", b.Paths));
            return d;
        }

        void RunBrowserClean(List<BrowserCleanItem> list)
        {
            if (busy || list.Count == 0 || ProgressPanel.Busy) return;
            var openNames = list.Where(b => BrowserCleaner.IsBrowserRunning(b.ProcessNames)).Select(b => b.BrowserName).Distinct().ToList();
            if (openNames.Count > 0)
            {
                bool go = AppDialog.Ask(this,
                    "Os seguintes navegadores estão abertos e serão PULADOS (não fechamos nenhum navegador sozinho):\n\n• " +
                    string.Join("\n• ", openNames.ToArray()) +
                    "\n\nDeseja limpar apenas os navegadores fechados agora?",
                    "Navegador aberto", "Continuar", "Cancelar", false, Ico.Shield);
                if (!go) return;
            }

            List<CleanPickItem> picks = new List<CleanPickItem>();
            foreach (BrowserCleanItem b in list)
            {
                picks.Add(new CleanPickItem
                {
                    Label = b.BrowserName + " (" + b.ProfileName + ") — " + b.Title,
                    Sub = b.Warning,
                    Size = b.SizeBytes,
                    Checked = !b.IsOpen,
                    Icon = 2,
                    Tag = b
                });
            }

            List<BrowserCleanItem> chosen = new List<BrowserCleanItem>();
            using (ConfirmCleanDialog dlg = new ConfirmCleanDialog("Confirmar limpeza de navegadores", picks, "Senhas, favoritos, extensões e places.sqlite (Firefox) são preservados.", false))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                foreach (CleanPickItem p in dlg.Items)
                    if (p.Checked && p.Tag is BrowserCleanItem) chosen.Add((BrowserCleanItem)p.Tag);
            }
            if (chosen.Count == 0) return;

            busy = true;
            UpdateBtns();
            long freed = 0; int skipOpen = 0, skipErr = 0;
            Op op = new Op { Title = "Limpando navegadores", Step = "Iniciando...", Total = Math.Max(1, chosen.Sum(x => x.SizeBytes)) };
            ProgressPanel.Go(op, delegate(Op o)
            {
                BrowserCleaner.CleanItems(chosen, o, out freed, out skipOpen, out skipErr);
                o.Result = "Liberados " + Fmt.Size(freed) + (skipOpen > 0 ? " · " + skipOpen + " item(ns) pulado(s) (navegador aberto)" : "");
                o.Big = Fmt.Size(freed);
                o.BigLabel = "liberados nos navegadores";
            }, delegate
            {
                busy = false;
                LoadBrowsers();
            });
        }

        void UpdateBtns()
        {
            if (mode == 1)
            {
                long selBytes = browserItems.Where(b => b.Checked).Sum(b => b.SizeBytes);
                int selCount = browserItems.Count(b => b.Checked);
                btnCleanAll.Enabled = !busy && selCount > 0;
                btnCleanAll.Text = selCount > 0 ? "Limpar selecionados (" + Fmt.Size(selBytes) + ")" : "Limpar selecionados";
                BrowserCleanItem sb = SelBrowser();
                btnCleanOne.Enabled = !busy && sb != null;
                btnOpen.Enabled = sb != null && sb.Paths.Length > 0;
                btnEmptyBin.Enabled = false;
                return;
            }
            long selBytes2 = targets.Where(t => t.Checked).Sum(t => t.Size);
            int selCount2 = targets.Count(t => t.Checked);
            btnCleanAll.Enabled = !busy && selCount2 > 0;
            btnCleanAll.Text = selCount2 > 0 ? "Limpar selecionados (" + Fmt.Size(selBytes2) + ")" : "Limpar selecionados";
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
                try { foreach (string sub in Directory.GetDirectories(d)) if (!Guard.IsLink(sub)) st.Push(sub); } catch { }
                try { foreach (string f in Directory.GetFiles(d)) { try { sz += new FileInfo(f).Length; } catch { } } } catch { }
            }
            return sz;
        }

        // monta a lista que o usuário vai poder marcar/desmarcar (em segundo plano)
        static Prep BuildItems(List<CleanTarget> list, Op op)
        {
            Prep pr = new Prep();
            foreach (CleanTarget t in list)
            {
                if (op.Cancel) break;
                op.Step = t.Title;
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
                    dirs = dirs.Where(x => !Guard.IsLink(x)).ToArray();
                    if (FilePattern(t) != "") { dirs = new string[0]; files = FilesFor(root, FilePattern(t)); }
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
            if (busy || list.Count == 0 || ProgressPanel.Busy) return;
            busy = true; UpdateBtns();
            Op prep = new Op { Title = "Procurando o que pode ser limpo", Step = "Lendo as pastas e somando os tamanhos...", Indeterminate = true, AutoClose = true, ShowStats = false };
            Prep pr = new Prep();
            bool started = ProgressPanel.Go(prep, delegate(Op o)
            {
                try { pr = BuildItems(list, o); } catch (Exception ex) { Crash.Log(ex); pr = new Prep(); }
            }, delegate(Op o) { busy = false; if (o.Cancel) { Rebuild(); return; } AfterPrepare(list, pr); });
            if (!started) { busy = false; UpdateBtns(); }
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
            if (chosen.Count == 0) { Rebuild(); return; }

            busy = true; UpdateBtns();
            Op op = new Op { Title = "Limpando o PC", Step = "Começando...", Total = Math.Max(1, chosen.Sum(x => x.Size)) };
            HashSet<CleanTarget> touched = new HashSet<CleanTarget>();
            bool started = ProgressPanel.Go(op, delegate(Op o) { DoClean(chosen, touched, o); }, delegate(Op o)
            {
                busy = false; Rebuild();
                Sub.Text = o.Failed ? "A limpeza parou por um erro" : "Limpeza " + (o.Cancel ? "cancelada" : "concluída") + "  ·  " + Fmt.Size(o.Freed) + " liberados" + (o.Skipped > 0 ? "  ·  " + o.Skipped + " arquivos em uso pulados" : "");
            });
            if (!started) { busy = false; Rebuild(); }
        }

        // roda em segundo plano; só escreve no "op", a tela de andamento desenha
        void DoClean(List<CleanPickItem> chosen, HashSet<CleanTarget> touched, Op op)
        {
            foreach (CleanPickItem it in chosen)
            {
                if (op.Cancel) break;
                CleanTarget bin = it.Tag as CleanTarget; PathTag pt = it.Tag as PathTag; RestTag rt = it.Tag as RestTag;
                long f0; int l0;
                if (bin != null)
                {
                    touched.Add(bin);
                    op.Step = "Esvaziando a Lixeira do Windows"; op.Current = "o Windows não informa o andamento desta etapa"; op.Indeterminate = true;
                    string err = SysInfo.EmptyRecycleBin();
                    op.Indeterminate = false;
                    if (err == null) { op.Freed += bin.Size; op.Items += bin.Files; } else op.Skipped++;
                    System.Threading.Interlocked.Add(ref op.Done, it.Size);
                }
                else if (pt != null)
                {
                    touched.Add(pt.T);
                    op.Step = it.Label; op.Current = pt.Path;
                    DeleteItem(pt.Path, pt.IsDir, pt.IsRoot, out f0, out l0, op);
                }
                else if (rt != null)
                {
                    touched.Add(rt.T);
                    op.Step = "Itens menores de " + Path.GetFileName(rt.Root.TrimEnd('\\', '/'));
                    List<string> all = new List<string>();
                    if (FilePattern(rt.T) != "") all.AddRange(FilesFor(rt.Root, FilePattern(rt.T)));
                    else
                    {
                        try { all.AddRange(Directory.GetDirectories(rt.Root).Where(x => !Guard.IsLink(x))); } catch { }
                        try { all.AddRange(Directory.GetFiles(rt.Root)); } catch { }
                    }
                    foreach (string p in all)
                    {
                        if (op.Cancel) break;
                        if (rt.Shown.Contains(p) || Protect.Blocks(p)) continue;
                        op.Current = p;
                        DeleteItem(p, Directory.Exists(p), false, out f0, out l0, op);
                    }
                }
            }
            op.Step = "Recalculando o espaço livre..."; op.Current = ""; op.Indeterminate = true;
            foreach (CleanTarget t in touched) { try { MeasureTarget(t); } catch (Exception ex) { Crash.Log(ex); } }
            op.Indeterminate = false;
            op.Result = (op.Cancel ? "Parou no meio, o que já foi apagado continua apagado." : "Pronto. O que estava em uso foi mantido e nada foi apagado à força.");
            op.Big = Fmt.Size(op.Freed); op.BigLabel = "liberados no total";
            if (!op.Cancel) System.Threading.Interlocked.Exchange(ref op.Done, op.Total);
            HistoryLog.Add("Limpeza", "Limpeza de cache e temporários", touched.Count + " alvo(s)", op.Cancel ? "Cancelado" : "Sucesso", "—", Fmt.Size(op.Freed) + " liberados (" + op.Items + " itens)", false, "");
        }

        static void DeleteItem(string path, bool isDir, bool isRoot, out long freed, out int locked, Op op)
        {
            freed = 0; locked = 0;
            if (string.IsNullOrEmpty(path) || Guard.IsLink(path) || Guard.IsRoot(path) || Protect.Blocks(path)) return;
            if (!isDir)
            {
                long sz = 0;
                try { sz = new FileInfo(path).Length; File.Delete(path); freed = sz; op.Freed += sz; op.Items++; }
                catch { locked = 1; op.Skipped++; }
                System.Threading.Interlocked.Add(ref op.Done, sz);
                return;
            }
            Recycle.DeleteCache(path, out locked, out freed, op);
            if (!isRoot && !Guard.IsRoot(path)) { try { Directory.Delete(path); } catch { } }
        }
    }
}

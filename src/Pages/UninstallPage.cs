using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // Aba unificada "Desinstalador":
    //   - Programas (Registro 32/64, Desinstalar simples ou com ponto de restauração, Sobras, Forçada)
    //   - Jogos Steam (libraryfolders.vdf, appmanifest_*.acf, steam://uninstall, shadercache sem mexer em saves)
    //   - Apps do Windows (Appx/MSIX com proteção rígida + verificação oficial do Edge)
    //   - Modo Caça no cabeçalho (mira arrastável ou atalho .lnk/.exe)
    public class UninstallPage : ListPage
    {
        readonly TabStrip modeTabs = new TabStrip();
        readonly FlatBtn btnHunt, btnFilter, btnSort, btnRefresh;
        readonly FlatBtn btnPrimary, btnSecondary, btnTertiary;

        List<InstalledProgram> programs = new List<InstalledProgram>();
        List<SteamGame> steamGames = new List<SteamGame>();
        List<AppxApp> appxApps = new List<AppxApp>();

        int tabMode;     // 0 Programas, 1 Steam, 2 Apps do Windows
        int filter;      // depende da aba
        int archFilter;  // 0 todas, 1 64 bits, 2 32 bits
        int sortMode;    // 0 Nome, 1 Tamanho, 2 Data, 3 Editor
        bool showHidden; // componentes ocultos/atualizações
        bool loadingProg, loadingSteam, loadingAppx, busy;
        string chipSig = "";

        public UninstallPage() : base("Desinstalador", "Remova programas, jogos Steam e apps da Store com segurança")
        {
            List.ColTitle = "PROGRAMA";
            List.ColM1 = "EDITOR";
            List.ColM2 = "";
            List.ColSize = "TAMANHO";
            List.ColPill = "ORIGEM";

            modeTabs.Items = new string[] { "Programas", "Jogos Steam", "Apps do Windows" };
            modeTabs.Changed += delegate(int i)
            {
                tabMode = i;
                filter = 0;
                chipSig = "";
                EnsureTabLoaded(i);
                Rebuild();
            };
            Extra = modeTabs;
            ExtraH = Theme.Sx(34);
            ExtraAboveChips = true;

            btnHunt = new FlatBtn("Modo Caça", 1, Ico.Crosshair);
            btnHunt.Tip = "Arraste a mira sobre uma janela (ou solte um atalho) para identificar o programa";
            btnHunt.Click += delegate { OpenHuntMode(); };

            btnFilter = new FlatBtn("Filtros", 0, Ico.Sliders);
            btnFilter.Dropdown = true;
            btnFilter.Tip = "Arquitetura (32/64 bits) e componentes ocultos";
            btnFilter.Click += delegate { ShowFilterMenu(); };

            btnSort = new FlatBtn("Ordenar", 0, Ico.Sort);
            btnSort.Dropdown = true;
            btnSort.Tip = "Ordenar a lista";
            btnSort.Click += delegate { ShowSortMenu(); };

            btnRefresh = new FlatBtn("", 0, Ico.Refresh);
            btnRefresh.Tip = "Atualizar aba atual";
            btnRefresh.Click += delegate { ReloadCurrentTab(); };

            AddHead(btnRefresh);
            AddHead(btnSort);
            AddHead(btnFilter);
            AddHead(btnHunt);

            btnPrimary = new FlatBtn("Desinstalar (simples)", 2, Ico.Trash);
            btnPrimary.Click += delegate { OnPrimaryClick(); };

            btnSecondary = new FlatBtn("Com restauração", 1, Ico.Shield);
            btnSecondary.Click += delegate { OnSecondaryClick(); };

            btnTertiary = new FlatBtn("Mais ações", 0, Ico.Sliders);
            btnTertiary.Click += delegate { OnTertiaryClick(); };

            AddBtn(btnPrimary, true);
            AddBtn(btnSecondary, false);
            AddBtn(btnTertiary, false);

            List.EmptyText = "Carregando programas instalados...";
            UpdateBtns();
        }

        public override void RefreshTheme() { Rebuild(); base.RefreshTheme(); }
        protected override void OnSearch() { Rebuild(); }
        protected override void OnSelected() { ShowDetail(); UpdateBtns(); }

        InstalledProgram SelProg() { return List.Selected != null ? List.Selected.Tag as InstalledProgram : null; }
        SteamGame SelSteam() { return List.Selected != null ? List.Selected.Tag as SteamGame : null; }
        AppxApp SelAppx() { return List.Selected != null ? List.Selected.Tag as AppxApp : null; }

        public void Load()
        {
            EnsureTabLoaded(tabMode);
        }

        void EnsureTabLoaded(int tab)
        {
            if (tab == 0 && programs.Count == 0) LoadPrograms();
            else if (tab == 1 && steamGames.Count == 0) LoadSteam();
            else if (tab == 2 && appxApps.Count == 0) LoadAppx();
        }

        void ReloadCurrentTab()
        {
            if (tabMode == 0) LoadPrograms();
            else if (tabMode == 1) LoadSteam();
            else LoadAppx();
        }

        void LoadPrograms()
        {
            if (loadingProg || busy) return;
            loadingProg = true;
            if (tabMode == 0) SetBusy("Lendo programas instalados...");
            Work.Run(delegate
            {
                List<InstalledProgram> found = new List<InstalledProgram>();
                try { found = UninstallRegistry.LoadAll(); }
                catch (Exception ex) { Crash.Log("Desinstalador", "Programas", ex); }
                Work.Post(this, delegate
                {
                    programs = found;
                    loadingProg = false;
                    if (tabMode == 0) { SetBusy(null); chipSig = ""; Rebuild(); }
                });
            });
        }

        void LoadSteam()
        {
            if (loadingSteam || busy) return;
            loadingSteam = true;
            if (tabMode == 1) SetBusy("Lendo bibliotecas Steam...");
            Work.Run(delegate
            {
                List<SteamGame> found = new List<SteamGame>();
                try { found = SteamScanner.LoadGames(); }
                catch (Exception ex) { Crash.Log("Desinstalador", "Steam", ex); }
                Work.Post(this, delegate
                {
                    steamGames = found;
                    loadingSteam = false;
                    if (tabMode == 1) { SetBusy(null); chipSig = ""; Rebuild(); }
                });
            });
        }

        void LoadAppx()
        {
            if (loadingAppx || busy) return;
            loadingAppx = true;
            if (tabMode == 2) SetBusy("Lendo apps do Windows (Appx/MSIX)...");
            Work.Run(delegate
            {
                List<AppxApp> found = new List<AppxApp>();
                try { found = AppxManager.LoadAll(); }
                catch (Exception ex) { Crash.Log("Desinstalador", "Appx", ex); }
                Work.Post(this, delegate
                {
                    appxApps = found;
                    loadingAppx = false;
                    if (tabMode == 2) { SetBusy(null); chipSig = ""; Rebuild(); }
                });
            });
        }

        void ShowFilterMenu()
        {
            ContextMenuStrip m = Theme.Menu();
            Theme.Item(m, (archFilter == 0 ? "✓  " : "     ") + "Todas as arquiteturas", delegate { archFilter = 0; Rebuild(); });
            Theme.Item(m, (archFilter == 1 ? "✓  " : "     ") + "Somente 64 bits", delegate { archFilter = 1; Rebuild(); });
            Theme.Item(m, (archFilter == 2 ? "✓  " : "     ") + "Somente 32 bits", delegate { archFilter = 2; Rebuild(); });
            m.Items.Add(new ToolStripSeparator());
            Theme.Item(m, (showHidden ? "✓  " : "     ") + "Mostrar componentes ocultos e atualizações", delegate { showHidden = !showHidden; chipSig = ""; Rebuild(); });
            m.Show(btnFilter, new Point(0, btnFilter.Height + 2));
        }

        void ShowSortMenu()
        {
            ContextMenuStrip m = Theme.Menu();
            string[] names = { "Nome (A–Z)", "Tamanho (maior primeiro)", "Data (mais recente)", "Editor (A–Z)" };
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                Theme.Item(m, (sortMode == idx ? "✓  " : "     ") + names[i], delegate { sortMode = idx; Rebuild(); });
            }
            m.Show(btnSort, new Point(0, btnSort.Height + 2));
        }

        // ------------------------------------------------------------------ Rebuild por sub-aba
        public void Rebuild()
        {
            if (modeTabs.Active != tabMode) { modeTabs.Active = tabMode; modeTabs.Invalidate(); }
            btnFilter.Visible = (tabMode == 0);
            btnSort.Visible = (tabMode == 0 || tabMode == 1);

            if (tabMode == 0) RebuildPrograms();
            else if (tabMode == 1) RebuildSteam();
            else RebuildAppx();

            UpdateBtns();
            DoLayout();
        }

        void RebuildPrograms()
        {
            List.ColTitle = "PROGRAMA";
            List.ColM1 = "EDITOR";
            List.ColM2 = "";
            List.ColSize = "TAMANHO";
            List.ColPill = "ORIGEM";

            List<InstalledProgram> baseList = showHidden
                ? programs
                : programs.Where(p => !p.IsSystemComponent && !p.IsUpdate).ToList();

            if (archFilter == 1) baseList = baseList.Where(p => p.Is64Bit).ToList();
            else if (archFilter == 2) baseList = baseList.Where(p => !p.Is64Bit).ToList();

            int cAll = baseList.Count;
            int cUser = baseList.Count(p => p.IsUserScope);
            int cSys = baseList.Count(p => !p.IsUserScope);
            int cBroken = baseList.Count(p => p.IsBroken);

            if (!loadingProg)
                Sub.Text = cAll + " programas  ·  " + cUser + " do usuário  ·  " + cSys + " do sistema" + (cBroken > 0 ? "  ·  " + cBroken + " quebrado(s)" : "");

            string sig = "P|" + filter + "|" + archFilter + "|" + (showHidden ? "1" : "0") + "|" + cAll + "," + cUser + "," + cSys + "," + cBroken;
            if (sig != chipSig)
            {
                chipSig = sig;
                ClearChips();
                Chip("Todos (" + cAll + ")", filter == 0, delegate { filter = 0; Rebuild(); });
                Chip("Usuário (" + cUser + ")", filter == 1, delegate { filter = 1; Rebuild(); });
                Chip("Sistema (" + cSys + ")", filter == 2, delegate { filter = 2; Rebuild(); });
                if (cBroken > 0 || filter == 3)
                    Chip("Quebrados (" + cBroken + ")", filter == 3, delegate { filter = 3; Rebuild(); });
            }

            string q = Search.Text.Trim().ToLowerInvariant();
            IEnumerable<InstalledProgram> v = baseList;
            if (filter == 1) v = v.Where(p => p.IsUserScope);
            else if (filter == 2) v = v.Where(p => !p.IsUserScope);
            else if (filter == 3) v = v.Where(p => p.IsBroken);
            if (q != "") v = v.Where(p => (p.Name + " " + p.Publisher + " " + p.Version + " " + p.EffectiveFolder).ToLowerInvariant().Contains(q));

            switch (sortMode)
            {
                case 1: v = v.OrderByDescending(p => p.EstimatedSizeBytes).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase); break;
                case 2: v = v.OrderByDescending(p => p.InstallDate ?? DateTime.MinValue).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase); break;
                case 3: v = v.OrderBy(p => p.Publisher == "" ? "zzz" : p.Publisher, StringComparer.CurrentCultureIgnoreCase).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase); break;
                default: v = v.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase); break;
            }

            List<Row> rows = new List<Row>();
            foreach (InstalledProgram p0 in v)
            {
                InstalledProgram p = p0;
                Row r = new Row();
                r.Title = p.Name;
                string sub = p.Version != "" ? "v" + p.Version : "";
                if (p.IsBroken) sub = (sub != "" ? sub + "  ·  " : "") + "Entrada quebrada";
                else if (p.InstallDate.HasValue) sub = (sub != "" ? sub + "  ·  " : "") + p.InstallDate.Value.ToString("dd/MM/yyyy");
                r.Sub = sub != "" ? sub : p.OriginLabel;
                r.M1 = p.Publisher != "" ? p.Publisher : "—";
                r.M1Color = Theme.Muted;
                r.SizeText = p.EstimatedSizeBytes > 0 ? Fmt.Size(p.EstimatedSizeBytes) : "—";
                r.Icon = 3;
                r.IconPath = ResolveProgIcon(p);
                r.Tag = p;
                if (p.IsBroken) { r.Pill = "Quebrado"; r.PillColor = Theme.Amber; r.StripeColor = Theme.Amber; }
                else if (p.IsUserScope) { r.Pill = "HKCU"; r.PillColor = Theme.Accent; r.StripeColor = Theme.Accent; }
                else { r.Pill = p.Is64Bit ? "HKLM 64" : "HKLM 32"; r.PillColor = Theme.Muted; r.StripeColor = Color.Empty; }
                r.DetailFn = delegate { return BuildProgDetail(p); };
                rows.Add(r);
            }
            List.EmptyText = loadingProg ? "Lendo programas instalados..." : "Nenhum programa encontrado.";
            List.SetItems(rows, true);
            ShowDetail();
        }

        void RebuildSteam()
        {
            List.ColTitle = "JOGO STEAM";
            List.ColM1 = "APPID";
            List.ColM2 = "";
            List.ColSize = "TAMANHO";
            List.ColPill = "SHADERCACHE";

            int cAll = steamGames.Count;
            int cShader = steamGames.Count(g => g.ShaderCacheBytes > 0);
            int cBig = steamGames.Count(g => g.SizeOnDisk >= 10L * 1073741824L);
            if (!loadingSteam)
                Sub.Text = cAll == 0 ? "Nenhum jogo Steam encontrado" : (cAll + " jogos  ·  " + Fmt.Size(steamGames.Sum(x => x.SizeOnDisk)) + " ocupados  ·  saves preservados por padrão");

            string sig = "S|" + filter + "|" + cAll + "," + cShader + "," + cBig;
            if (sig != chipSig)
            {
                chipSig = sig;
                ClearChips();
                Chip("Todos (" + cAll + ")", filter == 0, delegate { filter = 0; Rebuild(); });
                Chip("Com shadercache (" + cShader + ")", filter == 1, delegate { filter = 1; Rebuild(); });
                Chip("Maiores > 10 GB (" + cBig + ")", filter == 2, delegate { filter = 2; Rebuild(); });
            }

            string q = Search.Text.Trim().ToLowerInvariant();
            IEnumerable<SteamGame> v = steamGames;
            if (filter == 1) v = v.Where(g => g.ShaderCacheBytes > 0);
            else if (filter == 2) v = v.Where(g => g.SizeOnDisk >= 10L * 1073741824L);
            if (q != "") v = v.Where(g => (g.Name + " " + g.AppId + " " + g.LibraryPath).ToLowerInvariant().Contains(q));

            if (sortMode == 1) v = v.OrderByDescending(g => g.SizeOnDisk);
            else if (sortMode == 2) v = v.OrderByDescending(g => g.LastUpdated ?? DateTime.MinValue);
            else v = v.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase);

            List<Row> rows = new List<Row>();
            foreach (SteamGame g0 in v)
            {
                SteamGame g = g0;
                Row r = new Row();
                r.Title = g.Name;
                r.Sub = g.LibraryPath;
                r.M1 = g.AppId;
                r.M1Color = Theme.Muted;
                r.SizeText = g.SizeOnDisk > 0 ? Fmt.Size(g.SizeOnDisk) : "—";
                r.Icon = 3;
                r.IconPath = g.IconPath;
                r.Tag = g;
                r.Pill = g.ShaderCacheBytes > 0 ? Fmt.Size(g.ShaderCacheBytes) : "Vazio";
                r.PillColor = g.ShaderCacheBytes > 0 ? Theme.Green : Theme.Muted;
                r.StripeColor = g.ShaderCacheBytes > 0 ? Theme.Green : Color.Empty;
                r.DetailFn = delegate { return BuildSteamDetail(g); };
                rows.Add(r);
            }
            List.EmptyText = loadingSteam ? "Lendo bibliotecas Steam..." : "Nenhum jogo Steam encontrado neste computador.";
            List.SetItems(rows, true);
            ShowDetail();
        }

        void RebuildAppx()
        {
            List.ColTitle = "APP DO WINDOWS";
            List.ColM1 = "EDITOR";
            List.ColM2 = "";
            List.ColSize = "VERSÃO";
            List.ColPill = "STATUS";

            int cAll = appxApps.Count;
            int cRem = appxApps.Count(a => !a.IsProtected);
            int cProt = appxApps.Count(a => a.IsProtected);
            int cEdge = appxApps.Count(a => a.IsEdge);
            if (!loadingAppx)
                Sub.Text = cAll + " pacotes  ·  " + cRem + " removíveis  ·  " + cProt + " protegidos pelo sistema";

            string sig = "A|" + filter + "|" + cAll + "," + cRem + "," + cProt + "," + cEdge;
            if (sig != chipSig)
            {
                chipSig = sig;
                ClearChips();
                Chip("Todos (" + cAll + ")", filter == 0, delegate { filter = 0; Rebuild(); });
                Chip("Removíveis (" + cRem + ")", filter == 1, delegate { filter = 1; Rebuild(); });
                Chip("Protegidos (" + cProt + ")", filter == 2, delegate { filter = 2; Rebuild(); });
                if (cEdge > 0) Chip("Microsoft Edge", filter == 3, delegate { filter = 3; Rebuild(); });
            }

            string q = Search.Text.Trim().ToLowerInvariant();
            IEnumerable<AppxApp> v = appxApps;
            if (filter == 1) v = v.Where(a => !a.IsProtected);
            else if (filter == 2) v = v.Where(a => a.IsProtected);
            else if (filter == 3) v = v.Where(a => a.IsEdge);
            if (q != "") v = v.Where(a => (a.ShownName + " " + a.Name + " " + a.Publisher).ToLowerInvariant().Contains(q));

            List<Row> rows = new List<Row>();
            foreach (AppxApp a0 in v)
            {
                AppxApp a = a0;
                Row r = new Row();
                r.Title = a.ShownName;
                r.Sub = a.IsEdge ? "Navegador integrado do Windows" : a.Name;
                r.M1 = a.Publisher != "" ? a.Publisher : "—";
                r.M1Color = Theme.Muted;
                r.SizeText = a.Version != "" ? a.Version : "—";
                r.Icon = 3;
                r.IconPath = a.IconPath;
                r.VectorIcon = a.IsProtected ? Ico.Shield : Ico.Layers;
                r.Tag = a;
                r.Pill = a.IsEdge ? (a.EdgeUninstallable ? "Removível" : "Bloqueado") : (a.IsProtected ? "Protegido" : "Removível");
                r.PillColor = a.IsProtected ? Theme.Muted : Theme.Green;
                r.StripeColor = a.IsProtected ? Color.Empty : Theme.Green;
                r.DetailFn = delegate { return BuildAppxDetail(a); };
                rows.Add(r);
            }
            List.EmptyText = loadingAppx ? "Lendo pacotes Appx/MSIX..." : "Nenhum app da Store encontrado.";
            List.SetItems(rows, true);
            ShowDetail();
        }

        static string ResolveProgIcon(InstalledProgram p)
        {
            if (p == null) return "";
            if (!string.IsNullOrEmpty(p.DisplayIcon))
            {
                string ip; int ii;
                if (UninstallRegistry.ParseDisplayIcon(p.DisplayIcon, out ip, out ii) && File.Exists(ip))
                    return p.DisplayIcon;
            }
            string folder = p.EffectiveFolder;
            if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
            {
                try
                {
                    string appNorm = LeftoverScanner.NormToken(p.Name);
                    string[] exes = Directory.GetFiles(folder, "*.exe");
                    string fallback = "";
                    for (int i = 0; i < exes.Length; i++)
                    {
                        string fn = Path.GetFileNameWithoutExtension(exes[i]);
                        string fl = fn.ToLowerInvariant();
                        if (fl.StartsWith("unins") || fl.Contains("uninstall") || fl.Contains("crash") || fl.Contains("updater") || fl.Contains("setup") || fl.Contains("redist"))
                            continue;
                        if (fallback == "") fallback = exes[i];
                        string fNorm = LeftoverScanner.NormToken(fn);
                        if (appNorm.Length >= 3 && fNorm.Length >= 3 && (appNorm.Contains(fNorm) || fNorm.Contains(appNorm)))
                            return exes[i];
                    }
                    if (fallback != "") return fallback;
                }
                catch { }
            }
            if (!string.IsNullOrEmpty(p.UninstallString))
            {
                UninstallCommand cmd = UninstallRegistry.SplitCommand(p.UninstallString, p.WindowsInstaller);
                if (!cmd.IsMsi && cmd.ExeExists) return cmd.Exe;
            }
            string guessed = SysInfo.ResolveAppExe(p.Name);
            if (!string.IsNullOrEmpty(guessed) && File.Exists(guessed)) return guessed;
            return "";
        }

        Detail BuildProgDetail(InstalledProgram p)
        {
            Detail d = new Detail();
            d.Title = p.Name;
            d.Pill = p.IsBroken ? "Entrada quebrada" : p.OriginLabel;
            d.PillColor = p.IsBroken ? Theme.Amber : (p.IsUserScope ? Theme.Accent : Theme.Muted);
            d.AdviceHead = p.IsBroken ? "MOTIVO" : "COMO FUNCIONA";
            d.Advice = p.IsBroken
                ? p.BrokenReason + "\n\nUse \"Mais ações › Desinstalação forçada\" para remover com backup .reg e enviar a pasta validada para a Lixeira."
                : "• Desinstalar (simples): roda o desinstalador oficial direto (mais rápido), busca sobras e pede sua revisão.\n• Com restauração: cria um ponto de restauração antes de começar." +
                  (p.IsUserScope ? "\n\nEntrada HKCU: nunca é elevada sem mostrar o comando exato antes." : "") +
                  (SteamScanner.IsSteamClientProgram(p) ? "\n\n⚠ Desinstalar o Steam pode afetar jogos na mesma pasta. Seus saves devem ser preservados." : "");

            d.Add("EDITOR", p.Publisher != "" ? p.Publisher : "Não informado");
            d.Add("VERSÃO", p.Version != "" ? p.Version : "Não informada");
            d.Add("INSTALADO EM", p.InstallDate.HasValue ? p.InstallDate.Value.ToString("dd/MM/yyyy") : "Não informado");
            d.Add("TAMANHO", p.EstimatedSizeBytes > 0 ? Fmt.Size(p.EstimatedSizeBytes) : "Não informado");
            d.Add("ORIGEM", p.OriginLabel + "  ·  " + p.ScopeLabel);
            if (p.EffectiveFolder != "") d.Add("PASTA", p.EffectiveFolder + (Directory.Exists(p.EffectiveFolder) ? "" : " (não encontrada)"));
            string cmd = p.UninstallString != "" ? p.UninstallString : p.QuietUninstallString;
            d.Add("COMANDO", cmd != "" ? cmd : "(nenhum)");
            d.Add("CHAVE", p.FullRegistryPath);
            return d;
        }

        Detail BuildSteamDetail(SteamGame g)
        {
            Detail d = new Detail();
            d.Title = g.Name;
            d.Pill = "Steam · AppID " + g.AppId;
            d.PillColor = Theme.Accent;
            d.AdviceHead = "PRESERVAÇÃO DE SAVES";
            d.Advice = "A desinstalação usa o comando oficial steam://uninstall/" + g.AppId + ".\n\nSomente se o manifesto sumir (jogo realmente removido), será oferecida a limpeza do shadercache. Pastas de saves (userdata, Documentos, Saved Games) ficam sempre preservadas.";
            d.Add("TAMANHO EM DISCO", g.SizeOnDisk > 0 ? Fmt.Size(g.SizeOnDisk) : "—");
            d.Add("SHADERCACHE", g.ShaderCacheBytes > 0 ? Fmt.Size(g.ShaderCacheBytes) + "\n" + g.ShaderCacheFolder : "Nenhum cache encontrado");
            d.Add("BIBLIOTECA", g.LibraryPath);
            if (g.GameFolder != "") d.Add("PASTA DO JOGO", g.GameFolder);
            d.Add("ATUALIZADO", g.LastUpdated.HasValue ? g.LastUpdated.Value.ToString("dd/MM/yyyy") : "—");
            return d;
        }

        Detail BuildAppxDetail(AppxApp a)
        {
            Detail d = new Detail();
            d.Title = a.ShownName;
            d.Pill = a.IsEdge ? (a.EdgeUninstallable ? "Edge (desinstalação oficial disponível)" : "Edge (restrito pelo Windows)") : (a.IsProtected ? "Protegido pelo sistema" : "Appx removível");
            d.PillColor = a.IsProtected ? Theme.Muted : Theme.Green;
            d.AdviceHead = a.IsProtected ? "POR QUE ESTÁ PROTEGIDO" : "REMOÇÃO OFICIAL";
            d.Advice = a.IsProtected
                ? a.ProtectedReason
                : "Escolha remover apenas para o seu usuário (sem administrador) ou para todos os usuários (pede administrador).";
            d.Add("PACOTE", a.PackageFullName);
            d.Add("EDITOR", a.Publisher != "" ? a.Publisher : "—");
            d.Add("VERSÃO", a.Version != "" ? a.Version : "—");
            if (a.SignatureKind != "") d.Add("ASSINATURA", a.SignatureKind);
            if (a.InstallLocation != "") d.Add("PASTA", a.InstallLocation);
            return d;
        }

        // ------------------------------------------------------------------ Botões compactos (3 botões por aba)
        void UpdateBtns()
        {
            if (tabMode == 0)
            {
                InstalledProgram p = SelProg();
                bool ok = !busy && !loadingProg && p != null;
                bool hasCmd = ok && (!string.IsNullOrWhiteSpace(p.UninstallString) || !string.IsNullOrWhiteSpace(p.QuietUninstallString));

                btnPrimary.Text = "Desinstalar (simples)";
                btnPrimary.BtnIcon = Ico.Trash;
                btnPrimary.Style = 2;
                btnPrimary.Enabled = hasCmd && !p.IsBroken;

                btnSecondary.Text = "Com restauração";
                btnSecondary.BtnIcon = Ico.Shield;
                btnSecondary.Style = 1;
                btnSecondary.Enabled = hasCmd && !p.IsBroken;

                btnTertiary.Text = "Mais ações";
                btnTertiary.BtnIcon = Ico.Sliders;
                btnTertiary.Dropdown = true;
                btnTertiary.Enabled = ok;
            }
            else if (tabMode == 1)
            {
                SteamGame g = SelSteam();
                bool ok = !busy && !loadingSteam && g != null;

                btnPrimary.Text = "Desinstalar via Steam";
                btnPrimary.BtnIcon = Ico.Trash;
                btnPrimary.Style = 2;
                btnPrimary.Enabled = ok;

                btnSecondary.Text = "Limpar shadercache";
                btnSecondary.BtnIcon = Ico.Sparkle;
                btnSecondary.Style = 1;
                btnSecondary.Enabled = ok && g.ShaderCacheBytes > 0;

                btnTertiary.Text = "Abrir pasta";
                btnTertiary.BtnIcon = Ico.External;
                btnTertiary.Dropdown = false;
                btnTertiary.Enabled = ok && g.GameFolder != "" && Directory.Exists(g.GameFolder);
            }
            else
            {
                AppxApp a = SelAppx();
                bool ok = !busy && !loadingAppx && a != null;
                btnTertiary.Text = "Abrir pasta";
                btnTertiary.BtnIcon = Ico.External;
                btnTertiary.Dropdown = false;
                btnTertiary.Enabled = ok && a.InstallLocation != "" && Directory.Exists(a.InstallLocation);

                if (ok && a.IsEdge && !a.EdgeUninstallable)
                {
                    btnPrimary.Text = "Abrir config. do Edge";
                    btnPrimary.BtnIcon = Ico.External;
                    btnPrimary.Style = 1;
                    btnPrimary.Enabled = true;

                    btnSecondary.Text = "Desativar início";
                    btnSecondary.BtnIcon = Ico.Power;
                    btnSecondary.Style = 0;
                    btnSecondary.Enabled = true;
                }
                else if (ok && a.IsEdge && a.EdgeUninstallable)
                {
                    btnPrimary.Text = "Desinstalar Edge oficial";
                    btnPrimary.BtnIcon = Ico.Trash;
                    btnPrimary.Style = 2;
                    btnPrimary.Enabled = true;

                    btnSecondary.Text = "Abrir config. do Edge";
                    btnSecondary.BtnIcon = Ico.External;
                    btnSecondary.Style = 0;
                    btnSecondary.Enabled = true;
                }
                else
                {
                    btnPrimary.Text = "Só para mim";
                    btnPrimary.BtnIcon = Ico.Trash;
                    btnPrimary.Style = 2;
                    btnPrimary.Enabled = ok && !a.IsProtected;

                    btnSecondary.Text = "Todos os usuários";
                    btnSecondary.BtnIcon = Ico.Shield;
                    btnSecondary.Style = 0;
                    btnSecondary.Enabled = ok && !a.IsProtected;
                }
            }
            btnPrimary.Invalidate();
            btnSecondary.Invalidate();
            btnTertiary.Invalidate();
        }

        void OnPrimaryClick()
        {
            if (tabMode == 0) StartUninstallFlow(SelProg(), false);
            else if (tabMode == 1) StartSteamUninstall(SelSteam());
            else
            {
                AppxApp a = SelAppx();
                if (a == null) return;
                if (a.IsEdge && !a.EdgeUninstallable) { OpenEdgeSettings(); return; }
                if (a.IsEdge && a.EdgeUninstallable) { RunEdgeOfficialUninstall(a); return; }
                RemoveAppx(a, false);
            }
        }

        void OnSecondaryClick()
        {
            if (tabMode == 0) StartUninstallFlow(SelProg(), true);
            else if (tabMode == 1) CleanSteamShader(SelSteam());
            else
            {
                AppxApp a = SelAppx();
                if (a == null) return;
                if (a.IsEdge && !a.EdgeUninstallable) { DisableEdgeStartup(); return; }
                if (a.IsEdge && a.EdgeUninstallable) { OpenEdgeSettings(); return; }
                RemoveAppx(a, true);
            }
        }

        void OnTertiaryClick()
        {
            if (tabMode == 0)
            {
                InstalledProgram p = SelProg();
                if (p == null) return;
                ContextMenuStrip m = Theme.Menu();
                Theme.Item(m, "Desinstalação forçada...", delegate { StartForcedUninstall(p); });
                Theme.Item(m, "Buscar sobras agora...", delegate { ScanAndReviewLeftovers(p); });
                m.Items.Add(new ToolStripSeparator());
                if (p.EffectiveFolder != "" && Directory.Exists(p.EffectiveFolder))
                    Theme.Item(m, "Abrir pasta no Explorer", delegate { OpenInExplorer(p.EffectiveFolder); });
                Theme.Item(m, "Exportar backup .reg", delegate { ExportSelectedReg(p); });
                Theme.Item(m, "Copiar chave do Registro", delegate
                {
                    try { Clipboard.SetText(p.FullRegistryPath); Toast("Chave copiada", ToastKind.Info); } catch { }
                });
                m.Show(btnTertiary, new Point(0, -m.Height - 2));
            }
            else if (tabMode == 1)
            {
                SteamGame g = SelSteam();
                if (g != null && g.GameFolder != "" && Directory.Exists(g.GameFolder)) OpenInExplorer(g.GameFolder);
            }
            else
            {
                AppxApp a = SelAppx();
                if (a != null && a.InstallLocation != "" && Directory.Exists(a.InstallLocation)) OpenInExplorer(a.InstallLocation);
            }
        }

        // ------------------------------------------------------------------ Modo Caça (Fase 5)
        void OpenHuntMode()
        {
            using (HuntOverlayForm ov = new HuntOverlayForm(programs))
            {
                if (ov.ShowDialog(this) != DialogResult.OK || ov.Result == null) return;
                using (HuntResultDialog rd = new HuntResultDialog(ov.Result))
                {
                    rd.ShowDialog(this);
                    if (rd.ChosenAction == HuntAction.OpenProcesses)
                    {
                        MainForm mf = FindForm() as MainForm;
                        if (mf != null) mf.ShowTab(5);
                    }
                    else if (rd.ChosenAction == HuntAction.OpenStartup)
                    {
                        MainForm mf = FindForm() as MainForm;
                        if (mf != null) mf.ShowTab(3);
                    }
                    else if (rd.ChosenAction == HuntAction.UninstallProgram && ov.Result.MatchedProgram != null)
                    {
                        tabMode = 0;
                        Rebuild();
                        StartUninstallFlow(ov.Result.MatchedProgram, false);
                    }
                }
            }
        }

        // ------------------------------------------------------------------ Fluxo de desinstalação (simples ou com ponto de restauração)
        void StartUninstallFlow(InstalledProgram p, bool withRestorePoint)
        {
            if (p == null || busy || ProgressPanel.Busy) return;
            string rawCmd = !string.IsNullOrWhiteSpace(p.UninstallString) ? p.UninstallString : p.QuietUninstallString;
            if (string.IsNullOrWhiteSpace(rawCmd))
            {
                AppDialog.Info(this, "Este programa não tem comando oficial. Use \"Mais ações › Desinstalação forçada\".", "Desinstalador", Ico.Shield, Theme.Amber);
                return;
            }

            string steamWarn = SteamScanner.IsSteamClientProgram(p)
                ? "\n\n⚠ ATENÇÃO (CLIENTE STEAM):\nDesinstalar o Steam pode remover jogos instalados dentro da pasta do cliente. Faça backup dos seus saves (userdata / Documentos / Saved Games) antes."
                : "";

            string modeTxt = withRestorePoint
                ? "1. Criar ponto de restauração do Windows\n2. Executar o desinstalador oficial\n3. Buscar sobras e abrir revisão"
                : "1. Executar o desinstalador oficial (sem ponto de restauração)\n2. Buscar sobras automaticamente e abrir revisão\n3. Excluir somente o que você confirmar (Lixeira + backups)";

            string preview =
                "Desinstalar \"" + p.Name + "\"?\n\n" +
                "Escopo: " + p.ScopeLabel + " (" + p.OriginLabel + ")\n" +
                "Comando oficial:\n" + rawCmd + "\n\n" +
                modeTxt + steamWarn;

            string title = withRestorePoint ? "Desinstalar com restauração" : "Desinstalar (simples)";
            if (!AppDialog.Ask(this, preview, title, "Desinstalar", "Cancelar", true)) return;

            if (!withRestorePoint)
            {
                RunOfficialStep(p, rawCmd, false);
                return;
            }

            busy = true;
            UpdateBtns();
            bool rpCreated = false, rpLimit = false;
            string rpErr = null;
            Op rpOp = new Op { Title = "Ponto de restauração", Step = "Criando ponto antes de desinstalar " + p.Name, Indeterminate = true, AutoClose = true, ShowStats = false };
            bool started = ProgressPanel.Go(rpOp, delegate(Op o)
            {
                rpErr = Maintenance.CreateRestorePoint(o, out rpCreated, out rpLimit);
            }, delegate(Op o)
            {
                busy = false;
                if (o.Cancel) { UpdateBtns(); return; }
                if (!rpCreated)
                {
                    string reason = rpLimit
                        ? "O Windows só permite um ponto de restauração a cada 24 horas e já existe um recente."
                        : (string.IsNullOrEmpty(rpErr) ? "Não foi possível confirmar a criação do ponto." : rpErr);
                    if (!AppDialog.Ask(this, reason + "\n\nContinuar mesmo assim com o desinstalador oficial?", "Ponto de restauração", "Continuar", "Cancelar", false, Ico.Shield))
                    {
                        UpdateBtns();
                        return;
                    }
                }
                RunOfficialStep(p, rawCmd, false);
            });
            if (!started) { busy = false; UpdateBtns(); }
        }

        void RunOfficialStep(InstalledProgram p, string rawCmd, bool forceElevate)
        {
            if (ProgressPanel.Busy) { UpdateBtns(); return; }
            busy = true;
            UpdateBtns();

            int exitCode = -1;
            bool needsElev = false, cancelledUac = false;
            string runErr = null;
            Op op = new Op
            {
                Title = "Desinstalador oficial",
                Step = "Executando " + p.Name,
                Current = "Conclua na janela do programa. Aguardando término...",
                Indeterminate = true,
                AutoClose = true,
                ShowStats = false,
                Cancellable = false
            };

            bool started = ProgressPanel.Go(op, delegate(Op o)
            {
                runErr = UninstallRunner.RunOfficialUninstaller(p, forceElevate, out exitCode, out needsElev, out cancelledUac);
            }, delegate
            {
                busy = false;
                if (needsElev && !forceElevate)
                {
                    string warn = UninstallRunner.RequiresExplicitElevationWarning(p)
                        ? "⚠ AVISO DE SEGURANÇA (HKCU):\nEste comando veio do registro do usuário atual (HKCU).\nSó execute como administrador se você confiar neste comando!\n\n"
                        : "O Windows informou que este desinstalador precisa de permissão de administrador.\n\n";
                    string msg = warn + "Programa: " + p.Name + "\nComando exato:\n" + rawCmd + "\n\nExecutar como administrador?";
                    if (AppDialog.Ask(this, msg, "Confirmar elevação (UAC)", "Executar como administrador", "Cancelar", true, Ico.Shield))
                    {
                        RunOfficialStep(p, rawCmd, true);
                        return;
                    }
                    HistoryLog.Add("Desinstalador", "Desinstalação cancelada (UAC)", p.Name, "Cancelado", p.OriginLabel, "Elevação recusada", false, "");
                    UpdateBtns();
                    return;
                }

                if (cancelledUac || runErr != null)
                {
                    HistoryLog.Add("Desinstalador", "Desinstalação oficial", p.Name, cancelledUac ? "Cancelado" : "Erro", p.OriginLabel, runErr ?? "Cancelado", false, "");
                    AppDialog.Info(this, runErr ?? "Desinstalação cancelada.", "Desinstalador", Ico.Close, cancelledUac ? Theme.Amber : Theme.Red);
                    UpdateBtns();
                    return;
                }

                bool stillReg = UninstallRegistry.EntryStillExists(p);
                if (!stillReg)
                {
                    HistoryLog.Add("Desinstalador", "Programa desinstalado", p.Name, "Sucesso", p.OriginLabel, "Código " + exitCode, false, "");
                    Toast(p.Name + " removido — procurando sobras...", ToastKind.Success);
                    ScanAndReviewLeftovers(p);
                }
                else
                {
                    HistoryLog.Add("Desinstalador", "Desinstalação (entrada mantida)", p.Name, "Parcial", p.OriginLabel, "Código " + exitCode, false, "");
                    if (AppDialog.Ask(this, "O desinstalador terminou (código " + exitCode + "), mas \"" + p.Name + "\" ainda está no Registro.\n\nDeseja abrir a desinstalação forçada (com backup .reg)?", "Entrada ainda presente", "Abrir forçada", "Fechar", false, Ico.Shield))
                        StartForcedUninstall(p);
                    else
                        LoadPrograms();
                }
            });
            if (!started) { busy = false; UpdateBtns(); }
        }

        // ------------------------------------------------------------------ Sobras (Fase 2)
        void ScanAndReviewLeftovers(InstalledProgram p)
        {
            if (p == null || ProgressPanel.Busy) return;
            busy = true;
            UpdateBtns();
            List<LeftoverItem> found = new List<LeftoverItem>();
            Op op = new Op { Title = "Buscando sobras", Step = "Analisando arquivos, Registro, serviços, tarefas e atalhos de " + p.Name, Indeterminate = true, AutoClose = true, ShowStats = false };
            bool started = ProgressPanel.Go(op, delegate(Op o)
            {
                found = LeftoverScanner.Scan(p, programs, LeftoverLevel.Advanced, o);
            }, delegate
            {
                busy = false;
                if (found.Count == 0)
                {
                    Toast("Nenhuma sobra encontrada para " + p.Name, ToastKind.Info);
                    LoadPrograms();
                    return;
                }
                List<LeftoverItem> chosen;
                using (LeftoverDialog dlg = new LeftoverDialog(p.Name, found))
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) { LoadPrograms(); return; }
                    chosen = dlg.SelectedItems;
                }
                if (chosen.Count == 0) { LoadPrograms(); return; }
                ExecuteLeftoverRemoval(p, chosen);
            });
            if (!started) { busy = false; UpdateBtns(); }
        }

        void ExecuteLeftoverRemoval(InstalledProgram p, List<LeftoverItem> chosen)
        {
            int okCount = 0, errCount = 0;
            string lastRegBackup = "";
            List<string> notes = new List<string>();

            foreach (LeftoverItem it in chosen)
            {
                string err = null;
                if (it.Kind == LeftoverKind.Folder || it.Kind == LeftoverKind.File || it.Kind == LeftoverKind.Shortcut)
                {
                    bool needsElev;
                    string root = it.Kind == LeftoverKind.Shortcut ? it.Target : it.Target;
                    err = UninstallGuard.TrashValidated(it.Target, root, p, programs, out needsElev);
                    if (needsElev)
                    {
                        if (AppDialog.Ask(this, "Enviar para a Lixeira exige administrador:\n" + it.Target, "Confirmar elevação", "Autorizar", "Pular", true))
                            err = UninstallGuard.TrashValidatedElevated(it.Target, root, p, programs);
                    }
                }
                else if (it.Kind == LeftoverKind.RegistryKey)
                {
                    string bak; bool needsElev;
                    err = RegBackup.DeleteKeyWithBackup(it.Hive, it.View, it.RegistrySubKey, it.Target, p.Name + "_" + it.Title, out bak, out needsElev);
                    if (bak != "") lastRegBackup = bak;
                    if (needsElev)
                    {
                        if (AppDialog.Ask(this, "Backup .reg salvo em:\n" + bak + "\n\nRemover chave em HKLM exige administrador:\n" + it.Target, "Confirmar elevação", "Remover", "Pular", true))
                            err = RegBackup.DeleteHklmKeyElevated(it.View, it.RegistrySubKey, it.Target);
                    }
                }
                else if (it.Kind == LeftoverKind.Service)
                {
                    string bak, serr;
                    RegBackup.DeleteServiceWithBackup(it.ServiceName, it.ServiceImagePath, out bak, out serr);
                    err = serr;
                }
                else if (it.Kind == LeftoverKind.ScheduledTask)
                {
                    string bak, terr;
                    RegBackup.DeleteScheduledTaskWithBackup(it.TaskPath, out bak, out terr);
                    err = terr;
                }
                else if (it.Kind == LeftoverKind.StartupEntry && it.StartupRef != null)
                {
                    err = SysInfo.RemoveStartup(it.StartupRef);
                }

                if (err == null) okCount++;
                else { errCount++; notes.Add(it.Title + ": " + err); }
            }

            HistoryLog.Add("Desinstalador", "Limpeza de sobras", p.Name, errCount == 0 ? "Sucesso" : "Parcial",
                chosen.Count + " sobras selecionadas", okCount + " removida(s), " + errCount + " erro(s)",
                lastRegBackup != "", lastRegBackup, "reg_backup");

            if (errCount == 0) Toast(okCount + " sobra(s) removida(s) com segurança", ToastKind.Success);
            else AppDialog.Info(this, okCount + " removida(s), " + errCount + " não removida(s):\n\n" + string.Join("\n", notes.Take(8).ToArray()), "Sobras", Ico.Shield, Theme.Amber);
            LoadPrograms();
        }

        // ------------------------------------------------------------------ Desinstalação forçada + backup .reg
        void ExportSelectedReg(InstalledProgram p)
        {
            string path;
            string err = RegBackup.ExportKey(p.Hive, p.View, p.RegistrySubKey, p.Name, out path);
            if (err != null) { AppDialog.Info(this, err, "Backup .reg", Ico.Close, Theme.Red); return; }
            HistoryLog.Add("Desinstalador", "Backup de chave do Registro", p.Name, "Sucesso", p.FullRegistryPath, path, true, path, "reg_backup");
            Toast("Backup .reg salvo em backups\\reg", ToastKind.Success);
        }

        void StartForcedUninstall(InstalledProgram p)
        {
            if (p == null || busy || ProgressPanel.Busy) return;
            if (RegBackup.IsProtectedRegistryKey(p.FullRegistryPath))
            {
                AppDialog.Info(this, "Bloqueado por segurança: esta chave do Registro é protegida.", "Desinstalação forçada", Ico.Shield, Theme.Red);
                return;
            }
            if (!p.IsBroken)
            {
                if (!AppDialog.Ask(this, "A entrada de \"" + p.Name + "\" não parece quebrada.\n\nPrefira \"Desinstalar (simples)\" primeiro. Continuar com a forçada mesmo assim?", "Entrada válida", "Continuar", "Cancelar", true))
                    return;
            }

            List<CleanPickItem> items = new List<CleanPickItem>();
            items.Add(new CleanPickItem { Label = "Entrada do Registro (" + p.OriginLabel + ")", Sub = p.FullRegistryPath, Size = 0, Icon = 2, Checked = true, Tag = "REG" });

            string folderNote = "";
            string folder = p.EffectiveFolder;
            if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
            {
                GuardCheck gc = UninstallGuard.ValidateTarget(folder, folder, p, programs);
                if (gc.Allowed)
                    items.Add(new CleanPickItem { Label = "Pasta do programa (Lixeira)", Sub = folder, Size = 0, Icon = 0, Checked = false, Tag = folder });
                else
                    folderNote = "Pasta excluída por segurança: " + gc.Reason + "\n";
            }

            bool doReg = false, doDir = false;
            using (ConfirmCleanDialog dlg = new ConfirmCleanDialog("Desinstalação forçada: " + p.Name, items, folderNote + "Backup .reg será salvo automaticamente antes de remover a chave.", true))
            {
                dlg.OkText = "Executar forçada";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                foreach (CleanPickItem it in dlg.Items)
                {
                    if (!it.Checked) continue;
                    if (it.Tag as string == "REG") doReg = true;
                    else doDir = true;
                }
            }
            if (!doReg && !doDir) return;

            string backupPath = "", regErr = null, dirErr = null;
            bool regElev = false, dirElev = false;
            if (doReg)
            {
                regErr = RegBackup.DeleteKeyWithBackup(p.Hive, p.View, p.RegistrySubKey, p.FullRegistryPath, p.Name, out backupPath, out regElev);
                if (regElev && AppDialog.Ask(this, "Backup salvo em:\n" + backupPath + "\n\nRemover chave em HKLM exige administrador:\n" + p.FullRegistryPath, "Confirmar elevação", "Remover", "Cancelar", true))
                    regErr = RegBackup.DeleteHklmKeyElevated(p.View, p.RegistrySubKey, p.FullRegistryPath);
            }
            if (doDir && !string.IsNullOrEmpty(folder))
            {
                dirErr = UninstallGuard.TrashValidated(folder, folder, p, programs, out dirElev);
                if (dirElev && AppDialog.Ask(this, "Mover pasta para a Lixeira exige administrador:\n" + folder, "Confirmar elevação", "Mover", "Cancelar", true))
                    dirErr = UninstallGuard.TrashValidatedElevated(folder, folder, p, programs);
            }

            bool ok = regErr == null && dirErr == null;
            HistoryLog.Add("Desinstalador", "Desinstalação forçada", p.Name, ok ? "Sucesso" : "Parcial", p.FullRegistryPath, ok ? "Removido (backup .reg salvo)" : ((regErr ?? "") + " " + (dirErr ?? "")).Trim(), backupPath != "", backupPath, "reg_backup");
            if (ok) Toast("Desinstalação forçada concluída", ToastKind.Success);
            else AppDialog.Info(this, (regErr ?? "") + "\n" + (dirErr ?? ""), "Resultado", Ico.Shield, Theme.Amber);
            LoadPrograms();
        }

        // ------------------------------------------------------------------ Steam (Fase 3)
        void StartSteamUninstall(SteamGame g)
        {
            if (g == null) return;
            if (!AppDialog.Ask(this, "Abrir o desinstalador oficial da Steam para \"" + g.Name + "\"?\n\nComando: steam://uninstall/" + g.AppId + "\nSeus saves (userdata, Documentos, Saved Games) ficam preservados.", "Desinstalar jogo Steam", "Abrir Steam", "Cancelar", false))
                return;

            string err = SteamScanner.LaunchSteamUninstall(g.AppId);
            if (err != null) { AppDialog.Info(this, err, "Steam", Ico.Close, Theme.Red); return; }

            // Correção #4: só oferece limpar shadercache se o appmanifest realmente sumiu.
            AppDialog.Info(this, "O cliente Steam foi aberto para desinstalar \"" + g.Name + "\".\n\nConclua (ou cancele) no Steam e clique em OK para verificar se o jogo foi realmente removido.", "Aguardando Steam", Ico.Shield, Theme.Accent);
            if (SteamScanner.CanCleanPostUninstall(g.ManifestPath))
            {
                HistoryLog.Add("Desinstalador", "Jogo Steam desinstalado", g.Name, "Sucesso", "AppID " + g.AppId, "Manifesto removido (saves preservados)", false, "");
                if (g.ShaderCacheBytes > 0 && Directory.Exists(g.ShaderCacheFolder))
                {
                    if (AppDialog.Ask(this, "\"" + g.Name + "\" foi removido!\n\nDeseja enviar o shadercache residual (" + Fmt.Size(g.ShaderCacheBytes) + ") para a Lixeira?\n\nSeus saves foram preservados.", "Limpar shadercache", "Limpar shadercache", "Manter", false, Ico.Sparkle))
                        CleanSteamShader(g);
                }
                LoadSteam();
            }
            else
            {
                Toast("Jogo ainda instalado no Steam — nada foi apagado", ToastKind.Info);
            }
        }

        void CleanSteamShader(SteamGame g)
        {
            if (g == null) return;
            long freed;
            string err = SteamScanner.CleanShaderCache(g, out freed);
            if (err != null) AppDialog.Info(this, err, "Shadercache Steam", Ico.Close, Theme.Red);
            else { Toast("Shadercache movido para a Lixeira (" + Fmt.Size(freed) + ")", ToastKind.Success); LoadSteam(); }
        }

        // ------------------------------------------------------------------ Appx / Edge (Fase 4)
        void OpenEdgeSettings()
        {
            string err = AppxManager.OpenEdgeSystemSettings();
            if (err != null) AppDialog.Info(this, err, "Microsoft Edge", Ico.Close, Theme.Amber);
            else Toast("Configurações de sistema do Edge abertas", ToastKind.Info);
        }

        void DisableEdgeStartup()
        {
            bool found;
            string err = AppxManager.DisableEdgeUserStartup(out found);
            if (err != null) AppDialog.Info(this, err, "Microsoft Edge", Ico.Close, Theme.Amber);
            else if (found) Toast("Inicialização do Edge (HKCU) desativada", ToastKind.Success);
            else AppDialog.Info(this, "Não há entrada do Edge em HKCU\\Run.\n\nUse \"Abrir config. do Edge\" para desligar \"Inicialização rápida\" e \"Execução em segundo plano\" direto no navegador (sem alterar políticas do Windows).", "Microsoft Edge", Ico.Shield, Theme.Accent);
        }

        void RunEdgeOfficialUninstall(AppxApp a)
        {
            if (!AppDialog.Ask(this, "O Windows oferece desinstalação oficial do Microsoft Edge neste sistema.\n\nComando:\n" + a.EdgeUninstallCmd + "\n\nIniciar?", "Desinstalar Microsoft Edge", "Desinstalar", "Cancelar", true))
                return;
            InstalledProgram fake = new InstalledProgram { Name = "Microsoft Edge", UninstallString = a.EdgeUninstallCmd, Origin = ProgramOrigin.Hklm32, IsUserScope = false };
            RunOfficialStep(fake, a.EdgeUninstallCmd, false);
        }

        void RemoveAppx(AppxApp a, bool allUsers)
        {
            if (a == null || a.IsProtected || ProgressPanel.Busy) return;
            string scope = allUsers ? "TODOS os usuários (pede administrador)" : "somente o seu usuário";
            if (!AppDialog.Ask(this, "Remover \"" + a.ShownName + "\" para " + scope + "?\n\nPacote: " + a.PackageFullName, "Remover app do Windows", "Remover", "Cancelar", true))
                return;

            busy = true;
            UpdateBtns();
            string err = null;
            Op op = new Op { Title = "Removendo app do Windows", Step = a.ShownName, Indeterminate = true, AutoClose = true, ShowStats = false, Cancellable = false };
            bool started = ProgressPanel.Go(op, delegate { err = AppxManager.RemovePackage(a, allUsers); }, delegate
            {
                busy = false;
                if (err != null) AppDialog.Info(this, err, "Apps do Windows", Ico.Close, Theme.Red);
                else { Toast(a.ShownName + " removido", ToastKind.Success); LoadAppx(); }
                UpdateBtns();
            });
            if (!started) { busy = false; UpdateBtns(); }
        }
    }
}

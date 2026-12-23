using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    // ===================================================================== GPU
    public class GpuPage : ListPage
    {
        List<GpuRow> items = new List<GpuRow>();
        int filter; FlatBtn btnPref, btnOpen;
        bool loading;
        string chipSig = "";

        public GpuPage() : base("GPU", "Separe jogos, softwares, drivers e Windows — e defina qual GPU cada app deve usar")
        {
            List.ColTitle = "APLICATIVO"; List.ColM1 = ""; List.ColM2 = "ESTADO"; List.ColSize = "VRAM"; List.ColPill = "PREFERÊNCIA";
            btnPref = new FlatBtn("Definir preferência de GPU", 1, Ico.Chip); btnPref.Dropdown = true; btnPref.Click += delegate { PrefMenu(); };
            btnOpen = new FlatBtn("Abrir local", 0, Ico.External); btnOpen.Click += delegate { GpuRow g = Sel(); if (g != null && File.Exists(g.Path)) OpenInExplorer(g.Path); };
            FlatBtn btnVramFix = new FlatBtn("Como reduzir VRAM", 4, Ico.Sparkle);
            btnVramFix.Click += delegate { ShowVramFix(); };
            FlatBtn btnWinGfx = new FlatBtn("Gráficos do Windows", 0, Ico.Sliders);
            btnWinGfx.Tip = "Abre Configurações › Tela › Gráficos do Windows (agendamento de GPU e preferências)";
            btnWinGfx.Click += delegate { try { Process.Start(new ProcessStartInfo("ms-settings:display-advancedgraphics") { UseShellExecute = true }); } catch { } };
            AddBtn(btnPref, true); AddBtn(btnVramFix, false); AddBtn(btnOpen, false); AddBtn(btnWinGfx, true);
            FlatBtn add = new FlatBtn("Adicionar app", 1, Ico.Plus); add.Click += delegate { AddApp(); };
            FlatBtn re = new FlatBtn("", 0, Ico.Refresh); re.Tip = "Atualizar"; re.Click += delegate { Load(); };
            AddHead(re); AddHead(add);
            List.EmptyText = "Nenhum app com preferência de GPU definida ou usando a GPU agora.";
        }
        protected override void OnSearch() { Rebuild(); }
        GpuRow Sel() { return List.Selected != null ? List.Selected.Tag as GpuRow : null; }

        void ShowVramFix()
        {
            GpuRow g = Sel();
            string tip = g != null ? SysInfo.VramOptimize(g.Name, g.Vram) : "";
            if (string.IsNullOrEmpty(tip))
            {
                tip = "Dicas para reduzir consumo alto de VRAM (sem perder desempenho):\n\n" +
                    "• NVIDIA Overlay.exe (2–3+ GB): abra o NVIDIA App › Configurações › Recursos e desligue 'Sobreposição da NVIDIA' ou 'Replay Instantâneo' (Alt+Z).\n" +
                    "• dwm.exe (1+ GB): desligue transparência em Otimização › Interface e reduza apps minimizados.\n" +
                    "• Navegadores / Discord: desative 'Aceleração de Hardware' se estiver com pouca VRAM em jogos.\n" +
                    "• Xbox Game Bar: desligue a gravação em segundo plano em Otimização › Desempenho.";
            }
            if (AppDialog.Ask(this, tip + "\n\nDeseja abrir as Configurações Gráficas do Windows agora?", "Reduzir uso de VRAM", "Abrir Gráficos", "Fechar", false, Ico.Sparkle))
            {
                try { Process.Start(new ProcessStartInfo("ms-settings:display-advancedgraphics") { UseShellExecute = true }); } catch { }
            }
        }
        public override void RefreshTheme() { Rebuild(); base.RefreshTheme(); }

        public void Load()
        {
            if (loading) return;
            loading = true;
            Sub.Text = "Lendo preferências e uso da placa de vídeo...";
            Work.Run(delegate
            {
                List<GpuRow> loaded = new List<GpuRow>();
                try { loaded = SysInfo.Gpu(); } catch (Exception ex) { Crash.Log(ex); }
                if (!Ctx.IsWindows && Program.Demo)
                {
                    loaded = new List<GpuRow> {
                        new GpuRow { Name = "chrome.exe", Path = "C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe", Pref = 2, Vram = 612L << 20, Running = true, Category = "software" },
                        new GpuRow { Name = "javaw.exe", Path = "C:\\Program Files\\Java\\bin\\javaw.exe", Pref = 2, Vram = 3400L << 20, Running = true, Category = "game" },
                        new GpuRow { Name = "dwm.exe", Path = "C:\\Windows\\System32\\dwm.exe", Pref = -1, Vram = 180L << 20, Running = true, Category = "windows" },
                        new GpuRow { Name = "nvcontainer.exe", Path = "C:\\Program Files\\NVIDIA Corporation\\NvContainer\\nvcontainer.exe", Pref = -1, Vram = 40L << 20, Running = true, Category = "driver" },
                    };
                }
                try { BeginInvoke((MethodInvoker)delegate { items = loaded; loading = false; Rebuild(); }); }
                catch { loading = false; }
            });
        }

        static string PrefName(int p) { return p == 2 ? "Alto desempenho" : p == 1 ? "Economia" : p == 0 ? "Windows decide" : "Padrão"; }
        static Color PrefColor(int p) { return p == 2 ? Theme.Green : p == 1 ? Theme.Blue : Theme.Muted; }

        public void Rebuild()
        {
            int hi = items.Count(x => x.Pref == 2), run = items.Count(x => x.Running), closed = items.Count - run;
            int gm = items.Count(x => x.Category == "game"), sw = items.Count(x => x.Category == "software"), dr = items.Count(x => x.Category == "driver"), wn = items.Count(x => x.Category == "windows");
            Sub.Text = run + " abertos (usando GPU)  ·  " + closed + " fechados  ·  " + hi + " em alto desempenho";
            string sig = filter + "|" + items.Count + "," + run + "," + hi + "," + gm + "," + sw + "," + dr + "," + wn;
            if (sig != chipSig)
            {
                chipSig = sig;
                ClearChips();
                Chip("Todos (" + items.Count + ")", filter == 0, delegate { filter = 0; Rebuild(); });
                Chip("Abertos (" + run + ")", filter == 6, delegate { filter = 6; Rebuild(); });
                Chip("Fechados (" + closed + ")", filter == 7, delegate { filter = 7; Rebuild(); });
                Chip("Jogos (" + gm + ")", filter == 1, delegate { filter = 1; Rebuild(); });
                Chip("Softwares (" + sw + ")", filter == 2, delegate { filter = 2; Rebuild(); });
                Chip("Drivers (" + dr + ")", filter == 3, delegate { filter = 3; Rebuild(); });
                Chip("Windows (" + wn + ")", filter == 4, delegate { filter = 4; Rebuild(); });
                Chip("Alto desempenho (" + hi + ")", filter == 5, delegate { filter = 5; Rebuild(); });
                DoLayout();
            }

            string q = Search.Text.Trim().ToLowerInvariant();
            IEnumerable<GpuRow> v = items;
            if (filter == 1) v = v.Where(x => x.Category == "game");
            else if (filter == 2) v = v.Where(x => x.Category == "software");
            else if (filter == 3) v = v.Where(x => x.Category == "driver");
            else if (filter == 4) v = v.Where(x => x.Category == "windows");
            else if (filter == 5) v = v.Where(x => x.Pref == 2);
            else if (filter == 6) v = v.Where(x => x.Running);
            else if (filter == 7) v = v.Where(x => !x.Running);
            if (q != "") v = v.Where(x => (x.Name + " " + x.Path + " " + x.Desc).ToLowerInvariant().Contains(q));

            long sumVram = Math.Max(1, items.Sum(x => x.Vram));
            List<Row> rows = new List<Row>();
            foreach (GpuRow g in v.OrderByDescending(x => x.Running).ThenByDescending(x => x.Vram).ThenBy(x => x.Name))
            {
                GpuRow gr = g;
                Row r = new Row(); r.Title = g.Name;
                string catLabel = SysInfo.CategoryLabel(g.Category);
                r.Sub = catLabel + "  ·  " + (g.Path != "" ? g.Path : (g.Category == "windows" ? "Componente do Windows (System32)" : "caminho indisponível"));
                r.Icon = 3; r.IconPath = g.Path; r.Tag = g;
                r.M2 = g.Running ? (g.Vram >= (512L << 20) ? "VRAM alta" : "Aberto") : "Fechado";
                r.M2Color = g.Running ? (g.Vram >= (512L << 20) ? Theme.Amber : Theme.Green) : Theme.Muted;
                r.SizeText = g.Vram > 0 ? Fmt.Size(g.Vram) : "—";
                r.Pct = g.Vram > 0 ? Math.Min(100.0, 100.0 * g.Vram / sumVram) : -1;
                r.Bar = r.Pct >= 0 ? r.Pct / 100.0 : 0; r.BarColor = g.Vram >= (512L << 20) ? Theme.Amber : Theme.Blue;
                r.Pill = PrefName(g.Pref); r.PillColor = PrefColor(g.Pref); r.StripeColor = g.Pref == 2 ? Theme.Green : Theme.CatColor(g.Category);
                r.DetailFn = delegate { return Build(gr); };
                rows.Add(r);
            }
            List.SetItems(rows, true);
            ShowDetail(); UpdateBtns();
        }

        Detail Build(GpuRow g)
        {
            Detail d = new Detail(); d.Title = g.Name; d.Pill = PrefName(g.Pref); d.PillColor = PrefColor(g.Pref); d.AdviceHead = "COMO ESTÁ";
            if (g.Category == "windows") d.Advice = "Componente do Windows. Recomenda-se deixar no padrão do sistema.";
            else if (g.Pref == 2) d.Advice = "Roda na GPU de alto desempenho (placa dedicada). Ideal para jogos e edição.";
            else if (g.Pref == 1) d.Advice = "Roda na GPU de economia (integrada). Economiza energia e reduz temperatura.";
            else d.Advice = "Sem preferência definida: o Windows escolhe sozinho. Use \"Definir preferência de GPU\" abaixo para forçar Alto desempenho (jogos) ou Economia (apps leves).";
            d.Add("O QUE É E PARA QUE SERVE", g.Desc != "" ? g.Desc : (g.Category == "windows" ? "Processo interno do Windows que usa aceleração gráfica." : (g.Category == "driver" ? "Software ou serviço de driver gráfico." : "")));
            string opt = g.Running ? SysInfo.VramOptimize(g.Name, g.Vram) : "";
            d.Add("ANÁLISE E OTIMIZAÇÃO DE VRAM", opt);
            d.Add("CATEGORIA", SysInfo.CategoryLabel(g.Category) + (g.Running ? "  ·  aberto agora" : "  ·  fechado"));
            d.Add("MEMÓRIA DE VÍDEO AGORA", g.Vram > 0 ? Fmt.Size(g.Vram) + " de VRAM dedicada" : (g.Running ? "sem uso medido" : "app fechado"));
            d.Path = g.Path != "" ? g.Path : (g.Category == "windows" ? "Componente do Windows (caminho protegido pelo sistema)" : "");
            return d;
        }
        void UpdateBtns() { GpuRow g = Sel(); btnPref.Enabled = g != null && g.Path != ""; btnOpen.Enabled = g != null && g.Path != "" && File.Exists(g.Path); }
        protected override void OnSelected() { ShowDetail(); UpdateBtns(); }

        void PrefMenu()
        {
            GpuRow g = Sel(); if (g == null || g.Path == "") return;
            ContextMenuStrip m = Theme.Menu();
            string[] names = new string[] { "Padrão (o Windows decide)", "Economia de energia", "Alto desempenho" };
            int[] vals = new int[] { -1, 1, 2 };
            for (int i = 0; i < 3; i++) { int v = vals[i]; Theme.Item(m, names[i], delegate { Apply(g, v); }); }
            m.Show(btnPref, new Point(0, btnPref.Height));
        }
        void Apply(GpuRow g, int pref)
        {
            string err = SysInfo.SetGpuPref(g.Path, pref);
            if (err != null && Ctx.IsWindows) { AppDialog.Info(this, err, "WinFolderCleaner"); return; }
            g.Pref = pref; Rebuild();
            Toast("Preferência salva para " + g.Name + " (reabra o app para aplicar)");
        }
        void AddApp()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "Escolha o executável (.exe) do jogo ou software";
                d.Filter = "Programas (*.exe)|*.exe";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string err = SysInfo.SetGpuPref(d.FileName, 2);
                if (err != null && Ctx.IsWindows) { AppDialog.Info(this, err, "WinFolderCleaner"); return; }
                Load();
                Info(this, Path.GetFileName(d.FileName) + " adicionado em Alto desempenho.");
            }
        }
    }
}

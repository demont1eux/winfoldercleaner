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
    // ===================================================================== INICIALIZAÇÃO
    public class StartupPage : ListPage
    {
        List<StartupItem> items = new List<StartupItem>();
        int filter; FlatBtn btnToggle, btnRemove, btnOpen;
        HashSet<string> runningNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool loading;

        public StartupPage() : base("Inicialização", "Programas que abrem sozinhos quando o Windows liga")
        {
            List.ColTitle = "PROGRAMA"; List.ColM1 = "TIPO"; List.ColM2 = "FABRICANTE"; List.ColSize = "ESTADO"; List.ColPill = "INICIALIZAÇÃO";
            btnToggle = new FlatBtn("Desativar", 1, Ico.Power); btnToggle.Click += delegate { Toggle(); };
            btnRemove = new FlatBtn("Remover", 2, Ico.Trash); btnRemove.Click += delegate { Remove(); };
            btnOpen = new FlatBtn("Abrir local", 0, Ico.External); btnOpen.Click += delegate { StartupItem s = Sel(); if (s != null && s.Exe != "" && (File.Exists(s.Exe) || Directory.Exists(s.Exe))) OpenInExplorer(s.Exe); };
            AddBtn(btnToggle, true); AddBtn(btnRemove, false); AddBtn(btnOpen, false);
            FlatBtn add = new FlatBtn("Adicionar programa", 1, Ico.Plus); add.Click += delegate { AddProgram(); };
            FlatBtn re = new FlatBtn("", 0, Ico.Refresh); re.Tip = "Atualizar"; re.Click += delegate { Load(); };
            AddHead(re); AddHead(add);
            List.EmptyText = "Nenhum programa de inicialização encontrado.";
        }
        protected override void OnSearch() { Rebuild(); }
        StartupItem Sel() { return List.Selected != null ? List.Selected.Tag as StartupItem : null; }

        public void Load()
        {
            if (loading) return;
            loading = true;
            Sub.Text = "Lendo programas de inicialização...";
            Work.Run(delegate
            {
                List<StartupItem> loaded = new List<StartupItem>();
                try { loaded = SysInfo.Startup(); } catch (Exception ex) { Crash.Log(ex); }
                if (!Ctx.IsWindows && Program.Demo)
                {
                    loaded = new List<StartupItem> {
                        new StartupItem { Name = "Discord", Command = "\"C:\\Users\\voce\\AppData\\Local\\Discord\\Update.exe\"", Source = "Registro (só você)", Exe = "C:\\Users\\voce\\AppData\\Local\\Discord\\Update.exe", Publisher = "Discord Inc.", Enabled = true, Category = "software" },
                        new StartupItem { Name = "Steam", Command = "\"C:\\Program Files (x86)\\Steam\\steam.exe\" -silent", Source = "Registro (só você)", Exe = "C:\\Program Files (x86)\\Steam\\steam.exe", Publisher = "Valve", Enabled = true, Category = "game" },
                        new StartupItem { Name = "NVIDIA App", Command = "\"C:\\Program Files\\NVIDIA Corporation\\NVIDIA app\\CEF\\NVIDIA app.exe\"", Source = "Registro (todos os usuários)", Exe = "C:\\Program Files\\NVIDIA Corporation\\NVIDIA app\\CEF\\NVIDIA app.exe", Publisher = "NVIDIA Corporation", Enabled = false, Category = "driver" },
                    };
                }
                HashSet<string> run = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try { foreach (ProcInfo p in SysInfo.Processes(false)) run.Add(p.Name.ToLowerInvariant()); } catch { }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        items = loaded; runningNames = run; loading = false;
                        Rebuild();
                    });
                }
                catch { loading = false; }
            });
        }

        bool IsRunning(StartupItem s) { string n = Path.GetFileNameWithoutExtension(s.Exe ?? "").ToLowerInvariant(); return n != "" && runningNames.Contains(n); }

        public void Rebuild()
        {
            int en = items.Count(x => x.Enabled);
            int run = items.Count(x => IsRunning(x));
            Sub.Text = items.Count + " programas na inicialização  ·  " + en + " ativados  ·  " + run + " rodando agora";
            ClearChips();
            Chip("Todos (" + items.Count + ")", filter == 0, delegate { filter = 0; Rebuild(); });
            Chip("Ativados (" + en + ")", filter == 1, delegate { filter = 1; Rebuild(); });
            Chip("Desativados (" + (items.Count - en) + ")", filter == 2, delegate { filter = 2; Rebuild(); });
            Chip("Abertos (" + run + ")", filter == 7, delegate { filter = 7; Rebuild(); });
            Chip("Fechados (" + (items.Count - run) + ")", filter == 8, delegate { filter = 8; Rebuild(); });
            Chip("Softwares", filter == 3, delegate { filter = 3; Rebuild(); });
            Chip("Drivers", filter == 4, delegate { filter = 4; Rebuild(); });
            Chip("Jogos", filter == 5, delegate { filter = 5; Rebuild(); });
            Chip("Windows", filter == 6, delegate { filter = 6; Rebuild(); });
            DoLayout();

            string q = Search.Text.Trim().ToLowerInvariant();
            IEnumerable<StartupItem> v = items;
            if (filter == 1) v = v.Where(x => x.Enabled);
            else if (filter == 2) v = v.Where(x => !x.Enabled);
            else if (filter == 3) v = v.Where(x => x.Category == "software");
            else if (filter == 4) v = v.Where(x => x.Category == "driver");
            else if (filter == 5) v = v.Where(x => x.Category == "game");
            else if (filter == 6) v = v.Where(x => x.Category == "windows");
            else if (filter == 7) v = v.Where(x => IsRunning(x));
            else if (filter == 8) v = v.Where(x => !IsRunning(x));
            if (q != "") v = v.Where(x => (x.Name + " " + x.Command + " " + x.Publisher).ToLowerInvariant().Contains(q));

            List<Row> rows = new List<Row>();
            foreach (StartupItem s in v.OrderByDescending(x => IsRunning(x)).ThenByDescending(x => x.Enabled).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                StartupItem it = s;
                Row r = new Row(); r.Title = s.Name; r.Sub = s.Source + (s.Exe != "" ? "  ·  " + Path.GetFileName(s.Exe) : ""); r.Icon = 3; r.IconPath = s.Exe; r.Tag = s;
                r.M1 = SysInfo.CategoryLabel(s.Category); r.M1Sub = "categoria"; r.M1Color = Theme.CatColor(s.Category);
                r.M2 = s.Publisher != "" ? s.Publisher : "—"; r.M2Sub = "fabricante"; r.M2Color = Theme.Muted;
                r.SizeText = IsRunning(s) ? "rodando" : "fechado";
                r.Pill = s.Enabled ? "Ativado" : "Desativado"; r.PillColor = s.Enabled ? Theme.Green : Theme.Muted;
                r.StripeColor = s.Enabled ? Theme.Green : Color.Empty;
                r.DetailFn = delegate { return Build(it); };
                rows.Add(r);
            }
            List.SetItems(rows, true);
            ShowDetail(); UpdateBtns();
        }

        Detail Build(StartupItem s)
        {
            Detail d = new Detail(); d.Title = s.Name; d.Pill = s.Enabled ? "Inicia com o Windows" : "Desativado"; d.PillColor = s.Enabled ? Theme.Green : Theme.Muted;
            d.Advice = s.Enabled
                ? "Abre sozinho quando o Windows liga. Se você não precisa dele logo ao iniciar, desative ou remova da inicialização (o programa continua instalado normalmente)."
                : "Este programa está desativado e não abre mais sozinho com o Windows. Você pode reativar ou remover da lista quando quiser.";
            d.AdviceHead = "DICA";
            d.Add("CATEGORIA", SysInfo.CategoryLabel(s.Category));
            d.Add("FABRICANTE", s.Publisher);
            d.Add("ONDE ESTÁ REGISTRADO", s.Source);
            d.Add("RODANDO AGORA", IsRunning(s) ? "Sim" : "Não");
            d.Add("COMANDO", s.Command);
            return d;
        }
        void UpdateBtns()
        {
            StartupItem s = Sel();
            btnToggle.Enabled = s != null; btnRemove.Enabled = s != null; btnOpen.Enabled = s != null;
            btnToggle.Text = s != null && !s.Enabled ? "Ativar na inicialização" : "Desativar na inicialização"; btnToggle.BtnIcon = s != null && !s.Enabled ? Ico.Check : Ico.Power;
            btnToggle.Style = s != null && !s.Enabled ? 4 : 1; btnToggle.Invalidate();
        }
        protected override void OnSelected() { ShowDetail(); UpdateBtns(); }

        void Toggle()
        {
            StartupItem s = Sel(); if (s == null) return;
            string err = SysInfo.SetStartup(s, !s.Enabled);
            if (err != null) MessageBox.Show(this, err, "WinFolderCleaner", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            if (!Ctx.IsWindows) s.Enabled = !s.Enabled;
            Rebuild();
        }

        void Remove()
        {
            StartupItem s = Sel(); if (s == null) return;
            if (MessageBox.Show(this, "Remover \"" + s.Name + "\" da inicialização do Windows?\n\nIsso apaga apenas o atalho/entrada de inicialização; o programa continua instalado.", "Remover da inicialização", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            string err = SysInfo.RemoveStartup(s);
            if (err != null) { MessageBox.Show(this, err, "WinFolderCleaner", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            items.Remove(s);
            Rebuild();
        }

        void AddProgram()
        {
            using (AddStartupDialog dlg = new AddStartupDialog())
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string name = dlg.NameBox.Text.Trim(), path = dlg.PathBox.Text.Trim().Trim(new[] { '"' });
                if (!File.Exists(path)) { MessageBox.Show(this, "Arquivo não encontrado:\n" + path, "WinFolderCleaner", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                string err = SysInfo.AddStartup(name, path);
                if (err != null) { MessageBox.Show(this, err, "WinFolderCleaner", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                Load();
            }
        }
    }
}

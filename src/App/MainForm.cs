using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    public class MainForm : Form
    {
        readonly Panel nav = new Panel(); readonly ProgressPanel progress = new ProgressPanel();
        readonly FlatBtn[] tabs; readonly ListPage[] pages; readonly bool[] started = new bool[8];
        readonly DateTime[] lastRefresh = new DateTime[8];
        readonly FolderPage folders, scanner; readonly CleanPage clean = new CleanPage(); readonly StartupPage startup = new StartupPage(); readonly GpuPage gpu = new GpuPage(); readonly ProcPage procs = new ProcPage(); readonly PcInfoPage pc = new PcInfoPage(); readonly OptPage opt = new OptPage();
        string[] initial;

        public MainForm(string[] initialRoots, int tab)
        {
            Text = "WinFolderCleaner"; BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.F(9.5f, FontStyle.Regular);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            StartPosition = FormStartPosition.CenterScreen; ClientSize = new Size(Theme.Px(1240), Theme.Px(780)); MinimumSize = new Size(Theme.Px(1110), Theme.Px(620));
            initial = initialRoots;
            folders = new FolderPage(this, false); scanner = new FolderPage(this, true);
            pages = new ListPage[] { folders, scanner, clean, startup, gpu, procs, pc, opt };
            nav.BackColor = Theme.Panel; nav.Dock = DockStyle.Top; nav.Height = Theme.Px(54);
            nav.Paint += delegate(object s, PaintEventArgs pe)
            {
                using (Pen p = new Pen(Theme.Border)) pe.Graphics.DrawLine(p, 0, nav.Height - 1, nav.Width, nav.Height - 1);
            };
            Label logo = new Label(); logo.Text = "WinFolderCleaner"; logo.Font = Theme.F(12f, FontStyle.Bold); logo.ForeColor = Theme.Text; logo.BackColor = Theme.Panel;
            logo.SetBounds(Theme.Px(46), 0, Theme.Px(178), Theme.Px(53)); logo.TextAlign = ContentAlignment.MiddleLeft; nav.Controls.Add(logo);
            PictureBox pic = new PictureBox(); pic.BackColor = Theme.Panel; pic.SizeMode = PictureBoxSizeMode.StretchImage;
            pic.SetBounds(Theme.Px(18), Theme.Px(16), Theme.Px(22), Theme.Px(22));
            try { if (Icon != null) pic.Image = Icon.ToBitmap(); } catch { }
            nav.Controls.Add(pic);
            string[] names = new string[] { "Pastas", "Scanner", "Limpeza", "Inicialização", "GPU", "Processos", "Meu PC", "Otimização" };
            int[] icons = new int[] { Ico.Folder, Ico.Search, Ico.Sparkle, Ico.Power, Ico.Chip, Ico.Activity, Ico.Monitor, Ico.Sparkle };
            tabs = new FlatBtn[names.Length];
            int x = Theme.Px(230);
            for (int i = 0; i < names.Length; i++)
            {
                int k = i; FlatBtn b = new FlatBtn(names[i], 5, icons[i]); b.Height = Theme.Px(40); b.Width = b.Measure(); b.Location = new Point(x, Theme.Px(7)); x += b.Width + Theme.Px(4);
                b.Click += delegate { ShowTab(k); }; tabs[i] = b; nav.Controls.Add(b);
            }
            foreach (ListPage p in pages) { p.Dock = DockStyle.Fill; p.Visible = false; Controls.Add(p); }
            progress.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom; progress.SetBounds(0, 0, ClientSize.Width, ClientSize.Height);
            Controls.Add(progress); // sobre tudo: a tela de andamento cobre a janela inteira
            Controls.Add(nav); // adicionado por último: o painel de navegação é encaixado primeiro (topo)
            HandleCreated += delegate { Theme.DarkTitle(this); };
            Shown += delegate { ShowTab(tab); };
            FormClosing += delegate(object sender, FormClosingEventArgs ev)
            {
                if (ProgressPanel.Working && MessageBox.Show(this, "Ainda há uma operação em andamento. Sair agora pode deixá-la pela metade.\n\nSair mesmo assim?", "WinFolderCleaner", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) ev.Cancel = true;
            };
        }

        public void ShowTab(int i)
        {
            for (int k = 0; k < pages.Length; k++) { pages[k].Visible = k == i; tabs[k].Active = k == i; tabs[k].Invalidate(); }
            pages[i].DoLayout();
            bool first = !started[i];
            started[i] = true;
            bool stale = (DateTime.Now - lastRefresh[i]).TotalSeconds > 10;
            if (first || stale) lastRefresh[i] = DateTime.Now;
            switch (i)
            {
                case 0: if (first) folders.StartScan(initial != null && initial.Length > 0 ? initial : (Scanner.AppDataRoots().Length > 0 ? Scanner.AppDataRoots() : new string[] { Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) }), null, false); break;
                case 1: if (first) scanner.Begin(); break;
                case 2: if (first || stale) clean.Load(); break;
                case 3: if (first || stale) startup.Load(); break;
                case 4: if (first || stale) gpu.Load(); break;
                case 5: if (first) procs.Begin(); else procs.RefreshAsync(); break;
                case 6: if (first) pc.Load(); break;
                case 7: if (first) opt.Load(); break;
            }
        }

        public void OpenFolder(Entry e)
        {
            started[0] = true; ShowTab(0); folders.StartScan(new string[] { e.Path }, e, true);
        }
    }
}

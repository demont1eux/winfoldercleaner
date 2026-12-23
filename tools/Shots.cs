using System.Linq;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using WinFolderCleanerApp;

// Ferramenta de desenvolvimento (não vai no .exe): desenha telas em PNG e mede o custo de pintura da lista.
// Uso (Linux): xvfb-run -a mono out/shots.exe <pasta-de-saida> [bench]
namespace ShotsTool
{
    static class Shots
    {
        static IEnumerable<Control> Flat(Control c) { yield return c; foreach (Control k in c.Controls) foreach (Control z in Flat(k)) yield return z; }
        static List<Row> FakeRows(int n)
        {
            Random r = new Random(3);
            string[] names = { "Steam", "FiveM", "D3DSCache", "NVIDIA", "Hytale", "Programs", "ModrinthApp", "larp-epoch3-frontier", "Discord", "Chrome", "Packages", "Temp", "CrashDumps" };
            Color[] cols = { Theme.Green, Theme.Amber, Theme.Accent, Theme.Red };
            string[] pills = { "Pode apagar", "Revisar", "Em uso", "Não mexa" };
            List<Row> rows = new List<Row>();
            for (int i = 0; i < n; i++)
            {
                int k = r.Next(4); long sz = (long)(r.NextDouble() * r.NextDouble() * 12e9);
                rows.Add(new Row { Title = names[i % names.Length] + (i >= names.Length ? " " + i : ""), Sub = @"C:\Users\ana\AppData\Local\" + names[i % names.Length], Icon = 0, IconPath = "",
                    M1 = Fmt.Num(r.Next(10, 20000)) + " arq.", M1Sub = "mod. ontem", M2 = (r.NextDouble() * 20).ToString("0.0") + "%", SizeText = Fmt.Size(sz), Bar = r.NextDouble(), BarColor = cols[k], Pill = pills[k], PillColor = cols[k], Checkable = i % 3 == 0, Tag = i });
            }
            return rows;
        }

        static readonly MethodInfo OnPaintM = typeof(Control).GetMethod("OnPaint", BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly MethodInfo OnPaintBgM = typeof(Control).GetMethod("OnPaintBackground", BindingFlags.NonPublic | BindingFlags.Instance);

        // pinta o controle e os filhos visíveis chamando OnPaint direto (o DrawToBitmap do Mono não pinta controles próprios)
        public static void PaintTree(Control c, Graphics g)
        {
            if (!c.Visible || c.Width <= 0 || c.Height <= 0) return;
            GraphicsState st = g.Save();
            g.SetClip(new Rectangle(0, 0, c.Width, c.Height), System.Drawing.Drawing2D.CombineMode.Intersect);
            try
            {
                PaintEventArgs pe = new PaintEventArgs(g, new Rectangle(0, 0, c.Width, c.Height));
                if (!(c is Form)) { using (SolidBrush b = new SolidBrush(c.BackColor)) g.FillRectangle(b, 0, 0, c.Width, c.Height); }
                OnPaintM.Invoke(c, new object[] { pe });
            }
            catch (TargetInvocationException ex) { Console.WriteLine("  ! " + c.GetType().Name + ": " + ex.InnerException.Message); }
            catch { }
            for (int i = c.Controls.Count - 1; i >= 0; i--)
            {
                Control ch = c.Controls[i];
                if (!ch.Visible) continue;
                GraphicsState s2 = g.Save();
                g.TranslateTransform(ch.Left, ch.Top);
                PaintTree(ch, g);
                g.Restore(s2);
            }
            g.Restore(st);
        }

        public static void Snap(Control c, string path)
        {
            using (Bitmap b = new Bitmap(c.Width, c.Height))
            using (Graphics g = Graphics.FromImage(b))
            {
                PaintTree(c, g);
                b.Save(path, ImageFormat.Png);
            }
        }

        [STAThread]
        static int Main(string[] a)
        {
            string outDir = a.Length > 0 ? a[0] : "shots"; Directory.CreateDirectory(outDir);
            bool bench = a.Length > 1 && a[1] == "bench";
            Application.EnableVisualStyles();
            Form f = new Form(); f.ClientSize = new Size(1100, 720); f.BackColor = Theme.Bg; f.StartPosition = FormStartPosition.Manual; f.Location = new Point(0, 0);
            RowList list = new RowList(); list.ColTitle = "PASTA / ARQUIVO"; list.ColM1 = "ITENS"; list.ColM2 = "% DO TOTAL"; list.ColSize = "TAMANHO"; list.ColPill = "STATUS";
            list.SetBounds(20, 20, 1060, 680); f.Controls.Add(list);
            f.Show(); Application.DoEvents();
            list.SetItems(FakeRows(800), false);
            FieldInfo top = typeof(RowList).GetField("top", BindingFlags.NonPublic | BindingFlags.Instance);
            Bitmap bmp = new Bitmap(f.ClientSize.Width, f.ClientSize.Height);
            if (bench)
            {
                for (int i = 0; i < 5; i++) { using (Graphics gg = Graphics.FromImage(bmp)) PaintTree(f, gg); }
                Stopwatch sw = Stopwatch.StartNew(); int frames = 60;
                for (int i = 0; i < frames; i++) { top.SetValue(list, i * 17); using (Graphics gg = Graphics.FromImage(bmp)) PaintTree(f, gg); }
                sw.Stop();
                Console.WriteLine("RowList: " + (sw.Elapsed.TotalMilliseconds / frames).ToString("0.0") + " ms por quadro (" + frames + " quadros, 800 linhas)");
                return 0;
            }
            if (a.Length > 1 && a[1] == "app")
            {
                // janela inteira, com todas as abas criadas (sem dados reais: o que depende do Windows fica vazio)
                f.Dispose();
                MainForm mf = new MainForm(new string[0], 12);
                mf.StartPosition = FormStartPosition.Manual; mf.Location = new Point(0, 0); mf.Show(); Application.DoEvents();
                for (int i = 0; i < 25; i++) { System.Threading.Thread.Sleep(120); Application.DoEvents(); }
                Snap(mf, Path.Combine(outDir, "app.png"));
                // simula cliques da aba Armazenamento (por reflexão: os controles são privados)
                foreach (Control pg in mf.Controls.Cast<Control>().SelectMany(c => Flat(c)))
                {
                    if (pg.GetType().Name != "StorageMapPage") continue;
                    Func<string, object> fld = delegate(string n) { return pg.GetType().GetField(n, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(pg); };
                    Action<object, string, int> change = delegate(object strip, string ev, int idx)
                    {
                        strip.GetType().GetField("Active").SetValue(strip, idx);
                        Delegate d = (Delegate)strip.GetType().GetField(ev, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(strip);
                        if (d != null) d.DynamicInvoke(idx);
                    };
                    object tabs = fld("tabs"), summary = fld("summary");
                    object mode = summary.GetType().GetField("Mode").GetValue(summary);
                    change(mode, "Changed", 1); Application.DoEvents();
                    change(tabs, "Changed", 1); Application.DoEvents();
                    Snap(mf, Path.Combine(outDir, "app-maiores.png"));
                    change(tabs, "Changed", 2); Application.DoEvents(); System.Threading.Thread.Sleep(300); Application.DoEvents();
                    Snap(mf, Path.Combine(outDir, "app-mapa.png"));
                }
                mf.ShowTab(15); for (int i = 0; i < 20; i++) { System.Threading.Thread.Sleep(120); Application.DoEvents(); }
                Snap(mf, Path.Combine(outDir, "app-inicio.png"));
                Console.WriteLine("app ok " + mf.ClientSize);
                return 0;
            }
            top.SetValue(list, 0);
            using (Graphics gg = Graphics.FromImage(bmp)) PaintTree(f, gg); bmp.Save(Path.Combine(outDir, "lista.png"), ImageFormat.Png);
            Console.WriteLine("ok");
            return 0;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    static class Program
    {
        public static bool Demo;
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [STAThread]
        static void Main(string[] args)
        {
            Crash.Install(); // nenhum erro fecha o programa calado: vai para o erro.log e aparece na tela
            if (Ctx.IsWindows) { try { SetProcessDPIAware(); } catch { } }
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Theme.S = Math.Max(1f, g.DpiX / 96f); } catch { }
            int tab = 0; List<string> roots = new List<string>();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--demo") Demo = true;
                else if (args[i] == "--tab" && i + 1 < args.Length) { int.TryParse(args[++i], out tab); }
                else if (Directory.Exists(args[i])) roots.Add(args[i]);
            }
            Application.Run(new MainForm(roots.ToArray(), Math.Max(0, Math.Min(10, tab))));
        }
    }
}

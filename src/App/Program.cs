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
            if (Array.IndexOf(args, "--hud") >= 0)
            {
                // HUD independente: processo próprio (sem janela principal), com ícone na bandeja e atalho global
                if (Ctx.IsWindows) { try { SetProcessDPIAware(); } catch { } }
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Theme.S = Math.Max(1f, g.DpiX / 96f); } catch { }
                HudHost.Run();
                return;
            }
            bool createdNew;
            using (System.Threading.Mutex mutex = new System.Threading.Mutex(true, "WinFolderCleaner_SingleInstance_Mutex", out createdNew))
            {
                if (Ctx.IsWindows) { try { SetProcessDPIAware(); } catch { } }
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Theme.S = Math.Max(1f, g.DpiX / 96f); } catch { }
                if (!createdNew)
                {
                    AppDialog.Info(null, "O WinFolderCleaner já está em execução em outra janela.", "WinFolderCleaner");
                    return;
                }
                AppPrefs.Load();
                Lang.Load();
                int tab = -1; bool minimized = false; List<string> roots = new List<string>();
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "--demo") Demo = true;
                    else if (args[i] == "--minimized") minimized = true;
                    else if (args[i] == "--tab" && i + 1 < args.Length) { int.TryParse(args[++i], out tab); }
                    else if (Directory.Exists(args[i])) roots.Add(args[i]);
                }
                if (tab < 0) tab = roots.Count > 0 ? 0 : AppPrefs.StartTab;
                var form = new MainForm(roots.ToArray(), Math.Max(0, Math.Min(17, tab)));
                if (minimized) form.WindowState = FormWindowState.Minimized;
                Application.Run(form);
            }
        }
    }
}

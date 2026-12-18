using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace WinFolderCleanerApp
{
    // Versão do Windows em uso e sinais de que o sistema foi modificado (AtlasOS, debloat, etc.).
    // O ProductName do registro diz "Windows 10" mesmo no Windows 11; o que vale é o número da compilação (>= 22000 = Windows 11).
    public class WinInfo
    {
        public int Build;
        public string Display = "Windows";            // ex.: "Windows 11 23H2 (compilação 22631)"
        public List<string> ModHints = new List<string>();   // evidências de Windows modificado (vazio = nenhuma encontrada)

        public bool IsWin11 { get { return Build >= 22000; } }
        public bool IsWin10 { get { return Build >= 10240 && Build < 22000; } }
        public bool LooksModified { get { return ModHints.Count > 0; } }
        public int Major { get { return IsWin11 ? 11 : (IsWin10 ? 10 : 0); } }

        public static WinInfo FromBuild(int build)
        {
            WinInfo w = new WinInfo(); w.Build = build;
            w.Display = (w.IsWin11 ? "Windows 11" : (w.IsWin10 ? "Windows 10" : "Windows")) + (build > 0 ? " (compilação " + build + ")" : "");
            return w;
        }

        static WinInfo cached;
        public static WinInfo Current()
        {
            if (cached == null) cached = Detect();
            return cached;
        }
        // só para testes
        public static void Override(WinInfo w) { cached = w; }

        static WinInfo Detect()
        {
            int build = 0; string dv = "";
            if (Ctx.IsWindows)
            {
                try
                {
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                    {
                        if (k != null)
                        {
                            int.TryParse(Convert.ToString(k.GetValue("CurrentBuildNumber") ?? k.GetValue("CurrentBuild") ?? "0"), out build);
                            dv = Convert.ToString(k.GetValue("DisplayVersion") ?? k.GetValue("ReleaseId") ?? "");
                        }
                    }
                }
                catch { }
                if (build == 0) build = Environment.OSVersion.Version.Build;
            }
            WinInfo w = FromBuild(build);
            if (dv != "" && build > 0) w.Display = (w.IsWin11 ? "Windows 11 " : (w.IsWin10 ? "Windows 10 " : "Windows ")) + dv + " (compilação " + build + ")";
            if (Ctx.IsWindows) w.ModHints = DetectMods();
            return w;
        }

        // Heurística: só afirma o que encontrou. Não existe um "selo" oficial de Windows modificado.
        static List<string> DetectMods()
        {
            List<string> h = new List<string>();
            try
            {
                string win = Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows";
                if (Directory.Exists(Path.Combine(win, "AtlasModules"))) h.Add("pasta AtlasModules (AtlasOS)");
                if (Directory.Exists(Path.Combine(win, "AtlasDesktop"))) h.Add("pasta AtlasDesktop (AtlasOS)");
                if (Directory.Exists(Path.Combine(win, "ReviOS"))) h.Add("pasta ReviOS");
            }
            catch { }
            try { if (PolicyDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware") == 1) h.Add("Microsoft Defender desligado por política"); } catch { }
            try { if (PolicyDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests") == 0) h.Add("Widgets bloqueados por política"); } catch { }
            return h;
        }

        static int? PolicyDword(RegistryKey root, string sub, string name)
        {
            using (RegistryKey k = root.OpenSubKey(sub))
            {
                object o = k == null ? null : k.GetValue(name);
                return o is int ? (int?)(int)o : null;
            }
        }

        // --------------------------------------------------------------- Widgets / Notícias
        // Em Windows modificado o botão "Widgets" fica cinza com "Algumas configurações são gerenciadas pela organização".
        // Isso vem de políticas em HKLM, que o ajuste de usuário (TaskbarDa) não consegue vencer.
        public class Blocker { public string Where, Name, Reason; }

        // regra pura (testável): dado o valor lido, diz se bloqueia
        public static bool IsBlocking(string name, int value)
        {
            if (name == "AllowNewsAndInterests") return value == 0;
            if (name == "EnableFeeds") return value == 0;
            if (name == "value") return value == 0;          // PolicyManager\...\AllowNewsAndInterests\value
            return false;
        }

        public static List<Blocker> WidgetBlockers()
        {
            List<Blocker> r = new List<Blocker>();
            if (!Ctx.IsWindows) return r;
            Check(r, Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", "Política \"Widgets\" (Dsh) desligada");
            Check(r, Registry.LocalMachine, @"SOFTWARE\Microsoft\PolicyManager\default\NewsAndInterests\AllowNewsAndInterests", "value", "PolicyManager: Notícias e Interesses desligado");
            Check(r, Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Feeds", "EnableFeeds", "Política \"Windows Feeds\" desligada");
            Check(r, Registry.CurrentUser, @"SOFTWARE\Policies\Microsoft\Windows\Windows Feeds", "EnableFeeds", "Política de usuário \"Windows Feeds\" desligada");
            return r;
        }

        static void Check(List<Blocker> r, RegistryKey root, string sub, string name, string reason)
        {
            try
            {
                int? v = PolicyDword(root, sub, name);
                if (v.HasValue && IsBlocking(name, v.Value)) r.Add(new Blocker { Where = (root == Registry.LocalMachine ? "HKLM\\" : "HKCU\\") + sub, Name = name, Reason = reason });
            }
            catch { }
        }

        // O Widgets do Windows 11 também precisa do WebView2 (Edge). Sem ele a tela de widgets abre em branco.
        public static bool WebView2Installed()
        {
            if (!Ctx.IsWindows) return false;
            string[] keys = { @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}", @"SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}" };
            foreach (string s in keys)
                try { using (RegistryKey k = Registry.LocalMachine.OpenSubKey(s)) if (k != null && Convert.ToString(k.GetValue("pv") ?? "") != "") return true; } catch { }
            return false;
        }
    }
}

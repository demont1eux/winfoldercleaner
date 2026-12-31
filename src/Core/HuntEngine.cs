using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace WinFolderCleanerApp
{
    public class HuntTarget
    {
        public IntPtr WindowHandle;
        public Rectangle WindowBounds;
        public string WindowTitle = "";
        public string ClassName = "";
        public int Pid;
        public string ProcessName = "";
        public string ExePath = "";
        public string FolderPath = "";
        public string ShortcutPath = "";
        public bool IsBlocked;
        public string BlockedReason = "";
        public bool IsTrayOrTaskbar;
        public InstalledProgram MatchedProgram;
        public StartupItem MatchedStartup;
    }

    // Motor do Modo Caça (Fase 5): identifica janela/processo sob o cursor via WindowFromPoint
    // ou a partir de um atalho .lnk/.exe arrastado. Bloqueia processos do Windows e o próprio app.
    // Ícones da bandeja do Windows 10/11 não são lidos por injeção; quando apontado à barra/bandeja,
    // informa a limitação e oferece atalho para Processos/Inicialização.
    public static class HuntEngine
    {
        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int X, Y; }

        delegate bool EnumChildProc(IntPtr hwnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT pt);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT lpRect);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr hwndParent, EnumChildProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder buf, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder buf, int max);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder buf, ref int size);

        const uint GA_ROOT = 2;
        const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        static readonly HashSet<string> BlockedProcNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "system", "idle", "registry", "smss", "csrss", "wininit", "services", "lsass", "svchost",
            "dwm", "explorer", "sihost", "ctfmon", "taskhostw", "winlogon", "fontdrvhost", "audiodg",
            "msmpeng", "nissrv", "securityhealthservice", "applicationframehost", "searchhost",
            "startmenuexperiencehost", "shellexperiencehost", "textinputhost", "runtimebroker"
        };

        public static bool IsTrayOrTaskbarClass(string className)
        {
            if (string.IsNullOrWhiteSpace(className)) return false;
            string c = className.Trim();
            return c.Equals("Shell_TrayWnd", StringComparison.OrdinalIgnoreCase) ||
                   c.Equals("Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase) ||
                   c.Equals("NotifyIconOverflowWindow", StringComparison.OrdinalIgnoreCase) ||
                   c.Equals("TopLevelWindowForOverflowXamlIsland", StringComparison.OrdinalIgnoreCase) ||
                   c.Equals("TrayNotifyWnd", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsBlockedTarget(int pid, int selfPid, string processName, string exePath, out string reason)
        {
            reason = "";
            if (pid > 0 && pid == selfPid)
            {
                reason = "Este é o próprio WinFolderCleaner.";
                return true;
            }
            if (pid >= 0 && pid <= 4)
            {
                reason = "Processo núcleo do sistema operacional Windows.";
                return true;
            }
            string pn = (processName ?? "").Trim();
            if (pn.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) pn = pn.Substring(0, pn.Length - 4);
            if (BlockedProcNames.Contains(pn))
            {
                reason = "Processo essencial do Windows (" + processName + ").";
                return true;
            }
            string ep = (exePath ?? "").Replace('/', '\\').ToLowerInvariant();
            if (ep.Contains(@"\windows\system32\") || ep.Contains(@"\windows\syswow64\"))
            {
                reason = "Executável localizado em pasta protegida do Windows.";
                return true;
            }
            if (SysInfo.ClassifyApp(processName, exePath) == "windows")
            {
                reason = "Identificado como componente do Windows.";
                return true;
            }
            return false;
        }

        public static HuntTarget InspectPoint(Point screenPt, IList<InstalledProgram> installed)
        {
            HuntTarget t = new HuntTarget();
            if (!Ctx.IsWindows) return t;

            POINT p; p.X = screenPt.X; p.Y = screenPt.Y;
            IntPtr hwnd = WindowFromPoint(p);
            if (hwnd == IntPtr.Zero) return t;

            IntPtr root = GetAncestor(hwnd, GA_ROOT);
            if (root == IntPtr.Zero) root = hwnd;

            t.WindowHandle = root;
            RECT rc;
            if (GetWindowRect(root, out rc) && rc.Right > rc.Left && rc.Bottom > rc.Top)
                t.WindowBounds = new Rectangle(rc.Left, rc.Top, rc.Right - rc.Left, rc.Bottom - rc.Top);
            t.ClassName = WinClass(hwnd);
            string rootClass = WinClass(root);
            t.WindowTitle = WinText(root);

            if (IsTrayOrTaskbarClass(t.ClassName) || IsTrayOrTaskbarClass(rootClass))
            {
                t.IsTrayOrTaskbar = true;
                t.IsBlocked = true;
                t.BlockedReason = "No Windows 10/11, os ícones da bandeja ficam dentro da barra de tarefas (explorer.exe). Use Processos em segundo plano ou Inicialização para gerenciá-los com segurança.";
                return t;
            }

            uint pidRaw;
            GetWindowThreadProcessId(root, out pidRaw);
            int pid = unchecked((int)pidRaw);

            // Apps UWP/Store usam ApplicationFrameHost; o PID real está na CoreWindow filha
            string procName = SafeProcName(pid);
            if (procName.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
            {
                int realPid = FindCoreWindowPid(root, pid);
                if (realPid > 0) pid = realPid;
            }

            PopulateFromPid(t, pid, installed);
            return t;
        }

        public static HuntTarget InspectFileOrShortcut(string filePath, IList<InstalledProgram> installed)
        {
            HuntTarget t = new HuntTarget();
            if (string.IsNullOrWhiteSpace(filePath)) return t;

            string target = filePath.Trim();
            if (target.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                t.ShortcutPath = target;
                string resolved = ShellLink.ResolveTarget(target);
                if (resolved != "") target = resolved;
            }

            t.ExePath = target;
            t.ProcessName = Path.GetFileNameWithoutExtension(target);
            try { if (File.Exists(target)) t.FolderPath = Path.GetDirectoryName(target); } catch { }

            int selfPid = Process.GetCurrentProcess().Id;
            string reason;
            t.IsBlocked = IsBlockedTarget(-1, selfPid, t.ProcessName, t.ExePath, out reason);
            t.BlockedReason = reason;

            MatchProgramAndStartup(t, installed);
            return t;
        }

        static void PopulateFromPid(HuntTarget t, int pid, IList<InstalledProgram> installed)
        {
            t.Pid = pid;
            t.ProcessName = SafeProcName(pid);
            t.ExePath = QueryExePath(pid);
            try { if (!string.IsNullOrEmpty(t.ExePath)) t.FolderPath = Path.GetDirectoryName(t.ExePath); } catch { }

            int selfPid = Process.GetCurrentProcess().Id;
            string reason;
            t.IsBlocked = IsBlockedTarget(pid, selfPid, t.ProcessName, t.ExePath, out reason);
            t.BlockedReason = reason;

            MatchProgramAndStartup(t, installed);
        }

        static void MatchProgramAndStartup(HuntTarget t, IList<InstalledProgram> installed)
        {
            string exeLow = (t.ExePath ?? "").Replace('/', '\\').Trim().ToLowerInvariant();
            if (exeLow == "") return;

            if (installed != null)
            {
                foreach (InstalledProgram p in installed)
                {
                    if (p == null) continue;
                    string loc = (p.EffectiveFolder ?? "").Replace('/', '\\').TrimEnd('\\').ToLowerInvariant();
                    if (loc.Length >= 4 && exeLow.StartsWith(loc + "\\"))
                    {
                        t.MatchedProgram = p;
                        break;
                    }
                    if (!string.IsNullOrEmpty(p.DisplayIcon))
                    {
                        string ip; int ii;
                        if (UninstallRegistry.ParseDisplayIcon(p.DisplayIcon, out ip, out ii) &&
                            ip.Replace('/', '\\').Trim().Equals(exeLow, StringComparison.OrdinalIgnoreCase))
                        {
                            t.MatchedProgram = p;
                            break;
                        }
                    }
                }
            }

            try
            {
                foreach (StartupItem s in SysInfo.Startup())
                {
                    if (string.IsNullOrEmpty(s.Exe)) continue;
                    if (s.Exe.Replace('/', '\\').Trim().Equals(exeLow, StringComparison.OrdinalIgnoreCase))
                    {
                        t.MatchedStartup = s;
                        break;
                    }
                }
            }
            catch { }
        }

        static int FindCoreWindowPid(IntPtr root, int hostPid)
        {
            int found = 0;
            EnumChildWindows(root, delegate(IntPtr ch, IntPtr lp)
            {
                uint cpid;
                GetWindowThreadProcessId(ch, out cpid);
                if (cpid != 0 && unchecked((int)cpid) != hostPid)
                {
                    string cls = WinClass(ch);
                    if (cls.Equals("Windows.UI.Core.CoreWindow", StringComparison.OrdinalIgnoreCase))
                    {
                        found = unchecked((int)cpid);
                        return false;
                    }
                }
                return true;
            }, IntPtr.Zero);
            return found;
        }

        static string WinClass(IntPtr h)
        {
            StringBuilder sb = new StringBuilder(256);
            try { GetClassName(h, sb, sb.Capacity); } catch { }
            return sb.ToString();
        }

        static string WinText(IntPtr h)
        {
            StringBuilder sb = new StringBuilder(512);
            try { GetWindowText(h, sb, sb.Capacity); } catch { }
            return sb.ToString();
        }

        static string SafeProcName(int pid)
        {
            if (pid <= 0) return "";
            try { using (Process p = Process.GetProcessById(pid)) return p.ProcessName; }
            catch { return ""; }
        }

        static string QueryExePath(int pid)
        {
            if (pid <= 4) return "";
            IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return "";
            try
            {
                StringBuilder sb = new StringBuilder(1024);
                int sz = sb.Capacity;
                if (QueryFullProcessImageName(h, 0, sb, ref sz) && sz > 0) return sb.ToString();
                return "";
            }
            catch { return ""; }
            finally { CloseHandle(h); }
        }
    }
}

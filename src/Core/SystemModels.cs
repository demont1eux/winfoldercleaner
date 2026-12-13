using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace WinFolderCleanerApp
{
    public class InstalledApp { public string Name = "", Location = "", Publisher = "", Norm = ""; }
    public class ProcLite { public string Name = "", Path = "", Norm = ""; }
    public class RunInfo { public string Path = "", Exe = ""; public DateTime Last; public int Count; }

    public class Ctx
    {
        public static readonly bool IsWindows = Environment.OSVersion.Platform == PlatformID.Win32NT;
        public string Win = "", Pf = "", Pf86 = "";
        public List<ProcLite> Procs = new List<ProcLite>();
        public List<InstalledApp> Apps = new List<InstalledApp>();
        public List<RunInfo> Runs = new List<RunInfo>();
        static readonly HashSet<string> Generic = new HashSet<string>(new string[] { "microsoft", "google", "programs", "packages", "temp", "local", "roaming", "cache", "data", "common", "apple", "windows", "system", "app", "apps", "updater", "update", "launcher", "client", "service", "services", "setup", "installer" });

        public static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder();
            foreach (char ch in s.ToLowerInvariant()) if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            return sb.ToString();
        }

        public static Ctx Build()
        {
            Ctx c = new Ctx();
            try { c.Win = Environment.GetEnvironmentVariable("SystemRoot") ?? ""; c.Pf = Environment.GetEnvironmentVariable("ProgramFiles") ?? ""; c.Pf86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)") ?? ""; } catch { }
            try { foreach (ProcInfo p in SysInfo.Processes(false)) c.Procs.Add(new ProcLite { Name = p.Name, Path = (p.Path ?? "").ToLowerInvariant(), Norm = Norm(p.Name) }); } catch { }
            try { c.Apps = SysInfo.Installed(); } catch { }
            try { c.Runs = SysInfo.UserAssist(); } catch { }
            return c;
        }

        public InstalledApp FindInstalled(Entry e, Known k)
        {
            string nf = Norm(e.Name), nk = k != null ? Norm(k.App) : "";
            string pl = e.Path.ToLowerInvariant().TrimEnd(new[] { '\\' });
            foreach (InstalledApp a in Apps)
            {
                if (a.Location != "" && (a.Location.ToLowerInvariant().TrimEnd(new[] { '\\' }) == pl || a.Location.ToLowerInvariant().StartsWith(pl + "\\"))) return a;
                if (a.Norm.Length < 4) continue;
                if (nf.Length >= 4 && !Generic.Contains(nf) && (a.Norm == nf || (nf.Length >= 5 && a.Norm.Contains(nf)) || (a.Norm.Length >= 6 && nf.Contains(a.Norm)))) return a;
                if (nk.Length >= 4 && !Generic.Contains(nk) && (a.Norm == nk || (nk.Length >= 5 && a.Norm.Contains(nk)))) return a;
            }
            return null;
        }

        public string FindRunning(Entry e, Known k)
        {
            string nf = Norm(e.Name), nk = k != null ? Norm(k.App) : "";
            if (Generic.Contains(nf)) nf = "";
            if (Generic.Contains(nk)) nk = "";
            string pl = e.Path.ToLowerInvariant().TrimEnd(new[] { '\\' }) + "\\";
            foreach (ProcLite p in Procs)
            {
                if (p.Path != "" && p.Path.StartsWith(pl)) return p.Name;
                if (p.Norm.Length < 4) continue;
                if ((nf.Length >= 4 && (p.Norm == nf || (nf.Length >= 5 && p.Norm.Contains(nf)) || (p.Norm.Length >= 6 && nf.Contains(p.Norm)))) ||
                    (nk.Length >= 4 && (p.Norm == nk || (nk.Length >= 5 && p.Norm.Contains(nk))))) return p.Name;
            }
            return "";
        }

        public RunInfo FindRun(Entry e, Known k, InstalledApp ia)
        {
            string nf = Norm(e.Name), nk = k != null ? Norm(k.App) : "";
            if (Generic.Contains(nf)) nf = "";
            if (Generic.Contains(nk)) nk = "";
            string pl = e.Path.ToLowerInvariant().TrimEnd(new[] { '\\' }) + "\\";
            string loc = ia != null && ia.Location != "" ? ia.Location.ToLowerInvariant().TrimEnd(new[] { '\\' }) + "\\" : "";
            RunInfo best = null;
            foreach (RunInfo r in Runs)
            {
                bool hit = r.Path.StartsWith(pl) || (loc != "" && r.Path.StartsWith(loc));
                if (!hit)
                {
                    string ne = Norm(System.IO.Path.GetFileNameWithoutExtension(r.Exe));
                    hit = ne.Length >= 4 && ((nf.Length >= 4 && (ne == nf || (nf.Length >= 5 && ne.Contains(nf)))) || (nk.Length >= 4 && (ne == nk || (nk.Length >= 5 && ne.Contains(nk)))));
                }
                if (hit && (best == null || r.Last > best.Last)) best = r;
            }
            return best;
        }
    }

    public class ProcInfo
    {
        public int Pid; public string Name = "", Path = "", Category = "software", Desc = "";
        public long Mem; public double Cpu; public DateTime? Start; public bool HasWindow, Essential; public int Count = 1;
    }

    public class StartupItem
    {
        public string Name = "", Command = "", Source = "", Exe = "", Publisher = "", Key = "", Category = "software";
        public bool Enabled = true, CanToggle = true;
    }

    public class GpuRow
    {
        public string Path = "", Name = "", Category = "software", Desc = ""; public int Pref = -1; public long Vram; public int Pid; public bool Running;
    }
}

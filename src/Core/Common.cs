using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace WinFolderCleanerApp
{
    public enum Bucket { Useless = 0, Review = 1, InUse = 2, Keep = 3 }
    public enum Profile { Generic, AppData, System }

    public static class Fmt
    {
        static readonly CultureInfo pt = Make();
        static CultureInfo Make() { try { return CultureInfo.GetCultureInfo("pt-BR"); } catch { return CultureInfo.InvariantCulture; } }
        public static string Pct(double v) { return v.ToString(v >= 10 ? "0" : "0.0", pt) + "%"; }
        public static string Num(long n) { return n.ToString("N0", pt); }
        public static string Mbps(double v) { return v.ToString(v >= 100 ? "0" : "0.0", pt) + " Mbps"; }
        public static string Size(long b)
        {
            double v = b;
            if (v >= 1073741824) return (v / 1073741824).ToString(v >= 10 * 1073741824.0 ? "0" : "0.0", pt) + " GB";
            if (v >= 1048576) return (v / 1048576).ToString(v >= 100 * 1048576.0 ? "0" : "0.0", pt) + " MB";
            if (v >= 1024) return (v / 1024).ToString("0", pt) + " KB";
            return b + " B";
        }
        public static string Ago(int? d)
        {
            if (!d.HasValue) return "—";
            int n = d.Value;
            if (n == 0) return "hoje";
            if (n == 1) return "ontem";
            if (n < 30) return "há " + n + " dias";
            if (n < 365) return "há " + (n / 30) + (n / 30 == 1 ? " mês" : " meses");
            double y = n / 365.0;
            return "há " + y.ToString("0.#", pt) + (y < 1.95 ? " ano" : " anos");
        }
        public static string Dur(TimeSpan t)
        {
            if (t.TotalMinutes < 1) return "agora";
            if (t.TotalHours < 1) return (int)t.TotalMinutes + " min";
            if (t.TotalDays < 1) return (int)t.TotalHours + " h";
            return (int)t.TotalDays + " d";
        }
    }

    public class SafeSet<T>
    {
        readonly HashSet<T> s = new HashSet<T>();
        public bool Add(T x) { lock (s) return s.Add(x); }
        public bool Remove(T x) { lock (s) return s.Remove(x); }
        public bool Contains(T x) { lock (s) return s.Contains(x); }
        public void Clear() { lock (s) s.Clear(); }
        public int Count { get { lock (s) return s.Count; } }
        public List<T> ToList() { lock (s) return s.ToList(); }
    }

    public class Part { public string Name = "", Path = "", Kind = "", Note = ""; public long Size; public int Files; public int? Days; public bool IsDir; }
    public class CacheDir { public string Path = ""; public long Size; }

    public class Entry
    {
        public string Name = "", Path = "", Base = "";
        public bool IsDir, IsJunction, Done, Protected, AccessError, IsCache, Regen, Matched, Taught;
        public Profile Prof = Profile.Generic;
        public long Size, CacheBytes, RegenBytes, UserBytes; public int Files, Folders;
        public DateTime? LastAny, NcWrite, AppLastRun;
        public int? Days, UseDays;
        public string UseSrc = "";
        public string App = "", Desc = "", Source = "", Kind = "", Risk = "", Running = "", Advice = "", KbKey = "", UsedBy = "";
        public string InstalledState = "", InstalledName = "", Owner = "";
        public Bucket Bucket; public string Recommendation = "", Confidence = "";
        public List<string> Reasons = new List<string>();
        public List<Part> Parts = new List<Part>();
        public List<CacheDir> CacheDirs = new List<CacheDir>();
        public bool Measured;      // a medição terminou (sem isso, "0 arquivos" não significa "vazia")
        public int SkippedLinks;   // atalhos/junções/arquivos de nuvem que a medição não seguiu
        // "Vazia" só vale quando a pasta foi lida por inteiro: sem acesso negado e sem itens que a medição pulou.
        public bool VerifiedEmpty { get { return IsDir && !IsJunction && Measured && Files == 0 && !AccessError && SkippedLinks == 0; } }
        public bool LooksEmptyButUnverified { get { return IsDir && !IsJunction && Measured && Files == 0 && !VerifiedEmpty; } }
        public bool UserProtected, ProtectedInside;   // protegido por você (lista Protegidos)
        public bool Untouchable { get { return Protected || UserProtected || ProtectedInside; } }
        // caches de dentro que podem ser limpos (sem os protegidos)
        public List<CacheDir> CleanDirs { get { return CacheDirs.Where(c => !Protect.Blocks(c.Path)).ToList(); } }
        public long CleanBytes { get { long s = 0; foreach (CacheDir c in CacheDirs) if (!Protect.Blocks(c.Path)) s += c.Size; return s; } }
        public bool CanClean { get { return IsDir && !Protected && !UserProtected && !IsCache && CacheDirs.Count > 0 && CleanBytes >= 20L * 1048576; } }
        public int Idle { get { return UseDays ?? Days ?? -1; } }
    }

    public class ScanJob
    {
        public string[] Roots; public Entry Parent; public Profile Profile;
        public List<Entry> Items = new List<Entry>();
        public volatile bool Cancel, Listed, Finished;
        public int Total, DoneCount;
        public string Status = "Lendo pastas...", Error = "";
        public double Seconds;
        public Ctx Ctx;
        public Entry[] Snapshot() { lock (Items) return Items.ToArray(); }
    }
}

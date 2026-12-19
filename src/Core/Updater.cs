using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace WinFolderCleanerApp
{
    public enum UpdateChannel { Stable = 0, Beta = 1 }

    public class SemVer : IComparable<SemVer>
    {
        public int Major, Minor, Patch;
        public string PreRelease = ""; // ex.: "beta.1", "rc.2"

        public static SemVer Parse(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            Match m = Regex.Match(raw.Trim(), @"v?(\d+)\.(\d+)(?:\.(\d+))?(?:-([0-9A-Za-z.-]+))?");
            if (!m.Success) return null;
            SemVer v = new SemVer();
            int.TryParse(m.Groups[1].Value, out v.Major);
            int.TryParse(m.Groups[2].Value, out v.Minor);
            if (m.Groups[3].Success) int.TryParse(m.Groups[3].Value, out v.Patch);
            if (m.Groups[4].Success) v.PreRelease = m.Groups[4].Value.ToLowerInvariant();
            return v;
        }

        public bool IsPreRelease { get { return !string.IsNullOrEmpty(PreRelease); } }

        public int CompareTo(SemVer other)
        {
            if (other == null) return 1;
            if (Major != other.Major) return Major.CompareTo(other.Major);
            if (Minor != other.Minor) return Minor.CompareTo(other.Minor);
            if (Patch != other.Patch) return Patch.CompareTo(other.Patch);
            if (!IsPreRelease && !other.IsPreRelease) return 0;
            if (!IsPreRelease && other.IsPreRelease) return 1;  // estável > pré-release
            if (IsPreRelease && !other.IsPreRelease) return -1;

            string[] a = PreRelease.Split('.');
            string[] b = other.PreRelease.Split('.');
            int len = Math.Max(a.Length, b.Length);
            for (int i = 0; i < len; i++)
            {
                if (i >= a.Length) return -1;
                if (i >= b.Length) return 1;
                int na, nb;
                bool ia = int.TryParse(a[i], out na), ib = int.TryParse(b[i], out nb);
                if (ia && ib) { if (na != nb) return na.CompareTo(nb); }
                else
                {
                    int cmp = string.Compare(a[i], b[i], StringComparison.OrdinalIgnoreCase);
                    if (cmp != 0) return cmp;
                }
            }
            return 0;
        }

        public override string ToString()
        {
            return Major + "." + Minor + "." + Patch + (IsPreRelease ? "-" + PreRelease : "");
        }
    }

    public class ReleaseAsset
    {
        public string Name = "", Url = "";
        public long Size;
    }

    public class ReleaseItem
    {
        public string TagName = "", Title = "", VersionStr = "", Notes = "", PageUrl = "";
        public bool IsPrerelease;
        public DateTime PublishedAt;
        public SemVer ParsedVer;
        public List<ReleaseAsset> Assets = new List<ReleaseAsset>();
        public string ExeUrl = "", Sha256Url = "", ExpectedSha256 = "";
        public long ExeSize;
    }

    public class UpdateInfo
    {
        public bool Checked, HasUpdate, Offline, FromCache;
        public UpdateChannel Channel = UpdateChannel.Stable;
        public string CurrentVersion = "", Error = "";
        public ReleaseItem Latest;
        public List<ReleaseItem> AllReleases = new List<ReleaseItem>();
    }

    public class UpdaterSettings
    {
        public int Channel; // 0 = Stable, 1 = Beta
        public string SnoozedUntilUtc = "";
        public bool AutoCheck = true;   // v3.1: avisar sobre novas versões ao abrir o programa
    }

    // Sistema de atualização completo pelo GitHub:
    // - Consulta /releases (não depende apenas de /releases/latest)
    // - Suporta canal Estável e canal de Testes (Beta/RC/Pre-release)
    // - Comparação semântica real (2.0.0 < 2.1.0-beta.1 < 2.1.0-rc.1 < 2.1.0)
    // - Valida integridade (PE + SHA-256) e funciona normalmente offline.
    public static class Updater
    {
        public const string Repo = "demont1eux/winfoldercleaner";
        const int CacheHours = 3;

        static string SettingsFile() { return AppPaths.File("updater-settings.json"); }
        static string CacheFile() { return AppPaths.File("releases-cache.json"); }

        public static SemVer CurrentSemVer()
        {
            try
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                return new SemVer { Major = v.Major, Minor = v.Minor, Patch = Math.Max(0, v.Build) };
            }
            catch { return new SemVer { Major = 2, Minor = 1, Patch = 0 }; }
        }

        public static string CurrentVersion() { return CurrentSemVer().ToString(); }

        public static UpdaterSettings LoadSettings()
        {
            try
            {
                string f = SettingsFile();
                if (File.Exists(f))
                    return new JavaScriptSerializer().Deserialize<UpdaterSettings>(File.ReadAllText(f, Encoding.UTF8)) ?? new UpdaterSettings();
            }
            catch { }
            return new UpdaterSettings();
        }

        public static void SaveSettings(UpdaterSettings s)
        {
            try
            {
                string f = SettingsFile();
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.WriteAllText(f, new JavaScriptSerializer().Serialize(s), Encoding.UTF8);
            }
            catch { }
        }

        public static UpdateChannel GetChannel() { return LoadSettings().Channel == 1 ? UpdateChannel.Beta : UpdateChannel.Stable; }
        public static void SetChannel(UpdateChannel ch)
        {
            UpdaterSettings s = LoadSettings();
            s.Channel = ch == UpdateChannel.Beta ? 1 : 0;
            SaveSettings(s);
        }

        public static void Snooze24h()
        {
            UpdaterSettings s = LoadSettings();
            s.SnoozedUntilUtc = DateTime.UtcNow.AddHours(24).ToString("o");
            SaveSettings(s);
        }

        public static bool AutoCheckEnabled() { return LoadSettings().AutoCheck; }
        public static void SetAutoCheck(bool on) { UpdaterSettings s = LoadSettings(); s.AutoCheck = on; SaveSettings(s); }

        public static bool IsSnoozed()
        {
            DateTime dt;
            return DateTime.TryParse(LoadSettings().SnoozedUntilUtc, out dt) && DateTime.UtcNow < dt.ToUniversalTime();
        }

        static void EnsureTls()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072 | SecurityProtocolType.Tls12; }
            catch { try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { } }
        }

        static string HttpGet(string url, int timeoutMs)
        {
            EnsureTls();
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.UserAgent = "WinFolderCleaner/" + CurrentVersion();
            req.Accept = "application/vnd.github.v3+json";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream st = resp.GetResponseStream())
            using (StreamReader sr = new StreamReader(st, Encoding.UTF8))
                return sr.ReadToEnd();
        }

        public static UpdateInfo Check(bool force)
        {
            UpdateChannel ch = GetChannel();
            SemVer cur = CurrentSemVer();
            UpdateInfo info = new UpdateInfo { CurrentVersion = cur.ToString(), Channel = ch };

            string json = null;
            if (!force) json = LoadFreshCacheJson();

            if (json == null)
            {
                try
                {
                    json = HttpGet("https://api.github.com/repos/" + Repo + "/releases?per_page=25", 9000);
                    SaveCacheJson(json);
                }
                catch (WebException wex)
                {
                    info.Offline = true;
                    HttpWebResponse resp = wex.Response as HttpWebResponse;
                    if (resp != null && (int)resp.StatusCode == 403)
                        info.Error = "Limite de consultas do GitHub atingido temporariamente. Tente mais tarde.";
                    else if (resp != null && (int)resp.StatusCode == 404)
                        info.Error = "Nenhuma release encontrada no repositório.";
                    else
                        info.Error = "Sem conexão com a internet ou GitHub indisponível.";
                    Crash.Log("Updater", "Check", wex);
                    // Carrega cache antigo apenas para histórico offline
                    string oldJson = LoadAnyCacheJson();
                    if (oldJson != null) info.AllReleases = ParseReleases(oldJson);
                    return info;
                }
                catch (Exception ex)
                {
                    info.Offline = true;
                    info.Error = "Erro ao consultar GitHub: " + ex.Message;
                    Crash.Log("Updater", "Check", ex);
                    return info;
                }
            }
            else info.FromCache = true;

            info.AllReleases = ParseReleases(json);
            info.Checked = true;
            info.Latest = SelectBestForChannel(info.AllReleases, ch);
            if (info.Latest != null && info.Latest.ParsedVer != null)
                info.HasUpdate = info.Latest.ParsedVer.CompareTo(cur) > 0;
            return info;
        }

        public static List<ReleaseItem> ParseReleases(string json)
        {
            List<ReleaseItem> list = new List<ReleaseItem>();
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
                object[] arr = ser.DeserializeObject(json) as object[];
                if (arr == null) return list;
                foreach (object item in arr)
                {
                    Dictionary<string, object> d = item as Dictionary<string, object>;
                    if (d == null) continue;
                    bool draft = d.ContainsKey("draft") && Convert.ToBoolean(d["draft"]);
                    if (draft) continue;

                    ReleaseItem r = new ReleaseItem
                    {
                        TagName = Str(d, "tag_name"),
                        Title = Str(d, "name"),
                        Notes = Str(d, "body"),
                        PageUrl = Str(d, "html_url"),
                        IsPrerelease = d.ContainsKey("prerelease") && Convert.ToBoolean(d["prerelease"])
                    };
                    DateTime pub;
                    if (DateTime.TryParse(Str(d, "published_at"), out pub)) r.PublishedAt = pub.ToLocalTime();

                    r.ParsedVer = SemVer.Parse(r.TagName) ?? SemVer.Parse(r.Title);
                    if (r.ParsedVer != null)
                    {
                        r.VersionStr = r.ParsedVer.ToString();
                        if (r.ParsedVer.IsPreRelease) r.IsPrerelease = true;
                    }
                    else r.VersionStr = r.TagName;

                    object assetsObj;
                    if (d.TryGetValue("assets", out assetsObj) && assetsObj is object[])
                    {
                        foreach (object aObj in (object[])assetsObj)
                        {
                            Dictionary<string, object> a = aObj as Dictionary<string, object>;
                            if (a == null) continue;
                            ReleaseAsset ra = new ReleaseAsset { Name = Str(a, "name"), Url = Str(a, "browser_download_url") };
                            try { ra.Size = Convert.ToInt64(a["size"]); } catch { }
                            r.Assets.Add(ra);
                            string ln = ra.Name.ToLowerInvariant();
                            if (ln.EndsWith(".exe") && r.ExeUrl == "") { r.ExeUrl = ra.Url; r.ExeSize = ra.Size; }
                            else if ((ln.EndsWith(".sha256") || ln == "checksums.txt") && r.Sha256Url == "") r.Sha256Url = ra.Url;
                        }
                    }

                    if (!string.IsNullOrEmpty(r.Notes))
                    {
                        Match mh = Regex.Match(r.Notes, @"(?i)sha-?256[:\s`]+([0-9a-f]{64})");
                        if (mh.Success) r.ExpectedSha256 = mh.Groups[1].Value.ToLowerInvariant();
                    }
                    list.Add(r);
                }
            }
            catch (Exception ex) { Crash.Log("Updater", "ParseReleases", ex); }
            return list.OrderByDescending(x => x.ParsedVer).ThenByDescending(x => x.PublishedAt).ToList();
        }

        public static ReleaseItem SelectBestForChannel(List<ReleaseItem> releases, UpdateChannel ch)
        {
            if (releases == null || releases.Count == 0) return null;
            IEnumerable<ReleaseItem> pool = releases.Where(r => r.ParsedVer != null);
            if (ch == UpdateChannel.Stable) pool = pool.Where(r => !r.IsPrerelease && !r.ParsedVer.IsPreRelease);
            return pool.OrderByDescending(r => r.ParsedVer).FirstOrDefault();
        }

        static string Str(Dictionary<string, object> d, string key) { object v; return d.TryGetValue(key, out v) && v != null ? v.ToString() : ""; }

        static string LoadFreshCacheJson()
        {
            try
            {
                string f = CacheFile();
                if (!File.Exists(f)) return null;
                if ((DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalHours >= CacheHours) return null;
                return File.ReadAllText(f, Encoding.UTF8);
            }
            catch { return null; }
        }

        static string LoadAnyCacheJson()
        {
            try { string f = CacheFile(); return File.Exists(f) ? File.ReadAllText(f, Encoding.UTF8) : null; }
            catch { return null; }
        }

        static void SaveCacheJson(string json)
        {
            try
            {
                string f = CacheFile();
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.WriteAllText(f, json, Encoding.UTF8);
            }
            catch { }
        }

        public static void CheckAsync(bool force, Action<UpdateInfo> onDone)
        {
            Work.Run(delegate { UpdateInfo res = Check(force); if (onDone != null) onDone(res); });
        }

        public static string ComputeSha256(string path)
        {
            using (SHA256Managed sha = new SHA256Managed())
            using (FileStream fs = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(64);
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        public static string DownloadAndInstall(ReleaseItem rel, Op op)
        {
            if (rel == null || string.IsNullOrEmpty(rel.ExeUrl))
                return "Nenhum arquivo executável (.exe) encontrado nesta release.";

            string tmpExe = Path.Combine(Path.GetTempPath(), "WinFolderCleaner-update-" + Guid.NewGuid().ToString("N") + ".exe");
            try
            {
                EnsureTls();
                op.Step = "Baixando WinFolderCleaner " + rel.VersionStr;
                op.Current = rel.ExeUrl;
                op.Bytes = true;
                op.Total = rel.ExeSize > 0 ? rel.ExeSize : 1;
                op.Indeterminate = rel.ExeSize <= 0;

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(rel.ExeUrl);
                req.UserAgent = "WinFolderCleaner/" + CurrentVersion();
                req.Timeout = 20000;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    if (resp.ContentLength > 0) { op.Total = resp.ContentLength; op.Indeterminate = false; }
                    using (Stream src = resp.GetResponseStream())
                    using (FileStream dst = File.Create(tmpExe))
                    {
                        byte[] buf = new byte[32768];
                        int read;
                        while ((read = src.Read(buf, 0, buf.Length)) > 0)
                        {
                            if (op.Cancel) { dst.Close(); try { File.Delete(tmpExe); } catch { } op.Result = "Atualização cancelada."; return null; }
                            dst.Write(buf, 0, read);
                            Interlocked.Add(ref op.Done, read);
                        }
                    }
                }

                op.Step = "Verificando integridade (PE + SHA-256)";
                FileInfo fi = new FileInfo(tmpExe);
                if (!fi.Exists || fi.Length < 50000) { try { File.Delete(tmpExe); } catch { } return "Arquivo baixado corrompido ou incompleto."; }
                byte[] hdr = new byte[2];
                using (FileStream fs = File.OpenRead(tmpExe)) { fs.Read(hdr, 0, 2); }
                if (hdr[0] != 0x4D || hdr[1] != 0x5A) { try { File.Delete(tmpExe); } catch { } return "Arquivo baixado não é um executável Windows válido."; }

                string expected = rel.ExpectedSha256;
                if (string.IsNullOrEmpty(expected) && !string.IsNullOrEmpty(rel.Sha256Url))
                {
                    try
                    {
                        string shaTxt = HttpGet(rel.Sha256Url, 6000);
                        Match m = Regex.Match(shaTxt, @"(?i)\b([0-9a-f]{64})\b");
                        if (m.Success) expected = m.Groups[1].Value.ToLowerInvariant();
                    }
                    catch { }
                }

                string actualSha = ComputeSha256(tmpExe);
                if (!string.IsNullOrEmpty(expected) && !string.Equals(actualSha, expected, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(tmpExe); } catch { }
                    return "Falha na verificação SHA-256! Download bloqueado por segurança.";
                }

                string currentExe = Application.ExecutablePath;
                string bat = Path.Combine(Path.GetTempPath(), "wfc-apply-" + Guid.NewGuid().ToString("N") + ".cmd");
                int pid = Process.GetCurrentProcess().Id;
                string script = "@echo off\r\nchcp 65001 >nul\r\n:waitloop\r\ntasklist /FI \"PID eq " + pid + "\" 2>NUL | find /I \"" + pid + "\" >NUL\r\nif not errorlevel 1 (\r\n  timeout /t 1 /nobreak >nul\r\n  goto waitloop\r\n)\r\nmove /Y \"" + tmpExe + "\" \"" + currentExe + "\" >nul 2>&1\r\nif errorlevel 1 (\r\n  timeout /t 2 /nobreak >nul\r\n  move /Y \"" + tmpExe + "\" \"" + currentExe + "\" >nul 2>&1\r\n)\r\nstart \"\" \"" + currentExe + "\"\r\ndel \"%~f0\" >nul 2>&1\r\n";
                File.WriteAllText(bat, script, Encoding.ASCII);

                HistoryLog.Add("Atualização", "Atualizar para v" + rel.VersionStr, currentExe, "Sucesso", "v" + CurrentVersion(), "v" + rel.VersionStr + " (SHA256: " + actualSha.Substring(0, 12) + "...)", false, "");
                op.Result = "Download verificado. Reiniciando...";
                Process.Start(new ProcessStartInfo("cmd.exe", "/c \"" + bat + "\"") { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
                return "::RESTART::";
            }
            catch (Exception ex)
            {
                Crash.Log("Updater", "DownloadAndInstall", ex);
                try { if (File.Exists(tmpExe)) File.Delete(tmpExe); } catch { }
                return "Erro ao baixar atualização: " + ex.Message;
            }
        }
    }
}

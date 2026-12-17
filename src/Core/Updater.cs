using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
    public class UpdateInfo
    {
        public bool Checked, HasUpdate, Offline, FromCache;
        public string CurrentVersion = "", LatestVersion = "", TagName = "", Title = "", Notes = "";
        public string DownloadUrl = "", Sha256Url = "", ExpectedSha256 = "", PageUrl = "", Error = "";
        public long FileSize;
        public DateTime PublishedAt;
    }

    // Sistema de atualização automática via GitHub Releases.
    // Prioriza versões estáveis, evita consultas excessivas (cache de 6h), valida integridade (PE + SHA-256)
    // e funciona normalmente sem internet.
    public static class Updater
    {
        public const string Repo = "demont1eux/winfoldercleaner";
        const int CacheHours = 6;

        static string CacheFile() { return AppPaths.File("update-cache.txt"); }

        public static Version CurrentVersionObj()
        {
            try
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
            }
            catch { return new Version(2, 0, 0); }
        }

        public static string CurrentVersion()
        {
            Version v = CurrentVersionObj();
            return v.Major + "." + v.Minor + "." + v.Build;
        }

        static void EnsureTls()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072 | SecurityProtocolType.Tls12; }
            catch { try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { } }
        }

        static Version ParseVer(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return null;
            Match m = Regex.Match(tag.Trim(), @"v?(\d+)\.(\d+)\.(\d+)");
            if (!m.Success) return null;
            int a, b, c;
            if (int.TryParse(m.Groups[1].Value, out a) && int.TryParse(m.Groups[2].Value, out b) && int.TryParse(m.Groups[3].Value, out c))
                return new Version(a, b, c);
            return null;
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
            UpdateInfo info = new UpdateInfo { CurrentVersion = CurrentVersion() };
            if (!force)
            {
                UpdateInfo cached = LoadCache();
                if (cached != null) return cached;
            }
            try
            {
                string json = HttpGet("https://api.github.com/repos/" + Repo + "/releases/latest", 8000);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> obj = ser.DeserializeObject(json) as Dictionary<string, object>;
                if (obj == null) { info.Error = "Resposta inválida do GitHub."; return info; }

                bool pre = obj.ContainsKey("prerelease") && Convert.ToBoolean(obj["prerelease"]);
                bool draft = obj.ContainsKey("draft") && Convert.ToBoolean(obj["draft"]);
                if (pre || draft)
                {
                    obj = FindLatestStable(ser);
                    if (obj == null) { info.Checked = true; return info; }
                }

                FillFromRelease(info, obj);
                info.Checked = true;
                SaveCache(info);
                return info;
            }
            catch (WebException wex)
            {
                info.Offline = true;
                HttpWebResponse resp = wex.Response as HttpWebResponse;
                if (resp != null && (int)resp.StatusCode == 403)
                    info.Error = "Limite de consultas do GitHub atingido temporariamente. Tente mais tarde.";
                else if (resp != null && (int)resp.StatusCode == 404)
                    info.Error = "Nenhuma release publicada encontrada no GitHub.";
                else
                    info.Error = "Sem conexão com a internet ou GitHub indisponível.";
                return info;
            }
            catch (Exception ex)
            {
                info.Offline = true;
                info.Error = "Não foi possível verificar atualizações: " + ex.Message;
                return info;
            }
        }

        static Dictionary<string, object> FindLatestStable(JavaScriptSerializer ser)
        {
            string json = HttpGet("https://api.github.com/repos/" + Repo + "/releases?per_page=10", 8000);
            object[] arr = ser.DeserializeObject(json) as object[];
            if (arr == null) return null;
            foreach (object item in arr)
            {
                Dictionary<string, object> d = item as Dictionary<string, object>;
                if (d == null) continue;
                bool pre = d.ContainsKey("prerelease") && Convert.ToBoolean(d["prerelease"]);
                bool draft = d.ContainsKey("draft") && Convert.ToBoolean(d["draft"]);
                if (!pre && !draft) return d;
            }
            return null;
        }

        static void FillFromRelease(UpdateInfo info, Dictionary<string, object> obj)
        {
            info.TagName = Str(obj, "tag_name");
            info.Title = Str(obj, "name");
            info.Notes = Str(obj, "body");
            info.PageUrl = Str(obj, "html_url");
            DateTime pub;
            if (DateTime.TryParse(Str(obj, "published_at"), out pub)) info.PublishedAt = pub.ToLocalTime();

            Version latest = ParseVer(info.TagName);
            Version current = CurrentVersionObj();
            if (latest != null)
            {
                info.LatestVersion = latest.Major + "." + latest.Minor + "." + latest.Build;
                info.HasUpdate = latest > current;
            }

            object assetsObj;
            if (obj.TryGetValue("assets", out assetsObj) && assetsObj is object[])
            {
                foreach (object aObj in (object[])assetsObj)
                {
                    Dictionary<string, object> a = aObj as Dictionary<string, object>;
                    if (a == null) continue;
                    string name = Str(a, "name").ToLowerInvariant();
                    string url = Str(a, "browser_download_url");
                    if (name.EndsWith(".exe") && info.DownloadUrl == "")
                    {
                        info.DownloadUrl = url;
                        try { info.FileSize = Convert.ToInt64(a["size"]); } catch { }
                    }
                    else if ((name.EndsWith(".sha256") || name == "checksums.txt") && info.Sha256Url == "")
                    {
                        info.Sha256Url = url;
                    }
                }
            }

            if (!string.IsNullOrEmpty(info.Notes))
            {
                Match mh = Regex.Match(info.Notes, @"(?i)sha-?256[:\s`]+([0-9a-f]{64})");
                if (mh.Success) info.ExpectedSha256 = mh.Groups[1].Value.ToLowerInvariant();
            }
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            return d.TryGetValue(key, out v) && v != null ? v.ToString() : "";
        }

        static UpdateInfo LoadCache()
        {
            try
            {
                string f = CacheFile();
                if (!File.Exists(f)) return null;
                string[] lines = File.ReadAllLines(f, Encoding.UTF8);
                if (lines.Length < 4) return null;
                DateTime ts;
                if (!DateTime.TryParse(lines[0], out ts)) return null;
                if ((DateTime.UtcNow - ts.ToUniversalTime()).TotalHours >= CacheHours) return null;

                UpdateInfo info = new UpdateInfo
                {
                    Checked = true,
                    FromCache = true,
                    CurrentVersion = CurrentVersion(),
                    LatestVersion = lines[1],
                    TagName = lines[2],
                    DownloadUrl = lines[3],
                    PageUrl = lines.Length > 4 ? lines[4] : "",
                    ExpectedSha256 = lines.Length > 5 ? lines[5] : "",
                    Notes = lines.Length > 6 ? Encoding.UTF8.GetString(Convert.FromBase64String(lines[6])) : ""
                };
                Version lat = ParseVer(info.LatestVersion);
                info.HasUpdate = lat != null && lat > CurrentVersionObj();
                return info;
            }
            catch { return null; }
        }

        static void SaveCache(UpdateInfo info)
        {
            try
            {
                string f = CacheFile();
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                string notesB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(info.Notes ?? ""));
                File.WriteAllLines(f, new[]
                {
                    DateTime.UtcNow.ToString("o"),
                    info.LatestVersion ?? "",
                    info.TagName ?? "",
                    info.DownloadUrl ?? "",
                    info.PageUrl ?? "",
                    info.ExpectedSha256 ?? "",
                    notesB64
                }, Encoding.UTF8);
            }
            catch { }
        }

        public static void CheckAsync(bool force, Action<UpdateInfo> onDone)
        {
            Work.Run(delegate
            {
                UpdateInfo res = Check(force);
                if (onDone != null) onDone(res);
            });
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

        public static string DownloadAndInstall(UpdateInfo info, Op op)
        {
            if (info == null || string.IsNullOrEmpty(info.DownloadUrl))
                return "Nenhum arquivo executável (.exe) encontrado nesta release.";

            string tmpExe = Path.Combine(Path.GetTempPath(), "WinFolderCleaner-update-" + Guid.NewGuid().ToString("N") + ".exe");
            try
            {
                EnsureTls();
                op.Step = "Baixando WinFolderCleaner " + info.LatestVersion;
                op.Current = info.DownloadUrl;
                op.Bytes = true;
                op.Total = info.FileSize > 0 ? info.FileSize : 1;
                op.Indeterminate = info.FileSize <= 0;

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(info.DownloadUrl);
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
                            if (op.Cancel)
                            {
                                dst.Close();
                                try { File.Delete(tmpExe); } catch { }
                                op.Result = "Atualização cancelada.";
                                return null;
                            }
                            dst.Write(buf, 0, read);
                            Interlocked.Add(ref op.Done, read);
                        }
                    }
                }

                op.Step = "Verificando integridade do arquivo baixado";
                op.Current = tmpExe;
                FileInfo fi = new FileInfo(tmpExe);
                if (!fi.Exists || fi.Length < 50000)
                {
                    try { File.Delete(tmpExe); } catch { }
                    return "O arquivo baixado está corrompido ou incompleto.";
                }

                // Verifica cabeçalho PE (MZ)
                byte[] hdr = new byte[2];
                using (FileStream fs = File.OpenRead(tmpExe)) { fs.Read(hdr, 0, 2); }
                if (hdr[0] != 0x4D || hdr[1] != 0x5A)
                {
                    try { File.Delete(tmpExe); } catch { }
                    return "O arquivo baixado não é um executável Windows válido.";
                }

                // Se houver .sha256 na release, baixa e confere
                string expected = info.ExpectedSha256;
                if (string.IsNullOrEmpty(expected) && !string.IsNullOrEmpty(info.Sha256Url))
                {
                    try
                    {
                        string shaTxt = HttpGet(info.Sha256Url, 6000);
                        Match m = Regex.Match(shaTxt, @"(?i)\b([0-9a-f]{64})\b");
                        if (m.Success) expected = m.Groups[1].Value.ToLowerInvariant();
                    }
                    catch { }
                }

                string actualSha = ComputeSha256(tmpExe);
                if (!string.IsNullOrEmpty(expected) && !string.Equals(actualSha, expected, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(tmpExe); } catch { }
                    return "Falha na verificação SHA-256! O download foi bloqueado por segurança.\nEsperado: " + expected + "\nRecebido: " + actualSha;
                }

                string currentExe = Application.ExecutablePath;
                string bat = Path.Combine(Path.GetTempPath(), "wfc-apply-" + Guid.NewGuid().ToString("N") + ".cmd");
                int pid = Process.GetCurrentProcess().Id;
                string script = "@echo off\r\n" +
                    "chcp 65001 >nul\r\n" +
                    ":waitloop\r\n" +
                    "tasklist /FI \"PID eq " + pid + "\" 2>NUL | find /I \"" + pid + "\" >NUL\r\n" +
                    "if not errorlevel 1 (\r\n" +
                    "  timeout /t 1 /nobreak >nul\r\n" +
                    "  goto waitloop\r\n" +
                    ")\r\n" +
                    "move /Y \"" + tmpExe + "\" \"" + currentExe + "\" >nul 2>&1\r\n" +
                    "if errorlevel 1 (\r\n" +
                    "  timeout /t 2 /nobreak >nul\r\n" +
                    "  move /Y \"" + tmpExe + "\" \"" + currentExe + "\" >nul 2>&1\r\n" +
                    ")\r\n" +
                    "start \"\" \"" + currentExe + "\"\r\n" +
                    "del \"%~f0\" >nul 2>&1\r\n";
                File.WriteAllText(bat, script, Encoding.ASCII);

                HistoryLog.Add("Atualização", "Atualizar para v" + info.LatestVersion, currentExe, "Sucesso", "v" + CurrentVersion(), "v" + info.LatestVersion + " (SHA256: " + actualSha.Substring(0, 12) + "...)", false, "");

                op.Result = "Download verificado. Reiniciando para concluir a atualização...";
                Process.Start(new ProcessStartInfo("cmd.exe", "/c \"" + bat + "\"") { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
                return "::RESTART::";
            }
            catch (Exception ex)
            {
                try { if (File.Exists(tmpExe)) File.Delete(tmpExe); } catch { }
                return "Erro ao baixar atualização: " + ex.Message;
            }
        }
    }
}

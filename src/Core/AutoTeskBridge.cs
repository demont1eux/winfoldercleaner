using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace WinFolderCleanerApp
{
    public class AutoTeskStatus
    {
        public bool Installed;
        public string InstalledVersion = "";
        public bool CheckedOnline;
        public bool Offline;
        public bool HasUpdate;
        public string Error = "";
        public ReleaseItem Latest;
    }

    public class AutoTeskConfigSummary
    {
        public bool HasConfigFile;
        public bool SyncTheme = true;
        public bool SafeMode = true;
        public bool PauseOverOwnWindow = true;
        public int MaxCps = 50;
        public int MacrosCount;
        public int RulesCount;
    }

    public class AutoTeskImportResult
    {
        public bool Ok;
        public bool FromLegacyIni;
        public string Message = "";
        public int MacrosImported;
    }

    // Ponte de integração entre o WinFolderCleaner e o AutoTeskClicker:
    // - Instala/atualiza AutoTeskClicker.exe em %APPDATA%\WinFolderCleaner\AutoTeskClicker com verificação PE + SHA-256
    // - Lê/grava preferências rápidas (SyncThemeWithWinFolder, SafeModeEnabled) em config.json
    // - Exporta e importa bundle .json (incluindo macros) e também importa AutoClickerPro.ini legado com sanitização segura
    public static class AutoTeskBridge
    {
        public const string Repo = "demont1eux/AutoTeskClicker";
        public const string ExeName = "AutoTeskClicker.exe";
        public static string GitHubUrl { get { return "https://github.com/" + Repo; } }

        public static string Dir() { return Path.Combine(AppPaths.Dir(), "AutoTeskClicker"); }
        public static string ExePath() { return Path.Combine(Dir(), ExeName); }
        public static string ConfigPath() { return Path.Combine(Dir(), "config.json"); }
        public static string MacrosDir() { return Path.Combine(Dir(), "macros"); }

        public static bool IsInstalled()
        {
            try { return File.Exists(ExePath()); } catch { return false; }
        }

        public static string InstalledVersion()
        {
            try
            {
                string exe = ExePath();
                if (!File.Exists(exe)) return "";
                FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(exe);
                if (!string.IsNullOrEmpty(fvi.ProductVersion))
                {
                    SemVer sv = SemVer.Parse(fvi.ProductVersion);
                    if (sv != null) return sv.ToString();
                }
                if (!string.IsNullOrEmpty(fvi.FileVersion))
                {
                    SemVer sv = SemVer.Parse(fvi.FileVersion);
                    if (sv != null) return sv.ToString();
                }
                return "1.0.0";
            }
            catch { return ""; }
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
            req.UserAgent = "WinFolderCleaner/" + Updater.CurrentVersion();
            req.Accept = "application/vnd.github.v3+json";
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream st = resp.GetResponseStream())
            using (StreamReader sr = new StreamReader(st, Encoding.UTF8))
                return sr.ReadToEnd();
        }

        public static AutoTeskStatus CheckStatus(bool force)
        {
            AutoTeskStatus st = new AutoTeskStatus();
            st.Installed = IsInstalled();
            st.InstalledVersion = st.Installed ? InstalledVersion() : "";
            try
            {
                string json = HttpGet("https://api.github.com/repos/" + Repo + "/releases?per_page=10", 8000);
                List<ReleaseItem> rels = Updater.ParseReleases(json);
                st.CheckedOnline = true;
                st.Latest = Updater.SelectBestForChannel(rels, UpdateChannel.Stable);
                if (st.Latest != null && st.Latest.ParsedVer != null)
                {
                    if (!st.Installed) st.HasUpdate = true;
                    else
                    {
                        SemVer cur = SemVer.Parse(st.InstalledVersion);
                        st.HasUpdate = (cur == null) || (st.Latest.ParsedVer.CompareTo(cur) > 0);
                    }
                }
            }
            catch (WebException wex)
            {
                st.Offline = true;
                HttpWebResponse resp = wex.Response as HttpWebResponse;
                if (resp != null && (int)resp.StatusCode == 404)
                    st.Error = "Nenhuma release encontrada em " + Repo + ".";
                else if (resp != null && (int)resp.StatusCode == 403)
                    st.Error = "Limite temporário de consultas do GitHub atingido.";
                else
                    st.Error = "GitHub indisponível ou sem conexão com a internet.";
            }
            catch (Exception ex)
            {
                st.Offline = true;
                st.Error = "Erro ao verificar AutoTeskClicker: " + ex.Message;
            }
            return st;
        }

        public static string DownloadOrUpdate(ReleaseItem rel, Op op)
        {
            if (rel == null || string.IsNullOrEmpty(rel.ExeUrl))
                return "Nenhum executável (.exe) encontrado na release do AutoTeskClicker.";

            string tmpExe = Path.Combine(Path.GetTempPath(), "AutoTeskClicker-dl-" + Guid.NewGuid().ToString("N") + ".exe");
            try
            {
                EnsureTls();
                op.Step = "Baixando AutoTeskClicker v" + rel.VersionStr;
                op.Current = rel.ExeUrl;
                op.Bytes = true;
                op.Total = rel.ExeSize > 0 ? rel.ExeSize : 1;
                op.Indeterminate = rel.ExeSize <= 0;

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(rel.ExeUrl);
                req.UserAgent = "WinFolderCleaner/" + Updater.CurrentVersion();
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
                            if (op.Cancel) { dst.Close(); try { File.Delete(tmpExe); } catch { } op.Result = "Download cancelado."; return null; }
                            dst.Write(buf, 0, read);
                            Interlocked.Add(ref op.Done, read);
                        }
                    }
                }

                op.Step = "Verificando integridade (PE + SHA-256)";
                FileInfo fi = new FileInfo(tmpExe);
                if (!fi.Exists || fi.Length < 40000) { try { File.Delete(tmpExe); } catch { } return "Arquivo baixado corrompido ou incompleto."; }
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
                string actualSha = Updater.ComputeSha256(tmpExe);
                if (!string.IsNullOrEmpty(expected) && !string.Equals(actualSha, expected, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(tmpExe); } catch { }
                    return "Falha na verificação SHA-256! Download bloqueado por segurança.";
                }

                // Fecha instâncias abertas do AutoTeskClicker antes de substituir
                try
                {
                    foreach (Process p in Process.GetProcessesByName("AutoTeskClicker"))
                    {
                        try { p.CloseMainWindow(); if (!p.WaitForExit(1500)) p.Kill(); } catch { }
                    }
                }
                catch { }

                Directory.CreateDirectory(Dir());
                string dest = ExePath();
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(tmpExe, dest);

                HistoryLog.Add("AutoTeskClicker", "Instalar / Atualizar v" + rel.VersionStr, dest, "Sucesso", "", "v" + rel.VersionStr + " (SHA256: " + actualSha.Substring(0, 12) + "...)", false, "");
                op.Result = "AutoTeskClicker v" + rel.VersionStr + " pronto para usar!";
                return null;
            }
            catch (Exception ex)
            {
                Crash.Log("AutoTeskBridge", "DownloadOrUpdate", ex);
                try { if (File.Exists(tmpExe)) File.Delete(tmpExe); } catch { }
                return "Erro ao baixar AutoTeskClicker: " + ex.Message;
            }
        }

        public static string Launch()
        {
            string exe = ExePath();
            if (!File.Exists(exe)) return "AutoTeskClicker ainda não está instalado. Clique em Baixar.";
            try
            {
                Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Dir(), UseShellExecute = true });
                return null;
            }
            catch (Exception ex) { return "Não foi possível abrir o AutoTeskClicker: " + ex.Message; }
        }

        static JavaScriptSerializer MakeSer() { return new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 }; }

        static Dictionary<string, object> DefaultConfigDict()
        {
            Dictionary<string, object> clicker = new Dictionary<string, object>
            {
                { "Hours", 0 }, { "Minutes", 0 }, { "Seconds", 0 }, { "Milliseconds", 50 },
                { "JitterMs", 0 }, { "BurstCount", 1 }, { "MouseButton", 0 }, { "ClickType", 0 },
                { "RepeatMode", 0 }, { "RepeatCount", 100 }, { "RepeatDurationSec", 60 },
                { "PositionMode", 0 }, { "PosX", 0 }, { "PosY", 0 }
            };
            Dictionary<string, object> target = new Dictionary<string, object>
            {
                { "Enabled", false }, { "ProcessName", "" }, { "WindowTitle", "" }, { "ClassName", "" },
                { "SendMode", 0 }, { "AutoPauseOnFocusLoss", true }, { "AutoReconnectByProcess", true }, { "UseRelativeCoords", true }
            };
            Dictionary<string, object> keys = new Dictionary<string, object>
            {
                { "Rules", new object[0] }, { "SequenceLoopDelayMs", 300 }
            };
            Dictionary<string, object> macro = new Dictionary<string, object>
            {
                { "RecordClicks", true }, { "RecordMoves", false }, { "RecordKeys", true },
                { "CountdownSec", 3 }, { "PlaybackSpeed", 1.0 }, { "RepeatMode", 0 },
                { "RepeatCount", 1 }, { "LoopDelayMs", 300 }, { "ActiveMacroName", "" }
            };
            Dictionary<string, object> safety = new Dictionary<string, object>
            {
                { "SafeModeEnabled", true }, { "MaxCps", 50 }, { "CornerFailsafeEnabled", true },
                { "PauseOverOwnWindow", true }, { "MaxSessionMinutes", 0 }, { "SoundFeedback", true },
                { "AlwaysOnTop", false }, { "ShowMiniHud", true }, { "BlockHotkeySystem", false }
            };
            Dictionary<string, object> hotkeys = new Dictionary<string, object>
            {
                { "ClickerVk", 0x75 }, { "ClickerIsMouse", false }, { "ClickerHoldMode", false },
                { "KeysVk", 0x76 }, { "MacroRecordVk", 0x78 }, { "MacroPlayVk", 0x79 }, { "EmergencyStopVk", 0x77 }
            };
            return new Dictionary<string, object>
            {
                { "ConfigVersion", 1 },
                { "SyncThemeWithWinFolder", true },
                { "AutoCheckUpdates", true },
                { "Clicker", clicker },
                { "Target", target },
                { "Keys", keys },
                { "Macro", macro },
                { "Safety", safety },
                { "Hotkeys", hotkeys }
            };
        }

        static Dictionary<string, object> LoadConfigDict()
        {
            try
            {
                string f = ConfigPath();
                if (File.Exists(f))
                {
                    Dictionary<string, object> d = MakeSer().DeserializeObject(File.ReadAllText(f, Encoding.UTF8)) as Dictionary<string, object>;
                    if (d != null) return d;
                }
            }
            catch { }
            return DefaultConfigDict();
        }

        static void SaveConfigDict(Dictionary<string, object> d)
        {
            Directory.CreateDirectory(Dir());
            d.Remove("InlineMacros");
            File.WriteAllText(ConfigPath(), MakeSer().Serialize(d), Encoding.UTF8);
        }

        public static AutoTeskConfigSummary ReadConfigSummary()
        {
            AutoTeskConfigSummary sum = new AutoTeskConfigSummary();
            sum.HasConfigFile = File.Exists(ConfigPath());
            Dictionary<string, object> d = LoadConfigDict();
            sum.SyncTheme = GetBool(d, "SyncThemeWithWinFolder", true);
            Dictionary<string, object> safety = GetDict(d, "Safety");
            if (safety != null)
            {
                sum.SafeMode = GetBool(safety, "SafeModeEnabled", true);
                sum.PauseOverOwnWindow = GetBool(safety, "PauseOverOwnWindow", true);
                sum.MaxCps = GetInt(safety, "MaxCps", 50);
            }
            Dictionary<string, object> keys = GetDict(d, "Keys");
            if (keys != null && keys.ContainsKey("Rules"))
            {
                object[] arr = keys["Rules"] as object[];
                if (arr != null) sum.RulesCount = arr.Length;
            }
            try
            {
                if (Directory.Exists(MacrosDir()))
                    sum.MacrosCount = Directory.GetFiles(MacrosDir(), "*.json").Length;
            }
            catch { }
            return sum;
        }

        public static void SetQuickOption(string key, bool val)
        {
            Dictionary<string, object> d = LoadConfigDict();
            if (string.Equals(key, "SyncThemeWithWinFolder", StringComparison.OrdinalIgnoreCase))
            {
                d["SyncThemeWithWinFolder"] = val;
            }
            else if (string.Equals(key, "SafeModeEnabled", StringComparison.OrdinalIgnoreCase))
            {
                Dictionary<string, object> safety = GetDict(d, "Safety");
                if (safety == null) { safety = new Dictionary<string, object>(); d["Safety"] = safety; }
                safety["SafeModeEnabled"] = val;
            }
            else if (string.Equals(key, "PauseOverOwnWindow", StringComparison.OrdinalIgnoreCase))
            {
                Dictionary<string, object> safety = GetDict(d, "Safety");
                if (safety == null) { safety = new Dictionary<string, object>(); d["Safety"] = safety; }
                safety["PauseOverOwnWindow"] = val;
            }
            SaveConfigDict(d);
        }

        public static void ExportConfig(string destJsonPath)
        {
            Dictionary<string, object> d = LoadConfigDict();
            List<object> macros = new List<object>();
            try
            {
                if (Directory.Exists(MacrosDir()))
                {
                    JavaScriptSerializer ser = MakeSer();
                    foreach (string mf in Directory.GetFiles(MacrosDir(), "*.json"))
                    {
                        object mo = ser.DeserializeObject(File.ReadAllText(mf, Encoding.UTF8));
                        if (mo != null) macros.Add(mo);
                    }
                }
            }
            catch { }
            d["InlineMacros"] = macros.ToArray();
            File.WriteAllText(destJsonPath, MakeSer().Serialize(d), Encoding.UTF8);
        }

        public static AutoTeskImportResult ImportConfig(string srcPath)
        {
            AutoTeskImportResult res = new AutoTeskImportResult();
            try
            {
                if (string.IsNullOrEmpty(srcPath) || !File.Exists(srcPath))
                {
                    res.Message = "Arquivo não encontrado.";
                    return res;
                }
                string ext = (Path.GetExtension(srcPath) ?? "").ToLowerInvariant();
                string raw = File.ReadAllText(srcPath, Encoding.UTF8);
                if (ext == ".ini" || raw.TrimStart().StartsWith("[cfg]", StringComparison.OrdinalIgnoreCase))
                    return ImportLegacyIni(raw);

                Dictionary<string, object> d = MakeSer().DeserializeObject(raw) as Dictionary<string, object>;
                if (d == null)
                {
                    res.Message = "O arquivo JSON selecionado não é válido.";
                    return res;
                }

                int macrosSaved = 0;
                if (d.ContainsKey("InlineMacros") && d["InlineMacros"] is object[])
                {
                    Directory.CreateDirectory(MacrosDir());
                    foreach (object mo in (object[])d["InlineMacros"])
                    {
                        Dictionary<string, object> md = mo as Dictionary<string, object>;
                        if (md == null) continue;
                        string name = md.ContainsKey("Name") && md["Name"] != null ? md["Name"].ToString().Trim() : ("macro-" + (macrosSaved + 1));
                        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
                        if (string.IsNullOrEmpty(name)) name = "macro-" + (macrosSaved + 1);
                        File.WriteAllText(Path.Combine(MacrosDir(), name + ".json"), MakeSer().Serialize(md), Encoding.UTF8);
                        macrosSaved++;
                    }
                }
                SaveConfigDict(d);
                res.Ok = true;
                res.MacrosImported = macrosSaved;
                res.Message = "Configuração importada com sucesso" + (macrosSaved > 0 ? " (" + macrosSaved + " macro(s))." : ".");
                return res;
            }
            catch (Exception ex)
            {
                res.Message = "Erro ao importar configuração: " + ex.Message;
                return res;
            }
        }

        static AutoTeskImportResult ImportLegacyIni(string iniText)
        {
            AutoTeskImportResult res = new AutoTeskImportResult { FromLegacyIni = true };
            Dictionary<string, string> kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            bool inCfg = false;
            foreach (string rawLine in iniText.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#")) continue;
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    inCfg = string.Equals(line.Substring(1, line.Length - 2).Trim(), "cfg", StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (!inCfg) continue;
                int eq = line.IndexOf('=');
                if (eq > 0) kv[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            if (kv.Count == 0)
            {
                res.Message = "Arquivo .ini não contém a seção [cfg] do AutoClickerPro.";
                return res;
            }

            Dictionary<string, object> d = DefaultConfigDict();
            Dictionary<string, object> cl = GetDict(d, "Clicker");
            Dictionary<string, object> hk = GetDict(d, "Hotkeys");
            Dictionary<string, object> sf = GetDict(d, "Safety");

            int h = Math.Max(0, ParseKvInt(kv, "h", 0));
            int m = Math.Max(0, Math.Min(59, ParseKvInt(kv, "m", 0)));
            int s = Math.Max(0, Math.Min(59, ParseKvInt(kv, "s", 0)));
            int ms = Math.Max(0, Math.Min(999, ParseKvInt(kv, "ms", 50)));
            int burst = Math.Max(1, Math.Min(3, ParseKvInt(kv, "burst", 1)));
            int totalMs = h * 3600000 + m * 60000 + s * 1000 + ms;
            int minSafeMs = Math.Max(5, (int)Math.Ceiling(1000.0 * burst / 50.0));
            if (totalMs < minSafeMs) totalMs = minSafeMs;

            cl["Hours"] = totalMs / 3600000;
            cl["Minutes"] = (totalMs % 3600000) / 60000;
            cl["Seconds"] = (totalMs % 60000) / 1000;
            cl["Milliseconds"] = totalMs % 1000;
            cl["JitterMs"] = Math.Max(0, ParseKvInt(kv, "jit", 0));
            cl["BurstCount"] = burst;
            int btn = ParseKvInt(kv, "button", 0);
            if (btn >= 0 && btn <= 6) cl["MouseButton"] = btn;
            int ct = ParseKvInt(kv, "ctype", 0);
            if (ct >= 0 && ct <= 3) cl["ClickType"] = ct;
            cl["RepeatMode"] = ParseKvInt(kv, "repMode", 0) == 1 ? 1 : 0;
            cl["RepeatCount"] = Math.Max(1, ParseKvInt(kv, "repN", 100));
            cl["PositionMode"] = ParseKvInt(kv, "posMode", 0) == 1 ? 1 : 0;
            cl["PosX"] = ParseKvInt(kv, "px", 0);
            cl["PosY"] = ParseKvInt(kv, "py", 0);

            int hkType = ParseKvInt(kv, "hkType", 0);
            int hkCode = ParseKvInt(kv, "hkCode", 0x75);
            if (hkType == 1)
            {
                hk["ClickerIsMouse"] = true;
                hk["ClickerVk"] = hkCode == 4 ? 0x05 : (hkCode == 5 ? 0x06 : (hkCode == 2 ? 0x04 : 0x06));
            }
            else if (hkCode > 0)
            {
                hk["ClickerIsMouse"] = false;
                hk["ClickerVk"] = hkCode;
            }
            hk["ClickerHoldMode"] = ParseKvInt(kv, "hkMode", 0) == 1;

            sf["SafeModeEnabled"] = true;
            sf["BlockHotkeySystem"] = false;
            sf["AlwaysOnTop"] = ParseKvInt(kv, "topmost", 0) == 1;
            sf["SoundFeedback"] = ParseKvInt(kv, "sound", 1) == 1;
            sf["PauseOverOwnWindow"] = ParseKvInt(kv, "pauseSelf", 1) == 1;

            SaveConfigDict(d);
            res.Ok = true;
            res.Message = "AutoClickerPro.ini importado e ajustado para o Modo Seguro (" + totalMs + " ms).";
            return res;
        }

        static Dictionary<string, object> GetDict(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v)) return v as Dictionary<string, object>;
            return null;
        }

        static bool GetBool(Dictionary<string, object> d, string key, bool def)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                try { return Convert.ToBoolean(v); } catch { }
            }
            return def;
        }

        static int GetInt(Dictionary<string, object> d, string key, int def)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                try { return Convert.ToInt32(v); } catch { }
            }
            return def;
        }

        static int ParseKvInt(Dictionary<string, string> kv, string key, int def)
        {
            string s;
            int v;
            if (kv.TryGetValue(key, out s) && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return v;
            return def;
        }
    }
}

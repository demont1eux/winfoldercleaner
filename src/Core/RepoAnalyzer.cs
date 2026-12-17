using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace WinFolderCleanerApp
{
    public class RepoReport
    {
        public bool Ok;
        public string Error = "", FullName = "", Description = "", Language = "", License = "", Homepage = "", HtmlUrl = "";
        public int Stars, OpenIssues;
        public DateTime UpdatedAt;
        public string ActivityStatus = "", Compatibility = "", Purpose = "";
        public List<string> Dependencies = new List<string>();
        public List<string> Topics = new List<string>();
        public string ReadmeExcerpt = "";
        // Sugestão de regra para o KB
        public string SuggestedKey = "", SuggestedApp = "", SuggestedDesc = "", SuggestedKind = "app";
    }

    // Analisador de projetos do GitHub: consulta API oficial, README e arquivos de manifesto
    // para identificar finalidade, dependências, atividade, compatibilidade Windows e sugerir regra no KB.
    public static class RepoAnalyzer
    {
        static void EnsureTls()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072 | SecurityProtocolType.Tls12; }
            catch { try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { } }
        }

        static string Get(string url)
        {
            EnsureTls();
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.UserAgent = "WinFolderCleaner/" + Updater.CurrentVersion();
            req.Accept = "application/vnd.github.v3+json";
            req.Timeout = 10000;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream st = resp.GetResponseStream())
            using (StreamReader sr = new StreamReader(st, Encoding.UTF8))
                return sr.ReadToEnd();
        }

        public static string ParseSlug(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            string s = input.Trim();
            Match m = Regex.Match(s, @"github\.com/([A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+)", RegexOptions.IgnoreCase);
            if (m.Success) s = m.Groups[1].Value;
            s = s.Trim('/').Replace(".git", "");
            if (Regex.IsMatch(s, @"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$")) return s;
            return "";
        }

        public static RepoReport Analyze(string input)
        {
            RepoReport r = new RepoReport();
            string slug = ParseSlug(input);
            if (slug == "") { r.Error = "Informe um link do GitHub ou 'usuario/repositorio' válido."; return r; }

            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                string repoJson = Get("https://api.github.com/repos/" + slug);
                Dictionary<string, object> obj = ser.DeserializeObject(repoJson) as Dictionary<string, object>;
                if (obj == null) { r.Error = "Resposta inválida do GitHub."; return r; }

                r.FullName = Str(obj, "full_name");
                r.Description = Str(obj, "description");
                r.Language = Str(obj, "language");
                r.Homepage = Str(obj, "homepage");
                r.HtmlUrl = Str(obj, "html_url");
                try { r.Stars = Convert.ToInt32(obj["stargazers_count"]); } catch { }
                try { r.OpenIssues = Convert.ToInt32(obj["open_issues_count"]); } catch { }
                DateTime upd;
                if (DateTime.TryParse(Str(obj, "pushed_at"), out upd)) r.UpdatedAt = upd.ToLocalTime();

                Dictionary<string, object> lic = obj.ContainsKey("license") ? obj["license"] as Dictionary<string, object> : null;
                r.License = lic != null ? Str(lic, "spdx_id") : "Não informada";
                if (r.License == "" || r.License == "NOASSERTION") r.License = "Custom / Não especificada";

                object[] topics = obj.ContainsKey("topics") ? obj["topics"] as object[] : null;
                if (topics != null) foreach (object t in topics) if (t != null) r.Topics.Add(t.ToString());

                double daysAgo = r.UpdatedAt == DateTime.MinValue ? 9999 : (DateTime.Now - r.UpdatedAt).TotalDays;
                if (daysAgo <= 30) r.ActivityStatus = "Muito ativo (atualizado há " + (int)daysAgo + " dias)";
                else if (daysAgo <= 180) r.ActivityStatus = "Ativo (atualizado há " + (int)(daysAgo / 30) + " meses)";
                else if (daysAgo <= 365) r.ActivityStatus = "Manutenção moderada (há " + (int)(daysAgo / 30) + " meses)";
                else r.ActivityStatus = "Pouca atividade recente (+" + (int)(daysAgo / 365) + " ano(s))";

                // Analisa arquivos da raiz para identificar dependências e stack
                List<string> rootFiles = new List<string>();
                try
                {
                    string contentsJson = Get("https://api.github.com/repos/" + slug + "/contents");
                    object[] items = ser.DeserializeObject(contentsJson) as object[];
                    if (items != null)
                        foreach (object it in items)
                        {
                            Dictionary<string, object> d = it as Dictionary<string, object>;
                            if (d != null) rootFiles.Add(Str(d, "name").ToLowerInvariant());
                        }
                }
                catch { }

                DetectDependencies(rootFiles, r);

                // Consulta README
                try
                {
                    string readmeJson = Get("https://api.github.com/repos/" + slug + "/readme");
                    Dictionary<string, object> rd = ser.DeserializeObject(readmeJson) as Dictionary<string, object>;
                    if (rd != null && rd.ContainsKey("content"))
                    {
                        string b64 = Str(rd, "content").Replace("\n", "").Replace("\r", "");
                        string md = Encoding.UTF8.GetString(Convert.FromBase64String(b64));
                        string clean = Regex.Replace(md, @"[#`*>\[\]()!]+", " ");
                        clean = Regex.Replace(clean, @"\s+", " ").Trim();
                        r.ReadmeExcerpt = clean.Length > 420 ? clean.Substring(0, 420) + "..." : clean;
                    }
                }
                catch { }

                r.Compatibility = AssessCompatibility(r, rootFiles);
                r.Purpose = !string.IsNullOrEmpty(r.Description) ? r.Description : "Projeto " + (r.Language == "" ? "de software" : r.Language) + " no GitHub.";

                string repoName = slug.Split('/')[1];
                r.SuggestedKey = repoName.ToLowerInvariant();
                r.SuggestedApp = repoName;
                r.SuggestedKind = GuessKind(r);
                r.SuggestedDesc = (r.Purpose.Length > 120 ? r.Purpose.Substring(0, 120) : r.Purpose) + " (" + r.Language + "). Verifique subpastas de cache antes de limpar.";
                r.Ok = true;
            }
            catch (WebException wex)
            {
                HttpWebResponse resp = wex.Response as HttpWebResponse;
                if (resp != null && (int)resp.StatusCode == 404) r.Error = "Repositório não encontrado no GitHub.";
                else if (resp != null && (int)resp.StatusCode == 403) r.Error = "Limite da API do GitHub atingido. Aguarde alguns minutos.";
                else r.Error = "Sem internet ou erro ao consultar o GitHub: " + wex.Message;
            }
            catch (Exception ex) { r.Error = "Erro ao analisar: " + ex.Message; }
            return r;
        }

        static void DetectDependencies(List<string> files, RepoReport r)
        {
            if (files.Contains("package.json")) r.Dependencies.Add("Node.js / npm (package.json)");
            if (files.Contains("requirements.txt") || files.Contains("pyproject.toml") || files.Contains("setup.py")) r.Dependencies.Add("Python / pip");
            if (files.Contains("cargo.toml")) r.Dependencies.Add("Rust / Cargo");
            if (files.Contains("go.mod")) r.Dependencies.Add("Go Modules");
            if (files.Contains("pom.xml") || files.Contains("build.gradle") || files.Contains("build.gradle.kts")) r.Dependencies.Add("Java / Maven ou Gradle");
            if (files.Contains("dockerfile") || files.Contains("docker-compose.yml")) r.Dependencies.Add("Docker");
            if (files.Contains("cmakelists.txt")) r.Dependencies.Add("C/C++ (CMake)");
            foreach (string f in files)
            {
                if (f.EndsWith(".csproj") || f.EndsWith(".sln")) { r.Dependencies.Add(".NET / C# (" + f + ")"); break; }
            }
            if (r.Dependencies.Count == 0 && r.Language != "") r.Dependencies.Add("Stack principal: " + r.Language);
        }

        static string AssessCompatibility(RepoReport r, List<string> files)
        {
            string text = (r.Description + " " + r.ReadmeExcerpt + " " + string.Join(" ", r.Topics.ToArray())).ToLowerInvariant();
            if (r.Language == "C#" || r.Language == "PowerShell" || r.Language == "C++" || text.Contains("windows") || text.Contains("win11") || text.Contains("win10"))
                return "Alta compatibilidade com Windows (nativo / desktop / utilitário Windows).";
            if (files.Contains("package.json") && (text.Contains("electron") || text.Contains("tauri")))
                return "Compatível com Windows (app desktop Electron/Tauri; gera cache em AppData).";
            if (r.Language == "Python" || r.Language == "Rust" || r.Language == "Go" || r.Language == "JavaScript" || r.Language == "TypeScript")
                return "Multiplataforma (roda no Windows com runtime " + r.Language + ").";
            return "Compatibilidade geral a verificar conforme dependências.";
        }

        static string GuessKind(RepoReport r)
        {
            string text = (r.FullName + " " + r.Description + " " + string.Join(" ", r.Topics.ToArray())).ToLowerInvariant();
            if (text.Contains("game") || text.Contains("minecraft") || text.Contains("launcher") || text.Contains("steam")) return "game";
            if (text.Contains("browser") || text.Contains("chromium") || text.Contains("firefox")) return "browser";
            if (text.Contains("ide") || text.Contains("editor") || text.Contains("compiler") || text.Contains("sdk") || text.Contains("cli")) return "dev";
            return "app";
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            return d.TryGetValue(key, out v) && v != null ? v.ToString() : "";
        }
    }
}

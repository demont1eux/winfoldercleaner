using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace WinFolderCleanerApp
{
    public class LogEntry
    {
        public DateTime Time;
        public string Level = "INFO", Module = "", Operation = "", Message = "", Source = "";
        public string Detail = "";   // pilha de erro (linhas seguintes do erro.log)
        public string Stamp { get { return Time == DateTime.MinValue ? "" : Time.ToString("yyyy-MM-dd HH:mm:ss"); } }
    }

    // Lê app.log (atividade) e erro.log (erros) para o visualizador de logs do Histórico.
    // Formato: [data hora] [NÍVEL] [módulo] operação — mensagem  (linhas seguintes = detalhe do erro)
    public static class LogReader
    {
        static readonly Regex Head = new Regex(@"^\[(\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2})\] \[(INFO|ERROR|WARN)\] \[(.*?)\] (.*)$", RegexOptions.Compiled);

        public static List<LogEntry> Parse(string text, string source)
        {
            List<LogEntry> list = new List<LogEntry>();
            if (string.IsNullOrEmpty(text)) return list;
            LogEntry cur = null; StringBuilder det = new StringBuilder();
            Action flush = delegate { if (cur != null) { cur.Detail = det.ToString().Trim(); list.Add(cur); } cur = null; det.Length = 0; };
            foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                Match m = Head.Match(raw);
                if (m.Success)
                {
                    flush();
                    DateTime t; DateTime.TryParse(m.Groups[1].Value, out t);
                    string rest = m.Groups[4].Value, op = rest, msg = "";
                    int i = rest.IndexOf(" — ", StringComparison.Ordinal);
                    if (i >= 0) { op = rest.Substring(0, i); msg = rest.Substring(i + 3); }
                    cur = new LogEntry { Time = t, Level = m.Groups[2].Value, Module = m.Groups[3].Value, Operation = op, Message = msg, Source = source };
                }
                else if (cur != null && raw.Trim() != "") { if (det.Length > 0) det.Append('\n'); det.Append(raw); }
            }
            flush();
            return list;
        }

        static string ReadShared(string path)
        {
            try
            {
                if (!File.Exists(path)) return "";
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8)) return sr.ReadToEnd();
            }
            catch { return ""; }
        }

        // Mais recentes primeiro, de atividade e erros juntos.
        public static List<LogEntry> LoadAll(int max)
        {
            List<LogEntry> all = new List<LogEntry>();
            all.AddRange(Parse(ReadShared(Crash.AppLogPath()), "atividade"));
            all.AddRange(Parse(ReadShared(Crash.LogPath()), "erros"));
            return all.OrderByDescending(e => e.Time).Take(max).ToList();
        }
    }
}

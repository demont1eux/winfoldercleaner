using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace WinFolderCleanerApp
{
    public class HistoryEntry
    {
        public string Id = "";
        public string Timestamp = "";
        public string Category = "";   // Limpeza, Otimização, Restauração, Modo Jogo, Manutenção, Atualização, Saúde
        public string Operation = "";
        public string Target = "";
        public string Result = "";     // Sucesso, Parcial, Erro, Cancelado, Desfeito
        public string Before = "";
        public string After = "";
        public bool Reversible;
        public bool Undone;
        public string UndoType = "";   // "", "optimizer", "reg_hkcu", "recycle_bin"
        public string UndoData = "";
    }

    // Central de histórico e reversão: registra todas as operações relevantes com data,
    // estado anterior/posterior e suporte a desfazer quando tecnicamente possível.
    public static class HistoryLog
    {
        static readonly object sync = new object();
        const int MaxEntries = 500;

        static string FilePath() { return AppPaths.File("history.json"); }

        public static List<HistoryEntry> All()
        {
            lock (sync)
            {
                try
                {
                    string f = FilePath();
                    if (!File.Exists(f)) return new List<HistoryEntry>();
                    string json = File.ReadAllText(f, Encoding.UTF8);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    ser.MaxJsonLength = 16 * 1024 * 1024;
                    List<HistoryEntry> list = ser.Deserialize<List<HistoryEntry>>(json);
                    return list ?? new List<HistoryEntry>();
                }
                catch { return new List<HistoryEntry>(); }
            }
        }

        static void Save(List<HistoryEntry> list)
        {
            try
            {
                string f = FilePath();
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                if (list.Count > MaxEntries) list = list.Take(MaxEntries).ToList();
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = 16 * 1024 * 1024;
                File.WriteAllText(f, ser.Serialize(list), Encoding.UTF8);
            }
            catch { }
        }

        public static void Add(string category, string operation, string target, string result, string before, string after, bool reversible, string undoData, string undoType = "")
        {
            lock (sync)
            {
                List<HistoryEntry> list = All();
                list.Insert(0, new HistoryEntry
                {
                    Id = Guid.NewGuid().ToString("N").Substring(0, 8),
                    Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    Category = category ?? "",
                    Operation = operation ?? "",
                    Target = target ?? "",
                    Result = result ?? "",
                    Before = before ?? "",
                    After = after ?? "",
                    Reversible = reversible,
                    UndoType = undoType ?? "",
                    UndoData = undoData ?? ""
                });
                Save(list);
            }
        }

        public static string Undo(HistoryEntry e)
        {
            if (e == null) return "Item inválido.";
            if (!e.Reversible || e.Undone) return "Esta operação não pode ser desfeita ou já foi desfeita.";

            string err = null;
            try
            {
                if (e.UndoType == "reg_hkcu" && !string.IsNullOrEmpty(e.UndoData))
                {
                    // formato: key|name|oldValue (ou "-" se não existia) separados por ;;
                    string[] items = e.UndoData.Split(new[] { ";;" }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (string item in items)
                    {
                        string[] p = item.Split(new[] { '|' });
                        if (p.Length < 3) continue;
                        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(p[0]))
                        {
                            if (p[2] == "-") k.DeleteValue(p[1], false);
                            else k.SetValue(p[1], int.Parse(p[2]), RegistryValueKind.DWord);
                        }
                    }
                }
                else if (e.UndoType == "power" && !string.IsNullOrEmpty(e.UndoData))
                {
                    ProcessStartInfo si = new ProcessStartInfo("powercfg.exe", "/setactive " + e.UndoData);
                    si.UseShellExecute = false; si.CreateNoWindow = true;
                    using (Process p = Process.Start(si)) { p.WaitForExit(); if (p.ExitCode != 0) err = "Não foi possível restaurar o plano de energia anterior."; }
                }
                else if (e.UndoType == "recycle_bin")
                {
                    Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder") { UseShellExecute = true });
                    return "::OPENED_BIN::";
                }
                else if (e.UndoType == "reg_backup" && !string.IsNullOrEmpty(e.UndoData))
                {
                    if (!File.Exists(e.UndoData)) return "O arquivo de backup .reg não foi encontrado:\n" + e.UndoData;
                    Process.Start(new ProcessStartInfo("regedit.exe", "\"" + e.UndoData + "\"") { UseShellExecute = true });
                    return "::OPENED_REG::";
                }
                else
                {
                    return "Reversão automática indisponível para este tipo de operação.";
                }
            }
            catch (Exception ex) { err = ex.Message; }

            if (err == null)
            {
                lock (sync)
                {
                    List<HistoryEntry> list = All();
                    HistoryEntry match = list.FirstOrDefault(x => x.Id == e.Id);
                    if (match != null) { match.Undone = true; Save(list); }
                }
                Add("Reversão", "Desfeito: " + e.Operation, e.Target, "Sucesso", e.After, e.Before, false, "");
            }
            return err;
        }

        // v3.1: resumo para o topo da tela e limpeza/exportação extra
        public static string Summary(List<HistoryEntry> list)
        {
            if (list == null || list.Count == 0) return "Nenhuma operação registrada ainda";
            int ok = list.Count(e => e.Result == "Sucesso" && !e.Undone), err = list.Count(e => e.Result == "Erro"), rev = list.Count(e => e.Reversible && !e.Undone);
            return list.Count + " operações  ·  " + ok + " com sucesso  ·  " + err + (err == 1 ? " erro" : " erros") + "  ·  " + rev + " reversíveis  ·  última em " + list[0].Timestamp;
        }

        public static void Clear()
        {
            lock (sync) { Save(new List<HistoryEntry>()); }
        }

        public static void ExportJson(string path)
        {
            JavaScriptSerializer ser = new JavaScriptSerializer(); ser.MaxJsonLength = 16 * 1024 * 1024;
            File.WriteAllText(path, ser.Serialize(All()), new UTF8Encoding(true));
        }

        public static void ExportCsv(string path)
        {
            List<HistoryEntry> list = All();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Data;Categoria;Operacao;Alvo;Resultado;Antes;Depois;Reversivel;Desfeito");
            foreach (HistoryEntry e in list)
            {
                sb.AppendLine(string.Join(";", new[]
                {
                    Csv(e.Timestamp), Csv(e.Category), Csv(e.Operation), Csv(e.Target),
                    Csv(e.Result), Csv(e.Before), Csv(e.After),
                    e.Reversible ? "Sim" : "Não", e.Undone ? "Sim" : "Não"
                }));
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        static string Csv(string s)
        {
            if (string.IsNullOrEmpty(s)) return "\"\"";
            return "\"" + s.Replace("\"", "\"\"").Replace("\r", " ").Replace("\n", " ") + "\"";
        }
    }
}

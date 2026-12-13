using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace WinFolderCleanerApp
{
    public class RegValue
    {
        public string Key, Name; public int Value;
        public RegValue(string key, string name, int value) { Key = key; Name = name; Value = value; }
    }

    public class Tweak
    {
        public string Id = "", Title = "", Sub = "", Changes = "";
        public bool Recommended, IsPower;
        public RegValue[] Values = new RegValue[0];
    }

    // Só ajustes do próprio usuário (HKCU) e o plano de energia. Nenhum serviço ou componente do Windows é desativado.
    // O valor anterior é guardado antes de mudar, para o "Desfazer".
    public static class Optimizer
    {
        const string HighPerf = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
        const string Cdm = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";

        static string BackupFile() { return AppPaths.File("otimizacao-backup.txt"); }

        public static bool HasBattery()
        {
            // na dúvida, trata como notebook (não recomenda o plano de alto desempenho)
            try { return (System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus & System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) == 0; }
            catch { return true; }
        }

        public static List<Tweak> All()
        {
            bool battery = HasBattery();
            return new List<Tweak>
            {
                new Tweak { Id = "gamemode", Title = "Ligar o Modo de Jogo do Windows", Sub = "O Windows dá prioridade ao jogo em primeiro plano", Recommended = true,
                    Changes = "Liga a opção que já existe em Configurações > Jogos > Modo de Jogo.",
                    Values = new[] { new RegValue(@"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1) } },
                new Tweak { Id = "suggestions", Title = "Parar apps e sugestões automáticas", Sub = "Impede a instalação silenciosa de apps sugeridos", Recommended = true,
                    Changes = "Desliga sugestões do Iniciar e a instalação automática de apps promovidos.",
                    Values = new[] { new RegValue(Cdm, "SilentInstalledAppsEnabled", 0), new RegValue(Cdm, "SystemPaneSuggestionsEnabled", 0), new RegValue(Cdm, "SubscribedContent-338389Enabled", 0) } },
                new Tweak { Id = "dvr", Title = "Desligar gravação de jogos da Xbox Game Bar", Sub = "Você PERDE a gravação pela Game Bar (NVIDIA e OBS continuam)",
                    Changes = "Desliga a captura em segundo plano da Game Bar. Só marque se você não grava por ela.",
                    Values = new[] { new RegValue(@"System\GameConfigStore", "GameDVR_Enabled", 0),
                        new RegValue(@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0),
                        new RegValue(@"Software\Microsoft\Windows\CurrentVersion\GameDVR", "HistoricalCaptureEnabled", 0) } },
                new Tweak { Id = "transparency", Title = "Desligar transparência", Sub = "Muda o visual; alivia um pouco a placa de vídeo (DWM)",
                    Changes = "Barra de tarefas e menus ficam opacos. Ganho pequeno.",
                    Values = new[] { new RegValue(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0) } },
                new Tweak { Id = "power", Title = "Plano de energia: Alto desempenho", IsPower = true, Recommended = !battery,
                    Sub = battery ? "Notebook detectado: gasta mais bateria e esquenta mais" : "PC de mesa detectado: recomendado",
                    Changes = "Troca o plano de energia ativo. Alguns PCs não têm este plano; nesse caso nada muda." },
            };
        }

        public static bool IsApplied(Tweak t)
        {
            if (!Ctx.IsWindows) return false;
            try
            {
                if (t.IsPower) return ActiveScheme() == HighPerf;
                foreach (RegValue v in t.Values)
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(v.Key))
                    {
                        object o = k == null ? null : k.GetValue(v.Name);
                        if (!(o is int) || (int)o != v.Value) return false;
                    }
                return true;
            }
            catch { return false; }
        }

        static string PowerCfg(string args, out int code)
        {
            ProcessStartInfo si = new ProcessStartInfo("powercfg.exe", args);
            si.UseShellExecute = false; si.RedirectStandardOutput = true; si.CreateNoWindow = true;
            using (Process p = Process.Start(si)) { string s = p.StandardOutput.ReadToEnd(); p.WaitForExit(); code = p.ExitCode; return s; }
        }

        static string ActiveScheme()
        {
            int code; string s = PowerCfg("/getactivescheme", out code);
            Match m = Regex.Match(s, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
            return code == 0 && m.Success ? m.Value.ToLowerInvariant() : "";
        }

        // formato de cada linha:  reg|chave|nome|valorAnterior   (valorAnterior "-" = não existia)   ou   power|guid
        static void Remember(string line, string prefix)
        {
            List<string> lines = File.Exists(BackupFile()) ? File.ReadAllLines(BackupFile()).ToList() : new List<string>();
            if (lines.Any(l => l.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))) return; // mantém o original
            lines.Add(line);
            Directory.CreateDirectory(Path.GetDirectoryName(BackupFile()));
            File.WriteAllLines(BackupFile(), lines.ToArray());
        }

        public static string Apply(Tweak t)
        {
            try
            {
                if (t.IsPower)
                {
                    string old = ActiveScheme();
                    if (old == "") return "não consegui ler o plano atual";
                    if (old == HighPerf) return null;
                    Remember("power|" + old, "power|");
                    int code; PowerCfg("/setactive " + HighPerf, out code);
                    return code == 0 ? null : "este PC não tem o plano Alto desempenho";
                }
                foreach (RegValue v in t.Values)
                    using (RegistryKey k = Registry.CurrentUser.CreateSubKey(v.Key))
                    {
                        object o = k.GetValue(v.Name);
                        if (o != null && k.GetValueKind(v.Name) != RegistryValueKind.DWord) return "valor com formato inesperado, não alterei";
                        string prefix = "reg|" + v.Key + "|" + v.Name + "|";
                        Remember(prefix + (o == null ? "-" : ((int)o).ToString()), prefix);
                        k.SetValue(v.Name, v.Value, RegistryValueKind.DWord);
                    }
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        public static bool CanUndo { get { return File.Exists(BackupFile()); } }

        public static string Undo()
        {
            if (!CanUndo) return null;
            List<string> failed = new List<string>();
            foreach (string line in File.ReadAllLines(BackupFile()))
            {
                string[] p = line.Split(new[] { '|' });
                try
                {
                    if (p[0] == "power") { int code; PowerCfg("/setactive " + p[1], out code); if (code != 0) failed.Add(line); }
                    else if (p[0] == "reg")
                        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(p[1]))
                        {
                            if (p[3] == "-") k.DeleteValue(p[2], false);
                            else k.SetValue(p[2], int.Parse(p[3]), RegistryValueKind.DWord);
                        }
                }
                catch { failed.Add(line); }
            }
            if (failed.Count == 0) { File.Delete(BackupFile()); return null; }
            File.WriteAllLines(BackupFile(), failed.ToArray());
            return failed.Count + " item(ns) não puderam ser restaurados. Tente de novo.";
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace WinFolderCleanerApp
{
    public class OptionalApp
    {
        public string Exe = "", Title = "", Note = "";
        public bool Default, Force; // Force = pode encerrar se não fechar sozinho
    }

    public class RunningApp
    {
        public OptionalApp Info; public long Mem; public string Path = ""; public bool Checked;
    }

    // Lista FIXA de apps opcionais. Só o que está aqui pode ser fechado: nada do Windows, driver ou antivírus.
    public static class GameMode
    {
        static OptionalApp A(string exe, string title, string note, bool def, bool force) { return new OptionalApp { Exe = exe, Title = title, Note = note, Default = def, Force = force }; }

        static readonly OptionalApp[] Known = {
            A("CCXProcess", "Adobe (segundo plano)", "Auxiliar do Creative Cloud", true, true),
            A("AdobeCollabSync", "Adobe Sync", "Sincronização do Acrobat", true, true),
            A("Discord", "Discord", "Desmarcado: você pode estar em chamada", false, true),
            A("Spotify", "Spotify", "A música para", false, true),
            A("ms-teams", "Microsoft Teams", "Você deixa de receber chamadas", false, true),
            A("Skype", "Skype", "Você deixa de receber chamadas", false, true),
            A("slack", "Slack", "Você deixa de receber mensagens", false, true),
            A("Telegram", "Telegram", "Você deixa de receber mensagens", false, true),
            A("steam", "Steam", "Não feche se o jogo for da Steam", false, false),
            A("EpicGamesLauncher", "Epic Games", "Não feche se o jogo for da Epic", false, false),
            A("Battle.net", "Battle.net", "Não feche se o jogo for da Blizzard", false, false),
            A("EADesktop", "EA app", "Não feche se o jogo for da EA", false, false),
            A("chrome", "Google Chrome", "Salve o que estiver fazendo", false, false),
            A("msedge", "Microsoft Edge", "Salve o que estiver fazendo", false, false),
            A("firefox", "Firefox", "Salve o que estiver fazendo", false, false),
            A("opera", "Opera", "Salve o que estiver fazendo", false, false),
            A("brave", "Brave", "Salve o que estiver fazendo", false, false),
            A("OneDrive", "OneDrive", "Pausa a sincronização dos seus arquivos", false, false),
            A("Dropbox", "Dropbox", "Pausa a sincronização", false, false),
            A("GoogleDriveFS", "Google Drive", "Pausa a sincronização", false, false),
        };

        static readonly List<string> closed = new List<string>();
        public static int ClosedCount { get { return closed.Count; } }

        static List<Process> Mine(string exe)
        {
            int session; using (Process me = Process.GetCurrentProcess()) session = me.SessionId;
            List<Process> r = new List<Process>();
            foreach (Process p in Process.GetProcessesByName(exe)) { try { if (p.SessionId == session) r.Add(p); } catch { } }
            return r;
        }

        public static List<RunningApp> Running()
        {
            List<RunningApp> r = new List<RunningApp>();
            foreach (OptionalApp a in Known)
            {
                List<Process> ps = Mine(a.Exe);
                if (ps.Count == 0) continue;
                RunningApp x = new RunningApp { Info = a, Checked = a.Default };
                foreach (Process p in ps)
                {
                    try { x.Mem += p.WorkingSet64; } catch { }
                    if (x.Path == "") { try { x.Path = p.MainModule.FileName; } catch { } }
                }
                r.Add(x);
            }
            return r.OrderByDescending(x => x.Mem).ToList();
        }

        // pede para fechar; só força os apps marcados como Force. Devolve os que continuaram abertos.
        public static List<string> Close(List<RunningApp> apps)
        {
            List<string> still = new List<string>();
            foreach (RunningApp a in apps)
            {
                foreach (Process p in Mine(a.Info.Exe)) { try { if (p.MainWindowHandle != IntPtr.Zero) p.CloseMainWindow(); } catch { } }
                for (int i = 0; i < 12 && Mine(a.Info.Exe).Count > 0; i++) System.Threading.Thread.Sleep(250);
                if (a.Info.Force) foreach (Process p in Mine(a.Info.Exe)) { try { p.Kill(); p.WaitForExit(2000); } catch { } }
                if (Mine(a.Info.Exe).Count > 0) still.Add(a.Info.Title);
                else if (a.Path != "" && !closed.Contains(a.Path)) closed.Add(a.Path);
            }
            return still;
        }

        public static List<string> Reopen()
        {
            List<string> failed = new List<string>();
            foreach (string path in closed.ToList())
            {
                try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = System.IO.Path.GetDirectoryName(path) }); closed.Remove(path); }
                catch { failed.Add(System.IO.Path.GetFileNameWithoutExtension(path)); closed.Remove(path); }
            }
            return failed;
        }

        // ---------------- Perfis individuais de jogos, detecção automática e sessões ----------------
        public class GameProfile
        {
            public string Name = "", Exe = "", HudPreset = "Completa";
            public bool CloseBgApps = true, HighPerfPower = true;
            public int TargetFps;
        }

        public class GameSession
        {
            public string GameName = "", Exe = "", StartedAt = "";
            public int DurationSec;
            public double AvgCpuPct, PeakCpuTempC, PeakGpuTempC;
            public int PeakRamPct;
            public long PeakVramBytes;
        }

        public class DetectedGame
        {
            public string Name = "", Exe = "", Path = "";
            public long MemBytes, VramBytes;
            public bool HasProfile;
        }

        static string ProfilesPath() { return AppPaths.File("game-profiles.json"); }
        static string SessionsPath() { return AppPaths.File("game-sessions.json"); }

        public static List<GameProfile> LoadProfiles()
        {
            try
            {
                string f = ProfilesPath();
                if (!File.Exists(f)) return new List<GameProfile>();
                return new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<List<GameProfile>>(File.ReadAllText(f)) ?? new List<GameProfile>();
            }
            catch { return new List<GameProfile>(); }
        }

        public static void SaveProfile(GameProfile p)
        {
            if (p == null || string.IsNullOrWhiteSpace(p.Exe)) return;
            List<GameProfile> list = LoadProfiles();
            list.RemoveAll(x => string.Equals(x.Exe, p.Exe, StringComparison.OrdinalIgnoreCase));
            list.Insert(0, p);
            string f = ProfilesPath();
            Directory.CreateDirectory(Path.GetDirectoryName(f));
            File.WriteAllText(f, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(list));
        }

        public static List<GameSession> LoadSessions()
        {
            try
            {
                string f = SessionsPath();
                if (!File.Exists(f)) return new List<GameSession>();
                return new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<List<GameSession>>(File.ReadAllText(f)) ?? new List<GameSession>();
            }
            catch { return new List<GameSession>(); }
        }

        public static void RecordSession(GameSession s)
        {
            if (s == null) return;
            List<GameSession> list = LoadSessions();
            list.Insert(0, s);
            if (list.Count > 50) list = list.Take(50).ToList();
            string f = SessionsPath();
            Directory.CreateDirectory(Path.GetDirectoryName(f));
            File.WriteAllText(f, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(list));
        }

        public static List<DetectedGame> DetectRunningGames()
        {
            List<DetectedGame> res = new List<DetectedGame>();
            List<GameProfile> profs = LoadProfiles();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (GpuRow g in SysInfo.Gpu())
                {
                    if (!g.Running || g.Category != "game") continue;
                    string exe = Path.GetFileNameWithoutExtension(g.Name);
                    if (string.IsNullOrEmpty(exe) || !seen.Add(exe)) continue;
                    res.Add(new DetectedGame
                    {
                        Name = string.IsNullOrEmpty(g.Desc) ? exe : g.Desc,
                        Exe = exe,
                        Path = g.Path,
                        VramBytes = g.Vram,
                        HasProfile = profs.Any(p => string.Equals(p.Exe, exe, StringComparison.OrdinalIgnoreCase))
                    });
                }
            }
            catch { }
            return res;
        }
    }
}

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
    public static class SysInfo
    {
        // P/Invoke para ler StartTime e Path de processos com PROCESS_QUERY_LIMITED_INFORMATION (funciona sem admin na maioria dos processos)
        const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetProcessTimes(IntPtr h, out long creation, out long exit, out long kernel, out long user);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder buf, ref int size);

        static void QueryLimited(int pid, ref string path, ref DateTime? start)
        {
            if (!Ctx.IsWindows || pid <= 4) return;
            IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return;
            try
            {
                if (string.IsNullOrEmpty(path))
                {
                    StringBuilder sb = new StringBuilder(512);
                    int sz = sb.Capacity;
                    if (QueryFullProcessImageName(h, 0, sb, ref sz) && sz > 0) path = sb.ToString();
                }
                if (!start.HasValue)
                {
                    long cr, ex, kn, us;
                    if (GetProcessTimes(h, out cr, out ex, out kn, out us) && cr > 0)
                    {
                        try { start = DateTime.FromFileTimeUtc(cr).ToLocalTime(); } catch { }
                    }
                }
            }
            finally { CloseHandle(h); }
        }

        // ----------------------------------------------------------------- classificação unificada (Windows / Driver / Game / Software)
        static readonly HashSet<string> WinNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "System", "Idle", "Registry", "Memory Compression", "Secure System", "smss", "csrss", "wininit", "services", "lsass", "svchost",
            "dwm", "explorer", "sihost", "ctfmon", "taskhostw", "RuntimeBroker", "SearchHost", "SearchIndexer", "SearchApp", "StartMenuExperienceHost",
            "ShellExperienceHost", "TextInputHost", "ApplicationFrameHost", "SystemSettings", "MsMpEng", "NisSrv", "SecurityHealthService",
            "SecurityHealthSystray", "audiodg", "fontdrvhost", "conhost", "dllhost", "WmiPrvSE", "spoolsv", "dasHost", "smartscreen",
            "UserOOBEBroker", "LockApp", "Widgets", "WidgetService", "PhoneExperienceHost", "GameBar", "GameBarFTServer", "ctfmon.exe",
            "dwm.exe", "explorer.exe", "svchost.exe", "csrss.exe", "lsass.exe", "RuntimeBroker.exe", "ShellExperienceHost.exe",
            "StartMenuExperienceHost.exe", "SearchHost.exe", "ApplicationFrameHost.exe"
        };

        static readonly string[] DriverKeys = new string[] {
            "nvidia", "nvcontainer", "nvdisplay", "nvtelemetry", "nvstreamsvc", "geforce",
            "radeon", "amdrsserv", "amdow", "amddvr", "atieclxx", "atiesrxx", "cncmd", "adrenalin",
            "igfx", "intel", "realtek", "rtkaud", "ravbg", "dolby", "nahimic",
            "logi", "lghub", "razer", "synapse", "corsair", "icue", "steelseries", "armoury", "asus", "lenovo", "dell", "synaptics"
        };

        static readonly string[] GameKeys = new string[] {
            "steam", "epicgames", "riot", "valorant", "vanguard", "vgtray", "league", "minecraft", "javaw", "modrinth", "curseforge",
            "prism", "roblox", "fortnite", "eadestop", "eadesktop", "origin", "ubisoft", "upc", "battle.net", "overwolf", "xbox",
            "gamingservices", "retroarch", "dolphin", "pcsx2", "rpcs3", "ryujinx", "yuzu", "cemu", "ppsspp", "playnite", "gog", "itch"
        };

        public static string ClassifyApp(string name, string path)
        {
            string n = (name ?? "").ToLowerInvariant();
            string nNoExt = n.EndsWith(".exe") ? n.Substring(0, n.Length - 4) : n;
            string p = (path ?? "").ToLowerInvariant();
            string win = (Environment.GetEnvironmentVariable("SystemRoot") ?? "C:\\Windows").ToLowerInvariant();

            if (p.Contains("\\driverstore\\")) return "driver";
            foreach (string d in DriverKeys) if (nNoExt.Contains(d) || p.Contains("\\" + d)) return "driver";
            foreach (string g in GameKeys) if (nNoExt.Contains(g) || p.Contains("\\" + g)) return "game";
            if (p.Contains("\\steamapps\\") || p.Contains("\\epic games\\") || p.Contains("\\riot games\\") || p.Contains("\\xboxgames\\") || p.Contains("\\games\\")) return "game";

            if (WinNames.Contains(n) || WinNames.Contains(nNoExt)) return "windows";
            if (p != "" && (p.StartsWith(win + "\\") || p.Contains("\\windowsapps\\microsoft."))) return "windows";
            return "software";
        }

        public static string CategoryLabel(string cat)
        {
            switch (cat)
            {
                case "windows": return "Windows";
                case "driver": return "Driver";
                case "game": return "Jogo";
                default: return "Software";
            }
        }

        static readonly Dictionary<string, string> KnownExeDesc = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "dwm", "Gerenciador de Janelas da Área de Trabalho (Desktop Window Manager). Desenha todas as janelas, transparências, animações e áreas de trabalho na GPU. É normal usar bastante VRAM (principalmente com múltiplos monitores ou resoluções altas). Essencial do Windows — não encerre." },
            { "csrss", "Subsistema de Tempo de Execução Cliente/Servidor do Windows. Gerencia console e janelas do sistema. Essencial — não encerre." },
            { "explorer", "Windows Explorer (barra de tarefas, menu Iniciar, área de trabalho e janelas de pastas)." },
            { "svchost", "Host de Serviços do Windows. Agrupa vários serviços internos do sistema (rede, áudio, Windows Update, etc.)." },
            { "runtimebroker", "Gerencia permissões de aplicativos da Microsoft Store (câmera, microfone, notificações)." },
            { "searchhost", "Pesquisa do Windows (barra de busca do menu Iniciar)." },
            { "startmenuexperiencehost", "Menu Iniciar do Windows." },
            { "shellexperiencehost", "Interface do Windows (calendário, central de ações, notificações)." },
            { "textinputhost", "Teclado virtual, painel de emojis e entrada de texto do Windows." },
            { "applicationframehost", "Moldura das janelas de aplicativos da Microsoft Store." },
            { "msmpeng", "Microsoft Defender Antivirus (proteção em tempo real contra vírus)." },
            { "audiodg", "Isolamento de Gráfico de Áudio do Windows (processa efeitos e som do sistema)." },
            { "nvcontainer", "NVIDIA Container: serviço do driver NVIDIA que controla o painel, overlay e telemetria." },
            { "nvidia share", "NVIDIA ShadowPlay / Overlay (gravação de tela e replay instantâneo)." },
            { "radeonsoftware", "AMD Software: Adrenalin Edition (painel, gravação e perfis da placa Radeon)." },
            { "amdrsserv", "Serviço de host do AMD Radeon Software." },
            { "riotclientservices", "Riot Client: gerencia login, atualizações e inicialização de Valorant e League of Legends." },
        };

        public static string DescribeExe(string nameOrFile)
        {
            string n = Path.GetFileNameWithoutExtension(nameOrFile ?? "");
            string d;
            return KnownExeDesc.TryGetValue(n, out d) ? d : "";
        }

        public static string VramOptimize(string nameOrFile, long vram)
        {
            string n = Path.GetFileNameWithoutExtension(nameOrFile ?? "").ToLowerInvariant();
            if (n == "dwm")
            {
                string why = vram >= (500L << 20)
                    ? "Está alto (" + Fmt.Size(vram) + ") porque o DWM guarda na placa de vídeo as janelas abertas/minimizadas, efeitos de transparência e buffers de cada monitor (principalmente em 144Hz+ ou 2+ monitores)."
                    : "Uso normal do compositor de janelas.";
                return why + "\n\nComo reduzir:\n" +
                    "1. Feche janelas minimizadas que não está usando (navegadores, Discord, Spotify).\n" +
                    "2. Pause papéis de parede animados (Wallpaper Engine / Lively) ao jogar.\n" +
                    "3. Desative transparências: Configurações do Windows › Personalização › Cores › Efeitos de transparência.\n" +
                    "4. Teste alternar 'Agendamento de GPU acelerado por hardware' em Configurações › Sistema › Tela › Elementos gráficos.\n" +
                    "5. Se usa 2+ monitores, desconecte ou reduza a taxa de atualização do secundário quando precisar de mais VRAM.";
            }
            if (n == "chrome" || n == "msedge" || n == "brave" || n == "opera" || n == "firefox")
            {
                return "Navegadores usam VRAM para acelerar vídeos, páginas pesadas e cada aba aberta.\n\nComo reduzir:\n" +
                    "1. Feche abas de vídeo, streams ou mapas 3D em segundo plano.\n" +
                    "2. Ative o modo de economia de memória nas configurações do navegador.\n" +
                    "3. Se joga com pouca VRAM, desative 'Usar aceleração gráfica' nas configurações do navegador.";
            }
            if (n == "discord")
            {
                return "O Discord usa Chromium com aceleração de GPU para animações, GIFs e transmissões.\n\nComo reduzir:\n" +
                    "• Em Configurações do Discord › Avançado, desative 'Aceleração de Hardware' (economiza ~150–400 MB de VRAM).";
            }
            if (n.StartsWith("wallpaper") || n == "lively")
            {
                return "Papel de parede animado mantém shaders/vídeo rodando na GPU o tempo todo.\n\nComo reduzir:\n" +
                    "• Configure para pausar automaticamente quando qualquer aplicativo estiver em tela cheia ou focado.";
            }
            if (n.Contains("nvidia overlay") || n.Contains("nvidia share"))
            {
                return "Por que consome tanta VRAM (" + (vram > 0 ? Fmt.Size(vram) : "1,5–2,5 GB") + ")?\n" +
                    "O novo NVIDIA App roda uma interface Chromium (CEF) e, com o 'Replay Instantâneo' (ShadowPlay) ligado, mantém um buffer circular contínuo de vídeo na VRAM e na RAM.\n\n" +
                    "Como reduzir agora (seguro e reversível):\n" +
                    "1. Pressione Alt+Z e desligue 'Replay Instantâneo' quando não estiver gravando clipes.\n" +
                    "2. Ou abra NVIDIA App › Configurações › Recursos e desative 'Sobreposição da NVIDIA'.\n" +
                    "3. Para ver FPS, temperaturas e uso sem gastar VRAM/RAM, use a HUD leve deste programa.";
            }
            if (n.StartsWith("obs"))
            {
                return "O OBS reserva VRAM para a prévia da cena, filtros e codificação.\n\nComo reduzir:\n" +
                    "• Clique com o botão direito na prévia e desative 'Ativar prévia' quando não estiver ajustando cenas.";
            }
            if (vram >= (512L << 20))
            {
                return "Está usando " + Fmt.Size(vram) + " de VRAM agora. Se estiver faltando memória de vídeo em jogos, feche este app enquanto joga ou reduza a resolução/texturas.";
            }
            return "";
        }

        // ----------------------------------------------------------------- processos
        static readonly Dictionary<int, TimeSpan> lastCpu = new Dictionary<int, TimeSpan>();
        static DateTime lastCpuAt = DateTime.MinValue;

        public static List<ProcInfo> Processes(bool cpu)
        {
            List<ProcInfo> list = new List<ProcInfo>();
            Process[] all; try { all = Process.GetProcesses(); } catch { return list; }
            double elapsed = (DateTime.Now - lastCpuAt).TotalSeconds;
            Dictionary<int, TimeSpan> now = new Dictionary<int, TimeSpan>();
            foreach (Process p in all)
            {
                try
                {
                    ProcInfo i = new ProcInfo(); i.Pid = p.Id; i.Name = p.ProcessName;
                    try { i.Mem = p.WorkingSet64; } catch { }
                    try { i.HasWindow = p.MainWindowHandle != IntPtr.Zero; } catch { }
                    try { i.Path = p.MainModule.FileName; } catch { }
                    try { i.Start = p.StartTime; } catch { }
                    if (string.IsNullOrEmpty(i.Path) || !i.Start.HasValue) QueryLimited(p.Id, ref i.Path, ref i.Start);
                    i.Category = ClassifyApp(i.Name, i.Path);
                    i.Essential = i.Category == "windows" && (WinNames.Contains(i.Name) || (i.Path ?? "").ToLowerInvariant().Contains("\\system32\\"));
                    if (cpu)
                    {
                        try
                        {
                            TimeSpan t = p.TotalProcessorTime; now[p.Id] = t;
                            TimeSpan prev;
                            if (elapsed > 0.2 && elapsed < 30 && lastCpu.TryGetValue(p.Id, out prev)) i.Cpu = Math.Max(0, (t - prev).TotalSeconds / elapsed / Environment.ProcessorCount * 100.0);
                        }
                        catch { }
                    }
                    list.Add(i);
                }
                catch { }
                finally { try { p.Dispose(); } catch { } }
            }
            if (cpu) { lock (lastCpu) { lastCpu.Clear(); foreach (var kv in now) lastCpu[kv.Key] = kv.Value; } lastCpuAt = DateTime.Now; }
            return list;
        }

        // ----------------------------------------------------------------- apps instalados
        public static List<InstalledApp> Installed()
        {
            List<InstalledApp> res = new List<InstalledApp>();
            if (!Ctx.IsWindows) return res;
            string[] paths = new string[] { @"Software\Microsoft\Windows\CurrentVersion\Uninstall", @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" };
            foreach (RegistryKey hive in new RegistryKey[] { Registry.CurrentUser, Registry.LocalMachine })
                foreach (string p in paths)
                {
                    try
                    {
                        using (RegistryKey k = hive.OpenSubKey(p))
                        {
                            if (k == null) continue;
                            foreach (string sn in k.GetSubKeyNames())
                                try
                                {
                                    using (RegistryKey s = k.OpenSubKey(sn))
                                    {
                                        string name = s.GetValue("DisplayName") as string;
                                        if (string.IsNullOrWhiteSpace(name)) continue;
                                        InstalledApp a = new InstalledApp(); a.Name = name.Trim();
                                        a.Location = (s.GetValue("InstallLocation") as string ?? "").Trim().Trim(new[] { '"' });
                                        a.Publisher = s.GetValue("Publisher") as string ?? "";
                                        a.Norm = Ctx.Norm(a.Name); res.Add(a);
                                    }
                                }
                                catch { }
                        }
                    }
                    catch { }
                }
            return res;
        }

        // ----------------------------------------------------------------- UserAssist (última execução de cada .exe)
        static string Rot13(string s)
        {
            char[] a = s.ToCharArray();
            for (int i = 0; i < a.Length; i++)
            {
                char c = a[i];
                if (c >= 'a' && c <= 'z') a[i] = (char)((c - 'a' + 13) % 26 + 'a');
                else if (c >= 'A' && c <= 'Z') a[i] = (char)((c - 'A' + 13) % 26 + 'A');
            }
            return new string(a);
        }

        static string Expand(string p)
        {
            string[][] g = new string[][] {
                new string[] { "{3EB685DB-65F9-4CF6-A03A-E3EF65729F3D}", Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) },
                new string[] { "{F1B32785-6FBA-4FCF-9D55-7B8E7F157091}", Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) },
                new string[] { "{6D809377-6AF0-444B-8957-A3773F02200E}", Environment.GetEnvironmentVariable("ProgramW6432") ?? "" },
                new string[] { "{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}", Environment.GetEnvironmentVariable("ProgramFiles(x86)") ?? "" },
                new string[] { "{905e63b6-c1bf-494e-b29c-65b732d3d21a}", Environment.GetEnvironmentVariable("ProgramFiles") ?? "" },
                new string[] { "{F38BF404-1D43-42F2-9305-67DE0B28FC23}", Environment.GetEnvironmentVariable("SystemRoot") ?? "" },
                new string[] { "{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}", (Environment.GetEnvironmentVariable("SystemRoot") ?? "") + "\\System32" },
                new string[] { "{5E6C858F-0E22-4760-9AFE-EA3317B67173}", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) },
                new string[] { "{374DE290-123F-4565-9164-39C4925E467B}", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "\\Downloads" },
            };
            foreach (string[] x in g) if (p.StartsWith(x[0], StringComparison.OrdinalIgnoreCase)) return x[1] + p.Substring(x[0].Length);
            return p;
        }

        public static List<RunInfo> UserAssist()
        {
            List<RunInfo> res = new List<RunInfo>();
            if (!Ctx.IsWindows) return res;
            foreach (string guid in new string[] { "{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}", "{F4E57C4B-2036-45F0-A9AB-443BCFE33D9F}" })
            {
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist\" + guid + @"\Count"))
                    {
                        if (k == null) continue;
                        foreach (string vn in k.GetValueNames())
                        {
                            byte[] d = k.GetValue(vn) as byte[];
                            if (d == null || d.Length < 68) continue;
                            long ft = BitConverter.ToInt64(d, 60);
                            if (ft <= 0) continue;
                            DateTime t; try { t = DateTime.FromFileTime(ft); } catch { continue; }
                            string path = Expand(Rot13(vn));
                            RunInfo r = new RunInfo(); r.Path = path.ToLowerInvariant(); r.Exe = Path.GetFileName(path); r.Last = t; r.Count = BitConverter.ToInt32(d, 4);
                            res.Add(r);
                        }
                    }
                }
                catch { }
            }
            return res;
        }

        // ----------------------------------------------------------------- inicialização
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ApprovedRun = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        const string ApprovedFolder = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";

        public static string ExeOf(string cmd)
        {
            if (string.IsNullOrWhiteSpace(cmd)) return "";
            cmd = Environment.ExpandEnvironmentVariables(cmd.Trim());
            string exe;
            if (cmd.StartsWith("\"")) { int q = cmd.IndexOf('"', 1); exe = q > 0 ? cmd.Substring(1, q - 1) : cmd.Trim(new[] { '"' }); }
            else
            {
                int i = cmd.ToLowerInvariant().IndexOf(".exe");
                exe = i > 0 ? cmd.Substring(0, i + 4) : cmd.Split(new[] { ' ' })[0];
            }
            return ResolveAppExe(exe);
        }

        public static string ResolveAppExe(string exe)
        {
            if (string.IsNullOrWhiteSpace(exe)) return "";
            exe = exe.Trim().Trim('"');
            try { if (exe.IndexOf('%') >= 0) exe = Environment.ExpandEnvironmentVariables(exe); } catch { }
            try
            {
                if (File.Exists(exe)) return exe;
                string name = Path.GetFileName(exe);
                if (string.IsNullOrEmpty(name)) return exe;
                if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !name.Contains(".")) name += ".exe";
                if (exe.IndexOf('\\') < 0 && exe.IndexOf('/') < 0)
                {
                    string[] dirs = {
                        Environment.SystemDirectory,
                        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps")
                    };
                    foreach (string d in dirs)
                    {
                        if (string.IsNullOrEmpty(d)) continue;
                        string cand = Path.Combine(d, name);
                        if (File.Exists(cand)) return cand;
                    }
                    foreach (RegistryKey root in new[] { Registry.CurrentUser, Registry.LocalMachine })
                    {
                        try
                        {
                            using (RegistryKey ak = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + name))
                            {
                                string val = ak == null ? null : ak.GetValue(null) as string;
                                if (!string.IsNullOrWhiteSpace(val))
                                {
                                    val = Environment.ExpandEnvironmentVariables(val.Trim().Trim('"'));
                                    if (File.Exists(val)) return val;
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return exe;
        }

        static bool IsEnabled(RegistryKey root, string approved, string name)
        {
            try { using (RegistryKey k = root.OpenSubKey(approved)) { byte[] d = k == null ? null : k.GetValue(name) as byte[]; if (d != null && d.Length > 0) return (d[0] & 1) == 0; } } catch { }
            return true;
        }

        public static List<StartupItem> Startup()
        {
            List<StartupItem> res = new List<StartupItem>();
            if (!Ctx.IsWindows) return res;
            foreach (string hv in new string[] { "HKCU", "HKLM" })
            {
                RegistryKey root = hv == "HKCU" ? Registry.CurrentUser : Registry.LocalMachine;
                try
                {
                    using (RegistryKey k = root.OpenSubKey(RunKey))
                    {
                        if (k == null) continue;
                        foreach (string vn in k.GetValueNames())
                        {
                            StartupItem s = new StartupItem(); s.Name = vn; s.Command = Convert.ToString(k.GetValue(vn));
                            s.Source = hv == "HKCU" ? "Registro (só você)" : "Registro (todos os usuários)";
                            s.Key = hv; s.Exe = ExeOf(s.Command); s.Enabled = IsEnabled(root, ApprovedRun, vn);
                            s.Category = ClassifyApp(s.Name, s.Exe);
                            res.Add(s);
                        }
                    }
                }
                catch { }
            }
            foreach (string folder in new string[] { Environment.GetFolderPath(Environment.SpecialFolder.Startup), Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup) })
            {
                try
                {
                    if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) continue;
                    bool user = folder == Environment.GetFolderPath(Environment.SpecialFolder.Startup);
                    foreach (string f in Directory.GetFiles(folder))
                    {
                        if (string.Equals(Path.GetFileName(f), "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                        StartupItem s = new StartupItem(); s.Name = Path.GetFileName(f); s.Command = f; s.Source = user ? "Pasta Inicializar (só você)" : "Pasta Inicializar (todos)";
                        s.Key = (user ? "HKCU" : "HKLM") + "|FOLDER"; s.Exe = f;
                        s.Enabled = IsEnabled(user ? Registry.CurrentUser : Registry.LocalMachine, ApprovedFolder, s.Name);
                        s.Category = ClassifyApp(s.Name, s.Exe);
                        res.Add(s);
                    }
                }
                catch { }
            }
            foreach (StartupItem s in res)
            {
                try { if (File.Exists(s.Exe)) { FileVersionInfo vi = FileVersionInfo.GetVersionInfo(s.Exe); s.Publisher = vi.CompanyName ?? ""; if (!string.IsNullOrWhiteSpace(vi.ProductName) && s.Name.Length < 4) s.Name = vi.ProductName; } } catch { }
            }
            return res;
        }

        public static string SetStartup(StartupItem s, bool enable)
        {
            try
            {
                bool user = s.Key.StartsWith("HKCU");
                RegistryKey root = user ? Registry.CurrentUser : Registry.LocalMachine;
                string path = s.Key.EndsWith("FOLDER") ? ApprovedFolder : ApprovedRun;
                using (RegistryKey k = root.CreateSubKey(path))
                {
                    byte[] d = new byte[12];
                    if (enable) d[0] = 2;
                    else { d[0] = 3; byte[] ft = BitConverter.GetBytes(DateTime.Now.ToFileTime()); Array.Copy(ft, 0, d, 4, 8); }
                    k.SetValue(s.Name, d, RegistryValueKind.Binary);
                }
                s.Enabled = enable; return null;
            }
            catch (Exception ex) { return ex.Message + (s.Key.StartsWith("HKLM") ? "\nItens de \"todos os usuários\" exigem abrir o programa como administrador." : ""); }
        }

        public static string AddStartup(string name, string exePath)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                    k.SetValue(name, "\"" + exePath + "\"", RegistryValueKind.String);
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(ApprovedRun))
                {
                    byte[] d = new byte[12]; d[0] = 2;
                    k.SetValue(name, d, RegistryValueKind.Binary);
                }
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        public static string RemoveStartup(StartupItem s)
        {
            try
            {
                bool user = s.Key.StartsWith("HKCU");
                if (s.Key.EndsWith("FOLDER"))
                {
                    if (File.Exists(s.Command)) File.Delete(s.Command);
                    RegistryKey rootF = user ? Registry.CurrentUser : Registry.LocalMachine;
                    try { using (RegistryKey k = rootF.OpenSubKey(ApprovedFolder, true)) if (k != null) k.DeleteValue(s.Name, false); } catch { }
                    return null;
                }
                RegistryKey root = user ? Registry.CurrentUser : Registry.LocalMachine;
                using (RegistryKey k = root.OpenSubKey(RunKey, true))
                {
                    if (k != null) k.DeleteValue(s.Name, false);
                }
                try { using (RegistryKey k = root.OpenSubKey(ApprovedRun, true)) if (k != null) k.DeleteValue(s.Name, false); } catch { }
                return null;
            }
            catch (Exception ex) { return ex.Message + (s.Key.StartsWith("HKLM") ? "\nItens de \"todos os usuários\" exigem abrir o programa como administrador." : ""); }
        }

        // ----------------------------------------------------------------- GPU
        const string GpuKey = @"Software\Microsoft\DirectX\UserGpuPreferences";

        public static int ParsePref(string v)
        {
            if (v == null) return -1;
            foreach (string part in v.Split(new[] { ';' })) if (part.StartsWith("GpuPreference=")) { int n; if (int.TryParse(part.Substring(14), out n)) return n; }
            return -1;
        }

        public static string SetGpuPref(string exe, int pref)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(GpuKey))
                {
                    if (pref < 0) { k.DeleteValue(exe, false); return null; }
                    string old = k.GetValue(exe) as string ?? "";
                    List<string> keep = old.Split(new[] { ';' }).Where(x => x.Length > 0 && !x.StartsWith("GpuPreference=")).ToList();
                    keep.Insert(0, "GpuPreference=" + pref);
                    k.SetValue(exe, string.Join(";", keep.ToArray()) + ";", RegistryValueKind.String);
                }
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        public static List<GpuRow> Gpu()
        {
            Dictionary<string, GpuRow> map = new Dictionary<string, GpuRow>(StringComparer.OrdinalIgnoreCase);
            if (Ctx.IsWindows)
            {
                try
                {
                    using (RegistryKey k = Registry.CurrentUser.OpenSubKey(GpuKey))
                        if (k != null) foreach (string vn in k.GetValueNames())
                            {
                                GpuRow r = new GpuRow(); r.Path = vn; r.Name = Path.GetFileName(vn); r.Pref = ParsePref(k.GetValue(vn) as string);
                                r.Category = ClassifyApp(r.Name, r.Path);
                                map[vn] = r;
                            }
                }
                catch { }
                try
                {
                    // memória de vídeo usada agora por processo
                    if (PerformanceCounterCategory.Exists("GPU Process Memory"))
                    {
                        PerformanceCounterCategory cat = new PerformanceCounterCategory("GPU Process Memory");
                        Dictionary<int, long> byPid = new Dictionary<int, long>();
                        foreach (string inst in cat.GetInstanceNames())
                        {
                            if (!inst.StartsWith("pid_")) continue;
                            int us = inst.IndexOf('_', 4); int pid; if (us < 0 || !int.TryParse(inst.Substring(4, us - 4), out pid)) continue;
                            try
                            {
                                using (PerformanceCounter pc = new PerformanceCounter("GPU Process Memory", "Dedicated Usage", inst, true))
                                { long v = (long)pc.NextValue(); long cur; byPid.TryGetValue(pid, out cur); byPid[pid] = cur + v; }
                            }
                            catch { }
                        }
                        foreach (ProcInfo p in Processes(false))
                        {
                            long v; if (!byPid.TryGetValue(p.Pid, out v) || v <= 0) continue;
                            string pth = p.Path;
                            if (pth == "" && p.Category == "windows")
                            {
                                string sys32 = Path.Combine(Environment.GetEnvironmentVariable("SystemRoot") ?? "C:\\Windows", "System32", p.Name + ".exe");
                                if (File.Exists(sys32)) pth = sys32;
                            }
                            string key = pth != "" ? pth : p.Name;
                            GpuRow r; if (!map.TryGetValue(key, out r)) { r = new GpuRow(); r.Path = pth; r.Name = p.Name + (p.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? "" : ".exe"); r.Category = p.Category; map[key] = r; }
                            if (r.Desc == "") r.Desc = DescribeExe(r.Name);
                            r.Vram += v; r.Running = true; r.Pid = p.Pid;
                        }
                    }
                }
                catch { }
            }
            foreach (GpuRow r in map.Values) if (r.Desc == "") r.Desc = DescribeExe(r.Name);
            return map.Values.ToList();
        }

        // ----------------------------------------------------------------- Lixeira do Windows
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHQueryRecycleBin(string pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHEmptyRecycleBin(IntPtr hwnd, string pszRootPath, uint dwFlags);

        public static void QueryRecycleBin(out long bytes, out long items)
        {
            bytes = 0; items = 0;
            if (!Ctx.IsWindows) return;
            try
            {
                SHQUERYRBINFO info = new SHQUERYRBINFO();
                info.cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO));
                if (SHQueryRecycleBin(null, ref info) == 0) { bytes = info.i64Size; items = info.i64NumItems; }
            }
            catch { }
        }

        public static string EmptyRecycleBin()
        {
            if (!Ctx.IsWindows) return null;
            try
            {
                int hr = SHEmptyRecycleBin(IntPtr.Zero, null, 1 | 2 | 4);
                return hr == 0 || hr == unchecked((int)0x8000FFFF) ? null : "Código " + hr;
            }
            catch (Exception ex) { return ex.Message; }
        }
    }
}

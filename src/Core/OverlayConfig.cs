using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace WinFolderCleanerApp
{
    public class OverlayConfig
    {
        public string ProfileName = "Completa";
        public string Preset = "Completa";
        public string Corner = "TopLeft"; // TopLeft, TopRight, BottomLeft, BottomRight, Custom
        public int PosX = 20, PosY = 20;
        public bool Horizontal;
        public bool UnlockedDrag; // false = click-through sobre jogos; true = arrastável
        public int OpacityPct = 86;
        public float FontSize = 10f;
        public int Spacing = 4;
        public int Padding = 10;
        public string FontFamily = "Consolas"; // Consolas, Segoe UI
        public string AccentName = "Ciano";    // Ciano, Verde, Ambar, Coral, Branco, Roxo

        // v2.2: FPS e frame time passam a ser MEDIDOS (ETW/Present). "ShowRefreshFps" agora é só a taxa de atualização da tela (Hz).
        public int ConfigVersion = 2;
        public bool ShowFps = true, ShowFpsLow = true, ShowFrameGraph, ShowTarget;
        public bool ShowRefreshFps = true, ShowFrameTime = true;
        public int RefreshMs = 250;                 // intervalo de atualização da HUD (250 a 2000 ms)
        public bool HotkeyEnabled = true;
        public string Hotkey = "Ctrl+Alt+F10";      // mostra/oculta a HUD, mesmo com o jogo em primeiro plano
        public bool RunElevated;                    // FPS real exige administrador
        public bool AutoStart;                      // iniciar a HUD ao entrar no Windows
        public int MonitorIndex;                    // 0 = monitor principal
        public bool ShowCpu = true, ShowCpuTemp = true, ShowCpuClock = true;
        public bool ShowGpu = true, ShowGpuTemp = true, ShowGpuClock = true, ShowVram = true;
        public bool ShowRam = true, ShowDiskTemp = false, ShowUptime = false, ShowClock = true;
        // v2.3
        public bool ShowCoreBars, ShowCoreList, ShowCoreTemp;     // por thread lógica (uso/clock) e por núcleo físico (temperatura)
        public bool ShowGpuPower, ShowGpuFan, ShowNet, ShowDiskActivity;
        public string MetricOrder = "FPS,GPU,VRAM,CPU,RAM,DISCO,REDE,SSD,TEMPO,HORA";
        // v3.1: estilo e personalização (os padrões reproduzem o visual da 3.0)
        public string BgStyle = "Vidro";           // Vidro (translúcido), Solido (opaco) ou SemFundo (só texto com sombra)
        public int CornerRadius = 8;               // 0 a 20
        public bool ShowBorder = true;
        public int ScalePct = 100;                 // 70 a 200: escala tudo de uma vez (fonte, espaços, gráficos)
        public string AccentHex = "";              // "#RRGGBB"; vale quando AccentName = "Personalizada"
        public bool ColorByLoad = true;            // verde/âmbar/vermelho por carga e temperatura
        public bool ShowHeader = true, ShowDots = true, ShowLoadBars = true;
        public bool ShowSparklines = true;         // mini-gráfico do histórico recente de CPU/GPU/VRAM/RAM (modo vertical)
        public int Smoothing = 1;                  // 0 = valores crus, 1 = leve, 2 = média (só percentuais de uso; FPS e temperaturas nunca são suavizados)
        // v4.2: personalização estilo Afterburner / contorno no modo Sem fundo / métricas extras
        public bool ShowAccentBar = true;
        public bool ShowGpuMemClock, ShowVramPct;
        public int TextShadow = 1;                 // 0 = sem sombra, 1 = sombra simples, 2 = contorno nítido (ideal para Sem fundo)
        public int TempWarnC = 72, TempCritC = 85;
        public float Fs() { return Math.Max(8f, Math.Min(26f, FontSize * Math.Max(70, Math.Min(200, ScalePct)) / 100f)); }
        public bool NeedsDetail() { return ShowCoreBars || ShowCoreList || ShowCoreTemp || ShowGpuPower || ShowGpuFan || ShowNet || ShowDiskActivity; }

        static string FilePath() { return AppPaths.File("overlay.json"); }
        static string ProfilesPath() { return AppPaths.File("hud-profiles.json"); }

        public static OverlayConfig Load()
        {
            try
            {
                string f = FilePath();
                if (File.Exists(f))
                {
                    OverlayConfig c = FromJson(File.ReadAllText(f, Encoding.UTF8));
                    if (c != null) return c;
                }
            }
            catch (Exception ex) { Crash.Log("HUD", "LoadConfig", ex); }
            return new OverlayConfig();
        }

        public void Save()
        {
            try
            {
                string f = FilePath();
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                WriteAtomic(f, new JavaScriptSerializer().Serialize(this));
                HudHost.SignalReload();
            }
            catch (Exception ex) { Crash.Log("HUD", "SaveConfig", ex); }
        }

        // O campo ConfigVersion nasce como 2 no construtor, então um JSON antigo (sem o campo) pareceria já migrado.
        // Por isso a presença da chave no texto é o que decide se a migração roda.
        public static OverlayConfig FromJson(string json)
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            Dictionary<string, object> raw = js.Deserialize<Dictionary<string, object>>(json);
            OverlayConfig c = js.Deserialize<OverlayConfig>(json);
            if (c == null) return null;
            if (raw == null || !raw.ContainsKey("ConfigVersion")) c.ConfigVersion = 0;
            c.Migrate(); c.Sanitize();
            return c;
        }

        public static Dictionary<string, OverlayConfig> ProfilesFromJson(string json)
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            Dictionary<string, Dictionary<string, object>> raw = js.Deserialize<Dictionary<string, Dictionary<string, object>>>(json);
            if (raw == null) return null;
            Dictionary<string, OverlayConfig> res = new Dictionary<string, OverlayConfig>();
            foreach (KeyValuePair<string, Dictionary<string, object>> kv in raw)
            {
                OverlayConfig c = FromJson(js.Serialize(kv.Value));
                if (c != null) res[kv.Key] = c;
            }
            return res;
        }

        // O processo da HUD observa este arquivo: grava num temporário e troca, para ele nunca ler um JSON pela metade.
        public static void WriteAtomic(string path, string text)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text, Encoding.UTF8);
            if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
        }

        // Configurações salvas por versões anteriores: "FPS / Taxa Tela" mostrava a taxa do monitor e o "FRAME" era 1000/Hz.
        // Na 2.2 o FPS é medido de verdade; quem tinha o item ligado passa a ver o FPS real.
        public void Migrate()
        {
            if (ConfigVersion >= 2) return;
            ShowFps = ShowRefreshFps;
            ShowFpsLow = ShowFrameTime;
            ConfigVersion = 2;
        }

        public void Sanitize()
        {
            RefreshMs = Math.Max(100, Math.Min(2000, RefreshMs));
            Smoothing = Math.Max(0, Math.Min(2, Smoothing));
            OpacityPct = Math.Max(40, Math.Min(96, OpacityPct));
            FontSize = Math.Max(8f, Math.Min(16f, FontSize));
            if (MonitorIndex < 0) MonitorIndex = 0;
            if (string.IsNullOrEmpty(Hotkey)) Hotkey = "Ctrl+Alt+F10";
            CornerRadius = Math.Max(0, Math.Min(20, CornerRadius));
            ScalePct = Math.Max(70, Math.Min(200, ScalePct));
            if (BgStyle != "Vidro" && BgStyle != "Solido" && BgStyle != "SemFundo") BgStyle = "Vidro";
            if (AccentHex == null) AccentHex = "";
            TextShadow = Math.Max(0, Math.Min(2, TextShadow));
            TempWarnC = Math.Max(50, Math.Min(90, TempWarnC));
            TempCritC = Math.Max(TempWarnC + 5, Math.Min(105, TempCritC));
        }

        public static Dictionary<string, OverlayConfig> LoadProfiles()
        {
            try
            {
                string f = ProfilesPath();
                if (File.Exists(f))
                {
                    var d = ProfilesFromJson(File.ReadAllText(f, Encoding.UTF8));
                    if (d != null) return d;
                }
            }
            catch (Exception ex) { Crash.Log("HUD", "LoadProfiles", ex); }
            return new Dictionary<string, OverlayConfig>();
        }

        public static void SaveProfile(string name, OverlayConfig cfg)
        {
            if (string.IsNullOrEmpty(name)) return;
            try
            {
                var d = LoadProfiles();
                cfg.ProfileName = name;
                d[name] = cfg;
                string f = ProfilesPath();
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                WriteAtomic(f, new JavaScriptSerializer().Serialize(d));
            }
            catch (Exception ex) { Crash.Log("HUD", "SaveProfile", ex); }
        }

        public void ResetDefaults()
        {
            Corner = "TopLeft"; PosX = 20; PosY = 20;
            Horizontal = false; UnlockedDrag = false;
            OpacityPct = 86; FontSize = 10f; Spacing = 4; Padding = 10;
            FontFamily = "Consolas"; AccentName = "Ciano";
            BgStyle = "Vidro"; CornerRadius = 8; ShowBorder = true; ScalePct = 100; AccentHex = "";
            ColorByLoad = true; ShowHeader = true; ShowDots = true; ShowLoadBars = true; ShowSparklines = true; Smoothing = 1;
            ShowAccentBar = true; ShowGpuMemClock = false; ShowVramPct = false; TextShadow = 1; TempWarnC = 72; TempCritC = 85;
            ApplyPreset("Completa");
        }

        public void ApplyPreset(string name)
        {
            Preset = name;
            BgStyle = "Vidro"; TextShadow = 1;
            if (AccentName != "Personalizada" || string.IsNullOrEmpty(AccentHex)) AccentName = "Ciano";
            FontFamily = "Consolas"; FontSize = 10f; Spacing = 4; Padding = 10;
            ShowBorder = true; ColorByLoad = true;
            ShowHeader = true; ShowAccentBar = true; ShowDots = true; ShowLoadBars = true; ShowSparklines = true;
            ShowCoreBars = ShowCoreList = ShowCoreTemp = ShowGpuPower = ShowGpuFan = ShowNet = ShowDiskActivity = ShowGpuMemClock = ShowVramPct = false;
            if (name == "Afterburner")
            {
                Horizontal = false; Spacing = 2; Padding = 8; FontSize = 10.5f; FontFamily = "Consolas";
                BgStyle = "SemFundo"; AccentName = "Laranja"; TextShadow = 2;
                ShowHeader = false; ShowAccentBar = false; ShowDots = false; ShowLoadBars = false; ShowSparklines = false;
                ShowFps = true; ShowFpsLow = true; ShowFrameTime = true; ShowFrameGraph = false; ShowRefreshFps = false; ShowTarget = false;
                ShowCpu = true; ShowCpuTemp = true; ShowCpuClock = true;
                ShowGpu = true; ShowGpuTemp = true; ShowGpuClock = true; ShowGpuPower = true; ShowVram = true; ShowVramPct = true;
                ShowRam = true; ShowDiskTemp = false; ShowUptime = false; ShowClock = false;
                return;
            }
            if (name == "Compacta")
            {
                Horizontal = true; Spacing = 6; Padding = 8; FontSize = 9.5f;
                ShowFps = true; ShowFpsLow = false; ShowFrameGraph = false; ShowRefreshFps = false; ShowFrameTime = false;
                ShowCpu = true; ShowCpuTemp = true; ShowCpuClock = false;
                ShowGpu = true; ShowGpuTemp = true; ShowGpuClock = false; ShowVram = true;
                ShowRam = true; ShowDiskTemp = false; ShowUptime = false; ShowClock = false;
            }
            else if (name == "Completa")
            {
                Horizontal = false; Spacing = 4; Padding = 10; FontSize = 10f;
                ShowFps = true; ShowFpsLow = true; ShowFrameGraph = true; ShowRefreshFps = true; ShowFrameTime = true;
                ShowCpu = true; ShowCpuTemp = true; ShowCpuClock = true;
                ShowGpu = true; ShowGpuTemp = true; ShowGpuClock = true; ShowVram = true;
                ShowRam = true; ShowDiskTemp = true; ShowUptime = true; ShowClock = true;
                ShowCoreBars = true; ShowCoreList = false; ShowCoreTemp = false; ShowGpuPower = true; ShowGpuFan = false; ShowNet = false; ShowDiskActivity = false;
            }
            else if (name == "Streamer")
            {
                // vertical, limpa e legível sobre a imagem do jogo: FPS, quedas (1% low), gráfico e temperaturas
                Horizontal = false; Spacing = 5; Padding = 10; FontSize = 11f; ShowHeader = false;
                ShowFps = true; ShowFpsLow = true; ShowFrameGraph = true; ShowRefreshFps = false; ShowFrameTime = false;
                ShowCpu = true; ShowCpuTemp = true; ShowCpuClock = false;
                ShowGpu = true; ShowGpuTemp = true; ShowGpuClock = false; ShowVram = true;
                ShowRam = false; ShowDiskTemp = false; ShowUptime = false; ShowClock = false;
            }
            else if (name == "Competitivo")
            {
                // uma linha fina no topo, só o que importa em partida: FPS, 1% low, tempo de quadro, GPU e CPU
                Horizontal = true; Spacing = 4; Padding = 6; FontSize = 9.5f; ShowHeader = false;
                ShowFps = true; ShowFpsLow = true; ShowFrameGraph = false; ShowRefreshFps = false; ShowFrameTime = true;
                ShowCpu = true; ShowCpuTemp = false; ShowCpuClock = false;
                ShowGpu = true; ShowGpuTemp = true; ShowGpuClock = false; ShowVram = false;
                ShowRam = false; ShowDiskTemp = false; ShowUptime = false; ShowClock = false;
            }
            else if (name == "Minimalista")
            {
                Horizontal = false; Spacing = 3; Padding = 8; FontSize = 9.5f;
                ShowFps = true; ShowFpsLow = false; ShowFrameGraph = false; ShowRefreshFps = false; ShowFrameTime = false;
                ShowCpu = true; ShowCpuTemp = true; ShowCpuClock = false;
                ShowGpu = true; ShowGpuTemp = true; ShowGpuClock = false; ShowVram = false;
                ShowRam = true; ShowDiskTemp = false; ShowUptime = false; ShowClock = false;
            }
        }

        public static bool TryParseHex(string hex, out Color c)
        {
            c = Color.Empty;
            if (string.IsNullOrEmpty(hex)) return false;
            string h = hex.Trim().TrimStart('#');
            if (h.Length != 6) return false;
            int v;
            if (!int.TryParse(h, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out v)) return false;
            c = Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255);
            return true;
        }

        public Color AccentColor()
        {
            switch (AccentName)
            {
                case "Personalizada": { Color cc; return TryParseHex(AccentHex, out cc) ? cc : Theme.Accent; }
                case "Lima": return Color.FromArgb(132, 204, 22);
                case "Laranja": return Color.FromArgb(249, 115, 22);
                case "Rosa": return Color.FromArgb(236, 72, 153);
                case "Verde": return Theme.Green;
                case "Ambar": return Theme.Amber;
                case "Coral": return Theme.Red;
                case "Branco": return Theme.Text;
                case "Roxo": return Theme.Purple;
                default: return Theme.Accent;
            }
        }
    }

    // Atalho global da HUD ("Ctrl+Alt+F10"): conversão pura para modificadores/tecla virtual do RegisterHotKey.
    public static class HotkeySpec
    {
        public const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8;

        public static bool TryParse(string text, out uint mods, out uint vk)
        {
            mods = 0; vk = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string[] parts = text.Split('+');
            foreach (string raw in parts)
            {
                string t = raw.Trim().ToLowerInvariant();
                if (t == "ctrl" || t == "control") mods |= MOD_CONTROL;
                else if (t == "alt") mods |= MOD_ALT;
                else if (t == "shift") mods |= MOD_SHIFT;
                else if (t == "win") mods |= MOD_WIN;
                else
                {
                    if (vk != 0) return false;                   // duas teclas principais
                    if (t.Length >= 2 && t[0] == 'f')
                    {
                        int n; if (int.TryParse(t.Substring(1), out n) && n >= 1 && n <= 24) { vk = (uint)(0x70 + n - 1); continue; }
                    }
                    if (t.Length == 1 && ((t[0] >= 'a' && t[0] <= 'z') || (t[0] >= '0' && t[0] <= '9'))) { vk = (uint)char.ToUpperInvariant(t[0]); continue; }
                    return false;
                }
            }
            // exige ao menos um modificador: uma tecla solta como atalho global atrapalharia o uso normal do teclado
            return vk != 0 && mods != 0;
        }
    }
}

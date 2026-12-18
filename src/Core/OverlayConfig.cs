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
            RefreshMs = Math.Max(250, Math.Min(2000, RefreshMs));
            OpacityPct = Math.Max(40, Math.Min(96, OpacityPct));
            FontSize = Math.Max(8f, Math.Min(16f, FontSize));
            if (MonitorIndex < 0) MonitorIndex = 0;
            if (string.IsNullOrEmpty(Hotkey)) Hotkey = "Ctrl+Alt+F10";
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
            ApplyPreset("Completa");
        }

        public void ApplyPreset(string name)
        {
            Preset = name;
            ShowCoreBars = ShowCoreList = ShowCoreTemp = ShowGpuPower = ShowGpuFan = ShowNet = ShowDiskActivity = false;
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
            else if (name == "Minimalista")
            {
                Horizontal = false; Spacing = 3; Padding = 8; FontSize = 9.5f;
                ShowFps = true; ShowFpsLow = false; ShowFrameGraph = false; ShowRefreshFps = false; ShowFrameTime = false;
                ShowCpu = true; ShowCpuTemp = true; ShowCpuClock = false;
                ShowGpu = true; ShowGpuTemp = true; ShowGpuClock = false; ShowVram = false;
                ShowRam = true; ShowDiskTemp = false; ShowUptime = false; ShowClock = false;
            }
        }

        public Color AccentColor()
        {
            switch (AccentName)
            {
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

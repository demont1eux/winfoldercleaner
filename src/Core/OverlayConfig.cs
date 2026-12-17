using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace WinFolderCleanerApp
{
    public class OverlayConfig
    {
        public string Preset = "Gamer Completo";
        public string Corner = "TopLeft"; // TopLeft, TopRight, BottomLeft, BottomRight
        public bool Horizontal;
        public int OpacityPct = 82;
        public float FontSize = 10f;
        public string AccentName = "Ciano"; // Ciano, Verde, Ambar, Coral, Branco

        public bool ShowCpu = true, ShowCpuTemp = true, ShowCpuClock = true;
        public bool ShowGpu = true, ShowGpuTemp = true, ShowVram = true;
        public bool ShowRam = true, ShowDiskTemp = false, ShowRefreshFps = true, ShowClock = true;

        static string FilePath() { return AppPaths.File("overlay.json"); }

        public static OverlayConfig Load()
        {
            try
            {
                string f = FilePath();
                if (File.Exists(f))
                {
                    OverlayConfig c = new JavaScriptSerializer().Deserialize<OverlayConfig>(File.ReadAllText(f, Encoding.UTF8));
                    if (c != null) return c;
                }
            }
            catch { }
            return new OverlayConfig();
        }

        public void Save()
        {
            try
            {
                string f = FilePath();
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.WriteAllText(f, new JavaScriptSerializer().Serialize(this), Encoding.UTF8);
            }
            catch { }
        }

        public void ApplyPreset(string name)
        {
            Preset = name;
            if (name == "Minimalista")
            {
                Horizontal = false;
                ShowCpu = true; ShowCpuTemp = true; ShowCpuClock = false;
                ShowGpu = true; ShowGpuTemp = true; ShowVram = false;
                ShowRam = true; ShowDiskTemp = false; ShowRefreshFps = true; ShowClock = false;
            }
            else if (name == "Gamer Completo")
            {
                Horizontal = false;
                ShowCpu = true; ShowCpuTemp = true; ShowCpuClock = true;
                ShowGpu = true; ShowGpuTemp = true; ShowVram = true;
                ShowRam = true; ShowDiskTemp = false; ShowRefreshFps = true; ShowClock = true;
            }
            else if (name == "Barra Compacta (Horizontal)")
            {
                Horizontal = true;
                ShowCpu = true; ShowCpuTemp = true; ShowCpuClock = false;
                ShowGpu = true; ShowGpuTemp = true; ShowVram = true;
                ShowRam = true; ShowDiskTemp = false; ShowRefreshFps = true; ShowClock = false;
            }
            else if (name == "Diagnóstico Térmico")
            {
                Horizontal = false;
                ShowCpu = true; ShowCpuTemp = true; ShowCpuClock = true;
                ShowGpu = false; ShowGpuTemp = true; ShowVram = false;
                ShowRam = false; ShowDiskTemp = true; ShowRefreshFps = false; ShowClock = true;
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
                default: return Theme.Accent;
            }
        }
    }
}

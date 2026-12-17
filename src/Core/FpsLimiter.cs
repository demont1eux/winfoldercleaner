using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace WinFolderCleanerApp
{
    public class FpsLimiterStatus
    {
        public bool RtssInstalled;
        public string RtssProfilePath = "";
        public int CurrentRtssLimit; // 0 = ilimitado
        public int MonitorHz;
    }

    // Gerenciador seguro de limite de FPS:
    // Integra-se com o RivaTuner Statistics Server (RTSS) quando instalado (sem injetar DLLs próprias
    // que causariam conflito com anti-cheats) e lê a taxa de atualização nativa do monitor.
    public static class FpsLimiter
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public ushort dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public uint dmFields;
            public int dmPositionX, dmPositionY;
            public uint dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public ushort dmLogPixels;
            public uint dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool EnumDisplaySettings(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

        public static int GetMonitorHz()
        {
            try
            {
                DEVMODE dm = new DEVMODE { dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODE)) };
                if (EnumDisplaySettings(null, -1, ref dm) && dm.dmDisplayFrequency > 0)
                    return (int)dm.dmDisplayFrequency;
            }
            catch { }
            return 60;
        }

        public static string FindRtssGlobalProfile()
        {
            string[] candidates = {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"RivaTuner Statistics Server\Profiles\Global"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"RivaTuner Statistics Server\Profiles\Global")
            };
            foreach (string c in candidates) if (File.Exists(c)) return c;
            return "";
        }

        public static FpsLimiterStatus GetStatus()
        {
            FpsLimiterStatus st = new FpsLimiterStatus { MonitorHz = GetMonitorHz() };
            string p = FindRtssGlobalProfile();
            if (p != "")
            {
                st.RtssInstalled = true;
                st.RtssProfilePath = p;
                try
                {
                    foreach (string line in File.ReadAllLines(p))
                    {
                        if (line.StartsWith("Limit=", StringComparison.OrdinalIgnoreCase))
                        {
                            int val;
                            if (int.TryParse(line.Substring(6).Trim(), out val)) st.CurrentRtssLimit = val;
                            break;
                        }
                    }
                }
                catch { }
            }
            return st;
        }

        public static string SetRtssLimit(int fps)
        {
            FpsLimiterStatus st = GetStatus();
            if (!st.RtssInstalled)
                return "RivaTuner Statistics Server (RTSS) não encontrado neste PC.\n\nPara limitar FPS em jogos com segurança contra anti-cheats, recomendamos usar o limitador nativo do driver (Painel NVIDIA / AMD Adrenalin) ou instalar o RTSS.";

            try
            {
                List<string> lines = new List<string>(File.ReadAllLines(st.RtssProfilePath, Encoding.Default));
                int oldLimit = st.CurrentRtssLimit;
                bool found = false, inFramerate = false;
                for (int i = 0; i < lines.Count; i++)
                {
                    string t = lines[i].Trim();
                    if (t.StartsWith("[")) inFramerate = t.Equals("[Framerate]", StringComparison.OrdinalIgnoreCase);
                    if (inFramerate && t.StartsWith("Limit=", StringComparison.OrdinalIgnoreCase))
                    {
                        lines[i] = "Limit=" + Math.Max(0, fps);
                        found = true;
                        break;
                    }
                }
                if (!found)
                {
                    int idx = lines.FindIndex(l => l.Trim().Equals("[Framerate]", StringComparison.OrdinalIgnoreCase));
                    if (idx >= 0) lines.Insert(idx + 1, "Limit=" + Math.Max(0, fps));
                    else { lines.Add("[Framerate]"); lines.Add("Limit=" + Math.Max(0, fps)); }
                }
                File.WriteAllLines(st.RtssProfilePath, lines.ToArray(), Encoding.Default);
                HistoryLog.Add("Modo Gamer", "Limite de FPS (RTSS)", "Perfil Global RTSS", "Sucesso", oldLimit + " FPS", fps == 0 ? "Ilimitado" : fps + " FPS", false, "");
                return null;
            }
            catch (Exception ex) { return "Não foi possível gravar o perfil do RTSS (tente executar como Administrador): " + ex.Message; }
        }
    }
}

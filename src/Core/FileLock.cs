using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace WinFolderCleanerApp
{
    public class Locker
    {
        public int Pid; public string Name = "", Service = "", Kind = ""; public bool Critical;
    }

    // v3.5: "Quem está usando isto?". Usa o Gerenciador de Reinicialização (Restart Manager) do Windows,
    // a mesma API do instalador, que acha os processos que mantêm um arquivo aberto sem exigir administrador.
    // Só consulta: nunca fecha nada sozinho.
    public static class FileLock
    {
        const int MaxFiles = 3000;      // limite ao varrer uma pasta, para o disco inteiro não travar a tela
        const int Batch = 200;
        const int ErrorMoreData = 234;

        // RM_APP_TYPE
        public static string KindName(int appType)
        {
            switch (appType)
            {
                case 1: return "App com janela";
                case 2: return "App (janela secundária)";
                case 3: return "Serviço do Windows";
                case 4: return "Explorer";
                case 5: return "Console";
                case 1000: return "Processo crítico do sistema";
                default: return "Processo";
            }
        }
        // Nunca sugerimos encerrar: o Windows precisa deles (serviços, Explorer e processos críticos).
        public static bool IsCritical(int appType) { return appType == 3 || appType == 4 || appType == 1000; }

        // Lista os arquivos a consultar (um arquivo vira ele mesmo; pasta é varrida sem seguir atalhos/junções).
        public static List<string> Collect(string path, int max, out bool truncated)
        {
            truncated = false;
            List<string> r = new List<string>();
            if (string.IsNullOrEmpty(path)) return r;
            if (File.Exists(path)) { r.Add(path); return r; }
            if (!Directory.Exists(path)) return r;
            Stack<string> st = new Stack<string>(); st.Push(path);
            while (st.Count > 0)
            {
                string d = st.Pop();
                try { foreach (string sub in Directory.GetDirectories(d)) if (!Guard.IsLink(sub)) st.Push(sub); } catch { }
                try
                {
                    foreach (string f in Directory.GetFiles(d))
                    {
                        if (r.Count >= max) { truncated = true; return r; }
                        r.Add(f);
                    }
                }
                catch { }
            }
            return r;
        }

        public static List<Locker> Find(string path, out int checkedFiles, out bool truncated)
        {
            List<string> files = Collect(path, MaxFiles, out truncated);
            checkedFiles = files.Count;
            return FindFiles(files);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct RM_UNIQUE_PROCESS { public int dwProcessId; public System.Runtime.InteropServices.ComTypes.FILETIME ProcessStartTime; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct RM_PROCESS_INFO
        {
            public RM_UNIQUE_PROCESS Process;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strAppName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string strServiceShortName;
            public int ApplicationType; public uint AppStatus; public uint TSSessionId;
            [MarshalAs(UnmanagedType.Bool)] public bool bRestartable;
        }

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] static extern int RmStartSession(out uint handle, int flags, StringBuilder key);
        [DllImport("rstrtmgr.dll")] static extern int RmEndSession(uint handle);
        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        static extern int RmRegisterResources(uint handle, uint nFiles, string[] files, uint nApps, RM_UNIQUE_PROCESS[] apps, uint nServices, string[] services);
        [DllImport("rstrtmgr.dll")]
        static extern int RmGetList(uint handle, out uint needed, ref uint count, [In, Out] RM_PROCESS_INFO[] info, ref uint reasons);

        public static List<Locker> FindFiles(IList<string> files)
        {
            List<Locker> result = new List<Locker>();
            if (!Ctx.IsWindows || files == null || files.Count == 0) return result;
            uint h; StringBuilder key = new StringBuilder(33);
            if (RmStartSession(out h, 0, key) != 0) return result;
            try
            {
                for (int i = 0; i < files.Count; i += Batch)
                {
                    string[] chunk = files.Skip(i).Take(Batch).ToArray();
                    if (RmRegisterResources(h, (uint)chunk.Length, chunk, 0, null, 0, null) != 0) continue;
                }
                uint needed = 0, count = 0, reasons = 0;
                int rc = RmGetList(h, out needed, ref count, null, ref reasons);
                for (int tries = 0; rc == ErrorMoreData && tries < 4; tries++)
                {
                    RM_PROCESS_INFO[] info = new RM_PROCESS_INFO[needed + 4];
                    count = (uint)info.Length;
                    rc = RmGetList(h, out needed, ref count, info, ref reasons);
                    if (rc == 0)
                    {
                        int me = System.Diagnostics.Process.GetCurrentProcess().Id;
                        for (int k = 0; k < count; k++)
                        {
                            RM_PROCESS_INFO p = info[k];
                            int pid = p.Process.dwProcessId;
                            if (pid == me || result.Any(x => x.Pid == pid)) continue;
                            result.Add(new Locker { Pid = pid, Name = p.strAppName ?? "", Service = p.strServiceShortName ?? "", Kind = KindName(p.ApplicationType), Critical = IsCritical(p.ApplicationType) });
                        }
                    }
                }
            }
            catch (Exception ex) { Crash.Log(ex); }
            finally { try { RmEndSession(h); } catch { } }
            return result;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace WinFolderCleanerApp
{
    public static class Recycle
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd; public uint wFunc; public string pFrom; public string pTo;
            public ushort fFlags; public bool fAnyOperationsAborted; public IntPtr hNameMappings; public string lpszProgressTitle;
        }
        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int SHFileOperation(ref SHFILEOPSTRUCT FileOp);

        public static string Trash(string path)
        {
            try
            {
                if (!Directory.Exists(path) && !File.Exists(path)) return null;
                if (!Ctx.IsWindows)
                {
                    if (Directory.Exists(path)) Directory.Delete(path, true); else File.Delete(path);
                    return null;
                }
                SHFILEOPSTRUCT op = new SHFILEOPSTRUCT();
                op.wFunc = 3; // FO_DELETE
                op.pFrom = path + "\0\0";
                op.fFlags = 0x0040 | 0x0010 | 0x0004 | 0x0400; // FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI
                int res = SHFileOperation(ref op);
                if (res == 0 && !op.fAnyOperationsAborted) return null;
                return "em uso ou bloqueado (código " + res + ")";
            }
            catch (Exception ex) { return ex.Message; }
        }

        // Quando uma pasta de cache (ex: DXCache da NVIDIA) tem arquivos travados em uso,
        // limpa arquivo por arquivo tudo o que estiver livre e pula apenas o que está bloqueado.
        public static void TrashInside(string dir, out int ok, out int locked, out long freed)
        {
            ok = 0; locked = 0; freed = 0;
            if (!Directory.Exists(dir)) return;
            List<string> dirs = new List<string>();
            Stack<string> st = new Stack<string>();
            st.Push(dir);
            while (st.Count > 0)
            {
                string d = st.Pop();
                dirs.Add(d);
                try { foreach (string sub in Directory.GetDirectories(d)) st.Push(sub); } catch { }
                string[] files = null;
                try { files = Directory.GetFiles(d); } catch { continue; }
                foreach (string f in files)
                {
                    long sz = 0;
                    try { sz = new FileInfo(f).Length; } catch { }
                    string err = Trash(f);
                    if (err == null) { ok++; freed += sz; }
                    else locked++;
                }
            }
            // remove subpastas que ficaram vazias (de baixo para cima)
            for (int i = dirs.Count - 1; i >= 1; i--)
            {
                try { if (Directory.GetFileSystemEntries(dirs[i]).Length == 0) Directory.Delete(dirs[i]); } catch { }
            }
        }
    }
}

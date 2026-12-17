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
                if (Guard.IsSystem(path) || Guard.IsRoot(path)) return "bloqueado: o Windows precisa desta pasta";
                if (Protect.Blocks(path)) return "bloqueado: você protegeu esta pasta (ou algo dentro dela)";
                if (!Ctx.IsWindows)
                {
                    if (Directory.Exists(path)) Directory.Delete(path, true); else File.Delete(path);
                    return null;
                }
                SHFILEOPSTRUCT op = new SHFILEOPSTRUCT();
                op.wFunc = 3; // FO_DELETE
                op.pFrom = path + "\0\0";
                op.fFlags = 0x0040 | 0x0010 | 0x0004 | 0x0400 | 0x4000; // ALLOWUNDO | NOCONFIRMATION | SILENT | NOERRORUI | WANTNUKEWARNING (avisa se for apagar de vez)
                int res = SHFileOperation(ref op);
                if (res == 0 && !op.fAnyOperationsAborted) return null;
                return "em uso ou bloqueado (código " + res + ")";
            }
            catch (Exception ex) { return ex.Message; }
        }

        public static void DeleteCache(string dir, out int locked, out long freed) { DeleteCache(dir, out locked, out freed, null); }

        // Cache e temporários: apaga direto (sem Lixeira), em paralelo. Arquivo em uso é pulado.
        // Nunca entra em atalhos/junções, para não apagar arquivos de outro lugar.
        // Com "op", informa o andamento (bytes feitos, arquivo atual, pulados) e aceita cancelar.
        public static void DeleteCache(string dir, out int locked, out long freed, Op op)
        {
            int lockedN = 0; long freedN = 0;
            locked = 0; freed = 0;
            if (!Directory.Exists(dir) || Guard.IsLink(dir) || Protect.Covers(dir)) return;
            List<string> dirs = new List<string>();
            List<FileInfo> files = new List<FileInfo>();
            Stack<DirectoryInfo> st = new Stack<DirectoryInfo>();
            st.Push(new DirectoryInfo(dir));
            while (st.Count > 0)
            {
                if (op != null && op.Cancel) break;
                DirectoryInfo d = st.Pop();
                dirs.Add(d.FullName);
                try
                {
                    foreach (FileSystemInfo fi in d.EnumerateFileSystemInfos())
                    {
                        if (Protect.Covers(fi.FullName)) continue;
                        if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        DirectoryInfo sub = fi as DirectoryInfo;
                        if (sub != null) st.Push(sub); else files.Add((FileInfo)fi);
                    }
                }
                catch { }
            }
            System.Threading.Tasks.Parallel.ForEach(files, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 }, delegate (FileInfo f, System.Threading.Tasks.ParallelLoopState state)
            {
                if (op != null && op.Cancel) { state.Stop(); return; }
                long sz = 0;
                try { sz = f.Length; } catch { }
                if (op != null) op.Current = f.FullName;
                try
                {
                    f.Delete();
                    Interlocked.Add(ref freedN, sz);
                    if (op != null) { Interlocked.Add(ref op.Freed, sz); Interlocked.Increment(ref op.Items); }
                }
                catch
                {
                    Interlocked.Increment(ref lockedN);
                    if (op != null) Interlocked.Increment(ref op.Skipped);
                }
                if (op != null) Interlocked.Add(ref op.Done, sz);
            });
            for (int i = dirs.Count - 1; i >= 1; i--)
            {
                if (op != null && op.Cancel) break;
                try { Directory.Delete(dirs[i]); } catch { } // só sai se estiver vazia
            }
            locked = lockedN; freed = freedN;
        }
    }
}

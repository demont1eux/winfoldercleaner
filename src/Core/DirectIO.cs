using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WinFolderCleanerApp
{
    // Leitura sem o cache do Windows (FILE_FLAG_NO_BUFFERING). Sem isso, o benchmark de disco lê de volta o que acabou de escrever,
    // direto da RAM, e mostra velocidades que o disco não tem. Devolve -1 / false quando o sistema não suporta, e o chamador usa o plano B.
    public static class DirectIO
    {
        const FileOptions NoBuffering = (FileOptions)0x20000000;
        const int Align = 4096;

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadFile(SafeFileHandle h, IntPtr buf, uint toRead, out uint read, IntPtr overlapped);

        static IntPtr AlignedAlloc(int size, out IntPtr raw)
        {
            raw = Marshal.AllocHGlobal(size + Align);
            long p = raw.ToInt64(); long a = (p + Align - 1) & ~((long)Align - 1);
            return new IntPtr(a);
        }

        public static long ReadAll(string path, int chunk, Op op)
        {
            if (!Ctx.IsWindows) return -1;
            IntPtr raw = IntPtr.Zero;
            try
            {
                IntPtr buf = AlignedAlloc(chunk, out raw);
                long total = 0;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None, 8, NoBuffering))
                {
                    while (!op.Cancel)
                    {
                        uint n;
                        if (!ReadFile(fs.SafeFileHandle, buf, (uint)chunk, out n, IntPtr.Zero)) return total > 0 ? total : -1;
                        if (n == 0) break;
                        total += n;
                    }
                }
                return total;
            }
            catch { return -1; }
            finally { if (raw != IntPtr.Zero) Marshal.FreeHGlobal(raw); }
        }

        // Leituras de 4 KB em posições aleatórias durante "ms" milissegundos.
        public static bool RandomRead4k(string path, int maxBlock, int ms, Random rng, Op op, out int ops, out double elapsedMs)
        {
            ops = 0; elapsedMs = 0;
            if (!Ctx.IsWindows) return false;
            IntPtr raw = IntPtr.Zero;
            try
            {
                IntPtr buf = AlignedAlloc(4096, out raw);
                Stopwatch sw = Stopwatch.StartNew();
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None, 8, NoBuffering))
                {
                    while (sw.ElapsedMilliseconds < ms && !op.Cancel)
                    {
                        fs.Seek((long)rng.Next(maxBlock) * 4096L, SeekOrigin.Begin);
                        uint n;
                        if (!ReadFile(fs.SafeFileHandle, buf, 4096, out n, IntPtr.Zero)) return ops > 0;
                        ops++;
                    }
                }
                sw.Stop(); elapsedMs = sw.Elapsed.TotalMilliseconds;
                return true;
            }
            catch { return ops > 0; }
            finally { if (raw != IntPtr.Zero) Marshal.FreeHGlobal(raw); }
        }
    }
}

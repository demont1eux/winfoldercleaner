using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace WinFolderCleanerApp
{
    // v4: leitura de pastas rápida. No Windows usa FindFirstFileEx com leitura em bloco e sem nomes curtos
    // (o tamanho vem junto com a listagem, sem abrir cada arquivo). Fora do Windows (testes em Mono) cai no
    // DirectoryInfo. A medição de várias pastas usa uma fila compartilhada: uma pasta enorme é dividida entre
    // todas as threads em vez de prender uma só.
    public struct FsEntry
    {
        public string Name;
        public long Size;       // 0 para pasta e para arquivo só na nuvem (não ocupa disco)
        public bool IsDir, IsLink, IsCloud;
        public long WriteTicks; // UTC
    }

    public class BigFile { public string Path = ""; public long Size, Ticks; }

    public class SizeResult
    {
        public const int TopKeep = 60;
        public readonly List<BigFile> Top = new List<BigFile>();   // maiores arquivos desta árvore (até TopKeep)
        public long TopMin;                                          // menor tamanho que ainda entra na lista, quando ela está cheia
        public void OfferTop(List<BigFile> cand)
        {
            if (cand.Count == 0) return;
            lock (Top)
            {
                Top.AddRange(cand);
                Top.Sort(delegate(BigFile a, BigFile b) { return b.Size.CompareTo(a.Size); });
                if (Top.Count > TopKeep) Top.RemoveRange(TopKeep, Top.Count - TopKeep);
                TopMin = Top.Count >= TopKeep ? Top[Top.Count - 1].Size : 0;
            }
        }
        public long Size, Newest;
        public int Files, Dirs, Errors;
        public long[] Kinds = new long[FileKinds.Count];   // bytes por categoria (vídeos, imagens...)
        public bool Done;
    }

    public static class FastFs
    {
        const uint ATTR_DIR = 0x10, ATTR_REPARSE = 0x400, ATTR_OFFLINE = 0x1000, ATTR_RECALL_OPEN = 0x40000, ATTR_RECALL_DATA = 0x400000;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WIN32_FIND_DATA
        {
            public uint dwFileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftCreationTime, ftLastAccessTime, ftLastWriteTime;
            public uint nFileSizeHigh, nFileSizeLow, dwReserved0, dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string cAlternateFileName;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "FindFirstFileExW")]
        static extern IntPtr FindFirstFileEx(string lpFileName, int fInfoLevelId, out WIN32_FIND_DATA lpFindFileData, int fSearchOp, IntPtr lpSearchFilter, int dwAdditionalFlags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "FindNextFileW")]
        static extern bool FindNextFile(IntPtr hFindFile, out WIN32_FIND_DATA lpFindFileData);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool FindClose(IntPtr hFindFile);

        static volatile bool nativeBroken;
        public static bool UsingNative { get { return Ctx.IsWindows && !nativeBroken; } }

        static string LongPath(string dir)
        {
            if (dir.StartsWith(@"\\?\")) return dir;
            if (dir.Length < 240) return dir;
            if (dir.StartsWith(@"\\")) return @"\\?\UNC\" + dir.Substring(2);
            return @"\\?\" + dir;
        }

        // Lista o conteúdo direto de uma pasta. Devolve false se não foi possível abrir (sem permissão, sumiu...).
        public static bool List(string dir, List<FsEntry> into)
        {
            if (UsingNative)
            {
                try { return ListNative(dir, into); }
                catch (DllNotFoundException) { nativeBroken = true; }
                catch (EntryPointNotFoundException) { nativeBroken = true; }
            }
            return ListManaged(dir, into);
        }

        static bool ListNative(string dir, List<FsEntry> into)
        {
            WIN32_FIND_DATA d;
            // 1 = FindExInfoBasic (sem nome curto), 0 = FindExSearchNameMatch, 2 = FIND_FIRST_EX_LARGE_FETCH
            IntPtr h = FindFirstFileEx(LongPath(dir.TrimEnd('\\')) + "\\*", 1, out d, 0, IntPtr.Zero, 2);
            if (h == new IntPtr(-1)) return false;
            try
            {
                do
                {
                    string n = d.cFileName;
                    if (n == "." || n == "..") continue;
                    uint a = d.dwFileAttributes;
                    FsEntry e = new FsEntry();
                    e.Name = n;
                    e.IsDir = (a & ATTR_DIR) != 0;
                    e.IsLink = (a & ATTR_REPARSE) != 0;
                    e.IsCloud = (a & (ATTR_OFFLINE | ATTR_RECALL_OPEN | ATTR_RECALL_DATA)) != 0;
                    e.Size = (e.IsDir || e.IsCloud) ? 0 : (((long)d.nFileSizeHigh << 32) | d.nFileSizeLow);
                    e.WriteTicks = (((long)(uint)d.ftLastWriteTime.dwHighDateTime) << 32) | (uint)d.ftLastWriteTime.dwLowDateTime;
                    e.WriteTicks = e.WriteTicks > 0 ? e.WriteTicks + 504911232000000000L : 0;   // FILETIME (1601) -> ticks do .NET (0001)
                    into.Add(e);
                } while (FindNextFile(h, out d));
            }
            finally { FindClose(h); }
            return true;
        }

        static bool ListManaged(string dir, List<FsEntry> into)
        {
            try
            {
                DirectoryInfo di = new DirectoryInfo(dir);
                foreach (FileSystemInfo f in di.EnumerateFileSystemInfos())
                {
                    FsEntry e = new FsEntry();
                    try
                    {
                        FileAttributes at = f.Attributes;
                        e.Name = f.Name;
                        e.IsDir = (at & FileAttributes.Directory) != 0;
                        e.IsLink = (at & FileAttributes.ReparsePoint) != 0;
                        e.IsCloud = (at & FileAttributes.Offline) != 0;
                        e.Size = (e.IsDir || e.IsCloud) ? 0 : ((FileInfo)f).Length;
                        try { e.WriteTicks = f.LastWriteTimeUtc.Ticks; } catch { }
                    }
                    catch { continue; }
                    into.Add(e);
                }
                return true;
            }
            catch { return false; }
        }

        // ---------------------------------------------------------------- medição em paralelo
        class Job { public string Path; public int Root; }

        // Mede cada pasta de 'roots' (todas as subpastas, sem seguir links) e grava em results[i].
        // 'workers' threads dividem a mesma fila: não importa se uma pasta é 99% do total.
        public static void MeasureTrees(IList<string> roots, SizeResult[] results, CancellationToken ct, int workers)
        {
            if (roots.Count == 0) return;
            if (workers < 1) workers = 1;
            Stack<Job> stack = new Stack<Job>();
            int[] open = new int[roots.Count];   // quantas pastas de cada raiz ainda faltam medir
            int pending = 0;
            for (int i = roots.Count - 1; i >= 0; i--)
            {
                open[i] = 1; pending++;
                stack.Push(new Job { Path = roots[i], Root = i });
            }

            ThreadStart body = delegate
            {
                List<FsEntry> buf = new List<FsEntry>();
                List<Job> next = new List<Job>();
                while (true)
                {
                    Job j = null;
                    lock (stack)
                    {
                        while (true)
                        {
                            if (ct.IsCancellationRequested) return;
                            if (stack.Count > 0) { j = stack.Pop(); break; }
                            if (pending == 0) return;
                            Monitor.Wait(stack, 40);
                        }
                    }

                    SizeResult r = results[j.Root];
                    buf.Clear(); next.Clear();
                    long size = 0, newest = 0; int files = 0, dirs = 0;
                    long[] kinds = new long[FileKinds.Count];
                    List<BigFile> cand = null;
                    long topMin = Math.Max(r.TopMin, 1048576);   // só arquivos de 1 MB ou mais entram em "maiores arquivos"
                    bool ok = List(j.Path, buf);
                    if (!ok) Interlocked.Increment(ref r.Errors);
                    for (int k = 0; k < buf.Count; k++)
                    {
                        FsEntry e = buf[k];
                        if (e.IsLink) continue;   // nunca atravessa atalhos/junções (evita contar duas vezes e laços)
                        if (e.IsDir) { dirs++; next.Add(new Job { Path = j.Path.TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar + e.Name, Root = j.Root }); continue; }
                        size += e.Size; files++;
                        if (e.WriteTicks > newest) newest = e.WriteTicks;
                        kinds[FileKinds.Of(e.Name)] += e.Size;
                        if (e.Size >= topMin)
                        {
                            if (cand == null) cand = new List<BigFile>();
                            cand.Add(new BigFile { Path = j.Path.TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar + e.Name, Size = e.Size, Ticks = e.WriteTicks });
                        }
                    }
                    if (cand != null) r.OfferTop(cand);
                    if (size != 0) Interlocked.Add(ref r.Size, size);
                    if (files != 0) Interlocked.Add(ref r.Files, files);
                    if (dirs != 0) Interlocked.Add(ref r.Dirs, dirs);
                    lock (r)
                    {
                        if (newest > r.Newest) r.Newest = newest;
                        for (int k = 0; k < kinds.Length; k++) r.Kinds[k] += kinds[k];
                    }

                    lock (stack)
                    {
                        for (int k = 0; k < next.Count; k++) { stack.Push(next[k]); pending++; }
                        open[j.Root] += next.Count;
                        if (--open[j.Root] == 0) r.Done = true;
                        pending--;
                        Monitor.PulseAll(stack);
                    }
                }
            };

            int n = Math.Max(1, Math.Min(workers, 32));
            Thread[] ths = new Thread[n];
            for (int i = 0; i < n; i++)
            {
                ths[i] = new Thread(body);
                ths[i].IsBackground = true;
                ths[i].Start();
            }
            for (int i = 0; i < n; i++) ths[i].Join();
        }

        // Quantas threads usar: o disco (principalmente HDD) não ganha nada com dezenas de leitores.
        public static int DefaultWorkers()
        {
            return Math.Max(2, Math.Min(8, Environment.ProcessorCount));
        }
    }
}

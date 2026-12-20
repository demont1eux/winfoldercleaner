using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WinFolderCleanerApp
{
    public class DupFile
    {
        public string Path = "";
        public long Size;
        public DateTime Modified;
    }

    public class DupGroup
    {
        public string Hash = "";
        public long FileSize;
        public long WastedBytes { get { return FileSize * Math.Max(0, Files.Count - 1); } }
        public List<DupFile> Files = new List<DupFile>();
    }

    public class OrphanItem
    {
        public string Name = "", Path = "", Kind = "", Note = "";
        public long Size;
        public int DaysIdle;
    }

    // Ferramentas avançadas: detector de arquivos duplicados (tamanho + hash parcial + SHA-256)
    // e detector de arquivos órfãos/instaladores antigos. Nunca apaga nada automaticamente.
    public static class ExtraTools
    {
        const long MinDupSize = 65536; // 64 KB

        // v4: SHA-256 que funciona também no Windows com política FIPS (o SHA256Managed e o MD5 são recusados lá).
        static HashAlgorithm NewHash()
        {
            try { return SHA256.Create(); }
            catch { return new SHA256CryptoServiceProvider(); }
        }

        static string QuickSig(string path, long len)
        {
            byte[] buf = new byte[8192];
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                int r1 = fs.Read(buf, 0, 4096);
                int r2 = 0;
                if (len > 4096)
                {
                    fs.Seek(-4096, SeekOrigin.End);
                    r2 = fs.Read(buf, 4096, 4096);
                }
                using (HashAlgorithm h = NewHash())
                    return BitConverter.ToString(h.ComputeHash(buf, 0, r1 + r2)).Replace("-", "");
            }
        }

        static string FullSha256(string path)
        {
            using (HashAlgorithm sha = NewHash())
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 131072, FileOptions.SequentialScan))
            {
                byte[] h = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(64);
                foreach (byte b in h) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        class Cand { public string Path; public long Size; public long Ticks; }

        public static List<DupGroup> FindDuplicates(string root, Op op) { return FindDuplicates(root, op, MinDupSize); }

        // v4: listagem pela FastFs (tamanho vem junto, sem abrir cada arquivo) e comparação em paralelo.
        public static List<DupGroup> FindDuplicates(string root, Op op, long minSize)
        {
            List<DupGroup> result = new List<DupGroup>();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return result;

            op.Title = "Buscando Arquivos Duplicados";
            op.Step = "Mapeando arquivos em " + root;
            op.Indeterminate = true; op.Bytes = false;

            Dictionary<long, List<Cand>> bySize = new Dictionary<long, List<Cand>>();
            Stack<string> st = new Stack<string>();
            st.Push(root);
            List<FsEntry> buf = new List<FsEntry>();
            int seen = 0;

            while (st.Count > 0 && !op.Cancel)
            {
                string dir = st.Pop();
                if (Guard.IsSystem(dir) || Protect.Covers(dir)) continue;
                op.Current = dir;
                buf.Clear();
                if (!FastFs.List(dir, buf)) continue;
                foreach (FsEntry e in buf)
                {
                    if (op.Cancel) break;
                    if (e.IsLink) continue;
                    string full = Path.Combine(dir, e.Name);
                    if (e.IsDir) { st.Push(full); continue; }
                    seen++;
                    if (e.IsCloud || e.Size < minSize || e.Size <= 0) continue;   // arquivo só na nuvem não ocupa disco
                    List<Cand> bucket;
                    if (!bySize.TryGetValue(e.Size, out bucket)) { bucket = new List<Cand>(); bySize[e.Size] = bucket; }
                    bucket.Add(new Cand { Path = full, Size = e.Size, Ticks = e.WriteTicks });
                }
                op.Items = seen;
            }

            List<List<Cand>> candidates = bySize.Values.Where(g => g.Count > 1).ToList();
            op.Items = 0;
            op.Indeterminate = false;
            op.Total = Math.Max(1, candidates.Count);
            op.Done = 0;
            op.Step = "Comparando assinaturas SHA-256";

            object lk = new object();
            ParallelOptions po = new ParallelOptions();
            po.MaxDegreeOfParallelism = 3;   // disco não ganha nada com mais leitores (principalmente HDD)
            Parallel.ForEach(candidates, po, delegate(List<Cand> group)
            {
                if (op.Cancel) return;
                Interlocked.Increment(ref op.Done);
                Dictionary<string, List<Cand>> byQuick = new Dictionary<string, List<Cand>>();
                foreach (Cand f in group)
                {
                    try
                    {
                        op.Current = f.Path;
                        string q = QuickSig(f.Path, f.Size);
                        List<Cand> ql;
                        if (!byQuick.TryGetValue(q, out ql)) { ql = new List<Cand>(); byQuick[q] = ql; }
                        ql.Add(f);
                    }
                    catch { }
                }

                foreach (List<Cand> qGroup in byQuick.Values.Where(x => x.Count > 1))
                {
                    Dictionary<string, List<Cand>> bySha = new Dictionary<string, List<Cand>>();
                    foreach (Cand f in qGroup)
                    {
                        if (op.Cancel) break;
                        try
                        {
                            string sha = FullSha256(f.Path);
                            List<Cand> sl;
                            if (!bySha.TryGetValue(sha, out sl)) { sl = new List<Cand>(); bySha[sha] = sl; }
                            sl.Add(f);
                        }
                        catch { }
                    }
                    foreach (KeyValuePair<string, List<Cand>> kv in bySha.Where(x => x.Value.Count > 1))
                    {
                        DupGroup dg = new DupGroup { Hash = kv.Key, FileSize = kv.Value[0].Size };
                        // a cópia mais antiga vem primeiro: é a que a tela sugere manter
                        foreach (Cand f in kv.Value.OrderBy(x => x.Ticks))
                            dg.Files.Add(new DupFile { Path = f.Path, Size = f.Size, Modified = f.Ticks > 0 ? new DateTime(f.Ticks, DateTimeKind.Utc).ToLocalTime() : DateTime.MinValue });
                        lock (lk)
                        {
                            result.Add(dg);
                            op.Freed += dg.WastedBytes;
                            op.Items += dg.Files.Count - 1;
                        }
                    }
                }
            });

            result = result.OrderByDescending(g => g.WastedBytes).ThenBy(g => g.Files[0].Path, StringComparer.OrdinalIgnoreCase).ToList();
            op.Result = result.Count == 0
                ? "Nenhum arquivo duplicado (>= " + Fmt.Size(minSize) + ") encontrado."
                : result.Count + " grupo(s) duplicados encontrados (" + Fmt.Size(result.Sum(x => x.WastedBytes)) + " recuperáveis).";
            return result;
        }

        public static List<OrphanItem> FindOrphans(Op op)
        {
            List<OrphanItem> items = new List<OrphanItem>();
            op.Title = "Buscando Instaladores e Arquivos Órfãos";
            op.Step = "Verificando Downloads e pastas temporárias";
            op.Indeterminate = true;

            string dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            if (Directory.Exists(dl))
            {
                try
                {
                    foreach (string f in Directory.GetFiles(dl))
                    {
                        if (op.Cancel) break;
                        try
                        {
                            FileInfo fi = new FileInfo(f);
                            string ext = fi.Extension.ToLowerInvariant();
                            int days = (int)(DateTime.Now - fi.LastWriteTime).TotalDays;
                            if ((ext == ".exe" || ext == ".msi" || ext == ".msix") && fi.Length >= 5L * 1048576 && days >= 30)
                            {
                                items.Add(new OrphanItem
                                {
                                    Name = fi.Name, Path = fi.FullName, Size = fi.Length, DaysIdle = days,
                                    Kind = "Instalador antigo", Note = "Instalador parado em Downloads há " + days + " dias. Se já instalou o programa, pode ir para a Lixeira."
                                });
                            }
                            else if ((ext == ".tmp" || ext == ".dmp" || ext == ".bak" || ext == ".old" || ext == ".crdownload" || ext == ".part") && fi.Length >= 1048576 && days >= 14)
                            {
                                items.Add(new OrphanItem
                                {
                                    Name = fi.Name, Path = fi.FullName, Size = fi.Length, DaysIdle = days,
                                    Kind = "Arquivo temporário / incompleto", Note = "Download incompleto ou backup temporário parado há " + days + " dias."
                                });
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }

            items = items.OrderByDescending(x => x.Size).ToList();
            op.Result = items.Count == 0 ? "Nenhum instalador ou arquivo órfão relevante encontrado." : items.Count + " item(ns) encontrados (" + Fmt.Size(items.Sum(x => x.Size)) + ").";
            return items;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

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

        static string QuickSig(string path, long len)
        {
            byte[] buf = new byte[8192];
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                int r1 = fs.Read(buf, 0, 4096);
                int r2 = 0;
                if (len > 4096)
                {
                    fs.Seek(-4096, SeekOrigin.End);
                    r2 = fs.Read(buf, 4096, 4096);
                }
                using (MD5 md5 = MD5.Create())
                {
                    byte[] h = md5.ComputeHash(buf, 0, r1 + r2);
                    return BitConverter.ToString(h).Replace("-", "");
                }
            }
        }

        static string FullSha256(string path)
        {
            using (SHA256Managed sha = new SHA256Managed())
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                byte[] h = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(64);
                foreach (byte b in h) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        public static List<DupGroup> FindDuplicates(string root, Op op)
        {
            List<DupGroup> result = new List<DupGroup>();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return result;

            op.Title = "Buscando Arquivos Duplicados";
            op.Step = "Mapeando arquivos em " + root;
            op.Indeterminate = true; op.Bytes = false;

            Dictionary<long, List<FileInfo>> bySize = new Dictionary<long, List<FileInfo>>();
            Stack<DirectoryInfo> st = new Stack<DirectoryInfo>();
            st.Push(new DirectoryInfo(root));

            while (st.Count > 0 && !op.Cancel)
            {
                DirectoryInfo d = st.Pop();
                if (Guard.IsSystem(d.FullName) || Guard.IsLink(d.FullName) || Protect.Covers(d.FullName)) continue;
                op.Current = d.FullName;
                try
                {
                    foreach (FileSystemInfo fi in d.EnumerateFileSystemInfos())
                    {
                        if (op.Cancel) break;
                        if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        DirectoryInfo sub = fi as DirectoryInfo;
                        if (sub != null) { st.Push(sub); continue; }
                        FileInfo f = (FileInfo)fi;
                        if (f.Length < MinDupSize) continue;
                        List<FileInfo> bucket;
                        if (!bySize.TryGetValue(f.Length, out bucket)) { bucket = new List<FileInfo>(); bySize[f.Length] = bucket; }
                        bucket.Add(f);
                    }
                }
                catch { }
            }

            List<List<FileInfo>> candidates = bySize.Values.Where(g => g.Count > 1).ToList();
            op.Indeterminate = false;
            op.Total = Math.Max(1, candidates.Count);
            op.Done = 0;
            op.Step = "Comparando assinaturas SHA-256";

            foreach (List<FileInfo> group in candidates)
            {
                if (op.Cancel) break;
                op.Done++;
                Dictionary<string, List<FileInfo>> byQuick = new Dictionary<string, List<FileInfo>>();
                foreach (FileInfo f in group)
                {
                    try
                    {
                        op.Current = f.FullName;
                        string q = QuickSig(f.FullName, f.Length);
                        List<FileInfo> ql;
                        if (!byQuick.TryGetValue(q, out ql)) { ql = new List<FileInfo>(); byQuick[q] = ql; }
                        ql.Add(f);
                    }
                    catch { }
                }

                foreach (List<FileInfo> qGroup in byQuick.Values.Where(x => x.Count > 1))
                {
                    Dictionary<string, List<FileInfo>> bySha = new Dictionary<string, List<FileInfo>>();
                    foreach (FileInfo f in qGroup)
                    {
                        if (op.Cancel) break;
                        try
                        {
                            string sha = FullSha256(f.FullName);
                            List<FileInfo> sl;
                            if (!bySha.TryGetValue(sha, out sl)) { sl = new List<FileInfo>(); bySha[sha] = sl; }
                            sl.Add(f);
                        }
                        catch { }
                    }
                    foreach (var kv in bySha.Where(x => x.Value.Count > 1))
                    {
                        DupGroup dg = new DupGroup { Hash = kv.Key, FileSize = kv.Value[0].Length };
                        foreach (FileInfo f in kv.Value.OrderBy(x => x.LastWriteTime))
                            dg.Files.Add(new DupFile { Path = f.FullName, Size = f.Length, Modified = f.LastWriteTime });
                        result.Add(dg);
                        op.Freed += dg.WastedBytes;
                        op.Items += dg.Files.Count - 1;
                    }
                }
            }

            result = result.OrderByDescending(g => g.WastedBytes).ToList();
            op.Result = result.Count == 0
                ? "Nenhum arquivo duplicado (>= 64 KB) encontrado."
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

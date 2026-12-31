using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using System.Text;

namespace WinFolderCleanerApp
{
    public class SpecialWinItem
    {
        public string Name = "";
        public string Title = "";
        public string WhatIsIt = "";
        public string WhyBig = "";
        public string Risk = "";
        public string OfficialMethod = "";
        public string ActionId = "";    // "cleanmgr", "dism", "storagesense", "sysprops", ""
        public string ActionLabel = "";
    }

    public class FileMetadata
    {
        public string TypeName = "";
        public string Owner = "";
        public string Publisher = "";
        public string ProductName = "";
        public string FileVersion = "";
        public string SignatureStatus = "";
        public string SignerName = "";
        public DateTime? Created;
        public DateTime? Modified;
        public DateTime? Accessed;
        public string WhatIsIt = "";
        public string Risk = "";
        public SpecialWinItem Special;
        public string TextPreview = "";
        public Bitmap ImagePreview;
    }

    // Inspeção completa de arquivos/pastas para a aba Armazenamento (Fase 7):
    // dono NTFS, editor, versão, assinatura digital Authenticode, datas, prévia segura (imagem/texto)
    // e explicação oficial para itens críticos do Windows (sem exclusão manual).
    public static class FileInspect
    {
        static readonly string[] ImageExts = new string[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".ico" };
        static readonly string[] TextExts = new string[] { ".txt", ".log", ".json", ".xml", ".ini", ".cfg", ".conf", ".csv", ".md", ".ps1", ".bat", ".cmd", ".cs", ".js", ".ts", ".py", ".yaml", ".yml", ".reg", ".inf" };

        static readonly SpecialWinItem[] SpecialItems = new SpecialWinItem[]
        {
            new SpecialWinItem
            {
                Name = "winsxs",
                Title = "WinSxS (Repositório de Componentes do Windows)",
                WhatIsIt = "Guarda versões de bibliotecas (DLLs) e atualizações necessárias para o Windows e aplicativos funcionarem e poderem ser reparados ou revertidos.",
                WhyBig = "Contém vários arquivos vinculados (hardlinks): o tamanho exibido no Explorer costuma ser maior que o espaço realmente ocupado em disco.",
                Risk = "Crítico — apagar manualmente quebra o Windows Update, o SFC e pode impedir o Windows de iniciar.",
                OfficialMethod = "Use o comando oficial: DISM /Online /Cleanup-Image /StartComponentCleanup (ou a Limpeza de Disco do Windows).",
                ActionId = "dism",
                ActionLabel = "Abrir Limpeza de Disco"
            },
            new SpecialWinItem
            {
                Name = "windows.old",
                Title = "Windows.old (Instalação anterior do Windows)",
                WhatIsIt = "Backup criado automaticamente após uma grande atualização de versão do Windows para permitir voltar à versão anterior.",
                WhyBig = "Guarda uma cópia completa dos arquivos do sistema anterior (normalmente 10 a 30 GB). O próprio Windows apaga após 10 dias.",
                Risk = "Alto se apagar manualmente — pode deixar permissões presas e pastas órfãs.",
                OfficialMethod = "Use Configurações › Sistema › Armazenamento › Arquivos temporários › Instalação anterior do Windows (ou Limpeza de Disco > Limpar arquivos do sistema).",
                ActionId = "storagesense",
                ActionLabel = "Abrir Armazenamento do Windows"
            },
            new SpecialWinItem
            {
                Name = "hiberfil.sys",
                Title = "hiberfil.sys (Arquivo de Hibernação / Inicialização Rápida)",
                WhatIsIt = "Guarda o conteúdo da memória RAM no disco quando o PC hiberna ou usa Inicialização Rápida.",
                WhyBig = "Ocupa cerca de 40% a 75% do tamanho total da sua RAM instalada.",
                Risk = "Crítico — gerenciado pelo kernel do Windows; não é possível nem seguro apagar manualmente.",
                OfficialMethod = "Para desativar (e liberar todo o espaço), abra o Prompt como administrador e execute: powercfg /h off (ou use powercfg /h /type reduced para manter só a Inicialização Rápida).",
                ActionId = "cleanmgr",
                ActionLabel = "Abrir Limpeza de Disco"
            },
            new SpecialWinItem
            {
                Name = "pagefile.sys",
                Title = "pagefile.sys (Arquivo de Paginação / Memória Virtual)",
                WhatIsIt = "Extensão da memória RAM no SSD/HD usada pelo Windows quando programas pedem mais memória física.",
                WhyBig = "O Windows dimensiona automaticamente conforme a RAM e o uso (normalmente 2 a 16 GB).",
                Risk = "Crítico — nunca apague manualmente; reduzir demais pode causar fechamento súbito de jogos e aplicativos.",
                OfficialMethod = "Ajuste apenas em Propriedades do Sistema › Avançado › Desempenho › Configurações › Avançado › Memória virtual.",
                ActionId = "sysprops",
                ActionLabel = "Abrir Propriedades do Sistema"
            },
            new SpecialWinItem
            {
                Name = "swapfile.sys",
                Title = "swapfile.sys (Swap de Apps Modernos)",
                WhatIsIt = "Arquivo de paginação pequeno usado pelo Windows para suspender apps da Microsoft Store.",
                WhyBig = "Geralmente pequeno (16 MB a 256 MB).",
                Risk = "Crítico — gerenciado automaticamente pelo Windows.",
                OfficialMethod = "Não requer intervenção. É ajustado junto à memória virtual.",
                ActionId = "sysprops",
                ActionLabel = "Abrir Propriedades do Sistema"
            },
            new SpecialWinItem
            {
                Name = "installer",
                Title = "C:\\Windows\\Installer (Cache de Instaladores MSI/MSP)",
                WhatIsIt = "Guarda os instaladores (.msi/.msp) necessários para reparar, atualizar e desinstalar programas já instalados.",
                WhyBig = "Cada programa grande instalado via MSI mantém uma cópia aqui.",
                Risk = "Alto — apagar manualmente impede reparar, atualizar ou desinstalar corretamente seus programas (Office, drivers, runtimes).",
                OfficialMethod = "Desinstale programas antigos que não usa mais pela aba Desinstalador ou Aplicativos instalados do Windows.",
                ActionId = "",
                ActionLabel = ""
            },
            new SpecialWinItem
            {
                Name = "softwaredistribution",
                Title = "SoftwareDistribution (Cache do Windows Update)",
                WhatIsIt = "Armazena atualizações baixadas e o histórico local do Windows Update.",
                WhyBig = "Pode crescer após grandes atualizações cumulativas.",
                Risk = "Médio/Alto — não apague a pasta inteira manualmente enquanto o serviço wuauserv estiver rodando.",
                OfficialMethod = "Use a Limpeza de Disco do Windows (Limpar arquivos do sistema) ou o alvo \"Cache do Windows Update\" na aba Limpeza.",
                ActionId = "cleanmgr",
                ActionLabel = "Abrir Limpeza de Disco"
            },
            new SpecialWinItem
            {
                Name = "system volume information",
                Title = "System Volume Information (Pontos de Restauração / VSS)",
                WhatIsIt = "Área protegida pelo sistema onde ficam pontos de restauração e cópias de sombra do disco.",
                WhyBig = "Cresce até o limite configurado na Proteção do Sistema.",
                Risk = "Crítico — protegida pelo Windows; apagar manualmente remove pontos de restauração.",
                OfficialMethod = "Gerencie em Propriedades do Sistema › Proteção do Sistema › Configurar (botão Excluir ou ajustar uso máximo).",
                ActionId = "sysprops",
                ActionLabel = "Abrir Propriedades do Sistema"
            },
            new SpecialWinItem
            {
                Name = "$recycle.bin",
                Title = "$Recycle.Bin (Lixeira do Sistema)",
                WhatIsIt = "Pasta oculta onde o Windows guarda os arquivos enviados para a Lixeira.",
                WhyBig = "Cresce conforme você exclui arquivos grandes sem esvaziar a Lixeira.",
                Risk = "Alto se apagar a pasta manualmente — pode corromper a Lixeira da unidade.",
                OfficialMethod = "Use o botão \"Esvaziar Lixeira\" na aba Limpeza ou no ícone da Lixeira na Área de Trabalho.",
                ActionId = "cleanmgr",
                ActionLabel = "Abrir Limpeza de Disco"
            }
        };

        public static SpecialWinItem FindSpecialWindowsItem(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            string p = path.Trim().Replace('/', '\\').TrimEnd('\\');
            string low = p.ToLowerInvariant();
            string leaf = "";
            try { leaf = Path.GetFileName(p).ToLowerInvariant(); } catch { }

            if (leaf == "winsxs" && low.Contains(@"\windows\winsxs")) return SpecialItems[0];
            if (leaf == "windows.old") return SpecialItems[1];
            if (leaf == "hiberfil.sys") return SpecialItems[2];
            if (leaf == "pagefile.sys") return SpecialItems[3];
            if (leaf == "swapfile.sys") return SpecialItems[4];
            if (leaf == "installer" && low.EndsWith(@"\windows\installer")) return SpecialItems[5];
            if (leaf == "softwaredistribution" && low.Contains(@"\windows\softwaredistribution")) return SpecialItems[6];
            if (leaf == "system volume information") return SpecialItems[7];
            if (leaf == "$recycle.bin") return SpecialItems[8];
            return null;
        }

        public static bool TryBuildTextPreview(byte[] rawBytes, out string preview)
        {
            preview = "";
            if (rawBytes == null || rawBytes.Length == 0) return false;
            int checkLen = Math.Min(rawBytes.Length, 4096);
            for (int i = 0; i < checkLen; i++)
                if (rawBytes[i] == 0) return false; // parece binário

            string text = "";
            try { text = Encoding.UTF8.GetString(rawBytes); }
            catch { return false; }

            text = text.Replace("\r\n", "\n").Replace("\r", "\n");
            string[] lines = text.Split('\n');
            StringBuilder sb = new StringBuilder();
            int maxLines = Math.Min(lines.Length, 16);
            for (int i = 0; i < maxLines; i++)
            {
                string ln = lines[i];
                if (ln.Length > 120) ln = ln.Substring(0, 120) + "…";
                if (i > 0) sb.Append('\n');
                sb.Append(ln);
                if (sb.Length >= 1500) { sb.Append("\n…"); break; }
            }
            preview = sb.ToString().TrimEnd();
            return preview != "";
        }

        public static FileMetadata Inspect(string path, bool isDir)
        {
            FileMetadata m = new FileMetadata();
            if (string.IsNullOrWhiteSpace(path)) return m;

            m.Special = FindSpecialWindowsItem(path);
            m.TypeName = isDir ? "Pasta" : DescribeExtension(Path.GetExtension(path));

            try
            {
                FileSystemInfo fsi = isDir ? (FileSystemInfo)new DirectoryInfo(path) : new FileInfo(path);
                if (fsi.Exists)
                {
                    if (fsi.CreationTime.Year > 1980) m.Created = fsi.CreationTime;
                    if (fsi.LastWriteTime.Year > 1980) m.Modified = fsi.LastWriteTime;
                    if (fsi.LastAccessTime.Year > 1980) m.Accessed = fsi.LastAccessTime;
                }
            }
            catch { }

            if (Ctx.IsWindows)
            {
                m.Owner = ReadOwner(path, isDir);
            }

            if (m.Special != null)
            {
                m.WhatIsIt = m.Special.WhatIsIt + "\n\nPor que é grande: " + m.Special.WhyBig;
                m.Risk = m.Special.Risk;
            }
            else
            {
                string leafLow = "";
                try { leafLow = Path.GetFileName(path.TrimEnd('\\')).ToLowerInvariant(); } catch { }
                Known k = isDir ? KB.Find(leafLow) : null;
                if (k != null) { m.WhatIsIt = k.Desc; m.Risk = k.Risk; }
                else if (Guard.IsSystem(path) || Guard.IsRoot(path)) { m.WhatIsIt = "Área protegida pelo Windows."; m.Risk = "Alto (bloqueado)"; }
                else if (Protect.Blocks(path)) { m.WhatIsIt = "Protegido por você na lista Protegidos."; m.Risk = "Bloqueado pelo usuário"; }
                else { m.Risk = "Baixo/Médio (revise antes de excluir)"; }
            }

            if (!isDir && File.Exists(path))
            {
                string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
                if (ext == ".exe" || ext == ".dll" || ext == ".sys" || ext == ".msi")
                {
                    try
                    {
                        FileVersionInfo vi = FileVersionInfo.GetVersionInfo(path);
                        m.Publisher = (vi.CompanyName ?? "").Trim();
                        m.ProductName = (vi.ProductName ?? "").Trim();
                        m.FileVersion = (vi.FileVersion ?? "").Trim();
                    }
                    catch { }
                    if (Ctx.IsWindows) ReadSignature(path, m);
                }

                if (Array.IndexOf(ImageExts, ext) >= 0)
                    m.ImagePreview = LoadImagePreview(path);
                else if (Array.IndexOf(TextExts, ext) >= 0)
                    m.TextPreview = LoadTextPreview(path);
            }

            return m;
        }

        static string DescribeExtension(string ext)
        {
            if (string.IsNullOrEmpty(ext)) return "Arquivo";
            int kind = FileKinds.Of("x" + ext);
            return FileKinds.Names[Math.Max(0, kind)] + " (" + ext.ToUpperInvariant() + ")";
        }

        static string ReadOwner(string path, bool isDir)
        {
            try
            {
                FileSystemSecurity sec = isDir
                    ? (FileSystemSecurity)Directory.GetAccessControl(path)
                    : File.GetAccessControl(path);
                IdentityReference ir = sec.GetOwner(typeof(NTAccount));
                return ir != null ? ir.Value : "";
            }
            catch { return ""; }
        }

        static Bitmap LoadImagePreview(string path)
        {
            try
            {
                FileInfo fi = new FileInfo(path);
                if (!fi.Exists || fi.Length <= 0 || fi.Length > 20L * 1048576L) return null;
                byte[] bytes;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    bytes = new byte[fi.Length];
                    int read = 0;
                    while (read < bytes.Length)
                    {
                        int n = fs.Read(bytes, read, bytes.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                }
                using (MemoryStream ms = new MemoryStream(bytes))
                using (Image img = Image.FromStream(ms))
                {
                    int maxW = 300, maxH = 170;
                    double scale = Math.Min((double)maxW / img.Width, (double)maxH / img.Height);
                    if (scale > 1.0) scale = 1.0;
                    int tw = Math.Max(1, (int)Math.Round(img.Width * scale));
                    int th = Math.Max(1, (int)Math.Round(img.Height * scale));
                    Bitmap bmp = new Bitmap(tw, th);
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(img, 0, 0, tw, th);
                    }
                    return bmp;
                }
            }
            catch { return null; }
        }

        static string LoadTextPreview(string path)
        {
            try
            {
                FileInfo fi = new FileInfo(path);
                if (!fi.Exists || fi.Length <= 0) return "";
                int toRead = (int)Math.Min(fi.Length, 8192L);
                byte[] buf = new byte[toRead];
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    int n = fs.Read(buf, 0, buf.Length);
                    if (n <= 0) return "";
                    if (n < buf.Length) Array.Resize(ref buf, n);
                }
                string preview;
                return TryBuildTextPreview(buf, out preview) ? preview : "";
            }
            catch { return ""; }
        }

        public static void RunOfficialAction(string actionId)
        {
            if (!Ctx.IsWindows || string.IsNullOrEmpty(actionId)) return;
            try
            {
                if (actionId == "cleanmgr" || actionId == "dism")
                    Process.Start(new ProcessStartInfo("cleanmgr.exe", "/d C") { UseShellExecute = true });
                else if (actionId == "storagesense")
                    Process.Start(new ProcessStartInfo("ms-settings:storagesense") { UseShellExecute = true });
                else if (actionId == "sysprops")
                    Process.Start(new ProcessStartInfo("SystemPropertiesAdvanced.exe") { UseShellExecute = true });
            }
            catch { }
        }

        // Verificação Authenticode via WinVerifyTrust (wintrust.dll)
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WINTRUST_FILE_INFO
        {
            public uint cbStruct;
            public string pcwszFilePath;
            public IntPtr hFile;
            public IntPtr pgKnownSubject;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WINTRUST_DATA
        {
            public uint cbStruct;
            public IntPtr pPolicyCallbackData;
            public IntPtr pSIPClientData;
            public uint dwUIChoice;
            public uint fdwRevocationChecks;
            public uint dwUnionChoice;
            public IntPtr pFile;
            public uint dwStateAction;
            public IntPtr hWVTStateData;
            public IntPtr pwszURLReference;
            public uint dwProvFlags;
            public uint dwUIContext;
        }

        [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false, CharSet = CharSet.Unicode)]
        static extern int WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid pgActionID, IntPtr pWVTData);

        static void ReadSignature(string path, FileMetadata m)
        {
            try
            {
                using (X509Certificate cert = X509Certificate.CreateFromSignedFile(path))
                {
                    X509Certificate2 c2 = new X509Certificate2(cert);
                    m.SignerName = c2.GetNameInfo(X509NameType.SimpleName, false) ?? c2.Subject;
                }
            }
            catch
            {
                m.SignatureStatus = "Não assinado";
                return;
            }

            IntPtr pFileInfo = IntPtr.Zero;
            IntPtr pTrustData = IntPtr.Zero;
            try
            {
                WINTRUST_FILE_INFO fi = new WINTRUST_FILE_INFO();
                fi.cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_FILE_INFO));
                fi.pcwszFilePath = path;
                pFileInfo = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)));
                Marshal.StructureToPtr(fi, pFileInfo, false);

                WINTRUST_DATA td = new WINTRUST_DATA();
                td.cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_DATA));
                td.dwUIChoice = 2; // WTD_UI_NONE
                td.fdwRevocationChecks = 0;
                td.dwUnionChoice = 1; // WTD_CHOICE_FILE
                td.pFile = pFileInfo;
                td.dwStateAction = 0;
                td.dwProvFlags = 0x00000010 | 0x00000100; // CACHE_ONLY_URL_RETRIEVAL | DISABLE_MD2_MD4
                pTrustData = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(WINTRUST_DATA)));
                Marshal.StructureToPtr(td, pTrustData, false);

                Guid action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
                int hr = WinVerifyTrust(IntPtr.Zero, action, pTrustData);
                m.SignatureStatus = hr == 0 ? "Assinatura válida" : "Assinatura inválida/não confiável";
            }
            catch { m.SignatureStatus = "Assinado (não verificado)"; }
            finally
            {
                if (pTrustData != IntPtr.Zero) Marshal.FreeHGlobal(pTrustData);
                if (pFileInfo != IntPtr.Zero) Marshal.FreeHGlobal(pFileInfo);
            }
        }
    }
}

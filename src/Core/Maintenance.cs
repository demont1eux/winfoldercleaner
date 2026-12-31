using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace WinFolderCleanerApp
{
    public class MaintTask
    {
        public string Id = "", Title = "", Sub = "", Advice = "", Confirm = "", Time = "";
        public bool Admin;
        public Func<Op, string> Run;   // devolve null se deu certo, ou o texto do problema
    }

    // Ferramentas de manutenção que já existem no Windows, com a barra de andamento do programa.
    // Nada aqui apaga arquivos pessoais. As que mexem no sistema pedem permissão de administrador (aviso do próprio Windows).
    public static class Maintenance
    {
        // -999 cancelado, -998 demorou demais
        static int Exec(Op op, string file, string args, bool admin, int timeoutSec)
        {
            ProcessStartInfo si = new ProcessStartInfo(file, args);
            if (admin) { si.UseShellExecute = true; si.Verb = "runas"; }
            else { si.UseShellExecute = false; si.CreateNoWindow = true; }
            using (Process p = Process.Start(si))
            {
                DateTime end = DateTime.Now.AddSeconds(timeoutSec);
                while (!p.WaitForExit(250))
                {
                    if (op.Cancel) { if (!admin) { try { p.Kill(); } catch { } } return -999; }
                    if (DateTime.Now > end) return -998;
                }
                return p.ExitCode;
            }
        }

        static string Code(int code, string okText, Op op)
        {
            if (code == 0) { op.Result = okText; return null; }
            if (code == -999) { op.Result = "Cancelado."; return null; }
            if (code == -998) return "Demorou mais que o esperado e parei de esperar. Se a janela ainda estiver aberta, deixe terminar.";
            return "O Windows terminou com o código " + code + ".";
        }

        static void StopExplorer(Op op)
        {
            op.Step = "Fechando o Explorer por um instante..."; op.Current = "a barra de tarefas some e volta já";
            Exec(op, "taskkill.exe", "/f /im explorer.exe", false, 15);
            Thread.Sleep(600);
        }
        static void StartExplorer(Op op)
        {
            op.Step = "Abrindo o Explorer de novo..."; op.Current = "";
            try
            {
                string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                string exp = string.IsNullOrEmpty(win) ? "explorer.exe" : Path.Combine(win, "explorer.exe");
                Process.Start(exp);
            }
            catch { }
        }

        public static List<MaintTask> All()
        {
            List<MaintTask> l = new List<MaintTask>();
            l.Add(new MaintTask
            {
                Id = "dns", Title = "Limpar o cache de DNS", Sub = "Resolve sites que não abrem ou abrem o endereço antigo", Time = "~5 s", Admin = true,
                Advice = "Esvazia a memória de nomes de sites que o Windows guarda. Resolve páginas que não carregam depois de trocar de rede ou de DNS. Não apaga nada seu. O Windows pede permissão de administrador.",
                Run = delegate(Op op) { op.Step = "Limpando o cache de DNS"; op.Current = "ipconfig /flushdns"; op.Indeterminate = true; return Code(Exec(op, "ipconfig.exe", "/flushdns", true, 60), "Cache de DNS limpo.", op); }
            });
            l.Add(new MaintTask
            {
                Id = "icons", Title = "Refazer cache de ícones e miniaturas", Sub = "Ícones em branco ou errados no Explorer, miniaturas que não aparecem", Time = "~15 s",
                Confirm = "A barra de tarefas e as janelas do Explorer vão fechar por alguns segundos e voltar sozinhas.\n\nNão fecha seus programas.",
                Advice = "Apaga só os arquivos de cache de ícones e miniaturas (iconcache e thumbcache). O Windows recria sozinho. Resolve ícones em branco, errados ou miniaturas quebradas.",
                Run = delegate(Op op)
                {
                    op.Total = 3; op.Done = 0; op.Bytes = false; op.ShowStats = true; op.Detail = "";
                    try
                    {
                        StopExplorer(op); op.Done = 1;
                        op.Step = "Apagando o cache de ícones e miniaturas"; op.Current = "";
                        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                        List<string> files = new List<string>();
                        try { string ic = Path.Combine(local, "IconCache.db"); if (File.Exists(ic)) files.Add(ic); } catch { }
                        try
                        {
                            string ex = Path.Combine(local, @"Microsoft\Windows\Explorer");
                            if (Directory.Exists(ex)) { files.AddRange(Directory.GetFiles(ex, "iconcache_*.db")); files.AddRange(Directory.GetFiles(ex, "thumbcache_*.db")); }
                        }
                        catch { }
                        foreach (string f in files)
                        {
                            if (op.Cancel) break;
                            op.Current = f; long sz = 0;
                            try { sz = new FileInfo(f).Length; File.Delete(f); op.Freed += sz; op.Items++; } catch { op.Skipped++; }
                        }
                        op.Done = 2;
                    }
                    finally { StartExplorer(op); }
                    op.Done = 3; op.Result = "Cache refeito. Os ícones voltam certos em alguns segundos.";
                    return null;
                }
            });
            l.Add(new MaintTask
            {
                Id = "explorer", Title = "Reiniciar o Explorer", Sub = "Barra de tarefas ou menu Iniciar travados", Time = "~5 s",
                Confirm = "A barra de tarefas e as janelas do Explorer vão fechar por alguns segundos e voltar sozinhas.",
                Advice = "Fecha e abre de novo o Explorer do Windows (a barra de tarefas e as janelas de pastas). Costuma destravar a barra de tarefas. Seus programas continuam abertos.",
                Run = delegate(Op op)
                {
                    op.ShowStats = false; op.Indeterminate = true;
                    try { StopExplorer(op); } finally { StartExplorer(op); }
                    op.Result = "Explorer reiniciado."; return null;
                }
            });
            l.Add(new MaintTask
            {
                Id = "store", Title = "Limpar o cache da Microsoft Store", Sub = "Store que não abre, não baixa ou trava", Time = "~30 s",
                Advice = "Roda o wsreset do Windows, que limpa o cache da Microsoft Store. Seus apps instalados e sua conta não são afetados. A Store abre sozinha no final.",
                Run = delegate(Op op) { op.ShowStats = false; op.Indeterminate = true; op.Step = "Limpando o cache da Microsoft Store"; op.Current = "wsreset.exe"; return Code(Exec(op, "wsreset.exe", "", false, 120), "Cache da Store limpo.", op); }
            });
            l.Add(new MaintTask
            {
                Id = "trim", Title = "Otimizar os discos (TRIM / desfragmentar)", Sub = "SSD recebe TRIM, HD é desfragmentado", Time = "1 a 10 min", Admin = true,
                Confirm = "Vai abrir uma janela do Windows e pode levar alguns minutos. Pode usar o PC enquanto isso.",
                Advice = "Usa a otimização oficial do Windows (defrag /O): faz TRIM nos SSDs e desfragmenta HDs. O Windows já faz isso toda semana; rode se o PC ficou lento no disco. Pede permissão de administrador.",
                Run = delegate(Op op) { op.ShowStats = false; op.Indeterminate = true; op.Step = "Otimizando os discos"; op.Current = "defrag /C /O  (acompanhe na janela do Windows)"; return Code(Exec(op, "defrag.exe", "/C /O", true, 3600), "Discos otimizados.", op); }
            });
            l.Add(new MaintTask
            {
                Id = "sfc", Title = "Verificar arquivos do Windows (SFC)", Sub = "Procura e conserta arquivos do sistema corrompidos", Time = "5 a 15 min", Admin = true,
                Confirm = "Vai abrir uma janela do Windows e levar vários minutos. Não desligue o PC até terminar.",
                Advice = "Roda o sfc /scannow, ferramenta oficial da Microsoft. Só conserta arquivos do próprio Windows, nada seu. Use quando houver travamentos ou erros estranhos. Pede permissão de administrador.",
                Run = delegate(Op op) { op.ShowStats = false; op.Indeterminate = true; op.Step = "Verificando os arquivos do Windows"; op.Current = "sfc /scannow  (acompanhe na janela do Windows)"; return Code(Exec(op, "sfc.exe", "/scannow", true, 3600), "Verificação terminada. Se o Windows consertou algo, reinicie o PC.", op); }
            });
            l.Add(new MaintTask
            {
                Id = "dism", Title = "Reparar a imagem do Windows (DISM)", Sub = "Use se o SFC achar problemas que não consegue consertar", Time = "10 a 30 min", Admin = true,
                Confirm = "Vai abrir uma janela do Windows e pode levar bastante tempo. Precisa de internet. Não desligue o PC até terminar.",
                Advice = "Roda o DISM /RestoreHealth, ferramenta oficial da Microsoft que baixa do Windows Update o que estiver danificado no sistema. Rode antes do SFC se ele falhou. Pede permissão de administrador.",
                Run = delegate(Op op) { op.ShowStats = false; op.Indeterminate = true; op.Step = "Reparando a imagem do Windows"; op.Current = "DISM /Online /Cleanup-Image /RestoreHealth  (acompanhe na janela)"; return Code(Exec(op, "dism.exe", "/Online /Cleanup-Image /RestoreHealth", true, 7200), "Reparo terminado. Reinicie o PC e rode o SFC de novo.", op); }
            });
            l.Add(new MaintTask
            {
                Id = "cleanmgr", Title = "Limpeza de disco do Windows", Sub = "Arquivos de atualização antigos, relatórios de erro, cache de entrega", Time = "abre a janela",
                Advice = "Abre a Limpeza de Disco oficial do Windows (cleanmgr) no disco C:. É onde dá para apagar também restos de atualizações antigas, que este programa não mexe.",
                Run = delegate(Op op) { op.ShowStats = false; op.Indeterminate = true; op.Step = "Abrindo a Limpeza de Disco do Windows"; Process.Start("cleanmgr.exe", "/d C"); Thread.Sleep(600); op.Result = "A janela da Limpeza de Disco foi aberta."; return null; }
            });
            l.Add(new MaintTask
            {
                Id = "winsock", Title = "Redefinir rede e Winsock", Sub = "Corrige internet instável, quedas após VPN ou erro de proxy", Time = "~10 s", Admin = true,
                Confirm = "Redefine o catálogo Winsock e limpa o cache DNS. Pode ser necessário reiniciar o PC depois.",
                Advice = "Executa 'netsh winsock reset' e 'ipconfig /flushdns'. Útil quando a internet para após desinstalar VPN/antivírus. Não apaga senhas de Wi-Fi.",
                Run = delegate(Op op)
                {
                    op.ShowStats = false; op.Indeterminate = true; op.Step = "Redefinindo catálogo Winsock"; op.Current = "netsh winsock reset";
                    int c = Exec(op, "cmd.exe", "/c netsh winsock reset && ipconfig /flushdns", true, 60);
                    HistoryLog.Add("Manutenção", "Redefinir rede e Winsock", "Rede", c == 0 ? "Sucesso" : "Erro", "Catálogo anterior", "Redefinido", false, "");
                    return Code(c, "Rede redefinida. Reinicie o PC se a conexão ainda falhar.", op);
                }
            });
            l.Add(new MaintTask
            {
                Id = "repair_widgets", Title = "Reparar Widgets e Clima (Windows modificado)", Sub = "Botão de Widgets cinza, \"gerenciado pela organização\", AtlasOS e debloat", Time = "1 a 3 min", Admin = true,
                Confirm = "Remove as políticas que bloqueiam Widgets/Notícias, confere o Windows Web Experience Pack (instala pelo winget se faltar), liga o botão na barra e reinicia o Explorer. Pede permissão de administrador.",
                Advice = "O que esta ação faz, nesta ordem:\n1) Remove as políticas de bloqueio: HKLM\\SOFTWARE\\Policies\\Microsoft\\Dsh, Windows Feeds e o valor do PolicyManager (é o que deixa o botão cinza).\n2) Confere o pacote \"Windows Web Experience Pack\", que o AtlasOS e outros removem; se faltar, tenta instalar pelo winget.\n3) Liga o botão Widgets na barra e reinicia o Explorer.\n\nO WebView2 (Edge) também é necessário. Ferramentas como o AtlasOS podem reaplicar o bloqueio se você rodar o playbook de novo.",
                Run = delegate(Op op)
                {
                    op.ShowStats = false; op.Indeterminate = true; op.Step = "Reparando Widgets"; op.Current = "políticas, pacote e barra de tarefas (acompanhe na janela)";
                    string dir = Path.Combine(Path.GetTempPath(), "wfc-widgets-" + Guid.NewGuid().ToString("N").Substring(0, 6));
                    Directory.CreateDirectory(dir);
                    string ps1 = Path.Combine(dir, "reparar.ps1"), rep = Path.Combine(dir, "relatorio.txt");
                    File.WriteAllText(ps1, WidgetsScript(rep), new System.Text.UTF8Encoding(true));
                    int c = Exec(op, "powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + ps1 + "\"", true, 900);
                    string report = File.Exists(rep) ? File.ReadAllText(rep).Trim() : "";
                    // o botão em si é uma preferência do usuário atual
                    try { using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced")) k.SetValue("TaskbarDa", 1, Microsoft.Win32.RegistryValueKind.DWord); } catch { }
                    if (c == 0) { try { StopExplorer(op); } finally { StartExplorer(op); } }
                    bool wv = WinInfo.WebView2Installed();
                    List<WinInfo.Blocker> left = WinInfo.WidgetBlockers();
                    HistoryLog.Add("Restauração", "Reparar Widgets e Clima", "Políticas / pacote", c == 0 ? "Sucesso" : "Erro", "Bloqueios: " + left.Count, report == "" ? "Sem relatório" : report.Replace("\r\n", "; ").Replace("\n", "; "), false, "");
                    try { Directory.Delete(dir, true); } catch { }
                    if (c != 0) return Code(c, "", op);
                    string msg = (report != "" ? report + "\n\n" : "") + (left.Count > 0 ? "Ainda há " + left.Count + " bloqueio(s): " + left[0].Where + "\\" + left[0].Name + ". Algo no sistema os recria; reinicie o PC e confira de novo.\n" : "Nenhum bloqueio de política restante.\n") +
                        (wv ? "" : "WebView2 não encontrado: instale o \"Microsoft Edge WebView2 Runtime\" ou os Widgets abrem em branco.\n") +
                        "Se o botão ainda estiver cinza, saia e entre no Windows (ou reinicie) para o Explorer reler as políticas.";
                    op.Result = msg; return null;
                }
            });
            l.Add(new MaintTask
            {
                Id = "sfc_verify", Title = "Só verificar arquivos do Windows (sem consertar)", Sub = "SFC no modo de verificação: relata, não altera nada", Time = "5 a 15 min", Admin = true,
                Confirm = "Abre uma janela do Windows e leva vários minutos. Não altera nenhum arquivo.",
                Advice = "Roda sfc /verifyonly. Diz se há arquivos do sistema corrompidos sem mexer em nada. Se achar, use \"Verificar arquivos do Windows (SFC)\" para consertar.",
                Run = delegate(Op op) { op.ShowStats = false; op.Indeterminate = true; op.Step = "Verificando a integridade do Windows"; op.Current = "sfc /verifyonly  (acompanhe na janela)"; return Code(Exec(op, "sfc.exe", "/verifyonly", true, 3600), "Verificação concluída. Código 0 = nenhum problema de integridade encontrado.", op); }
            });
            l.Add(new MaintTask
            {
                Id = "dism_check", Title = "Verificar a imagem do Windows (DISM, sem reparar)", Sub = "Diz se o repositório de componentes está corrompido", Time = "3 a 10 min", Admin = true,
                Confirm = "Abre uma janela do Windows. Só verifica; não repara.",
                Advice = "Roda DISM /Online /Cleanup-Image /ScanHealth. Se terminar sem erro, a imagem está íntegra. Se apontar corrupção, use \"Reparar a imagem do Windows (DISM)\".",
                Run = delegate(Op op) { op.ShowStats = false; op.Indeterminate = true; op.Step = "Examinando a imagem do Windows"; op.Current = "DISM /Online /Cleanup-Image /ScanHealth  (acompanhe na janela)"; return Code(Exec(op, "dism.exe", "/Online /Cleanup-Image /ScanHealth", true, 3600), "Verificação concluída.", op); }
            });
            l.Add(new MaintTask
            {
                Id = "chkdsk_scan", Title = "Verificar erros no disco C: (online)", Sub = "chkdsk /scan: acha erros do sistema de arquivos sem reiniciar", Time = "2 a 15 min", Admin = true,
                Confirm = "Abre uma janela do Windows. A verificação online não precisa reiniciar o PC e não altera arquivos.",
                Advice = "Roda chkdsk C: /scan. Só detecta e informa. Se houver erro, o Windows indica o reparo (chkdsk /f, que exige reiniciar).",
                Run = delegate(Op op) { op.ShowStats = false; op.Indeterminate = true; op.Step = "Verificando o disco C:"; op.Current = "chkdsk C: /scan  (acompanhe na janela)"; return Code(Exec(op, "chkdsk.exe", "C: /scan", true, 3600), "Verificação concluída. Código 0 = sem erros.", op); }
            });
            l.Add(new MaintTask
            {
                Id = "driver_backup", Title = "Fazer backup dos drivers de terceiros", Sub = "Copia todos os drivers instalados para uma pasta, antes de formatar ou atualizar", Time = "1 a 5 min", Admin = true,
                Confirm = "Exporta os drivers de terceiros instalados para uma pasta em Documentos. Não remove nem altera nada no sistema.",
                Advice = "Usa DISM /Online /Export-Driver para copiar cada driver (arquivos .inf, .sys etc.) para Documentos\\WinFolderCleaner-Drivers\\data-hora. Serve para reinstalar depois (Gerenciador de Dispositivos > Atualizar driver > Procurar) ou se uma atualização de driver der problema.",
                Run = delegate(Op op)
                {
                    op.ShowStats = false; op.Indeterminate = true; op.Step = "Exportando drivers";
                    string dest = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WinFolderCleaner-Drivers", DateTime.Now.ToString("yyyy-MM-dd_HH-mm"));
                    Directory.CreateDirectory(dest); op.Current = dest;
                    int c = Exec(op, "dism.exe", "/Online /Export-Driver /Destination:\"" + dest + "\"", true, 1800);
                    int n = 0; try { n = Directory.GetDirectories(dest).Length; } catch { }
                    HistoryLog.Add("Drivers", "Backup de drivers", dest, c == 0 ? "Sucesso" : "Erro", "—", n + " pacote(s)", false, "");
                    return Code(c, "Backup feito: " + n + " pacote(s) de driver em\n" + dest, op);
                }
            });
            l.Add(new MaintTask
            {
                Id = "restore_point", Title = "Criar um ponto de restauração do Windows", Sub = "Um \"salvar jogo\" do sistema antes de mexer em ajustes, drivers ou programas", Time = "~30 s", Admin = true,
                Confirm = "O Windows vai pedir permissão de administrador e criar o ponto de restauração. Seus arquivos não são alterados.",
                Advice = "Cria um ponto de restauração (Checkpoint-Computer). Se algo der errado depois de um ajuste, driver ou instalação, você volta o Windows a este momento em Painel de Controle > Recuperação > Abrir Restauração do Sistema. Seus documentos não são afetados.\n\nO Windows só deixa criar um ponto a cada 24 horas, e a Proteção do Sistema precisa estar ligada no disco C: (Propriedades do Sistema > Proteção do Sistema). Nos dois casos o programa avisa o que aconteceu.",
                Run = delegate(Op op)
                {
                    bool created, hitLimit;
                    return CreateRestorePoint(op, out created, out hitLimit);
                }
            });
            return l;
        }

        // Reutilizado pela tarefa de manutenção e pelo fluxo obrigatório do Desinstalador (Fase 1).
        public static string CreateRestorePoint(Op op, out bool created, out bool hitLimit)
        {
            created = false;
            hitLimit = false;
            if (op != null)
            {
                op.ShowStats = false;
                op.Indeterminate = true;
                op.Step = "Criando o ponto de restauração";
                op.Current = "pode levar alguns segundos";
            }
            if (!Ctx.IsWindows)
            {
                if (op != null) op.Result = "Ponto de restauração disponível apenas no Windows.";
                return "Ponto de restauração disponível apenas no Windows.";
            }
            string dir = Path.Combine(Path.GetTempPath(), "wfc-rp-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            try
            {
                Directory.CreateDirectory(dir);
                string ps1 = Path.Combine(dir, "ponto.ps1"), rep = Path.Combine(dir, "relatorio.txt");
                File.WriteAllText(ps1, RestorePointScript(rep), new System.Text.UTF8Encoding(true));
                int c = Exec(op, "powershell.exe", "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + ps1 + "\"", true, 300);
                string report = File.Exists(rep) ? File.ReadAllText(rep).Trim() : "";
                if (c != 0) return Code(c, "", op);
                string outcome = RestorePointOutcome(report);
                created = report.StartsWith("OK", StringComparison.Ordinal);
                hitLimit = report.StartsWith("LIMIT", StringComparison.Ordinal);
                HistoryLog.Add("Restauração", "Ponto de restauração do Windows", "Proteção do Sistema", created ? "Sucesso" : "Aviso", "—", outcome, false, "");
                if (report.StartsWith("ERR", StringComparison.Ordinal)) return outcome;
                if (op != null) op.Result = outcome;
                return null;
            }
            catch (Exception ex)
            {
                return Explain(ex);
            }
            finally
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            }
        }

        static string RestorePointScript(string reportPath)
        {
            return @"$ErrorActionPreference = 'Stop'
$r = '" + reportPath.Replace("'", "''") + @"'
try {
  $before = @(Get-ComputerRestorePoint -ErrorAction SilentlyContinue).Count
  Checkpoint-Computer -Description 'WinFolderCleaner' -RestorePointType MODIFY_SETTINGS -WarningAction SilentlyContinue
  $after = @(Get-ComputerRestorePoint -ErrorAction SilentlyContinue).Count
  if ($after -gt $before) { Set-Content -Path $r -Value 'OK' -Encoding UTF8 } else { Set-Content -Path $r -Value 'LIMIT' -Encoding UTF8 }
} catch { Set-Content -Path $r -Value ('ERR|' + $_.Exception.Message) -Encoding UTF8 }
exit 0
";
        }

        // Traduz o relatório do script para uma frase que o usuário entende (testado em tests/Tests.cs)
        public static string RestorePointOutcome(string report)
        {
            report = (report ?? "").Trim();
            if (report.StartsWith("OK", StringComparison.Ordinal)) return "Ponto de restauração criado. Para voltar a ele: Painel de Controle > Recuperação > Abrir Restauração do Sistema.";
            if (report.StartsWith("LIMIT", StringComparison.Ordinal)) return "O Windows não criou um novo ponto: ele só permite um a cada 24 horas, e já existe um recente. Você pode usar o que já existe.";
            if (report.StartsWith("ERR", StringComparison.Ordinal))
            {
                string why = report.Length > 4 ? report.Substring(4).Trim() : "";
                return "O Windows não conseguiu criar o ponto" + (why != "" ? ": " + why : ".") + "\nConfira se a Proteção do Sistema está ligada no disco C: (Propriedades do Sistema > Proteção do Sistema).";
            }
            return "Não consegui confirmar se o ponto foi criado. Confira em Painel de Controle > Recuperação > Abrir Restauração do Sistema.";
        }

        // Script elevado do reparo de Widgets. Escreve um relatório em texto com o que realmente encontrou/fez.
        static string WidgetsScript(string reportPath)
        {
            return @"$ErrorActionPreference = 'SilentlyContinue'
$out = New-Object System.Collections.ArrayList
function Note($t) { [void]$out.Add($t) }
foreach ($k in @('HKLM:\SOFTWARE\Policies\Microsoft\Dsh','HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Feeds','HKCU:\SOFTWARE\Policies\Microsoft\Windows\Windows Feeds')) {
  if (Test-Path $k) { Remove-Item $k -Recurse -Force; if (-not (Test-Path $k)) { Note ('Removida a política ' + $k) } else { Note ('NÃO consegui remover ' + $k) } }
}
$pm = 'HKLM:\SOFTWARE\Microsoft\PolicyManager\default\NewsAndInterests\AllowNewsAndInterests'
if (Test-Path $pm) { $v = (Get-ItemProperty $pm).value; if ($v -eq 0) { Set-ItemProperty $pm -Name value -Value 1; Note 'PolicyManager NewsAndInterests: 0 -> 1' } }
$pkg = Get-AppxPackage -AllUsers 'MicrosoftWindows.Client.WebExperience'
if ($pkg) { Note ('Windows Web Experience Pack presente (' + $pkg[0].Version + ')') }
else {
  Note 'Windows Web Experience Pack AUSENTE (removido por debloat). Tentando instalar pelo winget...'
  $w = Get-Command winget -ErrorAction SilentlyContinue
  if ($w) {
    & winget install --id 9MSSGKG348SP --source msstore --accept-package-agreements --accept-source-agreements --silent | Out-Null
    $pkg = Get-AppxPackage -AllUsers 'MicrosoftWindows.Client.WebExperience'
    if ($pkg) { Note 'Web Experience Pack instalado.' } else { Note 'winget não conseguiu instalar (a Microsoft Store pode estar removida). Instale o ""Windows Web Experience Pack"" pela Store.' }
  } else { Note 'winget não encontrado neste Windows; instale o ""Windows Web Experience Pack"" pela Microsoft Store.' }
}
Set-Content -Path '" + reportPath.Replace("'", "''") + @"' -Value ($out -join [Environment]::NewLine) -Encoding UTF8
exit 0
";
        }

        public static string Explain(Exception ex)
        {
            Win32Exception w = ex as Win32Exception;
            if (w != null && w.NativeErrorCode == 1223) return "Você cancelou o aviso de administrador do Windows. Nada foi feito.";
            return ex.Message;
        }
    }
}

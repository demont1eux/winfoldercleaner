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
            try { Process.Start("explorer.exe"); } catch { }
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
                Id = "unblock_widgets", Title = "Desbloquear políticas de Widgets e Clima", Sub = "Remove bloqueios de registro deixados por ferramentas de debloat", Time = "~5 s", Admin = true,
                Confirm = "Remove eventuais políticas de grupo locais que bloqueiam Widgets (Dsh) e Notícias/Clima (Windows Feeds). Pede permissão de administrador.",
                Advice = "Algumas ferramentas de debloat bloqueiam Widgets/Clima via HKLM\\SOFTWARE\\Policies. Esta ação remove apenas esses bloqueios de política e reinicia o Explorer.",
                Run = delegate(Op op)
                {
                    op.ShowStats = false; op.Indeterminate = true; op.Step = "Removendo bloqueios de política de Widgets/Feeds";
                    int c = Exec(op, "cmd.exe", "/c reg delete \"HKLM\\SOFTWARE\\Policies\\Microsoft\\Dsh\" /f >nul 2>&1 & reg delete \"HKLM\\SOFTWARE\\Policies\\Microsoft\\Windows\\Windows Feeds\" /f >nul 2>&1 & exit /b 0", true, 30);
                    HistoryLog.Add("Restauração", "Desbloquear políticas de Widgets e Clima", "HKLM Policies", c == 0 ? "Sucesso" : "Erro", "Políticas de bloqueio", "Removidas", false, "");
                    return Code(c, "Políticas desbloqueadas. Ative Widgets/Clima em Otimização > Ajustes e reinicie o Explorer.", op);
                }
            });
            return l;
        }

        public static string Explain(Exception ex)
        {
            Win32Exception w = ex as Win32Exception;
            if (w != null && w.NativeErrorCode == 1223) return "Você cancelou o aviso de administrador do Windows. Nada foi feito.";
            return ex.Message;
        }
    }
}

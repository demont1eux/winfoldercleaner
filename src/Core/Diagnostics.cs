using System;
using System.Collections.Generic;
using System.Linq;

namespace WinFolderCleanerApp
{
    public class DiagFinding
    {
        public string Category = "";   // CPU, GPU, Temperatura, RAM, VRAM, Drivers
        public string Severity = "OK"; // OK, Atenção, Crítico
        public string Title = "";
        public string Summary = "";
        public string Causes = "";
        public string Solutions = "";
        public int GoTab = -1;
        public string ActionLabel = "";
    }

    // Diagnóstico Inteligente: analisa CPU, GPU, Temperatura, RAM, VRAM e Drivers com dados reais
    // (nunca inventa métricas; quando um sensor não está disponível, informa o motivo).
    public static class Diagnostics
    {
        public static List<DiagFinding> Analyze(HwSnapshot snap, List<DriverItem> drivers, List<GpuRow> gpuRows)
        {
            List<DiagFinding> list = new List<DiagFinding>();
            if (snap != null)
            {
                // 1. CPU
                if (snap.CpuUsagePct >= 90)
                {
                    list.Add(new DiagFinding
                    {
                        Category = "CPU", Severity = "Crítico",
                        Title = "Uso de CPU muito elevado (" + snap.CpuUsagePct.ToString("0") + "%)",
                        Summary = "O processador está próximo do limite, causando travamentos e quedas de FPS.",
                        Causes = "• Processos pesados em segundo plano (atualizações, navegadores, indexadores)\n• Aplicativo travado consumindo núcleo inteiro",
                        Solutions = "• Abra a aba Processos e ordene por CPU para identificar o responsável\n• Use o Modo Gamer em Otimização antes de jogar",
                        GoTab = 5, ActionLabel = "Ver Processos"
                    });
                }
                else if (snap.CpuClockMhz > 0 && snap.CpuMaxClockMhz > 0 && snap.CpuUsagePct >= 45 && snap.CpuClockMhz < snap.CpuMaxClockMhz * 0.65)
                {
                    list.Add(new DiagFinding
                    {
                        Category = "CPU", Severity = "Atenção",
                        Title = "Possível redução de clock (Throttling) na CPU",
                        Summary = "Clock atual (" + snap.CpuClockMhz + " MHz) bem abaixo do máximo (" + snap.CpuMaxClockMhz + " MHz) mesmo sob carga.",
                        Causes = "• Plano de energia em Economia de Energia\n• Temperatura elevada reduzindo a frequência automaticamente (thermal throttling)",
                        Solutions = "• Em Otimização, selecione o plano Alto Desempenho (se for PC de mesa)\n• Verifique a temperatura da CPU e limpeza dos coolers",
                        GoTab = 7, ActionLabel = "Abrir Otimização"
                    });
                }
                else
                {
                    list.Add(new DiagFinding
                    {
                        Category = "CPU", Severity = "OK",
                        Title = "Processador operando normalmente (" + snap.CpuUsagePct.ToString("0") + "%)",
                        Summary = snap.CpuName + (snap.CpuClockMhz > 0 ? " · " + snap.CpuClockMhz + " MHz" : ""),
                        Causes = "Nenhum gargalo imediato detectado na CPU.",
                        Solutions = "Mantenha drivers do chipset atualizados e evite excesso de apps na inicialização."
                    });
                }

                // 2. Temperatura
                if (snap.CpuTempC.HasValue && snap.CpuTempC.Value >= 85)
                {
                    list.Add(new DiagFinding
                    {
                        Category = "Temperatura", Severity = "Crítico",
                        Title = "Temperatura da CPU crítica (" + snap.CpuTempC.Value.ToString("0.0") + " °C)",
                        Summary = "Acima de 85 °C o processador reduz clock para se proteger.",
                        Causes = "• Pasta térmica ressecada ou cooler mal encaixado\n• Poeira nos filtros/radiador ou fluxo de ar insuficiente",
                        Solutions = "• Limpe poeira das ventoinhas e verifique se o cooler gira normalmente\n• Considere trocar a pasta térmica ou melhorar a ventilação do gabinete",
                        GoTab = 8, ActionLabel = "Monitorar em Desempenho"
                    });
                }
                else if (snap.GpuTempC.HasValue && snap.GpuTempC.Value >= 85)
                {
                    list.Add(new DiagFinding
                    {
                        Category = "Temperatura", Severity = "Crítico",
                        Title = "Temperatura da GPU crítica (" + snap.GpuTempC.Value.ToString("0.0") + " °C)",
                        Summary = "Placa de vídeo muito quente; pode haver thermal throttling.",
                        Causes = "• Curva de ventoinha muito conservadora ou fan parada\n• Gabinete abafado ou poeira no dissipador",
                        Solutions = "• Ajuste a curva de ventoinha no software da GPU\n• Verifique fluxo de ar e temperatura ambiente",
                        GoTab = 4, ActionLabel = "Ver GPU"
                    });
                }
                else if (snap.Disks != null && snap.Disks.Any(d => d.TempC.HasValue && d.TempC.Value >= 58))
                {
                    var hot = snap.Disks.First(d => d.TempC.HasValue && d.TempC.Value >= 58);
                    list.Add(new DiagFinding
                    {
                        Category = "Temperatura", Severity = "Atenção",
                        Title = "SSD/Disco aquecido (" + hot.Name + ": " + hot.TempC.Value.ToString("0") + " °C)",
                        Summary = "Acima de 58 °C unidades NVMe podem reduzir velocidade de gravação.",
                        Causes = "• Falta de dissipador M.2 ou proximidade com a placa de vídeo",
                        Solutions = "• Melhore o fluxo de ar sobre o slot M.2 ou instale um dissipador térmico simples"
                    });
                }
                else
                {
                    string tDesc = "CPU: " + (snap.CpuTempC.HasValue ? snap.CpuTempC.Value.ToString("0") + " °C" : "N/D") +
                        " · GPU: " + (snap.GpuTempC.HasValue ? snap.GpuTempC.Value.ToString("0") + " °C" : "N/D");
                    list.Add(new DiagFinding
                    {
                        Category = "Temperatura", Severity = snap.CpuTempC.HasValue || snap.GpuTempC.HasValue ? "OK" : "Atenção",
                        Title = snap.CpuTempC.HasValue || snap.GpuTempC.HasValue ? "Temperaturas dentro da faixa segura" : "Sensores térmicos limitados pelo Windows/BIOS",
                        Summary = tDesc,
                        Causes = snap.CpuTempC.HasValue ? "Refrigeração adequada no momento." : "O Windows não expõe sensores internos de alguns chipsets sem driver dedicado ou permissão de administrador.",
                        Solutions = snap.CpuTempC.HasValue ? "Continue monitorando durante jogos ou benchmarks." : "Execute a HUD como administrador ou abra o LibreHardwareMonitor para leitura por núcleo."
                    });
                }

                // 3. RAM
                if (snap.RamUsagePct >= 88)
                {
                    list.Add(new DiagFinding
                    {
                        Category = "RAM", Severity = "Crítico",
                        Title = "Memória RAM quase cheia (" + snap.RamUsagePct + "% · " + Fmt.Size(snap.RamUsedBytes) + ")",
                        Summary = "Pouca RAM livre força o Windows a usar o disco (paginação), causando engasgos.",
                        Causes = "• Muitas abas de navegador, launchers ou apps em segundo plano\n• Programas iniciando com o Windows sem necessidade",
                        Solutions = "• Feche apps desnecessários na aba Processos ou Modo Gamer\n• Revise a aba Inicialização para desativar programas pesados",
                        GoTab = 5, ActionLabel = "Ver Processos"
                    });
                }
                else if (snap.RamUsagePct >= 75)
                {
                    list.Add(new DiagFinding
                    {
                        Category = "RAM", Severity = "Atenção",
                        Title = "Uso moderado/alto de RAM (" + snap.RamUsagePct + "%)",
                        Summary = Fmt.Size(snap.RamUsedBytes) + " de " + Fmt.Size(snap.RamTotalBytes) + " em uso.",
                        Causes = "• Vários aplicativos abertos simultaneamente",
                        Solutions = "• Use o Modo Gamer em Otimização antes de abrir jogos pesados",
                        GoTab = 7, ActionLabel = "Modo Gamer"
                    });
                }
                else
                {
                    list.Add(new DiagFinding
                    {
                        Category = "RAM", Severity = "OK",
                        Title = "Memória RAM saudável (" + snap.RamUsagePct + "%)",
                        Summary = Fmt.Size(snap.RamUsedBytes) + " / " + Fmt.Size(snap.RamTotalBytes),
                        Causes = "Boa folga de memória disponível.",
                        Solutions = "Nenhuma ação necessária."
                    });
                }

                // 4. VRAM & GPU
                if (snap.VramTotalBytes > 0)
                {
                    double vPct = 100.0 * snap.VramUsedBytes / snap.VramTotalBytes;
                    GpuRow topGpu = gpuRows != null ? gpuRows.Where(g => g.Running).OrderByDescending(g => g.Vram).FirstOrDefault() : null;
                    if (vPct >= 82)
                    {
                        list.Add(new DiagFinding
                        {
                            Category = "VRAM", Severity = "Crítico",
                            Title = "Uso elevado de VRAM (" + vPct.ToString("0") + "% · " + Fmt.Size(snap.VramUsedBytes) + ")",
                            Summary = (topGpu != null ? "Maior consumidor: " + topGpu.Name + " (" + Fmt.Size(topGpu.Vram) + "). " : "") + "Falta de VRAM causa queda brusca de FPS.",
                            Causes = "• Overlays com gravação contínua (ex.: NVIDIA Overlay / Replay Instantâneo)\n• Navegadores ou Discord com aceleração de hardware abertos junto com jogos",
                            Solutions = "• Abra a aba GPU para ver quem consome mais VRAM\n• Desative Replay Instantâneo ou aceleração gráfica em apps secundários",
                            GoTab = 4, ActionLabel = "Inspecionar GPU"
                        });
                    }
                    else
                    {
                        list.Add(new DiagFinding
                        {
                            Category = "VRAM", Severity = "OK",
                            Title = "Memória de vídeo (VRAM) equilibrada (" + vPct.ToString("0") + "%)",
                            Summary = Fmt.Size(snap.VramUsedBytes) + " / " + Fmt.Size(snap.VramTotalBytes) + (topGpu != null ? " · Topo: " + topGpu.Name : ""),
                            Causes = "Uso normal da placa de vídeo.",
                            Solutions = "Se notar travamentos em jogos, verifique na aba GPU quais apps estão usando aceleração gráfica."
                        });
                    }
                }
            }

            // 5. Drivers
            if (drivers != null && drivers.Count > 0)
            {
                int errCount = drivers.Count(d => d.Status == "Com problema");
                int unsignedCount = drivers.Count(d => d.Status == "Sem assinatura");
                int missingCount = drivers.Count(d => d.Status == "Sem driver");
                int oldCount = drivers.Count(d => d.Status == "Antigo");
                int disabledCount = drivers.Count(d => d.Status == "Desativado" || d.Status == "Desconectado");
                if (errCount > 0 || unsignedCount > 0 || missingCount > 0 || oldCount > 0)
                {
                    List<string> parts = new List<string>();
                    if (errCount > 0) parts.Add(errCount + " com erro");
                    if (unsignedCount > 0) parts.Add(unsignedCount + " sem assinatura");
                    if (missingCount > 0) parts.Add(missingCount + " sem driver");
                    if (oldCount > 0) parts.Add(oldCount + " antigo(s)");
                    if (disabledCount > 0) parts.Add(disabledCount + " desativado(s)");
                    bool severe = errCount > 0 || unsignedCount > 0;
                    string causes = missingCount > 0
                        ? "• Dispositivos sem driver (código 28, como 'Controlador de barramento SM' ou 'Dispositivo PCI') são identificadores do chipset da placa-mãe sem pacote INF instalado — não indicam falha grave de hardware\n• Dispositivos apenas desativados (código 22) não causam erro"
                        : "• Drivers de vídeo, rede, áudio ou Bluetooth sem atualização recente ou com falha no Gerenciador de Dispositivos\n• Dispositivos apenas desativados (código 22) são listados separadamente";
                    list.Add(new DiagFinding
                    {
                        Category = "Drivers", Severity = severe ? "Crítico" : "Atenção",
                        Title = string.Join(" · ", parts.ToArray()),
                        Summary = missingCount > 0 && !severe
                            ? "Há dispositivo(s) aguardando o pacote de chipset/driver (código 28). O PC continua funcional; clique em 'Auditar Drivers' para ver o guia completo."
                            : "O WinFolderCleaner apenas audita drivers (não baixa instaladores por segurança). Confira se há atualizações oficiais.",
                        Causes = causes,
                        Solutions = "• Abra 'Auditar Drivers' para rodar a revarredura PnP, ver o Hardware ID e abrir o Microsoft Catalog\n• Confira 'Windows Update (drivers)' > Atualizações Opcionais ou instale o Chipset Software oficial (Intel / AMD)",
                        GoTab = 7, ActionLabel = "Auditar Drivers"
                    });
                }
                else
                {
                    list.Add(new DiagFinding
                    {
                        Category = "Drivers", Severity = "OK",
                        Title = "Drivers principais íntegros (" + drivers.Count + " verificados" + (disabledCount > 0 ? " · " + disabledCount + " desativado(s)" : "") + ")",
                        Summary = "Nenhum erro ativo de dispositivo e todos os drivers críticos assinados e atualizados.",
                        Causes = disabledCount > 0 ? "Há dispositivo(s) desativado(s) manualmente (código 22), sem falha crítica." : "Nenhum conflito detectado.",
                        Solutions = "Faça backup periódico dos drivers em Otimização > Drivers."
                    });
                }
            }

            return list;
        }
    }
}

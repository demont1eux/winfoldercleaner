namespace WinFolderCleanerApp
{
    // Notas da versão instalada, embutidas no programa: a Central de Atualizações mostra isso mesmo sem internet.
    // Mantenha em sincronia com a seção desta versão no CHANGELOG.md (o teste automático confere o número da versão).
    public static class WhatsNew
    {
        public const string Version = "4.2.0";

        public const string Notes =
@"## Redesign completo de UI/UX (v4.2)
- **Visual inspirado no Windows 11**: hierarquia limpa, tokens unificados entre temas (Azul-noite, Claro, AMOLED e mais 5 modos), ícones vetoriais consistentes em todas as abas e feedbacks discretos em toast.
- **Otimização e HUD refeitas**: nova barra de navegação por abas (`TabStrip`), subfiltros no Modo Gamer, Duplicados e Drivers, detalhes estruturados em seções e painel de HUD dividido em 3 sub-abas (Visual & Layout, Métricas na tela e Comportamento & FPS).
- **Todas as abas padronizadas**: Limpeza, Saúde & Diagnóstico, Desempenho (com 3 gráficos ao vivo: CPU, RAM e GPU), Meu PC, Processos, Conexões, Inicialização, GPU, Discos, Armazenamento e Histórico com diálogos e controles consistentes.
- **Sidebar adaptável e compatível com qualquer DPI/resolução**: menu lateral compacto com rolagem própria quando a janela é reduzida (mínimo 980×640).

## Performance, segurança e HUD real
- **Nova tela Início e tabelas limpas**: painel Bento completo com limpeza rápida, botão **Liberar RAM** em 1 clique e grade de atalhos; listas mais limpas com tags em pílula arredondada e remoção de colunas redundantes.
- **Drivers, VRAM e segurança reforçada**: código 22 tratado como Desativado (não crítico), diagnóstico automático para `Controlador de barramento SM` / `Dispositivo PCI` com Hardware ID e link para o Microsoft Catalog + Windows Update, além de proteção extra no `Guard`.
- **HUD em tempo real estilo Afterburner**: alterações aplicadas na hora com a HUD ligada (sem reiniciar a HUD), clock de VRAM via NVML, preset **Afterburner** sem fundo e limiares térmicos configuráveis.

## Início e Armazenamento (4.0.1 / 4.1)
- **Aba Início**: estado do PC, limpeza recomendada, espaço em disco, dados do computador e gráfico de limpezas recentes.
- **Armazenamento e Discos**: leitura nativa (`FindFirstFileEx`), threads compartilhadas, maiores arquivos, Treemap squarified, saúde S.M.A.R.T. dos discos e central de atualização integrada.";
    }
}

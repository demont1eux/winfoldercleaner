namespace WinFolderCleanerApp
{
    // Notas da versão instalada, embutidas no programa: a Central de Atualizações mostra isso mesmo sem internet.
    // Mantenha em sincronia com a seção desta versão no CHANGELOG.md (o teste automático confere o número da versão).
    public static class WhatsNew
    {
        public const string Version = "4.4.0";

        public const string Notes =
@"## Novidades da versão 4.4
- **Correção definitiva de bordas escuras e artefatos ao redimensionar**: painéis com buffer duplo e `ResizeRedraw` (`BufferedPanel`) e sincronização completa de tema em controles ocultos (`Extra`, `BottomCtl`, `PerfPage`) ao trocar entre temas escuros e claro.
- **Aba Início e gráficos mais equilibrados**: altura proporcional dos cartões de **Ações úteis e atalhos** em telas maximizadas (1080p+), detalhes extras no cartão de disco e centralização óptica aprimorada em `ScoreGauge`, `SparkChart` e `SegCard`.
- **Ícones reais mais confiáveis para apps**: resolução ampliada de executáveis (`App Paths`, `WindowsApps`, `System32`), suporte a atalhos `.lnk` e ícone grande (`32×32`) com fallback em emblema tipográfico quando protegido.
- **Novas ações em Configurações**: botões para **Limpar logs do programa** (`app.log` e `erro.log`) e **Restaurar configurações padrão**.
- **Polimento visual e navegação por teclado**: anéis de foco discretos (`ShowFocusCues`), rolagem na barra lateral em janelas menores e cabeçalhos elevados nas listas.

## Base v4.3 / v4.2 / v4.1 / v4.0
- **Armazenamento, Discos e atualização**: tema Padrão (Azul-noite) + 7 temas, cor personalizada `#RRGGBB`, diálogos temáticos (`AppDialog`), `Liberar RAM`, cache LRU no `RowList`, Treemap squarified, saúde S.M.A.R.T. dos discos, HUD estilo Afterburner e central de atualização integrada.";
    }
}

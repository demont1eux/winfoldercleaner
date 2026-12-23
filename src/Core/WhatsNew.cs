namespace WinFolderCleanerApp
{
    // Notas da versão instalada, embutidas no programa: a Central de Atualizações mostra isso mesmo sem internet.
    // Mantenha em sincronia com a seção desta versão no CHANGELOG.md (o teste automático confere o número da versão).
    public static class WhatsNew
    {
        public const string Version = "4.3.0";

        public const string Notes =
@"## Novidades da versão 4.3
- **Nova aba Configurações**: galeria visual com tema **Padrão** em destaque, escolha de qualquer cor personalizada (`#RRGGBB` + seletor visual), escala de texto, opção de iniciar com o Windows (normal ou minimizado) e aba inicial configurável.
- **Barra lateral com Disco Local (`C:`)**: visualização em tempo real do espaço do disco principal acima do botão de tema.
- **Aba Início refeita e diálogos próprios**: painel Bento com **Liberar RAM** em 1 clique, cartões clicáveis de sensores e substituição das janelas brancas do Windows por diálogos temáticos (`AppDialog`).
- **Listas limpas, drivers e HUD ao vivo**: remoção de colunas redundantes, identificação de chipset para dispositivos código 28 (`pnputil` + Microsoft Catalog), atualização imediata da HUD ligada e seletor rápido de posição nos cantos.

## Base v4.2 / v4.1 / v4.0
- **Performance e rolagem**: cache LRU por linha no `RowList`, `DetailView` com bitmap em cache, `DeferWindowPos` em bloco na HUD e buscas com debounce.
- **Armazenamento, Discos e atualização**: leitura nativa (`FindFirstFileEx`), Treemap squarified, saúde S.M.A.R.T. dos discos, HUD estilo Afterburner com clock de VRAM e central de atualização integrada.";
    }
}

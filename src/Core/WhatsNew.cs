namespace WinFolderCleanerApp
{
    // Notas da versão instalada, embutidas no programa: a Central de Atualizações mostra isso mesmo sem internet.
    // Mantenha em sincronia com a seção desta versão no CHANGELOG.md (o teste automático confere o número da versão).
    public static class WhatsNew
    {
        public const string Version = "4.5.0";

        public const string Notes =
@"## Novidades da versão 4.5
- **Novo Desinstalador completo e organizado**: aba unificada com **Programas**, **Jogos Steam** e **Apps do Windows**, barra de ações enxuta (apenas 3 botões por aba) e botão **Modo Caça** no cabeçalho.
- **Desinstalação simples ou com ponto de restauração**: escolha entre desinstalar direto (mais rápido e seguro, com busca de sobras automática) ou criar ponto de restauração antes. Comandos `HKCU` nunca são elevados sem aviso explícito e exibição do comando exato.
- **Sobras em 3 níveis (Seguro, Moderado, Avançado)**: arquivos, Registro, serviços, tarefas agendadas, inicialização e atalhos (`.lnk` via `IShellLinkW`), com motivo e grau de confiança. Apenas itens de **Alta confiança** vêm marcados; backup automático `.reg` (chaves/serviços) e XML (tarefas) antes de remover.
- **Steam**: leitura de `libraryfolders.vdf` e `appmanifest_*.acf` em todas as bibliotecas, `steam://uninstall/<appid>`, limpeza de `shadercache` só se o manifesto realmente sumir e preservação total de saves.
- **Apps do Windows (Appx/MSIX) e Edge**: remoção oficial só para mim ou todos os usuários, proteção rígida para Store, WebView2 e frameworks, e orientação oficial para o Edge (sem editar `Software\Policies` ou falsificar região).
- **Modo Caça**: mira arrastável (`WindowFromPoint` + UWP `CoreWindow`) ou arraste de atalho `.lnk`/`.exe`, bloqueando processos do Windows e o próprio app. `Esc` cancela.
- **Limpador de navegadores**: Chrome, Edge, Brave, Opera/GX, Vivaldi e Firefox em todos os perfis, dentro de **Limpeza**. Padrão só cache; `Service Worker\CacheStorage`, cookies e histórico desmarcados com aviso; senhas, favoritos, extensões e `places.sqlite` protegidos.
- **Armazenamento avançado**: painel de detalhes lateral com dono NTFS, editor, assinatura digital (Authenticode), datas, prévia de imagens e textos, seleção múltipla com total, botão **Quem usa?** e explicação oficial para itens do Windows (`WinSxS`, `Windows.old`, `hiberfil.sys`, `pagefile.sys`, `Installer`).

## Base v4.4 / v4.3 / v4.2 / v4.1 / v4.0
- **Armazenamento, Discos e atualização**: 8 temas visuais, cor personalizada `#RRGGBB`, diálogos temáticos (`AppDialog`), `Liberar RAM`, cache LRU no `RowList`, Treemap squarified, saúde S.M.A.R.T. dos discos, HUD estilo Afterburner e central de atualização integrada.";
    }
}

# Changelog

## 4.5.0

### Desinstalador completo, Modo Caça, Navegadores e Visualizadores
- **Desinstalador unificado e mais limpo**: nova aba `Desinstalador` com sub-abas `Programas`, `Jogos Steam` e `Apps do Windows`, layout reorganizado (1 linha de filtros e 3 botões de ação por aba) e ícone real via `ExtractIconEx`.
- **Desinstalação simples ou com restauração**: opção **Desinstalar (simples)** (sem esperar ponto de restauração, mantendo todas as proteções) e **Com restauração**; elevação por ação com aviso explícito para comandos `HKCU` mostrando o comando exato.
- **Desinstalação forçada e validador próprio (`UninstallGuard`)**: sem afrouxar `Core/Guard.cs`, permite apenas pastas de apps validadas (inclusive `Program Files\NomeDoApp`, `AppData` e `ProgramData`), bloqueia pastas compartilhadas e raízes, faz backup `.reg` automático em `backups\reg\` e envia arquivos para a Lixeira.
- **Busca de sobras em 3 níveis (`Seguro`, `Moderado`, `Avançado`)**: arquivos, Registro, serviços (backup `.reg` em `backups\services`), tarefas agendadas (backup XML em `backups\tasks`), inicialização e atalhos `.lnk` (`IShellLinkW`), com motivo e confiança; só **Alta confiança** vem marcada.
- **Steam**: leitura de `libraryfolders.vdf` e `appmanifest_*.acf`, remoção via `steam://uninstall/<appid>`, limpeza de `shadercache` apenas se o manifesto realmente desaparecer, validação de `installdir`, aviso ao desinstalar o cliente Steam e preservação de saves.
- **Apps do Windows (Appx/MSIX) e Edge**: remoção oficial ("só para mim" vs "todos os usuários"), lista de proteção rígida (Store, WebView2, frameworks, sistema) e orientação oficial para o Edge sem gravar em `Software\Policies` nem falsificar região.
- **Modo Caça**: mira arrastável (`WindowFromPoint` + UWP `CoreWindow`) ou atalho `.lnk`/`.exe` arrastado, bloqueando processos do Windows e o próprio app (`Esc` cancela). Ícones da bandeja não são injetados — o app explica a limitação e oferece atalho para Processos/Inicialização.
- **Limpador de navegadores (em Limpeza)**: Chrome, Edge, Brave, Opera, Opera GX, Vivaldi e Firefox com todos os perfis, exibindo os **ícones reais dos navegadores**. Só cache marcado por padrão; `Service Worker\CacheStorage`, cookies e histórico desmarcados com aviso; senhas, favoritos, extensões e `places.sqlite` protegidos; nunca encerra navegador aberto.
- **Ícones reais em todo o app**: `IconCache` agora também lê logos `.png`/`.jpg` de pacotes Appx/MSIX (`AppxManifest.xml`) e `RowList` prioriza sempre o ícone real do aplicativo/navegador antes do ícone vetorial de fallback.
- **Sobras com abrir pasta**: `LeftoverDialog` ganhou botões **Abrir pasta** (também via duplo clique) e **Copiar caminho**, com espaçamento revisado e clique simples só selecionando (sem marcar/desmarcar acidentalmente).
- **Modo Caça aprimorado**: cursor de mira de alto contraste desenhado em GDI+, moldura luminosa em tempo real destacando a janela alvo (`WS_EX_TRANSPARENT | WS_EX_NOACTIVATE`), badge com processo/PID e ícone real na janela e no diálogo de resultado.
- **Navegação exata para Limpeza**: botões `Limpar caches`, `Revisar e limpar` e o atalho da aba `Saúde` agora abrem sempre `Limpeza › Sistema e caches` com o filtro e seleção corretos, mesmo se a sub-aba `Navegadores` estivesse aberta antes.
- **Visualizadores avançados (Armazenamento)**: painel lateral de detalhes com dono NTFS, editor, assinatura digital Authenticode (`WinVerifyTrust`), datas, prévia de imagens e textos, botão **Quem usa?** (`FileLock`), seleção múltipla com soma total antes de excluir e explicador oficial para itens do Windows (`WinSxS`, `Windows.old`, `hiberfil.sys`, `pagefile.sys`, `Installer`).
- **Integração com o AutoTeskClicker**: nova seção nas Configurações para baixar/atualizar o [AutoTeskClicker](https://github.com/demont1eux/AutoTeskClicker) com verificação PE + SHA-256, abrir em 1 clique, exportar/importar `.json` e `AutoClickerPro.ini` legado e sincronizar tema/idioma.
- **Idioma (English / Português / Español)**: seletor de idioma nas Configurações (padrão inglês) sincronizado via `%APPDATA%\WinFolderCleaner\lang.txt` com o AutoTeskClicker.
- **Testes isolados**: `AppPaths.OverrideDir` impede que testes automatizados toquem nos dados reais em `%APPDATA%\WinFolderCleaner`.

## 4.4.0

### Correções visuais, ícones, Início e Configurações
- **Fim das bordas escuras e artefatos ao maximizar/trocar tema**: introdução de `BufferedPanel` (`OptimizedDoubleBuffer | ResizeRedraw`) nos painéis com desenho próprio (`FolderPage`, `HealthPage`, `PerfPage`, `HudPage`, `SettingsPage`, `UpdateDialog`, `Dialogs`) e atualização recursiva em `Extra`/`BottomCtl` mesmo em abas ainda não abertas.
- **Aba Início e cartões calibrados para telas grandes**: `Ações úteis e atalhos` mantém proporções equilibradas em janelas maximizadas (1080p+), cartão `Espaço em disco` exibe resumo detalhado quando há espaço vertical, e textos de `ScoreGauge`, `SparkChart`, `SegCard`, `SummaryView` e `CrumbBar` foram centralizados e ajustados sem truncamento.
- **Mais ícones reais de aplicativos**: `IconCache.Get` passa a extrair ícones de alta resolução (`32×32`) com fallback para `ExtractAssociatedIcon` e suporte a `.lnk`/atalhos; `SysInfo.ResolveAppExe` consulta `System32`, `WindowsApps` e `App Paths`, e `RowList` exibe emblema monograma limpo quando o executável está protegido pelo sistema.
- **Novas opções em Configurações**: **Limpar logs do programa** (`app.log` e `erro.log`) e **Restaurar configurações padrão**.
- **Navegação e consistência Fluent**: `ShowFocusCues` em botões/seletores/caixas, barra de rolagem automática na navegação lateral em alturas reduzidas, cabeçalho elevado no `RowList` e estados vazios centralizados em `RowList`, `DetailView` e `SparkChart`.

## 4.3.0

### Nova aba Configurações, Temas e Barra Lateral
- **Aba Configurações dedicada**: galeria visual com o tema **Padrão (Azul-noite)** em destaque, mais 7 temas (`Branco`, `Preto`, `AMOLED #000000`, `Grafite`, `Oceano`, `Nord`, `Automático`), escolha livre de qualquer cor personalizada (`#RRGGBB` + seletor visual de cores do Windows) e escala de texto das listas.
- **Inicialização e comportamento**: opção para iniciar o WinFolderCleaner com o Windows (normal ou minimizado), iniciar a HUD com o Windows, definir a aba inicial, controlar atualizações automáticas e abrir a pasta de dados/logs.
- **Disco Local (`C:`) na barra lateral**: cartão compacto em tempo real acima do botão de tema exibindo espaço livre, usado/total e percentual com acesso direto ao mapa de armazenamento.

### UI/UX, Diálogos, Drivers e HUD ao vivo
- **Nova aba Início (Central Rápida)**: layout Bento com anel de saúde, botão **Liberar RAM** em 1 clique, cartões clicáveis de CPU/RAM/GPU/Temperatura, grade de 6 atalhos rápidos, nome real do Windows e bordas integrais (`Width - 1`).
- **Diálogos próprios (`AppDialog`)**: substituição de todas as caixas brancas do sistema (`MessageBox`) por janelas temáticas consistentes.
- **Listas mais limpas**: remoção das colunas redundantes de "Último uso / Categoria", pílulas discretas para status neutros e barras de porcentagem nítidas na coluna de tamanho/VRAM.
- **Auditoria de drivers aprimorada**: código `28` classificado como `Sem driver` (`Atenção`, não crítico) com identificação automática de chipset Intel/AMD por Hardware ID, pesquisa no Microsoft Catalog e botão `Buscar via Windows PnP` (`pnputil`).
- **HUD imediata e com seletor de canto**: mudanças na aba HUD atualizam a HUD ligada na hora (`EventWaitHandle`), troca do preset `Afterburner` restaura fundo e sombra nos demais modos e prévia interativa posiciona nos 4 cantos.

## 4.2.0

### Redesign completo de UI/UX
- **Identidade visual consistente (Windows 11 Fluent)**: tokens unificados (`RadiusCard`, `RadiusControl`, `Divider`, fundos de estado), temas escuros, tema Claro (`Branco`) e `AMOLED` com contraste calibrado em todos os gráficos, painéis e diálogos.
- **Sidebar compacta e adaptável**: cabeçalho alinhado, rolagem independente na lista de navegação e janela mínima ajustada para **980×640** (compatível com telas 768p e escalas 125%–150% DPI).
- **Aba Otimização reestruturada**: navegação por `TabStrip` (`Ajustes`, `Modo Gamer`, `Rede`, `Manutenção`, `Duplicados`, `Drivers`), subfiltros dedicados para Modo Gamer, Duplicados e Drivers, detalhes divididos em seções claras e diálogo de entrada padronizado.
- **Aba HUD organizada em 3 sub-abas**: `Visual & Layout`, `Métricas na tela` e `Comportamento & FPS`, com prévia interativa com indicador de estado ao vivo/desligada e controles padronizados.
- **Consistência em todas as abas**: `Início` responsiva e com atualização parcial dos medidores; `Desempenho` com `TabStrip` e 3 gráficos ao vivo (CPU, RAM e GPU); `Saúde & Diagnóstico` com subtítulo atualizado e filtro de alertas; `Histórico e Logs` com `TabStrip`, ícones por categoria e detalhes estruturados; `Limpeza`, `Inicialização`, `GPU`, `Processos`, `Conexões`, `Meu PC`, `Pastas`, `Scanner`, `Armazenamento` e `Discos` com filtros estáveis, busca em `Discos`, diálogos temáticos e feedback não bloqueante (`ToastBar`).

### Performance e rolagem
- **`RowList` com cache LRU e reaproveitamento entre atualizações**: evita descartar todos os bitmaps ao passar de 160 itens e preserva linhas inalteradas em atualizações periódicas (`Processos`, `Conexões`, `Pastas`).
- **Barras de porcentagem nítidas**: remoção da faixa translúcida atrás do texto das linhas em favor de uma barra dedicada na coluna de tamanho/VRAM com porcentagem exata (`%`), além de bordas corrigidas em botões e barras inferiores.
- **Rolagem imediata e fluida**: `SmoothScroller` recalibrado (constante `16 ms`, passo direto e parada exata), `DetailView` com cache offscreen em bitmap e `HudPage` usando `DeferWindowPos` em bloco; busca com debounce de 110 ms e chips cacheados por assinatura.

### Segurança, diagnósticos e HUD real
- **Aba Início e Barra Lateral aprimoradas**: cartões em layout Bento com bordas integrais (`Width - 1`), mini card **Disco Local (`C:`)** em tempo real na barra lateral acima do seletor de temas, e nome real do Windows via Registro.
- **Nova aba Configurações (`Temas` + `Inicialização`)**: galeria visual com tema **Padrão** (Azul-noite) em destaque, seletor livre de qualquer cor personalizada (`#RRGGBB` + seletor de cor do sistema), escala de texto, opção de iniciar o programa com o Windows (normal ou minimizado), escolha da aba inicial, atualizações e acesso rápido à pasta de dados.
- **Diálogos próprios e consistentes**: todas as caixas de aviso e confirmação usam o novo `AppDialog` adaptado ao tema ativo (fim das janelas brancas do Windows).
- **Tabelas mais limpas e legíveis**: remoção das colunas redundantes de "Último uso / Categoria" em várias abas (`Pastas`, `Scanner`, `Limpeza`, `Inicialização`, `GPU`, `Processos`) com substituição por tags em pílula arredondada e informações resumidas direto na sublinha.
- **Auditoria e guia passo a passo de drivers**: pontes `SYSTEM`/`USB` e datas simbólicas (como `1968-07-18` de chipsets Intel) deixam de inflar alertas falsos; código `22` agora aparece como **Desativado** (não crítico); `Controlador de barramento SM` e `Dispositivo PCI` exibem identificação do chipset (`Intel`/`AMD`) por Hardware ID, guia passo a passo e pesquisa direta no Microsoft Update Catalog e Windows Update.
- **Travas de segurança e bordas corrigidas**: `Guard` protege `.ssh`, `Package Cache`, `Recovery`, `$Recycle.Bin`, `System Volume Information`, `Boot` e `Users\Default`; correção definitiva de cantos pretos em botões sobre cartões (inclusive `InspectorBar` no tema AMOLED).
- **Explicação de VRAM alta**: detalhes claros sobre `NVIDIA Overlay.exe` / `dwm.exe` e atalho direto para `Gráficos do Windows`.
- **HUD ao vivo e estilo MSI Afterburner**: mudanças na aba HUD agora atualizam a HUD ativa imediatamente sem precisar desligar/ligar (`EventWaitHandle` + verificação contínua); inclui clock de VRAM via NVML, contorno de texto (`0/1/2`), faixa lateral configurável, `% de VRAM`, limiares de temperatura personalizados e preset **Afterburner**.

## 4.0.1

Revisão da 4.1.0 com foco em ficar simples e amigável.

### Nova aba Início (abre primeiro)
- Resumo em cartões: anéis ao vivo de CPU, memória, GPU e temperatura; dados do computador; **limpeza recomendada** (lixeira, temporários e cache de shaders do DirectX); **espaço de cada disco** com aviso de cor; gráfico de **limpezas recentes** (7 / 30 / 90 dias, lido do Histórico).
- Atalhos no topo: **Procurar o que pesa** (Scanner) e **Ver armazenamento**. Com uma pasta como argumento o programa continua abrindo em Pastas; `--tab 15` abre a Início.

### Armazenamento mais simples
- Cartão do **disco** (livre, usado, aviso "Espaço tranquilo / Ficando cheio / Quase cheio") e cartão da **pasta** (tamanho, "Consumo baixo / bastante / muito" em relação ao disco, barra por pasta ou por tipo). A coluna de unidades e atalhos virou botões C:, D:... e o menu **Trocar pasta**.
- Coluna **Quanto pesa** com % e barra colorida pelo nível; a barra cinza atrás das linhas (quase invisível) foi removida.
- Barra de rolagem com trilho e alça visíveis (todas as listas).

### Visual
- Tema padrão volta a ser **Azul-noite**; o Estratos foi removido (quem o tinha salvo volta ao padrão).
- Cores de status e de tipos de arquivo mais suaves (menos saturadas), cantos arredondados (cartões e botões), item ativo do menu lateral em pílula.

### Mantido da 4.1.0
- Leitura nativa e rolagem por bitmaps (`RowList`, `SmoothScroller`), Maiores arquivos e Mapa.

## 4.1.0 (substituída pela 4.0.1)

### Armazenamento refeito
- Nova estrutura em três perguntas: **onde estou** (coluna Unidades/Atalhos com uso de cada disco + trilha clicável), **o que ocupa** (número total grande e barra de camadas Por pasta / Por tipo, clicável) e **o que faço** (abas Pastas e arquivos, Maiores arquivos e Mapa, com painel de ações embaixo: Abrir pasta, No Explorer, Copiar caminho, Lixeira).
- **Maiores arquivos**: os 60 maiores arquivos (≥ 1 MB) em qualquer profundidade, coletados durante a própria medição (`SizeResult.Top`), sem varrer de novo. Clicar num tipo em "Por tipo" filtra essa lista.
- Mapa em blocos chapados (sem degradê), cor por tipo de arquivo; lista com barra de proporção atrás da linha.
- Fim dos filtros Tudo/Só pastas/Só arquivos e dos cinco botões laterais; busca e abas ficam sobre a lista.

### Visual
- Novo tema padrão **Estratos** (basalto verde-escuro, texto osso, acento ocre único, dados em pigmentos minerais, raio de canto ≤ 4 px). O tema antigo continua como "Azul-noite". Instalações antigas migram uma vez para Estratos.
- Sem pílulas, sem cartões em cima de cartões, rótulos em minúsculas (sentence case) em vez de CAIXA ALTA, status por marcador quadrado + texto, tipografia Segoe UI Variable/Semibold/Light quando instaladas.
- Correção: rótulos de grupo do menu lateral perdiam o "&" ("Limpeza _disco").

### Rolagem
- `RowList`: cada linha é desenhada uma vez em bitmap (normal / mouse / selecionada) e a rolagem só copia bitmaps; o mouse repinta só as linhas afetadas.
- `SmoothScroller`: animação por tempo (decaimento exponencial), temporizador de 8 ms com `timeBeginPeriod(1)` apenas enquanto anima; antes o passo fixo seguia o timer de 15,6 ms do Windows e dava a sensação de travar.

## 4.0.0

### Tela de atualização refeita
- **Rolagem suave com barra escura** na lista de versões e nas notas (antes: `ListBox` e `RichTextBox` padrão, com barra clara e rolagem em saltos). Novos controles `DarkListView` e `DarkRichBox`, com roda do mouse suave que respeita "linhas por rolagem" do Windows.
- Janela **redimensionável** (ou maximizada), seletor de canal no estilo do programa, texto das notas maior (10,4 pt, títulos 12,5 pt) e respiro entre itens.
- A barra de rolagem de todo o programa ganhou clique na trilha por página, roda do mouse sobre a própria barra e trilho que engrossa ao passar o mouse.

### Armazenamento: velocidade
- **Leitura nativa** (`FindFirstFileEx` com leitura em bloco e sem nomes curtos): o tamanho vem junto com a listagem, sem abrir cada arquivo. Fora do Windows cai no `DirectoryInfo`.
- **Fila compartilhada entre as threads** (`FastFs.MeasureTrees`): antes cada pasta ia para uma thread e uma pasta gigante deixava as outras ociosas.
- **Progresso ao vivo** (GB e arquivos já contados) e **cache de 2 minutos** por pasta: voltar, subir ou reabrir é instantâneo. O botão de atualizar ignora o cache.

### Armazenamento: interface
- **Cartões das unidades** com espaço usado/livre (clique mapeia o disco), **trilha de navegação clicável** e barra **"o que ocupa espaço"** por tipo de arquivo.
- **Treemap squarified**: o layout antigo (divisão binária) gerava faixas finas; o novo mantém os blocos próximos de quadrados.
- Filtros Tudo / Só pastas / Só arquivos, "modificado há...", **Copiar caminho** e **Exportar CSV** (separador `;`, UTF-8 com BOM, abre certo no Excel em português).

### Nova aba Discos
- Saúde **S.M.A.R.T.** por disco físico (Windows Storage, `MSFT_StorageReliabilityCounter` e `MSStorageDriver_FailurePredictStatus`): veredito com motivos, temperatura, desgaste, horas ligado, ciclos e erros; cartões das unidades; exportar relatório; atalho para o mapa de espaço.

### Legibilidade
- Listas com fonte maior, linhas mais altas, colunas mais largas e texto secundário mais claro nos temas escuros.
- **Tamanho do texto** (Normal / Grande / Muito grande) no menu de tema, salvo entre execuções.
- Nome ou caminho cortado aparece completo numa dica ao parar o mouse.

### Duplicados
- Usa a leitura nativa, compara em paralelo (3 threads), ignora arquivos só na nuvem (OneDrive) e passa a funcionar no Windows com política FIPS (antes `MD5` e `SHA256Managed` eram recusados). A cópia mais antiga é a sugerida para manter.

### Qualidade
- Testes automatizados com a nova lógica (treemap, medição paralela, categorias, S.M.A.R.T., trilha, CSV, duplicados).

### Inspirações e créditos
- **ResetExplode** ([GustavoReset](https://github.com/GustavoReset/ResetExplode), MIT): a leitura de saúde de discos e o mapa de unidades foram adaptados de `DiskHealth.cs` e `DriveMap.cs`, reescritos em C# 5 para Windows Forms.
- **WinDirStat** (GPL): a ideia de mostrar o uso por tipo de arquivo. **NeatDisk**: a combinação limpeza + duplicados + saúde do disco. Nenhum código desses dois foi copiado.

## 3.5.0

### Conexões (nova aba)
- **Quem está usando a rede e quais portas estão abertas.** Lista as conexões TCP/UDP (IPv4 e IPv6) com o programa dono de cada uma, busca por porta, PID ou nome e filtros: Escutando, Conectadas, Abertas para a rede e UDP.
- **Explica cada linha em português**: diferencia uma porta que só aceita conexões do próprio PC (comum em ferramentas de desenvolvimento) de uma aberta para toda a rede, que merece atenção.
- **Ações diretas**: encerrar o programa dono (essenciais do Windows ficam bloqueados) e derrubar uma conexão TCP estabelecida (administrador).

### Quem está usando isto? (aba Pastas)
- Novo botão que mostra **quais programas estão com o arquivo ou a pasta aberto**, em vez de só dizer "em uso". Usa o Gerenciador de Reinicialização do Windows, sem administrador. Serviços, Explorer e processos críticos aparecem mas **não podem ser encerrados**.

### Processos: prioridade e Modo de Eficiência
- **Prioridade** de CPU por programa (Baixa a Alta) e **Modo de Eficiência** (prioridade baixa + EcoQoS), como no Gerenciador de Tarefas do Windows 11. Vale só até o programa fechar; processos essenciais nunca são alterados.

### Segurança antes de mexer: ponto de restauração
- Nova ferramenta em Otimização > Manutenção: **Criar um ponto de restauração do Windows**. O programa confere se o ponto foi mesmo criado e explica o limite de 1 por 24 h do Windows e a Proteção do Sistema desligada. A confirmação dos ajustes passou a lembrar dessa opção.

### Limpeza: 4 alvos novos
- **Cache de miniaturas e ícones** (thumbcache/iconcache), **relatórios de erro do Windows (WER)**, **cache do Windows Update** já baixado e **cache do Delivery Optimization**. Os dois últimos começam desmarcados e pedem administrador para limpar tudo; o que estiver em uso é pulado.

### Otimização: 10 ajustes novos (só do seu usuário, reversíveis)
- Privacidade: dicas e boas-vindas do Windows, anúncios do OneDrive no Explorer, rastreamento de apps mais usados, coleta de digitação/escrita, Copilot e Recall/Click to Do (Windows 11).
- Desempenho e interface: teclado com resposta mais rápida, aviso de Teclas de Aderência fora dos jogos, menus sem espera e sem sombras/Aero Peek.

### Correções e qualidade
- A mensagem de falha ao mover para a Lixeira agora indica o botão "Quem está usando?".
- A janela mínima ficou mais alta para a barra lateral (agora com 14 abas) não sobrepor os botões de tema e atualização.
- Corrigido o teste do Treemap em ambientes sem tela (CI/Linux): o `ToolTip` passou a ser criado só quando necessário.
- Testes automatizados: de 250 para 438 verificações (parser das tabelas de conexões, limites do Restart Manager, padrões de limpeza, validação de todos os ajustes e conflito entre ajustes no mesmo valor do registro).

### Inspirações
- Ideias de usabilidade vindas do [Argus](https://github.com/Ray-lea/Argus) (arquivos em uso, conexões e portas, modo de eficiência) e do [optimizerDuck](https://github.com/itsfatduck/optimizerDuck) (ponto de restauração, limpeza do Windows Update, ajustes de privacidade). Os dois são GPL/AGPL: nenhum código foi copiado, tudo foi reescrito em C# a partir do comportamento documentado das APIs do Windows.

## 3.2.0

### HUD em tempo real (como o Afterburner)
- **NVIDIA lida direto do driver (NVML)**: uso, temperatura, clock, consumo, ventoinha e VRAM a cada ciclo, sem abrir o `nvidia-smi`.
- **Fim dos travamentos e saltos**: leituras lentas (sensores, discos) agora rodam em outra thread e não seguram mais a HUD; antes um ciclo demorado congelava tudo e o valor pulava de 8% para 30%.
- **Atualização de 100 ms**, suavização opcional dos percentuais (Nenhuma, Leve, Média) e processo novo de jogo detectado em até 2 s.
- **FPS mais correto**: ignora swapchains de overlays (Discord, Steam, NVIDIA) que inflavam o número e, sem leitura própria, usa o FPS do **RTSS** (Vulkan, OpenGL e tela cheia exclusiva).
- **Gráficos de histórico** sob CPU, GPU, VRAM e RAM.

### Correções
- Tela de atualização fechava com "Parâmetro inválido" ao trocar de versão na lista (fonte compartilhada era descartada). Bug da 3.1.0.

## 3.1.0

### Teste de velocidade refeito
- **Upload confiável**: só conta o que o servidor confirmou (antes contava o buffer do Windows e inflava o resultado).
- **Conexões automáticas**: começa com poucas e aumenta enquanto a velocidade sobe, então enche links de fibra/gigabit.
- **Resultado estável**: descarta o início lento e os picos soltos; mostra também o pico e quantas conexões foram usadas.
- **Latência por mediana** com 3 alvos (1.1.1.1, 8.8.8.8, 9.9.9.9) e plano B por TCP quando a rede bloqueia ping.
- **Latência sob carga (bufferbloat)** com nota A–F e resumo para jogos, chamadas e streaming.
- **Comparação com o teste anterior** (+X% / -Y%) e registro no Histórico.

### Outros testes corrigidos
- **Benchmark de disco**: a leitura agora ignora o cache do Windows (antes lia da RAM e mostrava velocidades irreais) e o teste 4K roda por tempo.
- **Estabilidade da rede**: 20 pings com mediana, pior ping e perda; DNS medido sem cache.

### Temas e cores
- 4 temas novos: **Grafite**, **Oceano**, **Nord** e **Automático** (segue o modo claro/escuro do Windows em tempo real).
- 2 cores de destaque novas: **Lima** e **Laranja** (9 no total).

### Central de Atualizações
- Nova tela: lista de versões com selos (Instalada, Nova, Beta), changelog formatado, botão **Ver no GitHub**, copiar notas e opção de avisar ou não ao abrir.
- Mostra as novidades da versão instalada mesmo offline.

### HUD
- Estilo do fundo (**Vidro**, **Sólido**, **Sem fundo**), cantos, borda, escala e cor de destaque personalizada.
- Opções para ligar/desligar borda, cabeçalho, pontos de status, barras de carga e cores por carga; presets novos **Streamer** e **Competitivo**.

### Histórico e logs
- Filtros por resultado, resumo no topo, visualizador de logs (erros e atividade), exportar em JSON/CSV e limpar histórico.

### Desempenho
- **Modo econômico**: minimizado, o programa para de redesenhar, pausa os atualizadores de tela e devolve memória ao Windows.

## 3.0.0

- **Mapa de Armazenamento (Treemap) turbinado**: medição paralela multi-thread (até 6× mais rápida), blocos com gradiente e destaque por pasta, ordenação estrita do maior para o menor e resumo do maior item direto no cabeçalho.
- **Teste de Velocidade (`NetTest`) corrigido**: suporte a TLS 1.3 + TLS 1.2, novos servidores de fallback (`Cloudflare`, `OVH`, `CacheFly`) e remoção do servidor desativado da Tele2.
- **Tela de Progresso com Blur real (`LockBits`)**: desfoque separável em 2 passagens (suave e sem blocos pixelados) e remoção do quadro de gráfico vazio quando ocorre erro.
- **Redução de VRAM na aba GPU**: novo botão **Como reduzir VRAM** com diagnóstico prático (incluindo `NVIDIA Overlay.exe`, `dwm.exe`, navegadores e Game Bar) e atalho para as Configurações Gráficas do Windows.
- **Mais opções de cores nos Temas**: 7 cores de destaque (*Ciano*, *Azul*, *Esmeralda*, *Roxo*, *Âmbar*, *Coral*, *Rosa*) combináveis com os 4 temas base (*Padrão*, *Branco*, *Preto*, *AMOLED `#000000`*).

## 2.6.0

- **4 Temas com troca instantânea e preferência salva**: *Padrão*, *Branco*, *Preto* e *AMOLED (`#000000`)* direto no menu da barra lateral, com atualização em tempo real de toda a interface e barra de título.
- **Nova aba Armazenamento (Mapa Treemap)**: visualização proporcional interativa de pastas e grandes arquivos, navegação por diretórios, barra de percentual e exclusão segura protegida por `Guard`/`Protect`.
- **Diagnóstico Inteligente (`Saúde & Diagnóstico`)**: identifica gargalos e problemas de CPU, GPU, temperatura, RAM, VRAM e drivers com explicação de causas possíveis, soluções práticas e atalhos diretos.
- **Histórico de Desempenho com gráficos e variação %**: gráfico de evolução das pontuações de benchmark e comparação automática com a execução anterior (`+X%` / `-Y%`).
- **Modo Gamer avançado**: detecção de jogos em execução (via uso de GPU), criação de perfis individuais por jogo e monitoramento/registro de sessões (duração, CPU média, picos de temperatura, RAM e VRAM).
- **Editor interativo da HUD**: prévia arrastável para posicionar a HUD na tela e clique direto nas linhas para reordenar métricas (`MetricOrder`), além de cores, fontes, transparência e presets.
- **Correções e melhorias**: corrigido o filtro de `EmptyScan` que ignorava subpastas em `AppData\Local\Temp` (todos os 204+ testes passando), e aprimorado o desfoque multi-passagem do `ProgressPanel`.

## 2.5.0

- **Nova interface com barra lateral agrupada**: 12 módulos organizados em *Limpeza & Disco*, *Sistema & Saúde*, *Desempenho & Jogos* e *Registro*, cabeçalho estruturado e listas em cartões.
- **HUD redesenhada e ultraleve**: renderização *per-pixel alpha* (`UpdateLayeredWindow`) sem bordas pretas, consumo mínimo de VRAM, atualização a 250 ms, barras de carga inline, fallback de temperatura da CPU sem administrador e exibição clara de `Temp N/D` quando indisponível.
- **Fundo com blur (`ProgressPanel`)**: operações em andamento exibem o cartão sobre um desfoque suave da interface anterior em vez de tela opaca.
- **Otimização expandida e ordenação padrão do maior para o menor**: barra de modos com ícones, novos ajustes seguros (aceleração do mouse off, otimização para jogos em janela, extensões de arquivos, tela de bloqueio, telemetria de digitação) e ordenação padrão por tamanho/uso decrescente.

## 2.3.0

**Windows modificado (AtlasOS e similares) e versão do Windows**
- **Só aparecem opções que existem na sua versão.** A compilação do Windows (>= 22000 = Windows 11) decide: o Windows 11 não vê "Clima e Notícias" do Windows 10, e o Windows 10 não vê Widgets, Snap Layouts nem "barra de tarefas à esquerda". A tela Otimização mostra qual Windows foi detectado e, se achar, sinais de sistema modificado (pasta AtlasModules, Defender desligado por política, Widgets bloqueados).
- **Widgets que não ligavam.** Em AtlasOS o botão de Widgets fica cinza com "Algumas configurações são gerenciadas pela organização": é política em HKLM, que o ajuste de usuário não vence. O ajuste agora detecta esses bloqueios (Dsh, Windows Feeds, PolicyManager) e marca a opção como **Bloqueado**, explicando o motivo. Nova ação **Manutenção > Reparar Widgets e Clima** (pede administrador): remove as políticas, confere o *Windows Web Experience Pack* (removido pelo AtlasOS; tenta instalar pelo winget), liga o botão e reinicia o Explorer, e mostra um relatório do que encontrou e fez. A ação antiga removia só duas chaves e esquecia o PolicyManager.
- **Recomendados primeiro.** Ajustes agora abre em "Recomendados" e tem filtros por categoria (Desempenho, Privacidade, Interface, Restauração). Cada ajuste explica o que muda, o ganho, o risco e como desfazer.

**Drivers e integridade (nova aba dentro de Otimização)**
- Auditoria de drivers somente leitura: dispositivos com erro no Gerenciador de Dispositivos (com a explicação do código, ex.: 43), drivers sem assinatura e drivers antigos de classes críticas (vídeo, rede, áudio, armazenamento, chipset, Bluetooth, USB; drivers da Microsoft não são marcados como antigos).
- Verificações de integridade que não alteram nada: `sfc /verifyonly`, `DISM /ScanHealth`, `chkdsk C: /scan`. Reparo continua nas ações SFC/DISM existentes.
- **Backup dos drivers** de terceiros (`DISM /Export-Driver`) para Documentos, e atalhos para Windows Update (drivers opcionais) e Gerenciador de Dispositivos.

**Pastas: computador inteiro e disco inteiro**
- Menu da aba Pastas: **Computador inteiro** (todos os discos fixos) e **Disco X: inteiro** com o espaço usado. Pede confirmação, explica o tempo e que pastas do sistema ficam como "Não mexa". Atalhos e junções não são seguidos.

**HUD**
- **Por thread lógica:** barras de uso e/ou lista com uso e clock de cada uma (contadores do Windows). **Temperatura por núcleo** quando o LibreHardwareMonitor/OpenHardwareMonitor está aberto; sem ele mostra N/D (o Windows não expõe esse sensor sozinho).
- Novos itens: consumo (W) e ventoinha da GPU (NVIDIA), atividade do disco, velocidade de rede (↓ ↑).
- Temperatura da CPU vinda de zona térmica ACPI agora aparece com **~** (aproximada) e o Diagnóstico informa a fonte; sensor do pacote só com LibreHardwareMonitor. Nenhum valor é estimado.
- Aba HUD reorganizada em seções (Layout, Aparência, Desempenho no jogo, Processador, Placa de vídeo, Sistema, Comportamento), com dicas em cada opção e prévia ao vivo.

**Interface**
- Controles próprios no tema escuro (caixas de seleção, controles deslizantes, listas suspensas e barra de rolagem), em vez dos controles claros do Windows.
- Listas em linhas planas com filetes, sem os "selos" de letra coloridos e sem faixas coloridas laterais; botão principal na cor de destaque.

## 2.2.0

**FPS e HUD**
- **FPS real.** Antes, o "FPS" da HUD era a taxa de atualização do monitor (ou o limite do RTSS) e o "FRAME" era `1000/Hz`: números que não eram medidos. Agora o FPS vem dos eventos `Present` do DXGI/D3D9 via ETW (mesmo princípio do PresentMon, sem injetar DLL em jogos), com **1% low**, frame time médio/pior quadro e gráfico de frame time. Sem medição a HUD mostra `N/D` e o motivo (ex.: `requer admin`), nunca um valor estimado. A taxa do monitor continua disponível como item separado, rotulado **TELA**.
- **HUD independente.** A HUD roda em processo próprio (`WinFolderCleaner.exe --hud`), com ícone na bandeja, atalho global configurável (padrão `Ctrl+Alt+F10`), escolha de monitor, intervalo de atualização (250 ms a 2 s), início opcional com o Windows (com opção administrador via Tarefa Agendada) e sobrevive ao fechamento da janela principal. Alterações na aba HUD são aplicadas ao vivo (o processo observa o `overlay.json`, gravado de forma atômica).
- Configurações da HUD da 2.1 são migradas automaticamente. O diálogo antigo `OverlayDialog` (duplicado e sem uso) foi removido.
- Limitador RTSS: a leitura do limite agora só considera a chave `Limit=` da seção `[Framerate]` (leitura e escrita eram inconsistentes).

**Benchmark e diagnóstico de hardware**
- **Benchmark de GPU reescrito.** O tempo de telemetria entrava no divisor do FPS (resultado subestimado) e a cena antiga media o custo de ~10 mil chamadas P/Invoke por quadro, não a GPU. Agora: vertex arrays + blending (1 chamada de desenho por quadro), `glFinish` por quadro, V-Sync desativado quando possível, aviso quando o resultado ficou preso ao V-Sync, **1% low** por quadro e recusa de renderizador por software (antes caía para GDI+ e mostrava um número como se fosse da GPU). Resultados da 2.1 não são comparáveis e não entram na comparação com o anterior.
- **Diagnóstico de hardware** (Desempenho > Benchmarks): lista cada sensor com valor, fonte e, quando indisponível, o motivo real.
- Monitor de hardware reescrito: contadores PDH persistentes (o uso da GPU ficava sempre em 0% porque o contador era recriado a cada leitura), uso de GPU como o Gerenciador de Tarefas (3D/Compute por adaptador), **VRAM acima de 4 GB** lida do registro (WMI limitava a 32 bits), temperatura de disco via `MSFT_StorageReliabilityCounter` (a consulta anterior era inválida e zerava a lista), clock da CPU real (frequência base × % Performance), temperatura de CPU/GPU também via LibreHardwareMonitor/OpenHardwareMonitor quando abertos, `nvidia-smi` com timeout e acesso serializado entre HUD, Desempenho e benchmarks. Sensor indisponível = `N/D`, nunca `0`.

**Verificação de pastas**
- Uma pasta só é "vazia / pode apagar" se foi lida por inteiro. Pastas com acesso negado, com atalhos/junções/arquivos de nuvem não contados, ou ainda não medidas passam a ir para **Revisar**. Antes eram classificadas como vazias.
- A exclusão de pastas vazias e a Lixeira reverificam proteção do sistema, proteção do usuário e atalhos no momento de apagar (defesa em profundidade além do filtro da tela).

**Interface**
- Barra de abas não estoura mais na largura mínima (remove ícones e ajusta antes de cortar texto). Aba HUD: faixa vazia cobrindo o topo das opções, controles deslizantes sobrepondo títulos e botões cortados corrigidos.

**Qualidade**
- Suíte de testes automatizados (`scripts/test.sh` e `scripts/test.ps1`) compilada junto com o código real; `scripts/build-mono.sh` para compilar em Linux/CI.

## 2.1.0

- **Stress Máximo Seguro de CPU e GPU**: novos testes dedicados na aba **Desempenho** para levar CPU (todos os núcleos) e GPU (renderização OpenGL 3D em hardware) ao máximo com **corte térmico automático em 90 °C** e monitoramento de clock, uso e temperatura.
- **Sobreposição HUD (estilo MSI Afterburner) + Limitador de FPS**: overlay flutuante transparente e click-through (sem injetar DLLs em jogos — seguro contra anti-cheats) com predefinições (*Minimalista*, *Gamer Completo*, *Barra Compacta*, *Diagnóstico Térmico*, *Personalizado*), escolha de posição, cor, fonte e opacidade, além de limitador de FPS integrado com RTSS (RivaTuner) e leitura da taxa do monitor.
- **Aba Otimização reorganizada**: unificada em 5 sub-abas limpas (*Ajustes & Debloat*, *Modo Gamer & HUD*, *Rede & Internet*, *Manutenção*, *Duplicados & GitHub*), com criação de Ponto de Restauração do Windows e acesso direto ao HUD/FPS.
- **Novo visual Obsidian & Electric Cyan (v2.1)**: paleta refinada de engenharia de sistemas, indicadores laterais por categoria nas listas, badges com bordas sutis e correções de layout ao alternar modos na aba Desempenho.

## 2.0.0

- **Atualizações automáticas pelo GitHub**: verifica novas releases estáveis na abertura (com cache de 6h para evitar excesso de consultas), exibe a versão instalada (`v2.0.0`) ao lado do título, mostra notas da release, valida integridade (PE + SHA-256) e permite baixar e instalar com autorização do usuário. Funciona normalmente sem internet.
- **Inteligência e compatibilidade ampliada**: novas regras e sub-regras no banco de conhecimento (`KB` e `ChildKb`) para Steam, Epic Games (protegendo `VaultCache`), Riot, Modrinth, Prism Launcher, CurseForge, Discord, OBS Studio, navegadores (Chrome, Edge, Firefox, Brave, Opera, Vivaldi), ferramentas dev (VS Code, Cursor, Windsurf, JetBrains, Rust, Go, Java, Docker) e IA (Ollama, LM Studio, ComfyUI, ChatGPT). Suporte a regras modulares em `%APPDATA%\WinFolderCleaner\rules\*.txt`.
- **Analisador de projetos GitHub**: consulta API, README e manifestos de qualquer repositório GitHub para identificar finalidade, dependências, atividade, compatibilidade Windows e sugerir regra no `KB`.
- **Novas otimizações e restauração de debloat**: novos ajustes reversíveis (busca web/Bing, ID de publicidade, apps em segundo plano, animações) com explicação de finalidade, benefícios, riscos e reversão, além de restauração de recursos desativados por debloat (Widgets do Win 11, Clima/Notícias do Win 10, Histórico Win+V, Snap Layouts e desbloqueio de políticas + reset de Winsock).
- **Nova aba Desempenho**: monitoramento em tempo real (CPU, RAM, GPU, VRAM, temperaturas ACPI/NVIDIA/SMART/NVMe com gráficos ao vivo), benchmarks (CPU, RAM, Disco, GPU/2D), teste de estabilidade monitorado com corte térmico automático (92 °C) e histórico comparativo.
- **Nova aba Saúde do PC**: pontuação transparente de 0 a 100 (integridade do Windows, armazenamento/SMART, drivers com erro, logs de falhas, memória/inicialização e temperaturas), histórico de evolução e correções guiadas.
- **Nova aba Histórico e Reversão**: registro completo de alterações com antes/depois, reversão individual quando tecnicamente possível e exportação para CSV.
- **Duplicados, Órfãos e Modo Gamer aprimorado**: detector de arquivos duplicados por SHA-256, detector de instaladores antigos/órfãos (sempre movendo apenas o que você marcar para a Lixeira) e indicadores ao vivo no Modo Gamer.

## 1.2.0

- Corrige o programa fechar sozinho ao abrir a aba Limpeza ou ao limpar cache. Todo trabalho em segundo plano agora é protegido: se algo der erro, aparece uma mensagem e o detalhe fica em `%APPDATA%\WinFolderCleaner\erro.log`, em vez de o programa sumir.
- Nova tela de andamento em tela cheia (barra de progresso, porcentagem grande, o que está sendo feito agora, quanto foi liberado, tempo restante e botão Cancelar). Usada ao limpar cache, esvaziar a Lixeira, testar a internet e rodar a manutenção.
- Aba Limpeza: faixa animada enquanto calcula o espaço e cancelamento durante a limpeza.
- Otimização > Internet: novo **teste de velocidade** (download, upload, latência e variação) com gráfico ao vivo. O teste de ping e DNS virou "Testar estabilidade".
- Otimização > Manutenção (nova): limpar cache de DNS, refazer cache de ícones e miniaturas, reiniciar o Explorer, limpar cache da Microsoft Store, otimizar discos, SFC, DISM e Limpeza de Disco do Windows.
- Meu PC: agora mostra um resumo de saúde (disco cheio, memória, PC ligado há muito tempo), atalhos para resolver cada item, e salva o relatório em .txt.
- Build e publicação: o `Compilar.bat` e o `Publicar.bat` fecham o programa antes de compilar (corrige o erro CS0016 "arquivo em uso"), gravam o .exe só se a compilação der certo e tentam de novo se o antivírus segurar o arquivo. A versão e as notas da release vêm do código e deste arquivo.
- Removidos os avisos de compilação CS0108.

## 1.1.0

- Corrige o erro "Método não encontrado: String.Split" ao abrir.
- Nova aba Otimização: ajustes reversíveis, Modo jogo, teste de internet e análise do PC.

## 1.0.2

- Correção crítica: "Pastas vazias" não toca mais em AppData/ProgramData (quebrava apps como Fotos e Player de Mídia).
- Travas fixas para pastas do Windows, Packages, Microsoft e Temp.
- Limpeza não segue mais atalhos/junções para fora da pasta.
- "Recentes" apaga só atalhos .lnk (mantém o Acesso rápido).
- Cache é apagado direto e em paralelo: muito mais rápido.
- Exclusão de vários itens com tela para marcar/desmarcar.
- A Lixeira avisa antes de apagar de vez um item grande demais.

## v1.0.1 - 2026-12-12
- Nome **WinFolderCleaner** em todo o programa: executável, janela, mensagens, código (namespace), exportação CSV e pasta de configuração (`%APPDATA%\WinFolderCleaner`).
- Migração automática das listas da pasta antiga `AppDataAudit` na primeira execução.
- Executável com ícone e informações de versão (propriedades do arquivo).
- Código organizado em pastas (`App`, `Core`, `Pages`, `UI`) e arquivos grandes divididos por classe; scripts em `scripts/`.
- Novo `scripts/build.ps1` para compilar no Windows; `publish-github.ps1` simplificado (recria a release com o exe novo).
- Histórico do repositório limpo, com um único autor.
- README atualizado com as abas reais do programa; captura de tela atualizada.
- Removidos scripts internos que não pertencem ao projeto.

## v1.0.0 - 2026-12-11
- Versão inicial pública (antes chamada AppData Audit).

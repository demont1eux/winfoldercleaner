# Validação em Windows (o que os testes automatizados não cobrem)

Os testes em `tests/` cobrem lógica pura e arquivos. O código abaixo chama APIs do Windows e **só pôde ser compilado, não executado**, no ambiente de desenvolvimento da 2.2 (Linux/Mono). Antes de publicar, confira no Windows:

| Item | Como conferir | Esperado |
|---|---|---|
| FPS real (ETW) | `Compilar.bat`; ligar a HUD como administrador; abrir um jogo/app D3D11/D12 | FPS, 1% low e frame time batem com o PresentMon/MSI Afterburner (±2%). Sem admin: `N/D (requer admin)` |
| Estruturas ETW | `scripts/test.sh` já checa os tamanhos (x64); falta o teste de execução | `StartTraceW` retorna 0; `ProcessTrace` entrega eventos; sessão `WinFolderCleaner-FPS` some ao fechar a HUD (`logman query -ets`) |
| Vulkan / OpenGL em tela cheia exclusiva | Rodar um jogo Vulkan | Pode aparecer `N/D`: eventos DXGI não cobrem esse caminho (limitação conhecida) |
| HUD independente | Ligar a HUD, fechar a janela principal | HUD continua; ícone na bandeja; `Ctrl+Alt+F10` oculta/mostra; Sair encerra |
| Objetos nomeados com HUD elevada | HUD como admin + janela principal comum | Botão mostra "Desligar HUD" e consegue encerrar |
| Início automático | Marcar "Iniciar a HUD com o Windows" (comum e administrador) | Chave `Run` ou tarefa agendada `WinFolderCleaner HUD`; remover desfaz |
| Uso da GPU | Comparar com o Gerenciador de Tarefas durante carga | Diferença de poucos pontos |
| VRAM | GPU com mais de 4 GB | Total correto |
| Temperatura de disco | Aba Desempenho > Diagnóstico | Valor, ou motivo claro de indisponibilidade |
| Benchmark de GPU | Rodar duas vezes; checar `Renderizador:` e a linha V-Sync | Variação entre execuções baixa; aviso se limitado ao V-Sync |

Se algum item falhar, abra uma issue com o `erro.log` (`%APPDATA%\WinFolderCleaner`).

## Itens novos da 2.3 que só podem ser validados no Windows

| Item | Como conferir |
|---|---|
| Detecção Win 10/11 | Aba Otimização > Ajustes: o subtítulo mostra a compilação. No Win 11 não deve aparecer "Clima e Notícias". |
| Reparar Widgets (AtlasOS) | Manutenção > Reparar Widgets e Clima. Depois, `reg query "HKLM\SOFTWARE\Policies\Microsoft\Dsh"` deve falhar (chave removida) e o botão em Configurações > Barra de tarefas deve deixar de ficar cinza (pode exigir sair e entrar no Windows). Confira também se `Get-AppxPackage -AllUsers MicrosoftWindows.Client.WebExperience` retorna o pacote. O ID da Store usado pelo winget (9MSSGKG348SP) não foi testado aqui. |
| Auditoria de drivers | Otimização > Drivers > Analisar drivers: compare dispositivos "Com problema" com o Gerenciador de Dispositivos. |
| Integridade | `sfc /verifyonly`, `DISM /ScanHealth` e `chkdsk C: /scan` abrem janela de administrador e só informam. |
| Backup de drivers | Cria pasta em Documentos\WinFolderCleaner-Drivers\data-hora com um subdiretório por pacote. |
| Disco/PC inteiro | Pastas > Pasta > "Disco C: inteiro". Windows, Program Files e ProgramData devem aparecer como "Não mexa". Tempo e uso de memória em disco grande não foram medidos. |
| HUD por thread | Ligar "Barras por thread" e "Lista por thread" e comparar com o Gerenciador de Tarefas (Desempenho > CPU > processadores lógicos). |
| Temperatura por núcleo | Só com LibreHardwareMonitor aberto. Sem ele deve mostrar "N/D (LibreHW)". |
| Consumo/ventoinha da GPU | Só NVIDIA com `nvidia-smi`. Placas sem o sensor mostram nada (não 0). |
| Rede / atividade de disco | Compare com o Gerenciador de Tarefas durante um download. |

## Itens novos da 4.0 que só podem ser validados no Windows

Foram escritos e testados em Mono (lógica pura: treemap, medição, S.M.A.R.T., CSV, duplicados). O que depende de tela e de APIs do Windows precisa de olho humano:

- [ ] **Atualizações**: abrir a Central, rolar a lista de versões e as notas com a roda do mouse (suave, sem pular), arrastar a barra escura, redimensionar e maximizar a janela. Teclas PageUp/PageDown nas notas devem mover a barra junto.
- [ ] **Armazenamento**: mapear `C:\` e a pasta do usuário e comparar o tempo com a 3.5; o progresso (GB e arquivos) deve andar durante a medição; voltar/subir deve ser instantâneo (cache de 2 min).
- [ ] **Armazenamento**: pasta com atalhos/junções (ex.: `C:\Users\<você>\AppData\Local\Application Data`) não pode ser contada duas vezes; pasta do OneDrive só na nuvem não pode baixar arquivos nem inflar o total.
- [ ] **Armazenamento**: cartões das unidades aparecem (o WMI pode levar 1 a 3 s), clique mapeia o disco, trilha clicável, barra por tipo e Treemap sem faixas finas.
- [ ] **Discos**: veredito e leituras de um NVMe, um SATA e um pendrive (pendrive costuma ficar "Sem dados"). Sem administrador, alguns contadores podem faltar.
- [ ] **Legibilidade**: menu de tema > Tamanho do texto (Normal, Grande, Muito grande) em 100%, 125% e 150% de escala do Windows; nada pode sobrepor botões nem cortar a barra lateral (15 abas).
- [ ] **Duplicados** (Otimização > Duplicados): numa pasta com cópias, a mais antiga fica como "original".

## Itens novos da 3.5 que só podem ser validados no Windows

Estes itens usam APIs do Windows (`rstrtmgr.dll`, `iphlpapi.dll`, `kernel32.dll`). O formato das tabelas de conexão, os limites e as regras de segurança têm testes automáticos; a chamada real às APIs só foi compilada no ambiente de desenvolvimento (Linux/Mono).

| Item | Como conferir | Esperado |
|---|---|---|
| Quem está usando isto? | Abra um `.txt` no Bloco de Notas, vá em Pastas, selecione o arquivo e clique em "Quem está usando?". | Lista o Bloco de Notas, com a etiqueta "Pode fechar". Com um arquivo sem uso: "Nenhum programa está segurando". |
| Quem usa: processos do sistema | Faça o mesmo numa pasta usada por um serviço (ex.: um banco de dados local). | O serviço aparece como "Do sistema" e o botão Encerrar fica desativado. |
| Conexões | Abra a aba Conexões com um navegador aberto; compare com `netstat -ano` e com o Monitor de Recursos. | Mesmas portas e PIDs. Filtro "Abertas para a rede" mostra só endereços 0.0.0.0 e ::. Busca por `443` e por PID funciona. |
| Derrubar conexão | Como administrador, selecione uma conexão "Conectada" IPv4 e clique em Derrubar. | A linha some; o programa continua aberto. Sem administrador: mensagem de acesso negado. |
| Prioridade | Aba Processos, escolha um app, Prioridade > Baixa. Confira em Gerenciador de Tarefas > Detalhes. | Coluna "Prioridade" muda. Processo essencial: botões desativados. |
| Modo de Eficiência | Ligue o modo em um app; Gerenciador de Tarefas > Detalhes. | Prioridade baixa e ícone de folha no Windows 11. Desligar volta ao normal. |
| Ponto de restauração | Otimização > Manutenção > Criar um ponto de restauração. Depois `Get-ComputerRestorePoint`. | Ponto "WinFolderCleaner" listado. Repetindo em menos de 24 h: mensagem do limite. Proteção do Sistema desligada: mensagem de erro. |
| Limpeza: novos alvos | Aba Limpeza: miniaturas, WER, Windows Update, Delivery Optimization. | Tamanhos batem com as pastas; sem administrador, itens negados são contados como pulados. |
| Ajustes novos | Aplicar e Desfazer cada um; conferir no Registro. | Valores voltam ao estado anterior (ou são removidos se não existiam). |

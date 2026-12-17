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

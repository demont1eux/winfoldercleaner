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

<div align="center">

# WinFolderCleaner v4.5

**Limpe `AppData`, caches e arquivos parados com segurança, visualize o que ocupa seus discos em Treemap, acompanhe a saúde S.M.A.R.T. e monitore FPS na tela — tudo em um único `.exe` portátil de ~900 KB.**

[![Release](https://img.shields.io/github/v/release/demont1eux/winfoldercleaner?style=flat-square&color=0ea5e9)](https://github.com/demont1eux/winfoldercleaner/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/demont1eux/winfoldercleaner/total?style=flat-square&color=22c55e)](https://github.com/demont1eux/winfoldercleaner/releases)
[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-1f2937?style=flat-square)](https://github.com/demont1eux/winfoldercleaner)
[![License](https://img.shields.io/github/license/demont1eux/winfoldercleaner?style=flat-square)](LICENSE)

[**⬇ Baixar a última versão (.exe portátil)**](https://github.com/demont1eux/winfoldercleaner/releases/latest) · [Novidades da v4.5](CHANGELOG.md) · [Validação no Windows](docs/VALIDACAO-WINDOWS.md)

<img src="docs/screenshots/inicio.png" alt="WinFolderCleaner v4.4 — Central Início com saúde do PC, sensores ao vivo, limpeza recomendada e atalhos" width="880">

</div>

---

## Por que usar o WinFolderCleaner?

- **Explica antes de apagar**: classifica cada pasta e arquivo do `AppData` ou de qualquer diretório em **Pode apagar**, **Revisar**, **Em uso** ou **Não mexa** — identificando programa dono, caches seguros e dados pessoais.
- **Portátil e leve (< 1 MB)**: executável único sem instalador, sem serviços em segundo plano e sem dependências externas. Minimizado, pausa os atualizadores de tela e devolve memória ao Windows.
- **Seguro e reversível**: exclusões vão para a **Lixeira**, pastas críticas do sistema são bloqueadas por padrão e todos os ajustes de otimização possuem backup com reversão em 1 clique.
- **Zero telemetria**: nenhuma coleta de dados. As únicas conexões são opcionais, para buscar atualizações no GitHub ou rodar o teste de velocidade.

| Classificação | Significado |
| --- | --- |
| 🟢 **Pode apagar** | Caches de shaders, temporários e pastas vazias. Recriados automaticamente pelo programa dono. |
| 🟠 **Revisar** | Itens sem uso recente ou sem dono identificado. Você decide com contexto completo. |
| 🔵 **Em uso** | Usado recentemente ou por algum aplicativo aberto no momento. |
| 🔴 **Não mexa** | Sistema, saves de jogos, senhas e configurações importantes. Protegido contra exclusão acidental. |

---

## Telas e Temas (v4.5)

O WinFolderCleaner conta com **8 temas** (`Padrão Azul-noite`, `Branco`, `Preto`, `AMOLED #000000`, `Grafite`, `Oceano`, `Nord` e `Automático` seguindo o Windows), **9 cores de destaque** prontas e seletor livre de **cor personalizada (`#RRGGBB`)**.

<table>
<tr>
<td width="50%"><img src="docs/screenshots/inicio-claro.png" alt="WinFolderCleaner v4.4 no tema claro Branco"><br><sub><b>Tema Branco (Claro)</b>: alto contraste e alternância instantânea com o tema do Windows.</sub></td>
<td width="50%"><img src="docs/screenshots/configuracoes.png" alt="Aba Configurações com galeria de 8 temas, cor personalizada, logs e restauração"><br><sub><b>Configurações</b>: galeria visual de temas, escala de texto, inicialização, limpeza de logs e restauração ao padrão.</sub></td>
</tr>
<tr>
<td width="50%"><img src="docs/screenshots/pastas.png" alt="Tela Pastas classificando AppData e caches seguros"><br><sub><b>Pastas e Scanner</b>: auditoria inteligente de <code>AppData</code> e diretórios, com limpeza seletiva de caches.</sub></td>
<td width="50%"><img src="docs/screenshots/armazenamento.png" alt="Tela Armazenamento com resumo de disco, barras por pasta e lista de arquivos"><br><sub><b>Armazenamento</b>: visão por pasta, maiores arquivos e mapa Treemap em leitura nativa rápida.</sub></td>
</tr>
<tr>
<td colspan="2" align="center"><img src="docs/screenshots/otimizacao.png" alt="Tela Otimização com ajustes seguros, Modo Gamer, rede e auditoria de drivers" width="880"><br><sub><b>Otimização</b>: ajustes seguros e reversíveis, Modo Gamer, teste de rede (bufferbloat), manutenção e auditoria de drivers.</sub></td>
</tr>
</table>

---

## Principais recursos

| Módulo | O que faz |
| --- | --- |
| **Início** | Painel central com nota de saúde (0–100), limpeza recomendada, **Liberar RAM** em 1 clique, sensores ao vivo, atalhos úteis e histórico de espaço liberado. |
| **Scanner e Pastas** | Audita `%APPDATA%`, `%LOCALAPPDATA%` ou qualquer pasta/disco, separa caches de saves/configurações e mostra o que mais pesa e está parado. |
| **Armazenamento** | Unidades e atalhos, trilha clicável, resumo por pasta ou por tipo de arquivo, maiores arquivos, **Treemap squarified** e exportação em CSV. |
| **Discos** | Saúde **S.M.A.R.T.**, temperatura, desgaste de SSD e espaço de cada unidade física e lógica, com relatório exportável. |
| **Limpeza** | Lixeira, temporários, cache de shaders (NVIDIA / AMD / DirectX), Recentes, CrashDumps, miniaturas, relatórios de erro (WER) e cache do Windows Update / Delivery Optimization. |
| **Quem está usando isto?** | Na aba Pastas, identifica quais processos seguram um arquivo ou pasta via Restart Manager antes de tentar apagar. |
| **Saúde e Diagnóstico** | Nota de 0 a 100 e análise preventiva de CPU, GPU, temperaturas, RAM, VRAM e drivers, com causas e correções guiadas. |
| **Meu PC, Inicialização, Processos e Conexões** | Especificações de hardware, gerenciamento de inicialização, processos com **prioridade de CPU e Modo Eficiência**, e portas TCP/UDP abertas com identificação do programa dono. |
| **Otimização e Modo Gamer** | Mais de 20 ajustes explicados e reversíveis, ponto de restauração do Windows, detecção de jogos, perfis por jogo, auditoria de drivers e teste de internet com medição de **bufferbloat (nota A–F)**. |
| **Desempenho e HUD (overlay)** | Monitor ao vivo, benchmarks com histórico e HUD independente com FPS real (ETW / RTSS), 1% low, frame time, CPU/GPU/VRAM (NVML) e **6 presets** (incluindo *Afterburner*). |
| **Histórico, Logs e Atualizações** | Registro de ações com antes/depois e botão **Desfazer**, visualizador de logs (`app.log` / `erro.log`) e central de atualizações integrada ao GitHub com verificação SHA-256. |
| **AutoTeskClicker (Integração)** | Em **Configurações**, baixe/atualize o [**AutoTeskClicker**](https://github.com/demont1eux/AutoTeskClicker) com verificação PE + SHA-256, abra em 1 clique, importe/exporte `.json` ou `AutoClickerPro.ini` legado e sincronize **tema** e **idioma** (`EN / PT / ES`). |

---

## Como usar

1. Baixe o `WinFolderCleaner.exe` na [**última Release**](https://github.com/demont1eux/winfoldercleaner/releases/latest).
2. Execute diretamente (portátil, não instala nada). Algumas funções avançadas (FPS real via ETW, reparos do sistema e cache do Windows Update) solicitam privilégios de administrador.
3. Linha de comando opcional:
   - `WinFolderCleaner.exe "C:\Pasta"` abre analisando a pasta informada.
   - `WinFolderCleaner.exe --tab N` abre diretamente na aba `N`.
   - `WinFolderCleaner.exe --minimized` inicia minimizado.

Os arquivos de configuração, pastas protegidas, histórico e logs ficam salvos localmente em `%APPDATA%\WinFolderCleaner`.

---

## Compilar e testar

```powershell
# Compila bin\WinFolderCleaner.exe (Release x64, usando o csc.exe nativo do Windows)
.\scripts\build.ps1

# Roda a suíte completa de testes automatizados
.\scripts\test.ps1
```

No Linux/CI: `scripts/build-mono.sh` e `scripts/test.sh` (Mono). Todo o projeto é escrito em **C# (.NET Framework 4.x / WinForms + GDI+)**, sem dependências externas.

## Publicar uma versão

Atualize a versão em `src/App/AssemblyInfo.cs`, `src/Core/WhatsNew.cs` e `CHANGELOG.md`, rode `.\scripts\test.ps1` e execute `Publicar.bat`.

---

## English Summary

**WinFolderCleaner** is an open-source, single-file (`~900 KB`), portable Windows 10/11 utility built in pure C# (WinForms + GDI+) with zero external dependencies and zero telemetry:

- **Smart Folder & AppData Cleaner**: classifies folders into safe-to-delete caches vs. user saves/configs, detects file locks (*Restart Manager*), and moves deletions safely to the Recycle Bin.
- **Storage Analyzer & Squarified Treemap**: fast native filesystem scanner (`FindFirstFileEx`), folder/file-type breakdown, largest files view, and **S.M.A.R.T.** disk health monitoring.
- **System Optimizer, Network & Process Tools**: reversible Windows tweaks, Restore Point creation, Startup/GPU preference manager, Process Efficiency Mode, TCP/UDP port inspector, and bufferbloat speed test.
- **Lightweight FPS & Hardware Overlay (HUD)**: real ETW/RTSS frame-time & 1% low tracking, NVML GPU telemetry, and 6 customizable presets.
- **Integrated Companion App & Multi-language**: built-in download/update (PE + SHA-256), config backup (`.json` / legacy `.ini`), and live theme/language sync with [**AutoTeskClicker**](https://github.com/demont1eux/AutoTeskClicker) in **English**, **Português**, and **Español**.

---

## Créditos

A leitura de saúde de discos e o mapa de unidades foram adaptados do [ResetExplode](https://github.com/GustavoReset/ResetExplode) (MIT, © 2026 Gustavo / GustavoReset). O aviso de copyright está em [NOTICE.md](NOTICE.md).

## Licença

[MIT](LICENSE) © 2026 Demont1eux

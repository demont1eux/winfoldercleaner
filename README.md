# WinFolderCleaner v3.0

[![Release](https://img.shields.io/github/v/release/demont1eux/winfoldercleaner?style=flat-square&color=0ea5e9)](https://github.com/demont1eux/winfoldercleaner/releases/latest)
[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-1f2937?style=flat-square)](https://github.com/demont1eux/winfoldercleaner)
[![License](https://img.shields.io/github/license/demont1eux/winfoldercleaner?style=flat-square)](LICENSE)

Utilitário portátil para Windows 10/11 que une **limpeza segura de disco**, **mapa visual Treemap**, **diagnóstico inteligente de hardware**, **otimização reversível**, **benchmarks** e **HUD leve de FPS/telemetria** em um único executável (`~500 KB`, sem instalador).

![Screenshot do WinFolderCleaner](docs/screenshot.png)

---

## Principais Recursos

| Módulo | O que faz |
|---|---|
| **Scanner & Pastas** | Audita `%APPDATA%`, `%LOCALAPPDATA%` ou qualquer pasta/disco, classifica cada item (*Pode apagar*, *Revisar*, *Em uso*, *Não mexa*) e separa cache de saves/configurações. |
| **Armazenamento (Treemap)** | Mapa visual proporcional com gradiente, carregamento paralelo multi-thread, ordenação do maior para o menor e navegação por diretórios. |
| **Limpeza** | Remove com segurança Lixeira, arquivos temporários, cache de shaders (NVIDIA/AMD/DirectX), Recent e CrashDumps. |
| **Saúde & Diagnóstico** | Pontuação de saúde (0–100) + diagnóstico inteligente de CPU, GPU, temperaturas, RAM, VRAM e drivers com causas e soluções práticas. |
| **Desempenho & Histórico** | Monitoramento nativo em tempo real, benchmarks de CPU, GPU (OpenGL), RAM e Disco 4K, testes de estabilidade com corte térmico e histórico com variação %. |
| **Otimização & Modo Gamer** | Ajustes 100% reversíveis (Windows 10/11), detecção de jogos, perfis individuais, gravação de sessões, teste de velocidade de rede, manutenção e auditoria de drivers. |
| **GPU & Processos** | Controle de preferência de GPU por app, monitoramento de VRAM por processo com guia para reduzir consumo alto (`NVIDIA Overlay`, `dwm.exe`, navegadores) e gerenciador de processos. |
| **HUD Leve (Overlay)** | Processo independente (`--hud`) com renderização *per-pixel alpha* (sem bordas pretas), baixo consumo de VRAM, editor com prévia arrastável, ordem customizável de métricas e limitador RTSS. |
| **Temas & Cores** | 4 temas (**Padrão**, **Branco**, **Preto**, **AMOLED `#000000`**) combinados com 7 cores de destaque, troca instantânea e preferência salva. |

---

## Proteção e Segurança

- **Nenhuma métrica inventada**: quando um sensor não é exposto pelo BIOS/Windows, o programa informa `N/D` e explica o motivo real.
- **Proteção contra exclusões acidentais**: travas fixas em `Guard.cs` protegem `Windows`, `Program Files`, `AppData\Local\Microsoft`, `Packages`, pastas-raiz e itens protegidos pelo usuário (`Protect`), além de nunca seguir links simbólicos (`ReparsePoint`).
- **Exclusões vão para a Lixeira** e alterações de otimização possuem backup automático com botão **Desfazer**.

---

## Como usar

1. Baixe o `WinFolderCleaner.exe` na [última Release](https://github.com/demont1eux/winfoldercleaner/releases/latest).
2. Execute diretamente no Windows (portátil, não precisa instalar).
3. Parâmetros opcionais: `WinFolderCleaner.exe "C:\Pasta"` ou `--tab N` (abre diretamente na aba `N`).

## Compilar e Testar

```powershell
# Compilar bin\WinFolderCleaner.exe (Release x64 via csc.exe nativo do Windows)
.\scripts\build.ps1

# Rodar suíte de testes automatizados (216 verificações)
.\scripts\test.ps1
```

Veja todas as novidades no [CHANGELOG](CHANGELOG.md).

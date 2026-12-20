<div align="center">

# WinFolderCleaner v4.1

**Descubra o que está ocupando seu disco, limpe com segurança e deixe o Windows mais rápido, em um único `.exe` portátil de ~500 KB.**

[![Release](https://img.shields.io/github/v/release/demont1eux/winfoldercleaner?style=flat-square&color=0ea5e9)](https://github.com/demont1eux/winfoldercleaner/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/demont1eux/winfoldercleaner/total?style=flat-square&color=22c55e)](https://github.com/demont1eux/winfoldercleaner/releases)
[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-1f2937?style=flat-square)](https://github.com/demont1eux/winfoldercleaner)
[![License](https://img.shields.io/github/license/demont1eux/winfoldercleaner?style=flat-square)](LICENSE)

[**⬇ Baixar a última versão**](https://github.com/demont1eux/winfoldercleaner/releases/latest) · [Novidades](CHANGELOG.md) · [Como validar no Windows](docs/VALIDACAO-WINDOWS.md)

<img src="docs/screenshots/pastas.png" alt="Tela Pastas: cada pasta classificada em Pode apagar, Revisar, Em uso ou Não mexa" width="860">

</div>

---

## O que é

O WinFolderCleaner olha dentro do `AppData`, de qualquer pasta ou de um disco inteiro e responde a pergunta que o Explorer não responde: **"isso aqui posso apagar?"**. Cada item recebe uma classificação, com a explicação do que é e de qual programa é:

| Classificação | Significado |
| --- | --- |
| 🟢 **Pode apagar** | Cache e pastas vazias. Recriados sozinhos pelo programa dono. |
| 🟠 **Revisar** | Sem uso recente ou sem dono conhecido. Você decide. |
| 🔵 **Em uso** | Usado há pouco ou por um programa aberto. |
| 🔴 **Não mexa** | Sistema, saves, senhas e configurações. Protegido contra exclusão. |

Além da limpeza, reúne diagnóstico de saúde, otimização reversível, benchmarks, teste de velocidade e uma HUD de FPS leve, tudo sem instalador, sem serviço em segundo plano e sem telemetria.

## Telas

<table>
<tr>
<td width="50%"><img src="docs/screenshots/armazenamento.png" alt="Mapa de armazenamento (Treemap) com pastas proporcionais ao tamanho"><br><sub><b>Armazenamento</b>: mapa Treemap do disco inteiro, do maior para o menor.</sub></td>
<td width="50%"><img src="docs/screenshots/otimizacao.png" alt="Tela de otimização com ajustes recomendados e já aplicados"><br><sub><b>Otimização</b>: ajustes seguros, cada um explicado e reversível.</sub></td>
</tr>
</table>

## Principais recursos

| Módulo | O que faz |
| --- | --- |
| **Scanner e Pastas** | Audita `%APPDATA%`, `%LOCALAPPDATA%` ou qualquer pasta/disco, separa cache de saves e configurações e mostra o que mais pesa e está parado. |
| **Armazenamento** | Unidades e atalhos, trilha clicável, número total e barra de camadas por pasta ou tipo, maiores arquivos, Treemap squarified e painel de ações; leitura nativa, threads compartilhadas e cache. Exporta CSV. |
| **Discos** *(nova na 4.0)* | Saúde S.M.A.R.T., temperatura, desgaste de SSD e espaço de cada unidade, com relatório. |
| **Limpeza** | Lixeira, temporários, cache de shaders (NVIDIA/AMD/DirectX), Recent, CrashDumps, miniaturas, relatórios de erro (WER) e cache do Windows Update / Delivery Optimization *(novo na 3.5)*. |
| **Quem está usando isto?** *(novo na 3.5)* | Na aba Pastas, mostra quais programas seguram um arquivo ou pasta (Restart Manager), para você saber o que fechar antes de apagar. |
| **Conexões** *(nova aba na 3.5)* | Portas abertas e conexões TCP/UDP com o programa dono, busca por porta/PID, aviso de portas abertas para a rede e opção de encerrar o dono ou derrubar a conexão. |
| **Saúde e Diagnóstico** | Nota de 0 a 100 e diagnóstico de CPU, GPU, temperaturas, RAM, VRAM e drivers, com causas e soluções. |
| **Teste de velocidade** *(refeito na 3.1)* | Download, upload, latência, variação, perda e **latência sob carga (bufferbloat)** com nota A–F, comparando com o teste anterior. |
| **Desempenho e Benchmarks** | CPU, GPU, RAM e disco (leitura sem cache do Windows), testes de estabilidade com corte térmico e histórico com variação %. |
| **Otimização e Modo Gamer** | 20+ ajustes 100% reversíveis, **ponto de restauração do Windows** *(novo na 3.5)*, detecção de jogos, perfis por jogo, gravação de sessões, manutenção e auditoria de drivers. |
| **GPU e Processos** | Preferência de GPU por app, VRAM por processo, gerenciador de processos com **prioridade de CPU e Modo de Eficiência** *(novo na 3.5)*. |
| **HUD (overlay)** | Processo independente com FPS real (ETW ou RTSS), 1% low, frame time, CPU/GPU/RAM em tempo real (NVML nas placas NVIDIA, atualização de 100 ms) e gráficos de histórico. Fundo Vidro, Sólido ou Sem fundo, cantos, escala, cor própria e 5 presets. |
| **Histórico e Logs** | Registro de tudo que o programa fez, com antes/depois, desfazer, filtros, exportação (CSV/JSON) e visualizador de logs. |
| **Atualizações** | Central redimensionável, com rolagem suave e barra escura, changelog formatado, canal Estável/Beta e verificação SHA-256 antes de instalar. |
| **Temas** | 8 temas (Padrão, Branco, Preto, AMOLED, Grafite, Oceano, Nord e **Automático**, que segue o Windows) e 9 cores de destaque. |

## Segurança

- **Nada de métricas inventadas.** Quando um sensor não existe, aparece `N/D` com o motivo.
- **Proteção contra exclusão acidental.** Travas fixas em `Guard.cs` protegem `Windows`, `Program Files`, `AppData\Local\Microsoft`, `Packages` e raízes de disco; links simbólicos nunca são seguidos.
- **Tudo vai para a Lixeira**, e os ajustes de otimização têm backup automático com botão **Desfazer**.
- **Sem telemetria.** A única conexão é com o GitHub (atualizações) e com servidores públicos de teste quando você roda o teste de velocidade.

## Consumo mínimo

O programa foi feito para não pesar: um único executável de ~500 KB, sem serviços. Minimizado, ele **para de redesenhar, pausa os atualizadores de tela e devolve memória ao Windows**. A HUD escondida não coleta nada, e o FPS só é medido enquanto a HUD está visível.

## Como usar

1. Baixe o `WinFolderCleaner.exe` na [última Release](https://github.com/demont1eux/winfoldercleaner/releases/latest).
2. Execute direto (portátil, não instala nada). Algumas funções, como FPS real na HUD e reparos do sistema, pedem administrador.
3. Opcional: `WinFolderCleaner.exe "C:\Pasta"` abre já analisando a pasta, e `--tab N` abre na aba `N`.

Onde ficam os dados: `%APPDATA%\WinFolderCleaner` (configurações, histórico e logs).

## Compilar e testar

```powershell
# Compila bin\WinFolderCleaner.exe (Release x64, usando o csc.exe que já vem no Windows)
.\scripts\build.ps1

# Roda a suíte de testes automatizados
.\scripts\test.ps1
```

No Linux/CI: `scripts/build-mono.sh` e `scripts/test.sh` (Mono). O código é C# para .NET Framework 4.x, sem dependências externas.

## Publicar uma versão

Atualize a versão em `src/App/AssemblyInfo.cs`, adicione a seção no `CHANGELOG.md` e rode `Publicar.bat`. O script compila, abre o programa para você conferir, envia o código e cria a Release com as notas do changelog.

## Créditos

A leitura de saúde de discos e o mapa de unidades foram adaptados do [ResetExplode](https://github.com/GustavoReset/ResetExplode) (MIT, © 2026 Gustavo / GustavoReset). O aviso de copyright está em [NOTICE.md](NOTICE.md).

## Licença

[MIT](LICENSE) © 2026 Demont1eux

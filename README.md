# WinFolderCleaner

Ferramenta Windows portátil para **analisar e limpar pastas com segurança**.
Mostra o que está ocupando espaço no disco, explica o que cada pasta é (e se dá para apagar), e move para a Lixeira só o que você marcar.

![Screenshot do WinFolderCleaner](docs/screenshot.png)

> **Versão 2.6** — 4 temas (Padrão, Branco, Preto, AMOLED `#000000`), nova aba **Armazenamento (Treemap)**, **Diagnóstico Inteligente** (CPU, GPU, temperaturas, RAM, VRAM e drivers), histórico de desempenho com variação %, **Modo Gamer** com detecção/perfis/sessões, editor interativo da **HUD** e correção do `EmptyScan`. Veja o [CHANGELOG](CHANGELOG.md).
>
> **Versão 2.3** — opções por versão do Windows (10/11) e suporte a Windows modificado (AtlasOS: reparo de Widgets), auditoria de drivers e integridade, análise do computador/disco inteiro e HUD com uso por thread. Veja o [CHANGELOG](CHANGELOG.md).
>
> **Versão 2.2** — FPS real na HUD (ETW), HUD em processo independente, benchmark de GPU reescrito, diagnóstico de sensores e verificação de pastas mais rigorosa. Veja o [CHANGELOG](CHANGELOG.md). O FPS real precisa de administrador e deve ser validado no seu hardware: [docs/VALIDACAO-WINDOWS.md](docs/VALIDACAO-WINDOWS.md).

## O que o programa faz

| Aba | Para que serve |
|---|---|
| **Pastas** | Auditoria do `%APPDATA%` / `%LOCALAPPDATA%`: maiores pastas, qual app é dono de cada uma, tamanho de cache limpável e último uso. |
| **Scanner** | Analisa **qualquer pasta** do PC e classifica cada item em *Pode apagar*, *Revisar*, *Em uso* ou *Não mexa*. Filtros por tempo parado (+30 dias, +90 dias, +1 ano). |
| **Limpeza** | Alvos conhecidos: Lixeira, Temp, cache de shaders (NVIDIA/AMD/DirectX), Recent, CrashDumps. |
| **Armazenamento** | Mapa visual **Treemap** interativo de pastas e arquivos grandes com navegação por diretórios. |
| **Inicialização** | Programas que iniciam com o Windows. |
| **GPU** | Apps usando a GPU e uso de VRAM. |
| **Processos** | Processos em segundo plano. |
| **Meu PC** | Resumo de hardware e sistema. |
| **Otimização** | Ajustes reversíveis, restauração de recursos (Widgets/Clima), Modo Gamer, Internet, Manutenção, Duplicados/Órfãos e Analisador GitHub. |
| **Desempenho** | Monitoramento em tempo real (CPU, GPU, RAM, VRAM, temperaturas), benchmarks reais (Single/Multi CPU, OpenGL GPU, RAM latência/integridade, Disco 4K) e stress tests com corte em 90 °C. |
| **HUD** | Aba exclusiva para sobreposição configurável em tela (estilo MSI Afterburner), prévia ao vivo, perfis salvos, arrastar livremente e limitador de FPS (RTSS). |
| **Saúde** | PC Health Score (0 a 100) transparente, histórico de evolução, diagnóstico de drivers/logs e correções guiadas. |
| **Histórico** | Central de histórico e reversão com comparação antes/depois e exportação CSV. |

Mais recursos:

- Base de conhecimento de apps (Steam, Modrinth, Minecraft, Riot, OBS, emuladores etc.) que separa **cache** de **dados importantes** (saves, perfis, instâncias). Você pode "ensinar" apps novos.
- Lista de **itens protegidos**: pastas que o programa nunca apaga.
- Exporta o resultado para CSV.
- Antes de apagar, tenta fechar processos que estejam usando os arquivos; exclusão vai para a **Lixeira**.

> ⚠️ **Atenção:** limpar pastas pode remover dados de aplicativos. Revise a seleção antes de confirmar e, na dúvida, use a Lixeira.

## Como usar

1. Baixe o `WinFolderCleaner.exe` na [versão mais recente](https://github.com/demont1eux/winfoldercleaner/releases/latest).
2. Execute no Windows (não precisa instalar).
3. Veja o que mais ocupa espaço na aba **Pastas** e use **Scanner** para qualquer outra pasta.
4. Marque o que quer remover e confirme.

Parâmetros opcionais: `WinFolderCleaner.exe "C:\Pasta"` (já escaneia essa pasta) e `--tab N` (abre na aba N, de 0 a 11).

## Requisitos

- Windows 10/11 (x64)
- .NET Framework 4.x (já vem no Windows 10/11)

## Compilar a partir do código

No Windows, basta rodar o `scripts\build.ps1` (usa o `csc.exe` que já vem com o Windows):

```powershell
.\scripts\build.ps1
```

O executável sai em `bin\WinFolderCleaner.exe`.

## Estrutura do projeto

```
src/
  App/      ponto de entrada (Program, MainForm, informações de versão)
  Core/     lógica: scanner, base de apps (Kb), limpeza, itens protegidos, dados do sistema
  Pages/    as abas (Pastas, Scanner, Limpeza, Inicialização, GPU, Processos, Meu PC)
  UI/       tema, ícones, controles e diálogos
assets/     ícone do programa
docs/       captura de tela
scripts/    build.ps1 (compilar) e publicar.ps1 (publicar)
bin/        WinFolderCleaner.exe compilado
```

## Migrando do AppData Audit

O programa antigo se chamava **AppData Audit**. Na primeira execução, suas listas (protegidos, apps ensinados e pastas recentes) são copiadas automaticamente de `%APPDATA%\AppDataAudit` para `%APPDATA%\WinFolderCleaner`. A pasta antiga não é apagada.

## Autores

- [Demont1eux](https://github.com/demont1eux)
- [Claude](https://claude.ai)

## Licença

MIT. Veja [LICENSE](LICENSE).

## Otimização

Ajustes reversíveis do usuário, Modo jogo (só apps opcionais), teste de velocidade da internet, manutenção (DNS, ícones, SFC, DISM...) e análise do PC. Nenhum serviço do Windows é desativado.

Se o programa der algum erro, ele não fecha mais calado: o detalhe fica em `%APPDATA%\WinFolderCleaner\erro.log`.

Para compilar, use `Compilar.bat`. Para publicar, use `Publicar.bat`.

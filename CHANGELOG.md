# Changelog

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

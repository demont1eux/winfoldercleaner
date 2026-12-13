# Changelog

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

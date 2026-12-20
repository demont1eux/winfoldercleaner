namespace WinFolderCleanerApp
{
    // Notas da versão instalada, embutidas no programa: a Central de Atualizações mostra isso mesmo sem internet.
    // Mantenha em sincronia com a seção desta versão no CHANGELOG.md (o teste automático confere o número da versão).
    public static class WhatsNew
    {
        public const string Version = "4.0.1";

        public const string Notes =
@"## Nova aba Início
- **Abre primeiro** e mostra o essencial, sem complicar: **anéis ao vivo** de processador, memória, placa de vídeo e temperatura, os dados do seu computador, **quanto dá para liberar** (lixeira, temporários e cache de vídeo), o **espaço de cada disco** e um **gráfico das limpezas** dos últimos 7, 30 ou 90 dias.
- Dois atalhos grandes no topo: **Procurar o que pesa** (Scanner) e **Ver armazenamento**.

## Armazenamento mais simples
- Agora são dois cartões: o **disco** (espaço livre e um aviso se está ficando cheio) e a **pasta** (tamanho, quanto pesa no disco e a barra por pasta ou por tipo). Troque de disco pelos botões C:, D:... ou por **Trocar pasta**.
- Nova coluna **Quanto pesa**: porcentagem e barra colorida (verde leve, amarelo médio, vermelho pesado). A barra cinza invisível atrás das linhas foi removida.
- **Barra de rolagem visível** em todas as listas.

## Visual mais amigável
- Volta o tema padrão **Azul-noite**. O Estratos da 4.1 saiu.
- Cores de status e de tipos de arquivo mais suaves, cantos arredondados, menu lateral em pílulas e botões mais macios.

## Novo na v4.0: tela de atualização refeita
- **Rolagem suave com barra escura** na lista de versões e nas notas (antes era a barra clara do Windows, em saltos). Janela **redimensionável**, texto maior e com mais respiro.

## Armazenamento mais rápido e mais claro
- **Medição bem mais rápida**: leitura nativa do disco e todas as threads trabalhando juntas, mesmo quando uma pasta é quase o disco todo. Mostra o progresso enquanto mede e **guarda o resultado por 2 minutos**: voltar ou subir é instantâneo.
- **Cartões das unidades** (C:, D:, pendrive) com espaço livre, **trilha de navegação clicável** e barra de **o que ocupa espaço por tipo** (vídeos, imagens, jogos...).
- **Treemap novo** (squarified): blocos quadrados e legíveis, em vez de faixas finas.
- Filtros Tudo / Só pastas / Só arquivos, data da última modificação, **Copiar caminho** e **Exportar CSV**.

## Nova aba Discos
- **Saúde S.M.A.R.T.** de cada disco: veredito (Saudável / Atenção / Crítico) com o motivo, temperatura, desgaste do SSD, horas ligado e erros. Exporta relatório. Baseado no ResetExplode (MIT).

## Legibilidade
- Listas com **fonte maior, linhas mais altas e texto secundário mais claro**. Menu de tema ganhou **Tamanho do texto** (Normal / Grande / Muito grande). Nomes cortados aparecem inteiros ao parar o mouse.

## Duplicados mais rápidos
- A busca de duplicados usa a leitura nativa e compara em paralelo, ignora arquivos só na nuvem e funciona no Windows com política FIPS.";
    }
}

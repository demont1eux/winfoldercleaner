namespace WinFolderCleanerApp
{
    // Notas da versão instalada, embutidas no programa: a Central de Atualizações mostra isso mesmo sem internet.
    // Mantenha em sincronia com a seção desta versão no CHANGELOG.md (o teste automático confere o número da versão).
    public static class WhatsNew
    {
        public const string Version = "3.1.0";

        public const string Notes =
@"## Teste de velocidade refeito
- **Upload confiável**: só conta o que o servidor confirmou (antes contava o buffer do Windows e inflava o resultado).
- **Conexões automáticas**: começa com poucas e aumenta enquanto a velocidade sobe, então enche links de fibra/gigabit.
- **Resultado estável**: descarta o início lento e os picos soltos; mostra também o pico e quantas conexões foram usadas.
- **Latência por mediana** com 3 alvos (1.1.1.1, 8.8.8.8, 9.9.9.9) e plano B por TCP quando a rede bloqueia ping.
- **Latência sob carga (bufferbloat)** com nota A–F e resumo para jogos, chamadas e streaming.
- **Comparação com o teste anterior** (+X% / -Y%) e registro no Histórico.

## Outros testes corrigidos
- **Benchmark de disco**: a leitura agora ignora o cache do Windows (antes lia da RAM e mostrava velocidades irreais) e o teste 4K roda por tempo.
- **Estabilidade da rede**: 20 pings com mediana, pior ping e perda; DNS medido sem cache.

## Temas e cores
- 4 temas novos: **Grafite**, **Oceano**, **Nord** e **Automático** (segue o modo claro/escuro do Windows em tempo real).
- 2 cores de destaque novas: **Lima** e **Laranja** (9 no total).

## Central de Atualizações
- Nova tela: lista de versões com selos (Instalada, Nova, Beta), changelog formatado, botão **Ver no GitHub**, copiar notas e opção de avisar ou não ao abrir.
- Mostra as novidades da versão instalada mesmo offline.

## HUD
- Estilo do fundo (**Vidro**, **Sólido**, **Sem fundo**), cantos, borda, escala e cor de destaque personalizada.
- Opções para ligar/desligar borda, cabeçalho, pontos de status, barras de carga e cores por carga; presets novos **Streamer** e **Competitivo**.

## Histórico e logs
- Filtros por resultado, resumo no topo, visualizador de logs (erros e atividade), exportar em JSON/CSV e limpar histórico.

## Desempenho
- **Modo econômico**: minimizado, o programa para de redesenhar, pausa os atualizadores de tela e devolve memória ao Windows.";
    }
}

namespace WinFolderCleanerApp
{
    // Notas da versão instalada, embutidas no programa: a Central de Atualizações mostra isso mesmo sem internet.
    // Mantenha em sincronia com a seção desta versão no CHANGELOG.md (o teste automático confere o número da versão).
    public static class WhatsNew
    {
        public const string Version = "3.5.0";

        public const string Notes =
@"## Novo: aba Conexões
- **Portas abertas e quem usa a rede**, com busca por porta, PID ou nome. Cada linha vem explicada: porta só do seu PC ou aberta para a rede.
- Encerrar o programa dono e derrubar conexões TCP (administrador).

## Novo: Quem está usando isto?
- Na aba Pastas, mostra **qual programa está segurando** o arquivo ou a pasta que não dá para apagar. Serviços e processos do sistema nunca podem ser encerrados por aqui.

## Processos
- **Prioridade** de CPU e **Modo de Eficiência** por programa, como no Windows 11.

## Mais segurança e limpeza
- **Ponto de restauração** com confirmação de que foi criado (Otimização > Manutenção).
- 4 alvos de limpeza novos: miniaturas, relatórios de erro, cache do Windows Update e do Delivery Optimization.
- 10 ajustes novos, só do seu usuário e reversíveis (dicas e anúncios do Windows, Copilot/Recall, teclado, menus).

## Correções
- Mensagem de falha na Lixeira indica o botão novo; barra lateral não sobrepõe mais os botões de tema e atualização.";
    }
}

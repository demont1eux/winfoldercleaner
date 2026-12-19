namespace WinFolderCleanerApp
{
    // Notas da versão instalada, embutidas no programa: a Central de Atualizações mostra isso mesmo sem internet.
    // Mantenha em sincronia com a seção desta versão no CHANGELOG.md (o teste automático confere o número da versão).
    public static class WhatsNew
    {
        public const string Version = "3.2.0";

        public const string Notes =
@"## HUD em tempo real (como o Afterburner)
- **NVIDIA lida direto do driver (NVML)**: uso, temperatura, clock, consumo, ventoinha e VRAM a cada ciclo, sem abrir o `nvidia-smi`.
- **Fim dos travamentos e saltos**: leituras lentas (sensores, discos) agora rodam em outra thread e não seguram mais a HUD; antes um ciclo demorado congelava tudo e o valor pulava de 8% para 30%.
- **Atualização de 100 ms**, suavização opcional dos percentuais (Nenhuma, Leve, Média) e processo novo de jogo detectado em até 2 s.
- **FPS mais correto**: ignora swapchains de overlays (Discord, Steam, NVIDIA) que inflavam o número e, sem leitura própria, usa o FPS do **RTSS** (Vulkan, OpenGL e tela cheia exclusiva).
- **Gráficos de histórico** sob CPU, GPU, VRAM e RAM.

## Correções
- Tela de atualização fechava com ""Parâmetro inválido"" ao trocar de versão na lista (bug da 3.1.0).";
    }
}

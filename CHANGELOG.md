# Changelog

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

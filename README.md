# AEON

Ferramentas independentes para jogos no Windows x64.

| Módulo | Função |
|---|---|
| Tracker | Detecção de jogos, sessões e orquestração |
| Audio | Pausa a música do Opera GX quando você joga |
| Launcher | Navegação de biblioteca com controle |
| Library | Biblioteca Steam, artes, metadados e conquistas |
| Vault | Backup de saves e perfis locais |
| Hub | Instalação e atualização dos módulos |

## Instalar
Baixe **AEON-Hub-v0.2.2.zip** nos [Releases](https://github.com/kanon03447-bot/AEON/releases). Extraia e abra `AEONHub.exe`, sem desativar a proteção do Windows. Use "Instalar este Hub" para substituir uma instalação anterior e adicionar ao Menu Iniciar. O catálogo da release é verificado antes de instalar.
Não execute o pacote antigo do Hub 0.1.2 bloqueado pelo Defender. Consulte [SECURITY.md](SECURITY.md) para o resultado da auditoria e limitações.
Os módulos são independentes e mantêm dados no diretório `%LOCALAPPDATA%\AEON`. Feche jogos antes de atualizar; o Hub encerra e reabre os módulos AEON normalmente. A Steam Cloud não é alterada pelo Vault. Overlay não é distribuído.

## Desenvolvimento
Atualize `Version.txt`, regenere o catálogo de fontes com `python tools/package.py` e publique. GitHub Actions compila, testa, empacota somente arquivos runtime, valida os ZIPs e publica a release. O Hub consulta apenas a release; não executa scripts ou instaladores baixados.

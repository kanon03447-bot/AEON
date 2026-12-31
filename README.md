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
Baixe o [AEON Hub (instalador)](https://github.com/kanon03447-bot/AEON/raw/main/bootstrap/AEON-Hub.zip), extraia e execute `Iniciar.cmd`. Os pacotes também são publicados em [Releases](https://github.com/kanon03447-bot/AEON/releases). O Hub não permanece em segundo plano. Em seguida instale os módulos que quiser; o Tracker é instalado primeiro quando necessário. Audio requer a extensão do Opera GX, instalada apenas uma vez.

O Hub verifica os hashes SHA-256; os instaladores existentes fazem as substituições preservando os dados em `%LOCALAPPDATA%\AEON`. A integração Steam Cloud do Vault não altera as configurações da Steam; o save ativo é o único que a Steam sincroniza. O Overlay experimental está fora da distribuição padrão.

## Desenvolvimento
Cada diretório AEON-* é independente. Atualize o `Version.txt` do módulo quando publicar uma nova versão, regenere `catalog.json` com `python tools/package.py` e publique o commit. A automação monta ZIPs individuais após os testes. O Hub consulta a última release ou o catálogo verificado do repositório enquanto uma release não está disponível.

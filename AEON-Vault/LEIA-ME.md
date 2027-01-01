# AEON Vault 0.1.1 · Windows x64

Extraia o ZIP e execute Iniciar.cmd. O instalador compila e testa antes de substituir uma versão anterior. Abra Abrir.cmd, ou no Launcher 0.2.11 selecione um jogo, pressione para baixo e escolha Perfis de save. Tracker 0.8.6 aciona os backups quando uma sessão termina, sem um processo Vault residente.

## Perfis e versões

- Principal é o perfil padrão. Backup agora captura os saves conhecidos; o backup automático é habilitado por jogo. Arquivos idênticos são deduplicados por SHA-256; versões são imutáveis e não são excluídas automaticamente.
- Novo perfil permite copiar os saves atuais ou criar um perfil vazio. Só Ativar perfil altera os saves do jogo. Restaurar versão recupera uma versão anterior e mantém o histórico.
- A troca exige Tracker atualizado e jogo/emulador fechado. Faz uma cópia do estado atual, valida as somas SHA-256, registra uma transação e altera apenas os arquivos de save reconhecidos. Uma falha tenta reverter; se interrompida, use Recuperar troca antes de jogar. Jogos com saves no Registro têm troca bloqueada.
- Exportar cria arquivo .aeonvault com a versão selecionada. Importar valida o jogo e os hashes e cria um perfil separado, sem modificar o jogo. Caminhos manuais precisam ser cadastrados na mesma ordem em outro PC. Não importe backups de origem desconhecida.
- Dados em %LOCALAPPDATA%\AEON\Vault; desinstalação não os exclui. Backups não têm retenção automática. Exporte cópias para outro disco.

## Steam Cloud

Não altera nem desabilita Steam Cloud. Apenas o perfil ativo existe nos caminhos reais do jogo; Steam Cloud sincroniza esses arquivos e não os perfis independentes. Troca local espera estabilização dos arquivos antes de escrever e usa timestamps atuais. O histórico é preservado, mas Steam pode baixar um save remoto antes de abrir o jogo, ou mostrar conflito; escolha a cópia desejada no cliente Steam. Não há controle oficial de conflitos ou confirmação de sincronização nesta versão. Para criar um save do zero, a Steam pode recuperar o arquivo remoto.

## Detecção

Base aberta Ludusavi Manifest (MIT, licença inclusa), derivada de regras para Windows com tag save, filtradas por plataforma/loja. Apenas ID Steam ou nome exato; não usa heurísticas amplas. HoloCure tem regra específica de progresso. Regras não resolvidas (por exemplo usuário de loja desconhecido, globs recursivos, pastas específicas de outros sistemas, Registro) não são manipuladas. Nem todo jogo possui regras ou todos os arquivos conhecidos. Registre caminhos manuais dedicados quando necessário. RetroArch tenta saves e estados com nome exato da ROM em diretórios padrão/configurados, inclusive subpastas de core; outros emuladores usam arquivos/pastas manuais (memory cards compartilhados podem afetar vários jogos). Não inclua uma pasta ampla de dados pessoais ou um cartão compartilhado sem verificar o conteúdo.

## Navegação

Controle: direcional navega listas/botões, A escolhe e B volta/cancela; X backup, Y novo perfil. Teclado e mouse para nomear perfis, selecionar arquivos e pastas. Não captura entrada fora da janela aberta. Nenhum serviço residente. 

## Integração Launcher 0.2.12
Painel interno com solicitações locais limitadas por jogo e operação. Dados, backups e transações permanecem exclusivos do Vault. Steam Cloud não é alterada. Para exportar/importar, caminhos manuais, recuperação de transação e histórico completo, use Vault avançado.

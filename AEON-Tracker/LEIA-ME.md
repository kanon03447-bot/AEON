# AEON Tracker 0.8.6 · Windows x64

O Tracker funciona sozinho, com o painel de monitoramento e o registro de jogos. Launcher e Audio são módulos opcionais instalados separadamente.

## Instalação

1. Extraia o ZIP fora da instalação e abra **Iniciar.cmd** como usuário normal. É necessário Windows x64 com .NET Framework 4.8 ou 4.8.1 e Windows PowerShell 5.1. O instalador compila o Tracker e o painel localmente e executa os testes antes de substituir a versão reconhecida anterior.
2. O painel e o ícone da bandeja aparecem. Pode fechar o painel. O Tracker continua acompanhando os jogos. Se quiser, marque **Iniciar com o Windows** no menu da bandeja.
3. Para adicionar a biblioteca em tela cheia, instale o ZIP separado do AEON Launcher 0.2.0. Quem já usa o AEON Audio 0.6.0 pode mantê-lo como está. O Tracker não instala nem atualiza nenhum deles.

## Transição do pacote 0.7.0

A atualização remove a cópia antiga do Launcher embutida na instalação do Tracker. O histórico e as preferências de controle, os favoritos e os caminhos continuam nas respectivas pastas de dados. Uma cópia separada do Launcher em Programs\Launcher permanece intacta. Não é necessário remover a versão integrada manualmente.

## Launcher opcional

O Tracker verifica o registro de instalação do módulo em %LOCALAPPDATA%\AEON\Programs\Launcher. Só ativa o atalho, a leitura do controle e os itens de menu se encontrar uma instalação compatível. O instalador do Launcher sinaliza a alteração ao Tracker; uma verificação a cada 30 s cobre avisos perdidos. O protocolo 1 usa solicitações locais em %LOCALAPPDATA%\AEON\Launcher.

Com o Launcher 0.1.2, o Tracker confirma a abertura quando detecta a mesma janela visível do jogo em duas verificações consecutivas. Ignora auxiliares conhecidos, janelas ocultas ou minimizadas e diálogos comuns. O limite de espera é de dois minutos. A confirmação indica que uma janela apareceu, sem garantia de que o jogo terminou de carregar.

Com o módulo instalado, o padrão é manter Voltar / Select por 0,7 s ou usar Ctrl + Alt + L. O Tracker verifica a janela e a sessão antes de solicitar o fechamento, com confirmação. Se o jogo continuar aberto, repita o atalho nele após 4 segundos e em até 90 segundos para ver a opção de forçar o encerramento. Ela exige nova confirmação e pode causar perda de progresso não salvo. O retorno automático aguarda a saída de um jogo iniciado pelo Launcher. Para manter essa associação, deixe o Tracker em execução durante a sessão. Atualizações do Tracker durante um jogo interrompem a associação. Consulte o guia do Launcher para detalhes dos controles.

## Módulos sob demanda

- Este Tracker é compatível com o Audio 0.6.0 instalado separadamente.
- Audio instala um registro local, sem iniciar processo permanente ou manter uma entrada própria de inicialização automática.
- Opera ou Opera GX aberto (em foco ou em segundo plano): o Tracker inicia Audio. Ao fechar o último processo de ambas as edições, o Tracker solicita encerramento cooperativo e o processo Audio libera seus recursos. Se o navegador for aberto novamente durante o encerramento, aguarda a saída para reiniciar.
- O menu **Modulos AEON...** mostra o estado do módulo (ativo, em espera, iniciando ou encerrando). O módulo só é considerado instalado após seu instalador publicar o registro.
- Habilite **Iniciar com o Windows** no Tracker se desejar coordenação automática após entrar no Windows. Encerrar o Tracker encerra os módulos gerenciados; eles não fecham jogos ou aplicativos.
- Usa o heartbeat existente, sem nova varredura de processos. Descobre registros na pasta fixa uma vez no início, após sinal de instalação e a cada 30 segundos como fallback. Reconciliará processos pelo WMI ou pelo fallback já existente.
- Se o Opera estiver configurado para manter processos em segundo plano depois de fechar todas as janelas, esses processos ainda contam como aberto. Desabilite essa opção do navegador se quiser encerrar Audio ao fechar a janela.
- Contrato de módulos (Schema=1): pasta Programs\<Id>, arquivo aeon-module.json com Id e Applications (lista de IDs observados; qualquer um abre o módulo), executável AEON<Id>.exe com ProductName "AEON <Id>". Somente caminhos fixos e IDs simples são aceitos. O comando de início é --managed <PID do Tracker>. Um módulo deve manter somente uma instância por usuário/sessão, reagir ao evento Local\AEONModuleStop_<Id>_<SID>, encerrar se o processo Tracker desaparecer e serializar instalação/início com Local\AEON<Id>Installer_<SID>. O instalador sinaliza Local\AEONModulesChanged_<SID> após publicar o registro. Novas condições além de aplicativos serão adicionadas ao contrato quando necessárias.
- O Audio 0.6.0 preserva o protocolo e a extensão 0.5.0 validada pelo usuário. Não é necessário reinstalar ou recarregar a extensão.
- A política está coberta por autotestes executados pelo instalador no Windows. Encerramento, memória e integração real ainda precisam ser confirmados na máquina do usuário.

## Painel ao vivo

- **Iniciar.cmd** inicia o Tracker e o painel. No início automático do Windows somente o Tracker é iniciado.
- **Painel.cmd**, duplo clique no ícone da bandeja ou **Abrir painel em tempo real** reabre o painel.
- O painel é um processo separado (`AEONMonitor.exe`) que lê os arquivos existentes a cada 500 ms somente enquanto a janela está visível; minimizado, pausa as leituras. Não adiciona um servidor, timer, observador de arquivos ou nova gravação ao Tracker.
- Ao fechar o painel, o processo e seus recursos são encerrados. O Tracker (`AEONTracker.exe`) continua funcionando. O diagnóstico existente mede o Tracker, não o painel.
- Mostra Tracker online/offline, jogos identificados, modo de monitoramento, contagem da biblioteca, regras cadastradas, sessões atuais (estado, tempos, origem e nível de identificação) e até 30 sessões encerradas recentes.
- Mudanças de estado são publicadas pelo Tracker nos checkpoints de transição. Os contadores visuais extrapolam em até 15 s entre checkpoints, portanto são estimativas; histórico continua sendo o registro persistido real. Em pausa o foco não é extrapolado, pois não está explícito no snapshot. Estado ausente/desatualizado (>45 s) é sinalizado como offline, e os contadores não avançam.
- O painel mostra o último estado registrado, não faz uma segunda detecção. Para cadastrar jogos desconhecidos, ignorar executáveis e exportar CSV, continue usando o menu da bandeja.
- Atualização: extraia o novo ZIP e execute **Iniciar.cmd**. O instalador trata a versão antiga; não precisa fechar pela bandeja por padrão.

## Atualização e segurança dos dados

- A instalação fixa é %LOCALAPPDATA%\AEON\Programs\Tracker. Histórico, sessões, biblioteca e configurações permanecem em %LOCALAPPDATA%\AEON\Tracker, que nunca é apagada pelo instalador.
- Primeiro compila e executa os autotestes da nova versão. Só então fecha a versão anterior e substitui os arquivos. Um erro de compilação preserva a instalação existente.
- A partir da v0.3.0, o Tracker atende a um evento local de encerramento e salva as sessões antes de sair. Uma sessão aberta pode ser dividida no momento de uma atualização normal; o novo Tracker identifica novamente jogos em execução.
- Versões 0.1.x e 0.2.0 não têm comando de encerramento cooperativo. O instalador aguarda três leituras sem jogos identificados antes de encerrar o processo antigo. Se o estado não estiver disponível por 60 s, solicita encerramento manual, em vez de forçar com dados incertos.
- Só identifica instalações antigas em execução ou registradas na inicialização, verificando hashes dos arquivos-fonte de versões conhecidas. Remove arquivos antigos comprovadamente pertencentes àquelas versões, preservando arquivos modificados ou desconhecidos. Uma pasta não identificada não é apagada; ZIPs baixados não são apagados. Uma extração antiga que não estava rodando nem registrada na inicialização pode continuar no disco.
- A inicialização automática é redirecionada para o novo caminho se já estava habilitada. A partir da v0.3.0 não será necessário manter várias instalações em pastas diferentes.
- Não há serviço de atualização residente, download, alteração de política permanente nem monitoramento adicional. A verificação do sinal de encerramento reutiliza o timer existente do Tracker. O instalador executa apenas quando se abre Iniciar.cmd.
- Não reinstale uma versão antiga usando um ZIP antigo, pois aqueles scripts não conhecem o novo instalador. Use sempre o pacote mais recente.
- Os testes de compilação/painel da v0.2.0 foram aprovados no Windows. A instalação 0.7.2 ainda precisa de validação no Windows real.

## Identificação

- Steam: appmanifest_*.acf e libraryfolders.vdf; pasta instalada + executável em primeiro plano por aproximadamente dois segundos, com filtro de auxiliares. A associação é memorizada e marcada como inferida.
- Epic: metadados locais .item, executável de inicialização quando disponível e não reconhecido como auxiliar, ou pasta + foco.
- GOG: metadados do registro local; executável conhecido ou pasta + foco.
- Jogos independentes: menu **Cadastrar executavel de jogo** ou **Cadastrar jogo em foco (5 segundos)**. Escolha o executável real, não o launcher. Não precisa reabrir pelo AEON.
- Falso positivo: **Ignorar executavel**; o caminho fica na lista local de exclusão. Para voltar a monitorar, cadastre o executável novamente.
- Recarregamento da biblioteca a cada cinco minutos ou pelo menu. Não varre o disco inteiro nem baixa metadados online.
- A identificação por pasta é uma inferência, não uma garantia. Um launcher de nome não previsto, um executável compartilhado ou utilitário dentro da pasta do jogo pode ser confundido. A precisão não foi medida no Windows ainda.

## Opera / Opera GX

- O Tracker agrupa os processos opera.exe (e variantes explícitas do nome)
  em um aplicativo por edição identificável, sem criar sessões de gameplay.
- Opera GX é identificado pelo nome do executável ou diretório Opera GX;
  instalações portáteis com caminhos personalizados podem aparecer como Opera.
- O painel mostra Fechado, Aberto ou Em foco. Aberto significa que pelo menos
  um processo do navegador está em execução, inclusive em segundo plano.
- Usa a mesma lista de processos e o mesmo PID em foco do monitor existente.
  Não cria polling, timer, extensão, leitura de páginas, títulos ou URLs.
- state.json recebe ApplicationsReady (primeira leitura concluída) e a lista aditiva Applications (Id, Name, StartedUtc,
  LastSeenUtc, Focused, Pids). IDs são opera e opera-gx. Ausência da lista em
  snapshots antigos não prova que o navegador estava fechado. Consumidores
  exigem TrackerOnline e checkpoint fresco, como nos jogos.
- events.jsonl recebe application.started, application.closed,
  application.focused, application.unfocused com ApplicationId e ApplicationName.
  Parar o Tracker não gera falso evento de fechamento do navegador.
- O Audio continua sendo um processo separado.
- O usuário confirmou o comportamento do Audio com o Tracker 0.6.0 no Opera GX.

## RetroArch — jogo específico

1. Abra o RetroArch.
2. Nas configurações, encontre **Network Command Interface** (interface de comandos de rede); habilite-a e mantenha a porta padrão 55355. A disponibilidade e a localização variam por versão. Se necessário, consulte https://docs.libretro.com/development/retroarch/network-control-interface/.
3. Não exponha essa porta à rede pública, nem abra uma regra de firewall de entrada para ela. Confirme que o firewall bloqueia acesso externo ao serviço; o Tracker usa apenas 127.0.0.1. Se não quiser habilitar essa interface, use a identificação manual de ROM.
4. Inicie uma ROM e verifique o status do AEON. O adaptador consulta GET_STATUS a cada dois segundos apenas enquanto há uma instância do RetroArch aberta. Ele identifica sistema, nome e CRC32, diferencia conteúdo carregado de menu e reconhece mudanças de ROM na mesma instância.
5. Se usar outra porta, feche o Tracker, altere RetroArchPort em config.json e abra novamente. Não há edição automática do RetroArch.

Suporte simultâneo a múltiplas instâncias do RetroArch não está implementado. CRC32 pode colidir e conteúdo sem CRC usa o nome; revisões e discos diferentes podem receber IDs distintos. Status de pausa depende do que a versão do emulador informa. Falhas da interface são tratadas como perda de identificação após sete segundos, não como garantia de que o jogo terminou.

## Outros emuladores

PCSX2, Dolphin, DuckStation, PPSSPP, RPCS3, Cemu, Ryujinx, yuzu e alguns emuladores comuns têm reconhecimento inicial de processos e tentativa de identificar uma ROM/ISO pelo caminho absoluto existente nos argumentos do processo. Esse método é **provisório**: o argumento é observado uma vez e não muda ao trocar conteúdo na interface. Jogos instalados por pasta (por exemplo alguns títulos do RPCS3), caminhos relativos e ROMs abertas posteriormente pelo menu podem não ser reconhecidos.

Quando não for possível identificar, use **Identificar ROM atual manualmente** (uma instância de emulador aberta) e selecione o arquivo. Em seguida, use **Encerrar identificacao manual / ROM por argumentos** quando voltar ao menu ou trocar de jogo. Também pode selecionar outra ROM. O Tracker não inventa um jogo apenas porque um emulador está aberto. Autoidentificação confiável por logs ou IPC em cada emulador além do RetroArch ficará para versões próprias desses adaptadores.

## Registro local

Pasta: %LOCALAPPDATA%\AEON\Tracker

- config.json — regras manuais, executáveis memorizados, exclusões, porta RetroArch, limite de inatividade.
- library.json — metadados da biblioteca instalada (Steam, Epic, GOG).
- state.json — estado recente do monitor; contém lista de sessões atuais, atualizada nas transições e a cada 15 segundos. Campo TrackerOnline e carimbo UpdatedUtc permitem que consumidores ignorem estado desatualizado.
- events.jsonl — eventos locais, um JSON por linha.
- sessions.jsonl — sessões concluídas, uma por linha.
- Menu **Exportar historico CSV** — exporta sessões encerradas e atuais; abre em planilha.

Tempo aberto, tempo em primeiro plano e atividade estimada são separados. Atividade estimada exige primeiro plano e ausência de inatividade de teclado/mouse (padrão 300 s), e não é prova de atividade real; controles, cutscenes, vídeos e jogos em segundo plano são limitações. Pausa RetroArch é excluída do tempo estimado. O contador começa na detecção, não retroage a antes do AEON iniciar. Sessões são encerradas após três segundos sem evidência do processo/ROM, para evitar fragmentação. A duração não soma a espera de encerramento. Uma interrupção do Tracker recupera o último checkpoint como sessão parcial, sem inventar horas não observadas. Se houver sono/suspensão longa, não são somados os intervalos maiores que 10 s entre observações.

## Integração local (AEON Audio, EVE, Backup)

Nenhum servidor é exposto, nem é necessário um serviço de banco separado. Os módulos futuros podem observar state.json com FileSystemWatcher (reabrir o caminho quando substituído; usar FileShare.ReadWrite | FileShare.Delete no Windows) ou ler events.jsonl incrementalmente. Use o EventId para deduplicação e SessionId para relacionar eventos. AEON Audio é distribuído separadamente; a partir de 0.6.0, registra-se como módulo sob demanda.

Events: tracker.started, tracker.stopped, game.started, game.closed, game.focused, game.unfocused, game.idle, game.resumed, game.state. Todos incluem Schema, EventId, Event, Utc e, quando aplicável, SessionId, GameId, Name, State, Source, Confidence e Reason. Fechamento por tracker_stopped/tracker_interrupted significa que a observação terminou, não que o jogo foi necessariamente fechado. Consumidores devem usar estado mais recente como autoridade e falhar em modo seguro se UpdatedUtc estiver há mais de 45s sem atualização ou TrackerOnline for false. Para áudio, considere active/background/idle/paused/ending como sessões ainda observadas e libere ao desaparecerem do snapshot.

JSON/JSONL foi escolhido para não introduzir dependência de SQLite nem rede nesta primeira versão. Dados são locais; inclua a pasta nos seus backups. Não armazenamos teclas, conteúdo de janelas nem memória dos jogos. Identificadores e caminhos locais são guardados.

## Validação e limites

- Código C# que utiliza WMI ProcessStartTrace/StopTrace (sem polling WMI), SetWinEventHook, snapshot Toolhelp com cache de executáveis e fallback a cada dois segundos se WMI falhar. Reconciliação aproximadamente a cada 25 s no modo por eventos. Leituras de argumentos apenas para novos processos emuladores.
- UI nativa WinForms, apenas ícone de bandeja em repouso. Não há driver, injeção, leitura de memória, chamadas web externas nem telemetria.
- Não há garantia de compatibilidade com todo anticheat, processo protegido, jogo de navegador, Microsoft Store ou jogo em streaming.
- O consumo da nova versão ainda precisa ser medido no PC de destino.
- **Testar.cmd** executa testes determinísticos de parser, identificação de diretório, RetroArch, transições, tempos, interrupção e persistência. A versão 0.1.2 passou os autotestes no Windows do usuário. A versão 0.2.0 acrescenta autotestes de frescor do snapshot, limites da extrapolação, duração e tradução do estado. Valide o registro de sessões no seu Windows.
- Teste real: abra um jogo Steam, troque de foco, feche-o, exporte o CSV; abra RetroArch sem ROM (não deve contar), abra ROM A, troque para ROM B, feche o conteúdo. Teste jogo aberto antes do Tracker e dois jogos simultâneos. Teste a opção de ignorar um auxiliar.
- Execute **Diagnostico.cmd** para uma amostra de 15 s de CPU normalizada, working set e memória privada do processo. Meça também no Gerenciador de Tarefas o processo AEONTracker, em repouso por cinco minutos e durante troca de jogos. WMI também pode usar o processo de serviço do Windows, portanto compare a carga total. Se houver erro de compilação ou teste, envie o texto. Se detectar um jogo incorretamente, informe nome, executável e o tipo de integração.

## Desinstalação

Desmarque Iniciar com o Windows, escolha Sair e feche o painel. Exclua a pasta %LOCALAPPDATA%\AEON\Programs\Tracker. Excluir %LOCALAPPDATA%\AEON\Tracker é opcional e apaga seu histórico e configurações.

## AEON Library 0.1.0

O Tracker ativa uma sincronização independente em intervalos de dez minutos quando não há jogos detectados. Se um jogo abrir, solicita a interrupção da sincronização automática. Nenhum download ou consulta da API acontece no processo Tracker. O Launcher e a Library continuam opcionais e separados.


## Conquistas durante o jogo

Com Tracker 0.8.1, Launcher 0.2.6 e Library 0.1.2, pressione Select + L3 no mesmo controle enquanto um jogo detectado estiver em primeiro plano. O painel abre diretamente nas conquistas desse jogo, sem abrir a biblioteca nem perguntar se deseja sair. Pressione a combinação novamente, B, Esc ou Voltar ao jogo para fechar o painel. A abertura padrão do Launcher continua configurável (um toque em Select/L3 é reconhecido na soltura ou após 250 ms para dar espaço à combinação).
O painel é externo, sob demanda, sem injeção no processo do jogo. Em fullscreen exclusivo o Windows pode alternar/minimizar o jogo; prefira janela sem bordas. Ao sair do painel, o foco retorna ao jogo quando a sessão original continua disponível. Se o jogo encerrar, a sessão mudar ou você alternar para outra janela, o painel é dispensado. Conquistas são fornecidas pela Library para jogos Steam. Como o painel tem foco próprio, o tempo em primeiro plano contabilizado pelo Tracker e a política de foco do Audio continuam seguindo a janela realmente ativa.

## AEON Overlay 0.1.0
Instale o módulo separado. Durante um jogo detectado, Select + Start (ou Ctrl + Alt + O, se disponível) abre o painel compacto. O Tracker reutiliza a consulta de controle existente, valida a sessão, inicia o Overlay sob demanda e recebe somente ações explícitas: voltar, abrir conquistas ou fechar o jogo mediante confirmação. Select + L3 permanece sendo o atalho direto de conquistas. O Overlay funciona sem Launcher para tempo de sessão e encerramento; conquistas e retorno à biblioteca dependem do Launcher instalado.

## Correção de foco durante o jogo
Overlay 0.1.1 + Tracker 0.8.3 + Launcher 0.2.10 abrem os painéis de acesso rápido e conquistas sem ativar sua janela. Nenhuma alteração de resolução ou restauração da janela do jogo é feita ao fechar esses painéis. A janela principal e confirmação de saída normal do Launcher não mudaram. Abertura é recusada quando o Windows informa fullscreen exclusivo Direct3D. Use janela sem bordas; os comandos de controle e teclado podem também chegar ao jogo, pois não há bloqueio de entrada.

## Remoção da compatibilidade sem bordas (0.8.5)

- Remove integralmente o recurso experimental de conversão de janelas do Tracker 0.8.4, incluindo o menu de configuração, verificações por jogo, mudança de estilos e redimensionamento.
- O arquivo antigo display-profiles.json, se existir, é mantido apenas como dado do usuário; não é mais lido nem utilizado. Ao atualizar, o Tracker 0.8.4 recebe o sinal de encerramento normal e tenta restaurar as janelas que converteu. Caso uma janela não volte ao normal, reabra o jogo.
- Nenhuma alteração nos atalhos, detecção, registro de sessões, Launcher, Library, Audio ou Overlay externo.

## AEON Vault (0.8.6)

Quando uma sessão de jogo termina naturalmente, e após a gravação do estado, envia um pedido opcional ao Vault instalado. Não faz cópias, hashes, buscas de saves nem deixa um processo Vault residente. Não aciona no encerramento do Tracker. Uma operação Vault impede iniciar um jogo pelo Launcher até liberar a transação.

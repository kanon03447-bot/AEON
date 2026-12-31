# AEON Library 0.1.3 · Windows x64

Catálogo Steam independente, cache de mídia e metadados para outros módulos AEON. Instale com Iniciar.cmd. Abra com Abrir.cmd. A versão anterior reconhecida é substituída automaticamente e os dados são preservados. Remover.cmd remove apenas o programa.

## Configuração

- Jogos instalados são identificados pelos manifestos Steam de todas as pastas de biblioteca conhecidas, sem chave. 
- Para importar a biblioteca da conta, informe SteamID64 (o último usuário local é sugerido) e sua chave pessoal Steam Web API, obtida em https://steamcommunity.com/dev/apikey. A Steam deve permitir que a chave consulte os detalhes de jogos da conta. A chave é criptografada pelo Windows para seu usuário (DPAPI), enviada somente à API oficial Steam e nunca colocada no catálogo. Não compartilhe a chave.
- Clique em Sincronizar agora. A primeira consulta pode levar alguns minutos. Instalações e remoções são reconciliadas; jogos previamente vistos ficam no catálogo. Contas privadas, erros e respostas vazias preservam o último catálogo conhecido. Jogos gratuitos não jogados, empréstimos, DLCs e títulos excluídos da resposta oficial podem não aparecer.
- O Tracker 0.8.0 inicia uma sincronização sob demanda em intervalos de dez minutos quando não há jogos detectados. Se um jogo abrir durante sincronização automática, o Tracker solicita a interrupção. Sincronizações manuais continuam sob seu controle. Não há serviço permanente. A consulta de conta automática usa intervalo mínimo de seis horas após uma resposta válida. O cache de metadados usa tentativa diária e validade de 30 dias. Sincronização manual permite novas tentativas.
- Somente instalados recebem novos metadados: descrição, gêneros, tags quando presentes na página, desenvolvedores, editoras, categorias, data, Metacritic, capa, wallpaper, cabeçalho, até quatro capturas e um trailer direto de até 80 MiB. Downloads são sequenciais, limitados a aproximadamente 2 MiB/s; nem todos os jogos têm todos os dados. Não baixa trailers por streaming/HLS. Desmarque Baixar trailers para evitar futuros downloads. Mídia já baixada permanece após desinstalar o jogo e o módulo. O cache pode ocupar espaço em disco.
- A Steam usa interfaces de loja que podem mudar ou exigir verificação de idade. A Library mantém o que já conseguiu obter e faz novas tentativas depois. Nenhum arquivo executável é baixado.

## Integração

Mantenha Tracker 0.8.0 e atualize o Launcher para 0.2.5. O Início do Launcher mostra instalados; Biblioteca e Favoritos incluem jogos não instalados. O Launcher usa a capa, fundo, título e detalhes locais. A ou Enter abre o jogo ou a instalação na Steam. Abra **Detalhes** com ↓ ou I. Trailers e capturas abrem no aplicativo padrão do Windows sob demanda, não em reprodução automática. Feche e reabra o Launcher para ler a sincronização mais recente.

Dados: %LOCALAPPDATA%\AEON\Library\catalog.json, settings.json e media\<appid>\. É um contrato JSON versionado independente do Tracker e Launcher.

Este pacote contém fontes C# 5 e compila localmente no .NET Framework 4.8. Os autotestes verificam o merge e a persistência, metadados, tags e caminhos. A API real com sua conta deve ser validada no Windows.


## Wallpapers (0.1.1)

A Library procura primeiro a arte original de fundo da página da Steam (background_raw / page_bg_raw), em proporção próxima a 16:9. Valida a largura (mínimo 1280 px) e a altura (mínimo 720 px) do arquivo decodificado, não apenas seu nome ou URL. Se a loja não oferecer arte adequada, seleciona a captura oficial de maior resolução dentre as mídias já salvas; ao faltar captura adequada, tenta baixar as imagens originais do jogo. Não amplia imagens artificialmente nem duplica capturas. Arte dedicada recebe wallpaper.jpg; o catálogo registra a referência, origem e resolução real. O arquivo original permanece no cache, separado de capas e banners. A coluna Wallpaper mostra a origem e a resolução.

Após atualizar, clique em **Sincronizar agora**: jogos instalados do catálogo antigo recebem a migração ainda que os metadados estejam recentes. Não é necessário apagar o cache, baixar novamente trailers, trocar a chave ou reinstalar o Tracker. É normal que alguns jogos ofereçam apenas capturas ou nenhuma imagem adequada; o Launcher usa a arte local padrão quando não há wallpaper, e permite escolher um fundo manual. A Library mantém a integração Steam-only e não pesquisa sites de wallpapers de terceiros. O fallback de captura pode ser substituído por arte oficial em nova sincronização manual ou após 30 dias; ausência de arte e captura é reavaliada diariamente. Downloads existentes e jogos não instalados permanecem preservados.


## Conquistas (0.1.2)

A Library usa a sua mesma chave Steam Web API já configurada para consultar as definições das conquistas (nomes, descrições, ocultas, ícones), o estado e data de desbloqueio da conta indicada e os percentuais globais. As definições são solicitadas em português brasileiro; a tradução e as descrições que a Steam disponibiliza dependem do jogo. Não altera nem desbloqueia conquistas. O Launcher não recebe a chave.

**Configure SteamID64 e chave Steam na Library** e clique em Sincronizar agora. O Tracker existente mantém a sincronização automática em repouso para jogos instalados. O Launcher também pode consultar sob demanda jogos Steam selecionados (incluindo jogos da conta não instalados). As conquistas ficam em media/<appid>/achievements.json e os ícones em ach_*.jpg; o catálogo principal não carrega essa lista. O download é incremental, com cache e limite de ícones por lote. As definições e percentuais são reutilizados, o progresso é consultado novamente ao abrir o painel ou usar Atualizar. Perfis/detalhes privados, falta de permissão e respostas incompletas podem impedir os dados pessoais; o último estado verificado é preservado quando a chamada falha e um estado não retornado não vira "bloqueado". Ao mudar a conta Steam, o progresso anterior não é atribuído à nova conta.

O modo --achievements é um trabalhador sob demanda do Launcher, independente da janela Library e sincronizado por jogo. É cancelado ao sair da tela ou do Launcher e não vira um serviço permanente. Os ícones de conquistas não desbloqueadas são apresentados dessaturados. Desde 0.1.3, a Library preenche descrições ausentes usando o cache local de definições da Steam (somente leitura) ou a consulta complementar IPlayerService/GetGameAchievements. Prefere português brasileiro, com fallback em inglês. Corrige caches antigos sem apagar dados pessoais; consultas remotas complementares são limitadas por jogo. As descrições que nenhuma fonte disponibiliza continuam identificadas como indisponíveis.

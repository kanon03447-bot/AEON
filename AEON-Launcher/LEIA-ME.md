# AEON Launcher 0.2.11 · Windows x64

O Launcher é um módulo opcional com instalação, versão e atualizador próprios. O Tracker executa os jogos, acompanha o foco e gerencia o controle. A interface só roda quando chamada. O Launcher pode ser instalado antes do Tracker, mas para abrir requer o Tracker 0.7.2 ou compatível com o protocolo 1.

## Comece aqui

1. Use o Tracker 0.8.1 para todos os recursos atuais. Se já estiver instalado, não precisa atualizá-lo. O Tracker 0.7.1 usa o fluxo anterior. A atualização remove a cópia embutida da versão 0.7.0 e mantém as preferências. Conserve o Audio 0.6.0 se já estiver instalado.
2. Extraia este ZIP em outra pasta. Execute **Iniciar.cmd** para instalar ou atualizar apenas o Launcher. O instalador compila, testa e instala em %LOCALAPPDATA%\AEON\Programs\Launcher. Se o Tracker compatível estiver instalado, a biblioteca abre automaticamente.
3. Use **Abrir.cmd**, o menu do Tracker, **Ctrl + Alt + L** ou mantenha **Voltar / Select** pressionado por 0,7 s. O atalho de teclado fica indisponível se outro programa o tiver registrado. Para iniciar o Tracker com o Windows, marque a opção na bandeja.
4. Para desinstalar apenas o Launcher, execute **Remover.cmd** da pasta extraída. A remoção preserva o Tracker, o Audio, os favoritos, os vínculos e as configurações. Não apague a pasta de dados se pretende reinstalar.
5. Abra **Ajustes** com Menu / Start, F2 ou a engrenagem. Selecione **Botão do Launcher** com A ou Enter, solte os botões e pressione o desejado. Para desativar ou escolher sem capturar, use esquerda/direita nessa linha. Em **Tempo de pressão**, escolha toque, 0,4 s, 0,7 s ou 1,2 s. Os ajustes são gravados no perfil do usuário.
6. Feche com B ou Esc. Com o Tracker 0.7.2, a interface aguarda uma janela visível e estável do jogo antes de sair da memória. Durante a espera, B ou Esc volta à biblioteca. O jogo ainda pode abrir. Ao sair dele, o Tracker reabre a biblioteca após cerca de três segundos de ausência confirmada e tenta selecionar o mesmo jogo. O atraso protege contra trocas curtas de processo.

## Navegação

| Ação | Controle | Teclado |
| --- | --- | --- |
| Selecionar jogo ou opção | Direcional ou analógico esquerdo | Setas |
| Início, Biblioteca e Favoritos | LB ou RB | Q ou E |
| Avançar ou voltar por página | LT ou RT | Page Down ou Page Up |
| Jogar, voltar ao jogo ou confirmar | A | Enter |
| Voltar, cancelar ou fechar o Launcher | B | Esc |
| Favoritar | X | F |
| Imagens e executável | Y | O |
| Ajustes | Menu / Start | F2 |

Use o mouse para selecionar uma capa e clique novamente na capa selecionada para abrir o jogo ou a instalação. A roda navega circularmente pelas capas. Use as setas para cima para trocar a aba e para baixo para abrir os detalhes do jogo.

O controle é consultado via XInput, em até quatro posições. Na ausência de dispositivos XInput, o programa também tenta ler controles genéricos pelo WinMM. O mapeamento do controle genérico depende do driver. Se os nomes dos botões não corresponderem ao controle físico, use a captura ou o teclado. O botão central Guide / PS não faz parte da lista. O Tracker não bloqueia a entrada para o jogo ou outros programas. Evite um botão já usado para uma ação importante. Os seletores de arquivo são os do Windows e podem exigir teclado ou mouse.

## Biblioteca local

- O Tracker detecta as instalações Steam, Epic e GOG que já reconhecia, além de jogos cadastrados. Ao iniciar pela Steam, o Launcher pede a abertura pelo ID do jogo. Uma loja pode exigir o próprio cliente, login ou licença. Para Epic e GOG a versão inicial usa o executável identificado. Se necessário, use **Y → Escolher executável** para vincular o arquivo do jogo. Escolha apenas programas e núcleos confiáveis.
- Use **Ajustes → Adicionar jogo do PC** para escolher um executável. Em **Adicionar ROMs**, escolha o emulador e depois um lote de arquivos. Para RetroArch, selecione a DLL do núcleo antes das ROMs. Repita por núcleo. Outros emuladores precisam aceitar o arquivo na linha de comando. As opções de remoção do Launcher removem o vínculo manual, preservando os arquivos e o histórico.
- As capas e os fundos usam o cache local da Steam quando disponível. Os demais usam imagens originais do AEON. **Y → Escolher capa / fundo** vincula um arquivo local. Não mova a imagem após escolher. **Restaurar imagens** remove os vínculos de capa e fundo. O Launcher não baixa mídia por conta própria: a AEON Library sincroniza e armazena capas e fundos.
- O tempo é a soma do primeiro plano registrado pelo Tracker. As sessões da ROM iniciada diretamente pelo Launcher ficam associadas ao caminho da ROM. Uma sessão detectada separadamente por CRC no RetroArch pode ter outro identificador. Se instalar jogos com a interface aberta, atualize a biblioteca pelo menu do Tracker e reabra o Launcher.
- As preferências, os favoritos e os caminhos ficam em %LOCALAPPDATA%\AEON\Launcher\settings.json. O Tracker e o Launcher trocam pedidos temporários identificados por janela e tentativa. O Launcher não executa os jogos por conta própria.

## Saída e retorno

- Com um jogo reconhecido em primeiro plano, use o atalho configurado ou Ctrl + Alt + L. A tela de confirmação começa em **Continuar jogando**. Solte o botão de atalho, escolha a opção com as setas e pressione A. B ou Esc cancela. Desde 0.2.7, a confirmação recebida pelo painel não é bloqueada por uma segunda consulta à janela em primeiro plano; o Tracker ainda valida a sessão antes de fechar.
- Se escolher **Sair do jogo**, o Tracker verifica a identidade da janela, o processo, a data de criação e a sessão antes de enviar o pedido normal de fechamento do Windows. Se o jogo pedir confirmação interna, responda ali. O Tracker não salva o progresso. Em um emulador, confirmar solicita o fechamento da janela do emulador.
- Se o jogo não fechar, use o atalho de novo com o mesmo jogo em foco entre 4 e 90 segundos depois do pedido. **Forçar encerramento** exige uma nova confirmação e pode perder progresso não salvo. O Tracker só encerra o processo verificado nessa sessão. B ou Esc cancela. Prefira o menu do jogo quando possível.
- O retorno automático vale para um jogo iniciado aqui, inclusive ao sair pelo menu do próprio jogo. Se a Steam abrir um jogo por fora, o fechamento normal não chama o Launcher. Pedir explicitamente a saída com o atalho e confirmar também solicita o retorno para jogos externos reconhecidos.
- O Tracker precisa continuar rodando. A associação de retorno fica em memória durante essa execução. Se não conseguir confirmar o início em dois minutos, a biblioteca continua aberta e exibe um aviso. A confirmação usa duas observações consecutivas da mesma janela. Uma tela inicial longa pode ser confundida com a janela principal. Não há verificação de carregamento do menu ou da partida. Processos protegidos, inicializadores intermediários e jogos executados como administrador podem limitar a identificação e o foco automático. O Windows pode manter um jogo em tela cheia exclusiva na frente. Nesse caso use Alt+Tab ou janela sem bordas.
- Alternar janelas mantém a sessão. Um outro jogo em foco adia a volta. No RetroArch, com a interface de rede habilitada, um estado confirmado de conteúdo encerrado após a ROM ter sido vista também permite retornar deixando o emulador aberto. Sem essa informação, o Tracker espera o processo terminar.

## Recursos e teste rápido

O Tracker já precisava monitorar jogos e segue responsável pelos processos. Ele consulta o atalho com intervalo nominal de 44 ms quando há controle conectado e reduz as consultas sem dispositivo. O Launcher carrega imagens em uma única thread auxiliar, limita o cache a 32 capas e redesenha em mudanças, transições ou virada de minuto. As animações são opcionais. A memória e o desempenho reais variam com a resolução e com o computador.

1. Feche a biblioteca, solte o controle, mantenha Voltar por 0,7 s e confira se ela abre uma vez. Mude o botão em Ajustes e repita.
2. Inicie um jogo. Confira se a biblioteca permanece aberta durante a espera e se AEONLauncher.exe sai quando a janela do jogo aparece. Alterne janelas. A biblioteca não deve reabrir no Alt+Tab.
3. No jogo, use o atalho e cancele. Depois salve e teste a confirmação de saída. Confira a volta à mesma capa.
4. Repita saindo pelo menu do jogo sem usar o atalho. Abra um jogo por fora e feche normalmente para conferir que não há retorno indevido.
5. Com Opera GX aberto, confirme a pausa da música no jogo e a retomada na biblioteca. A extensão e o Audio 0.6.0 permanecem os mesmos.

O pacote contém os fontes. O Launcher foi compilado em modo C# 5 com as referências da Microsoft para .NET Framework 4.8. Os autotestes foram executados com Mono, com controles simulados e renderização em memória. O instalador os executa de novo no Windows antes da troca. Não houve medição em um Windows com controle físico, jogo real ou monitor em tela cheia exclusiva.


## AEON Library 0.1.2

Instale a Library separadamente para obter o catálogo Steam completo e metadados locais. Início mostra os instalados; Biblioteca e Favoritos incluem os não instalados. Abrir a instalação diretamente com A ou Enter requer Tracker 0.8.0. Use Y → Detalhes do jogo ou I para descrição, tags e mídia local. Trailers e capturas abrem sob demanda no aplicativo padrão do Windows. Reabra o Launcher após sincronizar.

## Interface 0.2.5

Todas as abas usam uma fileira horizontal circular com foco central, capas de proporção 2:3 e apenas 5 unidades de espaçamento a cada 900 px de altura: passe do último ao primeiro jogo ou do primeiro ao último nos dois sentidos. Somente as capas próximas são desenhadas e carregadas no cache. As capas de títulos não instalados ficam esmaecidas. A ou Enter executa a ação para o jogo selecionado; o Tracker abre o jogo ou envia o pedido de instalação à Steam. Não há botão extra na tela inicial. Clique em uma capa para selecionar e novamente para confirmar.

| Entrada | Ação |
| --- | --- |
| Direcional esquerda/direita ou setas | Selecionar jogo |
| LB/RB ou Q/E | Trocar aba |
| A ou Enter | Iniciar ou abrir instalação na Steam |
| X ou F | Alternar favorito |
| ↓ ou I | Detalhes do jogo e mídia |
| Y ou O | Opções do jogo |
| Menu ou F2 | Ajustes |
| LT/RT ou Page Up/Page Down | Avançar vários jogos |
| B ou Esc | Voltar ao Início ou fechar |

O menu e as ações estão disponíveis pelo controle e teclado mesmo sem as legendas permanentes. O Tracker 0.8.0, Library 0.1.2 e Audio atuais continuam compatíveis.

Capas e fundos preservam a proporção original. Imagens panorâmicas se encaixam na tela sem perder as laterais, com bordas suavizadas sobre o fundo escuro. Imagens menores não são ampliadas arbitrariamente. O cache de miniaturas é dimensionado pela resolução da tela, com limite de 32 capas. As imagens já sincronizadas pela Library podem ser reaproveitadas sem novo download.

Na 0.2.4, o fundo prioriza o wallpaper selecionado pela Library 0.1.2, mantendo seu arquivo e resolução originais. Catálogos anteriores podem usar capturas adequadas já baixadas; banners panorâmicos ou pequenos não são mais considerados fundos. Se faltar arte, o fundo original do AEON é mostrado. A imagem manual escolhida em Y continua com prioridade.


## Conquistas (0.2.5)

- A descrição e as tags já sincronizadas aparecem discretamente no canto inferior esquerdo, sem alterar a fileira de capas. ↓ ou I abre os detalhes maiores; clique no bloco de metadados para acessá-los com o mouse.
- **Select + L3** (pressione os dois no mesmo controle) abre ou fecha a página de conquistas do jogo atual. Solte ambos para repetir. R3 não faz parte do atalho. No teclado, use G. No mouse, abra Detalhes do jogo → Conquistas.
- Na página: direcional/analógico e setas navegam, LB/RB ou Q/E alternam filtros, LT/RT ou Page Up/Page Down avançam a lista, X ou F alterna ordem por progresso, raridade e A–Z, A ou Enter revela a conquista secreta selecionada, Y ou O solicita atualização, B ou Esc retorna. Clique nos filtros, linhas, ordem, Atualizar e Voltar; a roda do mouse navega.
- O painel mostra descrição, ícone, estado, data de desbloqueio e percentual global quando disponíveis. Se a conta for privada ou faltar a chave Steam, não inventa progresso. A aba Ocultas mostra os títulos e descrições disponíveis sem revelar uma por uma. Nos demais filtros, os spoilers continuam ocultos inicialmente. A ou Enter alterna a ocultação por conquista. Atualize a Library para 0.1.3 para recuperar descrições anteriormente ausentes.
- Instale a Library 0.1.2 junto do Launcher 0.2.5. A chave de API continua apenas na Library. O Launcher abre o cache sob demanda e inicia a consulta apenas ao abrir/atualizar o painel. Não fica baixando mídia em segundo plano depois de sair da tela. Os demais módulos permanecem compatíveis.


## Conquistas durante o jogo

Com Tracker 0.8.1, Launcher 0.2.6 e Library 0.1.2, pressione Select + L3 no mesmo controle enquanto um jogo detectado estiver em primeiro plano. O painel abre diretamente nas conquistas desse jogo, sem abrir a biblioteca nem perguntar se deseja sair. Pressione a combinação novamente, B, Esc ou Voltar ao jogo para fechar o painel. A abertura padrão do Launcher continua configurável (um toque em Select/L3 é reconhecido na soltura ou após 250 ms para dar espaço à combinação).
O painel é externo, sob demanda, sem injeção no processo do jogo. Em fullscreen exclusivo o Windows pode alternar/minimizar o jogo; prefira janela sem bordas. Ao sair do painel, o foco retorna ao jogo quando a sessão original continua disponível. Se o jogo encerrar, a sessão mudar ou você alternar para outra janela, o painel é dispensado. Conquistas são fornecidas pela Library para jogos Steam. Como o painel tem foco próprio, o tempo em primeiro plano contabilizado pelo Tracker e a política de foco do Audio continuam seguindo a janela realmente ativa.

## AEON Overlay
Com o Overlay 0.1.0 e Tracker 0.8.2, abrir Conquistas a partir do Overlay e pressionar B/Esc/Voltar ao Overlay retorna ao painel compacto; Select + L3 diretamente no jogo continua abrindo as conquistas e retornando ao jogo.

## Correção de foco durante o jogo
Overlay 0.1.1 + Tracker 0.8.3 + Launcher 0.2.10 abrem os painéis de acesso rápido e conquistas sem ativar sua janela. Nenhuma alteração de resolução ou restauração da janela do jogo é feita ao fechar esses painéis. A janela principal e confirmação de saída normal do Launcher não mudaram. Abertura é recusada quando o Windows informa fullscreen exclusivo Direct3D. Use janela sem bordas; os comandos de controle e teclado podem também chegar ao jogo, pois não há bloqueio de entrada.

## AEON Vault

Na seleção de um jogo, abra os detalhes (seta para baixo) e escolha Perfis de save. O Vault é um processo separado e recebe o jogo selecionado. Feche o Vault para retornar ao Launcher. As operações de save não são executadas dentro do Launcher.

## 0.2.12
Perfis de save dentro do Launcher: selecione jogo, pressione para baixo e escolha Perfis de save. Navegue entre perfis, histórico e ações com esquerda/direita; A confirma a seleção, B volta. Backup, criação de cópia e troca usam o Vault 0.1.1; alterações exigem confirmação. Histórico adicional está disponível no Vault avançado. O Vault permanece módulo independente.

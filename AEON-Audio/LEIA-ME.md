# AEON Audio 0.6.0 — ativação sob demanda

Módulo independente do AEON Tracker. Abre exclusivamente uma aba gerenciada
pela própria extensão quando um jogo reconhecido ocupa o primeiro plano;
fecha a aba ao sair do jogo, inclusive Alt+Tab; reabre ao retornar.
Não modifica o Tracker, nem silencia o restante do áudio do navegador.

## Novidade: ciclo de vida gerenciado

O Tracker 0.6.0 inicia AEONAudio.exe quando Opera ou Opera GX aparece na
detecção de aplicativos e solicita o encerramento quando o último processo
do navegador termina. Se o Tracker sair ou cair, o Audio gerenciado também
encerra. Não é necessário iniciar o Audio manualmente ou com o Windows.
O áudio, o foco do jogo e a seleção/restauração de abas não foram alterados.
A configuração de pausa da bandeja agora persiste em %LOCALAPPDATA%\AEON\Audio.
A extensão mantém exatamente os arquivos e a versão de compatibilidade
0.5.0; o executável e a bandeja mostram 0.6.0. Se a extensão já estiver
instalada da pasta fixa, não é preciso recarregá-la.

## Instalação

1. Atualize o Tracker para 0.6.0. Extraia Audio 0.6.0 e execute Iniciar.cmd. Ele compila e testa antes de
   encerrar as versões antigas identificadas; instala em
   %LOCALAPPDATA%\AEON\Programs\Audio. A entrada de inicialização automática antiga é removida. Não apaga pastas antigas de extração.
2. Mantenha AEON Tracker 0.6.0 aberto. Abra o Opera. O ícone da bandeja
   deve dizer AEON Audio 0.6.0. Feche o Opera e confira que AEONAudio.exe desaparece do Gerenciador de Tarefas. Se uma versão antiga não for reconhecida,
   encerre-a manualmente pela bandeja e execute Iniciar.cmd de novo.
3. No Opera GX, abra opera://extensions. Se já estiver instalada da pasta fixa,
   não precisa fazer nada. Caso contrário, remova a cópia antiga,
   ative o modo de desenvolvedor e carregue sem compactação a pasta fixa
   %LOCALAPPDATA%\AEON\Programs\Audio\extension. Feche a antiga página
   localhost do v0.1. O popup deve mostrar Conectado · WebSocket (ou HTTP
   local) · v0.5.0. Nenhuma página precisa ficar aberta.
4. Nas configurações de Música de fundo do GX, habilite a pausa automática
   quando uma página toca áudio. Não silencie a aba gerenciada.
5. O ícone da extensão mostra o estado do módulo. Clique nele e faça
   Testar 10 segundos quando não estiver jogando. Verifique se o GX pausa
   e retoma a música. O sinal padrão é ruído aproximadamente -60 dBFS RMS;
   teste Silêncio digital ou a menor intensidade que funcione.
6. Abra um jogo já identificado pelo Tracker. A aba deve ser criada
   como aba selecionada dentro do Opera, sem ativar a janela do navegador. Alt+Tab: fecha e restaura a aba anterior. Volte ao jogo: reabre.
   Fechar o jogo ou desligar um módulo também encerra a aba.

Evite suspender a aba criada pela extensão durante o jogo. Não é mais
necessário manter uma aba fixada permanentemente. A pasta fixa permite atualizar a extensão no mesmo local no futuro (recarregando-a em opera://extensions).

## Configuração / RAM

O popup mostra a versão do módulo, o transporte e mensagens de erro de conexão. Permite habilitar/desabilitar, ajustar o sinal, testar
e consultar RAM residente (working set) e memória privada do AEONAudio.exe.
Esses valores são amostrados a cada 5 segundos. O menu Consumo de RAM ou
duplo clique na bandeja mede diretamente. A memória de extensão e aba
pertence ao Opera: consulte o gerenciador de tarefas do navegador
(geralmente Shift+Esc) para avaliar o custo total da automação.

## Como funciona e privacidade

- O módulo lê apenas o state.json do Tracker, incluindo PIDs conhecidos,
  e consulta o PID da janela em foco do Windows. Não cria uma varredura
  adicional de processos. Observa mudanças de arquivo com fallback de 3s;
  verifica foco a cada segundo como segurança. Jogos em segundo plano não
  ativam o sinal.
- WebSocket local em 127.0.0.1:48271, com protocolo e origem de extensão verificados. Se indisponível, consulta HTTP local de estado agregado com cabeçalho específico; não concede CORS a sites comuns.
  Não envia dados pela internet; só expõe estado agregado e RAM do módulo.
- A extensão usa Manifest V3, WebSocket e armazenamento local, sem scripts
  injetados em sites. A permissão tabs permite verificar o URL dos IDs de
  suas próprias abas antes de removê-las; o código nunca enumera nem lê
  abas comuns, e não solicita histórico. Seleciona apenas a aba do AEON na janela do Opera: não chama a API de foco da janela. Ao fechar, restaura a aba anterior se ela ainda existir e a aba do AEON ainda estiver selecionada.
- Se o usuário navegar a aba gerenciada para outro site, ela deixa de ser
  gerenciada; nunca é fechada pelo AEON. Nenhuma aba comum é tocada.
- Caso o módulo caia, o socket e o watchdog param o sinal e a extensão
  tenta fechar sua aba. Tracker offline/stale também desativa a automação.
- A extensão e o executável precisam estar ativos. O executável tem
  inicialização sob demanda pelo Tracker. Não há serviço de sistema.
- O sinal é ruído gerado localmente, não música nem gravação. Silêncio
  digital pode ser ignorado pelo GX; o sinal baixo pode ser perceptível.

## Validação e limites

O teste do executável verifica a política de foco, Alt+Tab, múltiplos jogos,
desativação manual e Tracker offline/desatualizado. Testes de JavaScript
simulam a gestão de abas. O comportamento da versão 0.5.0 foi confirmado pelo usuário no Opera GX. A gestão de processos da versão 0.6.0 ainda necessita validação real no Windows. O navegador pode bloquear autoplay de uma aba nova. Nesse caso,
a extensão mostra alerta (!); não há garantia de que um clique anterior
autorize automaticamente cada nova aba. Teste no seu GX antes de depender
da automação. Não desative proteções gerais do navegador para corrigir isso.

## Reprodução automática e diagnóstico (v0.4.0+)

A abertura/fechamento da aba e a política de foco não foram alterados.
O reprodutor agora diferencia play() solicitado, reprodução efetivamente
confirmada e rejeição do navegador (por exemplo NotAllowedError).
O popup conserva o resultado do último ciclo de jogo, inclusive se o
navegador marcou a aba como audível, após você retornar ao Opera.

Em modo Automática, uma aba que falhar ou não confirmar reprodução em três
segundos aciona o reprodutor offscreen (documento oculto da extensão).
Ele só existe durante a supressão e é fechado na saída do jogo. Essa
alternativa depende da API offscreen no Opera GX e de o GX reconhecer o
áudio de um documento oculto. Não é garantido que o GX reaja a esse áudio.
Aba e Oculta permitem escolher o método explicitamente. Os dois testes
são separados; o oculto não abre aba visível durante o teste.

Execute Iniciar.cmd para substituir a instalação antiga. Se a extensão
já estiver carregada da pasta fixa, apenas clique em recarregar em
opera://extensions; não é necessário removê-la ou instalar outra cópia.
O novo pacote inclui permissão offscreen. Em atualizações futuras a
extensão tentará recarregar uma vez quando detectar uma versão diferente.

Teste com jogo em foco, volte ao navegador e leia "Último ciclo no jogo".
Se o som ainda não pausar, esse resultado indica se o navegador bloqueou
o autoplay, se a reprodução foi confirmada sem a aba ficar audível, ou se
o método oculto foi tentado. A confirmação do player não comprova pausa
da música nativa do GX; a integração precisa ser validada no seu Opera.




## v0.5.0 — aba selecionada, sem ativação inicial

A aba do sinal é criada com active:true dentro da janela normal do Opera
mais recentemente utilizada. Isso seleciona a aba sem solicitar foco da
janela do sistema, que deve continuar no jogo. A extensão guarda apenas
o ID da aba antes selecionada; ao sair do jogo, restaura essa aba se
ela ainda existir e fecha a própria aba do AEON. Nenhuma página pessoal
é fechada. A ativação inicial foi removida, pois não resolvia a dependência
de a aba estar selecionada. Os arquivos obsoletos são removidos pelo
instalador se ainda corresponderem ao pacote original.

A lógica foi validada em simulação da API de abas. O comportamento
efetivo do Opera GX (incluindo reprodução quando a janela está coberta
ou minimizada) ainda precisa ser testado.

## Teste 0.6.0

Com Tracker aberto, feche todas as janelas do Opera e confirme que o processo AEONAudio.exe termina. Se o navegador mantiver processos em segundo plano, desative esse comportamento no Opera. Abra o Opera novamente, aguarde a conexão da extensão (pode levar alguns segundos devido à reconexão já existente), entre e saia de um jogo reconhecido. Confira que a música pausa e volta como na versão anterior. Feche o Tracker e confirme que Audio encerra. Use o menu Modulos AEON do Tracker para acompanhar.

"use strict";
const $=id=>document.getElementById(id);let loaded=false;
function render(r){
 if(!r)return;const s=r.latest;
 $("conn").textContent=r.connected?"Conectado · "+r.transport+" · v"+(s?.moduleVersion||"—"):"Desconectado";
 if(!loaded){$("enabled").checked=r.settings.enabled;$("silent").checked=r.settings.silent;$("level").value=r.settings.level;$("mode").value=r.settings.mode||"auto";loaded=true;}
 $("test").disabled=!r.connected;$("testHidden").disabled=!r.connected||!r.hiddenSupported;
 $("db").textContent=$("silent").checked?"Silêncio":$("level").value+" dBFS";
 $("state").textContent=!r.settings.enabled?"Automação pausada":r.testing?"Teste ativo":!r.connected?(r.connectionError||"Abra o AEON Audio 0.5.0"):!s?.trackerOnline?"Tracker indisponível":s.gameFocused?"Jogo em foco":"Fora do jogo";
 const names={starting:"Aguardando reprodução",playing:"Reprodução confirmada",blocked:"Reprodução bloqueada",idle:"Sinal parado"};
 const label=r.chosen==="hidden"?"Oculto":"Aba";
 $("playback").textContent=r.playback==="idle"?(r.connected?"Sinal parado":"Sem conexão"):(label+" · "+(names[r.playback]||r.playback)+(r.playbackError?" · "+r.playbackError:"")+(r.chosen==="tab"&&r.tabAudible?" · aba audível":""));
 const old=r.lastAutomatic;
 $("last").textContent=old?("Último ciclo no jogo: "+(old.backend==="hidden"?"oculto":"aba")+" · "+(names[old.playback]||old.playback)+(old.audible===true?" · áudio detectado na aba":old.audible===false?" · sem áudio detectado na aba":"")+(old.error?" · "+old.error:"")):"Nenhum ciclo automático concluído.";
 $("ws").textContent=r.connected&&s?Number(s.audioWorkingSetMiB).toFixed(1)+" MiB":"—";
 $("private").textContent=r.connected&&s?Number(s.audioPrivateMiB).toFixed(1)+" MiB":"—";
}
async function refresh(){try{render(await chrome.runtime.sendMessage({type:"status"}));}catch{}}
function save(){chrome.runtime.sendMessage({type:"settings",enabled:$("enabled").checked,silent:$("silent").checked,level:Number($("level").value),mode:$("mode").value}).then(refresh).catch(()=>{});}
$("enabled").addEventListener("change",save);$("mode").addEventListener("change",save);$("silent").addEventListener("change",save);$("level").addEventListener("input",()=>{$("db").textContent=$("level").value+" dBFS";});$("level").addEventListener("change",save);
$("test").addEventListener("click",()=>{chrome.runtime.sendMessage({type:"test",mode:"tab"}).then(()=>{loaded=false;refresh();}).catch(()=>{});});
$("testHidden").addEventListener("click",()=>{chrome.runtime.sendMessage({type:"test",mode:"hidden"}).then(()=>{loaded=false;refresh();}).catch(()=>{});});
refresh();setInterval(refresh,1000);

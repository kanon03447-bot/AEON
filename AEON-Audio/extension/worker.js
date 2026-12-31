"use strict";
const PLAYER=chrome.runtime.getURL("player.html"), OFFSCREEN=chrome.runtime.getURL("offscreen.html"), VERSION="0.5.0", URL="ws://127.0.0.1:48271/ws";
let socket=null, connected=false, latest=null, lastMessage=0, retry=null, testUntil=0, testTimer=null;
let settings={enabled:true,level:-60,silent:false,mode:"auto"}, owned=new Set(), ports=new Map(), serial=Promise.resolve(), playback="idle";
let cycle=false, cycleStarted=0, cycleIsTest=false, chosen="tab", tabAudible=false, playbackError="", hiddenPort=null, hiddenPresent=false, hiddenAttempted=false, lastAutomatic=null, lastTest=null, testMode="tab", deadlineTimer=null;
let previousTabs=new Map();
let initialized=false, transport="", connectionError="Aguardando conexão", polling=false,lastPoll=0;
const want=()=>settings.enabled&&(Date.now()<testUntil||(connected&&Date.now()-lastMessage<15000&&latest?.moduleVersion===VERSION&&latest?.gameFocused===true&&latest?.shouldSuppress===true));
function badge(){chrome.action.setBadgeText({text:playback==="blocked"?"!":want()?"ON":""}).catch(()=>{});chrome.action.setBadgeBackgroundColor({color:playback==="blocked"?"#b76a32":"#337d70"}).catch(()=>{});}
async function remember(){try{await chrome.storage.session.set({managedIds:[...owned],previousTabs:[...previousTabs]});}catch{}}
function tell(){
 const active=want();
 for(const p of ports.values()){try{p.postMessage({active:active&&chosen==="tab",level:settings.level,silent:settings.silent});}catch{}}
 if(hiddenPort)try{hiddenPort.postMessage({active:active&&chosen==="hidden",level:settings.level,silent:settings.silent});}catch{}
 badge();
}
function recordResult(){
 const result={at:new Date().toISOString(),backend:chosen,playback,error:playbackError,audible:chosen==="tab"?tabAudible:null};
 if(cycleIsTest)lastTest=result;else lastAutomatic=result;
 chrome.storage.local.set({lastAutomatic,lastTest}).catch(()=>{});
}
async function hiddenExists(){
 if(!chrome.offscreen)return false;
 if(chrome.offscreen.hasDocument)return await chrome.offscreen.hasDocument();
 if(chrome.runtime.getContexts)return (await chrome.runtime.getContexts({contextTypes:["OFFSCREEN_DOCUMENT"],documentUrls:[OFFSCREEN]})).length>0;
 return hiddenPresent;
}
async function openHidden(){
 if(!chrome.offscreen?.createDocument){playback="blocked";playbackError="API offscreen indisponível no Opera";return;}
 try{
  if(!(await hiddenExists()))await chrome.offscreen.createDocument({url:"offscreen.html",reasons:["AUDIO_PLAYBACK"],justification:"Reproduzir o sinal de pausa solicitado pelo usuário enquanto o jogo está em foco"});
  hiddenPresent=true;
 }catch(e){hiddenPresent=false;playback="blocked";playbackError=String(e?.message||"Não foi possível criar o reprodutor oculto");}
}
async function closeHidden(){
 try{if(await hiddenExists())await chrome.offscreen.closeDocument();}catch{}
 hiddenPort=null;hiddenPresent=false;
}
async function safeRemove(id){
 try{
  const tab=await chrome.tabs.get(id);
  if(tab.url===PLAYER||tab.pendingUrl===PLAYER){
   // Restore the tab that had been selected before AEON, but only if
   // our tab is still selected and the original tab still belongs to this window.
   const saved=previousTabs.get(id);
   if(tab.active&&saved!==undefined){
    try{const previous=await chrome.tabs.get(saved);if(previous.windowId===tab.windowId)await chrome.tabs.update(saved,{active:true});}catch{}
   }
   await chrome.tabs.remove(id);
  }
 }catch{}
 owned.delete(id);ports.delete(id);previousTabs.delete(id);
}
async function selectPlayerTab(){
 try{
  const windows=await chrome.windows.getAll({windowTypes:["normal"]});
  let last=null;try{last=await chrome.windows.getLastFocused({windowTypes:["normal"]});}catch{}
  const win=windows.find(w=>w.focused)||windows.find(w=>w.id===last?.id)||windows[0];
  if(!win||!want())return;
  const selected=await chrome.tabs.query({windowId:win.id,active:true});
  const prior=selected[0]?.id;
  if(!want())return;
  const cfg={windowId:win.id,url:PLAYER,active:true,pinned:false};
  if(typeof prior==="number")cfg.openerTabId=prior;
  // Selecting a browser tab is not the same as focusing its OS window.
  const tab=await chrome.tabs.create(cfg);
  if(typeof tab.id==="number"){
   owned.add(tab.id);if(typeof prior==="number")previousTabs.set(tab.id,prior);
  }
 }catch(e){if(chosen==="tab"){playback="blocked";playbackError=String(e?.message||"Falha ao abrir aba");}}
}
async function reconcile(){
 if(!initialized)return;
 const active=want();
 if(active&&!cycle){
  cycle=true;cycleStarted=Date.now();cycleIsTest=Date.now()<testUntil;
  chosen=cycleIsTest?testMode:settings.mode==="hidden"?"hidden":"tab";
  playback="starting";playbackError="";tabAudible=false;hiddenAttempted=false;
  clearTimeout(deadlineTimer);deadlineTimer=setTimeout(()=>queue(),3000);
 }
 if(!active&&cycle){recordResult();cycle=false;clearTimeout(deadlineTimer);}
 // Only automatic cycles may switch from a stalled/blocked tab to offscreen.
 if(active&&!cycleIsTest&&settings.mode==="auto"&&chosen==="tab"&&
    (playback==="blocked"||(Date.now()-cycleStarted>=3000&&playback!=="playing"))){
  chosen="hidden";playback="starting";playbackError="";
 }
 if(active&&chosen==="hidden"&&!hiddenAttempted){hiddenAttempted=true;await openHidden();}
 // Validate only our managed tab IDs, and never close a tab navigated elsewhere.
 for(const id of [...owned]){
  try{const tab=await chrome.tabs.get(id);if(tab.url!==PLAYER&&tab.pendingUrl!==PLAYER){owned.delete(id);ports.delete(id);previousTabs.delete(id);}else if(tab.audible)tabAudible=true;}
  catch{owned.delete(id);ports.delete(id);previousTabs.delete(id);}
 }
 if(!active){
  tell();
  for(const id of [...owned])await safeRemove(id);
  if(hiddenPresent||hiddenPort)await closeHidden();
  playback="idle";
 }else{
  // Select the signal tab in Opera's own window without activating the window itself.
  if(owned.size===0&&!(cycleIsTest&&chosen==="hidden"))await selectPlayerTab();
  else if(chosen==="tab"){
   for(const id of owned){
    try{const tab=await chrome.tabs.get(id);if(tab.url===PLAYER&&!tab.active)await chrome.tabs.update(id,{active:true});}catch{}
   }
  }
  const ids=[...owned];for(const id of ids.slice(1))await safeRemove(id);
  if(!want()){tell();for(const id of [...owned])await safeRemove(id);if(hiddenPresent||hiddenPort)await closeHidden();}
 }
 await remember();tell();
}
function queue(){serial=serial.catch(()=>{}).then(reconcile).catch(()=>{});return serial;}
function acceptState(data,method){
 if(!data||data.moduleVersion!==VERSION){
  connected=false;latest=null;connectionError="Versão do executável incompatível";tell();queue();
  if(data?.moduleVersion&&data.moduleVersion!==VERSION)chrome.storage.local.get("reloadAttempt").then(r=>{if(r.reloadAttempt!==data.moduleVersion){chrome.storage.local.set({reloadAttempt:data.moduleVersion}).then(()=>chrome.runtime.reload()).catch(()=>{});}}).catch(()=>{});
  return;
 }
 const before=want();latest=data;connected=true;transport=method;connectionError="";lastMessage=Date.now();
 tell();if(before!==want()||(want()&&(!cycle||owned.size===0))||(!want()&&(owned.size>0||hiddenPresent||cycle)))queue();
}
function lost(message){
 connected=false;latest=null;transport="";connectionError=message;testUntil=0;tell();queue();
}
async function poll(force=false){
 if(polling||(!force&&transport==="WebSocket"&&connected&&Date.now()-lastMessage<7000))return;
 if(!force&&!connected&&Date.now()-lastPoll<2000)return;
 polling=true;lastPoll=Date.now();
 const abort=new AbortController(),timeout=setTimeout(()=>abort.abort(),1800);
 try{
  const response=await fetch("http://127.0.0.1:48271/status",{headers:{"X-AEON-Bridge":"aeon-audio-v3"},cache:"no-store",signal:abort.signal});
  if(!response.ok)throw new Error("HTTP "+response.status);
  const data=await response.json();
  if(!(transport==="WebSocket"&&connected&&Date.now()-lastMessage<7000))acceptState(data,"HTTP local");
 }catch(e){
  if(!(connected&&Date.now()-lastMessage<3500))lost(e?.message==="HTTP 404"?"Executável antigo: atualize pela pasta nova":"Conexão local falhou: "+String(e?.message||"indisponível"));
 }finally{clearTimeout(timeout);polling=false;}
}
function connect(){
 if(socket&&[WebSocket.OPEN,WebSocket.CONNECTING].includes(socket.readyState))return;
 try{
  const ws=new WebSocket(URL,"aeon-audio-v3");socket=ws;
  ws.onmessage=e=>{if(socket!==ws)return;try{acceptState(JSON.parse(e.data),"WebSocket");}catch{}};
  ws.onclose=()=>{if(socket!==ws)return;socket=null;if(transport==="WebSocket"){lost("Reconectando…");}poll(true);retry=setTimeout(connect,5000);};
  ws.onerror=()=>{try{ws.close();}catch{}};
 }catch{poll(true);retry=setTimeout(connect,5000);}
}
chrome.tabs.onRemoved.addListener(id=>{if(owned.delete(id)){ports.delete(id);previousTabs.delete(id);remember();badge();}});
chrome.tabs.onUpdated.addListener((id,change)=>{
 if(!owned.has(id))return;
 if(typeof change.audible==="boolean"&&change.audible)tabAudible=true;
 if(change.url&&change.url!==PLAYER){owned.delete(id);ports.delete(id);previousTabs.delete(id);remember();}
});
chrome.runtime.onConnect.addListener(port=>{
 const isHidden=port.name==="aeon-hidden"&&port.sender?.url===OFFSCREEN;
 if(isHidden){
  hiddenPort=port;hiddenPresent=true;
  port.onMessage.addListener(msg=>{if(msg?.type==="playback"&&chosen==="hidden"&&want()&&msg.status!=="stopped"){playback=msg.status;playbackError=msg.error||"";badge();}});
  port.onDisconnect.addListener(()=>{if(hiddenPort===port){hiddenPort=null;hiddenPresent=false;if(want()&&chosen==="hidden"){playback="blocked";playbackError="Reprodutor oculto encerrado";badge();}}});
  tell();return;
 }
 if(port.name!=="aeon-player"||port.sender?.url!==PLAYER||typeof port.sender?.tab?.id!=="number"){port.disconnect();return;}
 const id=port.sender.tab.id;owned.add(id);ports.set(id,port);remember();
 port.onMessage.addListener(msg=>{
  if(msg?.type==="playback"&&chosen==="tab"&&want()&&msg.status!=="stopped"){playback=msg.status;playbackError=msg.error||"";badge();if(playback==="blocked"&&!cycleIsTest&&settings.mode==="auto")queue();}
 });
 port.onDisconnect.addListener(()=>{if(ports.get(id)===port)ports.delete(id);});
 tell();queue();
});
chrome.runtime.onMessage.addListener((msg,sender,reply)=>{
 if(sender.id!==chrome.runtime.id)return;
 if(msg?.type==="status"){reply({connected,latest,settings,playback,tabOpen:owned.size>0,testing:Date.now()<testUntil,transport,connectionError,chosen,playbackError,tabAudible,lastAutomatic,lastTest,hiddenSupported:!!chrome.offscreen});return;}
 if(msg?.type==="test"){
  if(!connected){reply({ok:false});return;}
  settings.enabled=true;testMode=msg.mode==="hidden"?"hidden":"tab";testUntil=Date.now()+10000;clearTimeout(testTimer);testTimer=setTimeout(()=>{testUntil=0;queue();},10100);queue();reply({ok:true});return;
 }
 if(msg?.type==="settings"){
  settings.enabled=Boolean(msg.enabled);settings.silent=Boolean(msg.silent);settings.mode=["auto","tab","hidden"].includes(msg.mode)?msg.mode:"auto";const n=Number(msg.level);settings.level=Number.isFinite(n)?Math.max(-80,Math.min(-40,n)):-60;
  if(!settings.enabled)testUntil=0;
  chrome.storage.local.set({aeonSettings:settings});tell();queue();reply({ok:true});return;
 }
});
chrome.alarms.onAlarm.addListener(a=>{if(a.name==="aeon-reconnect"){if(connected&&Date.now()-lastMessage>=15000){lost("Conexão expirou");try{socket?.close();}catch{}}connect();poll();}});
chrome.runtime.onStartup.addListener(connect);chrome.runtime.onInstalled.addListener(connect);
(async()=>{
 try{const r=await chrome.storage.local.get(["aeonSettings","lastAutomatic","lastTest"]);if(r.aeonSettings)settings={...settings,...r.aeonSettings};lastAutomatic=r.lastAutomatic||null;lastTest=r.lastTest||null;}catch{}
 try{const r=await chrome.storage.session.get(["managedIds","previousTabs"]);for(const id of r.managedIds||[])if(typeof id==="number")owned.add(id);for(const pair of r.previousTabs||[])if(Array.isArray(pair)&&pair.length===2)previousTabs.set(pair[0],pair[1]);}catch{}
 initialized=true;chrome.alarms.create("aeon-reconnect",{periodInMinutes:0.5});connect();poll();queue();
 setInterval(()=>poll(),1000);
 setInterval(()=>{if(connected)Promise.resolve(chrome.runtime.getPlatformInfo()).catch(()=>{});},15000);
})();

"use strict";
const a=document.getElementById("signal"), status=document.getElementById("status"), retry=document.getElementById("retry");
const hidden=location.pathname.endsWith("/offscreen.html");
let port=null,active=false,last=0,blocked=false,pending=false,confirmed=false,generation=0;
function report(value,error=""){
 if(status)status.textContent=value==="playing"?"Sinal confirmado":value==="blocked"?"Reprodução automática bloqueada":value==="starting"?"Aguardando áudio…":"Sinal parado";
 if(retry)retry.hidden=value!=="blocked";
 try{port?.postMessage({type:"playback",status:value,error});}catch{}
}
function cease(){generation++;pending=false;confirmed=false;blocked=false;a.pause();report("stopped");}
function sync(force=false){
 if(!active){if(!a.paused||pending||confirmed||blocked)cease();return;}
 if(confirmed&&!a.paused){report("playing");return;}
 if(pending||(blocked&&!force))return;
 blocked=false;pending=true;const n=++generation;report("starting");
 let promise;
 try{promise=a.play();}catch(e){pending=false;blocked=true;report("blocked",e?.name||"play");return;}
 Promise.resolve(promise).then(()=>{if(n!==generation||!active){if(!active)a.pause();return;}pending=false;confirmed=true;report("playing");}).catch(e=>{if(n!==generation||!active)return;pending=false;confirmed=false;blocked=true;report("blocked",e?.name||"play");});
}
a.addEventListener("playing",()=>{if(active){pending=false;confirmed=true;blocked=false;report("playing");}else a.pause();});
a.addEventListener("error",()=>{if(active){pending=false;confirmed=false;blocked=true;report("blocked","MediaError "+(a.error?.code||""));}});
function connect(){
 const p=chrome.runtime.connect({name:hidden?"aeon-hidden":"aeon-player"});port=p;
 p.onMessage.addListener(m=>{
  if(port!==p)return;
  const next=m.active===true;
  if(next!==active){active=next;if(!active)cease();else{blocked=false;confirmed=false;}}
  last=Date.now();a.volume=m.silent?0:Math.min(1,Math.pow(10,Number(m.level)/20)/0.25);
  sync();
 });
 p.onDisconnect.addListener(()=>{if(port!==p)return;active=false;cease();setTimeout(connect,1000);});
}
retry?.addEventListener("click",()=>{blocked=false;sync(true);});
setInterval(()=>{if(active&&Date.now()-last>15000){active=false;cease();}},1000);
window.addEventListener("pagehide",()=>{active=false;a.pause();});
report("stopped");connect();

using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Threading;
namespace Aeon {
 sealed partial class TrackerApp {
  readonly Dictionary<string,VaultGame> vaultObserved=new Dictionary<string,VaultGame>(StringComparer.OrdinalIgnoreCase);
  readonly List<VaultGame> vaultEnded=new List<VaultGame>();
  void ObserveVault(Game g,Proc p){
   VaultGame row;
   if(vaultObserved.TryGetValue(g.Id,out row)){
    if(p.Pid==foregroundPid){row.Exe=p.Path;row.Emulator=p.Emulator;}
    return;
   }
   vaultObserved[g.Id]=new VaultGame{Id=g.Id,Name=g.Name,Root=p.Emulator!=null?null:g.Root,Exe=p.Path,Rom=Identify.IsRom(g.Exe)?g.Exe:null,Emulator=p.Emulator};
  }
  void VaultClosed(Session s){
   VaultGame row;
   if(!vaultObserved.TryGetValue(s.GameId,out row))row=new VaultGame{Id=s.GameId,Name=s.Name};
   vaultObserved.Remove(s.GameId);
   if(stopping||s.Reason!="process_or_content_ended")return;
   row.SessionId=s.Id;vaultEnded.Add(row);
  }
  void DispatchVault(){
   if(vaultEnded.Count==0)return;
   var batch=vaultEnded.Take(128).ToList();vaultEnded.RemoveRange(0,batch.Count);
   try{using(var worker=VaultWire.Launch(new VaultRequest{Mode="auto",Games=batch})){}}
   catch(Exception ex){tray.ShowBalloonTip(3500,"AEON Vault","Não foi possível iniciar o backup: "+ex.Message,System.Windows.Forms.ToolTipIcon.Warning);}
  }
  ReturnTicket PlayWithVault(string id){
   // Game launch and a Vault write transaction cannot overlap through the Launcher.
   if(!VaultWire.Installed())return PlayCore(id);
   using(var guard=new Mutex(false,VaultWire.MutexName)){
    bool held=false;try{
     try{held=guard.WaitOne(0);}catch(AbandonedMutexException){held=true;}
     if(!held)throw new System.IO.IOException("Aguarde a operação do AEON Vault terminar.");
     return PlayCore(id);
    }finally{if(held)guard.ReleaseMutex();}
   }
  }
 }
}

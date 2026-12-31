using System;
using System.Collections.Generic;
using System.Linq;

namespace Aeon {
 // Uses existing cached process snapshots; no additional Windows polling.
 public sealed class ApplicationLedger {
  readonly Dictionary<string,ApplicationState> states=new Dictionary<string,ApplicationState>(StringComparer.OrdinalIgnoreCase);
  public Action<string,ApplicationState,string> OnEvent;
  public bool Changed{get;private set;}
  public List<ApplicationState> Current{get{return states.Values.OrderBy(a=>a.Id).ToList();}}
  static string Time(DateTime utc){return utc.ToUniversalTime().ToString("o");}
  void Emit(string type,ApplicationState state,string reason=null){
   Changed=true;if(OnEvent!=null)OnEvent(type,state,reason);
  }
  public void Tick(IList<Proc> procs,int focus,DateTime utc){
   Changed=false;if(procs.Count==0&&states.Count==0)return;
   var groups=new Dictionary<string,List<int>>(StringComparer.OrdinalIgnoreCase);
   foreach(var p in procs){
    if(p==null||p.Browser==null||p.Born==0)continue;
    List<int> members;if(!groups.TryGetValue(p.Browser,out members)){members=new List<int>();groups.Add(p.Browser,members);}
    members.Add(p.Pid);
   }
   foreach(var previous in states.Keys.ToArray()){
    if(groups.ContainsKey(previous))continue;
    var gone=states[previous];states.Remove(previous);gone.Focused=false;gone.Pids.Clear();
    Emit("application.closed",gone,"process_ended");
   }
   foreach(var pair in groups){
    bool focused=pair.Value.Contains(focus);
    ApplicationState state;
    if(!states.TryGetValue(pair.Key,out state)){
     state=new ApplicationState{Id=pair.Key,Name=pair.Key=="opera-gx"?"Opera GX":"Opera",StartedUtc=Time(utc),LastSeenUtc=Time(utc),Focused=focused,Pids=pair.Value};
     states.Add(pair.Key,state);Emit("application.started",state);
     if(focused)Emit("application.focused",state);
    }else{
     bool wasFocused=state.Focused;
     state.Focused=focused;state.Pids=pair.Value;state.LastSeenUtc=Time(utc);
     if(focused!=wasFocused)Emit(focused?"application.focused":"application.unfocused",state);
    }
   }
  }
  public void Clear(){
   // Tracker stopping does not imply that Opera itself closed.
   states.Clear();Changed=true;
  }
 }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace Aeon {
 public sealed class Observation {
  public Game Game; public List<int> Pids=new List<int>();
  public bool Focused,Idle,Paused;
 }
 public sealed class Ledger {
  sealed class Live {public Session S;public bool Focused,Idle,Paused,Missing;public DateTime MissingSince;}
  readonly Dictionary<string,Live> live=new Dictionary<string,Live>(StringComparer.OrdinalIgnoreCase);
  public Action<string,Session,string> OnEvent;
  public Action<Session> OnClosed;
  public bool Changed {get;private set;}
  public List<Session> Current {get{return live.Values.Select(x=>x.S).OrderBy(s=>s.Name).ToList();}}
  static string Time(DateTime t){return t.ToUniversalTime().ToString("o");}
  static string State(Observation o){return o.Paused?"paused":!o.Focused?"background":o.Idle?"idle":"active";}
  void Emit(string type,Session s,string reason=null){Changed=true;if(OnEvent!=null)OnEvent(type,s,reason);}
  public void Tick(IEnumerable<Observation> input,DateTime now,double delta) {
   Changed=false;
   // elapsed comes from a monotonic clock; never charge a long suspend as activity.
   if(delta<0||delta>10)delta=0;
   var obs=input.ToDictionary(o=>o.Game.Id,StringComparer.OrdinalIgnoreCase);
   foreach(var p in live.ToArray()){
    var l=p.Value;Observation o;
    if(!obs.TryGetValue(p.Key,out o)){
     if(!l.Missing){l.Missing=true;l.MissingSince=now;l.S.State="ending";Emit("game.state",l.S);}
     if((now-l.MissingSince).TotalSeconds>=3)Close(p.Key,l,"process_or_content_ended");
     continue;
    }
    if(!l.Missing){
     l.S.RunningSeconds+=delta;
     if(l.Focused)l.S.ForegroundSeconds+=delta;
     if(l.Focused&&!l.Idle&&!l.Paused)l.S.EstimatedActiveSeconds+=delta;
    }
    bool missing=l.Missing;l.Missing=false;l.S.LastSeenUtc=Time(now);
    string old=l.S.State;l.S.State=State(o);l.S.Pids=o.Pids.ToList();
    if(l.Focused!=o.Focused)Emit(o.Focused?"game.focused":"game.unfocused",l.S);
    if(l.Idle!=o.Idle)Emit(o.Idle?"game.idle":"game.resumed",l.S);
    if(old!=l.S.State||missing)Emit("game.state",l.S);
    l.Focused=o.Focused;l.Idle=o.Idle;l.Paused=o.Paused;
    obs.Remove(p.Key);
   }
   foreach(var o in obs.Values) {
    var s=new Session{Id=Guid.NewGuid().ToString("N"),GameId=o.Game.Id,Name=o.Game.Name,Source=o.Game.Source,Confidence=o.Game.Confidence,
     StartedUtc=Time(now),LastSeenUtc=Time(now),State=State(o),Pids=o.Pids.ToList()};
    live.Add(o.Game.Id,new Live{S=s,Focused=o.Focused,Idle=o.Idle,Paused=o.Paused});
    Emit("game.started",s);
    if(o.Focused)Emit("game.focused",s);
   }
  }
  void Close(string id,Live l,string reason){
   l.S.EndedUtc=l.S.LastSeenUtc;l.S.Reason=reason;l.S.State="closed";
   live.Remove(id);if(OnClosed!=null)OnClosed(l.S);Emit("game.closed",l.S,reason);
  }
  public void EndAll(string reason){foreach(var p in live.ToArray())Close(p.Key,p.Value,reason);}
 }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace Aeon {
 // Contract: each installed module supplies its own manifest and implements the
 // cooperative stop event. No additional process enumeration or launcher.
 public sealed class ModuleManifest {
  public int Schema;
  public string Id;
  public List<string> Applications;
  public static bool Valid(ModuleManifest m,string folder){
   return m!=null&&m.Schema==1&&m.Id!=null&&Regex.IsMatch(m.Id,@"\A[A-Za-z][A-Za-z0-9]{0,31}\z")
    &&String.Equals(m.Id,folder,StringComparison.Ordinal)&&m.Applications!=null
    &&m.Applications.Count>0&&m.Applications.Count<=32
    &&m.Applications.All(a=>a!=null&&Regex.IsMatch(a,@"\A[a-z][a-z0-9-]{0,63}\z"));
  }
  public static string Action(bool ready,bool wanted,bool running,bool stopping){
   if(!ready)return "wait";
   if(running)return stopping?"wait":wanted?"keep":"stop";
   return wanted?"start":"wait";
  }
  public bool Wanted(IEnumerable<ApplicationState> apps){
   return apps.Any(a=>a!=null&&Applications.Contains(a.Id,StringComparer.OrdinalIgnoreCase));
  }
 }
 // All work runs on the existing Tracker heartbeat. Module binaries are opted
 // in by a manifest in their fixed installation directory, never a command
 // line or path supplied by a game or a snapshot.
 sealed class ModuleCoordinator:IDisposable {
  sealed class Entry {
   public ModuleManifest Rule;
   public string Exe;
   public Process Running;
   public double RetryAt;
   public bool StopSent,Registered=true;
   public string Status="em espera";
  }
  readonly string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AEON","Programs");
  readonly string sid=System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
  readonly int parentPid,session;
  readonly EventWaitHandle modulesChanged;
  readonly Dictionary<string,Entry> entries=new Dictionary<string,Entry>(StringComparer.OrdinalIgnoreCase);
  double nextDiscovery=-1;
  public ModuleCoordinator(){
   using(var p=Process.GetCurrentProcess()){parentPid=p.Id;session=p.SessionId;}
   try{modulesChanged=new EventWaitHandle(false,EventResetMode.AutoReset,"Local\\AEONModulesChanged_"+sid);}catch{}
  }
  static bool Plain(string path){
   try{return (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;}catch{return false;}
  }
  void Discover(double now){
   nextDiscovery=now+30;
   if(!Directory.Exists(root)||!Plain(root))return;
   var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   foreach(string dir in Directory.GetDirectories(root)){
    try{
     if(!Plain(dir))continue;
     string manifest=Path.Combine(dir,"aeon-module.json");
     if(!File.Exists(manifest)||!Plain(manifest)||new FileInfo(manifest).Length>8192)continue;
     var rule=Store.Read<ModuleManifest>(manifest,null);
     if(!ModuleManifest.Valid(rule,Path.GetFileName(dir)))continue;
     string exe=Path.Combine(dir,"AEON"+rule.Id+".exe");
     if(!File.Exists(exe)||!Plain(exe))continue;
     if(FileVersionInfo.GetVersionInfo(exe).ProductName!="AEON "+rule.Id)continue;
     seen.Add(rule.Id);
     Entry e;
     if(!entries.TryGetValue(rule.Id,out e)){e=new Entry{Rule=rule,Exe=exe};entries.Add(rule.Id,e);}
     else {e.Rule=rule;e.Registered=true;}
    }catch{}
   }
   // A removed module is no longer launched. Stop only by its own event.
   foreach(string id in entries.Keys.ToArray()){
    if(seen.Contains(id))continue;
    var e=entries[id];e.Registered=false;
    if(e.Running!=null&&!Exited(e.Running))continue;
    Release(e);entries.Remove(id);
   }
  }
  static bool Exited(Process p){try{return p.HasExited;}catch{return true;}}
  static void Release(Entry e){if(e.Running!=null)e.Running.Dispose();e.Running=null;e.StopSent=false;}
  void Adopt(Entry e,IEnumerable<Proc> processes){
   foreach(var candidate in processes){
    if(candidate.Born==0||!Identify.Same(candidate.Path,e.Exe))continue;
    Process p=null;
    try{
     p=Process.GetProcessById(candidate.Pid);
     if(p.SessionId!=session||p.StartTime.ToFileTimeUtc()!=candidate.Born||!Identify.Same(p.MainModule.FileName,e.Exe)||p.HasExited)continue;
     e.Running=p;p=null;return;
    }catch{}finally{if(p!=null)p.Dispose();}
   }
  }
  bool Stop(Entry e){
   try{using(var evt=EventWaitHandle.OpenExisting("Local\\AEONModuleStop_"+e.Rule.Id+"_"+sid)){evt.Set();e.StopSent=true;return true;}}
   catch(WaitHandleCannotBeOpenedException){return false;}catch{return false;}
  }
  // Use a shared installer mutex so updating a module never triggers a
  // competing launch while the installed executable is being replaced.
  void WithInstallerLock(Entry e,Action action){
   using(var m=new Mutex(false,"Local\\AEON"+e.Rule.Id+"Installer_"+sid)){
    bool taken=false;
    try{
     try{taken=m.WaitOne(0);}catch(AbandonedMutexException){taken=true;}
     if(taken)action();else e.Status="atualizando";
    }finally{if(taken)m.ReleaseMutex();}
   }
  }
  public void Tick(double now,bool ready,IList<ApplicationState> apps,ICollection<Proc> processes){
   if(now>=nextDiscovery||(modulesChanged!=null&&modulesChanged.WaitOne(0)))try{Discover(now);}catch{nextDiscovery=now+5;}
   if(!ready)return;
   foreach(var e in entries.Values){
    try{
     if(e.Running!=null&&Exited(e.Running))Release(e);
     if(e.Running==null)Adopt(e,processes);
     bool wanted=e.Registered&&e.Rule.Wanted(apps);
     string action=ModuleManifest.Action(ready,wanted,e.Running!=null,e.StopSent);
     if(e.Running!=null){
      if(action!="keep"){
       if(action=="stop"&&now>=e.RetryAt){
        WithInstallerLock(e,()=>{Stop(e);e.RetryAt=now+0.5;});
       }
       e.Status=e.StopSent?"encerrando":"aguardando encerramento";
      }else e.Status="ativo";
     }else if(action=="start"){
      e.Status="iniciando";
      if(now>=e.RetryAt){
       e.RetryAt=now+3;
       WithInstallerLock(e,()=>{
        if(!File.Exists(e.Exe)||!File.Exists(Path.Combine(Path.GetDirectoryName(e.Exe),"aeon-module.json")))return;
        e.Running=Process.Start(new ProcessStartInfo{FileName=e.Exe,Arguments="--managed "+parentPid,WorkingDirectory=Path.GetDirectoryName(e.Exe),UseShellExecute=false,CreateNoWindow=true});
       });
      }
     }else {e.Status="em espera";e.RetryAt=now;}
    }catch{e.Status="falha (nova tentativa automatica)";e.RetryAt=now+5;}
   }
  }
  public string Summary(){
   return entries.Count==0?"Nenhum modulo registrado":String.Join("\r\n",entries.Values.OrderBy(e=>e.Rule.Id).Select(e=>"AEON "+e.Rule.Id+": "+e.Status));
  }
  public void Dispose(){
   foreach(var e in entries.Values){if(e.Running!=null&&!Exited(e.Running))Stop(e);Release(e);}
   entries.Clear();if(modulesChanged!=null)modulesChanged.Dispose();
  }
 }
}

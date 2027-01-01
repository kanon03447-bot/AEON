using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
namespace AeonHub {
 static class Tests {
  static void Check(bool b,string message){if(!b)throw new Exception(message);}
  static void Reject(Action a){bool bad=false;try{a();}catch(IOException){bad=true;}Check(bad,"Rejected unsafe input");}
  public static int Release(string dir){
   string root=Path.Combine(Path.GetTempPath(),"AEON-Hub-release-test-"+Guid.NewGuid().ToString("N"));
   try{
    var c=Core.Read<Catalog>(Path.Combine(dir,"aeon-runtime.json"));Core.Validate(c);Directory.CreateDirectory(root);
    foreach(var m in c.Modules){
     string zip=Path.Combine(dir,m.PackageName);
     Core.Check(zip,new Record{Path=m.PackageName,Bytes=m.PackageBytes,Sha256=m.PackageSha256});
     Core.Extract(m,zip,Path.Combine(root,m.Id),true);
    }
    File.WriteAllText(Path.Combine(dir,"runtime-test.txt"),"PASS: all runtime archives, SHA-256, allowed paths, versions and Internet-zone marking");
    return 0;
   }catch(Exception e){File.WriteAllText(Path.Combine(dir,"runtime-test.txt"),e.ToString());return 1;}
   finally{try{Directory.Delete(root,true);}catch{}}
  }
  public static int Run(){
   string log=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"hub-test.txt"),root=Path.Combine(Path.GetTempPath(),"AEON-Hub-test-"+Guid.NewGuid().ToString("N"));
   var messages=new List<string>();int rc=0;
   try{
    Directory.CreateDirectory(root);
    Check(Core.ValidRel("assets/tracker.ico")&&!Core.ValidRel("../save")&&!Core.ValidRel("x/CON")&&!Core.ValidRel("C:/a")&&!Core.ValidRel("a//b"),"path validation");
    messages.Add("PASS: confined paths and reserved device names");
    string target=Path.Combine(root,"installed"),stage=Path.Combine(root,"stage"),user=Path.Combine(root,"data");
    Directory.CreateDirectory(target);Directory.CreateDirectory(stage);Directory.CreateDirectory(user);
    File.WriteAllText(Path.Combine(target,"old"),"old");File.WriteAllText(Path.Combine(stage,"new"),"new");File.WriteAllText(Path.Combine(user,"save"),"keep");
    Reject(()=>Core.Swap(target,stage,null));Check(File.Exists(Path.Combine(target,"old")),"unknown install protected");
    string retired=Core.Swap(target,stage,new Marker{Product="AEON.Hub"});Check(File.Exists(Path.Combine(target,"new"))&&File.Exists(Path.Combine(retired,"old"))&&File.ReadAllText(Path.Combine(user,"save"))=="keep","safe swap");
    Reject(()=>Core.Swap(target,stage,new Marker{Product="AEON.Hub"}));Check(File.Exists(Path.Combine(target,"new")),"rollback");
    messages.Add("PASS: recognized installation only; atomic swap, rollback and data preservation");
    var pendingHub=new Package{Id="Hub",Version="0.2.1"};
    Check(Core.NeedsUpdate(pendingHub,new Marker{Version="0.2.0"},"0.2.0"),"installed Hub update included");
    Check(Core.NeedsUpdate(pendingHub,null,"0.2.0"),"portable Hub update included");
    Check(!Core.NeedsUpdate(pendingHub,new Marker{Version="0.2.1"},"0.2.1"),"updated Hub no longer pending");
    Check(!Core.NeedsUpdate(new Package{Id="Audio",Version="0.6.0"},null,"0.2.1"),"bulk update does not install missing module");
    Check(Core.NeedsUpdate(new Package{Id="Audio",Version="0.6.0"},new Marker{Version="0.5.0"},"0.2.1"),"Audio update included");
    messages.Add("PASS: installed and portable Hub updates, bulk update and completed state");
    DateTime now=DateTime.UtcNow;
    var state=new Core.TrackerStatus{TrackerOnline=true,UpdatedUtc=now.ToString("o"),Games=new List<object>()};
    Check(Core.IdleSnapshot(state,now),"idle tracker permits maintenance");
    state.Games.Add(new object());Check(!Core.IdleSnapshot(state,now),"active game blocks maintenance");
    state.Games.Clear();state.UpdatedUtc=now.AddMinutes(-1).ToString("o");Check(!Core.IdleSnapshot(state,now),"stale tracker blocks maintenance");
    state.UpdatedUtc=now.ToString("o");state.TrackerOnline=false;Check(!Core.IdleSnapshot(state,now),"offline tracker blocks maintenance");
    messages.Add("PASS: cooperative maintenance refuses active games or stale tracker state");
    string clean=Path.Combine(root,"retired-clean");Directory.CreateDirectory(clean);
    File.WriteAllText(Path.Combine(clean,"old.exe"),"old");File.WriteAllText(Path.Combine(clean,"aeon-install.json"),"marker");
    var inv=new Marker{Product="AEON.Hub",Version="0.2.0",Files=new List<Record>{new Record{Path="old.exe",Sha256=Core.Sha(Path.Combine(clean,"old.exe"))}}};
    Check(Core.Cleanup(clean,inv,null)&&!Directory.Exists(clean),"recognized old installation removed");
    Directory.CreateDirectory(clean);File.WriteAllText(Path.Combine(clean,"old.exe"),"old");File.WriteAllText(Path.Combine(clean,"user.txt"),"keep");File.WriteAllText(Path.Combine(clean,"aeon-install.json"),"marker");
    Check(!Core.Cleanup(clean,inv,null)&&!File.Exists(Path.Combine(clean,"old.exe"))&&File.ReadAllText(Path.Combine(clean,"user.txt"))=="keep"&&File.Exists(Path.Combine(clean,"aeon-install.json")),"unknown files and remaining inventory preserved");
    messages.Add("PASS: previous installation cleanup and user file preservation");
    string p=Path.Combine(root,"catalog.json");Core.Atomic(p,"old");Core.Atomic(p,"new");Check(File.ReadAllText(p)=="new","atomic cache");
    messages.Add("PASS: repeated catalog replacement");
    string zip=Path.Combine(root,"package.zip");
    using(var z=ZipFile.Open(zip,ZipArchiveMode.Create))using(var w=new StreamWriter(z.CreateEntry("AEON-Hub/../outside").Open()))w.Write("bad");
    var m=new Package{Id="Hub",Version="0.2.0",Files=new List<Record>{new Record{Path="Version.txt",Bytes=3,Sha256=new string('0',64)}}};
    Reject(()=>Core.Extract(m,zip,Path.Combine(root,"extract"),false));Check(!File.Exists(Path.Combine(root,"outside")),"zip confinement");
    messages.Add("PASS: unexpected ZIP paths rejected");
    var c=new Catalog{Schema=2,Tag="aeon-"+new string('1',40),Modules=Core.Ids.Select(id=>new Package{Id=id,Version="1.0.0",PackageName="AEON-"+id+"-v1.0.0.zip",PackageSha256=new string('0',64),PackageBytes=1,Files=Core.Runtime[id].Select(f=>new Record{Path=f,Bytes=1,Sha256=new string('0',64)}).ToList()}).ToList()};
    Core.Validate(c);c.Modules[0].Files[0].Path="script.ps1";Reject(()=>Core.Validate(c));messages.Add("PASS: catalog requires exact runtime package files; unexpected scripts rejected");
   }catch(Exception e){messages.Add("FAIL: "+e);rc=1;}finally{try{Directory.Delete(root,true);}catch{}}
   try{File.WriteAllLines(log,messages,Encoding.UTF8);}catch{return 2;}return rc;
  }
 }
}

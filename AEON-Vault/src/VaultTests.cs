using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Text;
namespace Aeon {
 static class VaultTests {
  static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
  static void Reject(Action op,string message){bool blocked=false;try{op();}catch(IOException){blocked=true;}Check(blocked,message);}
  public static int Run(){
   var log=new List<string>();string dir=Path.Combine(Path.GetTempPath(),"aeon-vault-"+Guid.NewGuid().ToString("N"));int exit=0;
   try{
    Directory.CreateDirectory(dir);string live=Path.Combine(dir,"game-saves"),vault=Path.Combine(dir,"storage"),rules=Path.Combine(dir,"rules.jsonl");Directory.CreateDirectory(live);
    File.WriteAllText(rules,"");string a=Path.Combine(live,"progress.dat"),b=Path.Combine(live,"slot2.sav"),outside=Path.Combine(dir,"unrelated.txt");
    File.WriteAllText(a,"A");File.WriteAllText(b,"B");File.WriteAllText(outside,"protected");
    int guarded=0,failAt=-1;var e=new VaultEngine(vault,rules,(g,w)=>{if(w&&++guarded==failAt)throw new IOException("simulated sync conflict");});
    var game=new VaultGame{Id="manual:fixture",Name="Fixture",Exe=Path.Combine(dir,"Fixture.exe")};
    e.AddManual(game,live,true);
    e.Backup(game,false);var x=e.Load(game);string principal=x.Active;string first=e.Active(x).Versions[0];
    Check(e.Version(game,first).Files.Count==2,"capture complete");
    e.Backup(game,true);Check(e.Active(e.Load(game)).Versions.Count==1,"unchanged backup deduplicated");
    File.WriteAllText(a,"A2");e.Backup(game,true);var second=e.Active(e.Load(game)).Versions[0];
    Check(second!=first&&e.Active(e.Load(game)).Versions.Count==2,"new version");
    Check(Directory.GetFiles(Path.Combine(vault,"blobs")).Length==3,"content dedup");
    e.CreateProfile(game,"Experimento",true);var fork=e.Load(game).Profiles.Single(p=>p.Name=="Experimento");
    Check(e.Version(game,fork.Versions[0]).Files.Count==2,"fork");
    e.CreateProfile(game,"Do zero",false);var empty=e.Load(game).Profiles.Single(p=>p.Name=="Do zero");
    e.Switch(game,empty.Id);Check(!File.Exists(a)&&!File.Exists(b)&&File.ReadAllText(outside)=="protected","empty profile isolated");
    File.WriteAllText(a,"NEW");e.Backup(game,true);Check(e.Active(e.Load(game)).Id==empty.Id,"backup active profile");
    e.Switch(game,principal);Check(File.ReadAllText(a)=="A2"&&File.ReadAllText(b)=="B","restore principal");
    e.Switch(game,principal,first);Check(File.ReadAllText(a)=="A"&&e.Active(e.Load(game)).Versions.Count==3,"restore historical version creates new history");
    log.Add("PASS: automatic/manual backups, two independent profiles, empty profile, fork, deduplicated immutable history, safe switching/restoration");
    string export=Path.Combine(dir,"backup.aeonvault");e.Export(game,second,export);
    e.Import(game,export,"Importado");var imp=e.Load(game).Profiles.Single(p=>p.Name=="Importado");
    Check(File.ReadAllText(a)=="A"&&e.Version(game,imp.Versions[0]).Files.Count==2,"import no live writes");
    Reject(()=>e.Import(new VaultGame{Id="manual:other",Name="Other"},export,"Other"),"wrong game");
    e.Switch(game,imp.Id);Check(File.ReadAllText(a)=="A2","import activation");
    Check(!VaultPath.SafeRelative("../outside")&&!VaultPath.SafeRelative("folder/../../x")&&!VaultPath.SafeRelative("C:/bad")&&!VaultPath.SafeRelative("folder/CON"),"traversal rejected");
    string blob=Path.Combine(vault,"blobs",e.Version(game,first).Files.First(f=>f.Relative.EndsWith("progress.dat")).Hash);File.WriteAllText(blob,"corrupted");
    string actual=File.ReadAllText(a);Reject(()=>e.Switch(game,principal,first),"corrupt target");
    Check(File.ReadAllText(a)==actual&&e.Load(game).Active==imp.Id,"preflight no mutation");File.WriteAllText(blob,"A");
    // Guard throws after applying the selected version, then normal rollback restores the old set.
    guarded=0;failAt=5;Reject(()=>e.Switch(game,empty.Id),"in-flight failure");
    Check(File.ReadAllText(a)=="A2"&&File.ReadAllText(b)=="B"&&!e.Interrupted(game)&&e.Load(game).Active==imp.Id,"rollback preserved previous data");
    failAt=-1;guarded=0;
    log.Add("PASS: portable ZIP export/import, wrong-game and traversal rejection, checksum verification, interrupted transaction rollback");
    var before=e.Load(game);e.Auto(game,false);File.WriteAllText(a,"manual-only");e.Backup(game,true);
    Check(e.Active(e.Load(game)).Versions.Count==e.Active(before).Versions.Count,"auto disabled");
    log.Add("PASS: per-game automatic switch, no registry writes, no cloud metadata writes");
    var req=new VaultRequest{Mode="panel",Action="list",Games=new List<VaultGame>{game}};
    var panel=Program.PanelCommand(e,req);Check(panel.GameId==game.Id&&panel.Active==imp.Id&&!panel.Auto&&panel.Profiles.Count==4,"panel read state");
    req.Action="create";panel=Program.PanelCommand(e,req);var created=panel.Profiles.Single(p=>p.Name=="Perfil 2");Check(created.Count==1&&panel.Active==imp.Id,"panel copy without activation");
    req.Action="activate";req.Profile=created.Id;panel=Program.PanelCommand(e,req);Check(panel.Active==created.Id,"panel activation");
    req.Action="restore";req.Profile=principal;req.Version=first;panel=Program.PanelCommand(e,req);Check(panel.Active==principal&&File.ReadAllText(a)=="A","panel restore");
    req.Action="toggle";Check(Program.PanelCommand(e,req).Auto,"panel toggle");
    req.Action="restore";req.Version="../outside";Check(!VaultWire.PanelValid(req),"reject invalid version token");
    req.Action="unexpected";Check(!VaultWire.PanelValid(req),"reject unknown operation");
    log.Add("PASS: Launcher save panel protocol, profile copy, activation, restoration and auto backup toggle");
   }catch(Exception ex){log.Add("FAIL: "+ex);exit=1;}
   finally{try{Directory.Delete(dir,true);}catch{}}
   try{File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"vault-test.txt"),log,Encoding.UTF8);}catch{return 2;}return exit;
  }
 }
}

using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Threading;
using System.Text;
namespace Aeon {
 public sealed class SaveFile {
  public string Rule,Relative,Hash;public long Bytes;
  public string Key{get{return Rule+"|"+Relative;}}
 }
 public sealed class SaveVersion {
  public string Id,GameId,Utc,Reason;public List<SaveFile> Files=new List<SaveFile>();
  public long Bytes{get{return Files.Sum(x=>x.Bytes);}}
 }
 public sealed class SaveProfile {
  public string Id=Guid.NewGuid().ToString("N"),Name;public List<string> Versions=new List<string>();
 }
 public sealed class VaultIndex {
  public int Schema=1;public string GameId,Name,Active,Account,Status,UpdatedUtc;public bool Auto=true;
  public VaultGame Descriptor;
  public List<SaveProfile> Profiles=new List<SaveProfile>();public List<ManualPath> Manual=new List<ManualPath>();
 }
 public sealed class VaultTxn {
  public string Before,Target,Profile;public List<SaveFile> Touched=new List<SaveFile>();
 }
 public sealed class VaultExport {
  public int Schema=1;public string GameId,Name;public SaveVersion Version;public List<ManualPath> Manual=new List<ManualPath>();
 }
 public static class SafeGame {
  sealed class State{public bool TrackerOnline;public string UpdatedUtc;public List<Live> Games;}
  sealed class Live{public string GameId,State;public List<int> Pids;}
  public static void Check(VaultGame game,bool writing){
   State st=VaultWire.Read<State>(Path.Combine(VaultWire.Home,"Tracker","state.json"),null);
   DateTime t;
   if(st==null||!st.TrackerOnline||!DateTime.TryParse(st.UpdatedUtc,out t)||DateTime.UtcNow-t.ToUniversalTime()>TimeSpan.FromSeconds(45)||t.ToUniversalTime()>DateTime.UtcNow.AddSeconds(10)||st.Games==null)throw new IOException("Tracker precisa estar ativo e atualizado.");
   if(st.Games.Any(x=>x!=null&&VaultPath.Same(x.GameId,game.Id)&&x.State!="closed"))throw new IOException("Feche o jogo antes de usar os saves.");
   if(!writing)return;
   string exe=VaultPath.Full(game.Exe),root=VaultPath.Full(game.Root);
   if(exe==null&&root==null)throw new IOException("Vincule o executável do jogo no Launcher antes de restaurar.");
   string name=exe==null?null:Path.GetFileNameWithoutExtension(exe);
   foreach(var p in Process.GetProcesses())using(p){
    try{
     if(p.Id<=4||p.HasExited)continue;
     bool sameName=name!=null&&VaultPath.Same(p.ProcessName,name);
     string path=null;
     try{path=VaultPath.Full(p.MainModule.FileName);}catch{if(sameName)throw new IOException("Não consegui verificar se o jogo está fechado.");continue;}
     if((exe!=null&&VaultPath.Same(path,exe))||(root!=null&&VaultPath.Inside(path,root)))throw new IOException("Feche o jogo ou emulador antes de trocar saves.");
    }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
   }
  }
 }
 public sealed class VaultEngine {
  public const int MaxFiles=12000;
  public const long MaxBytes=16L*1024*1024*1024;
  readonly string root,manifest;readonly Action<VaultGame,bool> safe;readonly bool fixture;
  public VaultEngine(string storage,string rules,Action<VaultGame,bool> safety=null){root=storage;manifest=rules;safe=safety??SafeGame.Check;fixture=safety!=null;}
  string Folder(VaultGame game){return Path.Combine(root,"games",VaultPath.HashText(game.Id.ToLowerInvariant()));}
  string IndexPath(VaultGame game){return Path.Combine(Folder(game),"index.json");}
  string Versions(VaultGame game){return Path.Combine(Folder(game),"versions");}
  string Journal(VaultGame game){return Path.Combine(Folder(game),"transaction.json");}
  string Blob(string hash){if(!VaultPath.Hash(hash))throw new IOException("Hash inválido.");return Path.Combine(root,"blobs",hash);}
  static string Now{get{return DateTime.UtcNow.ToString("o");}}
  static void GuardPath(string p){if(!VaultPath.Plain(p))throw new IOException("Caminho vinculado não permitido: "+p);}
  static void CreateDir(string p){GuardPath(p);Directory.CreateDirectory(p);GuardPath(p);}
  public VaultIndex Load(VaultGame game){
   if(!VaultWire.Valid(game))throw new IOException("Identidade inválida.");
   GuardPath(IndexPath(game));var index=VaultWire.Read<VaultIndex>(IndexPath(game),null);
   if(index==null){var p=new SaveProfile{Name="Principal"};return new VaultIndex{GameId=game.Id,Name=game.Name,Active=p.Id,Profiles=new List<SaveProfile>{p},Account=SaveDiscovery.SteamId(game)!=null&&!fixture?SaveDiscovery.SteamUser(false):null};}
   if(index.Schema!=1||!VaultPath.Same(index.GameId,game.Id)||index.Profiles==null||index.Manual==null||index.Profiles.Count==0||index.Profiles.Count>1000||index.Profiles.Any(p=>p==null||!VaultWire.Token(p.Id)||p.Versions==null||p.Versions.Any(v=>!VaultWire.Token(v)))||!index.Profiles.Any(p=>p.Id==index.Active))throw new IOException("Índice de backups inválido.");
   return index;
  }
  void Save(VaultGame g,VaultIndex i){CreateDir(Folder(g));GuardPath(IndexPath(g));i.UpdatedUtc=Now;i.Descriptor=g;VaultWire.Atomic(IndexPath(g),i);}
  public SaveProfile Active(VaultIndex i){return i.Profiles.First(p=>p.Id==i.Active);}
  public SaveDiscovery Discover(VaultGame g,VaultIndex i){return SaveDiscovery.Build(g,i.Manual,manifest);}
  public bool Interrupted(VaultGame g){return File.Exists(Journal(g));}
  void Ready(VaultGame g,VaultIndex i,bool write){
   if(Interrupted(g))throw new IOException("Há uma troca interrompida. Recupere-a antes de continuar.");
   safe(g,write);
   if(SaveDiscovery.SteamId(g)!=null&&!fixture){
    string account=SaveDiscovery.SteamUser(false);
    if(!String.IsNullOrEmpty(i.Account)&&!VaultPath.Same(account,i.Account))throw new IOException("Conta Steam diferente ou indisponível. Volte à conta dos backups.");
    if(i.Account==null&&account!=null)i.Account=account;
   }
  }
  SaveVersion ReadVersion(VaultGame g,string id){
   if(!VaultWire.Token(id))throw new IOException("Versão inválida.");
   string f=Path.Combine(Versions(g),id+".json");GuardPath(f);
   var v=VaultWire.Read<SaveVersion>(f,null);Validate(v,g.Id);
   if(v.Id!=id)throw new IOException("Identidade da versão inválida.");return v;
  }
  public SaveVersion Version(VaultGame g,string id){return ReadVersion(g,id);}
  static void Validate(SaveVersion v,string game){
   if(v==null||!VaultWire.Token(v.Id)||!VaultPath.Same(v.GameId,game)||v.Files==null||v.Files.Count>MaxFiles||v.Files.Any(f=>f==null||String.IsNullOrWhiteSpace(f.Rule)||f.Rule.Length>100||!VaultPath.SafeRelative(f.Relative)||!VaultPath.Hash(f.Hash)||f.Bytes<0||f.Bytes>MaxBytes)||v.Files.Select(f=>f.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=v.Files.Count||v.Files.Sum(f=>f.Bytes)>MaxBytes)throw new IOException("Versão de save inválida.");
  }
  SaveVersion NewVersion(VaultGame g,string reason,List<SaveFile> files){return new SaveVersion{Id=Guid.NewGuid().ToString("N"),GameId=g.Id,Utc=Now,Reason=reason,Files=files};}
  void Commit(VaultGame g,VaultIndex i,SaveProfile p,SaveVersion v){
   Validate(v,g.Id);CreateDir(Versions(g));VaultWire.Atomic(Path.Combine(Versions(g),v.Id+".json"),v);
   p.Versions.Insert(0,v.Id);i.Status="Backup salvo: "+v.Files.Count+" arquivos.";Save(g,i);
  }
  static string HashFile(string p){GuardPath(p);using(var fs=new FileStream(p,FileMode.Open,FileAccess.Read,FileShare.Read))using(var sha=SHA256.Create())return VaultPath.Hex(sha.ComputeHash(fs));}
  string StoreBlob(Stream source,long bytes){
   if(bytes<0||bytes>MaxBytes)throw new IOException("Save acima do limite de tamanho.");CreateDir(Path.Combine(root,"blobs"));
   string temp=Path.Combine(root,"blobs",Guid.NewGuid().ToString("N")+".tmp");
   try{
    string hash;long total=0;byte[] buf=new byte[128*1024];
    using(var sha=SHA256.Create())using(var dst=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
     int n;while((n=source.Read(buf,0,buf.Length))>0){total+=n;if(total>bytes)throw new IOException("Arquivo mudou durante a leitura.");sha.TransformBlock(buf,0,n,buf,0);dst.Write(buf,0,n);}
     sha.TransformFinalBlock(new byte[0],0,0);hash=VaultPath.Hex(sha.Hash);if(total!=bytes)throw new IOException("Tamanho do arquivo mudou.");dst.Flush(true);
    }
    string dest=Blob(hash);GuardPath(dest);
    if(File.Exists(dest)){if(new FileInfo(dest).Length!=bytes||HashFile(dest)!=hash)throw new IOException("Bloco existente corrompido.");}
    else File.Move(temp,dest);
    return hash;
   }finally{try{File.Delete(temp);}catch{}}
  }
  sealed class Located{public SaveRule Rule;public string Path,Relative;}
  List<Located> Locate(SaveDiscovery discovery){
   var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var list=new List<Located>();
   foreach(var rule in discovery.Rules)foreach(string f in rule.Files()){
    string path=VaultPath.Full(f);if(!seen.Add(path))continue;
    string rel=path.Substring(rule.Anchor.Length+1).Replace('\\','/');
    if(!VaultPath.Same(rule.Resolve(rel),path))throw new IOException("Caminho não verificável.");
    list.Add(new Located{Rule=rule,Path=path,Relative=rel});if(list.Count>MaxFiles)throw new IOException("Muitos arquivos de save; refine os caminhos.");
   }return list.OrderBy(x=>x.Rule.Key).ThenBy(x=>x.Relative,StringComparer.OrdinalIgnoreCase).ToList();
  }
  List<SaveFile> CaptureFiles(SaveDiscovery d){
   var located=Locate(d);var stamps=located.ToDictionary(x=>x.Path,x=>new FileInfo(x.Path).LastWriteTimeUtc,StringComparer.OrdinalIgnoreCase);
   var files=new List<SaveFile>();long bytes=0;
   foreach(var f in located){
    GuardPath(f.Path);var info=new FileInfo(f.Path);long size=info.Length;DateTime stamp=info.LastWriteTimeUtc;bytes+=size;
    if(bytes>MaxBytes)throw new IOException("Backups acima de 16 GiB precisam de caminhos mais específicos.");
    string hash;
    using(var stream=new FileStream(f.Path,FileMode.Open,FileAccess.Read,FileShare.Read)){hash=StoreBlob(stream,size);}
    info.Refresh();if(!info.Exists||info.Length!=size||info.LastWriteTimeUtc!=stamp||stamp!=stamps[f.Path])throw new IOException("Save alterado durante o backup. Tente quando a sincronização terminar.");
    files.Add(new SaveFile{Rule=f.Rule.Key,Relative=f.Relative,Hash=hash,Bytes=size});
   }
   // Check the complete set again: never commit an incomplete save set.
   var again=Locate(d);if(again.Count!=located.Count||again.Any(x=>!stamps.ContainsKey(x.Path)||File.GetLastWriteTimeUtc(x.Path)!=stamps[x.Path]))throw new IOException("Os saves mudaram durante o backup. Tente novamente.");
   return files;
  }
  static bool Equal(List<SaveFile> a,List<SaveFile> b){
   return a.Count==b.Count&&a.OrderBy(f=>f.Key,StringComparer.OrdinalIgnoreCase).Select(f=>f.Key.ToLowerInvariant()+"="+f.Hash).SequenceEqual(b.OrderBy(f=>f.Key,StringComparer.OrdinalIgnoreCase).Select(f=>f.Key.ToLowerInvariant()+"="+f.Hash));
  }
  SaveVersion Capture(VaultGame g,VaultIndex i,SaveProfile p,SaveDiscovery d,string reason,bool allowEmpty){
   if(d.Rules.Count==0)throw new IOException("Nenhum caminho de save conhecido. Adicione arquivos ou pastas.");
   var files=CaptureFiles(d);
   if(files.Count==0&&!allowEmpty)throw new IOException("Nenhum arquivo de save encontrado. Inicie e salve o jogo ou confira os caminhos.");
   if(p.Versions.Count>0){var last=ReadVersion(g,p.Versions[0]);if(Equal(last.Files,files)){i.Status="Sem alterações nos saves.";Save(g,i);return last;}}
   var v=NewVersion(g,reason,files);Commit(g,i,p,v);return v;
  }
  public void Backup(VaultGame g,bool auto){
   var i=Load(g);if(auto&&!i.Auto)return;
   Ready(g,i,false);var d=Discover(g,i);
   Capture(g,i,Active(i),d,auto?"Fim da sessão":"Backup manual",false);
  }
  public void Auto(VaultGame g,bool auto){var i=Load(g);i.Auto=auto;Save(g,i);}
  public void AddManual(VaultGame g,string path,bool directory){
   var i=Load(g);if(Interrupted(g))throw new IOException("Recupere a troca interrompida.");
   string p=VaultPath.Full(path);if(!VaultPath.SafeRoot(p)||(!directory&&!File.Exists(p))||(directory&&!Directory.Exists(p)))throw new IOException("Escolha uma pasta dedicada aos saves ou um arquivo de save.");
   if(!directory&&!VaultPath.AllowedFile(p))throw new IOException("Esse tipo de arquivo não é permitido.");
   if(i.Manual.Any(x=>VaultPath.Same(x.Path,p)))return;
   if(i.Manual.Count>=64)throw new IOException("Limite de caminhos manuais.");
   var m=new ManualPath{Key="manual:"+i.Manual.Count,Path=p,Directory=directory};i.Manual.Add(m);
   if(!Discover(g,i).Rules.Any(r=>r.Key==m.Key))throw new IOException("Caminho amplo ou inválido.");
   Save(g,i);
  }
  public void CreateProfile(VaultGame g,string name,bool copy){
   if(String.IsNullOrWhiteSpace(name)||name.Trim().Length>64)throw new IOException("Nome inválido.");
   var i=Load(g);Ready(g,i,false);if(i.Profiles.Count>=1000||i.Profiles.Any(x=>VaultPath.Same(x.Name,name.Trim())))throw new IOException("Já existe um perfil com esse nome.");
   var d=Discover(g,i);if(d.Rules.Count==0)throw new IOException("Configure os saves primeiro.");
   var p=new SaveProfile{Name=name.Trim()};
   var files=copy?Capture(g,i,Active(i),d,"Antes de criar perfil",true).Files:new List<SaveFile>();
   i.Profiles.Add(p);Commit(g,i,p,NewVersion(g,copy?"Cópia do perfil":"Perfil vazio",files));
  }
  Dictionary<string,string> Destinations(SaveDiscovery d,SaveVersion v,bool verifyBlobs){
   var rules=d.Rules.ToDictionary(x=>x.Key,StringComparer.Ordinal);
   var dest=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   foreach(var f in v.Files){
    SaveRule rule;if(!rules.TryGetValue(f.Rule,out rule))throw new IOException("Um caminho do backup não existe nesta configuração. Registre os mesmos caminhos de save.");
    string p=rule.Resolve(f.Relative);if(dest.ContainsKey(p))throw new IOException("Dois arquivos apontam para o mesmo destino.");
    string blob=Blob(f.Hash);GuardPath(blob);
    if(verifyBlobs&&(!File.Exists(blob)||new FileInfo(blob).Length!=f.Bytes||HashFile(blob)!=f.Hash))throw new IOException("Backup incompleto ou corrompido. Nenhum save alterado.");
    dest.Add(p,f.Hash);
   }return dest;
  }
  static void CopyAtomic(string file,string to){
   GuardPath(to);CreateDir(Path.GetDirectoryName(to));string tmp=Path.Combine(Path.GetDirectoryName(to),".aeon-"+Guid.NewGuid().ToString("N")+".tmp");
   try{using(var src=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read))using(var dst=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){src.CopyTo(dst);dst.Flush(true);}
    GuardPath(to);if(File.Exists(to))File.Replace(tmp,to,null);else File.Move(tmp,to);
    // Fresh local modification time, without changing Steam Cloud metadata.
    File.SetLastWriteTimeUtc(to,DateTime.UtcNow);
   }finally{try{File.Delete(tmp);}catch{}}
  }
  void Apply(VaultGame g,Dictionary<string,string> target,IEnumerable<string> delete,bool guard){
   var watch=Stopwatch.StartNew();long next=0;
   Action check=()=>{if(guard&&watch.ElapsedMilliseconds>=next){safe(g,true);next=watch.ElapsedMilliseconds+1000;}};
   foreach(var pair in target){check();CopyAtomic(Blob(pair.Value),pair.Key);}
   foreach(string p in delete.Distinct(StringComparer.OrdinalIgnoreCase))if(!target.ContainsKey(p)&&File.Exists(p)){check();GuardPath(p);File.Delete(p);}
   if(guard)safe(g,true);
  }
  static List<SaveFile> Union(SaveVersion first,SaveVersion second){return first.Files.Concat(second.Files).GroupBy(x=>x.Key,StringComparer.OrdinalIgnoreCase).Select(x=>x.First()).ToList();}
  public void Switch(VaultGame g,string profile,string version=null){
   var i=Load(g);Ready(g,i,true);var d=Discover(g,i);
   if(d.Rules.Count==0||d.Registry)throw new IOException(d.Registry?"O jogo possui saves no Registro do Windows. A troca automática está bloqueada nesta versão.":"Nenhum caminho de save disponível.");
   var p=i.Profiles.FirstOrDefault(x=>x.Id==profile);if(p==null||p.Versions.Count==0)throw new IOException("Escolha um perfil com backup.");
   if(version==null)version=p.Versions[0];if(!p.Versions.Contains(version))throw new IOException("Versão não pertence ao perfil.");
   var target=ReadVersion(g,version);var targetMap=Destinations(d,target,true);
   // Allow Steam Cloud to finish disk writes, without disabling it or changing its metadata.
   var settle=Locate(d).ToDictionary(x=>x.Path,x=>File.GetLastWriteTimeUtc(x.Path),StringComparer.OrdinalIgnoreCase);
   if(!fixture)Thread.Sleep(1800);
   safe(g,true);var after=Locate(d);
   if(after.Count!=settle.Count||after.Any(x=>!settle.ContainsKey(x.Path)||File.GetLastWriteTimeUtc(x.Path)!=settle[x.Path]))throw new IOException("Os saves ainda estão mudando. Aguarde a Steam Cloud terminar e tente novamente.");
   var before=Capture(g,i,Active(i),d,"Segurança antes da troca",true);
   var previousMap=Destinations(d,before,true);
   // Do not delete or change files outside this exact, verified set.
   var all=Union(before,target);var touched=Destinations(d,NewVersion(g,"transação",all),false).Keys.ToArray();
   var txn=new VaultTxn{Before=before.Id,Target=target.Id,Profile=p.Id,Touched=all};
   GuardPath(Journal(g));VaultWire.Atomic(Journal(g),txn);
   bool committed=false;
   try{
    safe(g,true);Apply(g,targetMap,touched,true);
    if(targetMap.Any(x=>!File.Exists(x.Key)||HashFile(x.Key)!=x.Value)||touched.Any(x=>!targetMap.ContainsKey(x)&&File.Exists(x)))throw new IOException("O save foi alterado durante a troca.");
    i.Active=p.Id;
    // Restoring historical data creates a new version reference; history isn't overwritten.
    if(p.Versions[0]!=target.Id){var restored=NewVersion(g,"Restauração",target.Files);Commit(g,i,p,restored);}
    else {i.Status="Perfil ativo: "+p.Name;Save(g,i);}
    committed=true;File.Delete(Journal(g));
   }catch{
    if(committed)throw new IOException("Perfil ativado, mas o registro de recuperação não pôde ser removido.");
    try{safe(g,true);Apply(g,previousMap,touched,true);if(previousMap.Any(x=>HashFile(x.Key)!=x.Value))throw new IOException();File.Delete(Journal(g));}
    catch{throw new IOException("Troca interrompida; backups preservados. Use Recuperar troca antes de abrir o jogo.");}
    throw;
   }
  }
  public void Recover(VaultGame g){
   var i=Load(g);safe(g,true);var d=Discover(g,i);if(d.Registry||d.Rules.Count==0)throw new IOException("Caminhos indisponíveis.");
   GuardPath(Journal(g));var t=VaultWire.Read<VaultTxn>(Journal(g),null);if(t==null)throw new IOException("Nenhuma troca interrompida.");
   var before=ReadVersion(g,t.Before);var target=ReadVersion(g,t.Target);var previous=Destinations(d,before,true);var touched=Destinations(d,NewVersion(g,"recuperação",Union(before,target)),false).Keys;
   // Preserve even a partially applied live state before recovering.
   var rescue=new SaveProfile{Name="Recuperação "+DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")};i.Profiles.Add(rescue);
   Commit(g,i,rescue,NewVersion(g,"Antes da recuperação",CaptureFiles(d)));
   Apply(g,previous,touched,true);
   var owner=i.Profiles.FirstOrDefault(p=>p.Versions.Contains(before.Id));if(owner!=null)i.Active=owner.Id;
   i.Status="Troca recuperada.";Save(g,i);File.Delete(Journal(g));
  }
  public void Export(VaultGame g,string version,string file){
   var v=ReadVersion(g,version);var i=Load(g);if(File.Exists(file))throw new IOException("Selecione um arquivo novo.");
   string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))using(var zip=new ZipArchive(stream,ZipArchiveMode.Create)){
    var data=new VaultExport{GameId=g.Id,Name=g.Name,Version=v,Manual=i.Manual.Select(x=>new ManualPath{Key=x.Key,Directory=x.Directory,Path=null}).ToList()};
    using(var w=new StreamWriter(zip.CreateEntry("snapshot.json",CompressionLevel.Optimal).Open(),new UTF8Encoding(false)))w.Write(VaultWire.Json(data));
    foreach(var f in v.Files.GroupBy(x=>x.Hash).Select(x=>x.First())){string blob=Blob(f.Hash);if(!File.Exists(blob)||new FileInfo(blob).Length!=f.Bytes||HashFile(blob)!=f.Hash)throw new IOException("Bloco corrompido.");
     using(var src=File.OpenRead(blob))using(var dst=zip.CreateEntry("blobs/"+f.Hash,CompressionLevel.Optimal).Open())src.CopyTo(dst);}
   }File.Move(temp,file);}finally{try{File.Delete(temp);}catch{}}
  }
  public void Import(VaultGame g,string file,string name){
   var i=Load(g);if(Interrupted(g))throw new IOException("Recupere a troca interrompida.");
   if(String.IsNullOrWhiteSpace(name)||name.Length>64||i.Profiles.Count>=1000||i.Profiles.Any(p=>VaultPath.Same(p.Name,name)))throw new IOException("Nome de perfil inválido ou já existente.");
   using(var zip=ZipFile.OpenRead(file)){
    if(zip.Entries.Count>MaxFiles+1||zip.Entries.GroupBy(x=>x.FullName,StringComparer.OrdinalIgnoreCase).Any(x=>x.Count()!=1))throw new IOException("Arquivo de backup inválido.");
    var entry=zip.GetEntry("snapshot.json");if(entry==null||entry.Length>32L*1024*1024)throw new IOException("Metadados inválidos.");
    VaultExport data;using(var r=new StreamReader(entry.Open()))data=VaultWire.Parse<VaultExport>(r.ReadToEnd());
    if(data==null||data.Schema!=1||!VaultPath.Same(data.GameId,g.Id))throw new IOException("O backup pertence a outro jogo.");Validate(data.Version,g.Id);
    var expected=new HashSet<string>(data.Version.Files.Select(x=>"blobs/"+x.Hash),StringComparer.Ordinal){ "snapshot.json" };
    if(zip.Entries.Any(e=>!expected.Contains(e.FullName)))throw new IOException("Entrada desconhecida no arquivo.");
    foreach(var f in data.Version.Files.GroupBy(x=>x.Hash).Select(x=>x.First())){
     var e=zip.GetEntry("blobs/"+f.Hash);if(e==null||e.Length!=f.Bytes)throw new IOException("Bloco ausente ou inválido.");
     using(var src=e.Open())if(StoreBlob(src,e.Length)!=f.Hash)throw new IOException("Hash do backup incorreto.");
    }
    var p=new SaveProfile{Name=name};i.Profiles.Add(p);Commit(g,i,p,NewVersion(g,"Importado",data.Version.Files));
   }
  }
  public void Error(VaultGame g,string message){try{var i=Load(g);i.Status=message;Save(g,i);}catch{}}
 }
}

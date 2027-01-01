using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace AeonHub {
 public sealed class Record { public string Path,Sha256; public long Bytes; }
 public sealed class Package { public string Id,Version,PackageName,PackageSha256; public long PackageBytes; public List<Record> Files; }
 public sealed class Catalog { public int Schema; public string Tag; public List<Package> Modules; }
 public sealed class Marker { public string Product,Version; public int LauncherProtocol,LibraryProtocol,VaultProtocol; public List<Record> Files; }
 public static class Core {
  public const string Version="0.2.2", Repo="https://github.com/kanon03447-bot/AEON";
  public static readonly string[] Ids={"Tracker","Audio","Launcher","Library","Vault","Hub"};
  public static readonly Dictionary<string,string[]> Runtime=new Dictionary<string,string[]>{
   {"Tracker",new[]{"AEONTracker.exe","AEONMonitor.exe","assets/tracker.ico","assets/monitor.ico","Version.txt","LEIA-ME.md"}},
   {"Launcher",new[]{"AEONLauncher.exe","assets/eclipse.png","assets/prints.png","assets/launcher.ico","Version.txt","LEIA-ME.md"}},
   {"Library",new[]{"AEONLibrary.exe","assets/library.ico","Version.txt","LEIA-ME.md"}},
   {"Vault",new[]{"AEONVault.exe","assets/vault.ico","assets/save-rules.jsonl","assets/MANIFEST-LICENSE.txt","Version.txt","LEIA-ME.md"}},
   {"Audio",new[]{"AEONAudio.exe","assets/audio.ico","extension/manifest.json","extension/worker.js","extension/player.html","extension/player.js","extension/offscreen.html","extension/popup.html","extension/popup.js","extension/style.css","extension/signal.wav","extension/icon16.png","extension/icon48.png","extension/icon128.png","Version.txt","LEIA-ME.md"}},
   {"Hub",new[]{"AEONHub.exe","Version.txt","LEIA-ME.md"}}
  };
  public static readonly string Root=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AEON");
  public static readonly string Programs=Path.Combine(Root,"Programs"),Data=Path.Combine(Root,"Hub");
  static JavaScriptSerializer JS(){return new JavaScriptSerializer{MaxJsonLength=2*1024*1024,RecursionLimit=32};}
  public static string Json(object x){return JS().Serialize(x);}
  public static T Read<T>(string p){Plain(p);if(!File.Exists(p)||new FileInfo(p).Length>2*1024*1024)throw new IOException("Arquivo ausente ou invalido.");return JS().Deserialize<T>(File.ReadAllText(p));}
  public static bool HashText(string s){return s!=null&&s.Length==64&&s.All(c=>"0123456789abcdefABCDEF".IndexOf(c)>=0);}
  public static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
  public static bool ValidRel(string s){
   if(String.IsNullOrWhiteSpace(s)||s.Length>240||s.StartsWith("/")||s.Contains("//")||s.Any(c=>!(Char.IsLetterOrDigit(c)&&c<128)&&"_. /-".IndexOf(c)<0))return false;
   foreach(var p in s.Split('/'))if(p=="."||p==".."||p.TrimEnd(' ','.')!=p||System.Text.RegularExpressions.Regex.IsMatch(p,@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase))return false;
   return true;
  }
  public static void Plain(string p){
   for(string n=Path.GetFullPath(p);!String.IsNullOrEmpty(n);n=Path.GetDirectoryName(n))
    if((File.Exists(n)||Directory.Exists(n))&&(File.GetAttributes(n)&FileAttributes.ReparsePoint)!=0)throw new IOException("Caminho vinculado: "+n);
  }
  public static string Sha(string p){Plain(p);using(var fs=File.OpenRead(p))using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(fs)).Replace("-","");}
  public static void Check(string p,Record r){Plain(p);if(!File.Exists(p)||new FileInfo(p).Length!=r.Bytes||!Same(Sha(p),r.Sha256))throw new IOException("Integridade divergente: "+r.Path);}
  public static void Validate(Catalog c){
   if(c==null||c.Schema!=2||c.Tag==null||!System.Text.RegularExpressions.Regex.IsMatch(c.Tag,@"\Aaeon-[0-9a-f]{40}\z")||c.Modules==null||c.Modules.Count!=Ids.Length)throw new IOException("Catalogo da release invalido.");
   var seen=new HashSet<string>(StringComparer.Ordinal);
   foreach(var m in c.Modules){
    System.Version v;
    if(m==null||!Ids.Contains(m.Id)||!seen.Add(m.Id)||!System.Version.TryParse(m.Version,out v)||v.Build<0||v.Revision>=0||m.PackageName!="AEON-"+m.Id+"-v"+m.Version+".zip"||!HashText(m.PackageSha256)||m.PackageBytes<1||m.PackageBytes>134217728||m.Files==null||m.Files.Count!=Runtime[m.Id].Length)throw new IOException("Modulo invalido.");
    var paths=new HashSet<string>(StringComparer.Ordinal);long bytes=0;
    foreach(var f in m.Files){
     if(f==null||!ValidRel(f.Path)||!Runtime[m.Id].Contains(f.Path)||!paths.Add(f.Path)||!HashText(f.Sha256)||f.Bytes<1||f.Bytes>33554432)throw new IOException("Arquivo inesperado.");
     bytes+=f.Bytes;
    }
    if(bytes>134217728)throw new IOException("Pacote excede o limite.");
   }
  }
  static bool Host(Uri u){return u!=null&&u.Scheme=="https"&&u.IsDefaultPort&&String.IsNullOrEmpty(u.UserInfo)&&new[]{"github.com","release-assets.githubusercontent.com","objects.githubusercontent.com","github-releases.githubusercontent.com"}.Contains(u.Host);}
  public static void Download(string url,string p,long limit){
   Plain(p);Uri uri=new Uri(url);
   ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
   for(int i=0;i<6;i++){
    if(!Host(uri))throw new IOException("Origem de download nao autorizada.");
    var req=(HttpWebRequest)WebRequest.Create(uri);req.AllowAutoRedirect=false;req.UserAgent="AEON Hub/"+Version;req.Timeout=30000;req.ReadWriteTimeout=30000;
    using(var rsp=(HttpWebResponse)req.GetResponse()){
     int status=(int)rsp.StatusCode;
     if(status>=300&&status<400){string loc=rsp.Headers["Location"];if(String.IsNullOrEmpty(loc))throw new IOException("Redirecionamento invalido.");uri=new Uri(uri,loc);continue;}
     if(status!=200||rsp.ContentLength>limit)throw new IOException("Download invalido.");
     using(var src=rsp.GetResponseStream())using(var dst=new FileStream(p,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
      byte[] b=new byte[65536];int n;long total=0;while((n=src.Read(b,0,b.Length))>0){total+=n;if(total>limit)throw new IOException("Download excede o limite.");dst.Write(b,0,n);}dst.Flush(true);
     }return;
    }
   }throw new IOException("Muitos redirecionamentos.");
  }
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern SafeFileHandle CreateFile(string name,uint access,uint share,IntPtr security,uint disposition,uint flags,IntPtr template);
  public static void MarkInternet(string p){
   // Retain Internet zone information after extracting the downloaded file.
   if(Environment.OSVersion.Platform==PlatformID.Win32NT){
    using(var h=CreateFile(p+":Zone.Identifier",0x40000000,0,IntPtr.Zero,2,0x80,IntPtr.Zero)){
     if(h.IsInvalid)throw new IOException("Nao foi possivel preservar a zona de Internet.");
     byte[] b=Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\nHostUrl="+Repo+"\r\n");
     using(var f=new FileStream(h,FileAccess.Write)){f.Write(b,0,b.Length);f.Flush(true);}
    }
   }
  }
  public static void Atomic(string p,string value){
   Plain(p);Directory.CreateDirectory(Path.GetDirectoryName(p));string tmp=p+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{File.WriteAllText(tmp,value,new UTF8Encoding(false));if(File.Exists(p))File.Replace(tmp,p,null);else File.Move(tmp,p);}finally{if(File.Exists(tmp))File.Delete(tmp);}
  }
  public static Catalog Refresh(){
   Plain(Data);Directory.CreateDirectory(Data);string tmp=Path.Combine(Data,Guid.NewGuid().ToString("N")+".json");
   try{Download(Repo+"/releases/latest/download/aeon-runtime.json",tmp,2*1024*1024);var c=Read<Catalog>(tmp);Validate(c);Atomic(Path.Combine(Data,"runtime-catalog.json"),Json(c));return c;}finally{if(File.Exists(tmp))File.Delete(tmp);}
  }
  public static Catalog Cached(){try{var c=Read<Catalog>(Path.Combine(Data,"runtime-catalog.json"));Validate(c);return c;}catch{return null;}}
  public static bool NeedsUpdate(Package m,Marker installed,string runningHubVersion){
   if(m==null)return false;
   string version=installed==null?(m.Id=="Hub"?runningHubVersion:null):installed.Version;
   return version!=null&&new System.Version(version)<new System.Version(m.Version);
  }
  public static string Folder(string id){if(!Ids.Contains(id))throw new IOException("Modulo invalido.");return Path.Combine(Programs,id);}
  public static Marker Installed(string id){return InstalledAt(id,Folder(id));}
  internal static Marker InstalledAt(string id,string dir){
   try{Plain(dir);
    string marker=Path.Combine(dir,"aeon-install.json");
    if(File.Exists(marker)){var m=Read<Marker>(marker);System.Version v;if(m.Product=="AEON."+id&&System.Version.TryParse(m.Version,out v))return m;return null;}
    if(id=="Audio"){
     string p=Path.Combine(dir,"aeon-audio-install.txt"),exe=Path.Combine(dir,"AEONAudio.exe");Plain(p);Plain(exe);
     if(!File.Exists(p)||!File.Exists(exe)||FileVersionInfo.GetVersionInfo(exe).ProductName!="AEON Audio")return null;
     string s=File.ReadAllText(p).Trim();System.Version v;if(s.StartsWith("AEON Audio ")&&System.Version.TryParse(s.Substring(11),out v))return new Marker{Product="AEON.Audio",Version=v.ToString(),Files=null};
    }
   }catch{}return null;
  }
  public static string Prepare(Catalog c,Package m,string work){
   Validate(c);if(!c.Modules.Contains(m))throw new IOException("Pacote fora do catalogo.");
   Plain(work);Directory.CreateDirectory(work);string zip=Path.Combine(work,m.PackageName),stage=Path.Combine(work,"stage");
   Download(Repo+"/releases/download/"+c.Tag+"/"+m.PackageName,zip,m.PackageBytes);
   Check(zip,new Record{Path=m.PackageName,Bytes=m.PackageBytes,Sha256=m.PackageSha256});MarkInternet(zip);
   Extract(m,zip,stage,true);return stage;
  }
  public static void Extract(Package m,string zip,string stage,bool mark){
   Plain(zip);Plain(stage);Directory.CreateDirectory(stage);
   var expected=m.Files.ToDictionary(x=>"AEON-"+m.Id+"/"+x.Path,StringComparer.Ordinal);
   var seen=new HashSet<string>(StringComparer.Ordinal);
   using(var z=ZipFile.OpenRead(zip)){
    foreach(var e in z.Entries){
     Record rec;
     if(!expected.TryGetValue(e.FullName,out rec)||!seen.Add(e.FullName)||e.Length!=rec.Bytes||((uint)e.ExternalAttributes&0xf0000000U)==0xa0000000U)throw new IOException("Entrada ZIP inesperada.");
     if(!ValidRel(rec.Path))throw new IOException("Caminho invalido.");
     string dest=Path.Combine(stage,rec.Path.Replace('/',Path.DirectorySeparatorChar));Plain(dest);Directory.CreateDirectory(Path.GetDirectoryName(dest));
     using(var input=e.Open())using(var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
      byte[] b=new byte[65536];int n;long total=0;while((n=input.Read(b,0,b.Length))>0){total+=n;if(total>rec.Bytes)throw new IOException("Entrada excede tamanho.");output.Write(b,0,n);}
     }
     Check(dest,rec);if(mark)MarkInternet(dest);
    }
   }
   if(seen.Count!=expected.Count||File.ReadAllText(Path.Combine(stage,"Version.txt")).Trim()!=m.Version)throw new IOException("Pacote incompleto.");
  }
  static bool Running(string proc){
   foreach(var p in Process.GetProcessesByName(proc))using(p){try{if(!p.HasExited&&p.SessionId==Process.GetCurrentProcess().SessionId)return true;}catch{return true;}}
   return false;
  }
  public sealed class TrackerStatus {public bool TrackerOnline;public string UpdatedUtc;public List<object> Games;}
  public static bool IdleSnapshot(TrackerStatus s,DateTime now){
   DateTime stamp;
   return s!=null&&s.TrackerOnline&&s.Games!=null&&s.Games.Count==0&&DateTime.TryParse(s.UpdatedUtc,null,System.Globalization.DateTimeStyles.RoundtripKind,out stamp)&&Math.Abs((now-stamp.ToUniversalTime()).TotalSeconds)<=25;
  }
  public sealed class Maintenance:IDisposable {
   readonly Dictionary<string,List<Process>> processes=new Dictionary<string,List<Process>>();
   readonly HashSet<string> restore=new HashSet<string>();
   readonly string[] names={"Tracker","Monitor","Launcher","Library","Vault","Audio"};
   bool closing;
   public readonly List<string> Warnings=new List<string>();
   static string Module(string name){return name=="Monitor"?"Tracker":name;}
   static string Executable(string name){return Path.Combine(Folder(Module(name)),"AEON"+name+".exe");}
   public Maintenance(){
    try{
     foreach(var name in names){
      var group=new List<Process>();processes[name]=group;
      foreach(var p in Process.GetProcessesByName("AEON"+name)){
       try{
        if(p.SessionId!=Process.GetCurrentProcess().SessionId||p.HasExited){p.Dispose();continue;}
        if(!Same(Path.GetFullPath(p.MainModule.FileName),Path.GetFullPath(Executable(name))))throw new IOException("Instancia "+name+" fora da instalacao gerenciada; feche-a manualmente.");
        if(Installed(Module(name))==null)throw new IOException("Instalacao ativa nao reconhecida: "+name);
        group.Add(p);
        if(name=="Tracker"||name=="Audio"||p.MainWindowHandle!=IntPtr.Zero)restore.Add(name);
       }catch{p.Dispose();throw;}
      }
     }
     if(processes["Tracker"].Count>0){
      TrackerStatus state;
      try{state=Read<TrackerStatus>(Path.Combine(Root,"Tracker","state.json"));}catch{throw new IOException("Tracker sem estado atualizado. Aguarde e tente novamente.");}
      if(!IdleSnapshot(state,DateTime.UtcNow))throw new IOException("Feche os jogos ou aguarde o Tracker confirmar que nao ha jogo ativo.");
     }
    }catch{Dispose();throw;}
   }
   static string Signal(string name){
    if(name=="Tracker")return "AEONTrackerStop_";
    if(name=="Audio")return "AEONModuleStop_Audio_";
    if(name=="Library")return "AEONLibraryStop_";
    return null;
   }
   public void CloseModules(){
    closing=true;
    foreach(var name in names){
     var group=processes[name];if(group.All(p=>p.HasExited))continue;
     string signal=Signal(name);
     if(signal!=null)try{using(var ev=EventWaitHandle.OpenExisting("Local\\"+signal+Sid()))ev.Set();}catch(WaitHandleCannotBeOpenedException){}
     foreach(var p in group)if(!p.HasExited&&p.MainWindowHandle!=IntPtr.Zero)p.CloseMainWindow();
     foreach(var p in group)if(!p.HasExited&&!p.WaitForExit(20000))throw new IOException("AEON "+name+" ainda ocupado. Nada foi forcado; tente novamente depois.");
    }
   }
   public void Dispose(){
    if(closing){
     foreach(var name in names){
      if(!restore.Contains(name)||Running("AEON"+name))continue;
      // Tracker owns managed Audio; it will reopen it if Opera is active.
      if(name=="Audio"&&restore.Contains("Tracker"))continue;
      if(name=="Launcher")continue;
      try{
       string id=Module(name);Verified(id);
       string exe=name=="Launcher"?Executable("Tracker"):Executable(name);
       string args=name=="Tracker"?(restore.Contains("Launcher")?"--launcher":"--quiet"):"";
       Process.Start(new ProcessStartInfo(exe,args){WorkingDirectory=Folder(name=="Launcher"?"Tracker":id),UseShellExecute=true});
      }catch(Exception e){Warnings.Add("Nao foi possivel reabrir "+name+": "+e.Message);}
     }
     closing=false;
    }
    foreach(var group in processes.Values)foreach(var p in group)p.Dispose();
   }
  }
  public static bool AudioBrowserOpen(){return Running("opera")||Running("opera_gx");}
  public static void EnsureIdle(string id){
   if(id=="Hub"){foreach(var p in Process.GetProcessesByName("AEONHub"))using(p){if(p.Id!=Process.GetCurrentProcess().Id&&!p.HasExited&&p.SessionId==Process.GetCurrentProcess().SessionId)throw new IOException("Feche a outra janela do Hub.");}}
   if(id!="Hub"&&Running("AEONTracker"))throw new IOException("Feche o Tracker pela bandeja e termine os jogos antes de instalar ou remover.");
   if(id=="Tracker"&&Running("AEONMonitor"))throw new IOException("Feche o painel do Tracker.");
   if(id!="Hub"&&Running("AEON"+id))throw new IOException("Feche o AEON "+id+".");
   if(id=="Audio"&&AudioBrowserOpen())throw new IOException("Feche o Opera antes de atualizar a extensao.");
  }
  public static void Verified(string id){
   var m=Installed(id);if(m==null||m.Files==null||m.Files.Count==0)throw new IOException("Instalacao antiga sem inventario. Atualize para verificar os arquivos.");
   foreach(var f in m.Files){string rel=f.Path.Replace('\\','/');if(!ValidRel(rel)||!HashText(f.Sha256))throw new IOException("Marcador invalido.");
    string p=Path.Combine(Folder(id),rel.Replace('/',Path.DirectorySeparatorChar));if(!File.Exists(p)||!Same(Sha(p),f.Sha256))throw new IOException("Arquivo divergente: "+rel);}
  }
  static Marker NewMarker(Package m){return new Marker{Product="AEON."+m.Id,Version=m.Version,Files=m.Files,LauncherProtocol=(m.Id=="Tracker"||m.Id=="Launcher")?1:0,LibraryProtocol=m.Id=="Library"?1:0,VaultProtocol=m.Id=="Vault"?1:0};}
  static void AudioMarker(string stage,Package m){
   if(m.Id=="Audio"){File.WriteAllText(Path.Combine(stage,"aeon-audio-install.txt"),"AEON Audio "+m.Version);File.WriteAllText(Path.Combine(stage,"aeon-module.json"),"{\"Schema\":1,\"Id\":\"Audio\",\"Applications\":[\"opera\",\"opera-gx\"]}");}
  }
  // Swap only the Programs directory. The data directory is never moved or deleted.
  public static string Swap(string target,string stage,Marker old){
   Plain(target);Plain(stage);string retired=null;
   if(Directory.Exists(target)){
    if(old==null)throw new IOException("Pasta existente nao reconhecida; nada foi alterado.");
    retired=target+"-retired-"+Guid.NewGuid().ToString("N");Directory.Move(target,retired);
   }
   try{Directory.Move(stage,target);}catch{if(retired!=null&&!Directory.Exists(target))Directory.Move(retired,target);throw;}
   return retired;
  }
  internal static bool Cleanup(string dir,Marker old,Package replacement){
   // Never delete unknown/modified files; leave the retired directory if necessary.
   if(dir==null||!Directory.Exists(dir))return true;
   if(old==null)return false;
   try{
    Plain(dir);
    var records=old.Files??new List<Record>();
    foreach(var f in records){
     string rel=f.Path.Replace('\\','/');if(!ValidRel(rel)||!HashText(f.Sha256))continue;
     string p=Path.Combine(dir,rel.Replace('/',Path.DirectorySeparatorChar));Plain(p);
     if(File.Exists(p)&&Same(Sha(p),f.Sha256))File.Delete(p);
    }
    // Legacy Audio has no file inventory. Remove only its recognized executable and byte-identical known package files.
    if(old.Product=="AEON.Audio"&&old.Files==null){
     string exe=Path.Combine(dir,"AEONAudio.exe"),legacy=Path.Combine(dir,"aeon-audio-install.txt");Plain(exe);Plain(legacy);
     if(File.Exists(exe)&&File.Exists(legacy)&&File.ReadAllText(legacy).Trim()=="AEON Audio "+old.Version&&FileVersionInfo.GetVersionInfo(exe).ProductName=="AEON Audio")File.Delete(exe);
     if(replacement!=null)foreach(var f in replacement.Files){string p=Path.Combine(dir,f.Path.Replace('/',Path.DirectorySeparatorChar));Plain(p);if(File.Exists(p)&&Same(Sha(p),f.Sha256))File.Delete(p);}
    }
    // Keep the inventory when unrecognized files remain, so later cleanup is still possible.
    TrimEmpty(dir);
    if(!Directory.Exists(dir))return true;
    var known=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"aeon-install.json","aeon-audio-install.txt","aeon-module.json"};
    if(Directory.GetFileSystemEntries(dir).All(p=>File.Exists(p)&&known.Contains(Path.GetFileName(p)))){
     foreach(var name in known){string p=Path.Combine(dir,name);Plain(p);if(File.Exists(p))File.Delete(p);}
     TrimEmpty(dir);
    }
   }catch{}
   return !Directory.Exists(dir);
  }
  static List<string> CleanupRetired(string id,Package replacement,string justRetired,Marker old){
   var remains=new List<string>();
   if(justRetired!=null&&!Cleanup(justRetired,old,replacement))remains.Add(justRetired);
   if(!Directory.Exists(Programs))return remains;
   string[] dirs;try{dirs=Directory.GetDirectories(Programs,id+"-retired-*");}catch{return remains;}
   foreach(var dir in dirs){
    if(Same(dir,justRetired)||!System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(dir),"^"+id+"-retired-[0-9a-f]{32}$"))continue;
    var marker=InstalledAt(id,dir);
    if(!Cleanup(dir,marker,replacement))remains.Add(dir);
   }
   return remains;
  }
  static void TrimEmpty(string dir){Plain(dir);foreach(var child in Directory.GetDirectories(dir)){try{TrimEmpty(child);}catch{}}if(!Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir);}
  static string Sid(){return WindowsIdentity.GetCurrent().User.Value;}
  public static List<string> Install(Package m,string stage){
   string target=Folder(m.Id);Plain(target);
   using(var guard=new Mutex(false,"Local\\AEON"+m.Id+"Installer_"+Sid())){
    bool held=false;try{try{held=guard.WaitOne(0);}catch(AbandonedMutexException){held=true;}if(!held)throw new IOException("Outro instalador esta em andamento.");
     EnsureIdle(m.Id);var old=Installed(m.Id);if(old!=null&&new System.Version(old.Version)>new System.Version(m.Version))throw new IOException("Nao e permitido rebaixar a versao.");
     foreach(var f in m.Files)Check(Path.Combine(stage,f.Path.Replace('/',Path.DirectorySeparatorChar)),f);
     if(Directory.GetFiles(stage,"*",SearchOption.AllDirectories).Length!=m.Files.Count)throw new IOException("Arquivos extras no pacote.");
     AudioMarker(stage,m);Atomic(Path.Combine(stage,"aeon-install.json"),Json(NewMarker(m)));
     string retired=Swap(target,stage,old);
     try{
      var installed=Installed(m.Id);if(installed==null||installed.Version!=m.Version)throw new IOException("A versao instalada nao foi confirmada.");
      Verified(m.Id);
     }catch{
      Directory.Move(target,stage);if(retired!=null)Directory.Move(retired,target);throw;
     }
     var remains=CleanupRetired(m.Id,m,retired,old);
     if(m.Id=="Audio")try{using(var ev=EventWaitHandle.OpenExisting("Local\\AEONModulesChanged_"+Sid()))ev.Set();}catch{}
     return remains;
    }finally{if(held)guard.ReleaseMutex();}
   }
  }
  public static void Remove(string id){
   if(!new[]{"Launcher","Library","Vault"}.Contains(id))throw new IOException("Remocao manual neste modulo.");
   using(var guard=new Mutex(false,"Local\\AEON"+id+"Installer_"+Sid())){
    bool held=false;try{try{held=guard.WaitOne(0);}catch(AbandonedMutexException){held=true;}if(!held)throw new IOException("Instalador ativo.");
     EnsureIdle(id);var old=Installed(id);if(old==null)throw new IOException("Instalacao nao reconhecida.");Verified(id);
     string target=Folder(id),retired=target+"-retired-"+Guid.NewGuid().ToString("N");Directory.Move(target,retired);Cleanup(retired,old,null);
    }finally{if(held)guard.ReleaseMutex();}
   }
  }
  public static bool Startup(){try{using(var k=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))return k!=null&&k.GetValue("AEONTracker")!=null;}catch{return false;}}
  public static void SetStartup(bool yes){using(var k=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")){if(yes){if(Installed("Tracker")==null)throw new IOException("Tracker nao instalado.");k.SetValue("AEONTracker","\""+Path.Combine(Folder("Tracker"),"AEONTracker.exe")+"\" --quiet");}else k.DeleteValue("AEONTracker",false);}}
  public static void FinishWork(string work,Package m){
   try{
    Plain(work);string zip=Path.Combine(work,m.PackageName);
    Check(zip,new Record{Path=m.PackageName,Bytes=m.PackageBytes,Sha256=m.PackageSha256});File.Delete(zip);
    if(!Directory.EnumerateFileSystemEntries(work).Any())Directory.Delete(work);
   }catch{}
  }
  public static string Work(){Plain(Data);Directory.CreateDirectory(Data);string p=Path.Combine(Data,"job-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(p);return p;}
 }
}

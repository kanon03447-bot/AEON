using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Principal;
using System.Threading;
using System.Web.Script.Serialization;
namespace Aeon {
 public sealed class VaultGame {
  public string Id,Name,Exe,Root,Rom,Emulator,SessionId;
 }
 public sealed class VaultRequest {
  public int Protocol=1;public string Mode,Action,Profile,Version;public List<VaultGame> Games=new List<VaultGame>();
 }
 public sealed class VaultPanelVersion {public string Id,Utc,Reason;public long Bytes;}
 public sealed class VaultPanelProfile {public string Id,Name;public int Count;public List<VaultPanelVersion> Versions=new List<VaultPanelVersion>();}
 public sealed class VaultPanelReply {
  public string GameId,Active,Status,Error;public bool Auto,Interrupted,Registry;public int Paths;
  public List<VaultPanelProfile> Profiles=new List<VaultPanelProfile>();
 }
 public static class VaultWire {
  public static readonly string Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AEON");
  public static readonly string Root=Path.Combine(Home,"Vault");
  public static readonly string ProgramRoot=Path.Combine(Home,"Programs","Vault");
  public static readonly string Exe=Path.Combine(ProgramRoot,"AEONVault.exe");
  public static string Requests{get{return Path.Combine(Root,"requests");}}
  public static string MutexName{get{return "Local\\AEONVaultData_"+WindowsIdentity.GetCurrent().User.Value;}}
  public static string InstallerName{get{return "Local\\AEONVaultInstaller_"+WindowsIdentity.GetCurrent().User.Value;}}
  public static bool Token(string s){Guid g;return s!=null&&Guid.TryParseExact(s,"N",out g);}
  public static bool Valid(VaultGame g){return g!=null&&!String.IsNullOrWhiteSpace(g.Id)&&g.Id.Length<=2048&&!String.IsNullOrWhiteSpace(g.Name)&&g.Name.Length<=512;}
  static JavaScriptSerializer Serializer(){return new JavaScriptSerializer{MaxJsonLength=64*1024*1024,RecursionLimit=64};}
  public static string Json(object value){return Serializer().Serialize(value);}
  public static T Parse<T>(string value){return Serializer().Deserialize<T>(value);}
  public static T Read<T>(string path,T fallback){if(!File.Exists(path))return fallback;using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){if(f.Length>64*1024*1024)throw new IOException("Arquivo grande demais.");using(var r=new StreamReader(f))return Parse<T>(r.ReadToEnd());}}
  public static void Atomic(string path,object value){
   Directory.CreateDirectory(Path.GetDirectoryName(path));string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))using(var w=new StreamWriter(f,new System.Text.UTF8Encoding(false))){w.Write(Json(value));w.Flush();f.Flush(true);}
    if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
   }finally{try{File.Delete(tmp);}catch{}}
  }
  sealed class Marker{public string Product;public int VaultProtocol;}
  public static bool Installed(){
   try{var marker=Path.Combine(ProgramRoot,"aeon-install.json");
    if(!File.Exists(marker)||!File.Exists(Exe)||new FileInfo(marker).Length>131072)return false;
    foreach(string p in new[]{ProgramRoot,marker,Exe})if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return false;
    var m=Read<Marker>(marker,null);return m!=null&&m.Product=="AEON.Vault"&&m.VaultProtocol==1&&FileVersionInfo.GetVersionInfo(Exe).ProductName=="AEON Vault";
   }catch{return false;}
  }
  public static bool PanelSupported(){
   try{return Installed()&&System.Reflection.AssemblyName.GetAssemblyName(Exe).Version>=new Version(0,1,1,0);}catch{return false;}
  }
  public static bool PanelValid(VaultRequest r){
   if(r==null||r.Protocol!=1||r.Mode!="panel"||r.Games==null||r.Games.Count!=1||!Valid(r.Games[0]))return false;
   if(r.Action=="list"||r.Action=="backup"||r.Action=="create"||r.Action=="toggle")return true;
   if(r.Action=="activate")return Token(r.Profile);
   return r.Action=="restore"&&Token(r.Profile)&&Token(r.Version);
  }
  public static string ReplyPath(string token){if(!Token(token))throw new IOException("Identificador inválido.");return Path.Combine(Requests,token+".reply.json");}
  public static Process Launch(VaultRequest request){string token;return Launch(request,out token);}
  public static Process Launch(VaultRequest request,out string token){
   token=null;
   if(request==null||request.Protocol!=1||((request.Mode!="auto"&&request.Mode!="ui")&&!PanelValid(request))||request.Games==null||request.Games.Count==0||request.Games.Count>128||request.Games.Exists(g=>!Valid(g)))return null;
   using(var guard=new Mutex(false,InstallerName)){
    bool held=false;try{try{held=guard.WaitOne(0);}catch(AbandonedMutexException){held=true;}
     if(!held||!Installed()||(request.Mode=="panel"&&!PanelSupported()))return null;
     string key=Guid.NewGuid().ToString("N"),file=Path.Combine(Requests,key+".json");
     Atomic(file,request);
     try{var p=Process.Start(new ProcessStartInfo(Exe,key){UseShellExecute=false,WorkingDirectory=ProgramRoot});token=key;return p;}
     catch{try{File.Delete(file);}catch{}throw;}
    }finally{if(held)guard.ReleaseMutex();}
   }
  }
 }
}

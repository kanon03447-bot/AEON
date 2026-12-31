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
  public int Protocol=1;public string Mode;public List<VaultGame> Games=new List<VaultGame>();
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
  public static Process Launch(VaultRequest request){
   if(request==null||request.Protocol!=1||(request.Mode!="auto"&&request.Mode!="ui")||request.Games==null||request.Games.Count==0||request.Games.Count>128||request.Games.Exists(g=>!Valid(g)))return null;
   using(var guard=new Mutex(false,InstallerName)){
    bool held=false;try{try{held=guard.WaitOne(0);}catch(AbandonedMutexException){held=true;}
     if(!held||!Installed())return null;
     string key=Guid.NewGuid().ToString("N"),file=Path.Combine(Requests,key+".json");
     Atomic(file,request);
     try{return Process.Start(new ProcessStartInfo(Exe,key){UseShellExecute=false,WorkingDirectory=ProgramRoot});}
     catch{try{File.Delete(file);}catch{}throw;}
    }finally{if(held)guard.ReleaseMutex();}
   }
  }
 }
}

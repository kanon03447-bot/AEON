using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AeonAudio {
 static class Installer {
  const string Product="AEON Audio";
  const string Marker="aeon-audio-install.txt";
  static readonly string[] OldHashes={
   "BDDAD63C2E86E6DBC29169C57AB54CC51B1B92136B6C796FA16A5E64E359F5BC",
   "E44A0FF3FB667E839B3E864E27A0BBDA6C1AE6231AA55B557CBEEA535807D58A",
   "71CF83E05EAB62B172CF12E0529904A60B97088D3DB7ADB5CAEA04D2CE41D282",
   "6FF7512ABCDF929B3F2E39B7FD2445D573C983313D21E9C7BF889C435CEFF01E",
   "D0E012740EF14CDBB554C7EF39AB451BA79B8CCB15C525E65048DF1E7BEBBFFB"
  };
  static string Full(string x){return Path.GetFullPath(x).TrimEnd(Path.DirectorySeparatorChar);}
  static bool Same(string a,string b){return String.Equals(Full(a),Full(b),StringComparison.OrdinalIgnoreCase);}
  static bool Recognized(string path,string source,string target){
   try{
    if(!String.Equals(Path.GetFileName(path),"AEONAudio.exe",StringComparison.OrdinalIgnoreCase))return false;
    string folder=Path.GetDirectoryName(path);
    var info=FileVersionInfo.GetVersionInfo(path);
    if(Same(folder,target)&&File.Exists(Path.Combine(target,Marker))&&info.ProductName==Product)return true;
    if(Same(folder,source)&&AssemblyName.GetAssemblyName(path).Name=="AEONAudio")return true;
    var src=Path.Combine(folder,"src","Audio.cs");
    if(!File.Exists(src))return false;
    string hash;using(var sha=SHA256.Create())using(var fs=File.OpenRead(src))hash=BitConverter.ToString(sha.ComputeHash(fs)).Replace("-","");
    foreach(var h in OldHashes)if(hash==h&&AssemblyName.GetAssemblyName(path).Name=="AEONAudio")return true;
   }catch{}
   return false;
  }
  static void RemoveObsolete(string path,string hash){
   try{
    if(!File.Exists(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return;
    string actual;using(var sha=SHA256.Create())using(var fs=File.OpenRead(path))actual=BitConverter.ToString(sha.ComputeHash(fs)).Replace("-","");
    if(actual==hash)File.Delete(path);
   }catch{}
  }
  public static int Run(){
   string source=Full(AppDomain.CurrentDomain.BaseDirectory);
   string target=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AEON","Programs","Audio");
   string exe=Path.Combine(target,"AEONAudio.exe"), next=Path.Combine(target,"AEONAudio.next.exe"),backup=Path.Combine(target,"AEONAudio.previous.exe");
   var old=new List<Process>();bool swapped=false,retired=false;
   string sid=System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
   using(var mux=new Mutex(false,"Local\\AEONAudioInstaller_"+sid)){
    bool locked;
    try{locked=mux.WaitOne(3000);}catch(AbandonedMutexException){locked=true;}
    if(!locked){MessageBox.Show("Já existe uma instalação do AEON Audio em andamento.",Product);return 1;}
    try{
     string[] files={"manifest.json","worker.js","player.html","player.js","offscreen.html","popup.html","popup.js","style.css","signal.wav","icon16.png","icon48.png","icon128.png"};
     foreach(var f in files)if(!File.Exists(Path.Combine(source,"extension",f)))throw new IOException("Arquivo do pacote ausente: "+f);
     if(Directory.Exists(target)&&(File.GetAttributes(target)&FileAttributes.ReparsePoint)!=0)throw new IOException("Pasta de destino é um link. Instalação cancelada.");
     if(File.Exists(exe)&&!Recognized(exe,source,target))throw new IOException("Executável não reconhecido no destino. Nenhum arquivo foi substituído.");
     int session=Process.GetCurrentProcess().SessionId;
     foreach(var p in Process.GetProcessesByName("AEONAudio")){
      if(p.SessionId!=session){p.Dispose();continue;}
      if(!Recognized(p.MainModule.FileName,source,target)){p.Dispose();throw new IOException("Instância antiga não reconhecida. Encerre o AEON Audio pela bandeja e tente novamente.");}
      old.Add(p);
     }
     Directory.CreateDirectory(target);
     Directory.CreateDirectory(Path.Combine(target,"extension"));
     if((File.GetAttributes(Path.Combine(target,"extension"))&FileAttributes.ReparsePoint)!=0)throw new IOException("Pasta extension é um link.");
     // The old module only reads tracker data; terminating it does not stop games or alter their history.
     File.Copy(Application.ExecutablePath,next,true);
     foreach(var p in old)if(!p.HasExited){
      bool cooperative=false;
      try{using(var evt=EventWaitHandle.OpenExisting("Local\\AEONModuleStop_Audio_"+sid)){evt.Set();cooperative=true;}}catch(WaitHandleCannotBeOpenedException){}
      if(cooperative&&!p.WaitForExit(6000))throw new IOException("Versão anterior não encerrou de forma cooperativa.");
      if(!cooperative&&!p.HasExited){p.Kill();if(!p.WaitForExit(6000))throw new IOException("Versão anterior não encerrou.");}
     }
     if(File.Exists(exe)){
      if(File.Exists(backup))File.Delete(backup);
      File.Move(exe,backup);retired=true;
     }
     File.Move(next,exe);swapped=true;
     foreach(var f in files){
      string from=Path.Combine(source,"extension",f),to=Path.Combine(target,"extension",f);
      // Do not rewrite a validated extension when its bytes are unchanged.
      if(!File.Exists(to)||!File.ReadAllBytes(from).SequenceEqual(File.ReadAllBytes(to)))File.Copy(from,to,true);
     }
     RemoveObsolete(Path.Combine(target,"extension","activation.html"),"F7169DDF0E4E121E313A9A061D8F31BAC39675E16334CC6BDD5997FBCDB13C55");
     RemoveObsolete(Path.Combine(target,"extension","activation.js"),"DD1E44308358DCAD5536B8729BEDFFBA19BD7FA07BE510ABF4585D33443BE640");
     File.WriteAllText(Path.Combine(target,Marker),"AEON Audio 0.6.0");
     string tests=Path.Combine(source,"audio-test.txt");
     if(File.Exists(tests))File.Copy(tests,Path.Combine(target,"audio-test.txt"),true);
     using(var k=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")){
      k.DeleteValue("AEONAudio",false);
     }
     // Publish only after installation, and leave startup to the Tracker.
     File.WriteAllText(Path.Combine(target,"aeon-module.json"),"{\"Schema\":1,\"Id\":\"Audio\",\"Applications\":[\"opera\",\"opera-gx\"]}");
     try{using(var evt=EventWaitHandle.OpenExisting("Local\\AEONModulesChanged_"+sid))evt.Set();}catch{}
     if(retired&&File.Exists(backup))File.Delete(backup);
     return 0;
    }catch(Exception e){
     if(!swapped&&retired&&!File.Exists(exe)&&File.Exists(backup))try{File.Move(backup,exe);}catch{}
     MessageBox.Show(e.Message,Product+" — instalação",MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;
    }finally{foreach(var p in old)p.Dispose();try{if(File.Exists(next))File.Delete(next);}catch{}mux.ReleaseMutex();}
   }
  }
 }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace Aeon {
 public sealed class Game {
  public string Id, Name, Source, Root, Exe;
  public string Confidence;
 }
 public sealed class Config {
  public List<Game> Games = new List<Game>();
  public List<string> Ignored = new List<string>();
  public int RetroArchPort = 55355;
  public int IdleSeconds = 300;
 }
 public sealed class Session {
  public string Id, GameId, Name, Source, Confidence, State;
  public string StartedUtc, LastSeenUtc, EndedUtc, Reason;
  public double RunningSeconds, ForegroundSeconds, EstimatedActiveSeconds;
  public List<int> Pids = new List<int>();
 }
 // Applications are separate from games. They never enter the game ledger.
 public sealed class ApplicationState {
  public string Id, Name, StartedUtc, LastSeenUtc;
  public bool Focused;
  public List<int> Pids = new List<int>();
 }
 public sealed class Snapshot {
  public int Schema = 1;
  public bool TrackerOnline;
  public string UpdatedUtc, Monitor;
  public List<Session> Games = new List<Session>();
  public bool ApplicationsReady;
  public List<ApplicationState> Applications = new List<ApplicationState>();
 }
 public sealed class EventRow {
  public int Schema = 1;
  public string EventId = Guid.NewGuid().ToString("N");
  public string Event, Utc, SessionId, GameId, Name, State, Reason;
  public string Source, Confidence;
  public string ApplicationId, ApplicationName;
 }
 public static class Store {
  static JavaScriptSerializer Serializer() { return new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue, RecursionLimit = 64 }; }
  public static string Json(object o) { return Serializer().Serialize(o); }
  public static T Parse<T>(string s) { return Serializer().Deserialize<T>(s); }
  public static T Read<T>(string path, T fallback) {
   if (!File.Exists(path)) return fallback;
   return Parse<T>(File.ReadAllText(path, Encoding.UTF8));
  }
  public static void Atomic(string path, object value) {
   string tmp = path + ".tmp";
   using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
   using (var sw = new StreamWriter(fs, new UTF8Encoding(false))) {
    sw.Write(Json(value)); sw.Flush(); fs.Flush(true);
   }
   if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
  }
  public static void Append(string path, object value) {
   using (var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
   using (var sw = new StreamWriter(fs, new UTF8Encoding(false))) { sw.WriteLine(Json(value)); sw.Flush(); fs.Flush(true); }
  }
  public static string Now { get { return DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture); } }
 }
 public static class Identify {
  public static string Normal(string path) {
   if(String.IsNullOrWhiteSpace(path))return "";
   try { return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
   catch { return ""; }
  }
  public static bool Same(string a, string b) { return String.Equals(a,b,StringComparison.OrdinalIgnoreCase); }
  public static bool Inside(string exe, string root) {
   if (String.IsNullOrEmpty(exe)||String.IsNullOrEmpty(root)) return false;
   return exe.StartsWith(root.TrimEnd('\\','/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
  }
  public static string FileName(string p) { try {return Path.GetFileNameWithoutExtension(p);} catch {return "";} }
  // Opera uses many processes with the same image. Identify the browser family, not tabs.
  public static string OperaBrowser(string exe) {
   if(String.IsNullOrEmpty(exe))return null;
   string n=FileName(exe).ToLowerInvariant();
   if(n=="opera_gx"||n=="opera-gx"||n=="operagx")return "opera-gx";
   if(n!="opera")return null;
   foreach(string part in exe.Split('\\','/')){
    string x=part.Replace(" ","").Replace("-","").Replace("_","").ToLowerInvariant();
    if(x=="operagx"||x=="operagxstable")return "opera-gx";
   }
   // A custom portable install may not reveal the edition in its path.
   return "opera";
  }
  public static bool Helper(string exe) {
   string name = FileName(exe).ToLowerInvariant();
   if(String.IsNullOrWhiteSpace(exe))return true;
   string[] names = {"steam","steamwebhelper","epicgameslauncher","gog galaxy","galaxyclient","explorer","setup","install","uninstall","updater","launcher","crashreportclient","unitycrashhandler64","unitycrashhandler32","easyanticheat","easyanticheat_eos","start_protected_game","battleye","beservice","ue4prereqsetup_x64","vc_redist.x64","vc_redist.x86","dxsetup","msiexec","cefsharp.browsersubprocess"};
   if (names.Contains(name)) return true;
   string[] fragments = {"crashreport","crashhandler","unins000","redist","anti-cheat","anticheat","patcher","bootstrapper","webhelper","reporter","overlay","launcher","uninstall","updater"};
   if (fragments.Any(x=>name.Contains(x))) return true;
   string[] dirs = exe.ToLowerInvariant().Split('\\','/');
   return dirs.Any(x=>x=="_commonredist"||x=="redist"||x=="prerequisites"||x=="support"||x=="easyanticheat"||x=="battleye");
  }
  public static string Emulator(string exe) {
   string n=FileName(exe).ToLowerInvariant();
   if(n=="retroarch"||n=="retroarch_debug")return "retroarch";
   if(n.StartsWith("pcsx2"))return "pcsx2";
   if(n=="dolphin"||n=="dolphin-emu")return "dolphin";
   if(n.StartsWith("duckstation"))return "duckstation";
   if(n.StartsWith("ppsspp"))return "ppsspp";
   if(n=="rpcs3")return "rpcs3";
   if(n=="cemu")return "cemu";
   if(n=="ryujinx"||n=="yuzu")return n;
   if(n=="mgba"||n=="desmume"||n=="melonds"||n=="snes9x"||n=="project64"||n=="xemu"||n=="xenia")return n;
   return null;
  }
  static readonly HashSet<string> RomExt = new HashSet<string>((".iso .chd .cue .bin .img .cso .pbp .elf .rom .nes .sfc .smc .gba .gbc .gb .n64 .z64 .v64 .nds .3ds .wbfs .rvz .gcz .wad .gdi .cdi .nsp .xci .rpx .dol .gcm .m3u .mds .zip .7z .pce .a26 .a78 .sms .gg .gen .md .smd .32x .d64 .adf .dsk .xex .xbe .xiso .wua .wud .wux .nro").Split(' '),StringComparer.OrdinalIgnoreCase);
  public static bool IsRom(string p) { try {return RomExt.Contains(Path.GetExtension(p));}catch{return false;} }
  public static Game Rom(string emulator,string path,string source) {
   return new Game{Id="rom:"+emulator+":"+Normal(path).ToLowerInvariant(),Name=FileName(path),Source=source,Confidence=source=="manual-rom"?"manual":"provisional",Exe=path};
  }
  public static Game Retro(string reply, out bool paused, out bool empty) {
   paused=false; empty=false;
   if(reply==null)return null;
   reply=reply.Trim(' ','\n','\r','\0');
   if(reply=="GET_STATUS CONTENTLESS"){empty=true;return null;}
   var m=Regex.Match(reply,@"^GET_STATUS (PLAYING|PAUSED) ([^,]+),(.+),crc32=([0-9a-fA-F]{8})$");
   if(!m.Success)return null;
   paused=m.Groups[1].Value=="PAUSED";
   string system=m.Groups[2].Value.Trim(), name=m.Groups[3].Value.Trim(), crc=m.Groups[4].Value.ToLowerInvariant();
   return new Game{Id="retroarch:"+system.ToLowerInvariant()+":"+(crc=="00000000"?name.ToLowerInvariant():crc),Name=name,Source="retroarch-status",Confidence=crc=="00000000"?"basename":"crc32"};
  }
  // A small VDF reader: quoted or bare keys, nested dictionaries, comments.
  public static Dictionary<string,object> Vdf(string s) {
   var tokens=Regex.Matches(s,@"(?m)//[^\r\n]*|""(?:\\.|[^""\\])*""|[{}]|[^\s{}""]+").Cast<Match>().Select(m=>m.Value).Where(v=>!v.StartsWith("//")).ToList();
   int i=0; return VdfNode(tokens,ref i,0);
  }
  static string Unquote(string s){ if(s.Length>=2&&s[0]=='"')return s.Substring(1,s.Length-2).Replace("\\\\","\\").Replace("\\\"","\""); return s; }
  static Dictionary<string,object> VdfNode(List<string> t,ref int i,int depth) {
   var d=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
   if(depth>32)throw new FormatException("VDF depth");
   while(i<t.Count){string k=t[i++];if(k=="}")return d;if(k=="{"||i>=t.Count)throw new FormatException("Invalid VDF");
    string v=t[i++];if(v=="{")d[Unquote(k)]=VdfNode(t,ref i,depth+1);else if(v=="}")throw new FormatException("Invalid VDF");else d[Unquote(k)]=Unquote(v);
   } return d;
  }
  public static string Str(Dictionary<string,object> d,string k){object v;return d!=null&&d.TryGetValue(k,out v)&&v is string?(string)v:"";}
  public static Dictionary<string,object> Obj(Dictionary<string,object> d,string k){object v;return d!=null&&d.TryGetValue(k,out v)?v as Dictionary<string,object>:null;}
 }
 public static class LibraryScan {
  public static List<Game> Scan() {
   var found=new List<Game>(); Steam(found); Epic(found); Gog(found);
   return found.GroupBy(g=>g.Id,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).ToList();
  }
  public static List<Game> SteamOnly(){var found=new List<Game>();Steam(found);return found.GroupBy(g=>g.Id).Select(g=>g.First()).ToList();}
  static void Steam(List<Game> found){
   var roots=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine}) foreach(string key in new[]{@"Software\Valve\Steam",@"Software\WOW6432Node\Valve\Steam"}){
    try{using(var k=hive.OpenSubKey(key)){if(k!=null)foreach(string val in new[]{"SteamPath","InstallPath"}){var p=k.GetValue(val) as string;if(Directory.Exists(p))roots.Add(Identify.Normal(p));}}}catch{}
   }
   string def=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam");if(Directory.Exists(def))roots.Add(def);
   foreach(string root in roots.ToArray()){
    try{var d=Identify.Obj(Identify.Vdf(File.ReadAllText(Path.Combine(root,"steamapps","libraryfolders.vdf"))),"libraryfolders");if(d!=null)foreach(var pair in d){
     var obj=pair.Value as Dictionary<string,object>;string p=obj!=null?Identify.Str(obj,"path"):pair.Value as string;
     int n;if(Int32.TryParse(pair.Key,out n)&&Directory.Exists(p))roots.Add(Identify.Normal(p));
    }}catch{}
   }
   foreach(string root in roots){
    string apps=Path.Combine(root,"steamapps");if(!Directory.Exists(apps))continue;
    try{foreach(string f in Directory.EnumerateFiles(apps,"appmanifest_*.acf")){
     try{var d=Identify.Obj(Identify.Vdf(File.ReadAllText(f)),"AppState");string id=Identify.Str(d,"appid"),name=Identify.Str(d,"name"),dir=Identify.Str(d,"installdir");
      if(id==""||name==""||dir==""||name.IndexOf("Steamworks Common Redistributables",StringComparison.OrdinalIgnoreCase)>=0)continue;
      string p=Identify.Normal(Path.Combine(apps,"common",dir));if(Directory.Exists(p))found.Add(new Game{Id="steam:"+id,Name=name,Source="steam",Root=p,Confidence="folder"});
     }catch{}
    }}catch{}
   }
  }
  static void Epic(List<Game> found){
   string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"Epic","EpicGamesLauncher","Data","Manifests");
   if(!Directory.Exists(dir))return;
   try{foreach(string f in Directory.EnumerateFiles(dir,"*.item"))try{
    var d=Store.Parse<Dictionary<string,object>>(File.ReadAllText(f));
    string id=Identify.Str(d,"CatalogItemId");if(id=="")id=Identify.Str(d,"AppName");
    string name=Identify.Str(d,"DisplayName"),root=Identify.Normal(Identify.Str(d,"InstallLocation")),exe=Identify.Str(d,"LaunchExecutable");object incomplete;
    if(d.TryGetValue("bIsIncompleteInstall",out incomplete)&&incomplete is bool&&(bool)incomplete)continue;
    if(id==""||name==""||!Directory.Exists(root))continue;
    string full=exe==""?"":Identify.Normal(Path.Combine(root,exe));
    found.Add(new Game{Id="epic:"+id,Name=name,Root=root,Exe=File.Exists(full)&&!Identify.Helper(full)?full:null,Source="epic",Confidence="manifest"});
   }catch{}}catch{}
  }
  static void Gog(List<Game> found){
   foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine})foreach(string baseKey in new[]{@"SOFTWARE\GOG.com\Games",@"SOFTWARE\WOW6432Node\GOG.com\Games"})try{
    using(var root=hive.OpenSubKey(baseKey)){if(root==null)continue;foreach(string id in root.GetSubKeyNames())using(var k=root.OpenSubKey(id)){
     if(k==null)continue;string p=Identify.Normal(k.GetValue("path","") as string),name=k.GetValue("gameName","") as string;
     if(!Directory.Exists(p)||String.IsNullOrEmpty(name))continue;
     string exe=k.GetValue("exe","") as string;string full=String.IsNullOrEmpty(exe)?"":Identify.Normal(Path.Combine(p,exe));
     found.Add(new Game{Id="gog:"+id,Name=name,Root=p,Exe=File.Exists(full)&&!Identify.Helper(full)?full:null,Source="gog",Confidence="registry"});
    }}
   }catch{}
  }
 }
}

using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;
namespace Aeon {
 public sealed class ManualPath{public string Key,Path;public bool Directory;}
 public sealed class SaveRule {
  public string Key,Anchor;public string[] Parts;public bool DirectoryTree;
  static string Glob(string x){return "^"+Regex.Escape(x).Replace("\\*","[^/\\\\]*").Replace("\\?","[^/\\\\]")+"$";}
  public string Resolve(string relative){
   if(!VaultPath.SafeRelative(relative))throw new IOException("Caminho inválido no backup.");
   string[] seg=relative.Replace('\\','/').Split('/');
   if(seg.Length<Parts.Length||(!DirectoryTree&&seg.Length!=Parts.Length))throw new IOException("Arquivo fora da regra de save.");
   for(int i=0;i<Parts.Length;i++)if(!Regex.IsMatch(seg[i],Glob(Parts[i]),RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))throw new IOException("Arquivo fora da regra de save.");
   string path=Path.GetFullPath(Path.Combine(Anchor,relative.Replace('/',Path.DirectorySeparatorChar)));
   if(!VaultPath.Inside(path,Anchor)||!VaultPath.AllowedFile(path)||!VaultPath.Plain(path))throw new IOException("Destino não permitido: "+path);
   return path;
  }
  public IEnumerable<string> Files(){if(!Directory.Exists(Anchor))yield break;if(!VaultPath.Plain(Anchor))throw new IOException("Pasta vinculada não permitida: "+Anchor);foreach(var file in Walk(Anchor,0,0))yield return file;}
  IEnumerable<string> Walk(string root,int depth,int level){
   if(level>24)throw new IOException("Pasta de save muito profunda.");
   if(depth>=Parts.Length){
    if(File.Exists(root)){if(!VaultPath.Plain(root))throw new IOException("Save vinculado não permitido.");if(VaultPath.AllowedFile(root))yield return root;yield break;}
    if(!DirectoryTree||!Directory.Exists(root))yield break;
    if(!VaultPath.Plain(root))throw new IOException("Pasta vinculada não permitida.");
    foreach(var f in Directory.EnumerateFiles(root)){if(!VaultPath.Plain(f))throw new IOException("Arquivo vinculado não permitido.");if(VaultPath.AllowedFile(f))yield return f;}
    foreach(var d in Directory.EnumerateDirectories(root))foreach(var f in Walk(d,depth,level+1))yield return f;
    yield break;
   }
   if(!Directory.Exists(root)||!VaultPath.Plain(root))yield break;
   string part=Parts[depth];
   if(part.IndexOfAny(new[]{'*','?'})<0){foreach(var f in Walk(Path.Combine(root,part),depth+1,level+1))yield return f;yield break;}
   foreach(var entry in Directory.EnumerateFileSystemEntries(root)){
    if(!Regex.IsMatch(Path.GetFileName(entry),Glob(part),RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))continue;
    if(!VaultPath.Plain(entry))throw new IOException("Caminho vinculado não permitido.");
    foreach(var f in Walk(entry,depth+1,level+1))yield return f;
   }
  }
 }
 public static class VaultPath {
  public static string HashText(string s){using(var h=SHA256.Create())return Hex(h.ComputeHash(Encoding.UTF8.GetBytes(s)));}
  public static string Hex(byte[] b){return BitConverter.ToString(b).Replace("-","").ToLowerInvariant();}
  public static bool Hash(string s){return s!=null&&Regex.IsMatch(s,@"\A[0-9a-f]{64}\z");}
  public static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
  public static string Full(string s){try{return String.IsNullOrWhiteSpace(s)?null:Path.GetFullPath(s).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);}catch{return null;}}
  public static bool Inside(string path,string root){return !String.IsNullOrEmpty(path)&&!String.IsNullOrEmpty(root)&&path.StartsWith(root.TrimEnd('\\','/')+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);}
  public static bool Plain(string p){
   try{for(string q=Path.GetFullPath(p);q!=null;){if(File.Exists(q)||Directory.Exists(q)){if((File.GetAttributes(q)&FileAttributes.ReparsePoint)!=0)return false;}var parent=Path.GetDirectoryName(q);if(parent==q)break;q=parent;}return true;}catch{return false;}
  }
  public static bool SafeRelative(string s){
   if(String.IsNullOrWhiteSpace(s)||s.Length>4096||Path.IsPathRooted(s)||s.IndexOf(':')>=0||s.Any(Char.IsControl))return false;
   return s.Replace('\\','/').Split('/').All(x=>x!=""&&x!="."&&x!=".."&&x.TrimEnd(' ','.')==x&&x.IndexOfAny(new[]{'*','?','<','>','|','"'})<0&&!Regex.IsMatch(x,@"\A(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)",RegexOptions.IgnoreCase));
  }
  public static bool AllowedFile(string p){
   string ext=Path.GetExtension(p).ToLowerInvariant(),name=Path.GetFileName(p);
   return !new[]{".exe",".dll",".sys",".bat",".cmd",".ps1",".lnk",".vbs",".js",".msi",".scr",".com",".url",".log",".tmp"}.Contains(ext)&&!Same(name,"remotecache.vdf")&&!Same(name,"steam_autocloud.vdf")&&!Same(name,"desktop.ini")&&!Same(name,"Thumbs.db");
  }
  public static bool SafeRoot(string path){
   if(path==null||!Path.IsPathRooted(path)||path.StartsWith("\\\\")||!Plain(path))return false;
   string full=Full(path);if(full==null||Same(full,Full(Path.GetPathRoot(full))))return false;
   var user=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
   var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
   var roam=Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
   var docs=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
   var win=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
   if(new[]{user,local,roam,docs,Path.Combine(user,"AppData"),Path.Combine(user,"AppData","LocalLow"),Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)}.Any(x=>!String.IsNullOrEmpty(x)&&Same(full,Full(x))))return false;
   if(!String.IsNullOrEmpty(win)&&(Same(full,Full(win))||Inside(full,Full(win))))return false;
   if(Same(full,VaultWire.Root)||Inside(full,VaultWire.Root)||Same(full,VaultWire.Home)||Inside(full,VaultWire.Home))return false;
   return true;
  }
 }
 public sealed class ManifestRule{public string Path;public string[] Stores;}
 public sealed class ManifestEntry{public string Name,Steam;public List<ManifestRule> Rules;public bool Registry;}
 public sealed class SaveDiscovery {
  public List<SaveRule> Rules=new List<SaveRule>();public bool Registry;public string Note="";
  public static string SteamId(VaultGame g){return g.Id.StartsWith("steam:",StringComparison.OrdinalIgnoreCase)&&Regex.IsMatch(g.Id.Substring(6),@"\A[0-9]{1,10}\z")?g.Id.Substring(6):null;}
  static string SteamRoot(){try{string p=RegistryValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath");return VaultPath.Full(p);}catch{return null;}}
  static string RegistryValue(string path,string name){return Microsoft.Win32.Registry.GetValue(path,name,null) as string;}
  public static string SteamUser(bool shortId){
   try{
    string root=SteamRoot();if(root==null)return null;
    string file=Path.Combine(root,"config","loginusers.vdf");if(!File.Exists(file)||new FileInfo(file).Length>512*1024)return null;
    var users=Regex.Matches(File.ReadAllText(file),@"(?s)""(?<id>[0-9]{17})""\s*\{(?<body>[^{}]*)\}").Cast<Match>().Where(m=>Regex.IsMatch(m.Groups["body"].Value,@"""MostRecent""\s*""1""")).ToList();
    if(users.Count!=1)return null;
    string id=users[0].Groups["id"].Value;ulong n;return shortId&&UInt64.TryParse(id,out n)&&n>=76561197960265728UL?(n-76561197960265728UL).ToString():id;
   }catch{return null;}
  }
  static ManifestEntry Lookup(VaultGame g,string manifest){
   if(!File.Exists(manifest))return null;string id=SteamId(g),needle=id==null?null:"\"Steam\":"+VaultWire.Json(id);string name="\"Name\":"+VaultWire.Json(g.Name);
   ManifestEntry result=null;
   foreach(string line in File.ReadLines(manifest)){
    if(id!=null?line.IndexOf(needle,StringComparison.Ordinal)<0:line.IndexOf(name,StringComparison.OrdinalIgnoreCase)<0)continue;
    var e=VaultWire.Parse<ManifestEntry>(line);
    if(id!=null?e.Steam!=id:!VaultPath.Same(e.Name,g.Name))continue;
    if(result!=null&&!VaultPath.Same(result.Name,e.Name)){if(VaultPath.Same(e.Name,g.Name))result=e;else if(!VaultPath.Same(result.Name,g.Name))return null;}else result=e;
   }return result;
  }
  static string Expand(string pattern,VaultGame g){
   string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
   string steam=SteamRoot(),basePath=VaultPath.Full(g.Root);
   if(basePath==null&&!String.IsNullOrWhiteSpace(g.Exe))basePath=Path.GetDirectoryName(g.Exe);
   string user=pattern.IndexOf("userdata",StringComparison.OrdinalIgnoreCase)>=0?SteamUser(true):SteamUser(false);
   var map=new Dictionary<string,string>{{"<home>",home},{"<winAppData>",Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)},{"<winLocalAppData>",local},{"<winLocalAppDataLow>",Path.Combine(home,"AppData","LocalLow")},{"<winDocuments>",Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)},{"<winPublic>",Environment.GetEnvironmentVariable("PUBLIC")},{"<winProgramData>",Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)},{"<base>",basePath},{"<root>",steam},{"<game>",basePath==null?null:Path.GetFileName(basePath)},{"<storeGameId>",SteamId(g)},{"<storeUserId>",user},{"<osUserName>",Environment.UserName}};
   // Only Steam's userdata can use <root>. Other roots require a manual rule.
   if(pattern.Contains("<root>")&&(!pattern.Contains("userdata")||SteamId(g)==null))return null;
   foreach(var p in map)if(pattern.Contains(p.Key)){if(String.IsNullOrEmpty(p.Value))return null;pattern=pattern.Replace(p.Key,p.Value);}
   return pattern.Contains("<")||pattern.Contains(">")?null:pattern.Replace('/',Path.DirectorySeparatorChar).Replace('\\',Path.DirectorySeparatorChar);
  }
  static SaveRule MakeRule(string key,string pattern,bool tree){
   if(String.IsNullOrWhiteSpace(pattern)||!Path.IsPathRooted(pattern)||pattern.StartsWith("\\\\"))return null;
   string drive=Path.GetPathRoot(pattern);var seg=pattern.Substring(drive.Length).Split(new[]{Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar},StringSplitOptions.RemoveEmptyEntries);
   if(seg.Length<2||seg.Any(x=>x==".."||x=="."||x.Contains(":")||x.Contains("[")||x.Contains("]"))||pattern.Contains("**"))return null;
   int i=Array.FindIndex(seg,x=>x.IndexOfAny(new[]{'*','?'})>=0);if(i<0)i=seg.Length-1;
   if(i<1)return null;string anchor=VaultPath.Full(Path.Combine(drive,String.Join(Path.DirectorySeparatorChar.ToString(),seg.Take(i))));
   // Static prefix must be a dedicated directory, not a broad account/drive root.
   // Exact file below a dedicated root and exact named directories below AppData are valid.
   if(!VaultPath.SafeRoot(anchor)){
    if(i==seg.Length-1&&seg[i].IndexOfAny(new[]{'*','?'})<0){
     string child=VaultPath.Full(Path.Combine(anchor??drive,seg[i]));
     if(!VaultPath.SafeRoot(child)||!tree)return null;
    }else return null;
   }
   if(anchor==null||!VaultPath.Plain(anchor))return null;
   return new SaveRule{Key=key,Anchor=anchor,Parts=seg.Skip(i).ToArray(),DirectoryTree=tree};
  }
  static void Add(SaveDiscovery s,string key,string pattern,bool tree){var r=MakeRule(key,pattern,tree);if(r!=null&&!s.Rules.Any(x=>x.Key==key))s.Rules.Add(r);}
  static string Ini(string text,string key){var m=Regex.Match(text,@"(?m)^\s*"+Regex.Escape(key)+@"\s*=\s*""([^""]*)""");return m.Success?m.Groups[1].Value:null;}
  static void Retro(SaveDiscovery s,VaultGame g){
   string stem=String.IsNullOrWhiteSpace(g.Rom)?g.Name:Path.GetFileNameWithoutExtension(g.Rom);
   if(String.IsNullOrWhiteSpace(stem)||!VaultPath.SafeRelative(stem)||stem.IndexOfAny(new[]{'/','\\'})>=0)return;
   string emu=VaultPath.Full(g.Exe),root=emu==null?null:Path.GetDirectoryName(emu);
   if(root==null)return;
   string cfg=Path.Combine(root,"retroarch.cfg");string text="";
   try{if(File.Exists(cfg)&&new FileInfo(cfg).Length<=1024*1024)text=File.ReadAllText(cfg);}catch{}
   foreach(string kind in new[]{"saves","states"}){
    string custom=Ini(text,kind=="saves"?"savefile_directory":"savestate_directory");
    string dir=String.IsNullOrWhiteSpace(custom)||custom=="default"?Path.Combine(root,kind):Path.IsPathRooted(custom)?custom:Path.Combine(root,custom.TrimStart('.','/','\\'));
    foreach(string ext in kind=="saves"?new[]{".srm",".sav",".rtc"}:new[]{".state*"}){
     Add(s,"retro:"+kind+":"+ext,Path.Combine(dir,stem+ext),false);
     Add(s,"retro:"+kind+":core:"+ext,Path.Combine(dir,"*",stem+ext),false);
     Add(s,"retro:"+kind+":core2:"+ext,Path.Combine(dir,"*","*",stem+ext),false);
    }
   }
  }
  public static SaveDiscovery Build(VaultGame g,List<ManualPath> custom,string manifest){
   var s=new SaveDiscovery();
   if(VaultPath.Same(g.Emulator,"retroarch")||g.Id.StartsWith("rom:retroarch:",StringComparison.OrdinalIgnoreCase)||g.Id.StartsWith("retroarch:",StringComparison.OrdinalIgnoreCase))Retro(s,g);
   else if(String.IsNullOrEmpty(g.Emulator)&&!g.Id.StartsWith("rom:",StringComparison.OrdinalIgnoreCase)){
    var e=Lookup(g,manifest);if(e!=null){s.Registry=e.Registry;string store=SteamId(g)!=null?"steam":g.Id.Split(':')[0];
     foreach(var p in e.Rules??new List<ManifestRule>()){
      if(p==null||p.Stores==null||(!p.Stores.Contains("")&&!p.Stores.Contains(store)))continue;
      string expanded=Expand(p.Path,g);if(expanded!=null)Add(s,"rule:"+VaultPath.HashText(p.Path.ToLowerInvariant()),expanded,true);
     }
    }
   }
   foreach(var p in custom??new List<ManualPath>())if(p!=null&&p.Key!=null&&p.Key.StartsWith("manual:")&&VaultPath.SafeRoot(VaultPath.Full(p.Path)))Add(s,p.Key,p.Path,p.Directory);
   s.Rules=s.Rules.OrderBy(x=>x.Key,StringComparer.Ordinal).ToList();return s;
  }
 }
}

using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Microsoft.Win32;
namespace Aeon {
 public sealed class AchievementEntry {
  public string Id,Name,Description,Icon,IconUrl,IconFailedUtc;
  public bool Hidden;
  public int State=-1; // -1 unknown, 0 locked, 1 unlocked
  public long UnlockTime;
  public double Percent=-1;
 }
 public sealed class AchievementPack {
  public int Schema=1;
  public string GameId,Account,DefinitionsUtc,ProgressUtc,GlobalUtc,AttemptUtc,DescriptionAttemptUtc,IconScanUtc,Status;
  public bool DefinitionsKnown;
  public List<AchievementEntry> Items=new List<AchievementEntry>();
  public int StateOf(AchievementEntry a,string account){
   return a!=null&&ValidAccount(account)&&String.Equals(Account,account,StringComparison.Ordinal)?a.State:-1;
  }
  public static bool ValidAccount(string account){return !String.IsNullOrEmpty(account)&&Regex.IsMatch(account,@"\A[0-9]{17}\z");}
  public static bool ValidEntry(string id){return !String.IsNullOrWhiteSpace(id)&&id.Length<=256&&!id.Any(Char.IsControl);}
  public static bool Recent(string stamp,double minutes){
   DateTime t;return DateTime.TryParse(stamp,out t)&&DateTime.UtcNow-t.ToUniversalTime()<TimeSpan.FromMinutes(minutes)&&DateTime.UtcNow-t.ToUniversalTime()>TimeSpan.FromMinutes(-5);
  }
  public static string PathFor(string gameId){
   string dir=Catalog.MediaDir(gameId);return dir==null?null:Path.Combine(dir,"achievements.json");
  }
  public static bool PlainDirectory(string gameId,bool create){
   string dir=Catalog.MediaDir(gameId);if(dir==null)return false;
   try{
    foreach(string p in new[]{Catalog.Root,Path.Combine(Catalog.Root,"media"),dir}){
     if(create&&!Directory.Exists(p))Directory.CreateDirectory(p);
     if(!Directory.Exists(p)||(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return false;
    }
    return true;
   }catch{return false;}
  }
  public static AchievementPack Read(string gameId){
   try{
    string f=PathFor(gameId);if(f==null||!PlainDirectory(gameId,false)||!File.Exists(f)||(File.GetAttributes(f)&FileAttributes.ReparsePoint)!=0)return null;
    using(var stream=new FileStream(f,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
    using(var reader=new StreamReader(stream)){
     if(stream.Length>16L*1024*1024)return null;
     var pack=Store.Parse<AchievementPack>(reader.ReadToEnd());
     if(pack==null||pack.Schema!=1||pack.GameId!=gameId||pack.Items==null||pack.Items.Count>10000||pack.Items.Any(a=>a==null||!ValidEntry(a.Id))||pack.Items.Select(a=>a.Id).Distinct(StringComparer.Ordinal).Count()!=pack.Items.Count)return null;
     foreach(var a in pack.Items){
      if(a.State<0||a.State>1)a.State=-1;
      if(Double.IsNaN(a.Percent)||Double.IsInfinity(a.Percent)||a.Percent<0||a.Percent>100)a.Percent=-1;
     }
     return pack;
    }
   }catch{return null;}
  }
  public static DateTime Stamp(string id){
   try{string f=PathFor(id);return f!=null&&File.Exists(f)?File.GetLastWriteTimeUtc(f):DateTime.MinValue;}catch{return DateTime.MinValue;}
  }
  sealed class AccountPreferences { public string SteamId=null; }
  public static string ConfiguredAccount(){
   try{
    var cfg=Store.Read<AccountPreferences>(Path.Combine(Catalog.Root,"settings.json"),null);
    if(cfg!=null&&ValidAccount(cfg.SteamId))return cfg.SteamId;
    // Match the Library's automatic selection when SteamID is blank.
    try{
     string root=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null) as string;
     if(String.IsNullOrEmpty(root))root=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam");
     string file=System.IO.Path.Combine(root,"config","loginusers.vdf");
     if(File.Exists(file)&&new FileInfo(file).Length<=512*1024){
      var users=Regex.Matches(File.ReadAllText(file),@"(?s)""(?<id>[0-9]{17})""\s*\{(?<body>[^{}]*)\}").Cast<Match>();
      var recent=users.OrderByDescending(m=>Regex.IsMatch(m.Groups["body"].Value,@"""MostRecent""\s*""1""",RegexOptions.IgnoreCase)).ThenByDescending(m=>Regex.Match(m.Groups["body"].Value,@"""Timestamp""\s*""([0-9]+)""",RegexOptions.IgnoreCase).Groups[1].Value).FirstOrDefault();
      if(recent!=null)return recent.Groups["id"].Value;
     }
    }catch{}
    return Catalog.Read().Account;
   }catch{return null;}
  }
  public static string FormatDate(long seconds){
   if(seconds<=0)return null;
   try{return new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(seconds).ToLocalTime().ToString("dd/MM/yyyy HH:mm");}catch{return null;}
  }
 }
}

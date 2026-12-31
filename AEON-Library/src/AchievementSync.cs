using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
namespace Aeon {
 static partial class Sync {
  const string StatsApi="https://api.steampowered.com/ISteamUserStats/";
  public static string AchievementIconUrl(string game,string text){
   Uri u;
   if(!Catalog.ValidId(game)||!Uri.TryCreate(text,UriKind.Absolute,out u)||!u.IsDefaultPort||!String.IsNullOrEmpty(u.UserInfo)||(u.Scheme!="http"&&u.Scheme!="https"))return null;
   string host=u.Host.ToLowerInvariant();
   if(host=="steamcdn-a.akamaihd.net")host="cdn.akamai.steamstatic.com";
   if(!host.EndsWith(".steamstatic.com",StringComparison.Ordinal)&&!host.EndsWith(".steamcontent.com",StringComparison.Ordinal))return null;
   if(!Regex.IsMatch(u.AbsolutePath,@"/(?:steamcommunity/public|community_assets)/images/apps/"+game.Substring(6)+@"/[a-zA-Z0-9_-][a-zA-Z0-9_.-]{0,178}\.(?:jpg|jpeg|png)\z",RegexOptions.IgnoreCase))return null;
   return "https://"+host+u.AbsolutePath;
  }
  public static string AchievementIconName(string url){
   if(String.IsNullOrEmpty(url))return null;
   using(var sha=SHA256.Create())return "ach_"+BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(url))).Replace("-","").Substring(0,32).ToLowerInvariant()+".jpg";
  }
  static bool ArrayValue(object v){return v is System.Collections.IEnumerable&&!(v is System.Collections.IDictionary)&&!(v is string);}
  static bool TryNumber(object value,out int n){return Int32.TryParse(Str(value),NumberStyles.Integer,CultureInfo.InvariantCulture,out n);}
  static string SafeAchievementText(object value,int limit){return Clean(value,limit);}
  public static void AchievementDefinitions(AchievementPack pack,object response){
   object game=Get(response,"game"),stats=Get(game,"availableGameStats"),source=Get(stats,"achievements");
   if(Obj(game)==null||(String.IsNullOrWhiteSpace(Str(Get(game,"gameName")))&&String.IsNullOrWhiteSpace(Str(Get(game,"gameVersion"))))||(source!=null&&!ArrayValue(source)))throw new IOException("Definições indisponíveis.");
   var old=pack.Items.ToDictionary(a=>a.Id,StringComparer.Ordinal);
   var result=new List<AchievementEntry>();var seen=new HashSet<string>(StringComparer.Ordinal);
   foreach(object data in Arr(source)){
    string id=Str(Get(data,"name"));if(!AchievementPack.ValidEntry(id)||!seen.Add(id)||result.Count>=10000)throw new IOException("Definições incompletas.");
    AchievementEntry before;old.TryGetValue(id,out before);
    string title=SafeAchievementText(Get(data,"displayName"),300),desc=SafeAchievementText(Get(data,"description"),3000);
    string icon=AchievementIconUrl(pack.GameId,Str(Get(data,"icon")))??AchievementIconUrl(pack.GameId,Str(Get(data,"icongray")));
    int hidden;
    result.Add(new AchievementEntry{Id=id,Name=title==""?before==null?id:before.Name:title,Description=String.IsNullOrWhiteSpace(desc)&&before!=null?before.Description:desc,
     Hidden=(TryNumber(Get(data,"hidden"),out hidden)&&hidden==1)||Flag(Get(data,"hidden")),
     IconUrl=icon,Icon=AchievementIconName(icon),IconFailedUtc=before!=null&&before.IconUrl==icon?before.IconFailedUtc:null,State=before==null?-1:before.State,UnlockTime=before==null?0:before.UnlockTime,Percent=before==null?-1:before.Percent});
   }
   if(result.Count==0&&pack.Items.Count>0&&source==null)throw new IOException("Definições vazias; cache preservado.");
   pack.Items=result;pack.DefinitionsKnown=true;pack.DefinitionsUtc=Store.Now;pack.IconScanUtc=null;
  }
  public static void ClearAchievementAccount(AchievementPack pack,string account){
   if(pack.Account==account)return;
   foreach(var a in pack.Items){a.State=-1;a.UnlockTime=0;}
   pack.Account=account;pack.ProgressUtc=null;pack.Status=null;pack.AttemptUtc=null;
  }
  public static void AchievementProgress(AchievementPack pack,string account,object response){
   object stats=Get(response,"playerstats"),source=Get(stats,"achievements");
   string returned=Str(Get(stats,"steamID"));
   if(!AchievementPack.ValidAccount(account)||!Flag(Get(stats,"success"))||(returned!=""&&returned!=account)||!ArrayValue(source))throw new IOException("Progresso indisponível.");
   var updates=new Dictionary<string,Tuple<int,long,string,string>>(StringComparer.Ordinal);
   foreach(object data in Arr(source)){
    string id=Str(Get(data,"apiname"));int state;long when;
    if(!AchievementPack.ValidEntry(id)||!TryNumber(Get(data,"achieved"),out state)||state<0||state>1||updates.ContainsKey(id)||updates.Count>=10000)throw new IOException("Progresso incompleto.");
    if(!Int64.TryParse(Str(Get(data,"unlocktime")),out when)||when<0||state==0)when=0;
    updates[id]=Tuple.Create(state,when,SafeAchievementText(Get(data,"name"),300),SafeAchievementText(Get(data,"description"),3000));
   }
   if(updates.Count==0&&pack.Items.Count>0)throw new IOException("Resposta vazia.");
   ClearAchievementAccount(pack,account);
   var entries=pack.Items.ToDictionary(a=>a.Id,StringComparer.Ordinal);
   // An omitted entry is unknown, never implicitly locked.
   foreach(var a in pack.Items){a.State=-1;a.UnlockTime=0;}
   foreach(var item in updates){
    AchievementEntry a;
    if(!entries.TryGetValue(item.Key,out a)){
     a=new AchievementEntry{Id=item.Key,Name=item.Value.Item3==""?item.Key:item.Value.Item3};pack.Items.Add(a);entries.Add(a.Id,a);
     pack.DefinitionsKnown=false;pack.DefinitionsUtc=null;
    }
    if(String.IsNullOrWhiteSpace(a.Name)||a.Name==a.Id){if(item.Value.Item3!="")a.Name=item.Value.Item3;}
    if(String.IsNullOrWhiteSpace(a.Description)&&item.Value.Item4!="")a.Description=item.Value.Item4;
    a.State=item.Value.Item1;a.UnlockTime=item.Value.Item2;
   }
   pack.ProgressUtc=Store.Now;pack.Status=pack.Items.All(a=>a.State>=0)?"ok":"partial";
  }
  static bool NeedsDescriptions(AchievementPack pack){return pack.Items.Any(a=>String.IsNullOrWhiteSpace(a.Description));}
  // IPlayerService returns the real spoiler text in localized_desc, even
  // when the legacy public schema omits description. Match only exact API IDs.
  public static int AchievementDescriptions(AchievementPack pack,object response){
   var body=Get(response,"response");var source=Get(body,"achievements");
   if(!ArrayValue(source))throw new IOException("Descrições indisponíveis.");
   var values=new Dictionary<string,string>(StringComparer.Ordinal);
   foreach(var row in Arr(source)){
    string id=Str(Get(row,"internal_name"));
    if(!AchievementPack.ValidEntry(id)||values.Count>=10000||values.ContainsKey(id))throw new IOException("Descrições incompletas.");
    values.Add(id,SafeAchievementText(Get(row,"localized_desc"),3000));
   }
   return MergeAchievementDescriptions(pack,values);
  }
  static int MergeAchievementDescriptions(AchievementPack pack,Dictionary<string,string> values){
   int added=0;
   foreach(var a in pack.Items){
    string desc;
    if(String.IsNullOrWhiteSpace(a.Description)&&values.TryGetValue(a.Id,out desc)&&!String.IsNullOrWhiteSpace(desc)){a.Description=desc;added++;}
   }
   return added;
  }
  // Steam's read-only local binary KeyValues schema. No Steam process,
  // credentials, user progress or save files are accessed by this parser.
  sealed class SchemaNode {
   public string Key,Value;public List<SchemaNode> Children;
   public SchemaNode Find(string key){return Children==null?null:Children.FirstOrDefault(x=>String.Equals(x.Key,key,StringComparison.OrdinalIgnoreCase));}
   public string Text(string key){var n=Find(key);return n==null?"":n.Value??"";}
  }
  static string SchemaString(BinaryReader input){
   var bytes=new List<byte>();byte c;
   while((c=input.ReadByte())!=0){if(bytes.Count>=65536)throw new IOException("Texto Steam excede o limite.");bytes.Add(c);}
   return new UTF8Encoding(false,true).GetString(bytes.ToArray());
  }
  static List<SchemaNode> SchemaNodes(BinaryReader input,int depth,ref int count){
   if(depth>32)throw new IOException("Estrutura Steam profunda demais.");
   var list=new List<SchemaNode>();
   while(input.BaseStream.Position<input.BaseStream.Length){
    byte type=input.ReadByte();if(type==8)return list;
    if(++count>100000)throw new IOException("Estrutura Steam excede o limite.");
    var node=new SchemaNode{Key=SchemaString(input)};
    switch(type){
     case 0:node.Children=SchemaNodes(input,depth+1,ref count);break;
     case 1:node.Value=SchemaString(input);break;
     case 2:node.Value=input.ReadInt32().ToString(CultureInfo.InvariantCulture);break;
     case 3:input.ReadSingle();break;
     case 4:case 6:input.ReadUInt32();break;
     case 7:input.ReadUInt64();break;
     default:throw new IOException("Tipo de cache Steam desconhecido.");
    }
    list.Add(node);
   }
   if(depth!=0)throw new EndOfStreamException();return list;
  }
  public static int LocalAchievementDescriptions(AchievementPack pack,Stream stream){
   if(!Catalog.ValidId(pack.GameId)||!stream.CanSeek||stream.Length>16L*1024*1024)throw new IOException("Cache Steam inválido.");
   int count=0;List<SchemaNode> roots;
   using(var input=new BinaryReader(stream,Encoding.UTF8,true)){
    roots=SchemaNodes(input,0,ref count);
    while(stream.Position<stream.Length)if(input.ReadByte()!=8)throw new IOException("Dados Steam inesperados.");
   }
   var root=roots.SingleOrDefault(n=>n.Key==pack.GameId.Substring(6));var stats=root==null?null:root.Find("stats");
   if(stats==null||stats.Children==null)return 0;
   var values=new Dictionary<string,string>(StringComparer.Ordinal);
   var ambiguous=new HashSet<string>(StringComparer.Ordinal);
   foreach(var stat in stats.Children){
    if(stat.Children==null||(stat.Text("type")!="4"&&stat.Text("type")!="5"))continue;
    foreach(var bits in stat.Children.Where(x=>String.Equals(x.Key,"bits",StringComparison.OrdinalIgnoreCase)&&x.Children!=null)){
     foreach(var bit in bits.Children){
      string id=bit.Text("name");if(!AchievementPack.ValidEntry(id))continue;
      if(values.ContainsKey(id)){ambiguous.Add(id);continue;}
      var display=bit.Find("display");var desc=display==null?null:display.Find("desc");
      string text=desc==null?"":new[]{desc.Text("brazilian"),desc.Text("portuguese"),desc.Value,desc.Text("english")}.FirstOrDefault(v=>!String.IsNullOrWhiteSpace(v))??"";
      values.Add(id,SafeAchievementText(text,3000));
     }
    }
   }
   foreach(var id in ambiguous)values.Remove(id);
   return MergeAchievementDescriptions(pack,values);
  }
  static void FillAchievementDescriptions(AchievementPack pack,string key,bool manual,bool targeted,Func<bool> stop,Action status){
   if(!NeedsDescriptions(pack))return;
   // Local Steam cache is cheap and may become available after starting a game.
   try{
    string file=Path.Combine(SteamRoot.PathOf(),"appcache","stats","UserGameStatsSchema_"+pack.GameId.Substring(6)+".bin");
    if(File.Exists(file)&&(File.GetAttributes(file)&FileAttributes.ReparsePoint)==0){
     using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
      if(LocalAchievementDescriptions(pack,stream)>0)SaveAchievements(pack);
    }
   }catch{}
   if(!NeedsDescriptions(pack)||AchievementPack.Recent(pack.DescriptionAttemptUtc,manual||targeted?30:24*60))return;
   if(stop())throw new OperationCanceledException();
   status();pack.DescriptionAttemptUtc=Store.Now;SaveAchievements(pack);
   string url="https://api.steampowered.com/IPlayerService/GetGameAchievements/v1/?appid="+pack.GameId.Substring(6)+"&format=json";
   if(!String.IsNullOrEmpty(key))url+="&key="+Uri.EscapeDataString(key);
   // The response shape is not in Valve's official Web API docs. Fail
   // closed and preserve cache if it is unavailable or changes.
   foreach(string language in new[]{"brazilian","english"}){
    if(!NeedsDescriptions(pack))break;
    try{
     int added=AchievementDescriptions(pack,Store.Parse<object>(Text(url+"&language="+language,true,stop)));
     if(added>0)SaveAchievements(pack);
    }catch(OperationCanceledException){throw;}catch{break;}
   }
  }
  public static void AchievementPercentages(AchievementPack pack,object response){
   object source=Get(Get(response,"achievementpercentages"),"achievements");
   if(!ArrayValue(source))throw new IOException("Percentagens indisponíveis.");
   var values=new Dictionary<string,double>(StringComparer.Ordinal);
   foreach(object data in Arr(source)){
    string id=Str(Get(data,"name"));double value;
    if(AchievementPack.ValidEntry(id)&&Double.TryParse(Str(Get(data,"percent")),NumberStyles.Float,CultureInfo.InvariantCulture,out value)&&!Double.IsNaN(value)&&!Double.IsInfinity(value)&&value>=0&&value<=100)values[id]=value;
   }
   if(values.Count==0&&pack.Items.Count>0)throw new IOException("Percentagens vazias.");
   foreach(var a in pack.Items){double value;if(values.TryGetValue(a.Id,out value))a.Percent=value;}
   pack.GlobalUtc=Store.Now;
  }
  static void SaveAchievements(AchievementPack pack){
   if(!AchievementPack.PlainDirectory(pack.GameId,true))throw new IOException("Cache inválido.");
   string file=AchievementPack.PathFor(pack.GameId),tmp=file+"."+Guid.NewGuid().ToString("N")+".part";
   try{
    File.WriteAllText(tmp,Store.Json(pack),new UTF8Encoding(false));
    if(File.Exists(file)){
     if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new IOException("Cache inválido.");
     File.Replace(tmp,file,null);
    }else File.Move(tmp,file);
   }finally{try{File.Delete(tmp);}catch{}}
  }
  static bool IconOk(string p){
   try{using(var img=Image.FromFile(p))return img.Width>=16&&img.Height>=16&&img.Width<=512&&img.Height<=512;}catch{return false;}
  }
  static void DownloadAchievementIcon(AchievementPack pack,AchievementEntry a,Func<bool> stop){
   string url=AchievementIconUrl(pack.GameId,a.IconUrl);
   if(url==null||a.Icon!=AchievementIconName(url)||Catalog.Media(pack.GameId,a.Icon)!=null||!AchievementPack.PlainDirectory(pack.GameId,true))return;
   string dir=Catalog.MediaDir(pack.GameId),file=Path.Combine(dir,a.Icon),tmp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".part");
   try{
    using(var response=Open(url,false,stop)){
     if(response.ContentLength>512*1024)return;
     using(var input=response.GetResponseStream())using(var output=new FileStream(tmp,FileMode.CreateNew))Copy(input,output,512*1024,stop,false);
    }
    if(!IconOk(tmp)||File.Exists(file))return;
    File.Move(tmp,file);
   }catch(OperationCanceledException){throw;}catch{}finally{try{File.Delete(tmp);}catch{}}
  }
  public static int SyncAchievements(Settings cfg,string gameId,bool manual,bool targeted,Func<bool> stop,Action status,ref int iconBudget){
   if(!Catalog.ValidId(gameId)||stop())return 1;
   string account=String.IsNullOrWhiteSpace(cfg.SteamId)?SteamRoot.RecentUser():cfg.SteamId;
   if(!AchievementPack.ValidAccount(account))account=null;
   using(var gate=new Mutex(false,"Local\\AEONAchievement_"+LibraryApp.Sid+"_"+gameId.Substring(6))){
    bool held=false;
    try{
     try{held=gate.WaitOne(0);}catch(AbandonedMutexException){held=true;}
     if(!held)return 2;
     var pack=AchievementPack.Read(gameId)??new AchievementPack{GameId=gameId};
     bool changed=pack.Account!=account;
     ClearAchievementAccount(pack,account);
     string key="";try{key=cfg.Key();}catch{}
     if(String.IsNullOrEmpty(key)){
      FillAchievementDescriptions(pack,key,manual,targeted,stop,status);
      if(targeted){pack.Status="no-key";pack.AttemptUtc=Store.Now;SaveAchievements(pack);}return 3;
     }
     bool attempt=changed||!AchievementPack.Recent(pack.AttemptUtc,targeted?0.5:manual?0.5:30);
     bool defs=!pack.DefinitionsKnown||!AchievementPack.Recent(pack.DefinitionsUtc,30*24*60);
     bool progress=account!=null&&(!pack.DefinitionsKnown||pack.Items.Count>0)&&(!AchievementPack.Recent(pack.ProgressUtc,targeted?0.5:manual?0.5:120)||changed);
     bool globals=(!pack.DefinitionsKnown||pack.Items.Count>0)&&!AchievementPack.Recent(pack.GlobalUtc,24*60);
     bool work=attempt&&(defs||progress||globals);
     if(work){
      status();pack.AttemptUtc=Store.Now;SaveAchievements(pack);
      string id=gameId.Substring(6),auth="key="+Uri.EscapeDataString(key)+"&appid="+id+"&l=brazilian&format=json";
      bool fail=false;
      if(defs)try{AchievementDefinitions(pack,Store.Parse<object>(Text(StatsApi+"GetSchemaForGame/v2/?"+auth,true,stop)));SaveAchievements(pack);}catch(OperationCanceledException){throw;}catch{fail=true;}
      if(progress&&(!pack.DefinitionsKnown||pack.Items.Count>0))try{
       AchievementProgress(pack,account,Store.Parse<object>(Text(StatsApi+"GetPlayerAchievements/v1/?"+auth+"&steamid="+account,true,stop)));SaveAchievements(pack);
      }catch(OperationCanceledException){throw;}catch{pack.Status="progress-unavailable";fail=true;}
      if(globals&&pack.Items.Count>0)try{AchievementPercentages(pack,Store.Parse<object>(Text(StatsApi+"GetGlobalAchievementPercentagesForApp/v2/?gameid="+id+"&format=json",true,stop)));}catch(OperationCanceledException){throw;}catch{}
      if(account==null)pack.Status="no-account";
      else if(!pack.DefinitionsKnown&&pack.Items.Count==0)pack.Status="unavailable";
      else if(fail&&pack.Status!="progress-unavailable")pack.Status="unavailable";
      else if(!fail&&pack.DefinitionsKnown&&pack.Items.Count==0)pack.Status="none";
      SaveAchievements(pack);
     }
     FillAchievementDescriptions(pack,key,manual,targeted,stop,status);
     if(iconBudget>0&&pack.Items.Count>0&&(targeted||manual||!AchievementPack.Recent(pack.IconScanUtc,60))){
      // One real icon per achievement. The Launcher desaturates it when locked.
      // Prioritize recent unlocked items and fetch missing icons in finite batches.
      var missing=pack.Items.Where(a=>a.Icon!=null&&!AchievementPack.Recent(a.IconFailedUtc,60)&&Catalog.Media(gameId,a.Icon)==null).OrderByDescending(a=>a.State==1).ThenByDescending(a=>a.UnlockTime).Take(Math.Min(iconBudget,targeted?512:manual?128:32)).ToList();
      if(missing.Count>0)status();
      int failures=0;
      foreach(var a in missing){
       if(stop())throw new OperationCanceledException();
       iconBudget--;DownloadAchievementIcon(pack,a,stop);
       if(Catalog.Media(gameId,a.Icon)==null){a.IconFailedUtc=Store.Now;if(++failures>=5)break;}else{a.IconFailedUtc=null;failures=0;}
      }
      pack.IconScanUtc=Store.Now;SaveAchievements(pack);
     }
     return 0;
    }finally{if(held)gate.ReleaseMutex();}
   }
  }
 }
}

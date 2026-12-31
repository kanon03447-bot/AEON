using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Security.Cryptography;
using System.Drawing;
using Microsoft.Win32;
namespace Aeon {
 public sealed class Settings {
  public string SteamId,ProtectedKey;
  public bool Auto=true,Trailers=true;
  public static string FileName{get{return Path.Combine(Catalog.Root,"settings.json");}}
  public static Settings Read(){return Store.Read<Settings>(FileName,new Settings())??new Settings();}
  public string Key(){
   if(String.IsNullOrEmpty(ProtectedKey))return "";
   return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(ProtectedKey),null,DataProtectionScope.CurrentUser));
  }
  public void SetKey(string key){
   if(!Regex.IsMatch(key??"",@"\A(?:[a-fA-F0-9]{32})?\z"))throw new FormatException("Chave Steam inválida. Use 32 caracteres hexadecimais.");
   ProtectedKey=String.IsNullOrEmpty(key)?null:Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key),null,DataProtectionScope.CurrentUser));
  }
  public void Save(){Directory.CreateDirectory(Catalog.Root);Store.Atomic(FileName,this);}
 }
 static class SteamRoot {
  public static string PathOf(){
   try{var p=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null) as string;if(Directory.Exists(p))return p;}catch{}
   return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam");
  }
  public static string RecentUser(){
   try{
    var users=Identify.Obj(Identify.Vdf(File.ReadAllText(Path.Combine(PathOf(),"config","loginusers.vdf"))),"users");
    return users.Where(p=>Regex.IsMatch(p.Key,@"\A[0-9]{17}\z")).OrderByDescending(p=>Identify.Str(p.Value as Dictionary<string,object>,"MostRecent")=="1").ThenByDescending(p=>Identify.Str(p.Value as Dictionary<string,object>,"Timestamp")).Select(p=>p.Key).FirstOrDefault();
   }catch{return null;}
  }
 }
 static partial class Sync {
  public static Dictionary<string,object> Obj(object x){return x as Dictionary<string,object>;}
  public static object Get(object o,string key){object v;var d=Obj(o);return d!=null&&d.TryGetValue(key,out v)?v:null;}
  public static IEnumerable<object> Arr(object x){return x as System.Collections.IEnumerable==null||x is string||x is System.Collections.IDictionary?new object[0]:((System.Collections.IEnumerable)x).Cast<object>();}
  public static string Str(object x){return x==null?"":Convert.ToString(x,System.Globalization.CultureInfo.InvariantCulture);}
  static int Num(object x){int n;return Int32.TryParse(Str(x),out n)?Math.Max(0,n):0;}
  static string Clean(object x,int max){
   string t=WebUtility.HtmlDecode(Regex.Replace(Regex.Replace(Str(x),@"(?is)<(?:br\s*/?|/p|/div)>"," "),@"<[^>]*>",""));
   t=Regex.Replace(t,@"\s+"," ").Trim();return t.Length>max?t.Substring(0,max):t;
  }
  static List<string> Strings(object x,string field){return Arr(x).Select(a=>Clean(field==null?a:Get(a,field),180)).Where(a=>a!="").Distinct().Take(60).ToList();}
  static bool Recent(string date,int hours){DateTime d;return DateTime.TryParse(date,out d)&&DateTime.UtcNow-d.ToUniversalTime()<TimeSpan.FromHours(hours);}
  static bool Flag(object x){return x is bool&&(bool)x;}
  static bool Allowed(Uri u,bool api){
   return u!=null&&u.Scheme=="https"&&u.IsDefaultPort&&String.IsNullOrEmpty(u.UserInfo)&&(api?u.Host=="api.steampowered.com":u.Host=="store.steampowered.com"||u.Host.EndsWith(".steamstatic.com",StringComparison.OrdinalIgnoreCase)||u.Host.EndsWith(".steamcontent.com",StringComparison.OrdinalIgnoreCase));
  }
  static HttpWebResponse Open(string url,bool api,Func<bool> stop){
   Uri u;if(!Uri.TryCreate(url,UriKind.Absolute,out u))throw new IOException("Endereço inválido.");
   for(int i=0;i<4;i++){
    if(stop())throw new OperationCanceledException();
    if(!Allowed(u,api))throw new IOException("Servidor fora da Steam.");
    var req=(HttpWebRequest)WebRequest.Create(u);
    req.AllowAutoRedirect=false;req.Timeout=12000;req.ReadWriteTimeout=12000;req.UserAgent="AEON Library/0.1.3";req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
    var resp=(HttpWebResponse)req.GetResponse();
    int code=(int)resp.StatusCode;
    if(code>=300&&code<400){
     string next=resp.Headers["Location"];resp.Dispose();
     if(api||String.IsNullOrEmpty(next))throw new IOException("Redirecionamento não permitido.");
     u=new Uri(u,next);continue;
    }
    if(code!=200){resp.Dispose();throw new IOException("Resposta Steam indisponível.");}
    return resp;
   }
   throw new IOException("Redirecionamentos demais.");
  }
  static void Copy(Stream input,Stream output,long cap,Func<bool> stop,bool throttle){
   byte[] buffer=new byte[65536];long size=0;var watch=System.Diagnostics.Stopwatch.StartNew();
   int n;while((n=input.Read(buffer,0,buffer.Length))>0){
    if(stop())throw new OperationCanceledException();size+=n;if(size>cap)throw new IOException("Arquivo excede o limite.");
    output.Write(buffer,0,n);
    if(throttle){long delay=size*1000/(2*1024*1024)-watch.ElapsedMilliseconds;if(delay>0)Thread.Sleep((int)Math.Min(delay,250));}
   }
   if(size==0)throw new IOException("Resposta vazia.");
  }
  static string Text(string url,bool api,Func<bool> stop){
   using(var response=Open(url,api,stop))
   using(var stream=response.GetResponseStream())
   using(var ms=new MemoryStream()){Copy(stream,ms,16*1024*1024,stop,false);return Encoding.UTF8.GetString(ms.ToArray());}
  }
  public static void Local(Catalog c,IEnumerable<Game> installed){
   var map=c.Games.ToDictionary(g=>g.Id);
   foreach(var g in c.Games)g.Installed=false;
   foreach(var g in installed.Where(x=>Catalog.ValidId(x.Id))){
    CatalogGame row;if(!map.TryGetValue(g.Id,out row)){row=new CatalogGame{Id=g.Id,Name=g.Name};c.Games.Add(row);map.Add(g.Id,row);}
    row.Installed=row.EverInstalled=true;row.Name=g.Name;
   }
  }
  public static void Ownership(Catalog c,string account,object response){
   var body=Get(response,"response");var count=Get(body,"game_count");var source=Get(body,"games");
   if(count==null||Num(count)==0||source==null)throw new IOException("A Steam não retornou jogos visíveis. Confira a conta e as permissões.");
   var rows=Arr(source).Select(x=>new CatalogGame{Id="steam:"+Str(Get(x,"appid")),Name=Clean(Get(x,"name"),300),Owned=true,SteamMinutes=Num(Get(x,"playtime_forever"))}).ToList();
   if(rows.Count!=Num(count)||rows.Any(x=>!Catalog.ValidId(x.Id)||x.Name=="")||rows.Select(x=>x.Id).Distinct().Count()!=rows.Count)throw new IOException("Lista Steam incompleta. Cache anterior preservado.");
   var map=c.Games.ToDictionary(g=>g.Id);
   foreach(var g in c.Games)g.Owned=false;
   foreach(var g in rows){
    CatalogGame old;if(!map.TryGetValue(g.Id,out old)){c.Games.Add(g);continue;}
    old.Owned=true;old.SteamMinutes=g.SteamMinutes;old.Name=g.Name;
   }
   c.Account=account;c.OwnershipComplete=true;c.OwnedUpdated=Store.Now;
  }
  public static void Details(CatalogGame g,object d){
   g.Description=Clean(Get(d,"short_description"),3000);g.Genres=Strings(Get(d,"genres"),"description");g.Categories=Strings(Get(d,"categories"),"description");
   g.Developers=Strings(Get(d,"developers"),null);g.Publishers=Strings(Get(d,"publishers"),null);
   g.ReleaseDate=Clean(Get(Get(d,"release_date"),"date"),100);g.Metacritic=Clean(Get(Get(d,"metacritic"),"score"),10);
  }
  public static List<string> Tags(string html){
   return Regex.Matches(html??"",@"(?is)<a\b[^>]*class\s*=\s*[""'][^""']*\bapp_tag\b[^""']*[""'][^>]*>(.*?)</a>").Cast<Match>().Select(m=>Clean(m.Groups[1].Value,100)).Where(t=>t!=""&&t!="+").Distinct().Take(30).ToList();
  }
  static bool ImageOk(string f){
   try{using(var img=Image.FromFile(f))return img.Width>=64&&img.Height>=64&&(long)img.Width*img.Height<43000000;}catch{return false;}
  }
  static bool VideoOk(string f,string ext){
   using(var r=new BinaryReader(File.OpenRead(f))){var b=r.ReadBytes(12);return b.Length>=12&&(ext=="mp4"?Encoding.ASCII.GetString(b,4,4)=="ftyp":b[0]==0x1a&&b[1]==0x45&&b[2]==0xdf&&b[3]==0xa3);}
  }
  static string Media(CatalogGame g,string name,string url,bool video,Func<bool> stop,Func<string,bool> validate=null){
   if(String.IsNullOrWhiteSpace(url))return null;
   Uri uri;if(!Uri.TryCreate(url,UriKind.Absolute,out uri)||!Allowed(uri,false)||uri.Host=="store.steampowered.com")return null;
   string ext=video?(uri.AbsolutePath.EndsWith(".webm",StringComparison.OrdinalIgnoreCase)?"webm":"mp4"):"jpg";
   string leaf=name+"."+ext,existing=Catalog.Media(g.Id,leaf);if(existing!=null&&(validate==null||validate(existing)))return leaf;
   string dir=Catalog.MediaDir(g.Id);Directory.CreateDirectory(dir);
   foreach(string path in new[]{Catalog.Root,Path.Combine(Catalog.Root,"media"),dir})if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Cache contém link.");
   string file=Path.Combine(dir,leaf),tmp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".part");
   try{
    long max=video?80L*1024*1024:validate!=null||name.StartsWith("shot",StringComparison.Ordinal)?24L*1024*1024:8L*1024*1024;
    using(var response=Open(url,false,stop)){
     if(response.ContentLength>max)throw new IOException("Mídia grande demais.");
     using(var input=response.GetResponseStream())using(var output=new FileStream(tmp,FileMode.CreateNew)){Copy(input,output,max,stop,true);}
    }
    if(video?!VideoOk(tmp,ext):validate!=null?!validate(tmp):!ImageOk(tmp))throw new IOException("Mídia inválida.");
    if(!File.Exists(file))File.Move(tmp,file);
    else if(validate!=null&&existing!=null&&Catalog.Media(g.Id,leaf)!=null)File.Replace(tmp,file,null);
    string saved=Catalog.Media(g.Id,leaf);
    return saved!=null&&(validate==null||validate(saved))?leaf:null;
   }catch(OperationCanceledException){throw;}catch{return null;}finally{try{File.Delete(tmp);}catch{}}
  }
  static void CopySteamArt(CatalogGame game){
   var id=game.Id.Substring(6);var cache=Path.Combine(SteamRoot.PathOf(),"appcache","librarycache");
   if(!Directory.Exists(cache))return;
   try{
    var candidates=new List<string>();
    foreach(var suffix in new[]{"library_600x900"})foreach(var ext in new[]{".jpg",".png"}){
     var p=Path.Combine(cache,id+"_"+suffix+ext);if(File.Exists(p))candidates.Add(p);
    }
    string app=Path.Combine(cache,id);
    if(Directory.Exists(app)&&(File.GetAttributes(app)&FileAttributes.ReparsePoint)==0){
     candidates.AddRange(Directory.EnumerateFiles(app).Take(100));
     foreach(string sub in Directory.EnumerateDirectories(app).Take(30)){
      if((File.GetAttributes(sub)&FileAttributes.ReparsePoint)==0)candidates.AddRange(Directory.EnumerateFiles(sub).Take(50));
     }
    }
    string best=null;int rank=0;
    foreach(string file in candidates){
     try{
      if(!new[]{".jpg",".png",".jpeg"}.Contains(Path.GetExtension(file).ToLowerInvariant())||(File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0||new FileInfo(file).Length>8*1024*1024)continue;
      string stem=Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
      if(stem.Contains("logo")||stem.Contains("icon")||stem.Contains("capsule"))continue;
      using(var img=Image.FromFile(file)){
       double ratio=(double)img.Width/img.Height;
       if(ratio>0.93||img.Width<180||(long)img.Width*img.Height>43000000)continue;
       int score=img.Width+(stem.Contains("600x900")?20000:0);
       if(score>rank){best=file;rank=score;}
      }
     }catch{}
    }
    string dir=Catalog.MediaDir(game.Id);Directory.CreateDirectory(dir);
    foreach(string path in new[]{Catalog.Root,Path.Combine(Catalog.Root,"media"),dir})if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return;
    {
     string name="cover.jpg";
     if(Catalog.Media(game.Id,name)==null&&best!=null){
      string tmp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".part");
      try{using(var img=Image.FromFile(best))img.Save(tmp,System.Drawing.Imaging.ImageFormat.Jpeg);
       if(ImageOk(tmp)&&!File.Exists(Path.Combine(dir,name)))File.Move(tmp,Path.Combine(dir,name));
      }finally{try{File.Delete(tmp);}catch{}}
     }
     if(Catalog.Media(game.Id,name)!=null)game.Cover=name;
    }
   }catch{}
  }
  static string Art(CatalogGame g,string name,string suffix,Func<bool> stop){
   var id=g.Id.Substring(6);var existing=Catalog.Media(g.Id,name+".jpg");if(existing!=null)return name+".jpg";
   foreach(var host in new[]{"https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/","https://cdn.cloudflare.steamstatic.com/steam/apps/"}){
    string result=Media(g,name,host+id+"/"+suffix+".jpg",false,stop);if(result!=null)return result;
   }
   return null;
  }
  // The Steam Store page's raw artwork is roughly 16:9. Do not accept
  // generated gradients, banners, capsule art, other games, or off-site URLs.
  public static string WallpaperUrl(string id,object details){
   if(!Catalog.ValidId(id))return null;
   foreach(string key in new[]{"background_raw","background"}){
    Uri u;string url=Str(Get(details,key));
    if(!Uri.TryCreate(url,UriKind.Absolute,out u)||!Allowed(u,false)||u.Host=="store.steampowered.com")continue;
    if(!Regex.IsMatch(u.AbsolutePath,@"/apps/"+id.Substring(6)+@"/(?:[^/]+/)*page_bg_raw\.(?:jpg|jpeg|png)\z",RegexOptions.IgnoreCase))continue;
    return u.AbsoluteUri;
   }
   return null;
  }
  public static void SelectWallpaper(CatalogGame g,Func<string,Size> measure){
   string name="wallpaper.jpg";Size size=measure(name);
   if(!Catalog.IsWallpaperSize(size.Width,size.Height)){
    name=null;size=Size.Empty;
    foreach(string f in (g.Screenshots??new List<string>()).Where(f=>Catalog.IsMediaName(f)&&f.StartsWith("shot",StringComparison.Ordinal)).Distinct()){
     Size actual=measure(f);
     if(!Catalog.IsWallpaperSize(actual.Width,actual.Height))continue;
     if((long)actual.Width*actual.Height>(long)size.Width*size.Height){name=f;size=actual;}
    }
   }
   g.Wallpaper=name;g.WallpaperSource=name==null?null:name=="wallpaper.jpg"?"steam-artwork":"steam-screenshot";
   g.WallpaperWidth=size.Width;g.WallpaperHeight=size.Height;
  }
  static void SelectCachedWallpaper(CatalogGame g){SelectWallpaper(g,name=>Catalog.WallpaperSize(Catalog.Media(g.Id,name)));}
  public static bool WallpaperDue(CatalogGame g,bool manual,bool exists){
   // Existing v0.1.0 catalog rows must migrate even during their 30-day
   // metadata TTL, or when ordinary downloads were attempted moments ago.
   if(String.IsNullOrEmpty(g.WallpaperAttempt))return true;
   bool usable=exists&&Catalog.IsWallpaperSize(g.WallpaperWidth,g.WallpaperHeight);
   if(usable&&g.WallpaperSource=="steam-artwork")return false;
   return manual||!Recent(g.WallpaperAttempt,usable?720:24);
  }
  static bool MetadataDue(CatalogGame g,Settings cfg,bool manual){
   if(!manual&&Recent(g.LastAttempt,24))return false;
   return !(Recent(g.MetaUpdated,720)&&Catalog.Media(g.Id,g.Cover)!=null&&(!cfg.Trailers||Catalog.Media(g.Id,g.Trailer)!=null)&&g.Screenshots.Count>0&&!String.IsNullOrWhiteSpace(g.Description)&&(g.Tags.Count>0||g.Genres.Count>0));
  }
  static void ProcessGame(CatalogGame g,Settings cfg,Func<bool> stop,bool meta,bool wallpaper){
   string id=g.Id.Substring(6),url="https://store.steampowered.com/api/appdetails?appids="+id+"&l=brazilian";
   object d=Get(Get(Store.Parse<object>(Text(url,false,stop)),id),"data");
   if(d==null||Str(Get(d,"steam_appid"))!=id)throw new IOException("Metadados indisponíveis.");
   if(wallpaper){
    string raw=WallpaperUrl(g.Id,d)??("https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/"+id+"/page_bg_raw.jpg");
    Media(g,"wallpaper",raw,false,stop,p=>!Catalog.WallpaperSize(p).IsEmpty);
    SelectCachedWallpaper(g);
   }
   if(meta){
    Details(g,d);
    if(!Recent(g.MetaUpdated,720)||g.Tags.Count==0)try{
     var tags=Tags(Text("https://store.steampowered.com/app/"+id+"/?l=brazilian",false,stop));if(tags.Count>0)g.Tags=tags;
    }catch(OperationCanceledException){throw;}catch{}
    g.Cover=Art(g,"cover","library_600x900",stop)??g.Cover;
    // Legacy heroes remain available in existing caches, but no new
    // panoramic hero is requested as a substitute for wallpaper.
    g.Header=Media(g,"header",Str(Get(d,"header_image")),false,stop)??g.Header;
   }
   if(meta||(wallpaper&&g.Wallpaper==null)){
    var shots=Arr(Get(d,"screenshots")).Take(4).ToList();
    for(int i=0;i<shots.Count;i++){
     string f=Media(g,"shot"+(i+1),Str(Get(shots[i],"path_full")),false,stop);
     if(f!=null&&!g.Screenshots.Contains(f))g.Screenshots.Add(f);
     // During a wallpaper-only migration stop as soon as a suitable
     // screenshot has been saved; never download the trailer again here.
     if(!meta&&f!=null&&!Catalog.WallpaperSize(Catalog.Media(g.Id,f)).IsEmpty)break;
    }
   }
   // Reuse the best existing original screenshot if there is no proper
   // artwork. No duplicate image and no synthetic upscaling.
   if(wallpaper||meta)SelectCachedWallpaper(g);
   if(meta){
    if(cfg.Trailers&&Catalog.Media(g.Id,g.Trailer)==null){
     foreach(var movie in Arr(Get(d,"movies")).OrderByDescending(x=>Flag(Get(x,"highlight"))).Take(3)){
      string video=Str(Get(Get(movie,"mp4"),"480"));if(video=="")video=Str(Get(Get(movie,"webm"),"480"));
      string f=Media(g,"trailer",video,true,stop);if(f!=null){g.Trailer=f;g.TrailerName=Clean(Get(movie,"name"),200);break;}
     }
    }
    g.MetaUpdated=Store.Now;
   }
  }
  public static Catalog Run(Settings cfg,bool manual,Func<bool> stop,Action<string> status){
   Directory.CreateDirectory(Catalog.Root);var c=Catalog.ReadForWrite();c.LastWarning=null;
   Local(c,LibraryScan.SteamOnly());Save(c);
   if(stop())return c;
   string account=String.IsNullOrWhiteSpace(cfg.SteamId)?SteamRoot.RecentUser():cfg.SteamId;
   if(!String.IsNullOrEmpty(cfg.ProtectedKey)&&!Regex.IsMatch(account??"",@"\A[0-9]{17}\z")){
    c.LastWarning="Informe um SteamID64 para consultar os jogos da conta.";Save(c);
   }
   try{
    if(!String.IsNullOrEmpty(cfg.ProtectedKey)&&Regex.IsMatch(account??"",@"\A[0-9]{17}\z")&&(manual||((c.Account!=account||!Recent(c.OwnedUpdated,6))&&(c.AttemptAccount!=account||!Recent(c.OwnedAttempt,1))))){
     c.OwnedAttempt=Store.Now;c.AttemptAccount=account;Save(c);
     status("Consultando jogos da conta Steam...");
     string key=cfg.Key();
     var response=Store.Parse<object>(Text("https://api.steampowered.com/IPlayerService/GetOwnedGames/v1/?key="+Uri.EscapeDataString(key)+"&steamid="+account+"&include_appinfo=1&include_played_free_games=1&format=json",true,stop));
     Ownership(c,account,response);Save(c);
    }
   }catch(OperationCanceledException){return c;}catch{c.LastWarning="Não foi possível consultar a conta Steam. Verifique chave, SteamID e visibilidade dos jogos.";Save(c);}
   var list=c.Games.Where(g=>g.Installed).OrderBy(g=>g.LastAttempt).ToList();int i=0;
   foreach(var g in list){
    if(stop())break;
    i++;
    bool meta=MetadataDue(g,cfg,manual),wallpaper=WallpaperDue(g,manual,Catalog.Media(g.Id,g.Wallpaper)!=null);
    if(!meta&&!wallpaper)continue;
    if(meta)g.LastAttempt=Store.Now;
    if(wallpaper){
     g.WallpaperAttempt=Store.Now;SelectCachedWallpaper(g);
     // A completed download recovered after cancellation need not be fetched.
     if(g.WallpaperSource=="steam-artwork")wallpaper=false;
    }
    status((wallpaper?"Wallpaper ":"Metadados ")+i+"/"+list.Count+" • "+g.Name);
    if(meta)CopySteamArt(g);Save(c);
    if(!meta&&!wallpaper)continue;
    try{ProcessGame(g,cfg,stop,meta,wallpaper);}
    catch(OperationCanceledException){
     if(meta)g.LastAttempt=null;if(wallpaper)g.WallpaperAttempt=null;
     SelectCachedWallpaper(g);Save(c);break;
    }catch{c.LastWarning="Algumas mídias Steam não estão disponíveis. O cache anterior foi preservado.";}
    Save(c);
   }
   if(!stop()&&!String.IsNullOrEmpty(cfg.ProtectedKey)){
    int icons=manual?512:128;int n=0;
    foreach(var game in list){
     if(stop())break;
     n++;
     try{SyncAchievements(cfg,game.Id,manual,false,stop,()=>status("Conquistas "+n+"/"+list.Count+" • "+game.Name),ref icons);}
     catch(OperationCanceledException){break;}catch{}
    }
   }
   Save(c);status("Concluído");return c;
  }
  static void Save(Catalog c){c.Updated=Store.Now;Store.Atomic(Catalog.FileName,c);}
 }
}

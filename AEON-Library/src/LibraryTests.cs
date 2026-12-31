using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
namespace Aeon {
 static class LibraryTests {
  static void Check(bool value,string msg){if(!value)throw new Exception(msg);}
  static void CString(BinaryWriter w,string text){w.Write(System.Text.Encoding.UTF8.GetBytes(text));w.Write((byte)0);}
  static void Branch(BinaryWriter w,string name){w.Write((byte)0);CString(w,name);}
  static void Field(BinaryWriter w,string name,string text){w.Write((byte)1);CString(w,name);CString(w,text);}
  static void End(BinaryWriter w){w.Write((byte)8);}
  static MemoryStream BinaryAchievementFixture(string appid){
   var ms=new MemoryStream();
   using(var w=new BinaryWriter(ms,System.Text.Encoding.UTF8,true)){
    Branch(w,appid);Branch(w,"stats");Branch(w,"1");
    w.Write((byte)2);CString(w,"type");w.Write(4);
    Branch(w,"bits");Branch(w,"0");Field(w,"name","SECRET");Branch(w,"display");Branch(w,"desc");
    Field(w,"english","English fallback.");Field(w,"brazilian","Texto oculto em português.");
    End(w);End(w);End(w);
    Branch(w,"1");Field(w,"name","LAST");Branch(w,"display");Field(w,"desc","English-only local text.");End(w);End(w);
    End(w);End(w);End(w);End(w);End(w);
   }
   ms.Position=0;return ms;
  }
  public static int Run(){
   var log=new List<string>();int code=0;string tmp=Path.Combine(Path.GetTempPath(),"AEON-wallpaper-"+Guid.NewGuid().ToString("N"));
   try{
    var c=new Catalog();
    Sync.Local(c,new[]{new Game{Id="steam:42",Name="Game"}});
    Sync.Ownership(c,"76561198000000000",Store.Parse<object>("{\"response\":{\"game_count\":2,\"games\":[{\"appid\":42,\"name\":\"Game\",\"playtime_forever\":120},{\"appid\":78,\"name\":\"Uninstalled\"}]}}"));
    Check(c.Games.Count==2&&c.Find("steam:42").Installed&&c.Find("steam:78").Owned&&!c.Find("steam:78").Installed,"merge installed and owned");
    Sync.Local(c,new Game[0]);Check(c.Find("steam:42").EverInstalled&&!c.Find("steam:42").Installed&&c.Visible.Count()==2,"uninstall preserves");
    try{Sync.Ownership(c,"other",Store.Parse<object>("{\"response\":{}}"));throw new Exception("empty ownership accepted");}catch(IOException){}
    Check(c.Find("steam:78").Owned&&c.Account=="76561198000000000","private profile preserves catalog");
    log.Add("PASS: installed/owned merge, playtime, uninstall, private profile preservation");
    var row=c.Find("steam:42");
    Sync.Details(row,Store.Parse<object>("{\"short_description\":\"Hello <b>world</b> &amp; Steam\",\"genres\":[{\"description\":\"RPG\"}],\"developers\":[\"Studio\"],\"categories\":[{\"description\":\"Controller\"}]}"));
    Check(row.Description=="Hello world & Steam"&&row.Genres[0]=="RPG"&&row.Developers[0]=="Studio"&&row.Categories[0]=="Controller","metadata");
    row.Tags=Sync.Tags("<a class=\"app_tag\">Action</a><a class=\"app_tag\"> RPG </a><a class=\"app_tag\">+</a>");
    Check(row.Tags.SequenceEqual(new[]{"Action","RPG"}),"tags");
    Check(Catalog.MediaDir("steam:../x")==null&&Catalog.Media("steam:42","../cover.jpg")==null,"path constraints");
    var parsed=Store.Parse<Catalog>(Store.Json(c));Check(parsed.Find("steam:42").Tags.Count==2&&parsed.Visible.Count()==2,"contract roundtrip");
    log.Add("PASS: metadata, Steam tags, confined cache paths, catalog serialization");
    Directory.CreateDirectory(tmp);
    // Existing installs must upgrade immediately, without invalidating the
    // catalog, playtime, legacy banner, or previous download timestamps.
    row.MetaUpdated=row.LastAttempt=Store.Now;row.Hero="hero.jpg";
    Check(Sync.WallpaperDue(row,false,false),"old schema triggers immediate wallpaper migration");
    const string raw="https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/42/abc/page_bg_raw.jpg?t=123";
    var fields=new Dictionary<string,object>{{"background_raw",raw}};
    Check(Sync.WallpaperUrl(row.Id,fields)==raw,"Steam raw artwork URL");
    foreach(string bad in new[]{
     "https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/42/page_bg_generated_v6b.jpg",
     "https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/42/library_hero.jpg",
     "https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/43/page_bg_raw.jpg",
     "http://shared.fastly.steamstatic.com/store_item_assets/steam/apps/42/page_bg_raw.jpg",
     "https://example.com/apps/42/page_bg_raw.jpg"}){
     fields["background_raw"]=bad;Check(Sync.WallpaperUrl(row.Id,fields)==null,"reject invalid wallpaper source");
    }
    Check(Catalog.IsMediaName("wallpaper.jpg")&&!Catalog.IsMediaName("../wallpaper.jpg"),"new cache path confined");
    var resolutions=new Dictionary<string,Size>{
     {"wallpaper.jpg",new Size(1438,810)},{"hero.jpg",new Size(3840,1240)},
     {"shot1.jpg",new Size(1920,1080)},{"shot2.jpg",new Size(3840,2160)},{"shot3.jpg",new Size(460,215)},{"shot4.jpg",new Size(1920,620)}};
    foreach(var entry in resolutions){
     using(var bmp=new Bitmap(entry.Value.Width,entry.Value.Height))bmp.Save(Path.Combine(tmp,entry.Key),ImageFormat.Jpeg);
     Check(Catalog.WallpaperSize(Path.Combine(tmp,entry.Key)).IsEmpty!=Catalog.IsWallpaperSize(entry.Value.Width,entry.Value.Height),"inspect decoded pixels "+entry.Key);
    }
    Func<string,Size> measure=name=>Catalog.WallpaperSize(Path.Combine(tmp,name));
    row.Screenshots=new List<string>{"shot1.jpg","shot2.jpg","shot3.jpg","shot4.jpg","hero.jpg","../outside.jpg"};
    Sync.SelectWallpaper(row,measure);
    Check(row.Wallpaper=="wallpaper.jpg"&&row.WallpaperWidth==1438&&row.WallpaperHeight==810&&row.WallpaperSource=="steam-artwork","raw official art wins over screenshots");
    row.WallpaperAttempt=Store.Now;Check(!Sync.WallpaperDue(row,false,true)&&!Sync.WallpaperDue(row,true,true),"no repeated downloaded art");
    File.Delete(Path.Combine(tmp,"wallpaper.jpg"));
    Sync.SelectWallpaper(row,measure);
    Check(row.Wallpaper=="shot2.jpg"&&row.WallpaperWidth==3840&&row.WallpaperHeight==2160&&row.WallpaperSource=="steam-screenshot","highest-resolution eligible cached screenshot without copy");
    Check(!Sync.WallpaperDue(row,false,true)&&Sync.WallpaperDue(row,true,true),"cached fallback throttled; manual may improve");
    File.Delete(Path.Combine(tmp,"shot1.jpg"));File.Delete(Path.Combine(tmp,"shot2.jpg"));
    Sync.SelectWallpaper(row,measure);
    Check(row.Wallpaper==null&&row.WallpaperWidth==0&&row.Hero=="hero.jpg","reject small headers and panoramic heroes; preserve legacy cache");
    Check(!Sync.WallpaperDue(row,false,false)&&Sync.WallpaperDue(row,true,false),"failed attempt daily or manual retry");
    row.WallpaperAttempt=DateTime.UtcNow.AddHours(-25).ToString("o");
    Check(Sync.WallpaperDue(row,false,false),"missing artwork retries after throttle");
    Check(c.Schema==1&&c.Find("steam:42").Hero=="hero.jpg"&&c.Find("steam:42").SteamMinutes==120,"schema and legacy data preserved");
    log.Add("PASS: Steam raw artwork source, decoded resolution/aspect validation, cached screenshot fallback, legacy migration, retry and preservation");
    string account="76561198000000000";
    var pack=new AchievementPack{GameId="steam:42"};
    var realIcon="https://cdn.akamai.steamstatic.com/steamcommunity/public/images/apps/42/abc123.jpg";
    var def=Store.Parse<object>(@"{""game"":{""gameName"":""Fixture"",""availableGameStats"":{""achievements"":[
      {""name"":""FIRST"",""displayName"":""Primeiro passo"",""description"":""Complete o começo."",""hidden"":0,""icon"":""http://cdn.akamai.steamstatic.com/steamcommunity/public/images/apps/42/abc123.jpg""},
      {""name"":""SECRET"",""displayName"":""Segredo"",""description"":""Encontre a sala secreta."",""hidden"":1},
      {""name"":""LAST"",""displayName"":""Final"",""description"":""Termine o jogo."",""hidden"":0}]}}}");
    Sync.AchievementDefinitions(pack,def);
    Check(pack.DefinitionsKnown&&pack.Items.Count==3&&pack.Items[1].Hidden&&pack.Items.All(a=>a.State==-1),"schema localized, hidden, no fabricated progress");
    Check(pack.Items[0].IconUrl==realIcon&&Catalog.IsMediaName(pack.Items[0].Icon)&&pack.Items[0].Icon==Sync.AchievementIconName(realIcon),"safe official icon names");
    Check(Sync.AchievementIconUrl("steam:42","https://evil.example/steamcommunity/public/images/apps/42/a.jpg")==null&&Sync.AchievementIconUrl("steam:42","https://cdn.akamai.steamstatic.com/steamcommunity/public/images/apps/99/a.jpg")==null,"reject external and cross-title icons");
    Check(Sync.AchievementIconUrl("steam:42","https://steamcdn-a.akamaihd.net/steamcommunity/public/images/apps/42/a.jpg")=="https://cdn.akamai.steamstatic.com/steamcommunity/public/images/apps/42/a.jpg","legacy CDN normalized");
    var personal=Store.Parse<object>(@"{""playerstats"":{""steamID"":""76561198000000000"",""success"":true,""achievements"":[{""apiname"":""FIRST"",""achieved"":1,""unlocktime"":1700000000},{""apiname"":""SECRET"",""achieved"":0,""unlocktime"":0}]}}");
    Sync.AchievementProgress(pack,account,personal);
    Check(pack.Items[0].State==1&&pack.Items[0].UnlockTime==1700000000&&pack.Items[1].State==0&&pack.Items[2].State==-1&&pack.Status=="partial","partial response never treats omitted achievement as locked");
    Check(pack.StateOf(pack.Items[0],"76561198000000001")==-1&&pack.StateOf(pack.Items[0],account)==1,"per-account privacy");
    var before=Store.Json(pack);
    try{Sync.AchievementProgress(pack,account,Store.Parse<object>(@"{""playerstats"":{""success"":false}}"));throw new Exception("private response accepted");}catch(IOException){}
    Check(Store.Json(pack)==before,"private response preserves last known progress");
    try{Sync.AchievementProgress(pack,"76561198000000001",personal);throw new Exception("wrong account accepted");}catch(IOException){}
    Check(Store.Json(pack)==before,"wrong account does not change cache");
    var global=Store.Parse<object>(@"{""achievementpercentages"":{""achievements"":[{""name"":""FIRST"",""percent"":91.25},{""name"":""SECRET"",""percent"":3.7},{""name"":""LAST"",""percent"":-9}]}}");
    Sync.AchievementPercentages(pack,global);Check(pack.Items[0].Percent==91.25&&pack.Items[1].Percent==3.7&&pack.Items[2].Percent==-1,"global rarity exact and invalid ignored");
    Sync.AchievementDefinitions(pack,def);Check(pack.Items[0].State==1&&pack.Items[0].Percent==91.25,"refresh definitions preserves valid personal and global data");
    var achCopy=Store.Parse<AchievementPack>(Store.Json(pack));Check(achCopy.Items[0].Description=="Complete o começo."&&achCopy.Items[0].UnlockTime==1700000000&&achCopy.Items[1].Hidden,"achievement contract roundtrip");
    Sync.ClearAchievementAccount(pack,"76561198000000001");Check(pack.Items.All(a=>a.State==-1&&a.UnlockTime==0)&&pack.Items[0].Percent==91.25&&pack.ProgressUtc==null,"account change removes previous personal state");
    var empty=new AchievementPack{GameId="steam:99"};
    Sync.AchievementDefinitions(empty,Store.Parse<object>(@"{""game"":{""gameName"":""No achievements"",""gameVersion"":""1""}}"));
    Check(empty.DefinitionsKnown&&empty.Items.Count==0,"authoritative no-achievement schema");
    Check(AchievementPack.PathFor("steam:../42")==null&&AchievementPack.FormatDate(0)==null,"confined file and missing dates");
    log.Add("PASS: localized achievement schema, icon safety, real unlock dates, global rarity, hidden state, partial/private responses, account isolation and cache roundtrip");
    // Old caches may contain complete schema timestamps but no hidden text.
    var legacy=Store.Parse<AchievementPack>(Store.Json(achCopy));legacy.Items[1].Description=null;legacy.Items[2].Description="";
    Check(legacy.DescriptionAttemptUtc==null&&legacy.DefinitionsKnown,"old cache is eligible for independent description repair");
    var alt=Store.Parse<object>(@"{""response"":{""achievements"":[{""internal_name"":""FIRST"",""localized_desc"":""Never overwrite existing""},{""internal_name"":""SECRET"",""localized_desc"":""Encontre o segredo.""},{""internal_name"":""UNKNOWN"",""localized_desc"":""Do not add this""}]}}");
    Check(Sync.AchievementDescriptions(legacy,alt)==1&&legacy.Items[1].Description=="Encontre o segredo."&&legacy.Items[0].Description==achCopy.Items[0].Description&&legacy.Items.Count==3,"exact ID alternate response fills missing only");
    Check(legacy.Items[1].Hidden&&legacy.Items[1].State==achCopy.Items[1].State&&legacy.Items[0].UnlockTime==achCopy.Items[0].UnlockTime&&legacy.Items[1].Percent==achCopy.Items[1].Percent,"supplement leaves personal data untouched");
    string cached=Store.Json(legacy);
    try{Sync.AchievementDescriptions(legacy,Store.Parse<object>(@"{""response"":{""achievements"":[{""internal_name"":""LAST"",""localized_desc"":""A""},{""internal_name"":""LAST"",""localized_desc"":""B""}]}}"));throw new Exception("ambiguous IDs accepted");}catch(IOException){}
    Check(cached==Store.Json(legacy),"invalid alternate response has no partial mutation");
    legacy.Items[1].Description=null;legacy.Items[2].Description=null;
    using(var other=BinaryAchievementFixture("99"))Check(Sync.LocalAchievementDescriptions(legacy,other)==0,"never match another game");
    using(var local=BinaryAchievementFixture("42")){
     var bytes=local.ToArray();using(var truncated=new MemoryStream(bytes.Take(bytes.Length-9).ToArray())){
      try{Sync.LocalAchievementDescriptions(legacy,truncated);throw new Exception("truncated cache accepted");}catch(IOException){}
     }
     Check(legacy.Items[1].Description==null,"truncated cache does not mutate");
     Check(Sync.LocalAchievementDescriptions(legacy,local)==2&&legacy.Items[1].Description=="Texto oculto em português."&&legacy.Items[2].Description=="English-only local text.","local schema: Brazilian PT preferred, English/direct fallback");
    }
    legacy.DescriptionAttemptUtc=Store.Now;
    Sync.AchievementDefinitions(legacy,Store.Parse<object>(@"{""game"":{""gameName"":""Fixture"",""availableGameStats"":{""achievements"":[{""name"":""SECRET"",""displayName"":""Segredo"",""hidden"":1}]}}}"));
    Check(legacy.Items[0].Description=="Texto oculto em português."&&legacy.Items[0].Hidden,"ordinary definition refresh cannot erase recovered hidden text");
    var repaired=Store.Parse<AchievementPack>(Store.Json(legacy));
    Check(repaired.Items[0].Description==legacy.Items[0].Description&&repaired.DescriptionAttemptUtc==legacy.DescriptionAttemptUtc,"recovery persists to schema 1 cache");
    log.Add("PASS: hidden descriptions from alternate Steam API and local binary schema, exact IDs, locale fallback, old cache migration and fail-closed parser");


   }catch(Exception ex){log.Add("FAIL: "+ex);code=1;}
   finally{try{Directory.Delete(tmp,true);}catch{}}
   File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"library-test.txt"),log);return code;
  }
 }
}

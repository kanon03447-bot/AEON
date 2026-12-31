using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Text;
using System.Drawing;
namespace Aeon {
 public sealed class CatalogGame {
  public string Id,Name,Description,ReleaseDate,Metacritic,LastAttempt,MetaUpdated;
  public string Cover,Hero,Header,Trailer,TrailerName;
  // Schema 1 stays compatible with older read-only consumers.
  public string Wallpaper,WallpaperSource,WallpaperAttempt;
  public int WallpaperWidth,WallpaperHeight;
  public bool Installed,Owned,EverInstalled;
  public int SteamMinutes;
  public List<string> Tags=new List<string>(),Genres=new List<string>(),Categories=new List<string>(),Developers=new List<string>(),Publishers=new List<string>(),Screenshots=new List<string>();
 }
 public sealed class Catalog {
  public int Schema=1;
  public string Account,Updated,OwnedUpdated,OwnedAttempt,AttemptAccount,LastWarning;
  public bool OwnershipComplete;
  public List<CatalogGame> Games=new List<CatalogGame>();
  public static string Root{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AEON","Library");}}
  public static string FileName{get{return Path.Combine(Root,"catalog.json");}}
  public static bool ValidId(string id){return id!=null&&Regex.IsMatch(id,@"\Asteam:[1-9][0-9]{0,9}\z");}
  public static Catalog Read(){try{return ReadForWrite();}catch{return new Catalog();}}
  public static Catalog ReadForWrite(){
   if(!File.Exists(FileName))return new Catalog();
   {
    using(var f=new FileStream(FileName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
    using(var reader=new StreamReader(f,Encoding.UTF8)){
     if(f.Length>64L*1024*1024)throw new InvalidDataException("Catálogo muito grande.");
     var c=Store.Parse<Catalog>(reader.ReadToEnd());
     if(c==null||c.Schema!=1||c.Games==null)throw new InvalidDataException("Catálogo inválido ou de versão desconhecida.");
     if(c.Games.Any(g=>g==null||!ValidId(g.Id)||String.IsNullOrWhiteSpace(g.Name))||c.Games.Select(g=>g.Id).Distinct().Count()!=c.Games.Count)throw new InvalidDataException("Entradas inválidas no catálogo.");
     foreach(var g in c.Games){
      g.Tags=g.Tags??new List<string>();g.Genres=g.Genres??new List<string>();g.Categories=g.Categories??new List<string>();g.Screenshots=g.Screenshots??new List<string>();g.Developers=g.Developers??new List<string>();g.Publishers=g.Publishers??new List<string>();
     }
     return c;
    }
   }
  }
  public CatalogGame Find(string id){return Games.FirstOrDefault(x=>String.Equals(x.Id,id,StringComparison.OrdinalIgnoreCase));}
  [System.Web.Script.Serialization.ScriptIgnore] public IEnumerable<CatalogGame> Visible{get{return Games.Where(g=>g.Owned||g.Installed||g.EverInstalled);}}
  public static string MediaDir(string id){
   return ValidId(id)?Path.Combine(Root,"media",id.Substring(6)):null;
  }
  public static bool IsWallpaperSize(int width,int height){
   if(width<1280||height<720||(long)width*height>43000000)return false;
   double ratio=(double)width/height;
   return ratio>=1.45&&ratio<=2.1;
  }
  public static Size WallpaperSize(string file){
   if(String.IsNullOrEmpty(file))return Size.Empty;
   try{
    using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
     if(f.Length>24L*1024*1024)return Size.Empty;
     using(var img=Image.FromStream(f,false,false))
      return IsWallpaperSize(img.Width,img.Height)?img.Size:Size.Empty;
    }
   }catch{return Size.Empty;}
  }
  public static bool IsMediaName(string name){
   return !String.IsNullOrEmpty(name)&&Regex.IsMatch(name,@"\A(?:(?:cover|hero|header|wallpaper|shot[1-4])\.(?:jpg|png)|trailer\.(?:mp4|webm)|ach_[a-f0-9]{32}\.jpg)\z");
  }
  public static string Media(string id,string name){
   var dir=MediaDir(id);
   if(dir==null||!IsMediaName(name))return null;
   string p=Path.Combine(dir,name);
   try{
    foreach(string f in new[]{Root,Path.Combine(Root,"media"),dir,p})if((File.GetAttributes(f)&FileAttributes.ReparsePoint)!=0)return null;
    return File.Exists(p)?p:null;
   }catch{return null;}
  }
 }
}

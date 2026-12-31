using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;
namespace Aeon {
 public sealed class Tile {
  public Game G;public Link L;public double Time;public DateTime Last;
  public bool Active;
  public CatalogGame Metadata;
  public bool Installed=true;
  public string PlayLabel{get{return Active?"Voltar":Installed?"Jogar":"Instalar";}}
  public string Name{get{return G.Name;}}
  public static Tile AchievementTarget(ViewRequest view,DeckSettings cfg,Catalog catalog){
   if(!view.ValidAchievements)throw new InvalidDataException("Sessão de conquistas inválida.");
   var g=view.Games[0];var info=catalog.Find(g.Id);
   return new Tile{G=g,L=cfg.Links.LastOrDefault(l=>Identify.Same(l.Id,g.Id))??new Link{Id=g.Id},Metadata=info,Installed=true,Active=true};
  }
  public static List<Tile> Load(ViewRequest view,DeckSettings cfg){return Load(view,cfg,Catalog.Read());}
  public static List<Tile> Load(ViewRequest view,DeckSettings cfg,Catalog catalog){
   var links=cfg.Links.GroupBy(l=>l.Id,StringComparer.OrdinalIgnoreCase).ToDictionary(b=>b.Key,b=>b.Last(),StringComparer.OrdinalIgnoreCase);
   var games=Deck.Merge(view.Games,catalog.Visible.Select(g=>new Game{Id=g.Id,Name=g.Name,Source="steam",Confidence="catalog"}),cfg);
   var tiles=new Dictionary<string,Tile>(StringComparer.OrdinalIgnoreCase);
   foreach(var g in games){Link link;tiles[g.Id]=new Tile{G=g,L=links.TryGetValue(g.Id,out link)?link:new Link{Id=g.Id}};}
   var metadata=catalog.Games.ToDictionary(g=>g.Id,StringComparer.OrdinalIgnoreCase);
   foreach(var t in tiles.Values){
    CatalogGame info;if(metadata.TryGetValue(t.G.Id,out info))t.Metadata=info;
    if(t.Metadata!=null&&!String.IsNullOrWhiteSpace(t.Metadata.Name))t.G.Name=t.Metadata.Name;
    if(Deck.SteamId(t.G)!=null)t.Installed=Directory.Exists(t.G.Root)||File.Exists(t.G.Exe);
   }
   var ids=new HashSet<string>();
   Action<Session,bool> add=(s,running)=>{
    Tile t;
    if(s==null||s.GameId==null||!tiles.TryGetValue(s.GameId,out t)||!ids.Add(s.Id))return;
    t.Time+=s.ForegroundSeconds;
    DateTime last;if(DateTime.TryParse(s.LastSeenUtc,out last)&&last>t.Last)t.Last=last;
    t.Active|=running&&s.State!="ending";if(t.Active)t.Installed=true;
   };
   foreach(var s in view.Active)add(s,true);
   if(File.Exists(Deck.History))using(var f=new FileStream(Deck.History,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
   using(var sr=new StreamReader(f)){
    string line;while((line=sr.ReadLine())!=null)try{add(Store.Parse<Session>(line),false);}catch{}
   }
   return tiles.Values.OrderByDescending(t=>t.Last).ThenBy(t=>t.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
  }
  public static int Variant(string id){
   uint h=2166136261;foreach(char c in id)h=unchecked((h^c)*16777619);
   return (int)(h%8);
  }
 }
 // One worker, newest viewport first. Only the UI thread touches the display cache.
 public sealed class Artwork:IDisposable {
  readonly AutoResetEvent wake=new AutoResetEvent(false);
  readonly object sync=new object();
  readonly Thread thread;readonly int w,h,coverW,coverH;
  readonly Action<Action> ui;
  public Action Redraw;
  readonly Dictionary<string,Bitmap> covers=new Dictionary<string,Bitmap>();
  readonly Queue<string> age=new Queue<string>();
  List<Tile> queue=new List<Tile>();Tile hero;volatile bool stopping;
  string desired,shown,cache,displayedSource;Bitmap atlas,defaultHero;
  public Bitmap Current,Previous;
  public long FadeStart;public Func<long> Clock;
  public bool Motion=true;
  public static string Assets(string name){return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets",name);}
  public Artwork(int width,int height,Action<Action> dispatch){
   w=width;h=height;ui=dispatch;
   // Cache thumbnails near their display size, with a little oversampling.
   // Round to an even width so the bitmap is always exactly 2:3.
   coverW=Math.Max(160,Math.Min(360,2*(int)Math.Ceiling((ConsoleScreen.CardWidth+ConsoleScreen.FocusExtra)*height/900.0*1.25/2)));
   coverH=coverW*3/2;
   thread=new Thread(Work){IsBackground=true,Name="AEON Art",Priority=ThreadPriority.BelowNormal};thread.Start();
  }
  static string PathOfSteam(){
   try{
    string root=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null) as string;
    if(String.IsNullOrEmpty(root))root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam");
    return Path.Combine(root,"appcache","librarycache");
   }catch{return "";}
  }
  readonly Dictionary<string,string[]> locations=new Dictionary<string,string[]>();
  // Select the dedicated wallpaper before considering older cached artwork.
  // Existing catalog 1 screenshots also work before Library is upgraded.
  public static string PreferredWallpaper(CatalogGame info,Func<string,string> local){
   if(info==null)return null;
   string p=local(info.Wallpaper);
   if(!Catalog.WallpaperSize(p).IsEmpty)return p;
   string best=null;long pixels=0;
   foreach(string shot in info.Screenshots??new List<string>()){
    p=local(shot);Size z=Catalog.WallpaperSize(p);
    if((long)z.Width*z.Height>pixels){pixels=(long)z.Width*z.Height;best=p;}
   }
   if(best!=null)return best;
   p=local(info.Hero);return Catalog.WallpaperSize(p).IsEmpty?null:p;
  }
  static string Alternate(Tile t,bool wide){
   // A store header is a cover fallback only; never stretch it as wallpaper.
   return wide||t.Metadata==null?null:Catalog.Media(t.G.Id,t.Metadata.Header);
  }
  string Find(Tile t,bool wide){
   if(t==null)return null;
   var custom=wide?t.L.Hero:t.L.Cover;if(File.Exists(custom))return custom;
   if(t.Metadata!=null){
    string local=wide?PreferredWallpaper(t.Metadata,f=>Catalog.Media(t.G.Id,f)):Catalog.Media(t.G.Id,t.Metadata.Cover);
    if(local!=null)return local;
   }
   string id=Deck.SteamId(t.G);
   if(id==null||String.IsNullOrEmpty(cache))return Alternate(t,wide);
   string[] paths;
   if(!locations.TryGetValue(id,out paths)){
    paths=new string[2];locations[id]=paths;
    string dir=Path.Combine(cache,id);
    var candidates=new List<string>();
    foreach(string suffix in new[]{"library_600x900","library_hero","portrait","hero","header"})
     foreach(string ext in new[]{".jpg",".png"}){
      string f=Path.Combine(cache,id+"_"+suffix+ext);
      if(File.Exists(f))candidates.Add(f);
     }
    if(Directory.Exists(dir))candidates.AddRange(Directory.EnumerateFiles(dir).Where(f=>new[]{".jpg",".png",".jpeg"}.Contains(Path.GetExtension(f).ToLowerInvariant())).Take(40));
    int[] best={0,0};
    foreach(string file in candidates){
     string n=Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
     if(n.Contains("logo")||n.Contains("icon"))continue;
     try{
      using(var fs=File.OpenRead(file))using(var img=Image.FromStream(fs,false,false)){
       double aspect=(double)img.Width/img.Height;
       int i=aspect>1.45?1:aspect<0.93?0:-1;
       if(i<0||img.Width<180||(i==1&&!Catalog.IsWallpaperSize(img.Width,img.Height)))continue;
       int rank=img.Width+(n.Contains(i==0?"600x900":"hero")?20000:0);
       if(rank>best[i]){paths[i]=file;best[i]=rank;}
      }
     }catch{}
    }
   }
   return paths[wide?1:0]??Alternate(t,wide);
  }
  static void Crop(Graphics g,Image im,Rectangle dest,Rectangle src){
   double r=(double)dest.Width/dest.Height,ar=(double)src.Width/src.Height;
   if(r>ar){int nh=Math.Max(1,(int)(src.Width/r));src.Y+=(src.Height-nh)/2;src.Height=nh;}
   else{int nw=Math.Max(1,(int)(src.Height*r));src.X+=(src.Width-nw)/2;src.Width=nw;}
   g.DrawImage(im,dest,src,GraphicsUnit.Pixel);
  }
  public static Rectangle Fit(Rectangle bounds,Size size,float maxScale,float yAlign){
   if(size.Width<=0||size.Height<=0||bounds.Width<=0||bounds.Height<=0)return Rectangle.Empty;
   double ratio=Math.Min(maxScale,Math.Min((double)bounds.Width/size.Width,(double)bounds.Height/size.Height));
   int width=Math.Max(1,(int)Math.Round(size.Width*ratio)),height=Math.Max(1,(int)Math.Round(size.Height*ratio));
   return new Rectangle(bounds.X+(bounds.Width-width)/2,bounds.Y+(int)Math.Round((bounds.Height-height)*yAlign),width,height);
  }
  static Rectangle DrawFit(Graphics g,Image img,Rectangle dest,bool wide){
   Rectangle fitted=Fit(dest,img.Size,wide?1.25f:1.5f,wide?.56f:.5f);
   using(var attrs=new ImageAttributes()){
    attrs.SetWrapMode(WrapMode.TileFlipXY);
    g.DrawImage(img,fitted,0,0,img.Width,img.Height,GraphicsUnit.Pixel,attrs);
   }
   return fitted;
  }
  static Rectangle DrawFile(Graphics g,string path,Rectangle dest,bool wide){
   if(String.IsNullOrEmpty(path))return Rectangle.Empty;
   try{using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
    if(stream.Length>48*1024*1024)return Rectangle.Empty;
    using(var img=Image.FromStream(stream,false,false)){
     if((long)img.Width*img.Height>43000000)return Rectangle.Empty;
     return DrawFit(g,img,dest,wide);
    }
   }}catch{return Rectangle.Empty;}
  }
  static void Shade(Graphics g,Rectangle r,int a,int b,float angle){
   using(var brush=new LinearGradientBrush(r,Color.FromArgb(a,6,11,18),Color.FromArgb(b,6,11,18),angle))g.FillRectangle(brush,r);
  }
  void FrameHero(Graphics g,Rectangle r){
   if(r.Width<=1||r.Height<=1)return;
   // Fade the edges of the actual image into its dark matte, rather than
   // zooming a panoramic hero or small store header to fill the monitor.
   int fade=Math.Max(1,(int)(r.Height*.18));
   Shade(g,new Rectangle(r.X,r.Y,r.Width,fade),255,0,90);
   Shade(g,new Rectangle(r.X,r.Bottom-fade,r.Width,fade),0,255,90);
   if(r.X>0){
    int edge=Math.Max(1,Math.Min(r.Width/5,(int)(w*.12)));
    Shade(g,new Rectangle(r.X,r.Y,edge,r.Height),255,0,0);
    Shade(g,new Rectangle(r.Right-edge,r.Y,edge,r.Height),0,255,0);
   }
   // Keep the compact navigation legible without covering the rest of the art.
   Shade(g,new Rectangle(0,0,w,Math.Max(1,(int)(h*.33))),130,0,90);
  }
  public Bitmap Build(Tile t,bool wide,string selectedPath=null){
   var bmp=new Bitmap(wide?w:coverW,wide?h:coverH,PixelFormat.Format32bppPArgb);
   using(var g=Graphics.FromImage(bmp)){
    var rect=new Rectangle(0,0,bmp.Width,bmp.Height);
    g.Clear(Color.FromArgb(6,11,18));g.InterpolationMode=InterpolationMode.HighQualityBicubic;
    string file=selectedPath;if(file==null)try{file=Find(t,wide);}catch{}
    Rectangle drawn=DrawFile(g,file,rect,wide);
    if(wide){
     if(drawn.IsEmpty){
      if(defaultHero==null)defaultHero=new Bitmap(Assets("eclipse.png"));
      drawn=DrawFit(g,defaultHero,rect,true);
     }
     FrameHero(g,drawn);
    }else if(drawn.IsEmpty){
     if(atlas==null)atlas=new Bitmap(Assets("prints.png"));
     int i=Tile.Variant(t.G.Id),sw=atlas.Width/4,sh=atlas.Height/2;
     // The original AEON atlas is decorative artwork, not a game cover with
     // logos at the edges, and can fill the small portrait frame.
     Crop(g,atlas,rect,new Rectangle((i%4)*sw+6,(i/4)*sh+6,sw-12,sh-12));
     Shade(g,new Rectangle(0,coverH/4,coverW,coverH-coverH/4),0,245,90);
     using(var font=new Font("Segoe UI",coverW*(t.Name.Length>22?.0875f:.1042f),FontStyle.Bold,GraphicsUnit.Pixel))
     using(var fmt=new StringFormat{Alignment=StringAlignment.Near,LineAlignment=StringAlignment.Far,FormatFlags=StringFormatFlags.LineLimit,Trimming=StringTrimming.EllipsisCharacter})
      g.DrawString(t.Name,font,Brushes.White,new RectangleF(coverW*.075f,coverH*.55f,coverW*.85f,coverH*.39f),fmt);
    }
   }
   return bmp;
  }
  public Bitmap Cover(Tile t){Bitmap b;return covers.TryGetValue(t.G.Id,out b)?b:null;}
  public void Request(Tile main,IEnumerable<Tile> tiles){
   string key=main==null?"":main.G.Id;
   lock(sync){
    if(key!=desired){hero=main;desired=key;}
    queue=tiles.Where(x=>!covers.ContainsKey(x.G.Id)).ToList();
   }
   wake.Set();
  }
  public void Reset(){
   foreach(var b in covers.Values)b.Dispose();covers.Clear();age.Clear();
   lock(sync){shown=desired=displayedSource=null;queue.Clear();generation++;}
  }
  int generation;
  void Work(){
   cache=PathOfSteam();string made=null;int gen=-1;
   try{
    while(!stopping){
     Tile job;bool wide;int seq;string key;
     lock(sync){
      seq=generation;if(seq!=gen){made=null;gen=seq;}
      wide=desired!=null&&desired!=made;key=desired;
      if(wide){job=hero;made=key;}
      else if(queue.Count>0){job=queue[0];queue.RemoveAt(0);}else job=null;
     }
     if(!wide&&job==null){wake.WaitOne();continue;}
     Bitmap result=null;
     try{
      if(wide&&key!=""&&job!=null){
       Thread.Sleep(48);lock(sync)if(key!=desired||seq!=generation){made=null;continue;}
      }
      string source=null;
      if(wide){
       try{source=Find(job,true)??"";}catch{source="";}
       lock(sync){if(generation==seq&&source==displayedSource&&key==desired)continue;}
      }
      result=Build(job,wide,wide?source:null);
      if(stopping){result.Dispose();break;}
      ui(()=>{
       if(stopping||seq!=generation){result.Dispose();return;}
       if(wide){
        if(key!=desired||shown==key){result.Dispose();return;}
        lock(sync)displayedSource=source;
        if(Previous!=null)Previous.Dispose();
        Previous=Current;Current=result;shown=key;FadeStart=Clock();
       }else{
        string id=job.G.Id;
        if(covers.ContainsKey(id)){result.Dispose();return;}
        covers[id]=result;age.Enqueue(id);
        while(age.Count>32){string old=age.Dequeue();covers[old].Dispose();covers.Remove(old);}
       }
       Redraw();
      });
     }catch{if(result!=null)result.Dispose();}
    }
   }finally{if(atlas!=null)atlas.Dispose();if(defaultHero!=null)defaultHero.Dispose();wake.Dispose();}
  }
  public void Dispose(){stopping=true;try{wake.Set();}catch{}if(Current!=null)Current.Dispose();if(Previous!=null)Previous.Dispose();foreach(var b in covers.Values)b.Dispose();}
 }
}

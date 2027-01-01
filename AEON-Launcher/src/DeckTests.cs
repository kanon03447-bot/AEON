using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.IO;
using System.Threading;
using System.Collections.Concurrent;
namespace Aeon {
 static class DeckTests {
  static void Check(bool ok,string name){if(!ok)throw new Exception(name);}
  public static int Run(){
   int rc=0;var text=new List<string>();string dir=Path.Combine(Path.GetTempPath(),"aeon-launcher-"+Guid.NewGuid().ToString("N"));
   try{
    var gate=new HoldGate();
    Check(!gate.Hit(true,true,0,0)&&!gate.Hit(true,false,50,700),"neutral before opening");
    Check(!gate.Hit(true,true,75,700)&&!gate.Hit(true,true,774,700)&&gate.Hit(true,true,775,700),"long press duration");
    Check(!gate.Hit(true,true,1700,700)&&!gate.Hit(false,false,1750,700)&&!gate.Hit(true,true,1850,0),"no repeat or reconnect pulse");
    gate.Hit(true,false,1890,0);Check(gate.Hit(true,true,1900,0),"tap");
    var nav=new PadNavigation();
    Check(nav.Pulse(Pad.A,0)==0&&nav.Pulse(0,1)==0&&nav.Pulse(Pad.A,2)==Pad.A&&nav.Pulse(Pad.A,500)==0,"neutral and A does not repeat");
    nav.Reset();Check(nav.Pulse(Pad.A,501)==0,"cannot accept a prompt with the held shortcut");
    nav.Pulse(0,502);Check(nav.Pulse(Pad.Right,503)==Pad.Right&&nav.Pulse(Pad.Right,560)==0&&nav.Pulse(Pad.Right,900)==Pad.Right,"navigation repeat");
    Check(Pad.Axes(-32768,0)==Pad.Left&&Pad.Axes(0,31000)==Pad.Up&&Pad.Axes(321,602)==0,"analog and dead zone");
    Check(LibraryWindow.ButtonAction(Pad.A)=="ok"&&LibraryWindow.ButtonAction(Pad.B)=="back"&&LibraryWindow.ButtonAction(Pad.Menu)=="settings"&&LibraryWindow.ButtonAction(Pad.RB)=="tab+","controller commands");
    text.Add("PASS: tap/hold, release gate, no repeated confirmation, reconnect, analog stick, controller commands");
    bool confirmExit;
    // Exercise the same dispatch used by the actual modal's keyboard,
    // controller and mouse handlers, with no dependency on the OS HWND.
    Check(LibraryWindow.TryExitChoice("ok",1,out confirmExit)&&confirmExit,"A/Enter accepts exit on first deliberate press");
    Check(LibraryWindow.TryExitChoice("ok",0,out confirmExit)&&!confirmExit,"A/Enter default continues playing");
    Check(LibraryWindow.TryExitChoice("choice1",0,out confirmExit)&&confirmExit,"direct mouse exit choice");
    Check(LibraryWindow.TryExitChoice("choice0",1,out confirmExit)&&!confirmExit,"direct mouse cancel choice");
    Check(LibraryWindow.TryExitChoice("back",1,out confirmExit)&&!confirmExit,"B/Esc always cancels");
    Check(!LibraryWindow.TryExitChoice("choice2",1,out confirmExit)&&!confirmExit&&!LibraryWindow.TryExitChoice("ok",-1,out confirmExit),"invalid choice cannot close game");
    foreach(string action in new[]{"up","down","prev","next","settings","achievements","fav","options"})
     Check(!LibraryWindow.TryExitChoice(action,1,out confirmExit)&&!confirmExit,"navigation cannot confirm: "+action);
    text.Add("PASS: explicit exit confirmation on first controller, keyboard or mouse action; no redundant foreground-window gate");

    int combo=Pad.Back|Pad.L3;
    nav.Reset();Check(nav.Pulse(combo,1000,true)==0,"held combo suppressed while opening");
    nav.Pulse(0,1001);Check(nav.Pulse(Pad.Back,1002,false)==Pad.Back&&nav.Pulse(combo,1003,true)==combo&&nav.Pulse(combo,1400,true)==0,"Select then L3 fires once");
    Check(LibraryWindow.ButtonAction(combo)=="achievements"&&LibraryWindow.ButtonAction(Pad.Back|Pad.R3)=="","L3 not R3");
    nav.Pulse(Pad.Back,1401);Check(nav.Pulse(combo,1402,true)==0,"require both buttons released before repeating");
    nav.Pulse(0,1403);Check(nav.Pulse(Pad.L3,1404)==Pad.L3&&nav.Pulse(combo,1405,true)==combo,"reverse chord order");
    nav.Reset();nav.Pulse(0,1500);Check(nav.Pulse(combo,1501,false)!=combo,"different controllers must not aggregate chord");
    text.Add("PASS: Select + L3 chord, either order, same controller, no repeated or R3 activation");

    Directory.CreateDirectory(dir);
    var v=new ViewRequest{Protocol=1,LiveLaunch=true};
    var pending=new PlayMessage{Attempt=2,GameId="steam:101"};
    var statusPath=Path.Combine(dir,"result.json");
    Store.Atomic(statusPath,new PlayMessage{Attempt=1,GameId=pending.GameId,Ready=true});
    Check(!pending.Matches(Store.Read<PlayMessage>(statusPath,null)),"reject stale ack");
    Store.Atomic(statusPath,new PlayMessage{Attempt=2,GameId="steam:102",Ready=true});
    Check(!pending.Matches(Store.Read<PlayMessage>(statusPath,null)),"reject other game");
    Store.Atomic(statusPath,new PlayMessage{Attempt=2,GameId=pending.GameId,Ready=true});
    Check(pending.Matches(Store.Read<PlayMessage>(statusPath,null)),"accept matching ack");
    text.Add("PASS: play acknowledgement by request and title");
    var response=Store.Parse<ViewReply>(Store.Json(new ViewReply{Protocol=1,Play="steam:101"}));
    Check(response.Protocol==1&&response.Play=="steam:101"&&!response.Confirm,"versioned reply");var cfg=new DeckSettings();var game=new Game{Id="steam:101",Name="Test"};
    v.Games.Add(game);var merge=Deck.Merge(v.Games,new[]{new Game{Id="steam:101",Name="Test",Exe="test.exe"}},cfg);
    Check(merge.Count==1&&merge[0].Exe=="test.exe"&&game.Exe==null,"deduplicate without editing catalog");
    Check(Deck.Start(game,new Link()).FileName=="steam://rungameid/101","Steam route");
    Check(Deck.SteamId(new Game{Id="steam:101 xyz"})==null,"strict Steam ID");
    var link=new Link{Exe=Path.Combine(dir,"retroarch.exe"),Rom=Path.Combine(dir,"uma rom.chd"),Core=Path.Combine(dir,"meu core.dll")};
    foreach(string f in new[]{link.Exe,link.Rom,link.Core})File.WriteAllText(f,"test");
    var plan=Deck.Start(new Game{Id="rom:test",Exe=link.Exe},link);
    Check(!plan.UseShellExecute&&plan.Arguments=="-L \""+link.Core+"\" \""+link.Rom+"\"","quoted paths and explicit core");
    File.Delete(link.Rom);bool missing=false;try{Deck.Start(new Game{Id="rom:test",Exe=link.Exe},link);}catch(IOException){missing=true;}
    Check(missing,"invalid ROM cannot start");
    cfg.Get("steam:101").Favorite=true;cfg.Hold=400;cfg.Button=Pad.R3;
    var back=Store.Parse<DeckSettings>(Store.Json(cfg));
    Check(back.Get("steam:101").Favorite&&back.Hold==400&&back.Button==Pad.R3,"persistent controls");
    text.Add("PASS: favorites, control settings, duplicate games, Steam routing and ROM paths (dry run)");
    var catalog=new Catalog();
    catalog.Games.Add(new CatalogGame{Id="steam:101",Name="Installed",Owned=true,Installed=true,Description="A test description",Tags=new List<string>{"RPG"}});
    catalog.Games.Add(new CatalogGame{Id="steam:202",Name="Owned but not installed",Owned=true,SteamMinutes=90});
    var inView=new ViewRequest();inView.Games.Add(new Game{Id="steam:101",Name="Local",Root=dir});
    var tiles=Tile.Load(inView,new DeckSettings(),catalog);
    Check(tiles.Count==2&&tiles.Single(t=>t.G.Id=="steam:101").Installed&&tiles.Single(t=>t.G.Id=="steam:101").Metadata.Tags[0]=="RPG","metadata used by installed title");
    Check(!tiles.Single(t=>t.G.Id=="steam:202").Installed&&tiles.Single(t=>t.G.Id=="steam:202").PlayLabel=="Instalar","uninstalled ownership");
    text.Add("PASS: Launcher consumes catalog metadata and lists owned uninstalled games");
    var overlay=new ViewRequest{Protocol=1,AchievementsOnly=true,Selected="steam:101",TargetPid=14,TargetWindow=100,TargetBorn=1234};
    overlay.Games.Add(new Game{Id="steam:101",Name="Foreground"});
    var ocfg=new DeckSettings{Selected="steam:202",Section="Favoritos"};
    var ot=Tile.AchievementTarget(Store.Parse<ViewRequest>(Store.Json(overlay)),ocfg,catalog);
    Check(ot.G.Id=="steam:101"&&ot.Active&&ot.Installed&&ot.Metadata.Tags[0]=="RPG"&&ocfg.Selected=="steam:202"&&ocfg.Section=="Favoritos"&&ocfg.Links.Count==0,"target only, metadata, no library preference mutation");
    overlay.Games.Add(new Game{Id="steam:202",Name="Wrong game"});
    Check(!overlay.ValidAchievements,"reject library list in overlay");
    overlay.Games.RemoveAt(1);overlay.Question="Confirmar";Check(!overlay.ValidAchievements,"reject exit-confirmation in overlay");
    var resume=Store.Parse<ViewReply>(Store.Json(new ViewReply{Protocol=1,Resume=true}));
    Check(resume.Resume&&!resume.Confirm&&!resume.Force&&resume.Play==null,"resume-only response");
    text.Add("PASS: focused-game-only achievement target, no library settings mutation, no launch/exit confirmation");
    var handoff=new ViewRequest{Protocol=1,AchievementsOnly=true,BackToOverlay=true,Selected="steam:101",TargetPid=14,TargetWindow=100,TargetBorn=1234};
    handoff.Games.Add(new Game{Id="steam:101",Name="Foreground"});
    var hround=Store.Parse<ViewRequest>(Store.Json(handoff));
    Check(hround.ValidAchievements&&hround.BackToOverlay,"overlay child request");
    var hreply=Store.Parse<ViewReply>(Store.Json(new ViewReply{Protocol=1,ReopenOverlay=true}));
    Check(hreply.ReopenOverlay&&!hreply.Confirm&&!hreply.Resume&&hreply.Play==null&&!hreply.Force,"read-only child return");
    text.Add("PASS: independent Overlay achievements handoff and explicit return without launching or exiting a game");
    int passiveStyle=PassiveWindow.Styles(PassiveWindow.AppWindow|0x100);
    Check((passiveStyle&PassiveWindow.NoActivate)!=0&&(passiveStyle&PassiveWindow.ToolWindow)!=0&&(passiveStyle&PassiveWindow.Topmost)!=0&&(passiveStyle&PassiveWindow.AppWindow)==0&&(passiveStyle&0x100)!=0,"passive topmost tool window, no taskbar activation");
    Check(PassiveWindow.MaNoActivate==3,"mouse click is delivered without activation");
    var pk=new PassiveKeyGate();
    Check(pk.Pulse(16,15,0)==0&&pk.Pulse(0,15,1)==0,"ignore held Enter at opening");
    Check(pk.Pulse(16,15,2)==16&&pk.Pulse(16,15,600)==0,"confirm never repeats");
    pk.Pulse(0,15,601);
    Check(pk.Pulse(4,15,602)==4&&pk.Pulse(4,15,700)==0&&pk.Pulse(4,15,950)==4,"navigation repeats only after grace");
    pk.Reset();Check(pk.Pulse(32,15,1000)==0,"held back after reset ignored");
    text.Add("PASS: no-activation topmost styles, non-activating mouse, passive keyboard neutral gate and deliberate accept");



    var messages=new ConcurrentQueue<Action>();
    using(var art=new Artwork(960,540,f=>messages.Enqueue(f)))
    using(var screen=new ConsoleScreen{Config=cfg,View=v,Ready=true,Width=1600,Art=art,Now=500}){
     art.Redraw=()=>{};art.Clock=()=>0;
     for(int i=0;i<46;i++)screen.Items.Add(new Tile{G=new Game{Id="local:"+i,Name="Test "+i},L=new Link()});
     foreach(int count in new[]{1,2,5,46,1000}){
      var saved=screen.Items;
      screen.Items=Enumerable.Range(0,count).Select(i=>new Tile{G=new Game{Id="fixture:"+i,Name="Fixture "+i},L=new Link()}).ToList();
      screen.SnapSelection(count-1,1000);
      if(count>1){
       Check(screen.MoveSelection(1,1000)&&screen.Index==0,"right wrap last to first "+count);
       var startSlots=screen.RailSlots(screen.Position);
       Check(startSlots.Select(slot=>slot.Index).Distinct().Count()==startSlots.Count,"no repeated tile while moving "+count);
       screen.Now=1200;
       Check(screen.RailSlots(screen.Position).Any(slot=>slot.Index==0&&Math.Abs(slot.Center-screen.RailAnchor)<0.1f),"settled anchor "+count);
       Check(screen.MoveSelection(-1,1201)&&screen.Index==count-1,"left wrap first to last "+count);
       // Rapid held directions, alternating taps, page jumps and tab rebuilds.
       var rnd=new Random(count);
       for(int i=0;i<200;i++){
        screen.MoveSelection(rnd.Next(-8,9),1210+i*40);
        Check(screen.Index>=0&&screen.Index<count,"cyclic index stays valid");
        var slots=screen.RailSlots(screen.Position);
        Check(slots.All(slot=>slot.Index>=0&&slot.Index<count)&&slots.Select(slot=>slot.Index).Distinct().Count()==slots.Count,"bounded unique visible slots");
        Check(screen.Prefetch().Count()<=30&&screen.Prefetch().First()==screen.Selected,"bounded prefetch with selected first");
       }
      }else Check(!screen.MoveSelection(1,1001)&&screen.RailSlots(0).Count==1,"singleton safe");
      screen.Items=saved;
     }
     Check(ConsoleScreen.Shortest(45,0,46)==1&&ConsoleScreen.Shortest(0,45,46)==-1,"mouse nearest cyclic path");
     foreach(int width in new[]{1220,1440,1600,2150}){
      screen.Width=width;screen.SnapSelection(0,500);
      Check(screen.RailSlots(0).Single(slot=>slot.Index==0).Center==width*.5f,"selected exactly centered");
      for(int i=-24;i<=24;i++){
       var slots=screen.RailSlots(i/8f);
       for(int k=1;k<slots.Count;k++){
        float gap=slots[k].Center-slots[k-1].Center-(slots[k].CardWidth+slots[k-1].CardWidth)*.5f;
        Check(gap>=4.98f,"no overlap as focus animates");
        if(slots[k].Relative==slots[k-1].Relative+1)Check(gap<=5.02f,"nearly touching adjacent cards");
       }
      }
     }
     screen.Width=1600;
     screen.Tab=1;screen.SnapSelection(0,500);
     text.Add("PASS: centered bidirectional wrapping, one or 1000 titles, rapid direction changes, bounded cache neighbourhood and 5 px gaps during animations");
     // Real image pipeline: a panoramic hero and a portrait cover with
     // different colors at the edges must retain both halves and correct aspect.
     var bounds=new Rectangle(0,0,960,540);
     var fit=Artwork.Fit(bounds,new Size(1920,620),1.25f,.56f);
     Check(fit.Width==960&&fit.Height==310&&fit.X==0&&fit.Y>0,"panorama not cut to screen aspect");
     var low=Artwork.Fit(bounds,new Size(200,100),1.25f,.56f);
     Check(low.Width==250&&low.Height==125,"low resolution image not blown up");
     var portrait=Artwork.Fit(new Rectangle(0,0,160,240),new Size(600,900),1.5f,.5f);
     Check(portrait==new Rectangle(0,0,160,240),"2:3 portrait fills 2:3 cache");
     string widePath=Path.Combine(dir,"wide.png"),portraitPath=Path.Combine(dir,"portrait.png");
     using(var bmp=new Bitmap(960,320))using(var g=Graphics.FromImage(bmp)){
      g.Clear(Color.Red);g.FillRectangle(Brushes.Blue,480,0,480,320);bmp.Save(widePath,ImageFormat.Png);
     }
     using(var bmp=new Bitmap(600,900))using(var g=Graphics.FromImage(bmp)){
      g.Clear(Color.Red);g.FillRectangle(Brushes.Blue,300,0,300,900);bmp.Save(portraitPath,ImageFormat.Png);
     }
     var sample=new Tile{G=new Game{Id="local:sample",Name="Sample"},L=new Link{Cover=portraitPath,Hero=widePath}};
     using(var c=art.Build(sample,false))using(var hero=art.Build(sample,true)){
      Check(c.Width*3==c.Height*2,"thumbnail pixels use exact portrait ratio");
      Check(c.GetPixel(3,c.Height/2).R>200&&c.GetPixel(c.Width-4,c.Height/2).B>200,"portrait edges preserved");
      var r=Artwork.Fit(bounds,new Size(960,320),1.25f,.56f);
      Check(hero.GetPixel(50,r.Y+r.Height/2).R>200&&hero.GetPixel(909,r.Y+r.Height/2).B>200,"wide image retains side content");
      Check(hero.GetPixel(480,r.Y-10).R<18&&hero.GetPixel(480,r.Bottom+10).B<22,"panoramic borders use dark matte");
     }
     sample.L.Cover=widePath;
     using(var c=art.Build(sample,false)){
      Check(c.GetPixel(2,c.Height/2).R>200&&c.GetPixel(c.Width-3,c.Height/2).B>200&&c.GetPixel(c.Width/2,5).R<18,"horizontal fallback fits without clipping");
     }
     text.Add("PASS: exact portrait ratio, uncropped panoramic hero, horizontal fallback and capped enlargement");
     // The new catalog contract prioritizes wallpaper, not the old Steam
     // library hero, and old catalogs can use their existing screenshots.
     string artFile=Path.Combine(dir,"wallpaper.jpg"),shotFile=Path.Combine(dir,"shot1.jpg"),bannerFile=Path.Combine(dir,"hero.jpg"),headerFile=Path.Combine(dir,"header.jpg");
     using(var bmp=new Bitmap(1438,810))bmp.Save(artFile,ImageFormat.Jpeg);
     using(var bmp=new Bitmap(1920,1080))bmp.Save(shotFile,ImageFormat.Jpeg);
     using(var bmp=new Bitmap(3840,1240))bmp.Save(bannerFile,ImageFormat.Jpeg);
     using(var bmp=new Bitmap(460,215))bmp.Save(headerFile,ImageFormat.Jpeg);
     var info=new CatalogGame{Wallpaper="wallpaper.jpg",Hero="hero.jpg",Header="header.jpg",Screenshots=new List<string>{"shot1.jpg"},WallpaperWidth=1438,WallpaperHeight=810};
     Func<string,string> cached=name=>name==null?null:Path.Combine(dir,name);
     Check(Artwork.PreferredWallpaper(info,cached)==artFile,"dedicated wallpaper wins");
     info.Wallpaper=null;Check(Artwork.PreferredWallpaper(info,cached)==shotFile,"legacy catalog screenshot fallback");
     info.Screenshots.Clear();Check(Artwork.PreferredWallpaper(info,cached)==null,"never use panoramic hero or small header as wallpaper");
     info.Wallpaper="hero.jpg";Check(Artwork.PreferredWallpaper(info,cached)==null,"reject invalid resolved wallpaper dimensions");
     var round=Store.Parse<CatalogGame>(Store.Json(info));Check(round.Wallpaper=="hero.jpg"&&round.WallpaperWidth==1438&&round.Hero=="hero.jpg","extended catalog contract");
     text.Add("PASS: dedicated wallpaper, backward-compatible screenshot fallback, rejection of banners");

     art.Request(null,screen.Items.Take(1));
     var wait=Stopwatch.StartNew();
     while(wait.ElapsedMilliseconds<12000){
      Action act;while(messages.TryDequeue(out act))act();
      if(art.Current!=null&&art.Cover(screen.Items[0])!=null)break;
      Thread.Sleep(15);
     }
     Check(art.Current!=null&&art.Cover(screen.Items[0])!=null,"load local art");
     using(var b=new Bitmap(960,540,PixelFormat.Format32bppPArgb))using(var g=Graphics.FromImage(b)){
      // All tabs share the rail. There are no lower action/control hotzones.
      for(int tab=0;tab<3;tab++){
       screen.Tab=tab;screen.SnapSelection(0,500);screen.Draw(g,960,540);
       Check(screen.HitAt(new Point(480,106))=="card0"&&screen.HitAt(new Point(545,106))=="card1"&&screen.HitAt(new Point(415,106))=="card45","rail selection all tabs");
       Check(screen.HitAt(new Point(110,416))==""&&screen.HitAt(new Point(80,511))==""&&screen.HitAt(new Point(423,24))=="tab0","no lower controls, top navigation retained");
      }
      screen.Tab=1;screen.Draw(g,960,540);g.Flush();
      var bright=b.GetPixel(480,106);
      screen.Selected.Installed=false;screen.Draw(g,960,540);g.Flush();
      var faded=b.GetPixel(480,106);
      Check(faded.R+faded.G+faded.B<bright.R+bright.G+bright.B,"uninstalled cover visibly faded");
      screen.Selected.Installed=true;
      screen.Width=1400;screen.Draw(g,960,540);
      Check(screen.HitAt(new Point(480,106))=="card0"&&screen.HitAt(new Point(110,416))=="","compact screen hit test");
      using(var narrow=new Bitmap(720,960))using(var ng=Graphics.FromImage(narrow)){
       screen.Width=1220;screen.Draw(ng,720,960);
       float scale=720f/1220f;int centerY=(int)Math.Round((960-900*scale)*.5f+ConsoleScreen.RailCenterY*scale);
       Check(screen.HitAt(new Point(360,centerY))=="card0"&&screen.HitAt(new Point(424,centerY))=="card1","nonuniform monitor aspect does not stretch or offset click targets");
      }
      screen.Width=1600;
      screen.Panel="launch";screen.Draw(g,960,540);
      Check(screen.HitAt(new Point(480,312))=="back"&&screen.HitAt(new Point(92,253))=="","waiting hides play and exposes only stop waiting");
      screen.Panel="confirm";v.Question="Game";screen.Draw(g,960,540);
      Check(screen.Choice==0&&screen.HitAt(new Point(370,330))=="choice0","default cancel and hit test at scale");
      Check(screen.HitAt(new Point(580,330))=="choice1"&&screen.Choices()[1]=="Sair do jogo","exit target");
      v.ForcePrompt=true;screen.Draw(g,960,540);
      Check(screen.Choice==0&&screen.Choices()[1]=="Forçar encerramento"&&screen.HitAt(new Point(580,330))=="choice1","second confirmation never defaults to force");
      screen.Panel="";screen.Selected.Metadata=catalog.Games[0];screen.Draw(g,960,540);
      Check(screen.HitAt(new Point(90,500))=="details","small metadata card is actionable");
      screen.Panel="vault";screen.Vault=new VaultPanelReply{GameId=screen.Selected.G.Id,Active="active",Profiles=new List<VaultPanelProfile>{new VaultPanelProfile{Id="active",Name="Principal",Count=1,Versions=new List<VaultPanelVersion>{new VaultPanelVersion{Id="v1",Utc=DateTime.UtcNow.ToString("o"),Reason="Backup",Bytes=1024}}}}};
      screen.Draw(g,960,540);Check(screen.HitAt(new Point(80,155))=="vaultprofile0"&&screen.HitAt(new Point(350,155))=="vaultversion0","native save panel profile and version hit targets");
      screen.VaultConfirm="Restaurar versão?";screen.VaultConfirmYes=false;screen.Draw(g,960,540);Check(screen.HitAt(new Point(385,315))=="vaultcancel"&&screen.HitAt(new Point(80,155))=="","save confirmation defaults to cancel and prevents underlying clicks");
      screen.VaultConfirm=null;screen.Vault=null;screen.Panel="";text.Add("PASS: embedded Vault layout, profile/history click targets and modal confirmation");
      string account="76561198000000000";
      var pack=new AchievementPack{GameId=screen.Selected.G.Id,Account=account,DefinitionsKnown=true,ProgressUtc=DateTime.UtcNow.ToString("o")};
      for(int i=0;i<50;i++)pack.Items.Add(new AchievementEntry{Id="a"+i,Name="Conquista "+i,Description="Descrição da conquista "+i,Hidden=i%10==0,State=i<10?1:i<40?0:-1,UnlockTime=i<10?1700000000+i:0,Percent=100-i});
      using(var page=new AchievementView(pack.GameId,account)){
       page.SetPack(pack);Check(page.Total==50&&page.Unlocked==10&&page.Known==40&&!page.Complete,"partial totals");
       page.SetFilter(1);Check(page.Rows.Count==10&&page.Rows.All(a=>page.State(a)==1),"unlocked filter");
       page.SetFilter(2);Check(page.Rows.Count==30&&page.Rows.All(a=>page.State(a)==0),"locked filter");
       var secret=pack.Items[10];
       Check(page.Concealed(secret)&&page.Title(secret)=="Conquista oculta","spoiler hidden in general filters");
       page.SetFilter(3);Check(page.Rows.Count==4&&!page.Concealed(page.Selected)&&page.Description(page.Selected).StartsWith("Descrição da conquista"),"hidden filter immediately shows real descriptions");
       page.Reveal();Check(page.Concealed(page.Selected)&&page.Title(page.Selected)=="Conquista oculta","individual conceal");
       page.Reveal();Check(!page.Concealed(page.Selected)&&page.Description(page.Selected).StartsWith("Descrição da conquista"),"individual reveal");
       var hidden=page.Selected;string originalDescription=hidden.Description;hidden.Description=null;
       Check(page.Description(hidden)=="Descrição indisponível na Steam.","missing text transparent");
       hidden.Description=originalDescription;
       Check(page.Description(hidden)==originalDescription,"repaired cache appears without reopening");
       page.SetFilter(0);page.ChangeOrder();Check(page.Rows.First().Percent==51,"rarity order");
       page.Move(999);Check(page.Index==49&&page.Top==43,"bounded scrolling");
       string id=page.Selected.Id;page.SetPack(pack);Check(page.Selected.Id==id,"refresh preserves selected row");
       page.Move(-999);Check(page.Index==0&&page.Top==0,"scroll bounds");
      }
      using(var other=new AchievementView(pack.GameId,"76561198000000001")){other.SetPack(pack);Check(other.Known==0&&other.Unlocked==0,"another account never displays prior unlocks");}
      screen.Ach=new AchievementView(pack.GameId,account);screen.Ach.SetPack(pack);
      screen.Panel="achievements";screen.Draw(g,960,540);
      Check(screen.HitAt(new Point(65,185))=="achrow0","achievement first row hit");
      Check(screen.HitAt(new Point(58,142))=="achfilter0","achievement filter hit");
      Check(screen.HitAt(new Point(480,106))=="","game rail is not clickable on achievement page");
      screen.Ach.Move(20);screen.Draw(g,960,540);Check(screen.HitAt(new Point(65,185))=="achrow"+screen.Ach.Top,"scrolled row hit");
      screen.CloseAchievements();
      text.Add("PASS: descriptions/tags overlay, detailed achievements, filters, sorting, spoiler reveal, scroll, account isolation and click targets");
      screen.Panel="details";screen.Selected.Metadata=catalog.Games[0];screen.Draw(g,960,540);
      Check(screen.Choices().Last()=="Voltar","metadata detail pane");
      screen.Panel="settings";screen.Draw(g,960,540);screen.Panel="";screen.Items.Clear();screen.Draw(g,960,540);
     }
    }
    text.Add("PASS: local assets, circular game rail, fade for uninstalled, no bottom or play hotspots, multiple aspect ratios, launch wait, normal and forced exit prompts (cancel default), settings and empty library");
   }catch(Exception e){text.Add("FAIL: "+e);rc=1;}
   finally{try{Directory.Delete(dir,true);}catch{}}
   File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"launcher-test.txt"),text);return rc;
  }
 }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;

namespace Aeon {
 public sealed class Link {
  public string Id,Name,Exe,Rom,Core,Cover,Hero;
  public bool Favorite;
 }
 public sealed class DeckSettings {
  public int Button=Pad.Back,Hold=700;public bool Motion=true;
  public string Selected,Section="Início";
  public List<Link> Links=new List<Link>();
  public Link Get(string id){
   var x=Links.FirstOrDefault(a=>Identify.Same(a.Id,id));
   if(x==null){x=new Link{Id=id};Links.Add(x);}
   return x;
  }
  public static DeckSettings Read(){
   var s=Store.Read(Deck.Files("settings.json"),new DeckSettings());
   if(s==null||s.Links==null)throw new InvalidDataException("Configuração do Launcher inválida.");
   if(!Pad.Labels.ContainsKey(s.Button))s.Button=Pad.Back;
   if(!new[]{0,400,700,1200}.Contains(s.Hold))s.Hold=700;
   s.Links.RemoveAll(x=>x==null||String.IsNullOrEmpty(x.Id));return s;
  }
  public void Save(){Store.Atomic(Deck.Files("settings.json"),this);}
 }
 public sealed class ViewRequest {
  public int Parent,Protocol;
  public string Selected,Question,Notice;
  public bool Settings,Emulator,LiveLaunch,ForcePrompt,AchievementsOnly,BackToOverlay;
  public int TargetPid;
  public long TargetWindow,TargetBorn;
  public bool ValidAchievements{get{return AchievementsOnly&&!LiveLaunch&&!Settings&&Question==null&&TargetPid>4&&TargetBorn>0&&TargetWindow!=0&&Games!=null&&Games.Count==1&&Games[0]!=null&&!String.IsNullOrEmpty(Selected)&&Identify.Same(Games[0].Id,Selected);}}
  public List<Game> Games=new List<Game>();
  public List<Session> Active=new List<Session>();
 }
 public sealed class ViewReply {public int Protocol;public string Play;public bool Confirm,Force,Resume,ReopenOverlay;}
 // One in-flight request per view. Replies are matched to the current attempt.
 public sealed class PlayMessage {
  public int Attempt;
  public string GameId,Error;
  public bool Ready;
  public bool Matches(PlayMessage other){
   return other!=null&&Attempt>0&&Attempt==other.Attempt&&!String.IsNullOrWhiteSpace(GameId)&&Identify.Same(GameId,other.GameId);
  }
 }
 public static class Deck {
  public static readonly string Data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AEON");
  public static string Files(string leaf){return Path.Combine(Data,"Launcher",leaf);}
  public static string History{get{return Path.Combine(Data,"Tracker","sessions.jsonl");}}
  public static string Id(string id){return id??"";}
  public static List<Game> Merge(IEnumerable<Game> library,IEnumerable<Game> manual,DeckSettings settings){
   var d=new Dictionary<string,Game>(StringComparer.OrdinalIgnoreCase);
   foreach(var game in library.Concat(manual)){
    if(game==null||String.IsNullOrWhiteSpace(game.Id)||String.IsNullOrWhiteSpace(game.Name))continue;
    Game old;
    if(d.TryGetValue(game.Id,out old)){
     if(!String.IsNullOrEmpty(game.Exe))old.Exe=game.Exe;
    }else d[game.Id]=new Game{Id=game.Id,Name=game.Name,Root=game.Root,Source=game.Source,Exe=game.Exe,Confidence=game.Confidence};
   }
   foreach(var link in settings.Links){
    Game game;
    if(!d.TryGetValue(link.Id,out game)){
     if(String.IsNullOrWhiteSpace(link.Exe)||String.IsNullOrWhiteSpace(link.Name))continue;
     d[link.Id]=game=new Game{Id=link.Id,Name=link.Name,Source=link.Rom==null?"manual":"rom",Confidence="manual"};
    }
    if(!String.IsNullOrWhiteSpace(link.Exe))game.Exe=link.Exe;
   }
   return d.Values.ToList();
  }
  public static string SteamId(Game g){return g!=null&&Regex.IsMatch(Id(g.Id),@"\Asteam:[0-9]{1,10}\z")?g.Id.Substring(6):null;}
  public static string Platform(Game g){
   if(SteamId(g)!=null)return "Steam";
   if(g.Id.StartsWith("gog:"))return "GOG";
   if(g.Id.StartsWith("epic:"))return "Epic Games";
   if(g.Id.StartsWith("rom:"))return Identify.FileName(g.Exe);
   return "Windows";
  }
  public static bool ValidPath(string p,string ext){
   return !String.IsNullOrWhiteSpace(p)&&Path.IsPathRooted(p)&&p.IndexOf('"')<0&&
     (ext==null||Identify.Same(Path.GetExtension(p),ext))&&File.Exists(p);
  }
  public static ProcessStartInfo Start(Game g,Link l){
   string id=SteamId(g);
   if(id!=null&&String.IsNullOrEmpty(l.Exe))return new ProcessStartInfo("steam://rungameid/"+id){UseShellExecute=true};
   if(!ValidPath(g.Exe,".exe"))throw new IOException("Escolha o executável em Opções do jogo.");
   string args="";
   if(l.Rom!=null){
    if(!ValidPath(l.Rom,null)||!Identify.IsRom(l.Rom))throw new IOException("Arquivo de ROM indisponível.");
    if(l.Core!=null){
     if(Identify.Emulator(g.Exe)!="retroarch"||!ValidPath(l.Core,".dll"))throw new IOException("Confira o núcleo do RetroArch.");
     args="-L \""+l.Core+"\" ";
    }
    if(Identify.Emulator(g.Exe)=="dolphin")args+="-e ";
    args+="\""+l.Rom+"\"";
   }
   return new ProcessStartInfo(g.Exe,args){WorkingDirectory=Path.GetDirectoryName(g.Exe),UseShellExecute=false};
  }
 }
 // The hotkey stays disarmed from connect/open until a neutral sample.
 public sealed class HoldGate {
  bool armed;long start=-1;
  public void Reset(){armed=false;start=-1;}
  public bool Hit(bool connected,bool down,long now,int delay){
   if(!connected){Reset();return false;}
   if(!down){armed=true;start=-1;return false;}
   if(!armed)return false;
   if(start<0)start=now;
   if(now-start<delay)return false;
   Reset();return true;
  }
 }
 public static class Pad {
  public const int Up=1,Down=2,Left=4,Right=8,Menu=16,Back=32,L3=64,R3=128,LB=256,RB=512,LT=1024,RT=2048,A=4096,B=8192,X=16384,Y=32768;
  public static readonly Dictionary<int,string> Labels=new Dictionary<int,string>{
   {Back,"Voltar / Select"},{Menu,"Menu / Start"},{L3,"L3"},{R3,"R3"},{LB,"LB"},{RB,"RB"},{LT,"LT"},{RT,"RT"},
   {A,"A"},{B,"B"},{X,"X"},{Y,"Y"},{Up,"Cima"},{Down,"Baixo"},{Left,"Esquerda"},{Right,"Direita"},{0,"Desativado"}};
  [StructLayout(LayoutKind.Sequential)] struct State {
   public uint Packet;public ushort Buttons;public byte L,R;public short X,Y,RX,RY;
  }
  [DllImport("xinput1_4.dll",EntryPoint="XInputGetState")]static extern uint Get(uint index,out State s);
  [StructLayout(LayoutKind.Sequential)]struct Joy {
   public uint Size,Flags,X,Y,Z,R,U,V,Buttons,Number,Pov,Reserved,Reserved2;
  }
  [DllImport("winmm.dll")]static extern uint joyGetPosEx(uint index,ref Joy j);
  static readonly int[] Generic={A,B,X,Y,LB,RB,LT,RT,Back,Menu,L3,R3};
  public static int Axes(int x,int y){
   if(Math.Max(Math.Abs(x),Math.Abs(y))<18000)return 0;
   if(Math.Abs(x)>Math.Abs(y))return x<0?Left:Right;
   return y<0?Down:Up;
  }
  public static int Read(int slot,bool thumb){
   try{
    if(slot<4){
     State s;if(Get((uint)slot,out s)!=0)return -1;
     return (s.Buttons&0xf3ff)|(s.L>170?LT:0)|(s.R>170?RT:0)|(thumb?Axes(s.X,s.Y):0);
    }
    Joy j=new Joy{Size=52,Flags=0xc3,Pov=65535};
    if(joyGetPosEx((uint)slot-4,ref j)!=0)return -1;
    int bits=thumb?Axes((int)j.X-32768,32768-(int)j.Y):0;
    for(int i=0;i<Generic.Length;i++)if((j.Buttons&(1u<<i))!=0)bits|=Generic[i];
    if(j.Pov<36000)bits|=new[]{Up,Right,Down,Left}[((j.Pov+4500)/9000)%4];
    return bits;
   }catch{return -1;}
  }
 }
 public sealed class PadReader {
  public readonly int[] Bits=new int[8];
  readonly long[] next=new long[8];
  public bool Connected,Generic;
  public int Read(long now,bool thumb){
   Connected=false;Generic=false;int all=0;
   for(int i=0;i<8;i++){
    if(i>=4&&Connected&&!Generic){Bits[i]=-1;continue;}
    int bits=now>=next[i]?Pad.Read(i,thumb):-1;
    Bits[i]=bits;
    if(bits<0){if(now>=next[i])next[i]=now+1000;continue;}
    Connected=true;Generic=i>=4;all|=bits;
   }
   return all;
  }
 }
}

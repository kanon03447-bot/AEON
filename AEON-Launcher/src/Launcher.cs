using System;
using System.Collections.Generic;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Reflection;
[assembly:AssemblyProduct("AEON Launcher")]
[assembly:AssemblyVersion("0.2.12.0")]
namespace Aeon {
 public sealed class TrackerInstall {public string Product;public int LauncherProtocol;}
 static class Launcher {
  [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
  [STAThread]static int Main(string[] args){
   if(args.Length>0&&args[0]=="--self-test")return DeckTests.Run();
   try{
    Guid token;
    if(args.Length!=1||args[0].Length!=37||!args[0].StartsWith("view-")||!Guid.TryParseExact(args[0].Substring(5),"N",out token)){
     string root=Path.Combine(Deck.Data,"Programs","Tracker");
     var installed=Store.Read<TrackerInstall>(Path.Combine(root,"aeon-install.json"),null);
     string path=Path.Combine(root,"AEONTracker.exe");
     if(installed==null||installed.Product!="AEON.Tracker"||installed.LauncherProtocol!=1||!File.Exists(path)){
      MessageBox.Show("Instale ou atualize o AEON Tracker (0.7.2 ou compatível) para abrir a biblioteca.","AEON Launcher");return 1;
     }
     Process.Start(new ProcessStartInfo(path,"--launcher"){WorkingDirectory=root,UseShellExecute=false});return 0;
    }
    var v=Store.Read<ViewRequest>(Deck.Files(args[0]+".json"),null);
    if(v==null||v.Protocol!=1||(v.AchievementsOnly&&!v.ValidAchievements))return 1;
    using(var parent=Process.GetProcessById(v.Parent)){
     if(!Identify.Same(parent.ProcessName,"AEONTracker")||parent.HasExited)return 1;
     IntPtr kernelHandle=parent.Handle;
     try{SetProcessDPIAware();}catch{}
     Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
     using(var form=new LibraryWindow(parent,args[0],v))Application.Run(form);
    }
    return 0;
   }catch(Exception ex){MessageBox.Show(ex.Message,"AEON Launcher",MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;}
  }
 }
 sealed class PadNavigation {
  public const int Achievements=Pad.Back|Pad.L3;
  int prev;bool neutral,chordHeld;long repeat;
  public void Reset(){neutral=false;prev=0;chordHeld=false;}
  public int Pulse(int bits,long now,bool sameControllerChord=false){
   if(bits==0){neutral=true;prev=0;chordHeld=false;return 0;}
   if(!neutral)return 0;
   if((bits&Achievements)==0)chordHeld=false;
   if(sameControllerChord&&(bits&Achievements)==Achievements){
    prev=bits;if(chordHeld)return 0;chordHeld=true;return Achievements;
   }
   int pressed=bits&~prev;prev=bits;
   int dirs=bits&15;
   if(pressed!=0){repeat=now+360;return pressed&-pressed;}
   if(dirs!=0&&now>=repeat){repeat=now+104;return dirs&-dirs;}
   return 0;
  }
 }
 sealed class LibraryWindow:Form {
  [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]static extern bool AllowSetForegroundWindow(int pid);
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
  [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
  readonly ConsoleScreen s=new ConsoleScreen();
  readonly Process parent;readonly string channel;
  readonly Stopwatch watch=Stopwatch.StartNew();
  readonly PadReader pads=new PadReader();
  readonly PadNavigation nav=new PadNavigation();
  readonly System.Windows.Forms.Timer clock=new System.Windows.Forms.Timer{Interval=16};
  List<Tile> all=new List<Tile>();
  long check,noticeEnd,armUntil,hideMouse;
  int attempt;
  long nextReply;
  PlayMessage pending;
  Process achievementWorker,vaultWindow,vaultTask;EventWaitHandle achievementCancel;
  string vaultToken,vaultGameId,vaultCommand;long vaultPoll;
  long nextAchievementPoll;DateTime achievementStamp;
  sealed class LibraryMarker {public string Product=null,Version=null;public int LibraryProtocol=0;}

  int minute=-1;bool exiting,busy,mouseHidden,active;
  EventWaitHandle passiveClose;
  readonly PassiveKeys passiveKeys=new PassiveKeys(true);
  bool Passive{get{return s!=null&&s.View!=null&&s.View.AchievementsOnly;}}
  protected override bool ShowWithoutActivation{get{return Passive||base.ShowWithoutActivation;}}
  protected override CreateParams CreateParams{get{var cp=base.CreateParams;if(Passive)cp.ExStyle=PassiveWindow.Styles(cp.ExStyle);return cp;}}
  protected override void WndProc(ref Message m){if(Passive&&m.Msg==PassiveWindow.MouseActivate){m.Result=new IntPtr(PassiveWindow.MaNoActivate);return;}base.WndProc(ref m);}
  public LibraryWindow(Process owner,string key,ViewRequest view){
   parent=owner;channel=key;
   s.Config=DeckSettings.Read();s.View=view;s.UsePad=false;
   s.Tab=Math.Max(0,Array.IndexOf(s.Tabs,s.Config.Section));
   if(view.Question!=null)s.Panel="confirm";
   else if(view.Settings)s.Panel="settings";
   var target=view.AchievementsOnly?TargetWindow(view):IntPtr.Zero;
   var bounds=Screen.FromHandle(target!=IntPtr.Zero?target:GetForegroundWindow()).Bounds;
   AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
   if(Passive){ShowInTaskbar=false;passiveClose=PassiveWindow.CloseEvent("Launcher");}
   Bounds=bounds;BackColor=Color.FromArgb(6,11,18);Text="AEON Launcher";
   Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
   DoubleBuffered=true;SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.Opaque,true);
   s.Width=Math.Max(1220,(int)Math.Round(900.0*bounds.Width/bounds.Height));
   s.Art=new Artwork(bounds.Width,bounds.Height,act=>BeginInvoke(act)){Redraw=()=>Invalidate(),Clock=()=>watch.ElapsedMilliseconds,Motion=s.Config.Motion};
   clock.Tick+=(o,e)=>Frame();
   Shown+=(o,e)=>{
    if(Passive){
     if(TargetWindow(view)==IntPtr.Zero||!PassiveWindow.CanShow(view.TargetPid)){exiting=true;Close();return;}
     PassiveWindow.Raise(Handle);active=true;nav.Reset();passiveKeys.Reset();
    }else{
     TopMost=true;Activate();SetForegroundWindow(Handle);active=ContainsFocus||GetForegroundWindow()==Handle;TopMost=false;
    }
    if(view.AchievementsOnly){LoadAchievementTarget();}
    else if(view.Question!=null){s.Ready=true;RequestArt();}else LoadTiles(view.Selected??s.Config.Selected);
    if(!String.IsNullOrWhiteSpace(view.Notice))Notify(view.Notice);
    hideMouse=watch.ElapsedMilliseconds+1900;clock.Start();
   };
   Activated+=(o,e)=>{if(Passive)return;active=true;nav.Reset();clock.Interval=16;};
   Deactivate+=(o,e)=>{
    if(Passive)return;active=false;ShowPointer();nav.Reset();clock.Interval=240;
   };
   MouseMove+=(o,e)=>{
   if(exiting||!active||busy)return;ShowPointer();hideMouse=watch.ElapsedMilliseconds+2000;
    var hit=s.HitAt(e.Location);
    if(s.Hover!=hit){s.Hover=hit;Invalidate();}
   };
   MouseDown+=(o,e)=>{
    if(busy||exiting||(Passive&&!PassiveWindow.GameInForeground(s.View.TargetPid)))return;
    string hit=s.HitAt(e.Location);
    if(s.Capturing||e.Button==MouseButtons.Right){Command("back");return;}
    if(e.Button==MouseButtons.Left&&hit!="")Command(hit);
   };
   MouseWheel+=(o,e)=>{
    if(busy||exiting||(Passive&&!PassiveWindow.GameInForeground(s.View.TargetPid)))return;
    if(s.Panel=="achievements"&&s.Ach!=null){s.Ach.Move(e.Delta<0?1:-1);Invalidate();}
    else if(s.Panel=="vault")VaultAction(e.Delta<0?"down":"up");
    else if(s.Panel=="")MoveBy(e.Delta<0?1:-1);
   };
  }
  static IntPtr TargetWindow(ViewRequest v){
   var h=new IntPtr(v.TargetWindow);uint pid;
   if(h==IntPtr.Zero||!IsWindowVisible(h)||GetWindowThreadProcessId(h,out pid)==0||pid!=v.TargetPid)return IntPtr.Zero;
   try{using(var target=Process.GetProcessById(v.TargetPid)){
    return !target.HasExited&&target.StartTime.ToFileTimeUtc()==v.TargetBorn?h:IntPtr.Zero;
   }}catch{return IntPtr.Zero;}
  }
  void LoadAchievementTarget(){
   // One local metadata lookup; never load the library rail or play history.
   var tile=Tile.AchievementTarget(s.View,s.Config,Catalog.Read());
   s.Items.Add(tile);s.SnapSelection(0,watch.ElapsedMilliseconds);
   s.Ready=true;s.Art.Request(tile,Enumerable.Empty<Tile>());OpenAchievements();
  }
  void ShowPointer(){if(mouseHidden){Cursor.Show();mouseHidden=false;}}
  void HidePointer(){if(!Passive&&!mouseHidden&&active){Cursor.Hide();mouseHidden=true;}}
  void LoadTiles(string pick){
   s.Ready=false;Invalidate();
   ThreadPool.QueueUserWorkItem(_=>{
    List<Tile> result=null;string error=null;
    try{result=Tile.Load(s.View,s.Config);}catch(Exception ex){error=ex.Message;}
    try{BeginInvoke((Action)(()=>{
     if(exiting)return;all=result??new List<Tile>();s.Ready=true;
     if(error!=null)Notify(error);Filter(pick);
     if(pick!=null&&s.Items.All(t=>t.G.Id!=pick)&&all.Any(t=>t.G.Id==pick)){s.Tab=1;Filter(pick);}
    }));}catch{}
   });
  }
  void Filter(string id){
   var source=all.AsEnumerable();
   if(s.Tab==0)source=source.Where(t=>t.Installed);
   if(s.Tab==2)source=source.Where(t=>t.L.Favorite);
   if(s.Tab==1)source=source.OrderBy(t=>t.Name,StringComparer.CurrentCultureIgnoreCase);
   if(!String.IsNullOrEmpty(s.Search))source=source.Where(t=>t.Name.IndexOf(s.Search,StringComparison.CurrentCultureIgnoreCase)>=0);
   s.Items=source.ToList();s.SnapSelection(Math.Max(0,s.Items.FindIndex(t=>Identify.Same(t.G.Id,id))),watch.ElapsedMilliseconds);
   RequestArt();Invalidate();
  }
  void RequestArt(){s.Art.Request(s.Selected,s.Prefetch());}
  void MoveBy(int by){
   if(!s.MoveSelection(by,watch.ElapsedMilliseconds))return;
   RequestArt();Invalidate();
  }
  void MoveTo(int index){
   if(index<0||index>=s.Items.Count)return;
   MoveBy(ConsoleScreen.Shortest(s.Index,index,s.Items.Count));
  }
  void Notify(string msg){s.Notice=msg;noticeEnd=watch.ElapsedMilliseconds+4000;Invalidate();}
  void SaveChoice(){
   s.Config.Section=s.Tabs[s.Tab];if(s.Selected!=null)s.Config.Selected=s.Selected.G.Id;
   s.Config.Save();
  }
  void StartPlay(string id){
   if(s.View.AchievementsOnly)return;
   if(!s.View.LiveLaunch){Finish(id,false);return;}
   if(pending!=null)return;
   SaveChoice();
   var request=new PlayMessage{GameId=id,Attempt=++attempt};
   AllowSetForegroundWindow(parent.Id);
   Store.Atomic(Deck.Files(channel+"-play.json"),request);
   pending=request;s.Panel="launch";s.Notice="";s.Hover="";nav.Reset();
   Invalidate();
  }
  void ReadResult(long now){
   if(pending==null||now<nextReply)return;
   nextReply=now+100;
   var path=Deck.Files(channel+"-result.json");
   try{
    if(!File.Exists(path))return;
    var result=Store.Read<PlayMessage>(path,null);File.Delete(path);
    if(!pending.Matches(result))return;
    pending=null;
    if(result.Ready){exiting=true;Close();return;}
    ShowMenu("");Notify(result.Error??"Não foi possível abrir o jogo.");
   }catch(IOException){nextReply=now+400;}
  }
  void Finish(string id,bool confirmed){
   if(exiting)return;
   if(s.View.AchievementsOnly){Close();return;}
   if(s.Panel!="confirm"&&s.Ready){if(id==null){try{SaveChoice();}catch{}}else SaveChoice();}
   AllowSetForegroundWindow(parent.Id);
   if(id!=null||confirmed)Store.Atomic(Deck.Files(channel+"-reply.json"),new ViewReply{Protocol=1,Play=id,Confirm=confirmed,Force=confirmed&&s.View.ForcePrompt});
   exiting=true;Close();
  }
  void Frame(){
   if(exiting)return;
   if(vaultWindow!=null){try{if(!vaultWindow.HasExited)return;}catch{}vaultWindow.Dispose();vaultWindow=null;WindowState=FormWindowState.Normal;Activate();SetForegroundWindow(Handle);active=true;nav.Reset();if(s.Panel=="vault"&&VaultWire.PanelSupported())RequestVault("list");Invalidate();}
   if(Passive&&(passiveClose.WaitOne(0)||!PassiveWindow.GameInForeground(s.View.TargetPid))){exiting=true;Close();return;}
   long now=watch.ElapsedMilliseconds;
   if(now>=check){check=now+900;if(parent.HasExited||(Passive&&PassiveWindow.ExclusiveFullscreen())){exiting=true;Close();return;}}
   // The game normally takes focus before the Tracker acknowledges its window.
   ReadResult(now);
   if(s.Panel=="vault")PollVault(now);
   if(exiting||!active||busy)return;
   if(now>=hideMouse)HidePointer();
   int bits=pads.Read(now,!s.Capturing);
   if(s.Connected!=pads.Connected||s.Generic!=pads.Generic){
    s.Connected=pads.Connected;s.Generic=pads.Generic;s.UsePad=s.Connected;nav.Reset();Invalidate();
   }
   bool chord=!s.Capturing&&(s.Panel==""||s.Panel=="achievements"||s.Panel=="details")&&pads.Bits.Any(b=>b>=0&&(b&PadNavigation.Achievements)==PadNavigation.Achievements);
   int code=nav.Pulse(bits,now,chord);
   if(s.Capturing&&now>armUntil){s.Capturing=false;Notify("Tempo esgotado. O botão anterior foi mantido.");nav.Reset();}
   if(code!=0&&s.Ready){
    s.UsePad=true;HidePointer();s.Hover="";
    if(s.Capturing){
     if(Pad.Labels.ContainsKey(code)){s.Config.Button=code;s.Capturing=false;nav.Reset();TrySave();Invalidate();}
    }else{
     string key=ButtonAction(code);if(key!="")Command(key);
    }
   }
   if(exiting)return;
   if(Passive&&s.Ready){string action=passiveKeys.Read(now);if(action!=null){s.UsePad=false;Command(action);}}
   if(exiting)return;
   if(s.Panel=="achievements")PollAchievements(now);
   bool last=s.Animated;s.Now=now;
   if(s.Notice!=""&&now>=noticeEnd){s.Notice="";Invalidate();}
   if(DateTime.Now.Minute!=minute){minute=DateTime.Now.Minute;Invalidate();}
   if(last||s.Animated)Invalidate();
   clock.Interval=s.Connected||s.Animated?16:Passive?30:85;
  }
  public static string ButtonAction(int key){
   switch(key){
    case PadNavigation.Achievements:return "achievements";
    case Pad.A:return "ok";case Pad.B:return "back";
    case Pad.X:return "fav";case Pad.Y:return "options";case Pad.Menu:return "settings";
    case Pad.Up:return "up";case Pad.Down:return "down";case Pad.Left:return "prev";case Pad.Right:return "next";
    case Pad.LB:return "tab-";case Pad.RB:return "tab+";
    case Pad.LT:return "page-";case Pad.RT:return "page+";
    default:return "";
   }
  }
  protected override bool ProcessCmdKey(ref Message msg,Keys key){
   if(busy||exiting)return base.ProcessCmdKey(ref msg,key);
   if(s.Capturing){if(key==Keys.Escape)Command("back");return true;}
   string action=null;
   switch(key){
    case Keys.Left:action="prev";break;case Keys.Right:action="next";break;
    case Keys.Up:action="up";break;case Keys.Down:action="down";break;
    case Keys.Escape:action="back";break;case Keys.Enter:action="ok";break;
    case Keys.Q:action="tab-";break;case Keys.E:case Keys.Tab:action="tab+";break;
    case Keys.G:action="achievements";break;
    case Keys.I:action="details";break;case Keys.F:action="fav";break;case Keys.O:action="options";break;case Keys.F2:action="settings";break;
    case Keys.PageDown:action="page+";break;case Keys.PageUp:action="page-";break;
    case Keys.Home:if(s.Panel=="")MoveTo(0);return true;
    case Keys.End:if(s.Panel=="")MoveTo(s.Items.Count-1);return true;
   }
   if(action==null)return base.ProcessCmdKey(ref msg,key);
   if((action=="ok"||action=="achievements")&&(msg.LParam.ToInt64()&0x40000000)!=0)return true;
   s.UsePad=false;Command(action);return true;
  }
  void TrySave(){try{s.Config.Save();}catch(Exception e){Notify(e.Message);}}
  void StopAchievementWorker(){
   if(achievementCancel!=null){try{achievementCancel.Set();}catch{}achievementCancel.Dispose();achievementCancel=null;}
   if(achievementWorker!=null){achievementWorker.Dispose();achievementWorker=null;}
  }
  void ShowMenu(string panel){
   if(panel=="details")s.VaultAvailable=VaultWire.Installed();
   if(s.Panel=="achievements"&&panel!="achievements"){StopAchievementWorker();s.CloseAchievements();}
   s.Panel=panel;s.Choice=0;s.Hover="";nav.Reset();Invalidate();
  }
  void OpenVaultAdvanced(){
   var t=s.Selected;if(t==null||Passive||vaultWindow!=null)return;
   try{
    string exe=String.IsNullOrEmpty(t.L.Exe)?t.G.Exe:t.L.Exe;
    var child=VaultWire.Launch(new VaultRequest{Mode="ui",Games=new List<VaultGame>{new VaultGame{Id=t.G.Id,Name=t.Name,Root=t.G.Root,Exe=exe,Rom=t.L.Rom,Emulator=Identify.Emulator(exe??"")}}});
    if(child==null){Notify("Instale o AEON Vault.");return;}
    vaultWindow=child;AllowSetForegroundWindow(child.Id);ShowPointer();WindowState=FormWindowState.Minimized;
   }catch(Exception ex){Notify("Vault: "+ex.Message);}
  }
  VaultGame SelectedVaultGame(){
   var t=s.Selected;if(t==null)return null;
   string exe=String.IsNullOrEmpty(t.L.Exe)?t.G.Exe:t.L.Exe;
   return new VaultGame{Id=t.G.Id,Name=t.Name,Root=t.G.Root,Exe=exe,Rom=t.L.Rom,Emulator=Identify.Emulator(exe??"")};
  }
  void OpenVault(){
   if(Passive||s.Selected==null||vaultTask!=null)return;
   s.Vault=null;s.VaultColumn=0;s.VaultProfile=s.VaultVersion=s.VaultAction=0;s.VaultConfirm=null;s.VaultMessage="";
   ShowMenu("vault");if(!VaultWire.PanelSupported()){s.VaultMessage="Atualize o AEON Vault para 0.1.1.";Invalidate();return;}
   RequestVault("list");
  }
  void RequestVault(string action,string profile=null,string version=null){
   if(vaultTask!=null)return;
   var g=SelectedVaultGame();if(g==null)return;
   try{
    vaultTask=VaultWire.Launch(new VaultRequest{Mode="panel",Action=action,Profile=profile,Version=version,Games=new List<VaultGame>{g}},out vaultToken);
    if(vaultTask==null)throw new IOException("Vault indisponível ou em atualização.");
    vaultGameId=g.Id;vaultCommand=action;vaultPoll=0;s.VaultBusy=true;s.VaultMessage="Aguarde…";Invalidate();
   }catch(Exception ex){s.VaultMessage=ex.Message;s.VaultBusy=false;Invalidate();}
  }
  void PollVault(long now){
   if(vaultTask==null||now<vaultPoll)return;vaultPoll=now+150;
   try{if(!vaultTask.HasExited)return;}catch{}
   try{
    string file=VaultWire.ReplyPath(vaultToken);var reply=VaultWire.Read<VaultPanelReply>(file,null);if(File.Exists(file))File.Delete(file);
    if(reply==null||!Identify.Same(reply.GameId,vaultGameId))throw new IOException("Vault não respondeu.");
    if(reply.Error!=null){s.VaultMessage=reply.Error;return;}
    var selected=s.VaultSelectedProfile;string keep=selected==null?null:selected.Id;
    s.Vault=reply;s.VaultProfile=Math.Max(0,reply.Profiles.FindIndex(p=>p.Id==(vaultCommand=="activate"||vaultCommand=="restore"?reply.Active:keep??reply.Active)));
    if(vaultCommand=="create")s.VaultProfile=Math.Max(0,reply.Profiles.Count-1);
    s.VaultVersion=0;s.VaultMessage=reply.Interrupted?"Troca interrompida. Abra o Vault avançado para recuperar.":reply.Status??"";
   }catch(Exception ex){s.VaultMessage=ex.Message;}
   finally{vaultTask.Dispose();vaultTask=null;s.VaultBusy=false;Invalidate();}
  }
  string vaultConfirmAction,vaultConfirmProfile,vaultConfirmVersion;
  void ConfirmVault(string action,string profile,string version,string message){
   vaultConfirmAction=action;vaultConfirmProfile=profile;vaultConfirmVersion=version;s.VaultConfirm=message;s.VaultConfirmYes=false;nav.Reset();Invalidate();
  }
  void VaultAction(string key){
   if(s.VaultBusy)return;
   if(s.VaultConfirm!=null){
    if(key=="back"||key=="vaultcancel"){s.VaultConfirm=null;Invalidate();return;}
    if(key=="prev"||key=="next"||key=="up"||key=="down"){s.VaultConfirmYes=!s.VaultConfirmYes;Invalidate();return;}
    if(key=="ok"||key=="vaultyes"){
     bool yes=key=="vaultyes"||s.VaultConfirmYes;s.VaultConfirm=null;
     if(yes)RequestVault(vaultConfirmAction,vaultConfirmProfile,vaultConfirmVersion);Invalidate();return;
    }return;
   }
   if(key=="back"||key=="vaultback"){ShowMenu("details");return;}
   if(key=="vaultadvanced"){OpenVaultAdvanced();return;}
   if(key=="options"){RequestVault("list");return;}
   if(s.Vault==null){if(key=="ok")OpenVaultAdvanced();return;}
   if(key=="prev"||key=="tab-")s.VaultColumn=(s.VaultColumn+2)%3;
   else if(key=="next"||key=="tab+")s.VaultColumn=(s.VaultColumn+1)%3;
   else if(key=="up"||key=="down"||key=="page+"||key=="page-"){
    int by=key=="up"?-1:key=="down"?1:key=="page+"?6:-6;
    if(s.VaultColumn==0){s.VaultProfile=Math.Max(0,Math.Min(s.Vault.Profiles.Count-1,s.VaultProfile+by));s.VaultVersion=0;}
    else if(s.VaultColumn==1)s.VaultVersion=Math.Max(0,Math.Min(s.VaultSelectedProfile==null?0:s.VaultSelectedProfile.Versions.Count-1,s.VaultVersion+by));
    else s.VaultAction=Math.Max(0,Math.Min(3,s.VaultAction+by));
   }else if(key.StartsWith("vaultprofile")){int n;if(Int32.TryParse(key.Substring(12),out n)&&n>=0&&n<s.Vault.Profiles.Count){s.VaultProfile=n;s.VaultVersion=0;s.VaultColumn=0;}}
   else if(key.StartsWith("vaultversion")){int n;if(Int32.TryParse(key.Substring(12),out n)&&s.VaultSelectedProfile!=null&&n>=0&&n<s.VaultSelectedProfile.Versions.Count){s.VaultVersion=n;s.VaultColumn=1;key="ok";}}
   else if(key.StartsWith("vaultaction")){int n;if(Int32.TryParse(key.Substring(11),out n)&&n>=0&&n<4){s.VaultAction=n;s.VaultColumn=2;key="ok";}}
   if(key=="ok"){
    var p=s.VaultSelectedProfile;
    if(s.VaultColumn==0&&p!=null&&p.Id!=s.Vault.Active&&p.Count>0)ConfirmVault("activate",p.Id,null,"Ativar "+p.Name+"? O save atual será preservado antes da troca.");
    if(s.VaultColumn==1&&p!=null&&s.VaultVersion<p.Versions.Count)ConfirmVault("restore",p.Id,p.Versions[s.VaultVersion].Id,"Restaurar esta versão de "+p.Name+"? O estado atual será preservado.");
    if(s.VaultColumn==2){
     if(s.VaultAction==0)RequestVault("backup");
     if(s.VaultAction==1)ConfirmVault("create",null,null,"Criar um perfil separado copiando os saves atuais?");
     if(s.VaultAction==2)RequestVault("toggle");
     if(s.VaultAction==3)OpenVaultAdvanced();
    }
   }Invalidate();
  }
  void OpenAchievements(){
   var t=s.Selected;if(t==null)return;
   s.CloseAchievements();s.Ach=new AchievementView(t.G.Id,AchievementPack.ConfiguredAccount());
   achievementStamp=AchievementPack.Stamp(t.G.Id);s.Ach.SetPack(AchievementPack.Read(t.G.Id));
   ShowMenu("achievements");nextAchievementPoll=0;
   if(Catalog.ValidId(t.G.Id))RefreshAchievements();else {s.Ach.Notice="Conquistas disponíveis para jogos Steam nesta versão.";Invalidate();}
  }
  void RefreshAchievements(){
   var page=s.Ach;if(page==null||!Catalog.ValidId(page.GameId)||achievementWorker!=null)return;
   try{
    string root=Path.Combine(Deck.Data,"Programs","Library"),marker=Path.Combine(root,"aeon-install.json"),exe=Path.Combine(root,"AEONLibrary.exe");
    if(!File.Exists(marker)||!File.Exists(exe)||new FileInfo(marker).Length>131072){page.Notice="Instale a AEON Library 0.1.2 para sincronizar.";Invalidate();return;}
    foreach(string path in new[]{root,marker,exe})if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException();
    var install=Store.Read<LibraryMarker>(marker,null);Version v;
    if(install==null||install.Product!="AEON.Library"||install.LibraryProtocol!=1||!Version.TryParse(install.Version,out v)||v<new Version(0,1,2)||FileVersionInfo.GetVersionInfo(exe).ProductName!="AEON Library"){page.Notice="Atualize a AEON Library para 0.1.2.";Invalidate();return;}
    string sid=System.Security.Principal.WindowsIdentity.GetCurrent().User.Value,request=Guid.NewGuid().ToString("N");
    using(var guard=new Mutex(false,"Local\\AEONLibraryInstaller_"+sid)){
     bool held=false;
     try{
      try{held=guard.WaitOne(0);}catch(AbandonedMutexException){held=true;}
      if(!held){page.Notice="A Library está sendo atualizada. Tente novamente.";Invalidate();return;}
      achievementCancel=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\AEONAchievementsCancel_"+sid+"_"+request);
      int pid;using(var current=Process.GetCurrentProcess())pid=current.Id;
      achievementWorker=Process.Start(new ProcessStartInfo(exe,"--achievements "+page.GameId+" "+pid+" "+request){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=root});
     }finally{if(held)guard.ReleaseMutex();}
    }
    if(achievementWorker==null)throw new IOException();
    page.Notice=page.Pack==null?"Buscando conquistas na Steam…":"Atualizando conquistas e ícones…";
   }catch{StopAchievementWorker();page.Notice="Não foi possível iniciar a sincronização. O cache será mantido.";}
   nextAchievementPoll=0;Invalidate();
  }
  void PollAchievements(long now){
   var page=s.Ach;if(page==null||now<nextAchievementPoll)return;
   nextAchievementPoll=now+500;
   var stamp=AchievementPack.Stamp(page.GameId);
   bool changed=stamp!=achievementStamp;
   if(changed){achievementStamp=stamp;var pack=AchievementPack.Read(page.GameId);if(pack!=null)page.SetPack(pack);}
   if(achievementWorker!=null){
    bool ended=false;int code=1;try{ended=achievementWorker.HasExited;if(ended)code=achievementWorker.ExitCode;}catch{ended=true;}
    if(ended){
     if(achievementCancel!=null){achievementCancel.Dispose();achievementCancel=null;}achievementWorker.Dispose();achievementWorker=null;
     var pack=AchievementPack.Read(page.GameId);if(pack!=null)page.SetPack(pack);
     page.Notice=code==2?"Conquistas em sincronização pela Library.":code==1?"Sincronização interrompida ou indisponível.":"";changed=true;
    }else changed=true; // progressively display locally arriving icons.
   }else if(changed)page.Notice="";
   if(changed)Invalidate();
  }
  void AchievementAction(string key){
   if(key=="back"||key=="achback"||key=="achievements"){
    if(s.View.AchievementsOnly){
     if(s.View.BackToOverlay){
      Store.Atomic(Deck.Files(channel+"-reply.json"),new ViewReply{Protocol=1,ReopenOverlay=true});
      exiting=true;
     }
     Close();
    }else ShowMenu("");return;
   }
   var a=s.Ach;if(a==null)return;
   if(key=="up"||key=="prev")a.Move(-1);
   else if(key=="down"||key=="next")a.Move(1);
   else if(key=="page-")a.Move(-AchievementView.PageSize);
   else if(key=="page+")a.Move(AchievementView.PageSize);
   else if(key=="tab-")a.SetFilter(a.Filter-1);
   else if(key=="tab+")a.SetFilter(a.Filter+1);
   else if(key=="fav"||key=="achorder")a.ChangeOrder();
   else if(key=="options"||key=="achrefresh")RefreshAchievements();
   else if(key=="ok"||key=="achreveal")a.Reveal();
   else if(key.StartsWith("achfilter")){int i;if(Int32.TryParse(key.Substring(9),out i))a.SetFilter(i);}
   else if(key.StartsWith("achrow")){int i;if(Int32.TryParse(key.Substring(6),out i)){if(i==a.Index)a.Reveal();else a.Pick(i);}}
   Invalidate();
  }
  void Command(string key){
   if(busy||exiting)return;
   if(Passive&&!PassiveWindow.GameInForeground(s.View.TargetPid)){exiting=true;Close();return;}
   try{
    if(s.View.AchievementsOnly){AchievementAction(key);return;}
    if(s.Capturing){s.Capturing=false;nav.Reset();Invalidate();return;}
    if(pending!=null){
     if(key=="back")Store.Atomic(Deck.Files(channel+"-cancel.json"),pending);
     return;
    }
    if(s.Panel=="vault"){VaultAction(key);return;}
    if(s.Panel=="achievements"){AchievementAction(key);return;}
    if(s.Panel=="details"&&key=="achievements"){OpenAchievements();return;}
    if(s.Panel!=""){if(s.Ready||key=="back")MenuAction(key);return;}
    if(key=="back"){if(s.Tab!=0){s.Tab=0;Filter(null);return;}Finish(null,false);return;}
    if(!s.Ready)return;
    if(key.StartsWith("tab")){
     string current=s.Selected==null?null:s.Selected.G.Id;
     s.Tab=key=="tab-"?(s.Tab+2)%3:key=="tab+"?(s.Tab+1)%3:Int32.Parse(key.Substring(3));
     Filter(current);return;
    }
    if(key.StartsWith("card")){
     int i=Int32.Parse(key.Substring(4));if(i!=s.Index){MoveTo(i);return;}key="play";
    }
    if(key=="settings"){ShowMenu("settings");return;}
    var t=s.Selected;
    if(t==null){
     if(key=="ok"||key=="empty"){if(s.Tab!=1){s.Tab=1;Filter(null);}else ShowMenu("settings");}
     return;
    }
    switch(key){
     case "prev":MoveBy(-1);break;case "next":MoveBy(1);break;
     case "page-":MoveBy(-Math.Min(8,s.Items.Count-1));break;case "page+":MoveBy(Math.Min(8,s.Items.Count-1));break;
     case "up":s.Tab=(s.Tab+2)%3;Filter(t.G.Id);break;
     case "down":ShowMenu("details");break;
     case "ok":case "play":
      if(Deck.SteamId(t.G)==null&&String.IsNullOrWhiteSpace(t.G.Exe)){
       ShowMenu("options");s.Choice=3;Notify("Vincule o executável do jogo para iniciar.");break;
      }
      if(!t.Installed&&!s.View.LiveLaunch){Notify("Atualize o Tracker para instalar jogos da biblioteca.");break;}
      StartPlay(t.G.Id);break;
     case "fav":
      int old=s.Index;
      t.L=s.Config.Get(t.G.Id);t.L.Favorite=!t.L.Favorite;SaveChoice();
      if(s.Tab==2){Filter(null);if(s.Items.Count>0){s.SnapSelection(Math.Min(old,s.Items.Count-1),watch.ElapsedMilliseconds);RequestArt();}}break;
     case "details":ShowMenu("details");break;
     case "achievements":OpenAchievements();break;
     case "options":ShowMenu("options");break;
    }
   }catch(Exception e){Notify(e.Message);}
   Invalidate();
  }
  // The input has already been delivered to this window by WinForms, or
  // polled by Frame only while active. In exclusive fullscreen Windows can
  // still report the game's HWND; do not reject an explicit local choice.
  public static bool TryExitChoice(string key,int selected,out bool confirmed){
   confirmed=false;
   switch(key){
    case "back":case "choice0":return true;
    case "choice1":confirmed=true;return true;
    case "ok":
     if(selected!=0&&selected!=1)return false;
     confirmed=selected==1;return true;
    default:return false;
   }
  }
  void MenuAction(string key){
   if(s.Panel=="confirm"){
    bool confirmed;
    if(TryExitChoice(key,s.Choice,out confirmed)){Finish(null,confirmed);return;}
    // An unrelated action or an out-of-range click can never confirm.
    if(key!="up"&&key!="down"&&key!="prev"&&key!="next")return;
   }
   if(key=="back"){
    ShowMenu("");return;
   }
   var labels=s.Choices();bool accept=key=="ok";
   if(key.StartsWith("choice")){s.Choice=Int32.Parse(key.Substring(6));accept=true;}
   bool side=key=="prev"||key=="next";
   int delta=key=="up"||key=="prev"?-1:1;
   if(!accept){
    if(!side&&key!="down"&&key!="up")return;
    if(s.Panel=="settings"&&side&&s.Choice<3){Adjust(delta);return;}
    if(s.Panel=="confirm")s.Choice=delta>0?1:0;
    else s.Choice=(s.Choice+delta+labels.Length)%labels.Length;
    Invalidate();return;
   }
   if(s.Choice==labels.Length-1){ShowMenu("");return;}
   if(s.Panel=="details"){
    var m=s.Selected.Metadata;
    string label=labels[s.Choice],file=null;
    if(label=="Conquistas"){OpenAchievements();return;}
    if(label=="Perfis de save"){OpenVault();return;}
    if(m!=null&&label=="Assistir trailer")file=Catalog.Media(m.Id,m.Trailer);
    else if(m!=null&&label=="Ver captura")file=Catalog.Media(m.Id,(m.Screenshots??new List<string>()).FirstOrDefault(x=>Catalog.Media(m.Id,x)!=null));
    if(file==null){Notify("Arquivo não está mais disponível.");return;}
    try{Process.Start(new ProcessStartInfo(file){UseShellExecute=true});}catch{Notify("O Windows não encontrou um aplicativo para abrir a mídia.");}
    return;
   }
   if(s.Panel=="settings"){
    if(s.Choice==0){nav.Reset();s.Capturing=true;armUntil=watch.ElapsedMilliseconds+12000;Invalidate();return;}
    if(s.Choice<3){Adjust(1);return;}
    AddTitles(s.Choice==4);return;
   }
   Tile tile=s.Selected;
   if(tile==null)return;
   if(labels[s.Choice]=="Detalhes do jogo"){ShowMenu("details");return;}
   var l=s.Config.Get(tile.G.Id);tile.L=l;
   if(s.Choice==0||s.Choice==1){
    var path=Choose("Escolha a imagem","Imagens|*.jpg;*.jpeg;*.png;*.bmp",false).FirstOrDefault();
    if(path==null)return;
    if(s.Choice==0)l.Cover=path;else l.Hero=path;
   }else if(s.Choice==2){l.Cover=null;l.Hero=null;}
   else if(labels[s.Choice].StartsWith("Remover")){
    s.Config.Links.Remove(l);s.Config.Save();ShowMenu("");LoadTiles(null);return;
   }else{
    string path=Choose("Executável do jogo","Aplicativos|*.exe",false).FirstOrDefault();if(path==null)return;
    l.Exe=path;tile.G.Exe=path;
   }
   s.Config.Save();ShowMenu("");s.Art.Reset();RequestArt();
  }
  void Adjust(int delta){
   int[] numbers=s.Choice==0?Pad.Labels.Keys.ToArray():new[]{0,400,700,1200};
   int index=Array.IndexOf(numbers,s.Choice==0?s.Config.Button:s.Config.Hold);
   int value=numbers[(index+delta+numbers.Length)%numbers.Length];
   if(s.Choice==0)s.Config.Button=value;
   else if(s.Choice==1)s.Config.Hold=value;
   else{s.Config.Motion=!s.Config.Motion;s.Art.Motion=s.Config.Motion;}
   TrySave();Invalidate();
  }
  string[] Choose(string title,string filter,bool multi){
   busy=true;ShowPointer();
   try{using(var d=new OpenFileDialog{Title=title,Filter=filter,CheckFileExists=true,Multiselect=multi,RestoreDirectory=true}){
    return d.ShowDialog(this)==DialogResult.OK?d.FileNames:new string[0];
   }}finally{busy=false;nav.Reset();hideMouse=watch.ElapsedMilliseconds+2000;}
  }
  void AddTitles(bool rom){
   var exe=Choose(rom?"Escolha o emulador":"Escolha o jogo","Aplicativos|*.exe",false).FirstOrDefault();if(exe==null)return;
   string emu=Identify.Emulator(exe),core=null;
   if(rom&&emu=="retroarch"){
    core=Choose("Núcleo do RetroArch para estas ROMs","Núcleo|*.dll",false).FirstOrDefault();if(core==null)return;
   }
   if(!rom&&(Identify.OperaBrowser(exe)!=null||emu!=null||Identify.Same(exe,Application.ExecutablePath))){
    Notify("Escolha o jogo ou use Adicionar ROMs para emuladores.");return;
   }
   string[] files=rom?Choose("Escolha uma ou mais ROMs para esse emulador","Arquivos|*.*",true).Where(Identify.IsRom).ToArray():new[]{exe};
   if(files.Length==0)return;
   string pick=null;
   foreach(string f in files){
    var existing=rom?null:all.FirstOrDefault(x=>Identify.Same(x.G.Exe,exe));
    if(existing!=null){pick=existing.G.Id;continue;}
    string id=rom?Identify.Rom(emu??Identify.FileName(exe),f,"manual-rom").Id:"manual:"+Identify.Normal(exe).ToLowerInvariant();
    var item=s.Config.Get(id);item.Name=Identify.FileName(f);item.Exe=exe;item.Core=core;item.Rom=rom?f:null;
    if(pick==null)pick=id;
   }
   s.Config.Save();s.Tab=1;ShowMenu("");LoadTiles(pick);
  }
  protected override void OnPaint(PaintEventArgs e){s.Draw(e.Graphics,ClientSize.Width,ClientSize.Height);}
  protected override void OnFormClosed(FormClosedEventArgs e){
   exiting=true;clock.Stop();clock.Dispose();if(passiveClose!=null)passiveClose.Dispose();StopAchievementWorker();if(vaultWindow!=null){vaultWindow.Dispose();vaultWindow=null;}if(vaultTask!=null){vaultTask.Dispose();vaultTask=null;}ShowPointer();s.Art.Dispose();s.Dispose();base.OnFormClosed(e);
  }
 }
}

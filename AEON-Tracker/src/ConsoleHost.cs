using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Aeon {
 public sealed class LauncherInstall {
  public string Product,Version;public int LauncherProtocol;
  public static bool SupportsAchievements(string root){
   try{
    var m=Store.Read<LauncherInstall>(Path.Combine(root,"aeon-install.json"),null);System.Version v;
    var exe=FileVersionInfo.GetVersionInfo(Path.Combine(root,"AEONLauncher.exe"));
    return m!=null&&System.Version.TryParse(m.Version,out v)&&v>=new System.Version(0,2,10)
     &&new System.Version(exe.FileMajorPart,exe.FileMinorPart,exe.FileBuildPart)>=new System.Version(0,2,10);
   }catch{return false;}
  }
  public static bool Matches(string root){
   try{
    string marker=Path.Combine(root,"aeon-install.json"),file=Path.Combine(root,"AEONLauncher.exe");
    if(!File.Exists(marker)||!File.Exists(file)||new FileInfo(marker).Length>131072)return false;
    foreach(string path in new[]{root,marker,file})if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
    var m=Store.Read<LauncherInstall>(marker,null);
    return m!=null&&m.Product=="AEON.Launcher"&&m.LauncherProtocol==1&&FileVersionInfo.GetVersionInfo(file).ProductName=="AEON Launcher";
   }catch{return false;}
  }
 }
 public sealed class OverlayInstall {
  public string Product,Version;public int OverlayProtocol;
  public static bool Matches(string root){
   try{
    string marker=Path.Combine(root,"aeon-install.json"),file=Path.Combine(root,"AEONOverlay.exe");
    if(!File.Exists(marker)||!File.Exists(file)||new FileInfo(marker).Length>131072)return false;
    foreach(string path in new[]{root,marker,file})if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
    var m=Store.Read<OverlayInstall>(marker,null);
    System.Version v;var info=FileVersionInfo.GetVersionInfo(file);
    return m!=null&&m.Product=="AEON.Overlay"&&m.OverlayProtocol==1&&info.ProductName=="AEON Overlay"
     &&System.Version.TryParse(m.Version,out v)&&v>=new System.Version(0,1,1)
     &&new System.Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart)>=new System.Version(0,1,1);
   }catch{return false;}
  }
 }
 // Each controller gets its own gate. Give Select/L3 a short chord grace
 // before treating either as the ordinary launcher shortcut.
 public sealed class ConsoleGate {
  public const int Chord=Pad.Back|Pad.L3,OverlayChord=Pad.Back|Pad.Menu;
  public const int None=0,Launcher=1,Achievements=2,Overlay=3;
  readonly HoldGate ordinary=new HoldGate();
  bool neutral,blocked,armed;long start=-1;
  public void Reset(){neutral=blocked=armed=false;start=-1;ordinary.Reset();}
  public int Read(int bits,int button,int hold,long now,bool overlayEnabled=false){
   if(bits<0){Reset();return None;}
   int mask=Chord|(overlayEnabled?Pad.Menu:0),pair=bits&mask;
   if(pair==0){neutral=true;if(blocked){blocked=false;armed=false;start=-1;ordinary.Reset();}}
   if(neutral&&!blocked){
    int action=overlayEnabled&&(pair&OverlayChord)==OverlayChord?Overlay:(pair&Chord)==Chord?Achievements:None;
    if(action!=None){blocked=true;start=-1;armed=false;ordinary.Reset();return action;}
   }
   if(blocked)return None;
   if(button==0)return None;
   bool down=(bits&button)!=0;
   if((button&mask)==0)return ordinary.Hit(true,down,now,hold)?Launcher:None;
   if(!down){
    bool tap=armed&&start>=0&&hold==0;
    armed=true;start=-1;return tap?Launcher:None;
   }
   if(!armed||!neutral)return None;
   if(start<0)start=now;
   if(now-start<Math.Max(hold,250))return None;
   armed=false;start=-1;return Launcher;
  }
 }
 sealed class ShortcutWindow:NativeWindow,IDisposable {
  [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint key);
  [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr hwnd,int id);
  readonly Action trigger,overlayTrigger;
  public readonly bool Registered;bool overlayRegistered;
  public ShortcutWindow(Action callback,Action overlayCallback){
   trigger=callback;overlayTrigger=overlayCallback;CreateHandle(new CreateParams{Parent=new IntPtr(-3)});
   Registered=RegisterHotKey(Handle,721,0x4003,0x4c);
  }
  public void SetOverlay(bool enabled){
   if(enabled&&!overlayRegistered)overlayRegistered=RegisterHotKey(Handle,722,0x4003,0x4f);
   else if(!enabled&&overlayRegistered){UnregisterHotKey(Handle,722);overlayRegistered=false;}
  }
  protected override void WndProc(ref Message m){
   if(m.Msg==0x312&&m.WParam.ToInt32()==721)trigger();
   else if(m.Msg==0x312&&m.WParam.ToInt32()==722&&overlayRegistered)overlayTrigger();
   else base.WndProc(ref m);
  }
  public void Dispose(){SetOverlay(false);if(Registered)UnregisterHotKey(Handle,721);DestroyHandle();}
 }
 sealed partial class TrackerApp {
  [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
  [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,uint msg,IntPtr w,IntPtr l);
  [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")]static extern bool ShowWindowAsync(IntPtr h,int mode);
  [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")]static extern bool IsWindowEnabled(IntPtr h);
  [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr h,uint cmd);
  [DllImport("user32.dll")]static extern bool GetClientRect(IntPtr h,out System.Drawing.Rectangle rect);
  [DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int WindowStyle(IntPtr h,int index);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,System.Text.StringBuilder name,int length);
  [DllImport("dwmapi.dll")]static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int value,int size);
  static int WindowPid(IntPtr window){uint pid;GetWindowThreadProcessId(window,out pid);return (int)pid;}
  static void FocusWindow(IntPtr h){if(h==IntPtr.Zero||GetForegroundWindow()==h)return;if(IsIconic(h))ShowWindowAsync(h,9);SetForegroundWindow(h);}
  static IntPtr GameWindow(int pid,IntPtr preferred){
   if(preferred!=IntPtr.Zero&&WindowPid(preferred)==pid&&IsWindowVisible(preferred)&&GetWindow(preferred,4)==IntPtr.Zero)return preferred;
   try{using(var game=Process.GetProcessById(pid)){
    var h=game.MainWindowHandle;
    if(h!=IntPtr.Zero&&WindowPid(h)==pid&&IsWindowVisible(h))return h;
   }}catch{}
   return IntPtr.Zero;
  }
  static bool VisibleGame(IntPtr h){
   if(h==IntPtr.Zero||IsIconic(h)||!IsWindowEnabled(h)||(WindowStyle(h,-20)&0x80)!=0)return false;
   System.Drawing.Rectangle client;int cloaked;
   if(!GetClientRect(h,out client)||client.Width<160||client.Height<120)return false;
   if(DwmGetWindowAttribute(h,14,out cloaked,4)==0&&cloaked!=0)return false;
   var cls=new System.Text.StringBuilder(128);
   if(GetClassName(h,cls,cls.Capacity)==0)return false;
   var name=cls.ToString();
   return name!="#32770"&&name!="ConsoleWindowClass"&&name.IndexOf("splash",StringComparison.OrdinalIgnoreCase)<0;
  }
  static string SignalName{get{return "Local\\AEONOpenLauncher_"+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;}}
  public static void Signal(){
   try{using(var ev=EventWaitHandle.OpenExisting(SignalName))ev.Set();}catch{}
  }
  readonly List<ReturnTicket> tickets=new List<ReturnTicket>();
  static readonly string launcherRoot=Path.Combine(Deck.Data,"Programs","Launcher");
  static readonly string launcherLock="Local\\AEONLauncherInstaller_"+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
  static readonly string overlayRoot=Path.Combine(Deck.Data,"Programs","Overlay");
  static readonly string overlayLock="Local\\AEONOverlayInstaller_"+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
  bool launcherAvailable,overlayAvailable,achievementFromOverlay;
  OverlayRequest overlayRequest;
  ReturnTicket overlayTarget;
  IntPtr overlayWindow;
  ToolStripMenuItem openMenu,settingsMenu;
  double checkLauncher=-1;
  EventWaitHandle registration;
  PadReader reader;
  ConsoleGate[] gates;
  System.Windows.Forms.Timer input;
  ShortcutWindow shortcuts;EventWaitHandle openRequest;
  int shortcutButton=Pad.Back,shortcutHold=700;
  Process view;string channel,returnTo;
  IntPtr questionWindow,achievementWindow;
  ReturnTicket question,lastClose,closing,achievementTarget;
  double closeAt;
  WindowWait waiting;
  PlayMessage resultPending;
  int lastAttempt;
  bool initial,requested,viewReady;
  double viewOpened;
  void Alert(string text){tray.ShowBalloonTip(5000,"AEON Launcher",text,ToolTipIcon.Info);}
  string ModuleStatus(){
   string other=modules.Summary();
   if(input==null)return other;
   var statuses=new List<string>();
   if(launcherAvailable)statuses.Add("AEON Launcher: "+(view!=null&&overlayRequest==null?"aberto":"sob demanda"));
   if(overlayAvailable)statuses.Add("AEON Overlay: "+(overlayRequest!=null?"aberto":"sob demanda"));
   if(statuses.Count==0)return other;
   string status=String.Join(Environment.NewLine,statuses);
   return other=="Nenhum modulo registrado"?status:other+Environment.NewLine+status;
  }
  void LoadButtons(){
   try{var s=DeckSettings.Read();shortcutButton=s.Button;shortcutHold=s.Hold;}catch(Exception e){Alert(e.Message);}
   foreach(var g in gates)g.Reset();
  }
  void StartConsole(bool autoOpen){
   openRequest=new EventWaitHandle(false,EventResetMode.AutoReset,SignalName);
   registration=new EventWaitHandle(false,EventResetMode.AutoReset,"Local\\AEONLauncherChanged_"+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value);
   initial=autoOpen;
   RefreshConsole(0);
  }
  void RefreshConsole(double now){
   checkLauncher=now+30;
   bool wasOverlay=overlayAvailable;
   launcherAvailable=LauncherInstall.Matches(launcherRoot);overlayAvailable=OverlayInstall.Matches(overlayRoot);
   if(!launcherAvailable&&!overlayAvailable){
    if(input!=null){if(view==null)DetachConsole();else checkLauncher=now+1;}return;
   }
   try{
    if(input==null)EnableConsole();
    else if(wasOverlay!=overlayAvailable)LoadButtons();
    openMenu.Visible=launcherAvailable;settingsMenu.Visible=launcherAvailable;shortcuts.SetOverlay(overlayAvailable);
   }catch(Exception e){DetachConsole();Alert(e.Message);}
  }
  void DetachConsole(){
   if(input!=null){input.Stop();input.Dispose();input=null;}
   if(shortcuts!=null){shortcuts.Dispose();shortcuts=null;}
   foreach(var item in new[]{openMenu,settingsMenu})if(item!=null){
    tray.ContextMenuStrip.Items.Remove(item);if(item.Image!=null)item.Image.Dispose();item.Dispose();
   }
   openMenu=null;settingsMenu=null;gates=null;reader=null;
   tickets.Clear();returnTo=null;closing=lastClose=null;
  }
  bool IsPassiveView{get{return overlayRequest!=null||achievementTarget!=null;}}
  void CloseCurrentView(){
   if(view==null)return;
   try{if(view.HasExited)return;
    if(IsPassiveView){PassiveWindow.RequestClose(overlayRequest!=null?"Overlay":"Launcher");return;}
    view.CloseMainWindow();
   }catch{}
  }
  bool AllowPassive(int pid){
   if(!PassiveWindow.GameInForeground(pid))return false;
   if(PassiveWindow.ExclusiveFullscreen()){Alert("Tela cheia exclusiva detectada. Use janela sem bordas para abrir o painel sem minimizar o jogo.");return false;}
   return true;
  }
  void EnableConsole(){
   reader=new PadReader();gates=Enumerable.Range(0,8).Select(i=>new ConsoleGate()).ToArray();
   Directory.CreateDirectory(Deck.Files(""));
   foreach(string f in Directory.GetFiles(Deck.Files(""),"view-*.json")){
    Guid token;
    if(Guid.TryParseExact(Path.GetFileNameWithoutExtension(f).Substring(5).Replace("-reply","").Replace("-play","").Replace("-result","").Replace("-cancel",""),"N",out token))
     try{File.Delete(f);}catch{}
   }
   shortcuts=new ShortcutWindow(()=>InvokeLauncher(),()=>InvokeOverlay());
   var menu=tray.ContextMenuStrip;
   menu.Items.Insert(1,openMenu=new ToolStripMenuItem("Abrir Launcher"+(shortcuts.Registered?"     Ctrl+Alt+L":""),AeonAppearance.Glyph("library",AeonAppearance.Mint,19),(s,e)=>OpenView(null,false,null,null)));
   menu.Items.Insert(2,settingsMenu=new ToolStripMenuItem("Configurar controle...",AeonAppearance.Glyph("focus",AeonAppearance.Accent,19),(s,e)=>OpenView(null,true,null,null)));
   Directory.CreateDirectory(OverlayWire.Root);
   foreach(string f in Directory.GetFiles(OverlayWire.Root,"overlay-*.json")){
    string token=Path.GetFileNameWithoutExtension(f).Replace("-reply","");
    if(OverlayWire.Token(token))try{File.Delete(f);}catch{}
   }
   LoadButtons();
   input=new System.Windows.Forms.Timer{Interval=60};
   input.Tick+=(s,e)=>{
    if(stopping)return;
    try{
     if(view!=null){
      if(view.HasExited){EndView();return;}
      if(question==null&&achievementTarget==null&&overlayRequest==null)PollPlay();
      if(!IsPassiveView&&!viewReady&&lastAttempt==0&&watch.Elapsed.TotalSeconds-viewOpened<3){view.Refresh();var h=view.MainWindowHandle;if(h!=IntPtr.Zero){FocusWindow(h);viewReady=true;}}
      input.Interval=100;return;
     }
     long ms=watch.ElapsedMilliseconds;
     reader.Read(ms,false);input.Interval=reader.Connected?44:550;
     int hit=ConsoleGate.None;
     for(int i=0;i<gates.Length;i++)hit=Math.Max(hit,gates[i].Read(reader.Bits[i],shortcutButton,shortcutHold,ms,overlayAvailable));
     if(hit==ConsoleGate.Overlay)InvokeOverlay();
     else if(hit==ConsoleGate.Achievements)InvokeAchievements();
     else if(hit==ConsoleGate.Launcher)InvokeLauncher();
    }catch(Exception err){input.Interval=700;Alert(err.Message);}
   };input.Start();
  }
  void InvokeLauncher(){
   if(stopping||closing!=null)return;
   if(view!=null){BringView();return;}
   if(!launcherAvailable)return;
   IntPtr h=GetForegroundWindow();int pid=WindowPid(h);
   var session=ledger.Current.FirstOrDefault(s=>s.State!="ending"&&s.Pids.Contains(pid));
   Proc p;
   if(session!=null&&procs.TryGetValue(pid,out p)&&p.Born>0&&Win.SameLifetime(p)){
    questionWindow=h;
    var confirm=new ReturnTicket{Id=session.GameId,SessionId=session.Id,Name=session.Name,Pid=pid,Born=p.Born,Exe=p.Path,Rom=p.Emulator!=null};
    confirm.ForcePrompt=lastClose!=null&&lastClose.CanRetry(confirm,watch.Elapsed.TotalSeconds);
    OpenView(confirm,false,session.GameId,null);
   }else OpenView(null,false,null,null);
  }
  void InvokeAchievements(){
   if(stopping||closing!=null||view!=null||!launcherAvailable)return;
   IntPtr h=GetForegroundWindow();int pid=WindowPid(h);
   var session=ledger.Current.FirstOrDefault(s=>s.State!="ending"&&s.Pids.Contains(pid));
   Proc p;
   if(session==null||!procs.TryGetValue(pid,out p)||p.Born<=0||!Win.SameLifetime(p))return;
   var target=new ReturnTicket{Id=session.GameId,SessionId=session.Id,Name=session.Name,Pid=pid,Born=p.Born,Exe=p.Path,Rom=p.Emulator!=null};
   OpenView(null,false,session.GameId,null,target,h);
  }
  void InvokeOverlay(){
   if(stopping||closing!=null||!overlayAvailable)return;
   if(view!=null){if(IsPassiveView)CloseCurrentView();else BringView();return;}
   IntPtr h=GetForegroundWindow();int pid=WindowPid(h);
   var session=ledger.Current.FirstOrDefault(a=>a.State!="ending"&&a.Pids.Contains(pid));
   Proc p;
   if(session==null||!procs.TryGetValue(pid,out p)||p.Born<=0||!Win.SameLifetime(p))return;
   var target=new ReturnTicket{Id=session.GameId,SessionId=session.Id,Name=session.Name,Pid=pid,Born=p.Born,Exe=p.Path,Rom=p.Emulator!=null};
   StartOverlay(target,h);
  }
  bool StartOverlay(ReturnTicket target,IntPtr origin){
   if(stopping||input==null||view!=null||closing!=null)return false;
   Proc p;
   if(!StillPlaying(target,out p)||!AllowPassive(target.Pid))return false;
   origin=GameWindow(target.Pid,origin);if(origin==IntPtr.Zero)return false;
   try{
    using(var guard=new Mutex(false,overlayLock)){
     bool held=false;
     try{
      try{held=guard.WaitOne(0);}catch(AbandonedMutexException){held=true;}
      if(!held||!OverlayInstall.Matches(overlayRoot))return false;
      var session=ledger.Current.FirstOrDefault(x=>x.Id==target.SessionId&&x.State!="ending");
      if(session==null)return false;
      target.ForcePrompt=lastClose!=null&&lastClose.CanRetry(target,watch.Elapsed.TotalSeconds);
      var request=new OverlayRequest{TargetPid=target.Pid,TargetBorn=target.Born,TargetWindow=origin.ToInt64(),
       SessionId=target.SessionId,GameId=target.Id,Name=target.Name,Source=session.Source,SampleUtc=Store.Now,
       Running=session.RunningSeconds,Foreground=session.ForegroundSeconds,Active=session.EstimatedActiveSeconds,
       Achievements=Deck.SteamId(new Game{Id=target.Id})!=null&&LauncherInstall.Matches(launcherRoot)&&LauncherInstall.SupportsAchievements(launcherRoot),
       ForcePrompt=target.ForcePrompt,Emulator=target.Rom,ReturnLauncher=LauncherInstall.Matches(launcherRoot)};
      using(var self=Process.GetCurrentProcess()){request.Parent=self.Id;request.ParentBorn=self.StartTime.ToFileTimeUtc();}
      if(!request.Valid)return false;
      channel="overlay-"+Guid.NewGuid().ToString("N");Directory.CreateDirectory(OverlayWire.Root);
      Store.Atomic(OverlayWire.FileFor(channel,""),request);
      overlayRequest=request;overlayTarget=target;overlayWindow=origin;viewReady=false;viewOpened=watch.Elapsed.TotalSeconds;lastAttempt=0;
      string exe=Path.Combine(overlayRoot,"AEONOverlay.exe");
      view=Process.Start(new ProcessStartInfo(exe,channel){UseShellExecute=false,WorkingDirectory=overlayRoot});
      if(view==null)throw new IOException("O Overlay não iniciou.");
      input.Interval=55;return true;
     }finally{if(held)guard.ReleaseMutex();}
    }
   }catch(Exception ex){RemoveViewFiles();overlayRequest=null;overlayTarget=null;overlayWindow=IntPtr.Zero;Alert("Falha ao abrir o Overlay: "+ex.Message);return false;}
  }
  void BringView(){
   if(IsPassiveView)return;
   try{if(!view.HasExited){view.Refresh();FocusWindow(view.MainWindowHandle);}}catch{}
  }
  void OpenView(ReturnTicket confirm,bool options,string selected,string message,ReturnTicket achievements=null,IntPtr origin=default(IntPtr),bool backToOverlay=false){
   if(input==null||stopping)return;
   try{
    using(var guard=new Mutex(false,launcherLock)){
     bool owned=false;
     try{
      try{owned=guard.WaitOne(0);}catch(AbandonedMutexException){owned=true;}
      if(!owned){if(confirm==null&&achievements==null)requested=true;else Alert("O Launcher está sendo atualizado.");return;}
      if(!LauncherInstall.Matches(launcherRoot)){checkLauncher=-1;return;}
      if(achievements!=null&&!LauncherInstall.SupportsAchievements(launcherRoot)){Alert("Atualize o AEON Launcher para 0.2.10 para abrir conquistas sem minimizar o jogo.");return;}
      if(achievements!=null&&!AllowPassive(achievements.Pid))return;
      StartView(confirm,options,selected,message,achievements,origin,backToOverlay);
     }finally{if(owned)guard.ReleaseMutex();}
    }
   }catch(Exception ex){Alert(ex.Message);}
  }
  void StartView(ReturnTicket confirm,bool options,string selected,string message,ReturnTicket achievements,IntPtr origin,bool backToOverlay){
   if(stopping)return;
   if(view!=null){BringView();return;}
   if(!appTrackingReady||(achievements==null&&!options&&confirm==null&&lastLibrary>=0&&library.Count==0&&scanBusy!=0&&watch.Elapsed.TotalSeconds<6)){if(achievements==null)requested=true;return;}
   try{
    viewReady=false;lastAttempt=0;viewOpened=watch.Elapsed.TotalSeconds;
    question=confirm;achievementTarget=achievements;achievementWindow=origin;achievementFromOverlay=backToOverlay;channel="view-"+Guid.NewGuid().ToString("N");
    int owner;using(var self=Process.GetCurrentProcess())owner=self.Id;
    var request=new ViewRequest{Protocol=1,LiveLaunch=true,ForcePrompt=confirm!=null&&confirm.ForcePrompt,Parent=owner,Selected=selected,Question=confirm==null?null:confirm.Name,Emulator=confirm!=null&&confirm.Rom,Settings=options,Notice=message};
    if(achievements!=null){
     request.AchievementsOnly=true;request.BackToOverlay=backToOverlay;request.LiveLaunch=false;request.TargetPid=achievements.Pid;request.TargetBorn=achievements.Born;request.TargetWindow=origin.ToInt64();
     request.Games.Add(new Game{Id=achievements.Id,Name=achievements.Name,Exe=achievements.Exe});
    }else if(confirm==null){
     request.Games=Deck.Merge(library,config.Games,new DeckSettings());request.Active=ledger.Current;
    }
    Store.Atomic(Deck.Files(channel+".json"),request);
    var exe=Path.Combine(launcherRoot,"AEONLauncher.exe");
    view=Process.Start(new ProcessStartInfo(exe,channel){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(exe)});
    input.Interval=55;
   }catch(Exception e){RemoveViewFiles();question=null;achievementTarget=null;achievementWindow=IntPtr.Zero;Alert("Falha ao abrir o Launcher. "+e.Message);}
  }
  void RemoveViewFiles(){
   if(channel==null)return;
   waiting=null;resultPending=null;
   if(OverlayWire.Token(channel)){
    foreach(string suffix in new[]{"","-reply"})try{string f=OverlayWire.FileFor(channel,suffix);File.Delete(f);File.Delete(f+".tmp");}catch{}
    channel=null;return;
   }
   foreach(string suffix in new[]{".json","-reply.json","-play.json","-result.json","-cancel.json"}){
    try{File.Delete(Deck.Files(channel+suffix));File.Delete(Deck.Files(channel+suffix+".tmp"));}catch{}
   }
   channel=null;
  }
  void EndOverlay(){
   var req=overlayRequest;var target=overlayTarget;var origin=overlayWindow;
   OverlayReply reply=null;
   try{if(view.ExitCode==0)reply=Store.Read<OverlayReply>(OverlayWire.FileFor(channel,"-reply"),null);}catch{}
   finally{view.Dispose();view=null;RemoveViewFiles();overlayRequest=null;overlayTarget=null;overlayWindow=IntPtr.Zero;LoadButtons();}
   Proc p;
   if(stopping||reply==null||!reply.Matches(req)||!StillPlaying(target,out p)||!PassiveWindow.GameInForeground(target.Pid))return;
   if(reply.Action=="achievements"){
    OpenView(null,false,target.Id,null,target,origin,true);
   }else if(reply.Action=="exit"){
    questionWindow=origin;HandleExit(target,new ViewReply{Protocol=1,Confirm=true,Force=reply.Force});
   } // Resume requires no focus restoration: the game stayed foreground.
  }
  void EndView(){
   if(overlayRequest!=null){EndOverlay();return;}
   bool backToOverlay=achievementFromOverlay;achievementFromOverlay=false;
   var target=question;question=null;var overlay=achievementTarget;achievementTarget=null;var origin=achievementWindow;achievementWindow=IntPtr.Zero;
   ViewReply reply=null;
   try{if(view.ExitCode==0)reply=Store.Read<ViewReply>(Deck.Files(channel+"-reply.json"),null);}
   catch(Exception e){Alert(e.Message);}
   finally{view.Dispose();view=null;RemoveViewFiles();LoadButtons();}
   if(stopping)return;
   // Read-only channel: never honor play, force or confirmation from this view.
   if(overlay!=null){
    Proc p;
    if(reply!=null&&reply.Protocol==1&&!reply.Confirm&&!reply.Force&&String.IsNullOrEmpty(reply.Play)&&StillPlaying(overlay,out p)){
     if(backToOverlay&&reply.ReopenOverlay&&PassiveWindow.GameInForeground(overlay.Pid))StartOverlay(overlay,origin);
    }
    return;
   }
   if(reply!=null&&reply.Protocol!=1){Alert("Atualize o Launcher para uma versão compatível.");return;}
   if(target!=null){
    HandleExit(target,reply);return;
   }
   if(reply==null||String.IsNullOrWhiteSpace(reply.Play))return;
   try{Play(reply.Play);}catch(Exception ex){OpenView(null,false,reply.Play,ex.Message);}
  }
  bool StillPlaying(ReturnTicket target,out Proc p){
   var session=ledger.Current.FirstOrDefault(s=>s.State!="ending"&&s.Pids.Contains(target.Pid)&&Identify.Same(s.GameId,target.Id));
   return procs.TryGetValue(target.Pid,out p)&&target.CanClose(p.Pid,p.Born,session==null?null:session.Id)
    &&Identify.Same(target.Exe,p.Path)&&Win.SameLifetime(p);
  }
  void HandleExit(ReturnTicket target,ViewReply reply){
   Proc p;
   if(!StillPlaying(target,out p)){
    if(reply!=null&&reply.Confirm)Alert("A sessão mudou. Nenhum jogo foi fechado.");return;
   }
   var h=GameWindow(p.Pid,questionWindow);
   if(reply==null||!reply.Confirm){lastClose=null;FocusWindow(h);return;}
   if(target.ForcePrompt){
    if(!reply.Force||lastClose==null||!lastClose.CanRetry(target,watch.Elapsed.TotalSeconds)){
     Alert("Confirmação expirada. Use o atalho novamente.");return;
    }
    lastClose=null;
    try{
     // Pin the process before rechecking birth time. Never terminate a process tree.
     using(var game=Process.GetProcessById(p.Pid)){
      IntPtr handle=game.Handle;
      if(game.HasExited||game.StartTime.ToFileTimeUtc()!=target.Born||!StillPlaying(target,out p))return;
      game.Kill();
     }
     WatchExit(target,p);rescan=true;
    }catch{Alert("O Windows bloqueou o encerramento. Saia pelo menu do jogo.");}
    return;
   }
   if(reply.Force)return;
   FocusWindow(h);
   // Fullscreen games can recreate their window when focus is restored.
   closing=target;closeAt=watch.Elapsed.TotalSeconds+0.25;
  }
  void WatchExit(ReturnTicket target,Proc p){
   if(!tickets.Any(t=>t.SessionId==target.SessionId||(t.SessionId==null&&Identify.Same(t.Id,target.Id)&&t.Matches(p)))){
    target.Seen=true;target.ConfirmedExit=true;target.Created=watch.Elapsed.TotalSeconds;tickets.Add(target);
   }
  }
  void RequestClose(double now){
   var target=closing;closing=null;Proc p;
   if(!StillPlaying(target,out p)){
    if(!ledger.Current.Any(s=>s.Id==target.SessionId&&s.State!="ending"))returnTo=target.Id;
    return;
   }
   var h=GameWindow(target.Pid,questionWindow);
   target.Created=now;lastClose=target;
   WatchExit(target,p);
   if(h==IntPtr.Zero||WindowPid(h)!=target.Pid||!IsWindowEnabled(h)||!PostMessage(h,0x10,IntPtr.Zero,IntPtr.Zero)){
    Alert("Não consegui fechar a janela. Confira o jogo ou repita o atalho após 4 segundos.");return;
   }
  }
  void PollPlay(){
   if(resultPending!=null){
    Store.Atomic(Deck.Files(channel+"-result.json"),resultPending);resultPending=null;
   }
   if(waiting!=null){
    if(waiting.Ticket==null)return;
    string cancel=Deck.Files(channel+"-cancel.json");
    if(File.Exists(cancel)){
     var msg=Store.Read<PlayMessage>(cancel,null);File.Delete(cancel);
     if(waiting.Request.Matches(msg))CompletePlay("Espera cancelada. O jogo ainda pode abrir.");
    }
    return;
   }
   string path=Deck.Files(channel+"-play.json");
   if(!File.Exists(path))return;
   var request=Store.Read<PlayMessage>(path,null);File.Delete(path);
   if(request==null||request.Attempt<=lastAttempt||String.IsNullOrWhiteSpace(request.GameId))return;
   lastAttempt=request.Attempt;
   waiting=new WindowWait{Request=request,Started=watch.Elapsed.TotalSeconds};
   var currentWait=waiting;
   try{currentWait.Ticket=Play(request.GameId);}
   catch(Exception e){if(currentWait==waiting)CompletePlay(e.Message);}
  }
  void CompletePlay(string error){
   var req=waiting.Request;
   resultPending=new PlayMessage{Attempt=req.Attempt,GameId=req.GameId,Ready=error==null,Error=error};
   waiting=null;
  }
  void ObserveLaunch(double now){
   var t=waiting.Ticket;
   var active=ledger.Current.FirstOrDefault(a=>a.State!="ending"&&Identify.Same(a.GameId,t.Id));
   if(active!=null){
    var front=GetForegroundWindow();
    foreach(int pid in active.Pids.OrderByDescending(x=>x==foregroundPid)){
     Proc p;
     if(!procs.TryGetValue(pid,out p)||!t.Matches(p)||Identify.Helper(p.Path)||!Win.SameLifetime(p))continue;
     var h=GameWindow(pid,front);
     if(!VisibleGame(h))continue;
     if(waiting.Observe(now,pid,p.Born,h.ToInt64())){
      t.Attach(p);t.SessionId=active.Id;
      if(view!=null&&WindowPid(front)==view.Id)FocusWindow(h);
      CompletePlay(null);
     }
     return;
    }
   }
   waiting.Observe(now,0,0,0);
  }
  ReturnTicket Play(string id){return PlayWithVault(id);}
  ReturnTicket PlayCore(string id){
   var settings=DeckSettings.Read();var l=settings.Get(id);
   var g=Deck.Merge(library,config.Games,settings).FirstOrDefault(x=>Identify.Same(x.Id,id));
   if(Catalog.ValidId(id)&&(g==null||(String.IsNullOrEmpty(g.Exe)&&!Directory.Exists(g.Root)))){
    var entry=Catalog.Read().Find(id);
    if(entry!=null&&(entry.Owned||entry.EverInstalled||entry.Installed)){
     g=LibraryScan.SteamOnly().FirstOrDefault(x=>Identify.Same(x.Id,id));
     if(g==null){
      Process.Start(new ProcessStartInfo("steam://install/"+id.Substring(6)){UseShellExecute=true});
      throw new IOException("Pedido de instalação enviado à Steam. Confirme na janela da Steam.");
     }
     if(!library.Any(x=>Identify.Same(x.Id,id))){library.Add(g);Reindex();}
    }
   }
   if(g==null)throw new IOException("Esse jogo não está mais na biblioteca.");
   var existing=ledger.Current.FirstOrDefault(s=>s.State!="ending"&&Identify.Same(s.GameId,id));
   if(existing!=null){
    foreach(int pid in existing.Pids)try{
     Proc known;if(!procs.TryGetValue(pid,out known)||!Win.SameLifetime(known))continue;
     var h=GameWindow(pid,IntPtr.Zero);
     if(h!=IntPtr.Zero){
      FocusWindow(h);
      return new ReturnTicket{Id=id,SessionId=existing.Id,Pid=pid,Born=known.Born,Exe=known.Path,ConfirmedExit=true};
     }
    }catch{}
    throw new IOException("O jogo já está aberto. Volte à janela dele.");
   }
   if(tickets.Any(t=>Identify.Same(t.Id,id)))throw new IOException("Este jogo já está iniciando.");
   if(!String.IsNullOrEmpty(g.Exe)&&ignored.Contains(g.Exe))throw new IOException("Este executável está na lista de exclusão do Tracker.");
   var start=Deck.Start(g,l);
   var ticket=new ReturnTicket{Id=g.Id,Name=g.Name,Root=g.Root,Exe=g.Exe,Created=watch.Elapsed.TotalSeconds,Rom=l.Rom!=null};
   foreach(var p in procs.Values)if(ticket.Matches(p))ticket.Before.Add(p.Born);
   using(var child=Process.Start(start)){
    if(!start.UseShellExecute&&child!=null){
     ticket.Pid=child.Id;
     try{ticket.Born=child.StartTime.ToFileTimeUtc();ticket.Seen=true;}catch{}
    }
   }
   tickets.Add(ticket);rescan=true;return ticket;
  }
  bool PendingWindow(ReturnTicket ticket,Proc p){
   // A Steam game may open behind the library without ever becoming foreground.
   return waiting!=null&&waiting.Ticket==ticket&&VisibleGame(GameWindow(p.Pid,IntPtr.Zero));
  }
  Game LaunchedGame(Proc p){
   if(tickets.Count==0)return null;
   foreach(var t in tickets)if(!t.ConfirmedExit&&t.Matches(p)&&(t.Rom||Identify.Same(t.Exe,p.Path)||(t.Pid==p.Pid&&t.Born==p.Born)||(!Identify.Helper(p.Path)&&(p.Pid==foregroundPid||PendingWindow(t,p))))){
    if(t.Pid<=4||t.Born==0||(!t.Rom&&t.Pid!=p.Pid&&p.Pid==foregroundPid))t.Attach(p);
    return new Game{Id=t.Id,Name=t.Name,Exe=p.Path,Root=t.Root,Source=t.Rom?"launcher-rom":"launcher",Confidence=t.Rom?"manual-rom":"launcher"};
   }
   return null;
  }
  void UpdateConsole(double now){
   bool signal=openRequest.WaitOne(0);
   if(registration.WaitOne(0)||signal||now>=checkLauncher)RefreshConsole(now);
   if(input==null){
    if(initial||signal)Alert("Instale o AEON Launcher separado para usar a biblioteca.");
    initial=requested=false;return;
   }
   if(signal)requested=true;
   if(!appTrackingReady)return;
   if((achievementTarget!=null||overlayTarget!=null)&&view!=null){
    Proc target;
    if(!StillPlaying(achievementTarget??overlayTarget,out target)||!PassiveWindow.GameInForeground((achievementTarget??overlayTarget).Pid))CloseCurrentView();
   }
   if(closing!=null&&now>=closeAt)RequestClose(now);
   if(waiting!=null&&waiting.Ticket!=null){
    if(waiting.Expired(now)){
     if(!waiting.Ticket.Seen)tickets.Remove(waiting.Ticket);
     CompletePlay("A janela do jogo não apareceu em 2 minutos. Confira a loja ou o executável.");
    }
    else ObserveLaunch(now);
   }
   if(tickets.Count>0){
    var live=ledger.Current;
    for(int j=tickets.Count-1;j>=0;j--){
     var t=tickets[j];
     var s=live.FirstOrDefault(a=>a.State!="ending"&&(t.SessionId==null?Identify.Same(a.GameId,t.Id):a.Id==t.SessionId)
      &&a.Pids.Any(pid=>procs.ContainsKey(pid)&&t.Matches(procs[pid])));
     if(s!=null&&(waiting==null||waiting.Ticket!=t))t.SessionId=s.Id;
     Proc tracked;
     bool alive=t.Pid>4&&procs.TryGetValue(t.Pid,out tracked)&&t.Matches(tracked);
     if(!alive&&t.SessionId==null)alive=procs.Values.Any(t.Matches);
     string result=t.Advance(now,alive,s!=null);
     if(result=="return"||result=="timeout"){
      tickets.RemoveAt(j);
      if(waiting!=null&&waiting.Ticket==t){
       CompletePlay("O jogo fechou antes de mostrar a janela. Confira o executável ou a loja.");continue;
      }
      returnTo=t.Id;
      if(result=="timeout")Alert("Não consegui confirmar a abertura de "+t.Name+".");
     }
    }
   }
   if(initial||requested){initial=requested=false;if(launcherAvailable)OpenView(null,false,null,null);}
   if(returnTo!=null&&view!=null&&question==null&&achievementTarget==null&&overlayTarget==null)returnTo=null;
   if(returnTo!=null&&view==null&&!ledger.Current.Any(x=>x.State!="ending"&&x.Pids.Contains(foregroundPid))){
    var selected=returnTo;returnTo=null;if(launcherAvailable)OpenView(null,false,selected,null);
   }
  }
  void StopConsole(){
   DetachConsole();
   if(openRequest!=null)openRequest.Dispose();
   if(registration!=null)registration.Dispose();
   if(view!=null){CloseCurrentView();view.Dispose();view=null;}
   RemoveViewFiles();
  }
 }
}

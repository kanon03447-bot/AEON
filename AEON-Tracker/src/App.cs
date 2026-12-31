using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Aeon {
 static class Program {
  [STAThread] static void Main(string[] args) {
   if(args.Contains("--self-test")){Environment.Exit(SelfTest.Run());return;}
   string user=System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
   string key="Local\\AEONTracker_"+user;
   bool first;using(var mutex=new Mutex(true,key,out first)){
    if(!first){if(args.Contains("--launcher"))TrackerApp.Signal();else if(!args.Contains("--quiet"))MessageBox.Show("AEON Tracker ja esta em execucao na bandeja.");return;}
    Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
    try{using(var ctx=new TrackerApp(args.Contains("--launcher")))Application.Run(ctx);}
    catch(Exception e){MessageBox.Show("AEON Tracker: "+e.Message,"Falha",MessageBoxButtons.OK,MessageBoxIcon.Error);}
   }
  }
 }
 sealed partial class TrackerApp:ApplicationContext {
  readonly string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AEON","Tracker");
  string ConfigPath {get{return Path.Combine(folder,"config.json");}}
  string StatePath {get{return Path.Combine(folder,"state.json");}}
  string EventsPath {get{return Path.Combine(folder,"events.jsonl");}}
  string SessionsPath {get{return Path.Combine(folder,"sessions.jsonl");}}
  Config config;List<Game> library=new List<Game>();
  readonly Dictionary<string,Game> exact=new Dictionary<string,Game>(StringComparer.OrdinalIgnoreCase);
  readonly HashSet<string> ignored=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  List<Game> roots=new List<Game>();
  bool foregroundDirty=true;
  int foregroundPid;
  DateTime? pickFocusedAt;
  void Reindex(){
   exact.Clear();ignored.Clear();
   foreach(var g in library)if(!String.IsNullOrEmpty(g.Exe))exact[g.Exe]=g;
   foreach(var g in config.Games)if(!String.IsNullOrEmpty(g.Exe))exact[g.Exe]=g;
   foreach(string path in config.Ignored)if(!String.IsNullOrEmpty(path))ignored.Add(path);
   roots=library.Where(g=>!String.IsNullOrEmpty(g.Root)).OrderByDescending(g=>g.Root.Length).ToList();
  }
  Dictionary<int,Proc> procs=new Dictionary<int,Proc>();
  readonly ConcurrentQueue<List<Game>> libraries=new ConcurrentQueue<List<Game>>();
  readonly ConcurrentQueue<Tuple<Proc,Game>> romResults=new ConcurrentQueue<Tuple<Proc,Game>>();
  readonly ConcurrentQueue<RetroResult> retroResults=new ConcurrentQueue<RetroResult>();
  readonly Dictionary<int,Tuple<string,DateTime>> candidates=new Dictionary<int,Tuple<string,DateTime>>();
  readonly Dictionary<int,Tuple<long,Game>> manualRoms=new Dictionary<int,Tuple<long,Game>>();
  readonly Queue<Tuple<string,object>> pending=new Queue<Tuple<string,object>>();
  readonly Ledger ledger=new Ledger();
  readonly ApplicationLedger applications=new ApplicationLedger();
  readonly ModuleCoordinator modules=new ModuleCoordinator();
  double lastModuleTick=-100;
  readonly Stopwatch watch=Stopwatch.StartNew();
  System.Windows.Forms.Timer timer;
  ProcessEvents processEvents;
  EventWaitHandle updateStop;
  Win.Winevent hookCb;IntPtr hook;
  NotifyIcon tray;Icon trayIcon;ToolStripMenuItem statusItem,startupItem;
  double lastTick,lastScan=-100,lastSave=-100,lastLibrary=-100,lastRetro=-100;
  int scanBusy,retroBusy;bool rescan=true,stopping,storageWarning,appTrackingReady;
  int retroPid;long retroBorn;Game retroGame;bool retroPaused;double retroSeen=-100;
  int previousFocus;
  string Monitor{get{return processEvents!=null&&processEvents.Available?"WMI + reconciliacao":"Toolhelp (fallback)";}}
  public TrackerApp(bool autoOpen){
   Directory.CreateDirectory(folder);
   config=Store.Read(ConfigPath,new Config());
   if(config==null)throw new InvalidDataException("config.json invalido");
   if(config.Games==null)config.Games=new List<Game>();
   if(config.Ignored==null)config.Ignored=new List<string>();
   config.Games=config.Games.Where(g=>g!=null&&!String.IsNullOrEmpty(g.Id)&&!String.IsNullOrEmpty(g.Exe)).ToList();
   if(config.RetroArchPort<1||config.RetroArchPort>65535)config.RetroArchPort=55355;
   if(config.IdleSeconds<30)config.IdleSeconds=300;
   if(!File.Exists(ConfigPath))Store.Atomic(ConfigPath,config);
   Reindex();
   Recover();
   ledger.OnEvent=(type,s,reason)=>QueueEvent(type,s,reason);
   ledger.OnClosed=s=>{pending.Enqueue(Tuple.Create(SessionsPath,(object)s));VaultClosed(s);};
   applications.OnEvent=(type,a,reason)=>pending.Enqueue(Tuple.Create(EventsPath,(object)new EventRow{Event=type,Utc=Store.Now,ApplicationId=a.Id,ApplicationName=a.Name,State=type=="application.closed"?"closed":a.Focused?"foreground":"background",Reason=reason}));
   processEvents=new ProcessEvents();
   hookCb=(h,e,w,o,c,t,m)=>{foregroundDirty=true;};
   hook=Win.SetWinEventHook(3,3,IntPtr.Zero,hookCb,0,0,0); // foreground, out-of-context
   try{updateStop=new EventWaitHandle(false,EventResetMode.AutoReset,"Local\\AEONTrackerStop_"+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value);}catch{}
   CreateTray();QueueEvent("tracker.started",null,Monitor);
   RefreshLibrary();SaveState();
   timer=new System.Windows.Forms.Timer{Interval=500};timer.Tick+=(s,e)=>TickSafe();timer.Start();
   StartConsole(autoOpen);Application.ApplicationExit+=OnApplicationExit;
  }
  void Recover(){
   if(!File.Exists(StatePath))return;
   Snapshot old;
   try{old=Store.Read<Snapshot>(StatePath,null);}catch{return;}
   if(old==null||old.Games==null||old.Games.Count==0)return;
   var ids=new HashSet<string>();
   if(File.Exists(SessionsPath))foreach(var line in File.ReadLines(SessionsPath))try{var s=Store.Parse<Session>(line);if(s!=null)ids.Add(s.Id);}catch{}
   foreach(var s in old.Games)if(s!=null&&!String.IsNullOrEmpty(s.Id)&&!ids.Contains(s.Id)){
    s.State="closed";s.EndedUtc=s.LastSeenUtc;s.Reason="tracker_interrupted";
    Store.Append(SessionsPath,s);
    Store.Append(EventsPath,new EventRow{Event="game.closed",Utc=Store.Now,SessionId=s.Id,GameId=s.GameId,Name=s.Name,State=s.State,Reason=s.Reason,Source=s.Source,Confidence=s.Confidence});
   }
  }
  void QueueEvent(string type,Session s,string reason){
   pending.Enqueue(Tuple.Create(EventsPath,(object)new EventRow{Event=type,Utc=Store.Now,SessionId=s==null?null:s.Id,GameId=s==null?null:s.GameId,Name=s==null?null:s.Name,State=s==null?null:s.State,Reason=reason,Source=s==null?null:s.Source,Confidence=s==null?null:s.Confidence}));
  }
  void SaveState(){
   // Persist journal first; recovery deduplicates closed sessions by their stable session id.
   while(pending.Count>0){var p=pending.Peek();Store.Append(p.Item1,p.Item2);pending.Dequeue();}
   Store.Atomic(StatePath,new Snapshot{TrackerOnline=!stopping,UpdatedUtc=Store.Now,Monitor=Monitor,Games=ledger.Current,ApplicationsReady=appTrackingReady&&!stopping,Applications=applications.Current});
   lastSave=watch.Elapsed.TotalSeconds;storageWarning=false;
  }
  void CreateTray(){
   trayIcon=AeonAppearance.AppIcon();
   tray=new NotifyIcon{Icon=trayIcon,Text="AEON Tracker",Visible=true};
   var menu=new ContextMenuStrip();
   statusItem=new ToolStripMenuItem("Inicializando..."){Enabled=false};menu.Items.Add(statusItem);
   menu.Items.Add("Abrir painel em tempo real",null,(s,e)=>ShowStatus());
   menu.Items.Add("Cadastrar executavel de jogo...",null,(s,e)=>Register());
   menu.Items.Add("Cadastrar jogo em foco (5 segundos)",null,(s,e)=>{pickFocusedAt=DateTime.UtcNow.AddSeconds(5);tray.ShowBalloonTip(2500,"AEON Tracker","Volte para a janela do jogo em 5 segundos.",ToolTipIcon.Info);});
   menu.Items.Add("Ignorar executavel...",null,(s,e)=>Ignore());
   menu.Items.Add("Identificar ROM atual manualmente...",null,(s,e)=>ManualRom());
   menu.Items.Add("Encerrar identificacao manual / ROM por argumentos",null,(s,e)=>StopRom());
   menu.Items.Add(new ToolStripSeparator());
   menu.Items.Add("Atualizar biblioteca instalada",null,(s,e)=>{RefreshLibrary();rescan=true;});
   menu.Items.Add("Exportar historico CSV...",null,(s,e)=>ExportHistory());
   menu.Items.Add("Abrir pasta de dados",null,(s,e)=>Process.Start("explorer.exe","\""+folder+"\""));
   startupItem=new ToolStripMenuItem("Iniciar com o Windows"){Checked=StartupEnabled()};startupItem.Click+=(s,e)=>ToggleStartup();menu.Items.Add(startupItem);
   menu.Items.Add(new ToolStripSeparator());
   menu.Items.Add("Sair",null,(s,e)=>ExitThread());
   string[] glyphs={"play","monitor","plus","focus","ignore","disc","stop",null,"refresh","export","folder","power",null,"close"};
   for(int i=0;i<menu.Items.Count&&i<glyphs.Length;i++){
    if(glyphs[i]!=null)menu.Items[i].Image=AeonAppearance.Glyph(glyphs[i],i==0?AeonAppearance.Mint:AeonAppearance.Accent,19);
   }
   menu.Items.Insert(menu.Items.Count-2,new ToolStripMenuItem("Modulos AEON...",null,(s,e)=>MessageBox.Show(ModuleStatus(),"AEON | Modulos")));
   AeonAppearance.StyleMenu(menu);
   tray.ContextMenuStrip=menu;tray.DoubleClick+=(s,e)=>ShowStatus();
  }
  bool StartupEnabled(){try{using(var k=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))return k!=null&&k.GetValue("AEONTracker")!=null;}catch{return false;}}
  void ToggleStartup(){try{using(var k=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")){
   if(StartupEnabled())k.DeleteValue("AEONTracker",false);else k.SetValue("AEONTracker","\""+Application.ExecutablePath+"\"");
   }startupItem.Checked=StartupEnabled();}catch(Exception e){MessageBox.Show(e.Message);}}
  void ShowStatus(){
   string monitor=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"AEONMonitor.exe");
   if(!File.Exists(monitor)){MessageBox.Show("Painel nao encontrado. Execute Compilar.cmd na pasta do AEON.");return;}
   try{Process.Start(monitor);}catch(Exception e){MessageBox.Show("Nao foi possivel abrir o painel: "+e.Message);}
  }
  string Pick(string filter){using(var d=new OpenFileDialog{Filter=filter,CheckFileExists=true,Multiselect=false})return d.ShowDialog()==DialogResult.OK?Identify.Normal(d.FileName):null;}
  string Prompt(string title,string initial){
   using(var f=new Form{Text=title,ClientSize=new Size(420,142),StartPosition=FormStartPosition.CenterScreen,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=AeonAppearance.Background,ForeColor=AeonAppearance.Foreground,Font=new Font("Segoe UI",10),Icon=trayIcon}){
    f.HandleCreated+=(s,e)=>AeonAppearance.DarkChrome(f.Handle);
    var label=new Label{Left=16,Top=14,Width=388,Height=22,Text=title,ForeColor=AeonAppearance.Muted};
    var t=new TextBox{Left=16,Top=40,Width=388,Text=initial,BackColor=AeonAppearance.Surface,ForeColor=AeonAppearance.Foreground,BorderStyle=BorderStyle.FixedSingle};
    var b=new Button{Left=302,Top=84,Width=102,Height=36,Text="Salvar",DialogResult=DialogResult.OK,FlatStyle=FlatStyle.Flat,BackColor=AeonAppearance.Accent,ForeColor=AeonAppearance.Background};
    b.FlatAppearance.BorderColor=AeonAppearance.Accent;
    var cancel=new Button{Left=194,Top=84,Width=96,Height=36,Text="Cancelar",DialogResult=DialogResult.Cancel,FlatStyle=FlatStyle.Flat,BackColor=AeonAppearance.Surface,ForeColor=AeonAppearance.Foreground};
    cancel.FlatAppearance.BorderColor=AeonAppearance.Border;
    f.Controls.Add(label);f.Controls.Add(t);f.Controls.Add(b);f.Controls.Add(cancel);f.AcceptButton=b;f.CancelButton=cancel;
    return f.ShowDialog()==DialogResult.OK?t.Text.Trim():null;
   }
  }
  void Register(){
   string exe=Pick("Executaveis (*.exe)|*.exe");if(exe!=null)RegisterPath(exe);
  }
  void RegisterPath(string exe){
   if(String.IsNullOrEmpty(exe))return;
   if(Identify.OperaBrowser(exe)!=null){MessageBox.Show("O Opera ja e monitorado separadamente, como aplicativo.");return;}
   if(Identify.Emulator(exe)!=null){MessageBox.Show("Emuladores precisam identificar a ROM, nao o executavel. Use o menu de ROM.");return;}
   string name=Prompt("Nome do jogo",Identify.FileName(exe));if(String.IsNullOrWhiteSpace(name))return;
   var old=config.Games.FirstOrDefault(g=>Identify.Same(g.Exe,exe));var owner=LibraryOwner(exe);
   string id=old!=null?old.Id:owner!=null?owner.Id:"manual:"+exe.ToLowerInvariant();
   config.Games.RemoveAll(g=>Identify.Same(g.Exe,exe));config.Ignored.RemoveAll(g=>Identify.Same(g,exe));
   config.Games.Add(new Game{Id=id,Name=name,Exe=exe,Source="manual",Confidence="manual"});SaveConfig();rescan=true;
  }
  void Ignore(){
   string exe=Pick("Executaveis (*.exe)|*.exe");if(exe==null)return;
   config.Games.RemoveAll(g=>Identify.Same(g.Exe,exe));if(!config.Ignored.Any(x=>Identify.Same(x,exe)))config.Ignored.Add(exe);
   SaveConfig();rescan=true;
  }
  void ManualRom(){
   var emus=procs.Values.Where(p=>p.Emulator!=null&&p.Born!=0).ToList();
   if(emus.Count==0){MessageBox.Show("Abra o emulador primeiro.");return;}
   if(emus.Count!=1){MessageBox.Show("Ha mais de um emulador aberto. Feche os outros para identificar a ROM manualmente.");return;}
   string rom=Pick("Arquivos de jogo (*.*)|*.*");if(rom==null)return;
   var selectedEmulator=emus[0];string name=Prompt("Nome do jogo emulado",Identify.FileName(rom));if(String.IsNullOrWhiteSpace(name))return;
   var g=Identify.Rom(selectedEmulator.Emulator,rom,"manual-rom");g.Name=name;
   manualRoms[selectedEmulator.Pid]=Tuple.Create(selectedEmulator.Born,g);rescan=true;
  }
  void StopRom(){manualRoms.Clear();foreach(var p in procs.Values.Where(p=>p.Emulator!=null)){p.Rom=null;p.RomPending=true;}rescan=true;}
  void SaveConfig(){Reindex();Store.Atomic(ConfigPath,config);}
  static string Csv(string value){
   value=value??"";
   // Avoid interpreting file names or titles as spreadsheet formulae.
   if(value.Length>0&&"=+-@".IndexOf(value[0])>=0)value="'"+value;
   return "\""+value.Replace("\"","\"\"")+"\"";
  }
  void ExportHistory(){
   using(var d=new SaveFileDialog{Filter="CSV (*.csv)|*.csv",FileName="AEON-sessoes.csv",OverwritePrompt=true}){
    if(d.ShowDialog()!=DialogResult.OK)return;
    try{
     var rows=new List<Session>();var ids=new HashSet<string>();
     if(File.Exists(SessionsPath))foreach(string l in File.ReadLines(SessionsPath))try{
      var entry=Store.Parse<Session>(l);if(entry!=null&&ids.Add(entry.Id))rows.Add(entry);
     }catch{}
     foreach(var current in ledger.Current)if(ids.Add(current.Id))rows.Add(current);
     using(var w=new StreamWriter(d.FileName,false,new UTF8Encoding(true))){
      w.WriteLine("jogo;id;inicio_utc;fim_utc;estado;segundos_aberto;segundos_foco;segundos_atividade_estimada;origem;confianca;motivo");
      foreach(var a in rows)w.WriteLine(String.Join(";",new[]{Csv(a.Name),Csv(a.GameId),Csv(a.StartedUtc),Csv(a.EndedUtc),Csv(a.State),a.RunningSeconds.ToString("F2",CultureInfo.InvariantCulture),a.ForegroundSeconds.ToString("F2",CultureInfo.InvariantCulture),a.EstimatedActiveSeconds.ToString("F2",CultureInfo.InvariantCulture),Csv(a.Source),Csv(a.Confidence),Csv(a.Reason)}));
     }
     MessageBox.Show("Historico exportado: "+rows.Count+" sessoes.");
    }catch(Exception e){MessageBox.Show("Falha na exportacao: "+e.Message);}
   }
  }
  double nextCatalogSync=0;
  Process catalogWorker;
  public sealed class LibraryInstallMarker {public string Product=null;public int LibraryProtocol=0;}
  sealed class CatalogPreferences {public bool Auto=true;}
  void UpdateCatalog(double now){
   // Only poll the optional module periodically; the Tracker never downloads media.
   if(ledger.Current.Count>0){
    if(catalogWorker!=null){
     try{if(!catalogWorker.HasExited)using(var stop=EventWaitHandle.OpenExisting("Local\\AEONLibraryStop_"+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value))stop.Set();}catch{}
     catalogWorker.Dispose();catalogWorker=null;
    }
    if(now>=nextCatalogSync)nextCatalogSync=now+60;
    return;
   }
   if(now<nextCatalogSync)return;
   nextCatalogSync=now+600;
   try{
    if(catalogWorker!=null){if(!catalogWorker.HasExited)return;catalogWorker.Dispose();catalogWorker=null;}
    string root=Path.Combine(Deck.Data,"Programs","Library"),marker=Path.Combine(root,"aeon-install.json"),exe=Path.Combine(root,"AEONLibrary.exe");
    if(!File.Exists(marker)||!File.Exists(exe)||new FileInfo(marker).Length>131072)return;
    foreach(string path in new[]{root,marker,exe})if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return;
    var install=Store.Read<LibraryInstallMarker>(marker,null);
    if(install==null||install.Product!="AEON.Library"||install.LibraryProtocol!=1||FileVersionInfo.GetVersionInfo(exe).ProductName!="AEON Library")return;
    var cfg=Store.Read<CatalogPreferences>(Path.Combine(Catalog.Root,"settings.json"),new CatalogPreferences());
    if(cfg==null||!cfg.Auto)return;
    using(var guard=new Mutex(false,"Local\\AEONLibraryInstaller_"+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value)){
     bool held=false;try{
      try{held=guard.WaitOne(0);}catch(AbandonedMutexException){held=true;}
      if(held&&File.Exists(exe))catalogWorker=Process.Start(new ProcessStartInfo(exe,"--sync"){UseShellExecute=false,WorkingDirectory=root,CreateNoWindow=true});
     }finally{if(held)guard.ReleaseMutex();}
    }
   }catch{}
  }
  void RefreshLibrary(){
   if(Interlocked.Exchange(ref scanBusy,1)!=0)return;
   lastLibrary=watch.Elapsed.TotalSeconds;
   ThreadPool.QueueUserWorkItem(_=>{try{libraries.Enqueue(LibraryScan.Scan());}catch{}finally{Interlocked.Exchange(ref scanBusy,0);}});
  }
  Game LibraryOwner(string exe){
   return roots.FirstOrDefault(g=>Identify.Inside(exe,g.Root));
  }
  void TickSafe(){try{Tick();}catch(Exception e){if(!storageWarning){storageWarning=true;tray.ShowBalloonTip(5000,"AEON Tracker","Falha: "+e.Message,ToolTipIcon.Warning);}}}
  void Tick(){
   if(stopping)return;
   // Reuse the existing heartbeat; no second timer/updater stays resident.
   if(updateStop!=null&&updateStop.WaitOne(0)){ExitThread();return;}
   double now=watch.Elapsed.TotalSeconds,delta=now-lastTick;lastTick=now;
   if(now-lastLibrary>=300)RefreshLibrary();
   List<Game> lib;while(libraries.TryDequeue(out lib)){library=lib;Reindex();rescan=true;Store.Atomic(Path.Combine(folder,"library.json"),library);}
   var invalid=new HashSet<int>();int pid;while(processEvents.Changes.TryDequeue(out pid))invalid.Add(pid);
   if(foregroundDirty||hook==IntPtr.Zero||now-lastScan>=2||pickFocusedAt.HasValue){foregroundPid=Win.Foreground();foregroundDirty=false;}
   int focus=foregroundPid;
   if(focus!=previousFocus){previousFocus=focus;if(!procs.ContainsKey(focus))rescan=true;}
   double interval=processEvents.Available?25:2;
   if(rescan||invalid.Count>0||now-lastScan>=interval){
    var verify=new HashSet<int>(ledger.Current.SelectMany(x=>x.Pids));
    if(focus>4)verify.Add(focus);
    var next=Win.Processes(procs,invalid,verify);
    if(next!=null){procs=next;lastScan=now;rescan=false;if(!appTrackingReady){appTrackingReady=true;lastSave=-100;}}
   }
   foreach(int p in candidates.Keys.Where(p=>!procs.ContainsKey(p)||invalid.Contains(p)).ToArray())candidates.Remove(p);
   foreach(int p in manualRoms.Keys.Where(p=>!procs.ContainsKey(p)||procs[p].Born!=manualRoms[p].Item1).ToArray())manualRoms.Remove(p);
   Tuple<Proc,Game> rr;while(romResults.TryDequeue(out rr)){Proc p;if(procs.TryGetValue(rr.Item1.Pid,out p)&&Object.ReferenceEquals(p,rr.Item1))p.Rom=rr.Item2;}
   var retro=procs.Values.Where(p=>p.Emulator=="retroarch").ToArray();
   RetroResult r;
   while(retroResults.TryDequeue(out r))if(retro.Length==1&&retro[0].Pid==r.Pid&&retro[0].Born==r.Born&&r.Success){
    retroPid=r.Pid;retroBorn=r.Born;retroGame=r.Game;retroPaused=r.Paused;retroSeen=now;
    if(r.Empty)manualRoms.Remove(r.Pid);
    foreach(var ticket in tickets)ticket.RetroStatus(r.Pid,r.Born,r.Game==null?null:r.Game.Id,r.Empty);
   }
   if(retro.Length!=1||retro[0].Pid!=retroPid||retro[0].Born!=retroBorn||now-retroSeen>7){retroGame=null;}
   if(retro.Length==1&&now-lastRetro>=2&&Interlocked.Exchange(ref retroBusy,1)==0){
    lastRetro=now;var p=retro[0];int port=config.RetroArchPort;
    ThreadPool.QueueUserWorkItem(_=>{try{retroResults.Enqueue(RetroQuery.Read(p,port));}finally{Interlocked.Exchange(ref retroBusy,0);}});
   }
   if(pickFocusedAt.HasValue&&DateTime.UtcNow>=pickFocusedAt.Value){
    pickFocusedAt=null;Proc current;
    if(procs.TryGetValue(focus,out current)&&current.Pid!=Process.GetCurrentProcess().Id&&!String.IsNullOrEmpty(current.Path)&&!Identify.Helper(current.Path)){
     // Modal UI can run a nested message loop; stop timer while editing rules.
     timer.Stop();try{RegisterPath(current.Path);}finally{if(!stopping)timer.Start();}
    }else tray.ShowBalloonTip(3000,"AEON Tracker","Nenhum executavel de jogo selecionado.",ToolTipIcon.Warning);
   }
   var found=new Dictionary<string,Observation>(StringComparer.OrdinalIgnoreCase);
   var browsers=new List<Proc>();
   bool idle=Win.IdleSeconds()>=config.IdleSeconds;
   foreach(var p in procs.Values){
    if(p.Path==null||p.Born==0)continue;
    if(p.Browser!=null){browsers.Add(p);continue;}
    if(ignored.Contains(p.Path))continue;
    Game game=LaunchedGame(p);bool paused=false;
    if(game!=null){if(p.Pid==retroPid&&retroBorn==p.Born)paused=retroPaused;}
    else if(p.Emulator!=null){
     if(p.Emulator=="retroarch"&&retroGame!=null&&p.Pid==retroPid&&p.Born==retroBorn){game=retroGame;paused=retroPaused;}
     else{
      Tuple<long,Game> manual;
      if(manualRoms.TryGetValue(p.Pid,out manual)&&manual.Item1==p.Born)game=manual.Item2;
      else if(p.Emulator!="retroarch"){
       if(!p.RomPending){p.RomPending=true;var proc=p;ThreadPool.QueueUserWorkItem(_=>romResults.Enqueue(Tuple.Create(proc,Win.RomFromCommand(proc))));}
       if(p.Rom!=null&&((DateTime.UtcNow-p.FirstObserved).TotalSeconds>=2))game=p.Rom;
      }
     }
    }else{
     exact.TryGetValue(p.Path,out game);
     if(game==null&&!Identify.Helper(p.Path)&&p.Pid==focus){
      var owner=LibraryOwner(p.Path);
      if(owner!=null){
       Tuple<string,DateTime> c;
       if(!candidates.TryGetValue(p.Pid,out c)||!Identify.Same(c.Item1,p.Path))candidates[p.Pid]=Tuple.Create(p.Path,DateTime.UtcNow);
       else if((DateTime.UtcNow-c.Item2).TotalSeconds>=2){
        game=new Game{Id=owner.Id,Name=owner.Name,Source=owner.Source+"-folder",Root=owner.Root,Exe=p.Path,Confidence="inferred"};
        config.Games.Add(game);SaveConfig();candidates.Remove(p.Pid);
       }
      }
     }
    }
    if(game==null)continue;
    ObserveVault(game,p);
    Observation o;if(!found.TryGetValue(game.Id,out o)){o=new Observation{Game=game,Paused=true};found.Add(game.Id,o);}
    o.Pids.Add(p.Pid);o.Focused|=p.Pid==focus;o.Paused&=paused;
   }
   foreach(int p in candidates.Keys.Where(p=>p!=focus).ToArray())candidates.Remove(p);
   foreach(var o in found.Values)o.Idle=o.Focused&&idle;
   DateTime utc=DateTime.UtcNow;
   ledger.Tick(found.Values,utc,delta);
   applications.Tick(browsers,focus,utc);
   if(ledger.Changed||applications.Changed||pending.Count>0||now-lastSave>=15)SaveState();
   DispatchVault();
   if(applications.Changed||now-lastModuleTick>=1){lastModuleTick=now;modules.Tick(now,appTrackingReady,applications.Current,procs.Values);}
   UpdateConsole(now);
   if(appTrackingReady)UpdateCatalog(now);
   string summary=ledger.Current.Count==0?"Nenhum jogo em execucao":String.Join(", ",ledger.Current.Select(s=>s.Name));
   if(statusItem.Text!=summary){statusItem.Text=summary;string label="AEON | "+summary;tray.Text=label.Substring(0,Math.Min(63,label.Length));}
  }
  void OnApplicationExit(object s,EventArgs e){Shutdown();}
  void Shutdown(){
   if(stopping)return;stopping=true;
   if(timer!=null){timer.Stop();timer.Dispose();}
   if(updateStop!=null){updateStop.Dispose();updateStop=null;}
   if(hook!=IntPtr.Zero)Win.UnhookWinEvent(hook);
   if(processEvents!=null)processEvents.Dispose();
   ledger.EndAll("tracker_stopped");applications.Clear();QueueEvent("tracker.stopped",null,null);
   try{SaveState();}catch(Exception e){MessageBox.Show("Falha ao gravar estado: "+e.Message);}
   StopConsole();modules.Dispose();
   if(catalogWorker!=null){catalogWorker.Dispose();catalogWorker=null;}
   if(tray!=null){tray.Visible=false;var menu=tray.ContextMenuStrip;tray.Dispose();if(menu!=null){foreach(ToolStripItem item in menu.Items)if(item.Image!=null)item.Image.Dispose();menu.Dispose();}}
   if(trayIcon!=null){trayIcon.Dispose();trayIcon=null;}
  }
  protected override void ExitThreadCore(){Shutdown();base.ExitThreadCore();}
  protected override void Dispose(bool disposing){if(disposing)Shutdown();base.Dispose(disposing);}
 }
}

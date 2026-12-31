using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("AEON Audio")]
[assembly: AssemblyProduct("AEON Audio")]
[assembly: AssemblyVersion("0.6.0.0")]

namespace AeonAudio {
 public sealed class TrackerGame {public string State;public List<int> Pids;}
 public sealed class TrackerApplication {public string Id;}
 public sealed class TrackerSnapshot {
  public bool TrackerOnline,ApplicationsReady;
  public string UpdatedUtc;
  public List<TrackerGame> Games;
  public List<TrackerApplication> Applications;
 }
 public sealed class AudioState {
  public bool trackerOnline,operaReady,operaRunning,shouldSuppress,automationEnabled;
  // This is the compatibility version expected by the already validated browser extension.
  public string moduleVersion="0.5.0",nativeVersion="0.6.0";
  public int gameCount;
  public bool gameFocused;
  public double audioWorkingSetMiB,audioPrivateMiB;
 }
 public static class Policy {
  public static AudioState Evaluate(TrackerSnapshot s,DateTime now,bool enabled,int foregroundPid){
   var a=new AudioState{automationEnabled=enabled};
   DateTime stamp;
   if(s==null||!s.TrackerOnline||!DateTime.TryParse(s.UpdatedUtc,CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out stamp))return a;
   double age=(now-stamp.ToUniversalTime()).TotalSeconds;
   if(age < -5||age>45)return a;
   a.trackerOnline=true;
   if(s.Games!=null)a.gameCount=s.Games.Count(g=>g!=null&&(g.State=="active"||g.State=="background"||g.State=="idle"||g.State=="paused"||g.State=="ending"));
   a.operaReady=s.ApplicationsReady;
   a.operaRunning=a.operaReady&&s.Applications!=null&&s.Applications.Any(x=>x!=null&&(x.Id=="opera"||x.Id=="opera-gx"));
   a.gameFocused=foregroundPid>0&&s.Games!=null&&s.Games.Any(g=>g!=null&&g.State!="closed"&&g.State!="ending"&&g.Pids!=null&&g.Pids.Contains(foregroundPid));
   a.shouldSuppress=enabled&&a.gameFocused;
   return a;
  }
 }
 sealed class StateBridge:IDisposable {
  readonly string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AEON","Tracker");
  readonly AutoResetEvent changed=new AutoResetEvent(false);
  readonly object sync=new object();
  readonly Thread worker;
  readonly JavaScriptSerializer serializer=new JavaScriptSerializer{MaxJsonLength=2*1024*1024};
  FileSystemWatcher watcher;
  string json;
  volatile bool stopping,enabled=true;
  public StateBridge(bool initialEnabled){
   enabled=initialEnabled;
   json=serializer.Serialize(Policy.Evaluate(null,DateTime.UtcNow,enabled,0));
   worker=new Thread(Loop){IsBackground=true,Name="AEON Audio state reader"};worker.Start();
  }
  public bool Enabled{get{return enabled;}set{enabled=value;changed.Set();}}
  public string Current{get{lock(sync)return json;}}
  public string WaitForState(string previous){
   lock(sync){if(!stopping&&previous==json)Monitor.Wait(sync,5000);return json;}
  }
  public bool Stopping{get{return stopping;}}
  void Watch(){
   if(watcher!=null||!Directory.Exists(dir))return;
   try{
    watcher=new FileSystemWatcher(dir,"state.json"){NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size};
    watcher.Changed+=(s,e)=>Wake();watcher.Created+=(s,e)=>Wake();watcher.Deleted+=(s,e)=>Wake();watcher.Renamed+=(s,e)=>Wake();
    watcher.Error+=(s,e)=>Wake();watcher.EnableRaisingEvents=true;
   }catch{if(watcher!=null){watcher.Dispose();watcher=null;}}
  }
  void Wake(){try{if(!stopping)changed.Set();}catch(ObjectDisposedException){}}
  TrackerSnapshot Read(){
   try{
    using(var fs=new FileStream(Path.Combine(dir,"state.json"),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
     if(fs.Length>2*1024*1024)return null;
     using(var sr=new StreamReader(fs,Encoding.UTF8))return serializer.Deserialize<TrackerSnapshot>(sr.ReadToEnd());
    }
   }catch{return null;}
  }
  [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
  static int ForegroundPid(){uint pid;GetWindowThreadProcessId(GetForegroundWindow(),out pid);return (int)pid;}
  void Loop(){
   TrackerSnapshot cached=null;bool reload=true;DateTime lastRead=DateTime.MinValue,lastMemory=DateTime.MinValue;
   double resident=0,privateMemory=0;
   while(!stopping){
    Watch();
    DateTime now=DateTime.UtcNow;
    if(reload||(now-lastRead).TotalSeconds>=3){
     cached=Read();
     if(cached==null&&!stopping){Thread.Sleep(90);cached=Read();}
     lastRead=now;
    }
    var state=Policy.Evaluate(cached,now,enabled,ForegroundPid());
    if((now-lastMemory).TotalSeconds>=5){
     using(var proc=Process.GetCurrentProcess()){
      resident=Math.Round(proc.WorkingSet64/1048576.0,1);privateMemory=Math.Round(proc.PrivateMemorySize64/1048576.0,1);
     }
     lastMemory=now;
    }
    state.audioWorkingSetMiB=resident;state.audioPrivateMiB=privateMemory;
    string next=serializer.Serialize(state);
    lock(sync){if(json!=next){json=next;Monitor.PulseAll(sync);}}
    if(!stopping)reload=changed.WaitOne(1000);
   }
  }
  public void Dispose(){
   stopping=true;changed.Set();lock(sync)Monitor.PulseAll(sync);
   if(watcher!=null)watcher.Dispose();
   if(worker.Join(2000))changed.Dispose();
  }
 }
 sealed class LocalServer:IDisposable {
  public const int Port=48271;
  public const string Url="http://127.0.0.1:48271/";
  readonly StateBridge bridge;
  readonly TcpListener listener;
  readonly Thread accept;
  readonly Semaphore slots=new Semaphore(12,12);
  readonly object clientsLock=new object();
  readonly HashSet<TcpClient> clients=new HashSet<TcpClient>();
  volatile bool stopping;
  public LocalServer(StateBridge b){
   bridge=b;
   listener=new TcpListener(IPAddress.Loopback,Port);
   listener.Start(16);
   accept=new Thread(Accept){IsBackground=true,Name="AEON Audio loopback"};accept.Start();
  }
  void Accept(){
   while(!stopping){
    TcpClient c=null;
    try{
     c=listener.AcceptTcpClient();
     if(!slots.WaitOne(0)){c.Close();continue;}
     lock(clientsLock){if(stopping){c.Close();slots.Release();break;}clients.Add(c);}
     var accepted=c;ThreadPool.QueueUserWorkItem(_=>Handle(accepted));
    }catch(SocketException){if(stopping)break;if(c!=null)c.Close();Thread.Sleep(50);}
     catch(ObjectDisposedException){break;}
   }
  }
  static string ReadHead(NetworkStream stream){
   var bytes=new List<byte>(1024);int end=0;
   while(bytes.Count<8192){
    int v=stream.ReadByte();if(v<0)return null;bytes.Add((byte)v);
    if((end==0||end==2)&&v==13)end++;
    else if((end==1||end==3)&&v==10)end++;
    else end=v==13?1:0;
    if(end==4)return Encoding.ASCII.GetString(bytes.ToArray());
   }
   return null;
  }
  static void Send(NetworkStream s,string str){byte[] b=Encoding.UTF8.GetBytes(str);s.Write(b,0,b.Length);}
  static readonly string Security="X-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nCross-Origin-Resource-Policy: same-origin\r\nReferrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'self'; script-src 'self'; style-src 'self'; media-src 'self'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'\r\n";
  static void Error(NetworkStream s,string status){Send(s,"HTTP/1.1 "+status+"\r\nContent-Length: 0\r\nConnection: close\r\n"+Security+"\r\n");}
  const string BridgeProtocol="aeon-audio-v3";
  static bool ExtensionOrigin(string origin){
   return !String.IsNullOrEmpty(origin)&&origin.StartsWith("chrome-extension://",StringComparison.Ordinal)&&origin.Length==51&&origin.Substring(19).All(ch=>ch>='a'&&ch<='p');
  }
  static void WebSocketFrame(NetworkStream stream,string text){
   byte[] body=Encoding.UTF8.GetBytes(text);
   if(body.Length>65535)throw new InvalidDataException("frame too long");
   stream.WriteByte(0x81);
   if(body.Length<126)stream.WriteByte((byte)body.Length);
   else{stream.WriteByte(126);stream.WriteByte((byte)(body.Length>>8));stream.WriteByte((byte)(body.Length&255));}
   stream.Write(body,0,body.Length);
  }
  void WebSocketStream(NetworkStream stream,Dictionary<string,string> headers){
   string origin,key,upgrade,protocol;
   if(!headers.TryGetValue("Origin",out origin)||!ExtensionOrigin(origin)||!headers.TryGetValue("Sec-WebSocket-Protocol",out protocol)||protocol!=BridgeProtocol||!headers.TryGetValue("Sec-WebSocket-Key",out key)||!headers.TryGetValue("Upgrade",out upgrade)||!String.Equals(upgrade,"websocket",StringComparison.OrdinalIgnoreCase)){Error(stream,"403 Forbidden");return;}
   byte[] decoded;try{decoded=Convert.FromBase64String(key);}catch{Error(stream,"400 Bad Request");return;}
   if(decoded.Length!=16){Error(stream,"400 Bad Request");return;}
   string acceptKey;
   using(var sha=SHA1.Create())acceptKey=Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key+"258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
   Send(stream,"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: "+acceptKey+"\r\nSec-WebSocket-Protocol: "+BridgeProtocol+"\r\n\r\n");
   string previous=null;
   while(!stopping&&!bridge.Stopping){
    string current=bridge.WaitForState(previous);
    WebSocketFrame(stream,current);previous=current;
   }
  }
  void Handle(TcpClient c){
   try{
    c.ReceiveTimeout=3000;c.SendTimeout=3000;c.NoDelay=true;
    using(var stream=c.GetStream()){
     string head=ReadHead(stream);if(head==null)return;
     var lines=head.Split(new[]{"\r\n"},StringSplitOptions.None);
     var first=lines[0].Split(' ');
     if(first.Length!=3||(first[0]!="GET"&&first[0]!="OPTIONS")){Error(stream,"405 Method Not Allowed");return;}
     var headers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
     foreach(string line in lines.Skip(1)){int idx=line.IndexOf(':');if(idx>0)headers[line.Substring(0,idx).Trim()]=line.Substring(idx+1).Trim();}
     string host;if(!headers.TryGetValue("Host",out host)||!String.Equals(host,"127.0.0.1:"+Port,StringComparison.OrdinalIgnoreCase)){Error(stream,"403 Forbidden");return;}
     string path=first[1];
     if(first[0]=="OPTIONS"){
      string preOrigin,method;
      if(path!="/status"||!headers.TryGetValue("Origin",out preOrigin)||!ExtensionOrigin(preOrigin)||!headers.TryGetValue("Access-Control-Request-Method",out method)||method!="GET"){Error(stream,"403 Forbidden");return;}
      Send(stream,"HTTP/1.1 204 No Content\r\nAccess-Control-Allow-Origin: "+preOrigin+"\r\nVary: Origin\r\nAccess-Control-Allow-Methods: GET\r\nAccess-Control-Allow-Headers: X-AEON-Bridge\r\nAccess-Control-Allow-Private-Network: true\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");return;
     }
     if(path=="/ws"){WebSocketStream(stream,headers);return;}
     if(path=="/status"){
      string token,origin;
      if(!headers.TryGetValue("X-AEON-Bridge",out token)||token!="aeon-audio-v3"){Error(stream,"403 Forbidden");return;}
      if(headers.TryGetValue("Origin",out origin)&&!ExtensionOrigin(origin)){Error(stream,"403 Forbidden");return;}
      byte[] statusBytes=Encoding.UTF8.GetBytes(bridge.Current);
      // Extension permissions allow same-device reads. No CORS for ordinary web origins.
      string cors=String.IsNullOrEmpty(origin)?"":"Access-Control-Allow-Origin: "+origin+"\r\nVary: Origin\r\n";
      Send(stream,"HTTP/1.1 200 OK\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: "+statusBytes.Length+"\r\nConnection: close\r\nCache-Control: no-store\r\n"+cors+"X-Content-Type-Options: nosniff\r\n\r\n");
      stream.Write(statusBytes,0,statusBytes.Length);return;
     }
     if(path=="/"){
      byte[] data=Encoding.UTF8.GetBytes("AEON Audio 0.6.0 ativo. A pagina nao precisa ficar aberta.");
      Send(stream,"HTTP/1.1 200 OK\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Length: "+data.Length+"\r\nConnection: close\r\nCache-Control: no-store\r\n"+Security+"\r\n");
      stream.Write(data,0,data.Length);return;
     }
     Error(stream,"404 Not Found");
    }
   }catch(IOException){}catch(SocketException){}catch(ObjectDisposedException){}catch(Exception){}
   finally{lock(clientsLock)clients.Remove(c);c.Close();slots.Release();}
  }
  public void Dispose(){
   stopping=true;listener.Stop();
   lock(clientsLock){foreach(var c in clients)try{c.Close();}catch{}}
   accept.Join(1000);
  }
 }
 sealed class AudioApp:ApplicationContext {
  readonly StateBridge bridge;readonly LocalServer server;readonly NotifyIcon tray;readonly Icon icon;
  readonly ContextMenuStrip menu;readonly ToolStripMenuItem pause;
  readonly System.Windows.Forms.Timer lifetimeTimer;
  readonly EventWaitHandle stopEvent;
  readonly Process owner;
  static readonly string pauseFlag=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AEON","Audio","automation-disabled");
  bool closed;
  public AudioApp(Process tracker){
   owner=tracker;
   string sid=System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
   stopEvent=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\AEONModuleStop_Audio_"+sid);
   bridge=new StateBridge(!File.Exists(pauseFlag));
   try{server=new LocalServer(bridge);}catch{bridge.Dispose();stopEvent.Dispose();throw;}
   icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath)??(Icon)SystemIcons.Application.Clone();
   menu=new ContextMenuStrip();
   menu.Items.Add("Configuração",null,(s,e)=>MessageBox.Show("Carregue a pasta extension em opera://extensions (modo de desenvolvedor).\r\nControle e ajuste o sinal pelo ícone AEON Audio na barra de extensões.","AEON Audio"));
   menu.Items.Add("Estado atual",null,(s,e)=>{try{var data=new JavaScriptSerializer().Deserialize<AudioState>(bridge.Current);MessageBox.Show("Versão: "+data.nativeVersion+"\r\nTracker: "+(data.trackerOnline?"online":"offline")+"\r\nJogos abertos: "+data.gameCount+"\r\nJogo em foco: "+(data.gameFocused?"sim":"não")+"\r\nAba necessária: "+(data.shouldSuppress?"sim":"não"),"AEON Audio");}catch{}});
   menu.Items.Add("Consumo de RAM",null,(s,e)=>{using(var p=Process.GetCurrentProcess())MessageBox.Show("Working set (RAM residente): "+(p.WorkingSet64/1048576.0).ToString("F1")+" MiB\r\nMemória privada: "+(p.PrivateMemorySize64/1048576.0).ToString("F1")+" MiB\r\n\r\nA extensão e a aba do Opera são medidas separadamente pelo navegador.","AEON Audio · Recursos");});
   pause=new ToolStripMenuItem("Pausar automação"){Checked=!bridge.Enabled};pause.Click+=(s,e)=>{
    try{
     if(bridge.Enabled){Directory.CreateDirectory(Path.GetDirectoryName(pauseFlag));File.WriteAllText(pauseFlag,"paused");}
     else if(File.Exists(pauseFlag))File.Delete(pauseFlag);
     bridge.Enabled=!bridge.Enabled;pause.Checked=!bridge.Enabled;
    }catch(Exception error){MessageBox.Show(error.Message,"AEON Audio");}
   };menu.Items.Add(pause);
   menu.Items.Add(new ToolStripMenuItem("Gerenciado pelo AEON Tracker"){Enabled=false});
   
   tray=new NotifyIcon{Icon=icon,Text="AEON Audio 0.6.0",Visible=true,ContextMenuStrip=menu};
   tray.DoubleClick+=(s,e)=>{using(var p=Process.GetCurrentProcess())MessageBox.Show("RAM residente: "+(p.WorkingSet64/1048576.0).ToString("F1")+" MiB\r\nMemória privada: "+(p.PrivateMemorySize64/1048576.0).ToString("F1")+" MiB","AEON Audio");};
   lifetimeTimer=new System.Windows.Forms.Timer{Interval=500};
   lifetimeTimer.Tick+=(s,e)=>{if(stopEvent.WaitOne(0)||OwnerGone())ExitThread();};
   lifetimeTimer.Start();
  }
  bool OwnerGone(){try{return owner!=null&&owner.HasExited;}catch{return true;}}
  protected override void ExitThreadCore(){Shutdown();base.ExitThreadCore();}
  protected override void Dispose(bool disposing){if(disposing)Shutdown();base.Dispose(disposing);}
  void Shutdown(){if(closed)return;closed=true;lifetimeTimer.Stop();lifetimeTimer.Dispose();stopEvent.Dispose();tray.Visible=false;tray.Dispose();menu.Dispose();icon.Dispose();server.Dispose();bridge.Dispose();}
 }
 static class Program {
  [STAThread]static void Main(string[] args){
   if(args.Contains("--self-test")){Environment.Exit(Tests());return;}
   if(args.Contains("--install")){Environment.Exit(Installer.Run());return;}
   bool first;string sid=System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
   using(var mutex=new Mutex(true,"Local\\AEONAudio_"+sid,out first)){
    bool managed=args.Contains("--managed");
    if(!managed){MessageBox.Show("O AEON Tracker 0.6.0 inicia o Audio automaticamente quando o Opera abre.","AEON Audio");return;}
    if(!first){if(!managed)MessageBox.Show("O AEON Audio já está em execução.", "AEON Audio");return;}
    Process owner=null;
    try{
     if(managed){
      int i=Array.IndexOf(args,"--managed"),pid;
      if(i+1>=args.Length||!Int32.TryParse(args[i+1],out pid))return;
      owner=Process.GetProcessById(pid);
      using(var self=Process.GetCurrentProcess()){
       if(owner.ProcessName!="AEONTracker"||owner.SessionId!=self.SessionId||owner.HasExited)return;
      }
      // Keep the kernel process handle, so a reused PID cannot keep this module alive.
      IntPtr ownerHandle=owner.Handle;
     }
     Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
     using(var app=new AudioApp(owner))Application.Run(app);
    }catch(Exception e){if(!managed)MessageBox.Show(e.Message,"AEON Audio — falha de inicialização",MessageBoxButtons.OK,MessageBoxIcon.Error);}
    finally{if(owner!=null)owner.Dispose();}
   }
  }
  static int Tests(){
   var lines=new List<string>();int code=0;
   try{
    DateTime now=DateTime.UtcNow;var s=new TrackerSnapshot{TrackerOnline=true,UpdatedUtc=now.ToString("o"),Games=new List<TrackerGame>(),ApplicationsReady=true,Applications=new List<TrackerApplication>{new TrackerApplication{Id="opera-gx"}}};
    if(Policy.Evaluate(s,now,true,11).shouldSuppress)throw new Exception("no games");
    foreach(string mode in new[]{"active","idle","paused"}){
     s.Games=new List<TrackerGame>{new TrackerGame{State=mode,Pids=new List<int>{11}}};
     if(!Policy.Evaluate(s,now,true,11).shouldSuppress)throw new Exception("foreground "+mode);
     if(Policy.Evaluate(s,now,true,999).shouldSuppress)throw new Exception("alt-tab "+mode);
    }
    s.Games.Add(new TrackerGame{State="background",Pids=new List<int>{22}});
    if(!Policy.Evaluate(s,now,true,22).shouldSuppress)throw new Exception("switch games");
    if(Policy.Evaluate(s,now,true,999).shouldSuppress)throw new Exception("both background");
    if(Policy.Evaluate(s,now,false,11).shouldSuppress)throw new Exception("manual disable");
    if(Policy.Evaluate(s,now.AddSeconds(46),true,11).shouldSuppress)throw new Exception("stale tracker");
    s.TrackerOnline=false;if(Policy.Evaluate(s,now,true,11).shouldSuppress)throw new Exception("offline");
    s.TrackerOnline=true;s.Games.Clear();if(Policy.Evaluate(s,now,true,11).shouldSuppress)throw new Exception("resume");
    if(!Policy.Evaluate(s,now,true,11).operaRunning)throw new Exception("Opera detection");
    lines.Add("PASS: foreground game, alt-tab, game switching, pause, stale/offline, Opera state");
    var compatibility=Policy.Evaluate(s,now,true,11);
    if(compatibility.moduleVersion!="0.5.0"||compatibility.nativeVersion!="0.6.0")throw new Exception("extension compatibility");
    lines.Add("PASS: unchanged v0.5.0 extension protocol");
   }catch(Exception e){code=1;lines.Add("FAIL: "+e.Message);}
   try{File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"audio-test.txt"),lines,Encoding.UTF8);}catch{return 2;}
   return code;
  }
 }
}

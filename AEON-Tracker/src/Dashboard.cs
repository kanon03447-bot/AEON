using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Aeon {
 static class DashboardProgram {
  [DllImport("user32.dll", CharSet=CharSet.Unicode)]
  static extern IntPtr FindWindow(string lpClassName, string lpWindowName);
  [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window, int command);
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
  [STAThread] static void Main(string[] args) {
   if(args.Contains("--self-test")){Environment.Exit(DashboardTests.Run());return;}
   string sid=System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
   bool first;
   using(var mutex=new Mutex(true,"Local\\AEONMonitor_"+sid,out first)){
    if(!first){
     IntPtr window=FindWindow(null,MonitorForm.WindowTitle);
     if(window!=IntPtr.Zero){ShowWindowAsync(window,9);SetForegroundWindow(window);}
     return;
    }
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    using(var form=new MonitorForm())Application.Run(form);
   }
  }
 }
 // Read-only, independent client. Never writes to tracker files or starts a process watcher.
 sealed class FileStamp {
  long ticks=-1,size=-1;
  public bool Changed(FileInfo info){return ticks!=info.LastWriteTimeUtc.Ticks||size!=info.Length;}
  public void Remember(FileInfo info){ticks=info.LastWriteTimeUtc.Ticks;size=info.Length;}
  public void Clear(){ticks=-1;size=-1;}
 }
 public static class MonitorFormat {
  public static DateTime Utc(string value) {
   DateTime parsed;
   return DateTime.TryParse(value,CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out parsed)?parsed.ToUniversalTime():DateTime.MinValue;
  }
  public static string Duration(double seconds){
   if(Double.IsInfinity(seconds)||Double.IsNaN(seconds)||seconds<0)seconds=0;
   seconds=Math.Min(seconds,TimeSpan.MaxValue.TotalSeconds-1);
   long n=(long)seconds;
   return (n/3600).ToString("00")+":"+((n/60)%60).ToString("00")+":"+(n%60).ToString("00");
  }
  public static string State(string s){
   switch(s){
    case "active":return "Em primeiro plano";
    case "background":return "Em segundo plano";
    case "idle":return "Possível inatividade";
    case "paused":return "Pausado";
    case "ending":return "Encerrando";
    case "closed":return "Encerrado";
    default:return s??"Desconhecido";
   }
  }
  public static string Origin(string s){
   switch(s){
    case "steam":case "steam-folder":return "Steam";
    case "epic":case "epic-folder":return "Epic";
    case "gog":case "gog-folder":return "GOG";
    case "retroarch-status":return "RetroArch";
    case "emulator-commandline":return "Emulador / ROM";
    case "manual-rom":return "ROM manual";
    case "manual":return "Cadastro manual";
    default:return s??"—";
   }
  }
  public static string Evidence(string s) {
   switch(s) {
    case "manual":return "Confirmado manualmente";
    case "manifest":return "Manifesto";
    case "registry":return "Registro";
    case "inferred":return "Pasta inferida";
    case "crc32":return "CRC32";
    case "basename":return "Nome da ROM";
    case "provisional":return "Provisório";
    case "folder":return "Pasta";
    default:return s??"—";
   }
  }
  public static double Age(Snapshot s,DateTime now){if(s==null)return Double.PositiveInfinity;var t=Utc(s.UpdatedUtc);return t==DateTime.MinValue?Double.PositiveInfinity:(now-t).TotalSeconds;}
  public static bool Online(Snapshot s,DateTime now){double age=Age(s,now);return s!=null&&s.TrackerOnline&&age>=-5&&age<=45;}
  public static double Extra(Snapshot s,Session g,DateTime now){
   if(!Online(s,now)||g==null||g.State=="ending"||g.State=="closed")return 0;
   if(g.State!="active"&&g.State!="background"&&g.State!="idle"&&g.State!="paused")return 0;
   return Math.Max(0,Math.Min(15,Age(s,now)));
  }
  public static string Reason(string s){
   switch(s){
    case "process_or_content_ended":return "Jogo encerrado";
    case "tracker_stopped":return "Tracker desligado";
    case "tracker_interrupted":return "Tracker interrompido";
    default:return s??"—";
   }
  }
 }
 static class DashboardTests {
  static void Check(bool ok,string name){if(!ok)throw new Exception(name);}
  public static int Run(){
   var lines=new List<string>();int code=0;
   try{
    DateTime now=DateTime.UtcNow;
    var state=new Snapshot{TrackerOnline=true,UpdatedUtc=now.AddSeconds(-5).ToString("o")};
    var game=new Session{State="active"};
    Check(MonitorFormat.Online(state,now),"fresh online snapshot");
    Check(Math.Abs(MonitorFormat.Extra(state,game,now)-5)<0.01,"live elapsed estimate");
    game.State="ending";Check(MonitorFormat.Extra(state,game,now)==0,"ending freezes");
    game.State="active";state.UpdatedUtc=now.AddSeconds(-20).ToString("o");
    Check(MonitorFormat.Extra(state,game,now)==15,"estimate bounded");
    state.UpdatedUtc=now.AddSeconds(-46).ToString("o");
    Check(!MonitorFormat.Online(state,now)&&MonitorFormat.Extra(state,game,now)==0,"stale snapshot");
    state.TrackerOnline=false;state.UpdatedUtc=now.ToString("o");
    Check(!MonitorFormat.Online(state,now),"offline");
    Check(MonitorFormat.Duration(90061)=="25:01:01","duration over 24 hours");
    Check(MonitorFormat.Duration(-1)=="00:00:00","negative duration");
    Check(MonitorFormat.State("background")=="Em segundo plano","state label");
    lines.Add("PASS: monitor freshness, bounded counters, duration and state labels");
   }catch(Exception e){lines.Add("FAIL: "+e);code=1;}
   try{File.WriteAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"monitor-test.txt"),lines,Encoding.UTF8);}catch{return 2;}
   return code;
  }
 }
 sealed class MonitorGrid:DataGridView {
  public MonitorGrid(){DoubleBuffered=true;}
 }
 sealed class MonitorForm:Form {
  public const string WindowTitle="AEON Tracker | Monitor";
  static readonly Color Bg=AeonAppearance.Background, Surface=AeonAppearance.Surface, Ink=AeonAppearance.Foreground,
    Muted=AeonAppearance.Muted, Line=AeonAppearance.Border, Green=AeonAppearance.Mint, Amber=AeonAppearance.Amber,
    Accent=AeonAppearance.Accent, Elevated=AeonAppearance.Elevated;
  readonly string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AEON","Tracker");
  readonly FileStamp stateStamp=new FileStamp(),libStamp=new FileStamp(),configStamp=new FileStamp(),historyStamp=new FileStamp();
  Snapshot snapshot;
  List<Session> history=new List<Session>();
  int? libraryCount,knownCount;
  Label status,detail,activeCount,installedCount,mappedCount,operaCount,activeHeading,historyHeading,footer;
  MonitorGrid activeGrid,historyGrid;
  Label activeEmpty,historyEmpty;
  Icon brandIcon;
  System.Windows.Forms.Timer refresh;
  bool busy,closing;
  public MonitorForm(){
   Text=WindowTitle;brandIcon=AeonAppearance.AppIcon();Icon=brandIcon;BackColor=Bg;ForeColor=Ink;
   HandleCreated+=(s,e)=>AeonAppearance.DarkChrome(Handle);
   Font=new Font("Segoe UI",10F,FontStyle.Regular);
   AutoScaleMode=AutoScaleMode.Dpi;
   StartPosition=FormStartPosition.CenterScreen;ClientSize=new Size(1160,740);MinimumSize=new Size(900,640);
   BuildLayout();
   refresh=new System.Windows.Forms.Timer{Interval=500};
   refresh.Tick+=(s,e)=>RefreshView();
   Shown+=(s,e)=>{RefreshView();refresh.Start();};
   Resize+=(s,e)=>{if(closing)return;if(WindowState==FormWindowState.Minimized)refresh.Stop();else if(Visible&&!IsDisposed){RefreshView();refresh.Start();}};
   FormClosing+=(s,e)=>{closing=true;refresh.Stop();};
   FormClosed+=(s,e)=>{refresh.Dispose();if(brandIcon!=null){brandIcon.Dispose();brandIcon=null;}};
  }
  Label LabelOf(string value,float size,Color color,bool bold=false){
   return new Label{Text=value,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),
    ForeColor=color,AutoEllipsis=true,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Margin=new Padding(0)};
  }
  Button ButtonOf(string title,string glyph,Action action,bool primary=false){
   var image=AeonAppearance.Glyph(glyph,primary?Bg:Accent,17);
   var b=new Button{Text=title,Image=image,TextImageRelation=TextImageRelation.ImageBeforeText,
    AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Height=36,Padding=new Padding(11,5,11,5),FlatStyle=FlatStyle.Flat,
    ForeColor=primary?Bg:Ink,BackColor=primary?Accent:Elevated,Margin=new Padding(6,0,0,0),Cursor=Cursors.Hand};
   b.FlatAppearance.BorderColor=primary?Accent:Line;b.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(192,182,255):Line;
   b.Click+=(s,e)=>action();b.Disposed+=(s,e)=>image.Dispose();return b;
  }
  PictureBox Picture(Bitmap bmp,int size){
   var p=new PictureBox{Image=bmp,Size=new Size(size,size),SizeMode=PictureBoxSizeMode.Zoom,Margin=new Padding(0),Anchor=AnchorStyles.None};
   p.Disposed+=(s,e)=>bmp.Dispose();return p;
  }
  Panel Metric(string label,string glyph,Color accent,out Label number){
   var p=new Panel{BackColor=Surface,Dock=DockStyle.Fill,Margin=new Padding(0,0,10,0),Padding=new Padding(16,13,12,10)};
   p.Paint+=(sender,e)=>{using(var brush=new SolidBrush(accent))e.Graphics.FillRectangle(brush,0,0,3,p.ClientSize.Height);};
   var t=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=2,ColumnCount=2,Margin=new Padding(0),BackColor=Surface};
   t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,42));
   t.RowStyles.Add(new RowStyle(SizeType.Absolute,26));t.RowStyles.Add(new RowStyle(SizeType.Percent,100));
   number=LabelOf("—",25,Ink,true);
   t.Controls.Add(LabelOf(label,10,Muted),0,0);t.Controls.Add(number,0,1);
   var icon=Picture(AeonAppearance.Glyph(glyph,accent,30),30);t.Controls.Add(icon,1,0);t.SetRowSpan(icon,2);
   p.Controls.Add(t);return p;
  }
  MonitorGrid Grid(string[] headers,int[] weights,bool live){
   var g=new MonitorGrid{Dock=DockStyle.Fill,BackgroundColor=Surface,BorderStyle=BorderStyle.None,GridColor=Line,
    ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AllowUserToResizeRows=false,AllowUserToOrderColumns=false,
    RowHeadersVisible=false,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,SelectionMode=DataGridViewSelectionMode.FullRowSelect,
    MultiSelect=false,EnableHeadersVisualStyles=false,ColumnHeadersHeight=38,ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
    RowTemplate={Height=40},Margin=new Padding(0)};
   g.ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle{BackColor=Elevated,ForeColor=Muted,Font=new Font("Segoe UI",9,FontStyle.Bold),SelectionBackColor=Elevated,SelectionForeColor=Muted,Padding=new Padding(5,0,3,0),WrapMode=DataGridViewTriState.False};
   g.DefaultCellStyle=new DataGridViewCellStyle{BackColor=Surface,ForeColor=Ink,SelectionBackColor=Line,SelectionForeColor=Ink,Padding=new Padding(5,0,4,0),Font=new Font("Segoe UI",9.5f),WrapMode=DataGridViewTriState.False};
   g.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(26,30,43);
   g.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;g.ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None;
   for(int i=0;i<headers.Length;i++){
    var c=new DataGridViewTextBoxColumn{HeaderText=headers[i],FillWeight=weights[i],MinimumWidth=62,SortMode=DataGridViewColumnSortMode.NotSortable};
    if(i==0)c.DefaultCellStyle.Font=new Font("Segoe UI Semibold",9.5f);
    if(i>=2&&i<=4){c.DefaultCellStyle.Alignment=DataGridViewContentAlignment.MiddleCenter;c.DefaultCellStyle.Font=new Font("Consolas",10);c.HeaderCell.Style.Alignment=DataGridViewContentAlignment.MiddleCenter;}
    g.Columns.Add(c);
   }
   if(live)g.CellFormatting+=(s,e)=>{
    if(e.RowIndex<0||e.ColumnIndex!=1||e.Value==null)return;
    string state=Convert.ToString(e.Value);
    Color c=state=="Em primeiro plano"?Green:state=="Em segundo plano"?Accent:Amber;
    e.CellStyle.ForeColor=c;e.CellStyle.SelectionForeColor=c;
   };
   return g;
  }
  Panel TableArea(MonitorGrid grid,string message,out Label empty){
   var p=new Panel{Dock=DockStyle.Fill,BackColor=Surface,Margin=new Padding(0),Padding=new Padding(1)};
   empty=LabelOf(message,11,Muted);empty.TextAlign=ContentAlignment.MiddleCenter;empty.BackColor=Surface;empty.AutoEllipsis=false;
   p.Controls.Add(grid);p.Controls.Add(empty);empty.BringToFront();return p;
  }
  Panel Section(string glyph,out Label title,string text){
   var p=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0)};
   p.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,30));p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   p.Controls.Add(Picture(AeonAppearance.Glyph(glyph,Accent,20),20),0,0);
   title=LabelOf(text,13,Ink,true);p.Controls.Add(title,1,0);return p;
  }
  void BuildLayout(){
   var root=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(24,16,24,14),ColumnCount=1,RowCount=8,BackColor=Bg};
   root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
   root.RowStyles.Add(new RowStyle(SizeType.Absolute,70));
   root.RowStyles.Add(new RowStyle(SizeType.Absolute,51));
   root.RowStyles.Add(new RowStyle(SizeType.Absolute,94));
   root.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
   root.RowStyles.Add(new RowStyle(SizeType.Percent,46));
   root.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
   root.RowStyles.Add(new RowStyle(SizeType.Percent,54));
   root.RowStyles.Add(new RowStyle(SizeType.Absolute,57));
   var header=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=new Padding(0)};
   header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,62));header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,230));
   header.Controls.Add(Picture(brandIcon.ToBitmap(),52),0,0);
   var name=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=2,ColumnCount=1,Margin=new Padding(5,4,0,4)};
   name.RowStyles.Add(new RowStyle(SizeType.Percent,65));name.RowStyles.Add(new RowStyle(SizeType.Percent,35));
   name.Controls.Add(LabelOf("AEON  Tracker",25,Ink,true),0,0);name.Controls.Add(LabelOf("Monitor de atividade",10,Muted),0,1);header.Controls.Add(name,1,0);
   status=LabelOf("●  CONECTANDO",11,Muted,true);status.TextAlign=ContentAlignment.MiddleCenter;status.BackColor=Surface;status.Margin=new Padding(0,16,0,16);
   header.Controls.Add(status,2,0);root.Controls.Add(header,0,0);
   detail=LabelOf("Aguardando dados do Tracker...",10,Muted);detail.AutoEllipsis=false;
   detail.TextAlign=ContentAlignment.TopLeft;detail.Padding=new Padding(0,5,0,0);
   root.Controls.Add(detail,0,1);
   var metrics=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=4,RowCount=1,Margin=new Padding(0)};
   for(int i=0;i<4;i++)metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25F));
   metrics.Controls.Add(Metric("Em execução","play",Green,out activeCount),0,0);
   metrics.Controls.Add(Metric("Jogos instalados","library",Accent,out installedCount),1,0);
   metrics.Controls.Add(Metric("Cadastrados","link",Color.FromArgb(112,195,240),out mappedCount),2,0);
   var last=Metric("Opera / GX","browser",Accent,out operaCount);last.Margin=new Padding(0);operaCount.Font=new Font("Segoe UI",19,FontStyle.Bold);metrics.Controls.Add(last,3,0);
   root.Controls.Add(metrics,0,2);
   root.Controls.Add(Section("play",out activeHeading,"Sessões atuais"),0,3);
   activeGrid=Grid(new[]{"Jogo","Estado","Aberto*","Em foco*","Atividade*","Origem","Identificação"},new[]{175,136,76,76,76,95,120},true);
   root.Controls.Add(TableArea(activeGrid,"Nenhum jogo em execução",out activeEmpty),0,4);
   root.Controls.Add(Section("history",out historyHeading,"Histórico de sessões"),0,5);
   historyGrid=Grid(new[]{"Jogo","Fim (hora local)","Aberto","Em foco","Atividade","Motivo"},new[]{175,130,80,80,80,150},false);
   root.Controls.Add(TableArea(historyGrid,"Suas sessões concluídas aparecerão aqui.",out historyEmpty),0,6);
   var bottom=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0,12,0,0)};
   bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
   footer=LabelOf("* Dados ao vivo estimados entre checkpoints.",9,Muted);footer.AutoEllipsis=false;
   bottom.Controls.Add(footer,0,0);
   var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.LeftToRight,AutoSize=true,WrapContents=false,Margin=new Padding(0)};
   buttons.Controls.Add(ButtonOf("Abrir dados","folder",()=>{try{if(Directory.Exists(folder))Process.Start("explorer.exe","\""+folder+"\"");else MessageBox.Show("O Tracker ainda não criou seus dados.");}catch(Exception ex){MessageBox.Show(ex.Message);}}));
   buttons.Controls.Add(ButtonOf("Fechar painel","close",()=>Close(),true));
   bottom.Controls.Add(buttons,1,0);root.Controls.Add(bottom,0,7);
   Controls.Add(root);
  }
  T Read<T>(string name,FileStamp stamp,T cached,ref bool error) where T:class {
   string path=Path.Combine(folder,name);
   try{
    var info=new FileInfo(path);
    if(!info.Exists){stamp.Clear();return null;}
    if(!stamp.Changed(info))return cached;
    T value;
    using(var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
    using(var sr=new StreamReader(fs,Encoding.UTF8))value=Store.Parse<T>(sr.ReadToEnd());
    if(value==null)throw new InvalidDataException("JSON vazio");
    stamp.Remember(info);return value;
   }catch{error=true;return cached;}
  }
  Config config;
  List<Game> library;
  void ReadHistory(ref bool error){
   string path=Path.Combine(folder,"sessions.jsonl");
   try{
    var info=new FileInfo(path);
    if(!info.Exists){if(history.Count>0){history.Clear();UpdateRows(historyGrid,new List<string[]>());}historyStamp.Clear();return;}
    if(!historyStamp.Changed(info))return;
    var recent=new Queue<Session>();var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    using(var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
     long offset=Math.Max(0,fs.Length-262144);
     fs.Seek(offset,SeekOrigin.Begin);
     using(var sr=new StreamReader(fs,Encoding.UTF8)){
      if(offset>0)sr.ReadLine(); // discard only the initial possibly truncated record
      string line;
      while((line=sr.ReadLine())!=null)try{
       var entry=Store.Parse<Session>(line);
       if(entry!=null&&!String.IsNullOrEmpty(entry.Id)&&ids.Add(entry.Id)){recent.Enqueue(entry);if(recent.Count>30)recent.Dequeue();}
      }catch{}
     }
    }
    history=recent.Reverse().ToList();historyStamp.Remember(info);
    var rows=history.Select(s=>new[]{s.Name??"—",LocalTime(s.EndedUtc),MonitorFormat.Duration(s.RunningSeconds),MonitorFormat.Duration(s.ForegroundSeconds),MonitorFormat.Duration(s.EstimatedActiveSeconds),MonitorFormat.Reason(s.Reason)}).ToList();
    UpdateRows(historyGrid,rows);
   }catch{error=true;}
  }
  static string LocalTime(string value){
   var utc=MonitorFormat.Utc(value);return utc==DateTime.MinValue?"—":utc.ToLocalTime().ToString("dd/MM  HH:mm:ss");
  }
  static void UpdateRows(DataGridView grid,List<string[]> rows){
   // Update only changed cells; retain scroll and selection while the table is live.
   if(grid.Rows.Count!=rows.Count){
    grid.Rows.Clear();
    foreach(var row in rows)grid.Rows.Add(row.Cast<object>().ToArray());
    grid.ClearSelection();
   }else{
    for(int r=0;r<rows.Count;r++)for(int c=0;c<rows[r].Length;c++)
     if(!String.Equals(Convert.ToString(grid.Rows[r].Cells[c].Value),rows[r][c],StringComparison.Ordinal))grid.Rows[r].Cells[c].Value=rows[r][c];
   }
  }
  void RefreshView(){
   if(busy||closing||IsDisposed||WindowState==FormWindowState.Minimized)return;
   busy=true;
   try{
    bool error=false;
    snapshot=Read("state.json",stateStamp,snapshot,ref error);
    config=Read("config.json",configStamp,config,ref error);
    library=Read("library.json",libStamp,library,ref error);
    ReadHistory(ref error);
    libraryCount=library==null?(int?)null:library.Count;
    knownCount=config==null||config.Games==null?(int?)null:config.Games.Count;
    DateTime now=DateTime.UtcNow;bool online=MonitorFormat.Online(snapshot,now);
    double age=MonitorFormat.Age(snapshot,now);
    var games=snapshot==null||snapshot.Games==null?new List<Session>():snapshot.Games.Where(s=>s!=null).ToList();
    status.Text=online?"●  TRACKER ONLINE":snapshot==null?"●  AGUARDANDO":"●  TRACKER OFFLINE";
    status.ForeColor=online?Green:Amber;
    activeCount.Text=online?games.Count.ToString():"—";
    installedCount.Text=libraryCount.HasValue?libraryCount.Value.ToString():"—";
    mappedCount.Text=knownCount.HasValue?knownCount.Value.ToString():"—";
    var apps=snapshot==null||snapshot.Applications==null?new List<ApplicationState>():snapshot.Applications;
    bool operaOpen=apps.Any(a=>a!=null&&(a.Id=="opera"||a.Id=="opera-gx"));
    bool operaFocused=apps.Any(a=>a!=null&&(a.Id=="opera"||a.Id=="opera-gx")&&a.Focused);
    operaCount.Text=!online||!snapshot.ApplicationsReady?"—":operaFocused?"Em foco":operaOpen?"Aberto":"Fechado";
    operaCount.ForeColor=online&&operaOpen?Green:Muted;
    string stamp=Double.IsInfinity(age)||age<0?"sem informação":Math.Floor(age).ToString("0")+"s atrás";
    string engine=snapshot==null?"Aguardando primeira leitura":(snapshot.Monitor??"Monitor não informado")+"  |  Checkpoint: "+stamp;
    string message;
    if(!online)message="Inicie o Tracker ou verifique se ele está na bandeja. Os dados abaixo podem ser antigos.";
    else if(games.Count==0)message="Nenhum jogo identificado. Se necessário, cadastre um executável pela bandeja.";
    else message=games.Count==1?"1 jogo identificado pelo Tracker.":games.Count+" jogos identificados pelo Tracker.";
    detail.Text=engine+"\r\n"+message;
    if(error)detail.Text+="  (Erro temporário de leitura; tentando novamente.)";
    activeHeading.Text=online?"Sessões atuais ("+games.Count+")":"Último estado registrado";
    var rows=new List<string[]>();
    foreach(var s in games){
     double add=MonitorFormat.Extra(snapshot,s,now);
     double focus=(s.State=="active"||s.State=="idle")?add:0;
     double activity=s.State=="active"?add:0;
     rows.Add(new[]{s.Name??"—",MonitorFormat.State(s.State),MonitorFormat.Duration(s.RunningSeconds+add),MonitorFormat.Duration(s.ForegroundSeconds+focus),MonitorFormat.Duration(s.EstimatedActiveSeconds+activity),MonitorFormat.Origin(s.Source),MonitorFormat.Evidence(s.Confidence)});
    }
    UpdateRows(activeGrid,rows);
    activeEmpty.Text=online?"Nenhum jogo em execução":"Aguardando o Tracker";
    activeEmpty.Visible=games.Count==0;
    activeGrid.Visible=games.Count>0;
    historyEmpty.Visible=history.Count==0;
    historyGrid.Visible=history.Count>0;
    historyHeading.Text="Histórico de sessões ("+history.Count+")";
    footer.Text="* Tempos ao vivo estimados. Fechar o painel não encerra o Tracker.";
   }finally{busy=false;}
  }
 }
}

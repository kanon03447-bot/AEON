using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using System.Reflection;
using System.Windows.Forms;
[assembly:AssemblyProduct("AEON Library")]
[assembly:AssemblyVersion("0.1.3.0")]
namespace Aeon {
 static class LibraryApp {
  public static string Sid{get{return System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;}}
  static int Targeted(string id,string parentPid,string request){
   int pid;Guid token;
   if(!Catalog.ValidId(id)||!Int32.TryParse(parentPid,out pid)||!Guid.TryParseExact(request,"N",out token))return 1;
   try{
    using(var parent=Process.GetProcessById(pid)){
     if(parent.HasExited||parent.ProcessName!="AEONLauncher")return 1;
     using(var cancel=EventWaitHandle.OpenExisting("Local\\AEONAchievementsCancel_"+Sid+"_"+request))
     using(var stop=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\AEONLibraryStop_"+Sid)){
      Func<bool> stopped=()=>parent.HasExited||cancel.WaitOne(0)||stop.WaitOne(0);
      if(stopped())return 1;
      var catalog=Catalog.Read();var g=catalog.Find(id);
      if((g==null||!(g.Owned||g.Installed||g.EverInstalled))&&!LibraryScan.SteamOnly().Any(game=>game.Id==id))return 1;
      System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
      int icons=512;return Sync.SyncAchievements(Settings.Read(),id,true,true,stopped,()=>{},ref icons);
     }
    }
   }catch(OperationCanceledException){return 1;}catch{return 1;}
  }
  [STAThread]static int Main(string[] args){
   if(args.Contains("--self-test"))return LibraryTests.Run();
   if(args.Length==4&&args[0]=="--achievements")return Targeted(args[1],args[2],args[3]);
   bool auto=args.Contains("--sync");
   bool created;using(var mutex=new Mutex(true,"Local\\AEONLibrary_"+Sid,out created)){
    if(!created){if(!auto)MessageBox.Show("A Library já está aberta ou sincronizando. Tente novamente em instantes.","AEON Library");return 0;}
    using(var stop=new EventWaitHandle(false,EventResetMode.ManualReset,"Local\\AEONLibraryStop_"+Sid)){
     stop.Reset();Directory.CreateDirectory(Catalog.Root);
     System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
     try{
      if(auto){
       var cfg=Settings.Read();if(cfg.Auto)Sync.Run(cfg,false,()=>stop.WaitOne(0),s=>{});return 0;
      }
      Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
      using(var f=new LibraryWindow(stop))Application.Run(f);
      return 0;
     }catch{if(!auto)MessageBox.Show("A Library não conseguiu abrir. Confira as configurações locais e tente novamente.","AEON Library");return 1;}
    }
   }
  }
 }
 sealed class LibraryWindow:Form {
  readonly EventWaitHandle stop;
  readonly TextBox steamId=new TextBox(),key=new TextBox(),search=new TextBox();
  readonly CheckBox auto=new CheckBox(),trailers=new CheckBox();
  readonly Button sync=new Button(),save=new Button();
  readonly Label summary=new Label(),status=new Label(),accountStatus=new Label();
  readonly ListView list=new ListView();
  readonly System.Windows.Forms.Timer clock=new System.Windows.Forms.Timer{Interval=350};
  Catalog catalog;Settings cfg;bool running,closing;volatile bool cancel;
  static readonly Color Bg=Color.FromArgb(16,24,33),Fg=Color.FromArgb(229,238,243),Mint=Color.FromArgb(139,241,213);
  public LibraryWindow(EventWaitHandle stopEvent){
   stop=stopEvent;cfg=Settings.Read();catalog=Catalog.Read();
   Text="AEON Library";MinimumSize=new Size(780,540);Size=new Size(980,720);StartPosition=FormStartPosition.CenterScreen;BackColor=Bg;ForeColor=Fg;
   Font=new Font("Segoe UI",10);Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
   var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(20),ColumnCount=1,RowCount=8};
   foreach(int h in new[]{42,36,42,46,38,38})layout.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
   layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,44));
   Controls.Add(layout);
   layout.Controls.Add(new Label{Text="AEON  /  Library",Font=new Font("Segoe UI",22,FontStyle.Bold),ForeColor=Mint,Dock=DockStyle.Fill},0,0);
   summary.Dock=DockStyle.Fill;layout.Controls.Add(summary,0,1);
   var account=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};
   account.Controls.Add(new Label{Text="SteamID64",AutoSize=true,Margin=new Padding(0,10,6,0)});
   steamId.Width=170;steamId.Text=cfg.SteamId??SteamRoot.RecentUser()??"";account.Controls.Add(steamId);
   account.Controls.Add(new Label{Text="Chave API",AutoSize=true,Margin=new Padding(12,10,6,0)});
   key.Width=190;key.UseSystemPasswordChar=true;
   try{key.Text=cfg.Key();}catch{}
   account.Controls.Add(key);
   var link=new LinkLabel{Text="Obter chave Steam",AutoSize=true,LinkColor=Mint,Margin=new Padding(10,10,0,0)};
   link.LinkClicked+=(o,e)=>{try{Process.Start("https://steamcommunity.com/dev/apikey");}catch{}};
   account.Controls.Add(link);layout.Controls.Add(account,0,2);
   var options=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};auto.Text="Atualizar com Tracker";auto.Checked=cfg.Auto;auto.AutoSize=true;trailers.Text="Baixar trailers";trailers.Checked=cfg.Trailers;trailers.AutoSize=true;
   options.Controls.Add(auto);options.Controls.Add(trailers);
   save.Text="Salvar";save.AutoSize=true;save.Click+=(o,e)=>SaveSettings();
   sync.Text="Sincronizar agora";sync.AutoSize=true;sync.Click+=(o,e)=>{if(running){cancel=true;status.Text="Cancelando após a operação atual…";}else BeginSync();};
   options.Controls.Add(save);options.Controls.Add(sync);layout.Controls.Add(options,0,3);
   accountStatus.Dock=DockStyle.Fill;layout.Controls.Add(accountStatus,0,4);
   var filter=new FlowLayoutPanel{Dock=DockStyle.Fill};filter.Controls.Add(new Label{Text="Buscar jogo",AutoSize=true,Margin=new Padding(0,8,10,0)});search.Width=330;search.TextChanged+=(o,e)=>RefreshList();filter.Controls.Add(search);layout.Controls.Add(filter,0,5);
   list.Dock=DockStyle.Fill;list.View=View.Details;list.FullRowSelect=true;list.GridLines=false;list.BackColor=Color.FromArgb(25,36,47);list.ForeColor=Fg;
   list.Columns.Add("Jogo",260);list.Columns.Add("Disponibilidade",135);list.Columns.Add("Steam",75);list.Columns.Add("Metadados",100);list.Columns.Add("Wallpaper",180);list.Columns.Add("Trailer",70);
   layout.Controls.Add(list,0,6);
   status.Dock=DockStyle.Fill;layout.Controls.Add(status,0,7);
   status.Text=catalog.LastWarning??"Pronto. Sincronize para importar os jogos e baixar mídia.";
   clock.Tick+=(o,e)=>{if(stop.WaitOne(0)){closing=true;cancel=true;if(!running)Close();}};clock.Start();
   FormClosing+=(o,e)=>{if(running){closing=true;cancel=true;e.Cancel=true;status.Text="Finalizando sincronização…";}};
   RefreshList();
  }
  bool SaveSettings(){
   try{
    string id=steamId.Text.Trim();if(id!=""&&!System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[0-9]{17}\z"))throw new FormatException("Informe seu SteamID64 (17 dígitos).");
    var next=new Settings{SteamId=id,Auto=auto.Checked,Trailers=trailers.Checked};next.SetKey(key.Text.Trim());next.Save();cfg=next;status.Text="Configuração salva.";return true;
   }catch(Exception ex){status.Text=ex.Message;return false;}
  }
  void RefreshList(){
   var games=catalog.Visible.ToList();summary.Text=games.Count+" títulos   •   "+games.Count(g=>g.Installed)+" instalados   •   "+games.Count(g=>g.Owned)+" da conta Steam";
   accountStatus.Text=catalog.OwnershipComplete?"Conta "+catalog.Account+"  •  Última consulta "+catalog.OwnedUpdated:"Sem consulta completa da conta. Configure SteamID e chave API.";
   string q=search.Text.Trim();list.BeginUpdate();list.Items.Clear();
   foreach(var g in games.Where(g=>g.Name.IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0).OrderByDescending(g=>g.Installed).ThenBy(g=>g.Name)){
    var row=new ListViewItem(g.Name);row.SubItems.Add(g.Installed?"Instalado":g.Owned?"Não instalado":"Anteriormente visto");row.SubItems.Add(g.Owned?(g.SteamMinutes/60.0).ToString("0.0")+" h":"—");row.SubItems.Add(g.MetaUpdated==null?"Pendente":"Em cache");row.SubItems.Add(Catalog.Media(g.Id,g.Wallpaper)!=null?(g.WallpaperSource=="steam-artwork"?"Arte ":"Captura ")+g.WallpaperWidth+"×"+g.WallpaperHeight:g.Installed?"Pendente":"—");row.SubItems.Add(Catalog.Media(g.Id,g.Trailer)!=null?"Salvo":"—");list.Items.Add(row);
   }
   list.EndUpdate();
  }
  void BeginSync(){
   if(!SaveSettings())return;
   running=true;cancel=false;sync.Text="Cancelar";save.Enabled=steamId.Enabled=key.Enabled=auto.Enabled=trailers.Enabled=false;
   var snapshot=cfg;ThreadPool.QueueUserWorkItem(_=>{
    string error=null;try{Sync.Run(snapshot,true,()=>cancel||stop.WaitOne(0),msg=>{try{BeginInvoke((Action)(()=>status.Text=msg));}catch{}});}catch{error="Não foi possível concluir. O cache já salvo foi preservado.";}
    try{BeginInvoke((Action)(()=>{
     running=false;sync.Text="Sincronizar agora";save.Enabled=steamId.Enabled=key.Enabled=auto.Enabled=trailers.Enabled=true;
     catalog=Catalog.Read();RefreshList();status.Text=error??(cancel?"Sincronização interrompida.":catalog.LastWarning??"Sincronização concluída.");if(closing)Close();
    }));}catch{}
   });
  }
  protected override void OnFormClosed(FormClosedEventArgs e){clock.Stop();clock.Dispose();base.OnFormClosed(e);}
 }
}

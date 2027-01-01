using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
[assembly:AssemblyProduct("AEON Vault")]
[assembly:AssemblyVersion("0.1.1.0")]
namespace Aeon {
 public static class VaultCatalog {
  sealed class GameRow{public string Id,Name,Exe,Root,Source;}
  sealed class Config{public List<GameRow> Games;}
  sealed class LinkRow{public string Id,Name,Exe,Rom,Core;}
  sealed class LinkConfig{public List<LinkRow> Links;}
  public static string Emulator(string exe){
   string n=Path.GetFileNameWithoutExtension(exe??"").ToLowerInvariant();
   foreach(string x in new[]{"retroarch","pcsx2","dolphin","duckstation","ppsspp","rpcs3","cemu","ryujinx","yuzu","mgba","desmume","melonds","snes9x","project64","xemu","xenia"})if(n.StartsWith(x))return x;
   return null;
  }
  public static List<VaultGame> Read(){
   var games=new Dictionary<string,VaultGame>(StringComparer.OrdinalIgnoreCase);
   string data=VaultWire.Root;
   try{string root=Path.Combine(data,"games");if(Directory.Exists(root))foreach(var dir in Directory.EnumerateDirectories(root))try{
    if(!VaultPath.Plain(dir))continue;var i=VaultWire.Read<VaultIndex>(Path.Combine(dir,"index.json"),null);
    if(i!=null&&!String.IsNullOrEmpty(i.GameId)&&!String.IsNullOrEmpty(i.Name))games[i.GameId]=i.Descriptor??new VaultGame{Id=i.GameId,Name=i.Name};
   }catch{}}catch{}
   Action<IEnumerable<GameRow>> add=rows=>{foreach(var x in rows??Enumerable.Empty<GameRow>())if(x!=null&&!String.IsNullOrEmpty(x.Id)&&!String.IsNullOrEmpty(x.Name)){
    VaultGame old;games.TryGetValue(x.Id,out old);
    games[x.Id]=new VaultGame{Id=x.Id,Name=x.Name,Exe=x.Exe??(old==null?null:old.Exe),Root=x.Root??(old==null?null:old.Root),Emulator=Emulator(x.Exe)};
   }};
   try{add(VaultWire.Read<List<GameRow>>(Path.Combine(VaultWire.Home,"Tracker","library.json"),new List<GameRow>()));}catch{}
   try{var c=VaultWire.Read<Config>(Path.Combine(VaultWire.Home,"Tracker","config.json"),null);if(c!=null)add(c.Games);}catch{}
   try{var l=VaultWire.Read<LinkConfig>(Path.Combine(VaultWire.Home,"Launcher","settings.json"),null);if(l!=null&&l.Links!=null)foreach(var x in l.Links){
    if(x==null||String.IsNullOrEmpty(x.Id))continue;VaultGame g;
    if(!games.TryGetValue(x.Id,out g)){if(String.IsNullOrEmpty(x.Name))continue;games[x.Id]=g=new VaultGame{Id=x.Id,Name=x.Name};}
    if(!String.IsNullOrEmpty(x.Exe))g.Exe=x.Exe;
    if(!String.IsNullOrEmpty(x.Rom)){g.Rom=x.Rom;g.Emulator=Emulator(g.Exe);g.Root=null;}
   }}catch{}
   return games.Values.Where(VaultWire.Valid).OrderBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
  }
  public static VaultGame Enrich(VaultGame request,IEnumerable<VaultGame> catalog){
   var old=catalog.FirstOrDefault(x=>VaultPath.Same(x.Id,request.Id));if(old!=null){
    if(String.IsNullOrEmpty(request.Exe))request.Exe=old.Exe;if(String.IsNullOrEmpty(request.Root))request.Root=old.Root;
    if(String.IsNullOrEmpty(request.Rom))request.Rom=old.Rom;if(String.IsNullOrEmpty(request.Emulator))request.Emulator=old.Emulator;
   }
   if(String.IsNullOrEmpty(request.Emulator))request.Emulator=Emulator(request.Exe);
   return request;
  }
 }
 static class Program {
  public static void Locked(Action work){
   using(var m=new Mutex(false,VaultWire.MutexName)){bool held=false;
    try{try{held=m.WaitOne(30000);}catch(AbandonedMutexException){held=true;}
     if(!held)throw new IOException("Outro backup está em andamento. Tente novamente.");work();
    }finally{if(held)m.ReleaseMutex();}
   }
  }
  internal static VaultPanelReply PanelData(VaultEngine engine,VaultGame g){
   var i=engine.Load(g);var d=engine.Discover(g,i);
   var reply=new VaultPanelReply{GameId=g.Id,Active=i.Active,Auto=i.Auto,Status=i.Status,Paths=d.Rules.Count,Registry=d.Registry,Interrupted=engine.Interrupted(g)};
   int remaining=1000;
   foreach(var p in i.Profiles){
    var row=new VaultPanelProfile{Id=p.Id,Name=p.Name,Count=p.Versions.Count};
    foreach(var id in p.Versions.Take(Math.Min(100,remaining)))try{
     var version=engine.Version(g,id);row.Versions.Add(new VaultPanelVersion{Id=id,Utc=version.Utc,Reason=version.Reason,Bytes=version.Bytes});remaining--;
    }catch{}
    reply.Profiles.Add(row);
   }return reply;
  }
  internal static VaultPanelReply PanelCommand(VaultEngine engine,VaultRequest req){
   if(!VaultWire.PanelValid(req))throw new IOException("Solicitação inválida.");
   var g=req.Games[0];var i=engine.Load(g);if(i.Descriptor!=null)VaultCatalog.Enrich(g,new[]{i.Descriptor});
   switch(req.Action){
    case "backup":engine.Backup(g,false);break;
    case "toggle":engine.Auto(g,!i.Auto);break;
    case "create":int n=2;while(i.Profiles.Any(p=>VaultPath.Same(p.Name,"Perfil "+n)))n++;engine.CreateProfile(g,"Perfil "+n,true);break;
    case "activate":if(i.Active!=req.Profile)engine.Switch(g,req.Profile);break;
    case "restore":engine.Switch(g,req.Profile,req.Version);break;
   }
   return PanelData(engine,g);
  }
  static int Panel(VaultEngine engine,VaultRequest req,string token){
   VaultPanelReply result=null;
   try{Locked(()=>result=PanelCommand(engine,req));}
   catch(Exception e){result=new VaultPanelReply{GameId=req.Games[0].Id,Error=e.Message};}
   string path=VaultWire.ReplyPath(token);if(!VaultPath.Plain(path))return 1;
   VaultWire.Atomic(path,result);return result.Error==null?0:1;
  }
  [STAThread]static int Main(string[] args){
   if(args.Length==1&&args[0]=="--self-test")return VaultTests.Run();
   try{
    var engine=new VaultEngine(VaultWire.Root,Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","save-rules.jsonl"));
    VaultRequest req=null;
    if(args.Length==1&&VaultWire.Token(args[0])){
     string path=Path.Combine(VaultWire.Requests,args[0]+".json");
     if(!VaultPath.Plain(path))return 1;
     req=VaultWire.Read<VaultRequest>(path,null);File.Delete(path);
     if(req==null||req.Protocol!=1||req.Games==null||req.Games.Count==0||req.Games.Count>128||req.Games.Any(x=>!VaultWire.Valid(x))||(req.Mode!="auto"&&req.Mode!="ui"&&!VaultWire.PanelValid(req)))return 1;
    }else if(args.Length!=0)return 1;
    if(req!=null&&req.Mode=="panel")return Panel(engine,req,args[0]);
    if(req!=null&&req.Mode=="auto"){
     try{Process.GetCurrentProcess().PriorityClass=ProcessPriorityClass.BelowNormal;}catch{}
     Thread.Sleep(2500);
     foreach(var g in req.Games.GroupBy(x=>x.Id,StringComparer.OrdinalIgnoreCase).Select(x=>x.First())){
      try{Locked(()=>{var prior=engine.Load(g).Descriptor;if(prior!=null)VaultCatalog.Enrich(g,new[]{prior});else VaultCatalog.Enrich(g,new VaultGame[0]);engine.Backup(g,true);});}
      catch(Exception ex){try{Locked(()=>engine.Error(g,"Backup automático: "+ex.Message));}catch{}}
     }return 0;
    }
    Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
    using(var f=new VaultForm(engine,req==null?null:req.Games[0]))Application.Run(f);
    return 0;
   }catch(Exception ex){if(args.Length==0)MessageBox.Show(ex.Message,"AEON Vault");return 1;}
  }
 }
 sealed class VaultForm:Form {
  static readonly Color Dark=Color.FromArgb(12,18,26),Surface=Color.FromArgb(23,33,44),Ink=Color.FromArgb(236,241,245),Dim=Color.FromArgb(150,165,179),Mint=Color.FromArgb(158,241,215);
  readonly VaultEngine engine;readonly List<VaultGame> games;
  readonly ComboBox title=new ComboBox();readonly ListBox profiles=new ListBox(),versions=new ListBox();
  readonly Label status=new Label(),summary=new Label(),confirmText=new Label();
  readonly CheckBox auto=new CheckBox();
  readonly List<Button> buttons=new List<Button>();readonly Button confirm, cancel;
  readonly System.Windows.Forms.Timer input=new System.Windows.Forms.Timer{Interval=75};
  readonly PadReader pads=new PadReader();readonly Stopwatch watch=Stopwatch.StartNew();
  readonly List<SaveVersion> shownVersions=new List<SaveVersion>();
  VaultGame current;VaultIndex index;Action pending;bool busy,loading,armed;int previous;long nextPad;
  public VaultForm(VaultEngine e,VaultGame initial){
   engine=e;games=VaultCatalog.Read();
   if(initial!=null){VaultCatalog.Enrich(initial,games);games.RemoveAll(x=>VaultPath.Same(x.Id,initial.Id));games.Insert(0,initial);}
   Text="AEON Vault";StartPosition=FormStartPosition.CenterScreen;ClientSize=new Size(980,650);MinimumSize=new Size(850,600);BackColor=Dark;ForeColor=Ink;Font=new Font("Segoe UI",10f);KeyPreview=true;
   var head=new Label{Text="VAULT",Font=new Font("Segoe UI Semibold",22),ForeColor=Mint,Location=new Point(22,15),Size=new Size(160,42)};
   title.Location=new Point(195,22);title.Size=new Size(750,32);title.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;title.DropDownStyle=ComboBoxStyle.DropDownList;title.BackColor=Surface;title.ForeColor=Ink;
   foreach(var g in games)title.Items.Add(g.Name);
   Controls.Add(head);Controls.Add(title);
   summary.Location=new Point(24,65);summary.Size=new Size(924,45);summary.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;summary.ForeColor=Dim;Controls.Add(summary);
   Label left=new Label{Text="Perfis",Location=new Point(24,113),Size=new Size(260,25),ForeColor=Mint};
   Label right=new Label{Text="Histórico de versões",Location=new Point(325,113),Size=new Size(430,25),ForeColor=Mint};Controls.Add(left);Controls.Add(right);
   profiles.Location=new Point(24,142);profiles.Size=new Size(280,304);profiles.Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Bottom;
   versions.Location=new Point(325,142);versions.Size=new Size(621,304);versions.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
   foreach(var list in new[]{profiles,versions}){list.BackColor=Surface;list.ForeColor=Ink;list.BorderStyle=BorderStyle.None;list.Font=new Font("Segoe UI",12);list.IntegralHeight=false;Controls.Add(list);}
   var actions=new FlowLayoutPanel{Location=new Point(24,460),Size=new Size(922,108),Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Bottom,WrapContents=true,BackColor=Dark};
   Controls.Add(actions);
   Action<string,Action> add=(label,act)=>{var b=MakeButton(label);b.Click+=(o,a)=>act();buttons.Add(b);actions.Controls.Add(b);};
   add("Ativar perfil",()=>Switch(false));add("Restaurar versão",()=>Switch(true));add("Novo perfil",NewProfile);add("Backup agora",()=>Run("Criando backup...",g=>engine.Backup(g,false)));
   add("Exportar",Export);add("Importar",Import);add("Adicionar arquivo",()=>AddPath(false));add("Adicionar pasta",()=>AddPath(true));add("Recuperar troca",Recover);
   auto.Text="Backup automático ao fechar";auto.ForeColor=Ink;auto.Location=new Point(24,575);auto.Size=new Size(295,30);auto.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;Controls.Add(auto);
   auto.CheckedChanged+=(o,a)=>{if(!loading&&current!=null&&!busy){bool enabled=auto.Checked;Run("Salvando preferência...",g=>engine.Auto(g,enabled));}};
   status.Location=new Point(24,608);status.Size=new Size(930,36);status.Anchor=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;status.ForeColor=Dim;Controls.Add(status);
   confirmText.Location=new Point(325,575);confirmText.Size=new Size(620,31);confirmText.Anchor=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;confirmText.ForeColor=Mint;confirmText.Visible=false;Controls.Add(confirmText);
   cancel=MakeButton("Cancelar");confirm=MakeButton("Confirmar");cancel.Location=new Point(674,608);confirm.Location=new Point(812,608);
   foreach(var b in new[]{cancel,confirm}){b.Anchor=AnchorStyles.Bottom|AnchorStyles.Right;b.Visible=false;Controls.Add(b);b.BringToFront();}
   cancel.Click+=(o,a)=>Cancel();confirm.Click+=(o,a)=>{var act=pending;Cancel();if(act!=null)act();};
   title.SelectedIndexChanged+=(o,a)=>{if(!loading&&!busy&&title.SelectedIndex>=0){current=games[title.SelectedIndex];RefreshGame(null,null);}};
   profiles.SelectedIndexChanged+=(o,a)=>{if(!loading&&!busy)RefreshVersions(null);};
   profiles.DoubleClick+=(o,a)=>Switch(false);versions.DoubleClick+=(o,a)=>Switch(true);
   input.Tick+=(o,a)=>PadInput();Activated+=(o,a)=>{armed=false;previous=0;};Deactivate+=(o,a)=>{armed=false;previous=0;};
   FormClosing+=(o,a)=>{if(busy){a.Cancel=true;status.Text="Aguarde o término da operação.";}};FormClosed+=(o,a)=>{input.Stop();input.Dispose();};
   Shown+=(o,a)=>{if(games.Count>0){title.SelectedIndex=0;profiles.Focus();}else{summary.Text="Nenhum jogo conhecido. Abra um jogo com o Tracker ou cadastre-o no Launcher.";EnabledActions(false);}input.Start();};
  }
  Button MakeButton(string text){var b=new Button{Text=text,Size=new Size(142,43),Margin=new Padding(0,0,7,7),FlatStyle=FlatStyle.Flat,BackColor=Surface,ForeColor=Ink,UseVisualStyleBackColor=false};b.FlatAppearance.BorderColor=Color.FromArgb(46,66,76);return b;}
  SaveProfile SelectedProfile(){return index!=null&&profiles.SelectedIndex>=0&&profiles.SelectedIndex<index.Profiles.Count?index.Profiles[profiles.SelectedIndex]:null;}
  SaveVersion SelectedVersion(){return versions.SelectedIndex>=0&&versions.SelectedIndex<shownVersions.Count?shownVersions[versions.SelectedIndex]:null;}
  static string SizeText(long n){return n<1024?n+" B":n<1024*1024?(n/1024.0).ToString("0.0")+" KB":(n/1048576.0).ToString("0.0")+" MB";}
  void RefreshGame(string profile,string version){
   if(current==null)return;loading=true;
   try{
    index=engine.Load(current);var d=engine.Discover(current,index);
    summary.Text=d.Rules.Count+" caminhos conhecidos  ·  "+(d.Registry?"Saves no Registro: troca bloqueada  ·  ":"")+(SaveDiscovery.SteamId(current)!=null?"Steam Cloud não é alterada.":"Backups locais.");
    profiles.Items.Clear();foreach(var p in index.Profiles)profiles.Items.Add((p.Id==index.Active?"●  ":"     ")+p.Name+"   ("+p.Versions.Count+")");
    int i=index.Profiles.FindIndex(p=>p.Id==(profile??index.Active));profiles.SelectedIndex=Math.Max(0,i);
    auto.Checked=index.Auto;status.Text=index.Status??(d.Rules.Count==0?"Adicione os caminhos de save deste jogo.":"O primeiro backup cria o histórico.");
    if(engine.Interrupted(current))status.Text="Troca interrompida. Use Recuperar troca.";
    RefreshVersions(version);EnabledActions(true);
   }catch(Exception ex){status.Text=ex.Message;EnabledActions(false);}
   finally{loading=false;}
  }
  void RefreshVersions(string selected){
   versions.Items.Clear();shownVersions.Clear();var p=SelectedProfile();if(p==null)return;
   foreach(string id in p.Versions)try{
    var v=engine.Version(current,id);shownVersions.Add(v);DateTime t;string stamp=DateTime.TryParse(v.Utc,out t)?t.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss"):v.Utc;
    versions.Items.Add(stamp+"   ·   "+v.Reason+"   ·   "+v.Files.Count+" arquivos   ·   "+SizeText(v.Bytes));
   }catch{}
   if(shownVersions.Count>0)versions.SelectedIndex=Math.Max(0,shownVersions.FindIndex(v=>v.Id==selected));
  }
  void EnabledActions(bool on){foreach(var b in buttons)b.Enabled=on;title.Enabled=!busy;profiles.Enabled=on;versions.Enabled=on;auto.Enabled=on;}
  void Run(string message,Action<VaultGame> work){
   if(current==null||busy)return;var g=current;var profile=SelectedProfile();string pick=profile==null?null:profile.Id;
   busy=true;EnabledActions(false);status.Text=message;
   ThreadPool.QueueUserWorkItem(_=>{
    string error=null;try{Program.Locked(()=>work(g));}catch(Exception ex){error=ex.Message;}
    try{BeginInvoke(new Action(()=>{busy=false;RefreshGame(pick,null);if(error!=null)status.Text=error;else if(!String.IsNullOrEmpty(index.Status))status.Text=index.Status;profiles.Focus();}));}catch{}
   });
  }
  void Ask(string text,Action action){
   if(busy||pending!=null)return;
   pending=action;confirmText.Text=text;confirmText.Visible=true;status.Visible=false;cancel.Visible=confirm.Visible=true;EnabledActions(false);title.Enabled=false;cancel.Focus();armed=false;previous=0;
  }
  void Cancel(){pending=null;confirmText.Visible=cancel.Visible=confirm.Visible=false;status.Visible=true;EnabledActions(true);profiles.Focus();armed=false;previous=0;}
  void Switch(bool historical){
   var p=SelectedProfile();var v=SelectedVersion();if(p==null||p.Versions.Count==0||(historical&&v==null)){status.Text="Selecione um perfil com backup.";return;}
   if(!historical&&p.Id==index.Active){status.Text="Esse perfil já está ativo.";return;}
   string id=p.Id,version=historical?v.Id:null;
   Ask("Salvar o atual e "+(historical?"restaurar a versão?":"ativar "+p.Name+"?"),()=>Run("Verificando saves e sincronização...",g=>engine.Switch(g,id,version)));
  }
  void NewProfile(){
   if(current==null||busy)return;using(var f=new Form{Text="Novo perfil",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(390,190),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Dark,ForeColor=Ink,Font=Font,KeyPreview=true}){
    var text=new TextBox{Location=new Point(18,35),Size=new Size(354,29),BackColor=Surface,ForeColor=Ink,MaxLength=64};
    var label=new Label{Text="Nome do perfil",Location=new Point(18,10),AutoSize=true};var copy=new CheckBox{Text="Copiar saves atuais (desmarque para criar vazio)",Checked=true,Location=new Point(18,79),Size=new Size(360,40)};
    var create=MakeButton("Criar");create.Location=new Point(230,133);create.DialogResult=DialogResult.OK;
    f.Controls.AddRange(new Control[]{label,text,copy,create});f.AcceptButton=create;
    if(f.ShowDialog(this)==DialogResult.OK){string name=text.Text;bool duplicate=copy.Checked;Run("Criando perfil...",g=>engine.CreateProfile(g,name,duplicate));}
   }
  }
  void AddPath(bool directory){
   if(current==null||busy)return;
   if(directory){using(var d=new FolderBrowserDialog{Description="Selecione somente a pasta que contém os saves."})if(d.ShowDialog(this)==DialogResult.OK){string path=d.SelectedPath;Run("Registrando caminho...",g=>engine.AddManual(g,path,true));}}
   else using(var d=new OpenFileDialog{Title="Selecione o arquivo de save",Multiselect=true})if(d.ShowDialog(this)==DialogResult.OK){var files=d.FileNames;Run("Registrando arquivos...",g=>{foreach(var f in files)engine.AddManual(g,f,false);});}
  }
  void Export(){var v=SelectedVersion();if(v==null)return;using(var d=new SaveFileDialog{Filter="AEON Vault|*.aeonvault",FileName="backup-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".aeonvault",OverwritePrompt=false})if(d.ShowDialog(this)==DialogResult.OK){string file=d.FileName,id=v.Id;Run("Exportando...",g=>engine.Export(g,id,file));}}
  void Import(){if(current==null)return;using(var d=new OpenFileDialog{Filter="AEON Vault|*.aeonvault"})if(d.ShowDialog(this)==DialogResult.OK){string file=d.FileName,name="Importado "+DateTime.Now.ToString("yyyyMMdd HHmmss");Run("Validando importação...",g=>engine.Import(g,file,name));}}
  void Recover(){if(current==null||!engine.Interrupted(current)){status.Text="Nenhuma troca interrompida.";return;}Ask("Preservar o estado atual e recuperar a troca?",()=>Run("Recuperando...",g=>engine.Recover(g)));}
  void PadInput(){
   if(!ContainsFocus||busy)return;int bits=pads.Read(watch.ElapsedMilliseconds,true);
   if(bits==0){armed=true;previous=0;return;}if(!armed)return;
   int hit=bits&~previous;previous=bits;if(hit==0)return;
   if((hit&Pad.B)!=0){if(pending!=null)Cancel();else Close();return;}
   if(pending!=null){if((hit&(Pad.Left|Pad.Right|Pad.Up|Pad.Down))!=0){if(cancel.Focused)confirm.Focus();else cancel.Focus();}else if((hit&Pad.A)!=0){if(confirm.Focused)confirm.PerformClick();else cancel.PerformClick();}return;}
   if((hit&Pad.X)!=0){Run("Criando backup...",g=>engine.Backup(g,false));return;}
   if((hit&Pad.Y)!=0){NewProfile();return;}
   if((hit&Pad.Left)!=0||(hit&Pad.LB)!=0){SelectNextControl(ActiveControl,false,true,true,true);return;}
   if((hit&Pad.Right)!=0||(hit&Pad.RB)!=0){SelectNextControl(ActiveControl,true,true,true,true);return;}
   var list=ActiveControl as ListBox;
   if((hit&(Pad.Up|Pad.Down))!=0){
    int delta=(hit&Pad.Up)!=0?-1:1;
    if(list!=null&&list.Items.Count>0)list.SelectedIndex=Math.Max(0,Math.Min(list.Items.Count-1,list.SelectedIndex+delta));
    else if(title.Focused&&title.Items.Count>0)title.SelectedIndex=Math.Max(0,Math.Min(title.Items.Count-1,title.SelectedIndex+delta));
    else SelectNextControl(ActiveControl,delta>0,true,true,true);return;
   }
   if((hit&Pad.A)!=0){if(profiles.Focused)Switch(false);else if(versions.Focused)Switch(true);else if(auto.Focused)auto.Checked=!auto.Checked;else if(ActiveControl is Button)((Button)ActiveControl).PerformClick();else profiles.Focus();}
  }
  protected override bool ProcessCmdKey(ref Message msg,Keys key){if(key==Keys.Escape&&!busy){if(pending!=null)Cancel();else Close();return true;}return base.ProcessCmdKey(ref msg,key);}
 }
}

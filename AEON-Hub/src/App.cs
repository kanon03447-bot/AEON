using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
[assembly:AssemblyProduct("AEON Hub")]
[assembly:AssemblyVersion("0.2.1.0")]

namespace AeonHub {
 static class Program {
  [STAThread]static int Main(string[] args){
   if(args.Length==1&&args[0]=="--self-test")return Tests.Run();
   if(args.Length==2&&args[0]=="--verify-release")return Tests.Release(args[1]);
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   using(var w=new HubForm())Application.Run(w);return 0;
  }
 }
 sealed class HubForm:Form {
  readonly ListView list=new ListView();
  readonly Label status=new Label();
  readonly Button refresh=new Button(),install=new Button(),all=new Button(),open=new Button(),remove=new Button(),verify=new Button(),local=new Button();
  readonly CheckBox startup=new CheckBox();
  readonly Color bg=Color.FromArgb(14,20,28),panel=Color.FromArgb(28,40,51),ink=Color.FromArgb(234,241,244),mint=Color.FromArgb(146,232,208),dim=Color.FromArgb(155,173,185);
  readonly Dictionary<string,string> descriptions=new Dictionary<string,string>{{"Tracker","Detecção e orquestração"},{"Audio","Automação do Opera GX"},{"Launcher","Interface de jogos"},{"Library","Catálogo e conquistas"},{"Vault","Saves e perfis"},{"Hub","Gerenciamento de módulos"}};
  Catalog catalog;bool busy,rendering;string stagedHub,stagedVersion;readonly Dictionary<string,string> failures=new Dictionary<string,string>();
  public HubForm(){
   Text="AEON Hub "+Core.Version;ClientSize=new Size(930,560);MinimumSize=new Size(870,530);BackColor=bg;ForeColor=ink;Font=new Font("Segoe UI",10);StartPosition=FormStartPosition.CenterScreen;
   var title=new Label{Text="AEON  /  Hub",Font=new Font("Segoe UI Semibold",26),ForeColor=mint,AutoSize=true,Location=new Point(28,18)};Controls.Add(title);
   var sub=new Label{Text="Instalação e atualização de módulos",ForeColor=dim,AutoSize=true,Location=new Point(32,77)};Controls.Add(sub);
   list.SetBounds(30,120,870,271);list.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Bottom;list.View=View.Details;list.FullRowSelect=true;list.MultiSelect=false;list.HideSelection=false;list.ShowItemToolTips=true;list.BorderStyle=BorderStyle.None;list.BackColor=panel;list.ForeColor=ink;
   foreach(var x in new[]{"Módulo","Função","Instalado","Disponível","RAM","Estado"})list.Columns.Add(x,x=="Função"?235:x=="Estado"?150:110);
   Controls.Add(list);list.SelectedIndexChanged+=(s,e)=>{Buttons();string id=Selected();if(id!=null&&!busy&&failures.ContainsKey(id))SetStatus(failures[id],true);};
   Add(install,"Instalar / atualizar",30,405,170,true);Add(all,"Atualizar todos",208,405,144,false);Add(refresh,"Buscar versões",360,405,146,false);Add(open,"Abrir",514,405,95,false);Add(verify,"Verificar",617,405,100,false);Add(remove,"Remover",725,405,100,false);
   Add(local,"Instalar este Hub",30,455,170,false);
   startup.Text="Tracker com Windows";startup.ForeColor=dim;startup.AutoSize=true;startup.Location=new Point(219,466);startup.Anchor=AnchorStyles.Left|AnchorStyles.Bottom;Controls.Add(startup);
   status.Text="Pronto";status.ForeColor=dim;status.SetBounds(30,510,870,45);status.Anchor=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;Controls.Add(status);
   refresh.Click+=(s,e)=>RefreshCatalog();install.Click+=(s,e)=>InstallSelected();all.Click+=(s,e)=>UpdateAll();local.Click+=(s,e)=>InstallLocal();verify.Click+=(s,e)=>{string id=Selected();if(id!=null)Run(()=>{Core.Verified(id);return "Integridade confirmada: "+id;});};
   remove.Click+=(s,e)=>{string id=Selected();if(id!=null&&Confirm("Remover "+id+" preservando todos os dados?"))Run(()=>{Core.Remove(id);return "Módulo removido.";});};
   open.Click+=(s,e)=>OpenSelected();
   startup.CheckedChanged+=(s,e)=>{if(!rendering)try{Core.SetStartup(startup.Checked);}catch(Exception ex){SetStatus(ex.Message,true);Render();}};
   FormClosing+=(s,e)=>{if(busy){e.Cancel=true;SetStatus("Aguarde a operação terminar.",false);}};
   catalog=Core.Cached();Render();Shown+=(s,e)=>RefreshCatalog();
  }
  void Add(Button b,string t,int x,int y,int w,bool accent){b.Text=t;b.SetBounds(x,y,w,40);b.Anchor=AnchorStyles.Left|AnchorStyles.Bottom;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;b.BackColor=accent?mint:panel;b.ForeColor=accent?bg:ink;Controls.Add(b);}
  string Selected(){return list.SelectedItems.Count==1?(string)list.SelectedItems[0].Tag:null;}
  Package Remote(string id){return catalog==null?null:catalog.Modules.FirstOrDefault(m=>m.Id==id);}
  bool Confirm(string msg){return MessageBox.Show(this,msg,"AEON",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;}
  void SetStatus(string s,bool error){status.Text=s;status.ForeColor=error?Color.Salmon:mint;}
  void ShowResult(string s,bool error){SetStatus(s,error);MessageBox.Show(this,s,"AEON Hub",MessageBoxButtons.OK,error?MessageBoxIcon.Warning:MessageBoxIcon.Information);}
  bool HubReady(Package m){return m!=null&&stagedVersion==m.Version&&stagedHub!=null&&File.Exists(Path.Combine(stagedHub,"AEONHub.exe"));}
  void Buttons(){
   string id=Selected();var m=id==null?null:Core.Installed(id);var remote=id==null?null:Remote(id);
   list.Enabled=!busy;
   install.Text=id=="Hub"?"Baixar / abrir pasta":"Instalar / atualizar";
   refresh.Enabled=!busy;all.Enabled=!busy&&catalog!=null;verify.Enabled=!busy&&m!=null;install.Enabled=!busy&&remote!=null&&(m==null||new Version(m.Version)<=new Version(remote.Version));open.Enabled=!busy&&m!=null&&id!="Hub";remove.Enabled=!busy&&m!=null&&new[]{"Launcher","Library","Vault"}.Contains(id);startup.Enabled=!busy&&Core.Installed("Tracker")!=null;
   local.Enabled=!busy&&Remote("Hub")!=null&&Remote("Hub").Version==Core.Version&&!Core.Same(Path.GetDirectoryName(Application.ExecutablePath),Core.Folder("Hub"));
  }
  void Render(){
   string chosen=Selected();list.BeginUpdate();list.Items.Clear();
   foreach(string id in Core.Ids){
    var m=Core.Installed(id);var r=Remote(id);string state=m==null?"Não instalado":"Instalado",ram="—";
    if(m!=null&&r!=null&&new Version(m.Version)<new Version(r.Version))state="Atualização";
    if(id=="Hub"&&HubReady(r)&&(m==null||m.Version!=r.Version))state="Pronto p/ instalar";
    if(failures.ContainsKey(id))state="Falhou — ver erro";
    long total=0;try{foreach(var p in Process.GetProcessesByName("AEON"+id))using(p){if(p.SessionId==Process.GetCurrentProcess().SessionId)total+=p.WorkingSet64;}}catch{}
    if(total>0){ram=(total/1048576.0).ToString("0.0")+" MB";if(state=="Instalado")state="Em execução";}
    var it=new ListViewItem(new[]{id,descriptions[id],m==null?"—":m.Version,r==null?"—":r.Version,ram,state});it.Tag=id;if(failures.ContainsKey(id)){it.ForeColor=Color.Salmon;it.ToolTipText=failures[id];}else if(state=="Atualização"||state=="Pronto p/ instalar")it.ForeColor=mint;list.Items.Add(it);if(id==chosen)it.Selected=true;
   }
   if(list.SelectedItems.Count==0&&list.Items.Count>0)list.Items[0].Selected=true;
   list.EndUpdate();rendering=true;startup.Checked=Core.Startup();rendering=false;Buttons();
  }
  void Run(Func<string> job,bool report=false){
   if(busy)return;busy=true;Buttons();SetStatus("Trabalhando…",false);
   Task.Factory.StartNew(job).ContinueWith(t=>{
    if(IsDisposed)return;
    try{BeginInvoke((Action)(()=>{busy=false;if(t.IsFaulted){Render();ShowResult(t.Exception.GetBaseException().Message,true);}else{Render();if(report)ShowResult(t.Result,failures.Count>0);else SetStatus(t.Result,false);}}));}catch{}
   });
  }
  void RefreshCatalog(){Run(()=>{catalog=Core.Refresh();return "Catálogo verificado e atualizado.";});}
  string StageHub(Catalog c,Package m){
   if(!HubReady(m)){string work=Core.Work();stagedHub=Core.Prepare(c,m,work);stagedVersion=m.Version;}
   Process.Start(new ProcessStartInfo{FileName=stagedHub,UseShellExecute=true});
   return "Hub "+m.Version+" baixado. Feche este Hub, abra AEONHub.exe na pasta e clique em Instalar este Hub.";
  }
  string InstallWithReport(Catalog c,Package m){
   try{string result=InstallOne(c,m);failures.Remove(m.Id);return result;}
   catch(Exception e){failures[m.Id]=m.Id+": "+e.Message;throw new IOException(failures[m.Id],e);}
  }
  void InstallSelected(){
   var id=Selected();var m=Remote(id);if(m==null)return;
   if(id=="Hub"){
    if(!Confirm("Baixar (ou abrir a pasta) do Hub "+m.Version+"? Feche esta janela antes de abrir a nova versão e confirme a instalação nela."))return;
    var hc=catalog;Run(()=>StageHub(hc,m),true);return;
   }
   if(id!="Tracker"&&Core.Installed("Tracker")==null){SetStatus("Instale o Tracker primeiro.",true);return;}
   if(!Confirm("Instalar "+id+" "+m.Version+"? Feche os jogos, Tracker e o módulo. Os arquivos serão verificados; nenhum instalador baixado será executado."))return;
   var c=catalog;Run(()=>InstallWithReport(c,m),true);
  }
  string InstallOne(Catalog c,Package m){
   Core.EnsureIdle(m.Id);string work=Core.Work();string stage=Core.Prepare(c,m,work);
   var remains=Core.Install(m,stage);Core.FinishWork(work,m);return m.Id+" "+m.Version+" instalado e verificado."+(remains.Count==0?" Versão anterior removida.":" Arquivos antigos não reconhecidos preservados: "+String.Join("; ",remains));
  }
  void UpdateAll(){
   if(catalog==null)return;var c=catalog;
   var pending=Core.Ids.Select(id=>Remote(id)).Where(m=>Core.NeedsUpdate(m,Core.Installed(m.Id),Core.Version)).ToList();
   if(pending.Count==0){SetStatus("Todos os módulos instalados estão atualizados. Para instalar o Hub portátil, use Instalar este Hub.",false);return;}
   if(!Confirm("Atualizar "+String.Join(", ",pending.Select(m=>m.Id))+"? Feche os jogos, Tracker, módulos e Opera (para Audio). O Hub será baixado separadamente."))return;
   Run(()=>{
    var results=new List<string>();bool failed=false;
    foreach(var m in pending){
     try{results.Add(m.Id=="Hub"?StageHub(c,m):InstallWithReport(c,m));failures.Remove(m.Id);}
     catch(Exception e){failed=true;failures[m.Id]=m.Id+": "+e.Message;results.Add(failures[m.Id]);}
    }
    string summary=String.Join("\r\n\r\n",results);
    return summary+(failed?"\r\n\r\nCorrija os bloqueios e tente novamente.":"\r\n\r\nReabra o Tracker quando terminar.");
   },true);
  }
  void InstallLocal(){
   var m=Remote("Hub");if(m==null||m.Version!=Core.Version)return;
   if(!Confirm("Instalar este Hub no menu Iniciar? Feche qualquer Hub anterior. A instalação local será substituída sem alterar dados."))return;
   string src=Path.GetDirectoryName(Application.ExecutablePath);
   Run(()=>{
    string stage=Path.Combine(Core.Work(),"stage");Directory.CreateDirectory(stage);
    foreach(var f in m.Files){string from=Path.Combine(src,f.Path),to=Path.Combine(stage,f.Path);Core.Check(from,f);File.Copy(from,to);Core.MarkInternet(to);}
    var remains=Core.Install(m,stage);
    string target=Path.Combine(Core.Folder("Hub"),"AEONHub.exe");
    try{
     Type t=Type.GetTypeFromProgID("WScript.Shell");object shell=Activator.CreateInstance(t);string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"AEON Hub.lnk");
     object link=t.InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});Type lt=link.GetType();
     lt.InvokeMember("TargetPath",BindingFlags.SetProperty,null,link,new object[]{target});
     lt.InvokeMember("WorkingDirectory",BindingFlags.SetProperty,null,link,new object[]{Core.Root});
     lt.InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
    }catch{return "Hub instalado. Abra "+target+" (atalho indisponível).";}
    return "Hub "+m.Version+" instalado e verificado no Menu Iniciar."+(remains.Count==0?" Versão anterior removida.":" Arquivos antigos preservados: "+String.Join("; ",remains));
   },true);
  }
  void OpenSelected(){
   string id=Selected();if(id==null)return;
   try{
    if(id=="Audio"){Process.Start(new ProcessStartInfo{FileName=Path.Combine(Core.Folder(id),"extension"),UseShellExecute=true});return;}
    string target=id=="Launcher"?"Tracker":id;
    Core.Verified(target);
    string exe=Path.Combine(Core.Folder(target),"AEON"+target+".exe");
    string args=id=="Launcher"?"--launcher":id=="Tracker"?"--quiet":"";
    Process.Start(new ProcessStartInfo{FileName=exe,Arguments=args,WorkingDirectory=Core.Folder(target),UseShellExecute=true});
    if(id=="Tracker")Process.Start(new ProcessStartInfo{FileName=Path.Combine(Core.Folder(target),"AEONMonitor.exe"),UseShellExecute=true});
   }catch(Exception e){SetStatus(e.Message,true);}
  }
 }
}

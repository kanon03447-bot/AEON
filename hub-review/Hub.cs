using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Aeon.HubReview {
    public sealed class Catalog { public int Schema {get;set;} public Module[] Modules {get;set;} }
    public sealed class Module { public string Id {get;set;} public string Version {get;set;} }
    public sealed class Marker { public string Product {get;set;} public string Version {get;set;} }
    public static class Policy {
        public const string CatalogUrl="https://raw.githubusercontent.com/kanon03447-bot/AEON/main/catalog.json";
        public const string ReleaseUrl="https://github.com/kanon03447-bot/AEON/releases";
        public static readonly string[] Ids={"Tracker","Audio","Launcher","Library","Vault","Hub"};
        public static readonly string[] Descriptions={"Detecção e orquestração","Automação do Opera GX","Interface de jogos","Catálogo e conquistas","Saves e perfis","Gerenciador de módulos"};
        public static bool Known(string id) { return Array.IndexOf(Ids,id)>=0; }
        public static bool ValidVersion(string s) {
            Version v; return s!=null && System.Text.RegularExpressions.Regex.IsMatch(s,@"^\d{1,6}\.\d{1,6}\.\d{1,6}$") && Version.TryParse(s,out v);
        }
        public static Dictionary<string,string> ParseCatalog(string json) {
            if(json==null || json.Length>2*1024*1024) throw new InvalidDataException("Catálogo grande ou ausente.");
            var serializer=new JavaScriptSerializer {MaxJsonLength=2*1024*1024,RecursionLimit=32};
            var c=serializer.Deserialize<Catalog>(json);
            if(c==null || c.Schema!=1 || c.Modules==null || c.Modules.Length!=Ids.Length) throw new InvalidDataException("Catálogo inválido.");
            var result=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var m in c.Modules) {
                if(m==null || !Known(m.Id) || !ValidVersion(m.Version) || result.ContainsKey(m.Id)) throw new InvalidDataException("Módulo ou versão inválidos.");
                result.Add(m.Id,m.Version);
            }
            return result;
        }
        public static Dictionary<string,string> FetchCatalog() {
            var req=(HttpWebRequest)WebRequest.Create(CatalogUrl);
            req.AllowAutoRedirect=false;req.Timeout=15000;req.ReadWriteTimeout=15000;req.UserAgent="AEON-Hub-Review/0.2.0";
            using(var response=(HttpWebResponse)req.GetResponse()) {
                if(response.StatusCode!=HttpStatusCode.OK || response.ContentLength>2*1024*1024) throw new IOException("Resposta inesperada do catálogo.");
                using(var stream=response.GetResponseStream()) using(var buffer=new MemoryStream()) {
                    var chunk=new byte[8192];int count;
                    while((count=stream.Read(chunk,0,chunk.Length))>0) {
                        if(buffer.Length+count>2*1024*1024) throw new IOException("Catálogo excede o limite.");
                        buffer.Write(chunk,0,count);
                    }
                    return ParseCatalog(new UTF8Encoding(false,true).GetString(buffer.ToArray()));
                }
            }
        }
        public static bool Plain(string path) {
            try {
                var p=Path.GetFullPath(path);
                while(!String.IsNullOrEmpty(p)) {
                    try { if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0) return false; }
                    catch(FileNotFoundException){} catch(DirectoryNotFoundException){}
                    var parent=Directory.GetParent(p);
                    if(parent==null) break;
                    p=parent.FullName;
                }
                return true;
            } catch { return false; }
        }
        public static string Installed(string root,string id) {
            if(!Known(id)) return null;
            var dir=Path.Combine(root,id);
            try {
                if(!Plain(dir)) return null;
                if(id=="Audio") {
                    var f=Path.Combine(dir,"aeon-audio-install.txt"); var exe=Path.Combine(dir,"AEONAudio.exe");
                    if(!Plain(f)||!Plain(exe)||!File.Exists(exe)||!File.Exists(f)||new FileInfo(f).Length>1024) return null;
                    var v=File.ReadAllText(f).Trim();
                    const string prefix="AEON Audio ";
                    return v.StartsWith(prefix,StringComparison.Ordinal)&&ValidVersion(v.Substring(prefix.Length))&&FileVersionInfo.GetVersionInfo(exe).ProductName=="AEON Audio"?v.Substring(prefix.Length):null;
                }
                var marker=Path.Combine(dir,"aeon-install.json");
                if(!Plain(marker)||!File.Exists(marker)||new FileInfo(marker).Length>1024*1024) return null;
                var m=new JavaScriptSerializer().Deserialize<Marker>(File.ReadAllText(marker));
                return m!=null && m.Product=="AEON."+id && ValidVersion(m.Version)?m.Version:null;
            } catch {return null;}
        }
        public static string Memory(string root,string id) {
            if(id=="Hub") { using(var self=Process.GetCurrentProcess()) return String.Format("{0:N1} MB",self.WorkingSet64/1048576.0); }
            if(!Known(id))return "—";
            var expected=Path.Combine(root,id,"AEON"+id+".exe");
            long total=0;bool matched=false;
            try {
                foreach(var p in Process.GetProcessesByName("AEON"+id)) {
                    using(p) {try {
                        if(String.Equals(p.MainModule.FileName,expected,StringComparison.OrdinalIgnoreCase)){
                            total+=p.WorkingSet64;matched=true;
                        }
                    }catch{}}
                }
            }catch{}
            return matched?String.Format("{0:N1} MB",total/1048576.0):"—";
        }
        public static string Sha256(string file) {
            if(!Plain(file)) throw new IOException("Arquivo ou caminho não regular.");
            using(var s=File.OpenRead(file)) using(var hash=SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(s)).Replace("-","").ToLowerInvariant();
        }
    }
    public sealed class Hub : Form {
        readonly Color bg=Color.FromArgb(17,18,16), surface=Color.FromArgb(41,42,38), ink=Color.FromArgb(228,224,208), dim=Color.FromArgb(177,173,157);
        readonly string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AEON","Programs");
        readonly ListView list=new ListView();
        readonly Label status=new Label();
        readonly Button refresh=new Button();
        Dictionary<string,string> available=new Dictionary<string,string>();
        public Hub() {
            Text="AEON Hub • revisão 0.2.0"; BackColor=bg; ForeColor=ink; Font=new Font("Segoe UI",10); StartPosition=FormStartPosition.CenterScreen; ClientSize=new Size(850,500); MinimumSize=new Size(730,470);
            var title=new Label {Text="A E O N   /   H U B",Font=new Font("Segoe UI Semibold",25),ForeColor=ink,AutoSize=true,Location=new Point(24,18)};
            Controls.Add(title);
            var subtitle=new Label {Text="Catálogo e integridade • nenhuma instalação automática",ForeColor=dim,AutoSize=true,Location=new Point(29,70)}; Controls.Add(subtitle);
            list.View=View.Details;list.FullRowSelect=true;list.MultiSelect=false;list.HeaderStyle=ColumnHeaderStyle.Nonclickable;list.BorderStyle=BorderStyle.None;list.BackColor=surface;list.ForeColor=ink;list.SetBounds(28,110,794,255);list.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
            list.Columns.Add("Módulo",115);list.Columns.Add("Função",190);list.Columns.Add("Instalado",100);list.Columns.Add("Catálogo",100);list.Columns.Add("RAM",90);list.Columns.Add("Estado",190);Controls.Add(list);
            AddButton(refresh,"Buscar versões",28,383,154,async delegate {
                refresh.Enabled=false;status.Text="Consultando o catálogo público...";
                try { available=await Task.Run(()=>Policy.FetchCatalog()); Render(); status.Text="Catálogo consultado. Versão listada não comprova a segurança de um pacote."; }
                catch(Exception e) { available.Clear();Render();status.Text="Consulta falhou: "+e.Message; }
                finally {if(!IsDisposed)refresh.Enabled=true;}
            });
            AddButton(new Button(),"GitHub • releases",190,383,170,delegate {
                try {Process.Start(new ProcessStartInfo(Policy.ReleaseUrl){UseShellExecute=true});}catch(Exception e){status.Text=e.Message;}
            });
            AddButton(new Button(),"Rever instalações",368,383,165,delegate {Render();status.Text="Marcadores locais consultados. Não foram executados módulos.";});
            AddButton(new Button(),"SHA-256 de arquivo",541,383,185,async delegate {
                using(var dialog=new OpenFileDialog {Title="Escolha um arquivo local para calcular SHA-256",Filter="Todos os arquivos|*.*",CheckFileExists=true}) {
                    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                    var file=dialog.FileName;
                    try {
                        status.Text="Calculando SHA-256...";
                        var hash=await Task.Run(()=>Policy.Sha256(file));
                        if(IsDisposed)return;
                        using(var result=new Form{Text="SHA-256 local",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(600,160),BackColor=bg,ForeColor=ink}) {
                            var info=new Label{Text="Compare com uma referência confiável. Hash coincidente não é laudo antivírus.",AutoSize=true,Location=new Point(15,15)};
                            var value=new TextBox{Text=hash,ReadOnly=true,Location=new Point(15,48),Width=565,Font=new Font("Consolas",10)};
                            var close=new Button{Text="Fechar",DialogResult=DialogResult.OK,Location=new Point(490,95),Size=new Size(90,32)};
                            result.Controls.Add(info);result.Controls.Add(value);result.Controls.Add(close);result.AcceptButton=close;result.ShowDialog(this);
                        }
                        status.Text="SHA-256 local calculado. Nenhum arquivo foi executado.";
                    }catch(Exception e){if(!IsDisposed)status.Text="Verificação falhou: "+e.Message;}
                }
            });
            status.ForeColor=dim;status.SetBounds(28,439,794,45);status.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Bottom;status.Text="Pronto • sem coleta residente.";Controls.Add(status);
            Render();
        }
        void AddButton(Button b,string label,int x,int y,int w,EventHandler action) {
            b.Text=label;b.SetBounds(x,y,w,40);b.Anchor=AnchorStyles.Left|AnchorStyles.Bottom;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=0;b.BackColor=surface;b.ForeColor=ink;b.Click+=action;Controls.Add(b);
        }
        void Render() {
            if(IsDisposed)return;
            list.BeginUpdate();try {
                list.Items.Clear();
                for(int i=0;i<Policy.Ids.Length;i++) {
                    var id=Policy.Ids[i];var local=Policy.Installed(root,id);string remote; available.TryGetValue(id,out remote);
                    var state=local==null?"Não identificado":remote==null?"Local":new Version(remote).CompareTo(new Version(local))>0?"Versão mais nova no catálogo":"Instalado";
                    var row=new ListViewItem(id);row.SubItems.Add(Policy.Descriptions[i]);row.SubItems.Add(local??"—");row.SubItems.Add(remote??"—");row.SubItems.Add(Policy.Memory(root,id));row.SubItems.Add(state);list.Items.Add(row);
                }
            }finally{list.EndUpdate();}
        }
    }
    public static class Program {
        static void Check(bool yes,string name) {if(!yes)throw new Exception("FAIL: "+name);}
        static int SelfTest() {
            var data="{\"Schema\":1,\"Modules\":[";for(int i=0;i<Policy.Ids.Length;i++)data+=(i==0?"":",")+"{\"Id\":\""+Policy.Ids[i]+"\",\"Version\":\"1.2.3\"}";data+="]}";
            Check(Policy.ParseCatalog(data).Count==6,"valid catalog");
            foreach(var bad in new[]{data.Replace("Tracker","Unknown"),data.Replace("Tracker","Audio"),data.Replace("1.2.3","1.2.3.exe"),data.Replace("\"Schema\":1","\"Schema\":2")}) {
                bool rejected=false;try{Policy.ParseCatalog(bad);}catch{rejected=true;}Check(rejected,"invalid catalog");
            }
            Check(!Policy.Known("../Windows")&&!Policy.ValidVersion("1.0.0-beta"),"allowlist");
            var temp=Path.Combine(Path.GetTempPath(),"aeon-review-test-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try {
                var file=Path.Combine(temp,"sample.txt");File.WriteAllText(file,"abc",new UTF8Encoding(false));
                Check(Policy.Sha256(file)=="ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad","sha256");
                var module=Path.Combine(temp,"Tracker");Directory.CreateDirectory(module);
                File.WriteAllText(Path.Combine(module,"aeon-install.json"),"{\"Product\":\"AEON.Tracker\",\"Version\":\"1.2.3\"}");
                Check(Policy.Installed(temp,"Tracker")=="1.2.3","local marker");
                Check(Policy.Installed(temp,"Launcher")==null,"missing marker");
            }finally{Directory.Delete(temp,true);}
            return 0;
        }
        [STAThread] public static int Main(string[] args) {
            if(args.Length==1 && args[0]=="--self-test"){try{return SelfTest();}catch{return 1;}}
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new Hub()); return 0;
        }
    }
}

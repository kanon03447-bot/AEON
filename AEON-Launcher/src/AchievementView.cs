using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
namespace Aeon {
 sealed class AchievementView:IDisposable {
  public const int PageSize=7;
  public readonly string GameId,Account;
  public AchievementPack Pack;
  public string Notice="";
  public int Filter,Order,Index,Top;
  public readonly string[] Filters={"Todas","Desbloqueadas","Bloqueadas","Ocultas"};
  public readonly string[] Orders={"Progresso","Raridade","A–Z"};
  public List<AchievementEntry> Rows=new List<AchievementEntry>();
  readonly Dictionary<string,bool> reveals=new Dictionary<string,bool>(StringComparer.Ordinal);
  readonly Dictionary<string,Bitmap> icons=new Dictionary<string,Bitmap>();
  readonly Queue<string> age=new Queue<string>();
  public AchievementView(string gameId,string account){GameId=gameId;Account=account;}
  public int State(AchievementEntry row){return Pack==null?-1:Pack.StateOf(row,Account);}
  public int Total{get{return Pack==null?0:Pack.Items.Count;}}
  public int Unlocked{get;private set;}
  public int Known{get;private set;}
  public bool Complete{get{return Pack!=null&&Pack.DefinitionsKnown&&Known==Total&&Total>0;}}
  public AchievementEntry Selected{get{return Index>=0&&Index<Rows.Count?Rows[Index]:null;}}
  public bool Concealed(AchievementEntry row){
   if(row==null||!row.Hidden||State(row)==1)return false;
   bool revealed;return reveals.TryGetValue(row.Id,out revealed)?!revealed:Filter!=3;
  }
  public string Title(AchievementEntry row){return Concealed(row)?"Conquista oculta":String.IsNullOrWhiteSpace(row.Name)?row.Id:row.Name;}
  public string Description(AchievementEntry row){return Concealed(row)?"Pressione A ou Enter para revelar.":String.IsNullOrWhiteSpace(row.Description)?"Descrição indisponível na Steam.":row.Description;}
  public string StateLabel(AchievementEntry row){return State(row)==1?"Desbloqueada":State(row)==0?"Bloqueada":"Sem dados pessoais";}
  public string Percent(AchievementEntry row){return row.Percent>=0?row.Percent.ToString(row.Percent>0&&row.Percent<1?"0.00":"0.0",new System.Globalization.CultureInfo("pt-BR"))+"%":"—";}
  public void SetPack(AchievementPack pack){Pack=pack;Unlocked=pack==null?0:pack.Items.Count(a=>State(a)==1);Known=pack==null?0:pack.Items.Count(a=>State(a)>=0);Rebuild(true);}
  void Rebuild(bool keep){
   string id=keep&&Selected!=null?Selected.Id:null;int oldTop=Top;
   IEnumerable<AchievementEntry> q=Pack==null?new AchievementEntry[0]:Pack.Items.AsEnumerable();
   if(Filter==1)q=q.Where(a=>State(a)==1);
   if(Filter==2)q=q.Where(a=>State(a)==0);
   if(Filter==3)q=q.Where(a=>a.Hidden&&State(a)!=1);
   if(Order==1)q=q.OrderBy(a=>a.Percent<0?101:a.Percent).ThenBy(a=>a.Name,StringComparer.CurrentCultureIgnoreCase);
   else if(Order==2)q=q.OrderBy(a=>Title(a),StringComparer.CurrentCultureIgnoreCase);
   else q=q.OrderByDescending(a=>State(a)).ThenByDescending(a=>a.UnlockTime);
   Rows=q.ToList();Index=id==null?0:Math.Max(0,Rows.FindIndex(a=>a.Id==id));Top=keep?oldTop:0;KeepVisible();
  }
  void KeepVisible(){
   Index=Math.Max(0,Math.Min(Index,Rows.Count-1));
   Top=Math.Max(0,Math.Min(Top,Math.Max(0,Rows.Count-PageSize)));
   if(Index<Top)Top=Index;if(Index>=Top+PageSize)Top=Index-PageSize+1;
  }
  public void SetFilter(int value){Filter=ConsoleScreen.Wrap(value,Filters.Length);Rebuild(false);}
  public void ChangeOrder(){Order=(Order+1)%Orders.Length;Rebuild(true);}
  public void Move(int n){Index+=n;KeepVisible();}
  public void Pick(int i){if(i>=0&&i<Rows.Count){Index=i;KeepVisible();}}
  public void Reveal(){var a=Selected;if(a!=null&&a.Hidden&&State(a)!=1)reveals[a.Id]=Concealed(a);}
  public Bitmap Icon(AchievementEntry row){
   if(row==null||Concealed(row)||String.IsNullOrEmpty(row.Icon))return null;
   Bitmap bmp;if(icons.TryGetValue(row.Icon,out bmp))return bmp;
   string path=Catalog.Media(GameId,row.Icon);if(path==null)return null;
   try{
    using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
     if(f.Length>512*1024)return null;
     using(var src=Image.FromStream(f,false,false)){
      if(src.Width>512||src.Height>512)return null;
      bmp=new Bitmap(96,96,PixelFormat.Format32bppPArgb);
      using(var g=Graphics.FromImage(bmp)){
       g.InterpolationMode=InterpolationMode.HighQualityBicubic;
       var r=Artwork.Fit(new Rectangle(0,0,96,96),src.Size,3f,.5f);
       g.DrawImage(src,r);
      }
     }
    }
    icons[row.Icon]=bmp;age.Enqueue(row.Icon);
    while(age.Count>24){string old=age.Dequeue();icons[old].Dispose();icons.Remove(old);}return bmp;
   }catch{return null;}
  }
  public string StatusText(){
   if(!String.IsNullOrEmpty(Notice))return Notice;
   if(Pack==null)return "Conquistas ainda não sincronizadas.";
   if(Pack.Status=="no-key")return "Configure sua chave Steam na AEON Library.";
   if(Pack.Status=="no-account"||!AchievementPack.ValidAccount(Account))return "Configure o SteamID na AEON Library para ver seu progresso.";
   if(Pack.Account!=Account)return "Sincronize o progresso da conta atual.";
   if(Pack.Status=="progress-unavailable"){
    DateTime cached;
    return "Progresso indisponível na Steam. "+(DateTime.TryParse(Pack.ProgressUtc,out cached)?"Cache de "+cached.ToLocalTime().ToString("dd/MM HH:mm"):"Confira a privacidade dos detalhes de jogos.");
   }
   if(Pack.Status=="unavailable")return "A Steam não retornou todas as informações. O cache anterior foi preservado.";
   if(Pack.Status=="partial")return "Algumas conquistas não tiveram o estado retornado pela Steam.";
   DateTime t;
   if(DateTime.TryParse(Pack.ProgressUtc,out t))return "Atualizado em "+t.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
   return "";
  }
  public void Dispose(){foreach(var b in icons.Values)b.Dispose();icons.Clear();age.Clear();}
 }
 sealed partial class ConsoleScreen {
  public AchievementView Ach;
  public void CloseAchievements(){if(Ach!=null){Ach.Dispose();Ach=null;}}
  void Trophy(float x,float y,float size,Color color){
   var state=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(size/24f,size/24f);
   using(var p=new Pen(color,1.6f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round}){
    g.DrawLines(p,new[]{new Point(7,3),new Point(17,3),new Point(17,9),new Point(15,13),new Point(12,14),new Point(9,13),new Point(7,9),new Point(7,3)});
    g.DrawArc(p,2,4,10,9,90,180);g.DrawArc(p,12,4,10,9,-90,180);g.DrawLine(p,12,14,12,20);g.DrawLine(p,7,21,17,21);
   }g.Restore(state);
  }
  void AchievementIcon(AchievementEntry item,float x,float y,int size){
   Box(x,y,size,size,6,C(0x192630),Alpha(55,Mute));
   var image=Ach.Icon(item);
   if(image==null){Trophy(x+size*.27f,y+size*.27f,size*.46f,Alpha(150,Mute));return;}
   var st=g.Save();using(var path=Shape(x+1,y+1,size-2,size-2,5))g.SetClip(path,CombineMode.Intersect);
   if(Ach.State(item)!=1){
    var matrix=new ColorMatrix(new[]{new[]{.30f,.30f,.30f,0,0},new[]{.59f,.59f,.59f,0,0},new[]{.11f,.11f,.11f,0,0},new[]{0f,0f,0f,.70f,0f},new[]{0f,0f,0f,0f,1f}});
    using(var a=new ImageAttributes()){a.SetColorMatrix(matrix);g.DrawImage(image,new Rectangle((int)x,(int)y,size,size),0,0,image.Width,image.Height,GraphicsUnit.Pixel,a);}
   }else g.DrawImage(image,new RectangleF(x,y,size,size));
   g.Restore(st);
  }
  void GameMetadata(){
   var t=Selected;var m=t==null?null:t.Metadata;
   if(m==null)return;
   string tags=String.Join("  ·  ",(m.Tags??new List<string>()).Concat(m.Genres??new List<string>()).Where(v=>!String.IsNullOrWhiteSpace(v)).Distinct(StringComparer.CurrentCultureIgnoreCase).Take(10));
   string desc=m.Description??"";
   if(desc.Trim()==""&&tags=="")return;
   float w=Math.Min(438,Width*.33f),x=M,pad=16,head=0,tag=0;
   if(desc.Trim()!="")head=Math.Min(96,Math.Max(22,g.MeasureString(desc,F(15,false),(int)(w-2*pad)).Height+5));
   if(tags!="")tag=Math.Min(40,Math.Max(18,g.MeasureString(tags,F(13,false),(int)(w-2*pad)).Height+3));
   float h=head+tag+(head>0&&tag>0?9:0)+24,y=900-46-h;
   Box(x,y,w,h,10,Alpha(154,Dark),Color.Transparent);
   Label(desc,x+pad,y+10,w-2*pad,head,15,Ink,false,0,true);
   if(tag>0)Label(tags,x+pad,y+10+head+(head>0?9:0),w-2*pad,tag,13,Alpha(240,Mint),false,0,true);
   Hit(x,y,w,h,"details");
  }
  void AchievementPanel(){
   hits.Clear();
   Rect(0,0,Width,900,Alpha(224,Dark));
   float x=M,w=Width-2*M,left=w*.57f,right=x+left+24,rw=w-left-24;
   Glyph("logo",x,34,22,Mint);Label("AEON / Conquistas",x+30,23,370,42,17,Mute,true);
   float backWidth=View.AchievementsOnly?154:108;
   Box(Width-M-backWidth,29,backWidth,34,9,Alpha(Hover=="achback"?55:25,Ink),Color.Transparent);
   Label(View.BackToOverlay?"Voltar ao Overlay":View.AchievementsOnly?"Voltar ao jogo":"Voltar",Width-M-backWidth,29,backWidth,34,15,Ink,true,1);Hit(Width-M-backWidth,29,backWidth,34,"achback");
   Label(Selected==null?"Conquistas":Selected.Name,x,78,w-148,54,31,Ink,true);
   int count=Ach.Total,won=Ach.Unlocked;
   string countText=count==0?(Ach.Pack!=null&&Ach.Pack.DefinitionsKnown?"Sem conquistas":"Aguardando dados"):(Ach.Complete?won+" de "+count+" desbloqueadas":won+" confirmadas  ·  "+count+(Ach.Pack.DefinitionsKnown?" no jogo":" conhecidas"));
   Label(countText,x,137,left,30,17,Ink,true);
   if(Ach.Complete)Label((100.0*won/count).ToString("0.0",new System.Globalization.CultureInfo("pt-BR"))+"%",x+left-88,137,88,30,18,Mint,true,2);
   Box(x,174,left,8,3,Alpha(48,Mute),Color.Transparent);
   if(Ach.Complete&&won>0)Box(x,174,Math.Max(6,left*won/count),8,3,Mint,Color.Transparent);
   Label(Ach.StatusText(),x,185,w-150,26,13,Mute);
   Box(Width-M-116,176,116,33,8,Alpha(Hover=="achrefresh"?55:22,Mint),Color.Transparent);
   Label("Atualizar",Width-M-116,176,116,33,14,Mint,true,1);Hit(Width-M-116,176,116,33,"achrefresh");
   float sums=0;int f=0;
   foreach(string label in Ach.Filters){
    float bw=Math.Max(72,g.MeasureString(label,F(14,true)).Width+24);
    Box(x+sums,220,bw,34,7,f==Ach.Filter?Alpha(175,Mint):Alpha(25,Ink),Color.Transparent);
    Label(label,x+sums,220,bw,34,14,f==Ach.Filter?Dark:Mute,f==Ach.Filter,1);Hit(x+sums,220,bw,34,"achfilter"+f);sums+=bw+7;f++;
   }
   Label("Ordem: "+Ach.Orders[Ach.Order],right,220,rw-8,34,14,Mute,false,2);Hit(right,220,rw,34,"achorder");
   float ry=270,rowH=72;
   if(Ach.Rows.Count==0){
    string msg=count>0?"Nenhuma conquista neste filtro.":Ach.Pack!=null&&Ach.Pack.DefinitionsKnown?"Este jogo não possui conquistas na Steam.":"Não há conquistas em cache.";
    Label(msg,x,ry+25,left,80,21,Ink,true,1,true);
    if(!String.IsNullOrWhiteSpace(Ach.StatusText()))Label(Ach.StatusText(),x+24,ry+114,left-48,84,16,Mute,false,1,true);
   }
   for(int j=Ach.Top;j<Math.Min(Ach.Rows.Count,Ach.Top+AchievementView.PageSize);j++){
    var item=Ach.Rows[j];float y=ry+(j-Ach.Top)*rowH;bool selected=j==Ach.Index;
    Box(x,y,left-12,rowH-5,9,selected?Alpha(62,Mint):Alpha(22,Ink),selected?Alpha(198,Mint):Color.Transparent,1.2f);
    AchievementIcon(item,x+9,y+7,53);
    Label(Ach.Title(item),x+76,y+5,left-220,29,17,Ink,true);
    Label(Ach.Description(item),x+76,y+31,left-220,28,13,Mute);
    Label(Ach.Percent(item),x+left-128,y+5,97,28,16,selected?Mint:Ink,true,2);
    Label(Ach.State(item)==1?"Obtida":Ach.State(item)==0?"Bloqueada":"—",x+left-128,y+31,97,23,12,Ach.State(item)==1?Mint:Mute,false,2);
    Hit(x,y,left-12,rowH-5,"achrow"+j);
   }
   if(Ach.Rows.Count>AchievementView.PageSize){
    float height=AchievementView.PageSize*rowH-5,thumb=Math.Max(20,height*AchievementView.PageSize/Ach.Rows.Count);
    Box(x+left-6,ry,3,height,1.4f,Alpha(45,Mute),Color.Transparent);
    Box(x+left-6,ry+(height-thumb)*Ach.Top/Math.Max(1,Ach.Rows.Count-AchievementView.PageSize),3,thumb,1.4f,Alpha(155,Mint),Color.Transparent);
   }
   Label(Ach.Rows.Count==0?"":(Ach.Top+1)+"–"+Math.Min(Ach.Rows.Count,Ach.Top+AchievementView.PageSize)+" / "+Ach.Rows.Count,x,780,left,29,13,Mute,false,2);
   var selectedRow=Ach.Selected;
   if(selectedRow!=null){
    Box(right,270,rw,509,15,Alpha(64,C(0x22343F)),Alpha(55,Mute));
    AchievementIcon(selectedRow,right+24,294,92);
    if(selectedRow.Hidden&&Ach.State(selectedRow)!=1)
     Label(Ach.Concealed(selectedRow)?"A / Enter: revelar":"A / Enter: ocultar",right+130,310,rw-154,56,14,Mute,false,0,true);
    Label(Ach.Title(selectedRow),right+24,403,rw-48,66,25,Ink,true,0,true);
    Label(Ach.Description(selectedRow),right+24,475,rw-48,134,16,Ink,false,0,true);
    Rect(right+24,626,rw-48,1,Alpha(55,Mute));
    Label(Ach.StateLabel(selectedRow),right+24,640,rw-48,28,17,Ach.State(selectedRow)==1?Mint:Mute,true);
    string date=Ach.State(selectedRow)==1?AchievementPack.FormatDate(selectedRow.UnlockTime):null;
    if(date!=null)Label(date,right+24,669,rw-48,24,14,Mute);
    Label(Ach.Percent(selectedRow),right+24,706,rw-48,32,24,Ink,true);
    Label("dos jogadores da Steam",right+24,740,rw-48,22,13,Mute);
    if(selectedRow.Hidden&&Ach.State(selectedRow)!=1)Hit(right,270,rw,509,"achreveal");
   }
  }
 }
}

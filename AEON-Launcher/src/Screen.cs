using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
namespace Aeon {
 sealed partial class ConsoleScreen:IDisposable {
  public ViewRequest View;
  public DeckSettings Config;
  public Artwork Art;
  public List<Tile> Items=new List<Tile>();
  public string Panel="",Notice="",Search="",Hover="";
  public bool VaultAvailable;
  public VaultPanelReply Vault;public int VaultColumn,VaultProfile,VaultVersion,VaultAction;public bool VaultBusy,VaultConfirmYes;public string VaultConfirm,VaultMessage="";
  public VaultPanelProfile VaultSelectedProfile{get{return Vault!=null&&VaultProfile>=0&&VaultProfile<Vault.Profiles.Count?Vault.Profiles[VaultProfile]:null;}}
  public int Choice,Index,Tab;
  public bool Ready,Connected,Generic,Capturing,UsePad=true;
  public long Now,MoveStart;
  public float Origin;
  public int Width=1440;
  public readonly string[] Tabs={"Início","Biblioteca","Favoritos"};
  public Tile Selected{get{return Index>=0&&Index<Items.Count?Items[Index]:null;}}
  // All three filters share a cyclic rail. Only indices in the viewport are painted.
  public const float RailStep=99f,RailCenterY=178f,CardWidth=94f,FocusExtra=18f;
  public float RailAnchor{get{return Width/2f;}}
  public int Visible{get{return Math.Min(24,(int)Math.Ceiling(Width/RailStep)+3);}}
  public float Position{
   get{
    float t=Math.Max(0,Math.Min(1,(Now-MoveStart)/190f));
    return Config.Motion?Origin*(1-t)*(1-t)*(1-t):0f;
   }
  }
  public bool Animated{get{return Config.Motion&&((Math.Abs(Origin)>0.001f&&Now-MoveStart<190)||(Art!=null&&Art.Previous!=null&&Now-Art.FadeStart<230));}}
  public static int Wrap(int index,int count){
   if(count<=0)return 0;int val=index%count;return val<0?val+count:val;
  }
  public static int Shortest(int from,int to,int count){
   if(count<=1)return 0;int d=Wrap(to-from,count);return d>count/2?d-count:d;
  }
  public void SnapSelection(int index,long now){
   Index=Items.Count==0?0:Wrap(index,Items.Count);Now=now;Origin=0;MoveStart=now-1000;Hover="";
  }
  public bool MoveSelection(int steps,long now){
   int count=Items.Count;if(count<=1)return false;
   int by=steps%count;if(by==0)return false;
   Now=now;float before=Position;
   Index=Wrap(Index+by,count);
   // Large jumps display the new neighbourhood immediately with a short transition.
   float distance=Math.Abs(by)>Visible?Math.Sign(by)*2f:by;
   Origin=Math.Max(-Visible,Math.Min(Visible,before-distance));
   MoveStart=now;Hover="";return true;
  }
  public struct RailSlot {
   public int Index,Relative;
   public float Center,Emphasis;
   public float CardWidth{get{return ConsoleScreen.CardWidth+FocusExtra*Emphasis;}}
  }
  public List<RailSlot> RailSlots(float position){
   var result=new List<RailSlot>();int count=Items.Count;
   if(count==0)return result;
   if(count==1){result.Add(new RailSlot{Index=0,Relative=0,Center=RailAnchor,Emphasis=1});return result;}
   // Candidate slots are bounded by the screen, then de-duplicated. A short library
   // can loop without showing the same title multiple times in a single frame.
   int start=(int)Math.Floor(position-RailAnchor/RailStep)-1;
   int end=(int)Math.Ceiling(position+(Width-RailAnchor)/RailStep)+1;
   var candidates=new List<RailSlot>();
   for(int rel=start;rel<=end;rel++){
    float distance=rel-position;
    float emphasis=Math.Max(0,1-Math.Abs(distance));
    // Make room for the enlarged tile on either side of the anchor. Adjacent
    // cards keep a 5 px gap even during the interpolated scroll.
    float center=RailAnchor+distance*RailStep+FocusExtra*.5f*Math.Max(-1,Math.Min(1,distance));
    if(center+66<0||center-66>Width)continue;
    int i=Wrap(Index+rel,count);
    if(i==Index&&rel!=0)continue;
    candidates.Add(new RailSlot{Index=i,Relative=rel,Center=center,Emphasis=emphasis});
   }
   var seen=new HashSet<int>();
   foreach(var slot in candidates.OrderBy(v=>v.Relative==0?-1:Math.Abs(v.Center-RailAnchor)))
    if(seen.Add(slot.Index))result.Add(slot);
   return result.OrderBy(v=>v.Center).ToList();
  }
  public IEnumerable<Tile> Prefetch(){
   if(Items.Count==0)return new Tile[0];
   return (Selected==null?new Tile[0]:new[]{Selected}).Concat(RailSlots(Position).Select(v=>Items[v.Index]))
    .Concat(RailSlots(0).Select(v=>Items[v.Index])).Concat(Enumerable.Range(1,3).Select(i=>Items[Wrap(Index+i,Items.Count)]).Where(t=>t!=null))
    .Distinct().Take(30);
  }
  readonly Dictionary<int,Font> fonts=new Dictionary<int,Font>();
  readonly List<KeyValuePair<RectangleF,string>> hits=new List<KeyValuePair<RectangleF,string>>();
  Graphics g;float uiScale,offsetX,offsetY;
  const float M=54;
  static Color C(int rgb){return Color.FromArgb(255,rgb>>16,(rgb>>8)&255,rgb&255);}
  static Color Alpha(int a,Color c){return Color.FromArgb(a,c);}
  static readonly Color Ink=C(0xF5F7F9),Mute=C(0xBCC6D0),Mint=C(0x8BF1D5),Dark=C(0x070C13),Dim=C(0x242F39);
  Font F(int px,bool bold){
   int key=bold?-px:px;Font f;
   if(!fonts.TryGetValue(key,out f)){f=new Font("Segoe UI",px,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);fonts[key]=f;}
   return f;
  }
  void Label(string text,float x,float y,float w,float h,int size,Color color,bool bold=false,int align=0,bool wrap=false){
   if(w<=0||String.IsNullOrEmpty(text))return;
   using(var b=new SolidBrush(color))using(var fmt=new StringFormat()){
    fmt.Alignment=(StringAlignment)align;fmt.LineAlignment=StringAlignment.Center;
    fmt.Trimming=StringTrimming.EllipsisCharacter;fmt.FormatFlags=wrap?StringFormatFlags.LineLimit:StringFormatFlags.NoWrap;
    g.DrawString(text,F(size,bold),b,new RectangleF(x,y,w,h),fmt);
   }
  }
  static GraphicsPath Shape(float x,float y,float w,float h,float radius){
   var p=new GraphicsPath();float d=radius*2;
   p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);
   p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();return p;
  }
  void Box(float x,float y,float w,float h,float r,Color fill,Color border,float thick=1){
   using(var path=Shape(x,y,w,h,r)){
    if(fill.A>0)using(var b=new SolidBrush(fill))g.FillPath(b,path);
    if(border.A>0)using(var p=new Pen(border,thick))g.DrawPath(p,path);
   }
  }
  void Rect(float x,float y,float w,float h,Color color){using(var b=new SolidBrush(color))g.FillRectangle(b,x,y,w,h);}
  void Hit(float x,float y,float w,float h,string id){hits.Add(new KeyValuePair<RectangleF,string>(new RectangleF(x,y,w,h),id));}
  public string HitAt(Point p){if(uiScale<=0)return "";for(int i=hits.Count-1;i>=0;i--)if(hits[i].Key.Contains((p.X-offsetX)/uiScale,(p.Y-offsetY)/uiScale))return hits[i].Value;return "";}
  void Glyph(string name,float x,float y,float size,Color color){
   var state=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(size/24f,size/24f);
   using(var p=new Pen(color,1.85f){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round})
   using(var brush=new SolidBrush(color)){
    switch(name){
     case "logo":p.Width=2.5f;g.DrawLines(p,new[]{new PointF(1,20),new PointF(12,2),new PointF(23,20),new PointF(15,20),new PointF(11,13),new PointF(7,20)});break;
     case "clock":g.DrawEllipse(p,2,2,20,20);g.DrawLines(p,new[]{new Point(12,6),new Point(12,12),new Point(16,14)});break;
     case "gear":
      g.DrawEllipse(p,4,4,16,16);g.DrawEllipse(p,9,9,6,6);
      for(int i=0;i<8;i++){var st=g.Save();g.TranslateTransform(12,12);g.RotateTransform(i*45);g.DrawLine(p,0,8,0,10);g.Restore(st);}break;
     case "star":case "full":
      var pts=new PointF[10];for(int i=0;i<10;i++){double a=(i*36-90)*Math.PI/180,r=i%2==0?10.8:5.5;pts[i]=new PointF(12+(float)(r*Math.Cos(a)),12+(float)(r*Math.Sin(a)));}
      if(name=="full")g.FillPolygon(brush,pts);else g.DrawPolygon(p,pts);break;
     case "play":g.FillPolygon(brush,new[]{new Point(5,2),new Point(22,12),new Point(5,22)});break;
     case "dots":for(int i=0;i<3;i++)g.FillEllipse(brush,3+7*i,10,4,4);break;
     case "pad":
      g.DrawBezier(p,1,17,2,2,5,6,12,6);g.DrawBezier(p,12,6,19,6,22,2,23,17);
      g.DrawBezier(p,23,17,23,22,18,18,16,15);g.DrawLine(p,16,15,8,15);g.DrawBezier(p,8,15,5,18,1,22,1,17);
      g.DrawLine(p,5,10,9,10);g.DrawLine(p,7,8,7,12);g.FillEllipse(brush,14,10,2,2);g.FillEllipse(brush,17,8,2,2);break;
     case "prev":case "next":int d=name=="prev"?-1:1;g.DrawLines(p,new[]{new Point(12-d*3,6),new Point(12+d*3,12),new Point(12-d*3,18)});break;
     case "plus":g.DrawLine(p,12,3,12,21);g.DrawLine(p,3,12,21,12);break;
    }
   }
   g.Restore(state);
  }
  void Header(){
   Glyph("logo",M,28,20,Mint);Label("AEON",M+28,17,84,44,16,Ink,true);
   float left=(Width-288)/2f;
   for(int i=0;i<Tabs.Length;i++){
    float x=left+i*96;bool on=Tab==i;
    Label(Tabs[i],x,18,96,44,14,on||Hover=="tab"+i?Ink:Alpha(205,Mute),on,1);
    Hit(x,12,96,54,"tab"+i);
    if(on)Box(x+36,59,24,2,1,Mint,Color.Transparent);
   }
   float r=Width-M;
   Glyph("gear",r-105,31,18,Hover=="settings"?Mint:Mute);Hit(r-117,17,42,43,"settings");
   Label(DateTime.Now.ToString("HH:mm"),r-64,19,64,40,17,Ink,false,2);
  }
  void SelectedTitle(){
   var t=Selected;if(t==null)return;
   float max=Math.Min(Width-2*M,1040);
   int size=34;
   float extra=t.L.Favorite?28:0;
   while(size>26&&g.MeasureString(t.Name,F(size,true)).Width+extra>max-10)size-=2;
   float w=Math.Min(max,g.MeasureString(t.Name,F(size,true)).Width+extra+8);
   float x=(Width-w)/2;
   Label(t.Name,x,272,w-extra,60,size,Ink,true,1);
   if(t.L.Favorite)Glyph("full",x+w-22,293,18,Mint);
  }
  void Poster(RailSlot slot){
   int i=slot.Index;var t=Items[i];bool focus=i==Index;
   string id="card"+i;bool hover=Hover==id;
   // Keep the exact 2:3 ratio of portrait art at every animation frame.
   float w=slot.CardWidth,h=w*1.5f;
   float x=slot.Center-w/2,y=RailCenterY-h/2;
   var cover=Art.Cover(t);
   if(focus){Box(x-4,y-4,w+8,h+8,10,Alpha(20,Mint),Alpha(75,Mint),1);Box(x-2,y-2,w+4,h+4,8,Alpha(35,Mint),Mint,1.6f);}
   using(var shape=Shape(x,y,w,h,6)){
    var state=g.Save();g.SetClip(shape,CombineMode.Intersect);
    Rect(x,y,w,h,Dim);
    if(cover!=null)g.DrawImage(cover,new RectangleF(x,y,w,h));
    else Label(t.Name,x+7,y+7,w-14,h-14,13,Mute,true,1,true);
    // No text badges: uninstalled games have a visibly faded cover, even in focus.
    if(!t.Installed)Rect(x,y,w,h,Alpha(focus?137:169,Dark));
    else if(!focus&&!hover)Rect(x,y,w,h,Alpha(27,Dark));
    g.Restore(state);
   }
   Box(x,y,w,h,6,Color.Transparent,Alpha(focus?90:hover?110:26,Ink));
   float bx=Math.Max(0,x),right=Math.Min(Width,x+w);
   if(right>bx)Hit(bx,y,right-bx,h,id);
  }
  void Shelf(){
   var slots=RailSlots(Position);
   var st=g.Save();g.SetClip(new RectangleF(0,80,Width,203));
   foreach(var slot in slots.Where(v=>v.Index!=Index))Poster(slot);
   foreach(var slot in slots.Where(v=>v.Index==Index))Poster(slot);
   g.Restore(st);
  }
  public string[] Choices(){
   if(Panel=="details"){
    var choices=new List<string>();var m=Selected==null?null:Selected.Metadata;
    if(m!=null){
     if(Catalog.Media(m.Id,m.Trailer)!=null)choices.Add("Assistir trailer");
     if((m.Screenshots??new List<string>()).Any(x=>Catalog.Media(m.Id,x)!=null))choices.Add("Ver captura");
    }
    if(Selected!=null&&Catalog.ValidId(Selected.G.Id))choices.Add("Conquistas");
    if(Selected!=null&&VaultAvailable)choices.Add("Perfis de save");
    choices.Add("Voltar");return choices.ToArray();
   }
   if(Panel=="confirm")return new[]{"Continuar jogando",View.ForcePrompt?"Forçar encerramento":"Sair do jogo"};
   if(Panel=="settings")return new[]{"Botão do Launcher","Tempo de pressão","Animações","Adicionar jogo do PC","Adicionar ROMs","Voltar"};
   if(Panel=="options"){
    var choices=new List<string>{"Escolher capa","Escolher fundo","Restaurar imagens"};
    if(Selected!=null&&Selected.L.Rom==null)choices.Add("Escolher executável");
    if(Selected!=null&&Selected.L.Name!=null)choices.Add("Remover da biblioteca");
    choices.Add("Detalhes do jogo");choices.Add("Voltar");return choices.ToArray();
   }
   return new[]{"Voltar"};
  }
  static string VaultDate(string value){
   DateTime d;return DateTime.TryParse(value,null,System.Globalization.DateTimeStyles.RoundtripKind,out d)?d.ToLocalTime().ToString("dd/MM/yyyy  HH:mm"):"Data indisponível";
  }
  static string VaultSize(long bytes){return bytes>=1024*1024?(bytes/1048576.0).ToString("0.0")+" MB":(bytes/1024.0).ToString("0.0")+" KB";}
  static int VaultTop(int selected,int count,int visible){return Math.Min(Math.Max(0,count-visible),Math.Max(0,selected-visible+1));}
  void VaultPanel(){
   hits.Clear();Rect(0,0,Width,900,Alpha(225,Dark));
   float x=M,w=Width-2*M;
   Glyph("logo",x,29,20,Mint);Label("AEON  /  Saves",x+28,17,250,44,15,Mute,true);
   Label("Voltar",Width-M-100,20,100,38,15,Ink,true,2);Hit(Width-M-100,20,100,38,"vaultback");
   Label(Selected==null?"Perfis de save":Selected.Name,x,82,w,52,36,Ink,true);
   if(Vault==null){
    Label(VaultBusy?"Carregando perfis…":VaultMessage,x,155,w,80,20,Mute,false,0,true);
    if(!VaultBusy){Box(x,252,235,48,12,Alpha(25,Ink),Alpha(80,Mute));Label("Abrir Vault avançado",x,252,235,48,16,Ink,true,1);Hit(x,252,235,48,"vaultadvanced");}
    return;
   }
   var p=VaultSelectedProfile;
   Label(Vault.Paths+" caminhos de save  ·  "+(Vault.Auto?"Backup automático ativo":"Backup automático desligado"),x,140,w,30,16,Mint);
   float a=w*.275f,b=w*.425f,c=w-a-b-36,ry=238,rh=66,bx=x+a+18,cx=bx+b+18;
   Label("Perfis",x,190,a,36,17,Ink,true);Label("Histórico",bx,190,b,36,17,Ink,true);Label("Gerenciar",cx,190,c,36,17,Ink,true);
   int start=VaultTop(VaultProfile,Vault.Profiles.Count,7);
   for(int n=start;n<Math.Min(start+7,Vault.Profiles.Count);n++){
    var profile=Vault.Profiles[n];float yy=ry+(n-start)*rh;bool pick=n==VaultProfile,focus=pick&&VaultColumn==0;bool active=profile.Id==Vault.Active;
    Box(x,yy,a,rh-8,10,focus?Alpha(50,Mint):pick?Alpha(24,Ink):Alpha(13,Ink),focus?Mint:Color.Transparent);
    Label(profile.Name,x+15,yy+4,a-30,30,19,Ink,true);
    Label((active?"Ativo  ·  ":"")+profile.Count+" versões",x+15,yy+33,a-30,20,13,active?Mint:Mute);
    Hit(x,yy,a,rh-8,"vaultprofile"+n);
   }
   if(p!=null){
    if(p.Versions.Count==0)Label("Ainda não há backups.",bx,ry,b,64,17,Mute);
    int vs=VaultTop(VaultVersion,p.Versions.Count,7);
    for(int n=vs;n<Math.Min(vs+7,p.Versions.Count);n++){
     var version=p.Versions[n];float yy=ry+(n-vs)*rh;bool focus=VaultColumn==1&&VaultVersion==n;
     Box(bx,yy,b,rh-8,10,focus?Alpha(50,Mint):Alpha(13,Ink),focus?Mint:Color.Transparent);
     Label(VaultDate(version.Utc),bx+15,yy+3,b-105,30,17,Ink,true);
     Label(version.Reason,bx+15,yy+31,b-105,22,13,Mute);
     Label(VaultSize(version.Bytes),bx+b-92,yy+8,78,40,13,Mute,false,2);
     Hit(bx,yy,b,rh-8,"vaultversion"+n);
    }
    if(p.Count>p.Versions.Count)Label("Histórico adicional disponível no Vault avançado.",bx,ry+7*rh,b,36,12,Mute,false,0,true);
   }
   string[] actions={"Backup agora","Novo perfil (cópia)",Vault.Auto?"Desligar backup automático":"Ligar backup automático","Vault avançado"};
   for(int n=0;n<actions.Length;n++){
    float yy=ry+n*rh;bool focus=VaultColumn==2&&VaultAction==n;
    Box(cx,yy,c,rh-8,10,focus?Mint:Alpha(16,Ink),Color.Transparent);
    Label(actions[n],cx+13,yy,c-26,rh-8,16,focus?Dark:Ink,true,0,true);Hit(cx,yy,c,rh-8,"vaultaction"+n);
   }
   if(p!=null)Label(p.Id==Vault.Active?"Perfil ativo":(UsePad?"A ativa o perfil selecionado":"Enter ativa o perfil selecionado"),x,730,a,32,13,Mute);
   Label(VaultBusy?"Processando…":VaultMessage,x,772,w,68,16,VaultBusy?Mint:Mute,false,0,true);
   if(VaultConfirm!=null){
    hits.Clear();Rect(0,0,Width,900,Alpha(200,Dark));float dw=680,dx=(Width-dw)/2,dy=310;
    Box(dx,dy,dw,270,18,C(0x101923),Alpha(90,Mute));
    Label("Confirmar alteração",dx+32,dy+22,dw-64,45,25,Ink,true);
    Label(VaultConfirm,dx+32,dy+80,dw-64,87,20,Mute,false,0,true);
    Box(dx+32,dy+186,300,50,12,VaultConfirmYes?Alpha(22,Ink):Mint,Color.Transparent);Label("Cancelar",dx+32,dy+186,300,50,18,VaultConfirmYes?Ink:Dark,true,1);Hit(dx+32,dy+186,300,50,"vaultcancel");
    Box(dx+348,dy+186,300,50,12,VaultConfirmYes?Mint:Alpha(22,Ink),Color.Transparent);Label("Confirmar",dx+348,dy+186,300,50,18,VaultConfirmYes?Dark:Ink,true,1);Hit(dx+348,dy+186,300,50,"vaultyes");
   }
  }
  void LaunchPanel(){
   hits.Clear();
   Rect(0,0,Width,900,Alpha(139,Dark));
   float x=(Width-620)/2f,y=328;
   Box(x,y,620,244,24,Alpha(251,C(0x101923)),Alpha(70,Mute),1.4f);
   Label(Selected.Installed?"Iniciando":"Abrindo a Steam",x+34,y+24,552,32,18,Mint,true,1);
   Label(Selected.Name,x+34,y+59,552,54,29,Ink,true,1);
   Label(Selected.Installed?"Aguardando a janela do jogo…":"Aguardando a janela da Steam…",x+34,y+114,552,32,18,Mute,false,1);
   Box(x+185,y+169,250,48,24,Alpha(Hover=="back"?43:18,Mint),Color.Transparent);
   Label(UsePad?"B    Parar de esperar":"Esc    Parar de esperar",x+185,y+169,250,48,17,Mint,true,1);
   Hit(x+185,y+169,250,48,"back");
  }
  void DetailsPanel(){
   hits.Clear();Rect(0,0,Width,900,Alpha(160,Dark));
   float w=Math.Min(1000,Width-120),x=(Width-w)/2,y=112;
   Box(x,y,w,680,25,C(0x101923),Alpha(100,Mute),1.4f);
   var t=Selected;var m=t.Metadata;
   Label(t.Name,x+38,y+22,w-76,64,31,Ink,true);
   Label(Deck.Platform(t.G)+"  ·  "+(t.Installed?"Instalado":"Não instalado")+(m!=null&&m.Owned?"  ·  "+(m.SteamMinutes/60.0).ToString("0.0")+" h na Steam":""),x+38,y+87,w-76,32,18,Mint);
   string desc=m==null||String.IsNullOrWhiteSpace(m.Description)?"Metadados ainda indisponíveis. Sincronize o AEON Library para os jogos instalados.":m.Description;
   Label(desc,x+38,y+128,w-76,196,21,Ink,false,0,true);
   if(m!=null){
    string tags=String.Join("  ·  ",(m.Tags??new List<string>()).Concat(m.Genres??new List<string>()).Distinct().Take(10));
    Label(tags,x+38,y+336,w-76,56,18,Mint,false,0,true);
    Label(String.Join("  ·  ",(m.Developers??new List<string>()).Take(3))+"  "+(m.ReleaseDate??"")+(String.IsNullOrEmpty(m.Metacritic)?"":"  ·  Metacritic "+m.Metacritic),x+38,y+399,w-76,40,17,Mute);
   }
   var choices=Choices();float bw=(w-76-12*(choices.Length-1))/choices.Length;
   for(int i=0;i<choices.Length;i++){
    float rx=x+38+i*(bw+12),ry=y+530;
    Box(rx,ry,bw,58,18,i==Choice?Mint:Alpha(22,Ink),Color.Transparent);
    Label(choices[i],rx,ry,bw,58,19,i==Choice?Dark:Ink,true,1);Hit(rx,ry,bw,58,"choice"+i);
   }

  }
  void Modal(){
   hits.Clear();bool prompt=Panel=="confirm",settings=Panel=="settings";
   Rect(0,0,Width,900,Alpha(prompt?66:159,Dark));
   string[] rows=Choices();float w=prompt?690:650,h=prompt?353:230+rows.Length*60,x=(Width-w)/2,y=(900-h)/2;
   Box(x,y,w,h,25,Alpha(249,C(0x101923)),Alpha(70,Mute),1.4f);
   Glyph(settings?"gear":prompt?"pad":"dots",x+38,y+29,25,Mint);
   Label(prompt?(View.ForcePrompt?"Forçar o encerramento?":"Sair do jogo?"):settings?"Ajustes":Selected.Name,x+36,y+61,w-72,54,33,Ink,true);
   string desc=prompt?View.Question+(View.Emulator?"  ·  O emulador também será fechado.":""):settings?(Capturing?"Solte os botões e pressione o botão desejado.":Connected?Generic?"Controle genérico conectado":"Controle XInput conectado":"Conecte um controle para vincular um botão."):"As imagens ficam neste computador.";
   Label(desc,x+38,y+120,w-76,prompt?56:36,18,Mute,false,0,prompt);
   if(prompt)Label(View.ForcePrompt?"Você pode perder o progresso não salvo.":"Salve antes de sair. Se não fechar, repita o atalho após 4 s.",x+38,y+180,w-76,35,18,View.ForcePrompt?C(0xFFAF92):Mute);
   for(int i=0;i<rows.Length;i++){
    float rw=prompt?(w-90)/2:w-64,rx=prompt?x+38+i*(rw+14):x+32,ry=prompt?y+250:y+173+i*60;
    bool on=i==Choice;
    Box(rx,ry,rw,52,prompt?26:12,on?Mint:Alpha(15,Ink),Color.Transparent);
    Label(rows[i],rx+16,ry,rw-32,51,18,on?Dark:Ink,true,prompt?1:0);
    if(settings&&i<3){
     string v=i==0?(Capturing?"Aguardando…":Pad.Labels[Config.Button]):i==1?(Config.Hold==0?"Toque":(Config.Hold/1000.0).ToString("0.0",new System.Globalization.CultureInfo("pt-BR"))+" s"):Config.Motion?"Ativadas":"Desativadas";
     Label(v,rx+rw-284,ry,258,51,17,on?Dark:Mint,false,2);
    }
    Hit(rx,ry,rw,52,"choice"+i);
   }
   if(Capturing)Label("Esc para cancelar",x+38,y+h-51,w-76,33,15,Mute);
  }
  public void Draw(Graphics graphics,int pixels,int height){
   hits.Clear();g=graphics;if(pixels<=0||height<=0)return;
   uiScale=Math.Min(pixels/(float)Width,height/900f);
   offsetX=(pixels-Width*uiScale)*.5f;offsetY=(height-900*uiScale)*.5f;
   g.Clear(Dark);
   if(Art.Current!=null){
    float opacity=Config.Motion?Math.Min(1,(Now-Art.FadeStart)/230f):1;
    if(Art.Previous!=null&&opacity<1){
     g.DrawImageUnscaled(Art.Previous,0,0);
     var matrix=new ColorMatrix{Matrix33=Math.Max(0,opacity)};
     using(var attrs=new ImageAttributes()){attrs.SetColorMatrix(matrix);g.DrawImage(Art.Current,new Rectangle(0,0,pixels,height),0,0,pixels,height,GraphicsUnit.Pixel,attrs);}
    }else{
     if(Art.Previous!=null){Art.Previous.Dispose();Art.Previous=null;}
     g.DrawImageUnscaled(Art.Current,0,0);
    }
   }
   var state=g.Save();g.TranslateTransform(offsetX,offsetY);g.ScaleTransform(uiScale,uiScale);g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
   g.SmoothingMode=SmoothingMode.AntiAlias;g.InterpolationMode=InterpolationMode.HighQualityBilinear;
   if(Panel=="vault")VaultPanel();
   else if(Panel=="achievements"&&Ach!=null)AchievementPanel();
   else if(Panel!="confirm"){
    using(var top=new LinearGradientBrush(new RectangleF(0,0,Width,340),Alpha(160,Dark),Alpha(0,Dark),LinearGradientMode.Vertical))g.FillRectangle(top,0,0,Width,340);
    Header();
    if(Selected!=null){Shelf();SelectedTitle();if(Panel=="")GameMetadata();}
    else{
     string s=!Ready?"Carregando jogos…":Search!=""?"Nenhum resultado":Tab==2?"Nenhum favorito":Tab==0?"Nenhum jogo instalado":"Sua biblioteca está vazia";
     Label(s,M,140,Width-2*M,56,28,Ink,true);
     if(Ready){
      string hint=Search!=""?"Limpe a busca para ver os outros jogos.":Tab==2?"Marque um jogo com a estrela para vê-lo aqui.":Tab==0?"Abra a Biblioteca para ver todos os títulos.":"Inclua um executável ou uma ROM pelos ajustes.";
      Label(hint,M,198,Width-2*M,42,16,Mute);
      Box(M,250,176,44,12,Alpha(24,Ink),Alpha(90,Ink));Label(Tab!=1||Search!=""?"Ver biblioteca":"Abrir ajustes",M,250,176,44,16,Ink,true,1);Hit(M,250,176,44,"empty");
     }
    }
   }
   if(Panel=="launch"&&Selected!=null)LaunchPanel();else if(Panel=="details"&&Selected!=null)DetailsPanel();else if(Panel!=""&&Panel!="achievements"&&Panel!="vault"&&Ready)Modal();
   if(Notice!=""){Box(Width/2f-405,350,810,62,16,C(0x1C3040),Mint);Label(Notice,Width/2f-384,350,768,62,17,Ink,false,1,true);}
   g.Restore(state);
  }
  public void Dispose(){CloseAchievements();foreach(var f in fonts.Values)f.Dispose();}
 }
}

using System;
using System.Linq;
using System.Collections.Generic;
namespace Aeon {
 // Only count consecutive observations of the same window and process instance.
 sealed class WindowWait {
  public PlayMessage Request;
  public ReturnTicket Ticket;
  public double Started;
  long window,birth;
  int process;
  double since,last;
  public bool Observe(double now,int pid,long born,long hwnd){
   bool stable=pid>4&&born>0&&hwnd!=0&&pid==process&&born==birth&&hwnd==window&&now-last<=1.5;
   if(!stable)since=now;
   process=pid;birth=born;window=hwnd;last=now;
   return stable&&now-since>=0.45;
  }
  public bool Expired(double now){return now-Started>=120;}
 }
 // A return ticket can only be created by an accepted play request or exit confirmation.
 sealed class ReturnTicket {
  public string Id,SessionId,Root,Exe,Name;
  public int Pid;
  public long Born;
  public bool Rom,Seen,ConfirmedExit,ContentEnded;
  public bool ForcePrompt;
  public bool CanRetry(ReturnTicket next,double now){
   return next!=null&&next.Pid==Pid&&CanClose(next.Pid,next.Born,next.SessionId)&&Identify.Same(next.Exe,Exe)
    &&Identify.Same(next.Id,Id)&&now-Created>=4&&now-Created<=90&&!Identify.Helper(Exe);
  }
  string activeContent;
  public void RetroStatus(int pid,long born,string content,bool empty){
   if(!Rom||ConfirmedExit||Pid!=pid||Born!=born||ContentEnded)return;
   if(activeContent!=null&&(empty||(content!=null&&!Identify.Same(activeContent,content))))ContentEnded=true;
   else if(content!=null)activeContent=content;
  }
  public void Attach(Proc p){
   if(p==null||p.Born==0)return;
   Pid=p.Pid;Born=p.Born;Seen=true;
  }
  public double Created,Missing=-1;
  public HashSet<long> Before=new HashSet<long>();
  public bool Matches(Proc p){
   if(ContentEnded||p==null||p.Born==0||p.Path==null||Before.Contains(p.Born))return false;
   if(Pid==p.Pid&&Born==p.Born)return true;
   if(ConfirmedExit)return false;
   if(Rom)return Pid==p.Pid&&Born==0&&Identify.Same(Exe,p.Path);
   return Identify.Same(p.Path,Exe)||(Identify.Inside(p.Path,Root)&&!Identify.Helper(p.Path));
  }
  public string Advance(double now,bool matching,bool sessionIsAlive){
   if(matching||sessionIsAlive){Seen=true;Missing=-1;return "watch";}
   if(!Seen)return now-Created>=120?"timeout":"wait";
   if(Missing<0)Missing=now;
   return now-Missing>=3?"return":"watch";
  }
  public bool CanClose(int pid,long birth,string activeSession){
   return pid==Pid&&pid>4&&birth==Born&&Born>0&&SessionId!=null&&SessionId==activeSession;
  }
 }
}

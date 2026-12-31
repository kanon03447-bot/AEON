using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;
namespace Aeon {
 // Shared wire contract. Tracker owns session identity and all game actions.
 public sealed class OverlayRequest {
  public int Protocol=1,Parent,TargetPid;
  public long ParentBorn,TargetBorn,TargetWindow;
  public string SessionId,GameId,Name,Source,SampleUtc;
  public double Running,Foreground,Active;
  public bool Achievements,ForcePrompt,Emulator,ReturnLauncher;
  [ScriptIgnore] public bool Valid{get{return Protocol==1&&Parent>4&&ParentBorn>0&&TargetPid>4&&TargetBorn>0&&TargetWindow!=0
   &&!String.IsNullOrWhiteSpace(SessionId)&&!String.IsNullOrWhiteSpace(GameId)&&!String.IsNullOrWhiteSpace(Name)
   &&ValidTime(Running)&&ValidTime(Foreground)&&ValidTime(Active);}}
  public static bool ValidTime(double n){return n>=0&&!Double.IsNaN(n)&&!Double.IsInfinity(n);}
 }
 public sealed class OverlayReply {
  public int Protocol=1,TargetPid;
  public long TargetBorn;
  public string SessionId,GameId,Action;
  public bool Force;
  public bool Matches(OverlayRequest r){
   return r!=null&&r.Valid&&Protocol==1&&TargetPid==r.TargetPid&&TargetBorn==r.TargetBorn&&SessionId==r.SessionId&&GameId==r.GameId
    &&((Action=="resume"&&!Force)||(Action=="achievements"&&r.Achievements&&!Force)||(Action=="exit"&&Force==r.ForcePrompt));
  }
  public static OverlayReply From(OverlayRequest r,string action){return new OverlayReply{TargetPid=r.TargetPid,TargetBorn=r.TargetBorn,SessionId=r.SessionId,GameId=r.GameId,Action=action,Force=action=="exit"&&r.ForcePrompt};}
 }
 public static class OverlayWire {
  public static string Root{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AEON","Overlay");}}
  public static string FileFor(string token,string suffix){return Path.Combine(Root,token+suffix+".json");}
  public static bool Token(string value){Guid token;return value!=null&&value.Length==40&&value.StartsWith("overlay-",StringComparison.Ordinal)&&Guid.TryParseExact(value.Substring(8),"N",out token);}
 }
}

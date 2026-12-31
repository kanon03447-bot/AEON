// Local data contract. No scanning, hooks, history writer or Tracker binary reference.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace Aeon {
 public sealed class Game {
  public string Id, Name, Source, Root, Exe;
  public string Confidence;
 }
 public sealed class Session {
  public string Id, GameId, Name, Source, Confidence, State;
  public string StartedUtc, LastSeenUtc, EndedUtc, Reason;
  public double RunningSeconds, ForegroundSeconds, EstimatedActiveSeconds;
  public List<int> Pids = new List<int>();
 }
 public static class Store {
  static JavaScriptSerializer Serializer() { return new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue, RecursionLimit = 64 }; }
  public static string Json(object o) { return Serializer().Serialize(o); }
  public static T Parse<T>(string s) { return Serializer().Deserialize<T>(s); }
  public static T Read<T>(string path, T fallback) {
   if (!File.Exists(path)) return fallback;
   return Parse<T>(File.ReadAllText(path, Encoding.UTF8));
  }
  public static void Atomic(string path, object value) {
   string tmp = path + ".tmp";
   using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
   using (var sw = new StreamWriter(fs, new UTF8Encoding(false))) {
    sw.Write(Json(value)); sw.Flush(); fs.Flush(true);
   }
   if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
  }
 }
 public static class Identify {
  public static string Normal(string path) {
   if(String.IsNullOrWhiteSpace(path))return "";
   try { return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
   catch { return ""; }
  }
  public static bool Same(string a, string b) { return String.Equals(a,b,StringComparison.OrdinalIgnoreCase); }
  public static bool Inside(string exe, string root) {
   if (String.IsNullOrEmpty(exe)||String.IsNullOrEmpty(root)) return false;
   return exe.StartsWith(root.TrimEnd('\\','/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
  }
  public static string FileName(string p) { try {return Path.GetFileNameWithoutExtension(p);} catch {return "";} }
  // Opera uses many processes with the same image. Identify the browser family, not tabs.
  public static string OperaBrowser(string exe) {
   if(String.IsNullOrEmpty(exe))return null;
   string n=FileName(exe).ToLowerInvariant();
   if(n=="opera_gx"||n=="opera-gx"||n=="operagx")return "opera-gx";
   if(n!="opera")return null;
   foreach(string part in exe.Split('\\','/')){
    string x=part.Replace(" ","").Replace("-","").Replace("_","").ToLowerInvariant();
    if(x=="operagx"||x=="operagxstable")return "opera-gx";
   }
   // A custom portable install may not reveal the edition in its path.
   return "opera";
  }
  public static string Emulator(string exe) {
   string n=FileName(exe).ToLowerInvariant();
   if(n=="retroarch"||n=="retroarch_debug")return "retroarch";
   if(n.StartsWith("pcsx2"))return "pcsx2";
   if(n=="dolphin"||n=="dolphin-emu")return "dolphin";
   if(n.StartsWith("duckstation"))return "duckstation";
   if(n.StartsWith("ppsspp"))return "ppsspp";
   if(n=="rpcs3")return "rpcs3";
   if(n=="cemu")return "cemu";
   if(n=="ryujinx"||n=="yuzu")return n;
   if(n=="mgba"||n=="desmume"||n=="melonds"||n=="snes9x"||n=="project64"||n=="xemu"||n=="xenia")return n;
   return null;
  }
  static readonly HashSet<string> RomExt = new HashSet<string>((".iso .chd .cue .bin .img .cso .pbp .elf .rom .nes .sfc .smc .gba .gbc .gb .n64 .z64 .v64 .nds .3ds .wbfs .rvz .gcz .wad .gdi .cdi .nsp .xci .rpx .dol .gcm .m3u .mds .zip .7z .pce .a26 .a78 .sms .gg .gen .md .smd .32x .d64 .adf .dsk .xex .xbe .xiso .wua .wud .wux .nro").Split(' '),StringComparer.OrdinalIgnoreCase);
  public static bool IsRom(string p) { try {return RomExt.Contains(Path.GetExtension(p));}catch{return false;} }
  public static Game Rom(string emulator,string path,string source) {
   return new Game{Id="rom:"+emulator+":"+Normal(path).ToLowerInvariant(),Name=FileName(path),Source=source,Confidence=source=="manual-rom"?"manual":"provisional",Exe=path};
  }
 }
}

using System;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
namespace Aeon {
 // No activation, no display-mode change, no input interception.
 public static class PassiveWindow {
  public const int NoActivate=0x08000000,ToolWindow=0x80,AppWindow=0x40000,Topmost=0x8;
  public const int MouseActivate=0x21,MaNoActivate=3;
  [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
  [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr h,IntPtr insert,int x,int y,int cx,int cy,uint flags);
  [DllImport("shell32.dll")]static extern int SHQueryUserNotificationState(out int state);
  public static int Styles(int existing){return (existing|NoActivate|ToolWindow|Topmost)&~AppWindow;}
  public static bool GameInForeground(int pid){
   if(pid<=4)return false;
   var h=GetForegroundWindow();uint actual;
   return h!=IntPtr.Zero&&!IsIconic(h)&&GetWindowThreadProcessId(h,out actual)!=0&&actual==pid;
  }
  public static bool ExclusiveFullscreen(){
   try{int state;return SHQueryUserNotificationState(out state)==0&&state==3;}catch{return false;}
  }
  public static bool CanShow(int pid){return GameInForeground(pid)&&!ExclusiveFullscreen();}
  public static void Raise(IntPtr handle){if(handle!=IntPtr.Zero)SetWindowPos(handle,new IntPtr(-1),0,0,0,0,0x0001|0x0002|0x0010|0x0040|0x0200);}
  static string CloseName(string module){return "Local\\AEON"+module+"PassiveClose_"+WindowsIdentity.GetCurrent().User.Value;}
  public static EventWaitHandle CloseEvent(string module){return new EventWaitHandle(false,EventResetMode.AutoReset,CloseName(module));}
  public static bool RequestClose(string module){try{using(var ev=EventWaitHandle.OpenExisting(CloseName(module)))return ev.Set();}catch{return false;}}
 }
 // Reads only named navigation keys and only while the original game
 // is foreground. No keyboard hook, no logging or suppression of game input.
 public sealed class PassiveKeyGate {
  bool armed;int previous;long repeat;
  public void Reset(){armed=false;previous=0;repeat=0;}
  public int Pulse(int bits,int directional,long now){
   if(bits==0){armed=true;previous=0;return 0;}
   if(!armed)return 0;
   int pressed=bits&~previous;previous=bits;
   if(pressed!=0){repeat=now+330;return pressed&-pressed;}
   int dirs=bits&directional;
   if(dirs!=0&&now>=repeat){repeat=now+115;return dirs&-dirs;}
   return 0;
  }
 }
 public sealed class PassiveKeys {
  [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
  static readonly int[] VK={0x25,0x27,0x26,0x28,0x0d,0x1b,0x51,0x45,0x47,0x46,0x4f,0x21,0x22};
  static readonly string[] Actions={"prev","next","up","down","ok","back","tab-","tab+","achievements","fav","options","page-","page+"};
  readonly PassiveKeyGate gate=new PassiveKeyGate();
  readonly int count;
  public PassiveKeys(bool achievements){count=achievements?VK.Length:6;}
  static bool Down(int key){return (GetAsyncKeyState(key)&0x8000)!=0;}
  public void Reset(){gate.Reset();}
  public string Read(long now){
   if(Down(0x11)||Down(0x12)||Down(0x5b)||Down(0x5c)){gate.Reset();return null;}
   int bits=0;for(int i=0;i<count;i++)if(Down(VK[i]))bits|=1<<i;
   int pulse=gate.Pulse(bits,15,now);
   if(pulse==0)return null;
   for(int i=0;i<count;i++)if(pulse==(1<<i))return Actions[i];return null;
  }
 }
}

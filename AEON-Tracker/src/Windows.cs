using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Collections.Concurrent;

namespace Aeon {
 public sealed class Proc {
  public int Pid, Parent; public string Name, Path; public long Born;
  public string Emulator, Browser; public Game Rom; public bool RomPending;
  public DateTime FirstObserved=DateTime.UtcNow;
 }
 public static class Win {
  [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
  struct ENTRY { public uint Size,Usage,Pid; public UIntPtr Heap; public uint Module,Threads,Parent; public int Priority; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string Name; }
  [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr CreateToolhelp32Snapshot(uint flags,uint pid);
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]static extern bool Process32FirstW(IntPtr h,ref ENTRY e);
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]static extern bool Process32NextW(IntPtr h,ref ENTRY e);
  [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr OpenProcess(uint access,bool inherit,int pid);
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool CloseHandle(IntPtr h);
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]static extern bool QueryFullProcessImageNameW(IntPtr h,uint flags,StringBuilder text,ref uint size);
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetProcessTimes(IntPtr h,out long creation,out long exit,out long kernel,out long user);
  [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr wnd,out uint pid);
  [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr wnd);
  [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern int GetWindowTextW(IntPtr wnd,StringBuilder s,int max);
  [StructLayout(LayoutKind.Sequential)]struct LAST {public uint Size,Time;}
  [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref LAST info);
  [DllImport("kernel32.dll")]static extern uint GetTickCount();
  public delegate void Winevent(IntPtr hook,uint ev,IntPtr wnd,int obj,int child,uint thread,uint time);
  [DllImport("user32.dll")]public static extern IntPtr SetWinEventHook(uint min,uint max,IntPtr mod,Winevent cb,uint pid,uint thread,uint flags);
  [DllImport("user32.dll")]public static extern bool UnhookWinEvent(IntPtr hook);
  [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern IntPtr CommandLineToArgvW(string cmd,out int argc);
  [DllImport("kernel32.dll")]static extern IntPtr LocalFree(IntPtr p);
  public static bool SameLifetime(Proc p){
   if(p.Born==0)return false;
   IntPtr h=OpenProcess(0x1000,false,p.Pid);
   if(h==IntPtr.Zero)return false;
   try{long a,b,c,d;return GetProcessTimes(h,out a,out b,out c,out d)&&a==p.Born;}finally{CloseHandle(h);}
  }
  public static Dictionary<int,Proc> Processes(Dictionary<int,Proc> prev,HashSet<int> invalid,HashSet<int> verify) {
   var result=new Dictionary<int,Proc>();IntPtr h=CreateToolhelp32Snapshot(2,0);
   if(h==new IntPtr(-1))return null;
   try{
    var e=new ENTRY();e.Size=(uint)Marshal.SizeOf(typeof(ENTRY));
    if(!Process32FirstW(h,ref e))return null;
    do {
     int pid=(int)e.Pid;if(pid<=4)continue;
     Proc p;
     if(!invalid.Contains(pid)&&prev.TryGetValue(pid,out p)&&Identify.Same(p.Name,e.Name)&&(p.Path!=null||(DateTime.UtcNow-p.FirstObserved).TotalSeconds>3)&&(!verify.Contains(pid)||SameLifetime(p))){result[pid]=p;continue;}
     Proc old;
     p=new Proc{Pid=pid,Parent=(int)e.Parent,Name=e.Name};
     if(!invalid.Contains(pid)&&prev.TryGetValue(pid,out old)&&Identify.Same(old.Name,e.Name))p.FirstObserved=old.FirstObserved;
     IntPtr ph=OpenProcess(0x1000,false,pid);
     if(ph!=IntPtr.Zero)try{
      var sb=new StringBuilder(1024);uint size=(uint)sb.Capacity;long b,x,k,u;
      bool ok=QueryFullProcessImageNameW(ph,0,sb,ref size);
      if(!ok&&Marshal.GetLastWin32Error()==122){sb=new StringBuilder(32768);size=(uint)sb.Capacity;ok=QueryFullProcessImageNameW(ph,0,sb,ref size);}
      if(ok)p.Path=Identify.Normal(sb.ToString());
      if(GetProcessTimes(ph,out b,out x,out k,out u))p.Born=b;
     }finally{CloseHandle(ph);}
     // If query was temporarily denied, do not trust a stale path.
     if(!String.IsNullOrEmpty(p.Path)){p.Emulator=Identify.Emulator(p.Path);p.Browser=Identify.OperaBrowser(p.Path);}
     if(prev.TryGetValue(pid,out old)&&p.Born!=0&&old.Born==p.Born&&Identify.Same(old.Path,p.Path)){
      p=old; // same identity: retain async command result and manual suppression
     }
     result[pid]=p;
    }while(Process32NextW(h,ref e));
   }finally{CloseHandle(h);}
   return result;
  }
  public static int Foreground() {
   IntPtr wnd=GetForegroundWindow();uint pid;
   if(wnd==IntPtr.Zero||!IsWindowVisible(wnd))return 0;
   GetWindowThreadProcessId(wnd,out pid);return (int)pid;
  }
  public static string ForegroundTitle() {
   var sb=new StringBuilder(1024);GetWindowTextW(GetForegroundWindow(),sb,sb.Capacity);return sb.ToString();
  }
  public static double IdleSeconds() {
   var l=new LAST{Size=(uint)Marshal.SizeOf(typeof(LAST))};
   if(!GetLastInputInfo(ref l))return 0;
   return unchecked(GetTickCount()-l.Time)/1000.0;
  }
  public static string[] Arguments(string cmd) {
   int n;IntPtr p=CommandLineToArgvW(cmd,out n);if(p==IntPtr.Zero)return new string[0];
   try{var args=new string[n];for(int i=0;i<n;i++)args[i]=Marshal.PtrToStringUni(Marshal.ReadIntPtr(p,i*IntPtr.Size));return args;}
   finally{LocalFree(p);}
  }
  public static Game RomFromCommand(Proc p) {
   // WMI is queried exactly once for this emulator process, never for every tick.
   try{
    using(var search=new ManagementObjectSearcher("SELECT CommandLine FROM Win32_Process WHERE ProcessId="+p.Pid)){
     foreach(ManagementObject o in search.Get())using(o){
      string cmd=o["CommandLine"] as string;if(String.IsNullOrEmpty(cmd))continue;
      var args=Arguments(cmd);
      for(int i=1;i<args.Length;i++){
       string a=args[i];int eq=a.IndexOf('=');if(eq>0&&a.StartsWith("-"))a=a.Substring(eq+1);
       if(!Identify.IsRom(a)||!System.IO.Path.IsPathRooted(a)||!File.Exists(a))continue;
       return Identify.Rom(p.Emulator,a,"emulator-commandline");
      }
     }
    }
   }catch{}
   return null;
  }
 }
 public sealed class ProcessEvents:IDisposable {
  ManagementEventWatcher start,stop;
  public readonly ConcurrentQueue<int> Changes=new ConcurrentQueue<int>();
  public volatile bool Available;
  public ProcessEvents(){
   try{
    start=new ManagementEventWatcher(new WqlEventQuery("SELECT * FROM Win32_ProcessStartTrace"));
    stop=new ManagementEventWatcher(new WqlEventQuery("SELECT * FROM Win32_ProcessStopTrace"));
    start.EventArrived+=OnEvent;stop.EventArrived+=OnEvent;
    start.Stopped+=OnStopped;stop.Stopped+=OnStopped;
    start.Start();stop.Start();Available=true;
   }catch{Dispose();}
  }
  void OnEvent(object sender,EventArrivedEventArgs a){try{Changes.Enqueue(Convert.ToInt32(a.NewEvent["ProcessID"]));}catch{}}
  void OnStopped(object sender,StoppedEventArgs a){Available=false;}
  public void Dispose(){Available=false;foreach(var w in new[]{start,stop})if(w!=null){try{w.Stop();}catch{}try{w.Dispose();}catch{}}}
 }
 public sealed class RetroResult {public int Pid;public long Born;public Game Game;public bool Paused,Empty,Success;}
 public static class RetroQuery {
  public static RetroResult Read(Proc p,int port) {
   var result=new RetroResult{Pid=p.Pid,Born=p.Born};
   try{
    using(var u=new UdpClient(AddressFamily.InterNetwork)){
     u.Client.ReceiveTimeout=450;u.Connect(IPAddress.Loopback,port);
     byte[] b=Encoding.ASCII.GetBytes("GET_STATUS");u.Send(b,b.Length);
     IPEndPoint ep=null;string s=Encoding.UTF8.GetString(u.Receive(ref ep));
     bool paused,empty;result.Game=Identify.Retro(s,out paused,out empty);
     result.Paused=paused;result.Empty=empty;result.Success=empty||result.Game!=null;
    }
   }catch{}
   return result;
  }
 }
}

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace Aeon {
 public static class Pad {
  public const int Up=1,Down=2,Left=4,Right=8,Menu=16,Back=32,L3=64,R3=128,LB=256,RB=512,LT=1024,RT=2048,A=4096,B=8192,X=16384,Y=32768;
  public static readonly Dictionary<int,string> Labels=new Dictionary<int,string>{
   {Back,"Voltar / Select"},{Menu,"Menu / Start"},{L3,"L3"},{R3,"R3"},{LB,"LB"},{RB,"RB"},{LT,"LT"},{RT,"RT"},
   {A,"A"},{B,"B"},{X,"X"},{Y,"Y"},{Up,"Cima"},{Down,"Baixo"},{Left,"Esquerda"},{Right,"Direita"},{0,"Desativado"}};
  [StructLayout(LayoutKind.Sequential)] struct State {
   public uint Packet;public ushort Buttons;public byte L,R;public short X,Y,RX,RY;
  }
  [DllImport("xinput1_4.dll",EntryPoint="XInputGetState")]static extern uint Get(uint index,out State s);
  [StructLayout(LayoutKind.Sequential)]struct Joy {
   public uint Size,Flags,X,Y,Z,R,U,V,Buttons,Number,Pov,Reserved,Reserved2;
  }
  [DllImport("winmm.dll")]static extern uint joyGetPosEx(uint index,ref Joy j);
  static readonly int[] Generic={A,B,X,Y,LB,RB,LT,RT,Back,Menu,L3,R3};
  public static int Axes(int x,int y){
   if(Math.Max(Math.Abs(x),Math.Abs(y))<18000)return 0;
   if(Math.Abs(x)>Math.Abs(y))return x<0?Left:Right;
   return y<0?Down:Up;
  }
  public static int Read(int slot,bool thumb){
   try{
    if(slot<4){
     State s;if(Get((uint)slot,out s)!=0)return -1;
     return (s.Buttons&0xf3ff)|(s.L>170?LT:0)|(s.R>170?RT:0)|(thumb?Axes(s.X,s.Y):0);
    }
    Joy j=new Joy{Size=52,Flags=0xc3,Pov=65535};
    if(joyGetPosEx((uint)slot-4,ref j)!=0)return -1;
    int bits=thumb?Axes((int)j.X-32768,32768-(int)j.Y):0;
    for(int i=0;i<Generic.Length;i++)if((j.Buttons&(1u<<i))!=0)bits|=Generic[i];
    if(j.Pov<36000)bits|=new[]{Up,Right,Down,Left}[((j.Pov+4500)/9000)%4];
    return bits;
   }catch{return -1;}
  }
 }
 public sealed class PadReader {
  public readonly int[] Bits=new int[8];
  readonly long[] next=new long[8];
  public bool Connected,Generic;
  public int Read(long now,bool thumb){
   Connected=false;Generic=false;int all=0;
   for(int i=0;i<8;i++){
    if(i>=4&&Connected&&!Generic){Bits[i]=-1;continue;}
    int bits=now>=next[i]?Pad.Read(i,thumb):-1;
    Bits[i]=bits;
    if(bits<0){if(now>=next[i])next[i]=now+1000;continue;}
    Connected=true;Generic=i>=4;all|=bits;
   }
   return all;
  }
 }
}

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Aeon {
 // Visual identity only. No timers, files, network or process monitoring.
 static class AeonAppearance {
  public static readonly Color Background=Color.FromArgb(13,15,23), Surface=Color.FromArgb(23,27,39),
   Elevated=Color.FromArgb(31,36,52), Border=Color.FromArgb(43,50,70), Foreground=Color.FromArgb(237,240,252),
   Muted=Color.FromArgb(163,174,197), Accent=Color.FromArgb(170,157,255), Mint=Color.FromArgb(119,222,197),
   Amber=Color.FromArgb(248,196,116), Rose=Color.FromArgb(249,145,159);
  [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int a,ref int v,int size);
  public static void DarkChrome(IntPtr handle){try{int yes=1;if(DwmSetWindowAttribute(handle,20,ref yes,4)!=0)DwmSetWindowAttribute(handle,19,ref yes,4);}catch{}}
  public static Icon AppIcon(){try{return Icon.ExtractAssociatedIcon(Application.ExecutablePath)??(Icon)SystemIcons.Application.Clone();}catch{return (Icon)SystemIcons.Application.Clone();}}
  public static Bitmap Glyph(string kind,Color color,int size){
   Bitmap b=new Bitmap(size,size);
   using(var g=Graphics.FromImage(b)){
    g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(size/24f,size/24f);
    using(var p=new Pen(color,1.8f)){p.StartCap=LineCap.Round;p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;
     switch(kind){
      case "browser":g.DrawEllipse(p,3,3,18,18);g.DrawArc(p,7,3,10,18,90,180);g.DrawArc(p,7,3,10,18,270,180);g.DrawLine(p,3,12,21,12);break;
      case "monitor":g.DrawRectangle(p,3,4,18,13);g.DrawLine(p,8,21,16,21);g.DrawLine(p,12,17,12,21);break;
      case "play":g.DrawEllipse(p,2,2,20,20);g.DrawPolygon(p,new[]{new PointF(10,7),new PointF(16,12),new PointF(10,17)});break;
      case "library":g.DrawRectangle(p,3,4,5,16);g.DrawRectangle(p,9,4,5,16);g.DrawPolygon(p,new[]{new PointF(15,5),new PointF(19,4),new PointF(22,19),new PointF(18,20)});break;
      case "link":g.DrawArc(p,2,6,12,12,90,180);g.DrawArc(p,10,6,12,12,270,180);g.DrawLine(p,8,12,16,12);break;
      case "plus":g.DrawEllipse(p,3,3,18,18);g.DrawLine(p,7,12,17,12);g.DrawLine(p,12,7,12,17);break;
      case "focus":g.DrawLines(p,new[]{new Point(3,9),new Point(3,3),new Point(9,3)});g.DrawLines(p,new[]{new Point(15,3),new Point(21,3),new Point(21,9)});g.DrawLines(p,new[]{new Point(21,15),new Point(21,21),new Point(15,21)});g.DrawLines(p,new[]{new Point(9,21),new Point(3,21),new Point(3,15)});g.DrawEllipse(p,9,9,6,6);break;
      case "ignore":g.DrawEllipse(p,3,3,18,18);g.DrawLine(p,6,18,18,6);break;
      case "disc":g.DrawEllipse(p,3,3,18,18);g.DrawEllipse(p,9,9,6,6);break;
      case "stop":g.DrawRectangle(p,5,5,14,14);break;
      case "refresh":g.DrawArc(p,4,4,16,16,45,280);g.DrawLines(p,new[]{new Point(20,3),new Point(20,10),new Point(13,10)});break;
      case "history":g.DrawArc(p,3,3,18,18,215,315);g.DrawLines(p,new[]{new Point(3,3),new Point(3,10),new Point(10,10)});g.DrawLines(p,new[]{new Point(12,7),new Point(12,12),new Point(16,14)});break;
      case "export":g.DrawLines(p,new[]{new Point(4,13),new Point(4,21),new Point(20,21),new Point(20,13)});g.DrawLine(p,12,3,12,15);g.DrawLines(p,new[]{new Point(7,10),new Point(12,15),new Point(17,10)});break;
      case "folder":g.DrawPolygon(p,new[]{new Point(2,6),new Point(10,6),new Point(12,9),new Point(22,9),new Point(20,20),new Point(2,20)});break;
      case "power":g.DrawArc(p,4,4,16,16,-55,290);g.DrawLine(p,12,2,12,12);break;
      case "close":g.DrawLine(p,5,5,19,19);g.DrawLine(p,19,5,5,19);break;
      default:g.DrawEllipse(p,4,4,16,16);break;
     }
    }
   }
   return b;
  }
  public static void StyleMenu(ContextMenuStrip menu){
   menu.BackColor=Surface;menu.ForeColor=Foreground;menu.Font=new Font("Segoe UI",10);
   menu.Renderer=new ToolStripProfessionalRenderer(new Palette());menu.ImageScalingSize=new Size(19,19);
   foreach(ToolStripItem i in menu.Items){i.ForeColor=Foreground;i.Padding=new Padding(6,5,8,5);}
  }
  sealed class Palette:ProfessionalColorTable {
   public override Color ToolStripDropDownBackground{get{return Surface;}}
   public override Color ImageMarginGradientBegin{get{return Surface;}}
   public override Color ImageMarginGradientMiddle{get{return Surface;}}
   public override Color ImageMarginGradientEnd{get{return Surface;}}
   public override Color MenuBorder{get{return Border;}}
   public override Color MenuItemBorder{get{return Elevated;}}
   public override Color MenuItemSelected{get{return Elevated;}}
   public override Color MenuItemSelectedGradientBegin{get{return Elevated;}}
   public override Color MenuItemSelectedGradientEnd{get{return Elevated;}}
   public override Color MenuItemPressedGradientBegin{get{return Elevated;}}
   public override Color MenuItemPressedGradientEnd{get{return Elevated;}}
   public override Color SeparatorDark{get{return Border;}}
   public override Color SeparatorLight{get{return Surface;}}
   public override Color CheckBackground{get{return Elevated;}}
   public override Color CheckSelectedBackground{get{return Elevated;}}
   public override Color CheckPressedBackground{get{return Elevated;}}
  }
 }
}

using System;using System.Runtime.InteropServices;
class RC{
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint dx,uint dy,uint d,UIntPtr e);
 [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
 [StructLayout(LayoutKind.Sequential)] public struct POINT{public int X;public int Y;}
 static void Main(string[] a){
  int x=int.Parse(a[0]), y=int.Parse(a[1]);
  POINT old; GetCursorPos(out old);
  SetCursorPos(x,y); System.Threading.Thread.Sleep(120);
  mouse_event(0x0002,0,0,0,UIntPtr.Zero); System.Threading.Thread.Sleep(60);
  mouse_event(0x0004,0,0,0,UIntPtr.Zero);
  System.Threading.Thread.Sleep(150);
  SetCursorPos(old.X,old.Y);
 }
}

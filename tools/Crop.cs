using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Runtime.InteropServices;

class Crop
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    // 用法：Crop.exe <输出> <x> <y> <w> <h>
    // x = "R" 表示贴右边缘（x = 屏宽 - w）；y = "B" 表示贴下边缘（y = 屏高 - h）
    static void Main(string[] args)
    {
        SetProcessDPIAware();
        Rectangle b = Screen.PrimaryScreen.Bounds;
        string path = args[0];
        int w = int.Parse(args[3]), h = int.Parse(args[4]);
        int x = args[1] == "R" ? b.Width - w : int.Parse(args[1]);
        int y = args[2] == "B" ? b.Height - h : int.Parse(args[2]);
        using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(bmp)) g.CopyFromScreen(x, y, 0, 0, bmp.Size);
            bmp.Save(path, ImageFormat.Png);
        }
        Console.WriteLine("screen " + b.Width + "x" + b.Height + " saved " + path);
    }
}
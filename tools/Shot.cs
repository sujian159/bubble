using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

class Shot
{
    static void Main(string[] args)
    {
        string path = args.Length > 0 ? args[0] : "shot.png";
        Rectangle b = Screen.PrimaryScreen.Bounds;
        using (Bitmap bmp = new Bitmap(b.Width, b.Height))
        {
            using (Graphics g = Graphics.FromImage(bmp)) g.CopyFromScreen(0, 0, 0, 0, bmp.Size);
            bmp.Save(path, ImageFormat.Png);
        }
        Console.WriteLine("saved " + path);
    }
}
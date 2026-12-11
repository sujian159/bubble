// 把选定的方形图标裁成带圆角透明的多尺寸 .ico，并导出透明 PNG
// 用法：MakeIcon.exe <输入png> <输出ico> <输出png1024>
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

class MakeIcon
{
    static void Main(string[] args)
    {
        string src = args[0], icoOut = args[1], pngOut = args[2];
        Bitmap raw = new Bitmap(src);
        int S = Math.Min(raw.Width, raw.Height);
        Bitmap baseImg = new Bitmap(S, S, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(baseImg))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(raw, new Rectangle(0, 0, S, S));
        }
        raw.Dispose();

        // 原图圆角约 250/1536，留 2px 余量把白边吃掉
        double radius = S * (252.0 / 1536.0);
        ApplyRoundMask(baseImg, S, radius);

        Bitmap big = Downscale(baseImg, 1024);
        baseImg.Dispose();
        big.Save(pngOut, ImageFormat.Png);

        int[] sizes = new int[] { 16, 24, 32, 40, 48, 64, 128, 256 };
        Bitmap[] imgs = new Bitmap[sizes.Length];
        for (int i = 0; i < sizes.Length; i++) imgs[i] = Downscale(big, sizes[i]);
        WriteIco(icoOut, imgs);
        foreach (Bitmap b in imgs) b.Dispose();
        big.Dispose();
        Console.WriteLine("ok " + icoOut);
    }

    static void ApplyRoundMask(Bitmap bmp, int size, double r)
    {
        BitmapData bd = bmp.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            int stride = bd.Stride;
            byte[] buf = new byte[stride * size];
            Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
            const int SS = 4;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int inside = 0;
                    for (int sy = 0; sy < SS; sy++)
                        for (int sx = 0; sx < SS; sx++)
                        {
                            double px = x + (sx + 0.5) / SS, py = y + (sy + 0.5) / SS;
                            double cx = Math.Min(Math.Max(px, r), size - r);
                            double cy = Math.Min(Math.Max(py, r), size - r);
                            double dx = px - cx, dy = py - cy;
                            if (dx * dx + dy * dy <= r * r) inside++;
                        }
                    double cov = inside / (double)(SS * SS);
                    int o = y * stride + x * 4;
                    buf[o + 3] = (byte)(buf[o + 3] * cov);
                }
            }
            Marshal.Copy(buf, 0, bd.Scan0, buf.Length);
        }
        finally { bmp.UnlockBits(bd); }
    }

    static Bitmap Downscale(Bitmap src, int size)
    {
        Bitmap cur = src;
        bool owned = false;
        while (cur.Width / 2 >= size)
        {
            int w = Math.Max(size, cur.Width / 2);
            Bitmap half = new Bitmap(w, w, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(half))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(cur, new Rectangle(0, 0, w, w));
            }
            if (owned) cur.Dispose();
            cur = half; owned = true;
        }
        Bitmap outp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(outp))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(cur, new Rectangle(0, 0, size, size));
        }
        if (owned) cur.Dispose();
        return outp;
    }

    static void WriteIco(string path, Bitmap[] imgs)
    {
        byte[][] data = new byte[imgs.Length][];
        for (int i = 0; i < imgs.Length; i++)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                imgs[i].Save(ms, ImageFormat.Png);
                data[i] = ms.ToArray();
            }
        }
        using (FileStream fs = new FileStream(path, FileMode.Create))
        using (BinaryWriter w = new BinaryWriter(fs))
        {
            w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)imgs.Length);
            int offset = 6 + 16 * imgs.Length;
            for (int i = 0; i < imgs.Length; i++)
            {
                int s = imgs[i].Width;
                w.Write((byte)(s >= 256 ? 0 : s));
                w.Write((byte)(s >= 256 ? 0 : s));
                w.Write((byte)0); w.Write((byte)0);
                w.Write((ushort)1); w.Write((ushort)32);
                w.Write(data[i].Length);
                w.Write(offset);
                offset += data[i].Length;
            }
            for (int i = 0; i < imgs.Length; i++) w.Write(data[i]);
        }
    }
}
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Drawing.Imaging;

class CoverGen
{
    static GraphicsPath Round(Rectangle r, int radius)
    {
        GraphicsPath p = new GraphicsPath();
        int d = radius * 2;
        if (d > r.Height) d = r.Height;
        if (d > r.Width) d = r.Width;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static void Main(string[] args)
    {
        string outPath = args.Length > 0 ? args[0] : "cover.png";
        int w = 960, h = 540;
        using (Bitmap bmp = new Bitmap(w, h))
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, w, h),
                Color.FromArgb(255, 22, 27, 38), Color.FromArgb(255, 42, 58, 84), LinearGradientMode.ForwardDiagonal))
                g.FillRectangle(bg, 0, 0, w, h);

            // 光晕
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(560, -160, 620, 620);
                using (PathGradientBrush pb = new PathGradientBrush(gp))
                {
                    pb.CenterColor = Color.FromArgb(90, 88, 140, 255);
                    pb.SurroundColors = new Color[] { Color.FromArgb(0, 88, 140, 255) };
                    g.FillPath(pb, gp);
                }
            }

            // 标题
            using (Font f1 = new Font("Microsoft YaHei UI", 62f, FontStyle.Bold))
            using (SolidBrush b1 = new SolidBrush(Color.FromArgb(255, 245, 247, 252)))
                g.DrawString("信息提醒", f1, b1, 72, 96);
            using (Font f2 = new Font("Microsoft YaHei UI", 20f, FontStyle.Regular))
            using (SolidBrush b2 = new SolidBrush(Color.FromArgb(190, 176, 196, 230)))
                g.DrawString("像 macOS 一样，右上角弹卡片", f2, b2, 76, 208);
            using (Font f3 = new Font("Microsoft YaHei UI", 18f, FontStyle.Regular))
            using (SolidBrush b3 = new SolidBrush(Color.FromArgb(150, 150, 175, 215)))
                g.DrawString("微信 · 企业微信 · 飞书 · 钉钉 · QQ", f3, b3, 76, 254);

            // 小标签
            using (Font f4 = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold))
            using (SolidBrush b4 = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
            using (GraphicsPath tp = Round(new Rectangle(76, 322, 196, 42), 21))
            using (SolidBrush bg4 = new SolidBrush(Color.FromArgb(46, 90, 150, 255)))
            {
                g.FillPath(bg4, tp);
                g.DrawString("岛仔插件 · v1.0.0", f4, b4, new RectangleF(76, 331, 196, 26), Centered());
            }

            // 右侧卡片示意
            for (int k = 2; k >= 0; k--)
            {
                int offY = 108 + k * 104;
                int alpha = 255;
                Rectangle card = new Rectangle(556, offY, 336, 92);
                for (int i = 16; i >= 1; i--)
                {
                    using (GraphicsPath sp = Round(new Rectangle(card.X - i / 2, card.Y - i / 2 + 4, card.Width + i, card.Height + i), 18 + i / 2))
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(Math.Min(70, 4 * (17 - i)), 0, 0, 0)))
                        g.FillPath(sb, sp);
                }
                using (GraphicsPath cp = Round(card, 18))
                using (LinearGradientBrush lb = new LinearGradientBrush(card,
                    Color.FromArgb(alpha, 248, 249, 252), Color.FromArgb(alpha, 238, 240, 246), LinearGradientMode.Vertical))
                    g.FillPath(lb, cp);
                using (GraphicsPath cp = Round(card, 18))
                using (Pen pen = new Pen(Color.FromArgb(40, 255, 255, 255), 1))
                    g.DrawPath(pen, cp);

                string appName = k == 0 ? "微信" : (k == 1 ? "飞书" : "企业微信");
                string title = k == 0 ? "张工：方案改好了" : (k == 1 ? "评审会议改到 15:30" : "合同已盖章回传");
                Color acc = k == 0 ? Color.FromArgb(255, 7, 193, 96) : (k == 1 ? Color.FromArgb(255, 51, 112, 255) : Color.FromArgb(255, 43, 125, 225));

                Rectangle iconR = new Rectangle(card.X + 14, card.Y + 16, 40, 40);
                using (GraphicsPath ip = Round(iconR, 10))
                using (SolidBrush ib = new SolidBrush(Color.FromArgb(alpha, acc)))
                    g.FillPath(ib, ip);
                using (Font fi = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold))
                using (SolidBrush bi = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255)))
                using (StringFormat sf = Centered())
                    g.DrawString(appName.Substring(0, 1), fi, bi, iconR, sf);

                using (Font fa = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold))
                using (SolidBrush ba = new SolidBrush(Color.FromArgb(alpha, acc)))
                    g.DrawString(appName, fa, ba, card.X + 66, card.Y + 14);
                using (Font ft = new Font("Microsoft YaHei UI", 15.5f, FontStyle.Bold))
                using (SolidBrush bt = new SolidBrush(Color.FromArgb(alpha, 32, 32, 36)))
                using (StringFormat el = new StringFormat())
                {
                    el.Trimming = StringTrimming.EllipsisCharacter;
                    el.FormatFlags = StringFormatFlags.NoWrap;
                    g.DrawString(title, ft, bt, new RectangleF(card.X + 66, card.Y + 40, card.Width - 84, 30), el);
                }
                using (Font fs = new Font("Microsoft YaHei UI", 12f, FontStyle.Regular))
                using (SolidBrush bs = new SolidBrush(Color.FromArgb(alpha, 130, 130, 140)))
                    g.DrawString("刚刚", fs, bs, card.X + 66, card.Y + 66);
            }

            g.Save();
            bmp.Save(outPath, ImageFormat.Png);
        }
        Console.WriteLine("cover saved " + outPath);
    }

    static StringFormat Centered()
    {
        StringFormat sf = new StringFormat();
        sf.Alignment = StringAlignment.Center;
        sf.LineAlignment = StringAlignment.Center;
        return sf;
    }
}
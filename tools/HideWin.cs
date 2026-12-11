// 测试用：一个「自己把自己藏起来」的窗口（模拟收进托盘的微信）
using System;
using System.Drawing;
using System.Windows.Forms;

class HideWin
{
    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Form f = new Form();
        f.Text = "QQ";
        f.Size = new Size(420, 260);
        f.Show();
        Application.DoEvents();
        f.Hide();
        Application.Run(f);
    }
}
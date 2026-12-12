// 测试用：创建一个「不响应」的窗口，模拟目标程序卡住的情况
// 编译后改名为 QQ.exe，这样信息提醒会把它当成 QQ 弹卡
using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

class HangWin
{
    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Form f = new Form();
        f.Text = "QQ";
        f.Size = new Size(420, 260);
        f.StartPosition = FormStartPosition.Manual;
        f.Location = new Point(300, 300);
        f.Show();
        f.Refresh();
        Application.DoEvents();
        // 界面线程卡死 90 秒（期间不处理任何消息）
        Thread.Sleep(90000);
    }
}
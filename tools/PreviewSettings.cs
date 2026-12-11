// 仅用于开发期预览设置窗口（不参与正式编译）
using System;
using System.Windows.Forms;

namespace InfoAlert
{
    static class PreviewSettings
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            ToastManager.CurrentConfig = Config.Load();
            SettingsForm f = new SettingsForm();
            f.TopMost = true;
            Application.Run(f);
        }
    }
}
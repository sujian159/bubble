// 冒泡 Bubble · 图形化安装/卸载程序
// 编译：csc /target:winexe /out:冒泡安装程序.exe /win32icon:..\assets\app.ico
//       /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll BubbleSetup.cs
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

// ── 快捷方式（IShellLink） ───────────────────────────────────────────
[ComImport, Guid("00021401-0000-0000-C000-000000000046")]
internal class ShellLinkCoClass { }

[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
internal interface IShellLinkW
{
    void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
    void GetIDList(out IntPtr ppidl);
    void SetIDList(IntPtr pidl);
    void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
    void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
    void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
    void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
    void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
    void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
    void GetHotkey(out short pwHotkey);
    void SetHotkey(short wHotkey);
    void GetShowCmd(out int piShowCmd);
    void SetShowCmd(int iShowCmd);
    void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
    void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
    void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
    void Resolve(IntPtr hwnd, uint fFlags);
    void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
}

namespace BubbleSetup
{
    public static class Paths
    {
        public static string LocalAppData { get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }
        public static string AppDir { get { return Path.Combine(LocalAppData, "Programs\\冒泡"); } }
        public static string DataDir { get { return Path.Combine(LocalAppData, "冒泡"); } }
        public static string Exe { get { return Path.Combine(AppDir, "冒泡.exe"); } }
        public static string StartMenuLnk { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft\\Windows\\Start Menu\\Programs\\冒泡.lnk"); } }
        public static string DesktopLnk { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "冒泡.lnk"); } }
        public const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

        public static string PayloadDir
        {
            get { return Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "payload"); }
        }

        public static bool Installed { get { return File.Exists(Exe); } }
    }

    public static class Ops
    {
        public static void KillApp()
        {
            string[] names = new string[] { "冒泡", "信息提醒" };
            for (int i = 0; i < names.Length; i++)
            {
                try
                {
                    Process[] ps = Process.GetProcessesByName(names[i]);
                    for (int j = 0; j < ps.Length; j++)
                    {
                        try { ps[j].Kill(); ps[j].WaitForExit(3000); } catch { }
                    }
                }
                catch { }
            }
            Thread.Sleep(600);
        }

        public static void MakeShortcut(string lnkPath, string target, string workDir, string desc)
        {
            object com = new ShellLinkCoClass();
            IShellLinkW link = (IShellLinkW)com;
            link.SetPath(target);
            link.SetWorkingDirectory(workDir);
            link.SetIconLocation(target, 0);
            link.SetDescription(desc);
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Save(lnkPath, true);
            Marshal.ReleaseComObject(com);
        }

        public static void DeleteQuiet(string path)
        {
            try
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
                else if (File.Exists(path)) File.Delete(path);
            }
            catch { }
        }

        public static void WriteDefaultConfig()
        {
            string cfgPath = Path.Combine(Paths.DataDir, "config.json");
            if (File.Exists(cfgPath)) return;   // 老用户配置保留
            string json = "{\n"
                + "  \"port\": 8757,\n"
                + "  \"card_width\": 360,\n"
                + "  \"card_seconds\": 6,\n"
                + "  \"max_visible\": 3,\n"
                + "  \"margin\": 14,\n"
                + "  \"gap\": 8,\n"
                + "  \"muted\": false,\n"
                + "  \"show_sender\": true,\n"
                + "  \"http\": true,\n"
                + "  \"screen\": \"primary\",\n"
                + "  \"wechat_hotkey\": \"Ctrl+Alt+W\",\n"
                + "  \"qq_hotkey\": \"Ctrl+Alt+Z\",\n"
                + "  \"wecom_hotkey\": \"Ctrl+O\",\n"
                + "  \"feishu_hotkey\": \"Ctrl+Shift+W\",\n"
                + "  \"dingtalk_hotkey\": \"Ctrl+Alt+Shift+W\",\n"
                + "  \"toast_watch\": true,\n"
                + "  \"dock_on\": true,\n"
                + "  \"dock_size\": 48,\n"
                + "  \"dock_autohide\": false,\n"
                + "  \"dock_auto\": true,\n"
                + "  \"dock_pins\": \"::start\\n::computer\\n::recyclebin\\nC:\\\\Program Files\\\\Tencent\\\\Weixin\\\\Weixin.exe\\nC:\\\\Program Files\\\\Tencent\\\\QQNT\\\\QQ.exe\\nC:\\\\Users\\\\苏建\\\\AppData\\\\Local\\\\JianyingPro\\\\Apps\\\\JianyingPro.exe\"\n"
                + "}\n";
            Directory.CreateDirectory(Paths.DataDir);
            File.WriteAllText(cfgPath, json, new UTF8Encoding(false));
        }
    }

    public class SetupForm : Form
    {
        private Label lbState, lbStatus, lbHead;
        private Panel track, fill;
        private Button btnInstall, btnUninstall, btnClose;
        private CheckBox chkData;
        private Panel scrollPanel;
        private bool busy = false;

        private static readonly Color Accent = Color.FromArgb(47, 123, 246);
        private static readonly Color TxMain = Color.FromArgb(32, 32, 36);
        private static readonly Color TxSub = Color.FromArgb(140, 140, 148);

        public SetupForm()
        {
            Text = "冒泡 Bubble 2.5.16 安装程序";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(500, 520);
            BackColor = Color.White;
            Font = new Font("Microsoft YaHei UI", 9f);
            AutoScaleMode = AutoScaleMode.None;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            PictureBox pic = new PictureBox();
            pic.Bounds = new Rectangle(20, 18, 54, 54);
            pic.SizeMode = PictureBoxSizeMode.Zoom;
            try { pic.Image = Icon.ToBitmap(); } catch { }
            Controls.Add(pic);

            lbHead = new Label();
            lbHead.Text = "冒泡 Bubble";
            lbHead.Font = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold);
            lbHead.ForeColor = TxMain;
            lbHead.Bounds = new Rectangle(88, 31, 380, 28);
            Controls.Add(lbHead);

            Panel line = new Panel();
            line.Bounds = new Rectangle(20, 82, 460, 1);
            line.BackColor = Color.FromArgb(232, 232, 236);
            Controls.Add(line);

            lbState = new Label();
            lbState.Bounds = new Rectangle(20, 94, 460, 38);
            lbState.ForeColor = Color.FromArgb(64, 64, 70);
            Controls.Add(lbState);

            track = new Panel();
            track.Bounds = new Rectangle(20, 140, 460, 6);
            track.BackColor = Color.FromArgb(237, 237, 241);
            Controls.Add(track);

            fill = new Panel();
            fill.Bounds = new Rectangle(20, 140, 0, 6);
            fill.BackColor = Accent;
            Controls.Add(fill);
            fill.BringToFront();

            lbStatus = new Label();
            lbStatus.Bounds = new Rectangle(20, 154, 460, 34);
            lbStatus.ForeColor = TxSub;
            Controls.Add(lbStatus);

            // 本次更新说明：装/卸载窗口里直接写清楚这一版新增了什么
            Label lbUpdTitle = new Label();
            lbUpdTitle.Text = "本次更新 2.5.16";
            lbUpdTitle.Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            lbUpdTitle.ForeColor = TxMain;
            lbUpdTitle.Bounds = new Rectangle(20, 196, 460, 20);
            Controls.Add(lbUpdTitle);

            string[] notes = new string[]
            {
                "· 再修一版「窗口弹出来了但画面卡着、点不动」：Chromium 系客户端被外部显示时仍以为自己在后台，补一次尺寸抖动让它重新绘制、接收输入",
                "· 修掉「从 Dock 点开某些客户端，画面一直卡着、点不动」：这类程序进程里挂着好几个隐藏窗口，Dock 以前拿到的是 1440x646 的空壳，现在按面积挑真正的主窗口",
                "· 百度网盘会在 Dock 上排两个一样的蓝云图标：主程序 BaiduNetdisk.exe 和它自带的 BaiduNetdiskUnite.exe，图标是同一张、分在两个目录，现在合成一个",
                "· 底部「设置」按钮换成银灰圆角底盘 + 白色齿轮的新图标，不再是那颗暗灰色裸齿轮，跟开始、文件夹几个风格统一",
                "· 腾讯手游助手跑游戏时，主程序和游戏窗口是两个 exe、图标却是同一张，Dock 上以前会冒出两个一样的图标，现在合成一个",
                "· 带标题栏的普通最大化窗口不再被当成全屏：以前点还原按钮窗口还是满屏，现在能正常缩回",
                "· Dock 里点 Clash Verge 这类 Tauri 应用，能把收在托盘里的窗口直接调出来（以前只会去点右下角托盘，等不到就放弃）",
                "· 商店应用（计算器、照片、商店这些）终于会出现在 Dock 上了：以前找错了窗口，一个都认不出来",
                "· 商店应用的图标改用包里自带的那张高清图，不再是白方块",
                "· 窗口最小化、收进托盘时图标留在 Dock 上（不再亮白点），只有应用真退出才消失",
                "· Chrome、Edge 这类 Electron 程序收在托盘时，点 Dock 直接就把窗口显示出来，不用再等托盘、也不用重新启动",
                "· 修掉 Dock 上同一个应用出现两个图标（启动器和真正进程不在同一目录的软件）",
                "· 修掉「微信已登录、点 Dock 却弹登录窗」：改成按进程在不在判断，不再重复启动",
                "· 修掉 Dock 毛玻璃里一直糊着「之前那张背景」的问题：切了窗口、换了桌面会跟着重抓",
                "· 安装程序本身修好了：更新说明改成可滚动、自动换行，按钮不再被文字压住",
                "· 最大化或全屏时 Dock 自动收起：窗口铺满整屏、底边不留缝，鼠标贴底边才滑出，挪开再收起",
                "· 修掉最大化时底下露一截：过去被 Dock 顶在半空的窗口，现在会补满整屏",
                "· 修掉资源管理器图标偏小的问题，和其他图标一样大",
                "· Dock 系统项里新增「文件资源管理器」：点一下开窗口，再点收起",
                "· Dock 上新增齿轮图标，点一下直接打开设置页",
                "· 新增「隐藏任务栏」开关（Dock 设置页）：任务栏收起来只留 Dock，取消或退出时自动放回",
                "· 修掉「最大化后缩不回窗口」：铺满时保持最大化状态，点还原仍能回到原来的大小",
                "· 全屏下不给「永久固定显示」的开关，只能贴边唤出；Dock 也不再遮挡窗口（登记成系统应用栏）",
                "· 自动隐藏和全屏时不占桌面空间，退出全屏自动恢复常显",
                "· 上版的跟随任务栏、离底边距离可调、白点判断、回收站清空更稳，都还在"
            };
            Panel scroll = new Panel();
            scroll.Bounds = new Rectangle(16, 218, 468, 190);
            scroll.AutoScroll = true;
            scroll.BackColor = Color.White;
            Controls.Add(scroll);
            scrollPanel = scroll;

            int yy = 2;
            for (int i = 0; i < notes.Length; i++)
            {
                Label ln = new Label();
                ln.AutoSize = true;
                ln.MaximumSize = new Size(428, 0);
                ln.Text = notes[i];
                ln.Font = new Font("Microsoft YaHei UI", 8.5f);
                ln.ForeColor = Color.FromArgb(96, 96, 104);
                ln.Location = new Point(4, yy);
                scroll.Controls.Add(ln);
                yy += ln.PreferredHeight + 5;
            }

            chkData = new CheckBox();
            chkData.Text = "卸载时把配置和历史（config.json、items.json）一起删掉";
            chkData.Bounds = new Rectangle(20, 432, 460, 24);
            chkData.ForeColor = Color.FromArgb(96, 96, 104);
            Controls.Add(chkData);

            btnClose = MakeButton("关闭", 20, 466, false);
            btnClose.Click += delegate { if (!busy) Close(); };
            Controls.Add(btnClose);

            btnUninstall = MakeButton("卸载", 256, 466, false);
            btnUninstall.Click += delegate { StartUninstall(); };
            Controls.Add(btnUninstall);

            btnInstall = MakeButton("安装", 366, 466, true);
            btnInstall.Click += delegate { StartInstall(); };
            Controls.Add(btnInstall);

            CancelButton = btnClose;
            RefreshState();
        }

        private Button MakeButton(string text, int x, int y, bool accent)
        {
            Button b = new Button();
            b.Text = text;
            b.Bounds = new Rectangle(x, y, 94, 34);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 1;
            b.BackColor = accent ? Accent : Color.White;
            b.ForeColor = accent ? Color.White : Color.FromArgb(48, 48, 54);
            b.FlatAppearance.BorderColor = accent ? Accent : Color.FromArgb(210, 210, 218);
            b.Cursor = Cursors.Hand;
            b.UseVisualStyleBackColor = false;
            return b;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (scrollPanel != null) scrollPanel.AutoScrollPosition = new Point(0, 0);
        }
        private void RefreshState()
        {
            if (Paths.Installed)
            {
                lbState.Text = "当前状态：已安装\n程序目录：" + Paths.AppDir;
            }
            else
            {
                lbState.Text = "当前状态：未安装\n将装到：" + Paths.AppDir;
            }
        }

        private void SetProgress(int done, int total)
        {
            int w = (int)((long)track.Width * done / total);
            if (w < 0) w = 0;
            if (w > track.Width) w = track.Width;
            fill.Width = w;
        }

        // 后台线程里跑步骤，UI 用 Invoke 更新
        private void RunSteps(string[] steps, Action<int> body, string doneText)
        {
            busy = true;
            btnInstall.Enabled = false;
            btnUninstall.Enabled = false;
            btnClose.Enabled = false;
            fill.Width = 0;

            Thread t = new Thread(delegate()
            {
                bool ok = true;
                string err = null;
                for (int i = 0; i < steps.Length; i++)
                {
                    int idx = i;
                    this.Invoke((MethodInvoker)delegate
                    {
                        lbStatus.Text = "[" + (idx + 1) + "/" + steps.Length + "] " + steps[idx];
                        SetProgress(idx, steps.Length);
                    });
                    try { body(i); }
                    catch (Exception ex) { ok = false; err = ex.Message; break; }
                    this.Invoke((MethodInvoker)delegate { SetProgress(idx + 1, steps.Length); });
                }
                this.Invoke((MethodInvoker)delegate
                {
                    busy = false;
                    btnInstall.Enabled = true;
                    btnUninstall.Enabled = true;
                    btnClose.Enabled = true;
                    RefreshState();
                    if (!ok)
                    {
                        fill.BackColor = Color.FromArgb(214, 71, 71);
                        lbStatus.Text = "出错了：" + err;
                        btnClose.Text = "关闭";
                    }
                    else
                    {
                        fill.BackColor = Color.FromArgb(52, 168, 96);
                        lbStatus.Text = doneText;
                        btnClose.Text = "完成";
                    }
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        private void StartInstall()
        {
            if (busy) return;
            if (!File.Exists(Path.Combine(Paths.PayloadDir, "冒泡.exe")))
            {
                MessageBox.Show("安装包不完整：这个 exe 旁边缺少 payload\\冒泡.exe。\n请把压缩包整个解压后再运行。", "冒泡", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string[] steps = new string[]
            {
                "停止正在运行的冒泡",
                "复制程序文件",
                "写入默认配置（已有配置会保留）",
                "创建开始菜单和桌面快捷方式",
                "设置开机自启",
                "启动冒泡"
            };

            RunSteps(steps, delegate(int i)
            {
                switch (i)
                {
                    case 0:
                        Ops.KillApp();
                        break;
                    case 1:
                        Directory.CreateDirectory(Paths.AppDir);
                        Directory.CreateDirectory(Path.Combine(Paths.AppDir, "icons"));
                        File.Copy(Path.Combine(Paths.PayloadDir, "冒泡.exe"), Paths.Exe, true);
                        string iconsSrc = Path.Combine(Paths.PayloadDir, "icons");
                        if (Directory.Exists(iconsSrc))
                        {
                            string[] pngs = Directory.GetFiles(iconsSrc, "*.png");
                            for (int k = 0; k < pngs.Length; k++)
                                File.Copy(pngs[k], Path.Combine(Paths.AppDir, "icons", Path.GetFileName(pngs[k])), true);
                        }
                        break;
                    case 2:
                        // 已有配置先留备份，别把用户调好的 Dock 冲掉
                        try {
                            string oldCfg = Path.Combine(Paths.DataDir, "config.json");
                            if (File.Exists(oldCfg)) File.Copy(oldCfg, oldCfg + ".bak", true);
                        } catch { }
                        Ops.WriteDefaultConfig();
                        break;
                    case 3:
                        Directory.CreateDirectory(Path.GetDirectoryName(Paths.StartMenuLnk));
                        Ops.MakeShortcut(Paths.StartMenuLnk, Paths.Exe, Paths.AppDir, "冒泡 Bubble · 微信/企业微信/飞书/钉钉/QQ 消息提醒");
                        Ops.MakeShortcut(Paths.DesktopLnk, Paths.Exe, Paths.AppDir, "冒泡 Bubble");
                        // 清掉旧名字留下的快捷方式
                        Ops.DeleteQuiet(Path.Combine(Path.GetDirectoryName(Paths.StartMenuLnk), "信息提醒.lnk"));
                        Ops.DeleteQuiet(Path.Combine(Path.GetDirectoryName(Paths.DesktopLnk), "信息提醒.lnk"));
                        break;
                    case 4:
                        using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Paths.RunKey, true))
                        {
                            if (k != null)
                            {
                                k.DeleteValue("InfoAlert", false);
                                k.SetValue("冒泡", "\"" + Paths.Exe + "\"", RegistryValueKind.String);
                            }
                        }
                        break;
                    case 5:
                        Ops.DeleteQuiet(Path.Combine(Paths.LocalAppData, "Programs\\InfoAlert"));
                        Process.Start(Paths.Exe);
                        Thread.Sleep(1200);
                        break;
                }
            }, "装完了。托盘里（右下角 ^ 里）会出现「冒泡」图标：\n左键双击看演示卡片，右键「设置…」调宽度和快捷键。");
        }

        private void StartUninstall()
        {
            if (busy) return;
            if (!Paths.Installed && !Directory.Exists(Paths.DataDir))
            {
                MessageBox.Show("没找到已安装的冒泡。", "冒泡", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (MessageBox.Show("确定要卸载冒泡吗？", "冒泡", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                return;

            bool wipeData = chkData.Checked;
            string[] steps = new string[]
            {
                "停止冒泡",
                "移除开机自启和快捷方式",
                "删除程序目录",
                wipeData ? "删除配置和历史" : "保留配置和历史"
            };

            RunSteps(steps, delegate(int i)
            {
                switch (i)
                {
                    case 0:
                        Ops.KillApp();
                        break;
                    case 1:
                        using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Paths.RunKey, true))
                        {
                            if (k != null)
                            {
                                k.DeleteValue("冒泡", false);
                                k.DeleteValue("InfoAlert", false);
                            }
                        }
                        Ops.DeleteQuiet(Paths.StartMenuLnk);
                        Ops.DeleteQuiet(Paths.DesktopLnk);
                        Ops.DeleteQuiet(Path.Combine(Path.GetDirectoryName(Paths.StartMenuLnk), "信息提醒.lnk"));
                        Ops.DeleteQuiet(Path.Combine(Path.GetDirectoryName(Paths.DesktopLnk), "信息提醒.lnk"));
                        break;
                    case 2:
                        Ops.DeleteQuiet(Paths.AppDir);
                        Ops.DeleteQuiet(Path.Combine(Paths.LocalAppData, "Programs\\InfoAlert"));
                        Thread.Sleep(500);
                        break;
                    case 3:
                        if (wipeData) Ops.DeleteQuiet(Paths.DataDir);
                        break;
                }
            }, wipeData
                ? "卸载完成，配置和历史也删掉了。"
                : "卸载完成。配置和历史还留在 " + Paths.DataDir + "，想彻底清掉勾上那个框再点卸载。");
        }
    }

    public static class Program
    {
        [STAThread]
        public static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm());
        }
    }
}
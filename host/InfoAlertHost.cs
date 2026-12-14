// 冒泡 Bubble —— 独立版：右上角 macOS 风格卡片通知
// 作用：捕捉“任务栏闪动”信号，在屏幕右上角画 macOS 风格的通知卡片；
//       可选开启 127.0.0.1:8757 本地状态接口用于调试。
// 编译：csc /target:winexe /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace InfoAlert
{
    // ─────────────────────────── 基础数据 ───────────────────────────
    public class AlertItem
    {
        public string Id;
        public string AppKey;
        public string AppName;
        public string AppColor;
        public string Title;
        public string Body;
        public int Count;
        public long At;
        public string HwndText; // 仅诊断用，不对外

        public string ToJson()
        {
            return "{\"id\":" + Js.Str(Id)
                + ",\"app\":" + Js.Str(AppKey)
                + ",\"app_name\":" + Js.Str(AppName)
                + ",\"color\":" + Js.Str(AppColor)
                + ",\"title\":" + Js.Str(Title)
                + ",\"body\":" + Js.Str(Body)
                + ",\"count\":" + Count
                + ",\"at\":" + At + "}";
        }

        public static AlertItem FromDict(Dictionary<string, object> d)
        {
            AlertItem a = new AlertItem();
            a.Id = Js.Get(d, "id");
            a.AppKey = Js.Get(d, "app");
            a.AppName = Js.Get(d, "app_name");
            a.AppColor = Js.Get(d, "color");
            a.Title = Js.Get(d, "title");
            a.Body = Js.Get(d, "body");
            a.Count = (int)Js.GetNum(d, "count", 1);
            a.At = (long)Js.GetNum(d, "at", 0);
            return a;
        }
    }

    public static class Js
    {
        public static string Str(string s)
        {
            if (s == null) return "\"\"";
            StringBuilder sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ') sb.Append("\\u" + ((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append("\"");
            return sb.ToString();
        }

        public static string Get(Dictionary<string, object> d, string k)
        {
            if (d == null || !d.ContainsKey(k) || d[k] == null) return "";
            return Convert.ToString(d[k], CultureInfo.InvariantCulture);
        }

        public static double GetNum(Dictionary<string, object> d, string k, double def)
        {
            if (d == null || !d.ContainsKey(k) || d[k] == null) return def;
            double v;
            if (double.TryParse(Convert.ToString(d[k], CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out v)) return v;
            return def;
        }

        public static bool GetBool(Dictionary<string, object> d, string k, bool def)
        {
            if (d == null || !d.ContainsKey(k) || d[k] == null) return def;
            object v = d[k];
            if (v is bool) return (bool)v;
            string s = Convert.ToString(v, CultureInfo.InvariantCulture);
            return s == "true" || s == "1" || s == "yes";
        }
    }

    public static class Clock
    {
        public static long Ms { get { return (DateTime.UtcNow.Ticks - 621355968000000000L) / 10000L; } }
    }

    // ─────────────────────────── 配置 ───────────────────────────
    public class Config
    {
        public int Port = 8757;
        public int CardWidth = 360;
        public int CardSeconds = 6;
        public int MaxVisible = 3;
        public int Margin = 14;
        public int Gap = 8;
        public bool Muted = false;
        public bool ShowSender = true;
        public string Screen = "primary"; // primary | cursor
        public bool Http = true;
        public string WechatHotkey = "Ctrl+Alt+W"; // 微信「显示/隐藏窗口」快捷键；留空表示不用快捷键
        public string QqHotkey = "Ctrl+Alt+Z";     // QQ「热键 → 呼出QQ」快捷键；留空表示不用快捷键
        public string WecomHotkey = "Ctrl+O";       // 企业微信默认用 Ctrl+O 打开/隐藏主面板
        public string FeishuHotkey = "Ctrl+Shift+W"; // 飞书默认 Ctrl+Shift+W 唤出主窗口
        public string DingtalkHotkey = "Ctrl+Alt+Shift+W"; // 钉钉默认 Ctrl+Alt+Shift+W（钉钉里要先把「激活窗口」设成这个组合）
        public bool ToastWatch = true;             // 监听 Windows 系统通知（QQ 收在托盘时只有这条路能收到）
        public bool DockOn = true;                 // 底部 Dock 栏：只显示正在运行的那几家 IM
        public int DockSize = 48;                  // Dock 图标边长
        public bool DockAutoHide = false;          // 鼠标移开自动收起
        public bool DockAuto = true;               // 打开的应用自动进 Dock，关掉窗口就消失
        public int DockBottom = 8;                 // Dock 离屏幕底边留多少（px）
        public bool DockHideTaskbar = false;       // 把 Windows 任务栏收起来，只留 Dock
        public List<string> DockPins = new List<string>(); // 用户拖进 Dock 的 exe（顺序即显示顺序）

        public static string Dir
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "冒泡");
                if (!Directory.Exists(d)) Directory.CreateDirectory(d);
                return d;
            }
        }

        public static string ConfigPath { get { return Path.Combine(Dir, "config.json"); } }
        public static string HistoryPath { get { return Path.Combine(Dir, "items.json"); } }
        public static string LogPath { get { return Path.Combine(Dir, "host.log"); } }

        public static Config Load()
        {
            Config c = new Config();
            try
            {
                if (File.Exists(ConfigPath))
                {
                    string text = File.ReadAllText(ConfigPath, Encoding.UTF8);
                    Dictionary<string, object> d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(text);
                    if (d != null)
                    {
                        c.Port = (int)Js.GetNum(d, "port", c.Port);
                        c.CardWidth = (int)Js.GetNum(d, "card_width", c.CardWidth);
                        c.CardSeconds = (int)Js.GetNum(d, "card_seconds", c.CardSeconds);
                        c.MaxVisible = (int)Js.GetNum(d, "max_visible", c.MaxVisible);
                        c.Margin = (int)Js.GetNum(d, "margin", c.Margin);
                        c.Gap = (int)Js.GetNum(d, "gap", c.Gap);
                        c.Muted = Js.GetBool(d, "muted", c.Muted);
                        c.ShowSender = Js.GetBool(d, "show_sender", c.ShowSender);
                        c.Http = Js.GetBool(d, "http", c.Http);
                        c.ToastWatch = Js.GetBool(d, "toast_watch", c.ToastWatch);
                        c.DockOn = Js.GetBool(d, "dock_on", c.DockOn);
                        c.DockSize = (int)Js.GetNum(d, "dock_size", c.DockSize);
                        c.DockAutoHide = Js.GetBool(d, "dock_autohide", c.DockAutoHide);
                        c.DockAuto = Js.GetBool(d, "dock_auto", c.DockAuto);
            c.DockBottom = (int)Js.GetNum(d, "dock_bottom", c.DockBottom);
            c.DockHideTaskbar = Js.GetBool(d, "dock_hide_taskbar", c.DockHideTaskbar);
                        string pins = Js.Get(d, "dock_pins");
                        if (pins != null && pins.Length > 0)
                        {
                            string[] arr = pins.Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                            for (int i = 0; i < arr.Length; i++)
                            {
                                string one = arr[i].Trim();
                                if (one.Length > 0 && !c.DockPins.Contains(one)) c.DockPins.Add(one);
                            }
                        }
                        string scr = Js.Get(d, "screen");
                        if (scr == "cursor") c.Screen = "cursor";
                        string hk = Js.Get(d, "wechat_hotkey");
                        if (hk != null) c.WechatHotkey = hk;
                        string qk = Js.Get(d, "qq_hotkey");
                        if (qk != null) c.QqHotkey = qk;
                        string wk = Js.Get(d, "wecom_hotkey");
                        if (wk != null) c.WecomHotkey = wk;
                        string fk = Js.Get(d, "feishu_hotkey");
                        if (fk != null) c.FeishuHotkey = fk;
                        string dk = Js.Get(d, "dingtalk_hotkey");
                        if (dk != null) c.DingtalkHotkey = dk;
                    }
                    else
                    {
                        c.Save();
                    }
                }
                else
                {
                    c.Save();
                }
            }
            catch (Exception ex)
            {
                Log.Write("配置读取失败，用默认值：" + ex.Message);
            }
            return c;
        }

        public void Save()
        {
            try
            {
                string json = "{\n"
                    + "  \"port\": " + Port + ",\n"
                    + "  \"card_width\": " + CardWidth + ",\n"
                    + "  \"card_seconds\": " + CardSeconds + ",\n"
                    + "  \"max_visible\": " + MaxVisible + ",\n"
                    + "  \"margin\": " + Margin + ",\n"
                    + "  \"gap\": " + Gap + ",\n"
                    + "  \"muted\": " + (Muted ? "true" : "false") + ",\n"
                    + "  \"show_sender\": " + (ShowSender ? "true" : "false") + ",\n"
                    + "  \"http\": " + (Http ? "true" : "false") + ",\n"
                    + "  \"screen\": " + Js.Str(Screen) + ",\n"
                    + "  \"wechat_hotkey\": " + Js.Str(WechatHotkey ?? "") + ",\n"
                    + "  \"qq_hotkey\": " + Js.Str(QqHotkey ?? "") + ",\n"
                    + "  \"wecom_hotkey\": " + Js.Str(WecomHotkey ?? "") + ",\n"
                    + "  \"feishu_hotkey\": " + Js.Str(FeishuHotkey ?? "") + ",\n"
                    + "  \"dingtalk_hotkey\": " + Js.Str(DingtalkHotkey ?? "") + ",\n"
                    + "  \"toast_watch\": " + (ToastWatch ? "true" : "false") + ",\n"
                    + "  \"dock_on\": " + (DockOn ? "true" : "false") + ",\n"
                    + "  \"dock_size\": " + DockSize + ",\n"
                    + "  \"dock_autohide\": " + (DockAutoHide ? "true" : "false") + ",\n"
                    + "  \"dock_auto\": " + (DockAuto ? "true" : "false") + ",\n"
                    + "  \"dock_bottom\": " + DockBottom + ",\n"
                    + "  \"dock_hide_taskbar\": " + (DockHideTaskbar ? "true" : "false") + ",\n"
                    + "  \"dock_pins\": " + Js.Str(string.Join("\n", DockPins.ToArray())) + "\n"
                    + "}\n";
                File.WriteAllText(ConfigPath, json, new UTF8Encoding(false));
            }
            catch (Exception ex) { Log.Write("配置写入失败：" + ex.Message); }
        }
    }

    // ─────────────────────────── 开机启动 ───────────────────────────
    public static class Startup
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "InfoAlert";

        public static bool Enabled
        {
            get
            {
                try { return Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\" + RunKey, ValueName, null) != null; }
                catch { return false; }
            }
        }

        public static void Set(bool on)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    if (on) k.SetValue(ValueName, "\"" + System.Windows.Forms.Application.ExecutablePath + "\" --quiet");
                    else k.DeleteValue(ValueName, false);
                }
            }
            catch (Exception ex) { Log.Write("开机启动设置失败：" + ex.Message); }
        }
    }

    public static class Log
    {
        private static readonly object gate = new object();
        public static void Write(string msg)
        {
            try
            {
                lock (gate)
                {
                    string line = DateTime.Now.ToString("MM-dd HH:mm:ss.fff") + "  " + msg + Environment.NewLine;
                    File.AppendAllText(Config.LogPath, line, new UTF8Encoding(false));
                }
            }
            catch { }
        }
    }

    // ─────────────────────────── 应用登记表 ───────────────────────────
    public class AppMeta
    {
        public string Key;
        public string Name;
        public string Color;
        public string[] Procs;
    }

    public static class Apps
    {
        public static readonly AppMeta[] Known = new AppMeta[]
        {
            Meta("wechat",   "微信",     "#07C160", "Weixin", "WeChat"),
            Meta("wecom",    "企业微信", "#0082EF", "WXWork", "WXWorkApp", "WeWork", "wxwork"),
            Meta("feishu",   "飞书",     "#3370FF", "Feishu", "Lark", "LarkShell"),
            Meta("dingtalk", "钉钉",     "#0089FF", "DingTalk", "Dingtalk", "DingDing"),
            Meta("qq",       "QQ",       "#12B7F5", "QQ", "QQNT")
        };

        private static AppMeta Meta(string key, string name, string color, params string[] procs)
        {
            AppMeta m = new AppMeta();
            m.Key = key; m.Name = name; m.Color = color; m.Procs = procs;
            return m;
        }

        // 按 Windows 通知里的应用名/AUMID 反查是哪家应用
        public static AppMeta FindByToast(string appName, string aumid)
        {
            string s = ((appName ?? "") + " " + (aumid ?? "")).ToLowerInvariant();
            if (s.Trim().Length == 0) return null;
            if (s.Contains("qq")) return Find("QQ");
            // 顺序要紧：「企业微信」里也含「微信」两个字，先认企业微信
            if (s.Contains("wxwork") || s.Contains("wework") || s.Contains("wecom") || s.Contains("企业微信")) return Find("WXWork");
            if (s.Contains("feishu") || s.Contains("lark") || s.Contains("飞书")) return Find("Feishu");
            if (s.Contains("dingtalk") || s.Contains("dingding") || s.Contains("钉钉")) return Find("DingTalk");
            if (s.Contains("wechat") || s.Contains("weixin") || s.Contains("微信")) return Find("Weixin");
            return null;
        }

        public static AppMeta Find(string procName)
        {
            if (string.IsNullOrEmpty(procName)) return null;
            for (int i = 0; i < Known.Length; i++)
            {
                for (int j = 0; j < Known[i].Procs.Length; j++)
                {
                    if (string.Equals(Known[i].Procs[j], procName, StringComparison.OrdinalIgnoreCase)) return Known[i];
                }
            }
            return null;
        }

        public static AppMeta ByKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            for (int i = 0; i < Known.Length; i++)
                if (string.Equals(Known[i].Key, key, StringComparison.OrdinalIgnoreCase)) return Known[i];
            return null;
        }
    }

    // ─────────────────────────── Win32 ───────────────────────────
    public static class Native
    {
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool RegisterShellHookWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern int GetWindowTextLength(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern void DragAcceptFiles(IntPtr hWnd, bool accept);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern uint DragQueryFile(IntPtr hDrop, uint index, IntPtr buf, uint cch);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern uint DragQueryFile(IntPtr hDrop, uint index, StringBuilder buf, uint cch);
        [DllImport("shell32.dll")] public static extern void DragFinish(IntPtr hDrop);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        // 回收站空不空（决定用哪张图标）
        [StructLayout(LayoutKind.Sequential)]
        public struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHQueryRecycleBin(string pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

        // 清空回收站；SHERB_ 那几个标志位决定要不要确认框 / 进度条 / 声音
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHEmptyRecycleBin(IntPtr hwnd, string pszRootPath, uint dwFlags);

        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
        // 关键：异步版不做跨进程同步等待，避免和别的程序互相等消息把界面线程锁死
        [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr hWnd, int cmd);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern void SwitchToThisWindow(IntPtr hWnd, bool altTab);
        [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr hWnd, IntPtr pid);
        [DllImport("user32.dll")] public static extern int GetCurrentThreadId();
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(int idAttach, int idAttachTo, bool attach);
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] public static extern bool FlashWindowEx(ref FLASHWINFO info);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr child, string cls, string title);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rc);
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc cb, IntPtr lParam);

        public static string Title(IntPtr h)
        {
            try
            {
                int n = GetWindowTextLength(h);
                if (n <= 0) return "";
                StringBuilder sb = new StringBuilder(n + 2);
                GetWindowText(h, sb, sb.Capacity);
                return sb.ToString();
            }
            catch { return ""; }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct FLASHWINFO
        {
            public uint cbSize;
            public IntPtr hwnd;
            public uint dwFlags;
            public uint uCount;
            public uint dwTimeout;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public uint type;
            public INPUTUNION u;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct INPUTUNION
        {
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        // 任务栏按钮闪一下（0x2 = FLASHW_TRAY）
        public static bool FlashWindowEx(IntPtr hwnd)
        {
            FLASHWINFO fi = new FLASHWINFO();
            fi.cbSize = (uint)Marshal.SizeOf(typeof(FLASHWINFO));
            fi.hwnd = hwnd;
            fi.dwFlags = 0x2 | 0xC; // FLASHW_TRAY | FLASHW_TIMERNOFG
            fi.uCount = 3;
            return FlashWindowEx(ref fi);
        }
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
        [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO info);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int w, int h);
        [DllImport("gdi32.dll")] public static extern bool BitBlt(IntPtr hdcDst, int x, int y, int w, int h, IntPtr hdcSrc, int sx, int sy, int rop);
        public const int SRCCOPY = 0x00CC0020;
        [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst,
            ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int X, int Y, int cx, int cy, uint flags);
        [DllImport("dwmapi.dll")] public static extern int DwmFlush();
        public const int GWL_EXSTYLE = -20;
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int index);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr hWnd, int index, int newStyle);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int maxCount);

        public static string ClassName(IntPtr h)
        {
            try
            {
                StringBuilder sb = new StringBuilder(256);
                int n = GetClassName(h, sb, sb.Capacity);
                return n > 0 ? sb.ToString() : "";
            }
            catch { return ""; }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X; public int Y; public POINT(int x, int y) { X = x; Y = y; } }

        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE { public int cx; public int cy; public SIZE(int x, int y) { cx = x; cy = y; } }

        [StructLayout(LayoutKind.Sequential)]
        public struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        // 系统应用栏（AppBar）：把自己占的那一条从桌面工作区里扣掉，
        // 窗口最大化时就会自动避开，不会被 Dock 盖住
        [StructLayout(LayoutKind.Sequential)]
        public struct APPBARDATA
        {
            public int cbSize;
            public IntPtr hWnd;
            public uint uCallbackMessage;
            public uint uEdge;
            public RECT rc;
            public IntPtr lParam;
        }
        [DllImport("shell32.dll")]
        public static extern IntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);
        public const uint ABM_NEW = 0;
        public const uint ABM_REMOVE = 1;
        public const uint ABM_QUERYPOS = 2;
        public const uint ABM_SETPOS = 3;
        public const uint ABE_BOTTOM = 3;

        // 按标题找一个资源管理器窗口（此电脑 / 回收站）。不看前台：点 Dock 的瞬间前台会被 Dock 自己抢走
        public static IntPtr FindExplorerWindow(string keyword)
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!IsWindowVisible(h)) return true;
                StringBuilder cn = new StringBuilder(256);
                GetClassName(h, cn, 256);
                if (cn.ToString() != "CabinetWClass") return true;
                StringBuilder tt = new StringBuilder(256);
                GetWindowText(h, tt, 256);
                if (tt.ToString().IndexOf(keyword, StringComparison.Ordinal) < 0) return true;
                found = h;
                return false;
            }, IntPtr.Zero);
            return found;
        }

        // 开始菜单是不是正开着。光看类名不够：TextInputHost、设置这些也是 Windows.UI.Core.CoreWindow，
        // 必须核进程名，只有 StartMenuExperienceHost 的那扇才是开始菜单
        public static bool StartMenuOpen()
        {
            bool found = false;
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!IsWindowVisible(h)) return true;
                StringBuilder sb = new StringBuilder(256);
                GetClassName(h, sb, 256);
                if (sb.ToString() != "Windows.UI.Core.CoreWindow") return true;
                RECT rc;
                if (!GetWindowRect(h, out rc)) return true;
                if (rc.Right - rc.Left < 260 || rc.Bottom - rc.Top < 260) return true;
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                if (pid == 0) return true;
                string pn = "";
                try { pn = Process.GetProcessById((int)pid).ProcessName; } catch { return true; }
                if (!string.Equals(pn, "StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase)) return true;
                found = true;
                return false;
            }, IntPtr.Zero);
            return found;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public int dwFlags;
        }

        public const int WS_EX_LAYERED = 0x00080000;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int ULW_ALPHA = 0x00000002;
        public const byte AC_SRC_OVER = 0x00;
        public const byte AC_SRC_ALPHA = 0x01;
        public const uint GA_ROOT = 2;
    }

    // ─────────────────────────── 声音 / 主题 ───────────────────────────
    public static class Theme
    {
        public static bool Light
        {
            get
            {
                try
                {
                    object v = Microsoft.Win32.Registry.GetValue(
                        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                        "AppsUseLightTheme", 0);
                    return Convert.ToInt32(v) == 1;
                }
                catch { return false; }
            }
        }
    }

    // ─────────────────────── 系统特殊项的大图标 ───────────────────────
    // IShellItemImageFactory 一条接口就能拿到 256 的图标（SHGetFileInfo 只给 32，放大会糊）
    [StructLayout(LayoutKind.Sequential)]
    public struct SIZEL { public int cx, cy; }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItemImageFactory { void GetImage(SIZEL size, uint flags, out IntPtr phbm); }

    public static class ShellBigIcon
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public short bmPlanes, bmBitsPixel; public IntPtr bmBits; }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFO { public BITMAPINFOHEADER bmiHeader; public int c0, c1, c2; }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern void SHCreateItemFromParsingName(string path, IntPtr pbc,
            [MarshalAs(UnmanagedType.LPStruct)] Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);

        [DllImport("gdi32.dll")] private static extern int GetObject(IntPtr h, int c, ref BITMAP b);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr h);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr h);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr hdc, IntPtr hbm, uint start, uint lines, byte[] bits, ref BITMAPINFO bmi, uint usage);

        // px 给 256；拿不到就返回 null，调用方退回文字图标
        public static Bitmap Get(string shellPath, int px)
        {
            object o;
            SHCreateItemFromParsingName(shellPath, IntPtr.Zero,
                new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), out o);
            IShellItemImageFactory f = (IShellItemImageFactory)o;
            IntPtr hbm;
            SIZEL s = new SIZEL();
            s.cx = px; s.cy = px;
            f.GetImage(s, 0x4 | 0x1, out hbm);   // ICONONLY | BIGGERSIZEOK
            if (hbm == IntPtr.Zero) return null;
            try
            {
                BITMAP bm = new BITMAP();
                GetObject(hbm, Marshal.SizeOf(typeof(BITMAP)), ref bm);
                if (bm.bmWidth <= 0 || bm.bmHeight <= 0) return null;

                BITMAPINFO bmi = new BITMAPINFO();
                bmi.bmiHeader.biSize = Marshal.SizeOf(typeof(BITMAPINFOHEADER));
                bmi.bmiHeader.biWidth = bm.bmWidth;
                bmi.bmiHeader.biHeight = -bm.bmHeight;   // 负数 = 自上而下
                bmi.bmiHeader.biPlanes = 1;
                bmi.bmiHeader.biBitCount = 32;

                byte[] buf = new byte[bm.bmWidth * bm.bmHeight * 4];
                IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
                GetDIBits(dc, hbm, 0, (uint)bm.bmHeight, buf, ref bmi, 0);
                DeleteDC(dc);

                Bitmap outp = new Bitmap(bm.bmWidth, bm.bmHeight, PixelFormat.Format32bppArgb);
                BitmapData bd = outp.LockBits(new Rectangle(0, 0, bm.bmWidth, bm.bmHeight),
                    ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                Marshal.Copy(buf, 0, bd.Scan0, buf.Length);
                outp.UnlockBits(bd);
                return outp;
            }
            finally { DeleteObject(hbm); }
        }
    }

    // ─────────────────────────── 应用图标 ───────────────────────────
    // 优先用程序目录 icons\<appkey>.png 的自定义图标，没有再从 exe 里提取
    public static class AppIcons
    {
        private static readonly Dictionary<string, Image> cache = new Dictionary<string, Image>();

        public static string Dir
        {
            get
            {
                string baseDir = Path.GetDirectoryName(System.Windows.Forms.Application.ExecutablePath);
                return Path.Combine(baseDir ?? ".", "icons");
            }
        }

        public static Image Get(string appKey, string exe, int size, int radius)
        {
            string key = (appKey ?? "") + "|" + (exe ?? "") + "|" + size + "|" + radius;
            if (cache.ContainsKey(key)) return cache[key];

            // 系统项（开始 / 此电脑 / 回收站）不挂 exe，图标自己出
            if (!string.IsNullOrEmpty(appKey) && appKey.StartsWith("sp:", StringComparison.Ordinal))
            {
                Image sp = null;
                try
                {
                    if (appKey == "sp:start") sp = Prep(StartGlyph(size * 2), size, radius);
                    else if (appKey == "sp:settings") sp = Prep(GearGlyph(size * 2), size, radius);
                    else if (appKey == "sp:explorer") sp = Prep(ExplorerGlyph(size * 2), size, radius);
                    else
                    {
                        string shellPath = appKey.StartsWith("sp:computer", StringComparison.Ordinal)
                            ? "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}"   // 此电脑
                            : "::{645FF040-5081-101B-9F08-00AA002F954E}";  // 回收站（空/满跟着系统走）
                        Bitmap b = ShellBigIcon.Get(shellPath, 256);
                        if (b != null) { sp = PrepSpecial(b, size); }
                    }
                }
                catch { sp = null; }
                cache[key] = sp;
                return sp;
            }

            Image img = null;
            try
            {
                if (!string.IsNullOrEmpty(appKey))
                {
                    string custom = Path.Combine(Dir, appKey + ".png");
                    if (File.Exists(custom))
                    {
                        using (FileStream fs = new FileStream(custom, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        using (Image raw = Image.FromStream(fs))
                            img = new Bitmap(raw);
                    }
                }
            }
            catch { img = null; }

            if (img == null)
            {
                try
                {
                    if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
                        img = LoadHighResIcon(exe);
                }
                catch { }
            }

            // 缩放到卡片上的实际像素，并按圆角做抗锯齿遮罩；卡片绘制时 1:1 贴图，不再二次缩放
            if (img != null)
            {
                try { img = Prep(img, size, radius); }
                catch { }
            }

            cache[key] = img;
            return img;
        }

        // Dock 在 2 倍画布上画，48px 的图标实际要 96px 源图。
        // 以前用 Icon.ExtractAssociatedIcon 只能拿到 32px，放大三四倍必然发糊；
        // 这里直接从 exe 的图标资源里抠最大的一张（新版程序普遍带 256px）。
        private static Bitmap LoadHighResIcon(string exe)
        {
            // 商店应用（计算器、照片、商店这些）的 exe 里根本没有图标资源，
            // PrivateExtractIcons 会返回 0，最后退到 .NET 的 32px 通用图标，画出来就是个白方块。
            // 真正的图在包目录的 Assets 里，AppxManifest.xml 的 Square44x44Logo 指向它。
            try
            {
                Bitmap appx = AppxLogo(exe);
                if (appx != null) return appx;
            }
            catch { }

            IntPtr[] hs = new IntPtr[1];
            IntPtr[] ids = new IntPtr[1];
            uint n = 0;
            try { n = PrivateExtractIcons(exe, 0, 256, 256, hs, ids, 1, 0); }
            catch { n = 0; }
            if (n > 0 && hs[0] != IntPtr.Zero)
            {
                try
                {
                    using (Icon ico = Icon.FromHandle(hs[0]))
                    {
                        Bitmap b = ico.ToBitmap();
                        if (b != null && b.Width >= 48) return b;
                        if (b != null) b.Dispose();
                    }
                }
                catch { }
                finally { try { DestroyIcon(hs[0]); } catch { } }
            }

            // 退路：exe 里没有像样的图标资源时，还是用 .NET 自带的那张（32px）
            try
            {
                Icon fb = Icon.ExtractAssociatedIcon(exe);
                return fb == null ? null : fb.ToBitmap();
            }
            catch { return null; }
        }

        // 从 UWP 包目录里取应用自己的 logo（最清晰的那张变体）
        private static Bitmap AppxLogo(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return null;
            if (exe.IndexOf("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase) < 0) return null;
            string root = Path.GetDirectoryName(exe);
            for (int up = 0; up < 4 && !string.IsNullOrEmpty(root); up++)
            {
                string mf = Path.Combine(root, "AppxManifest.xml");
                if (!File.Exists(mf)) { root = Path.GetDirectoryName(root); continue; }
                string xml = File.ReadAllText(mf);
                System.Text.RegularExpressions.Match m =
                    System.Text.RegularExpressions.Regex.Match(xml, "Square44x44Logo=\"([^\"]+)\"");
                if (!m.Success) m = System.Text.RegularExpressions.Regex.Match(xml, "<Logo>([^<]+)</Logo>");
                if (!m.Success) return null;
                string rel = m.Groups[1].Value.Trim();
                rel = rel.Replace("ms-appx:///", "").Replace("ms-appx://", "").Replace('/', '\\');
                string full = Path.Combine(root, rel);
                string folder = Path.GetDirectoryName(full);
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return null;
                string stem = Path.GetFileNameWithoutExtension(full).ToLowerInvariant();
                string best = null;
                int bestScore = -1;
                try
                {
                    string[] cands = Directory.GetFiles(folder, "*.png");
                    for (int i = 0; i < cands.Length; i++)
                    {
                        string n = Path.GetFileNameWithoutExtension(cands[i]).ToLowerInvariant();
                        int score = -1;
                        if (n == stem) score = 1;                       // 无后缀，最保险
                        else if (n.StartsWith(stem + "."))
                        {
                            score = 0;
                            int ti = n.IndexOf("targetsize-");
                            if (ti >= 0) { int v; if (int.TryParse(n.Substring(ti + 11), out v)) score = 200 + v; }
                            else
                            {
                                int si = n.IndexOf("scale-");
                                if (si >= 0) { int v; if (int.TryParse(n.Substring(si + 6), out v)) score = v; }
                            }
                        }
                        if (score > bestScore) { bestScore = score; best = cands[i]; }
                    }
                }
                catch { }
                if (best == null) return null;
                try
                {
                    byte[] bytes = File.ReadAllBytes(best);
                    using (MemoryStream ms = new MemoryStream(bytes))
                    using (Image im = Image.FromStream(ms))
                        return new Bitmap(im);
                }
                catch { return null; }
            }
            return null;
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] hIcon, IntPtr[] pIconId, uint nIcons, uint flags);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);

        // 系统图标自带大片留白（此电脑、回收站），直接放进格子会比别家小一圈：
        // 先裁掉四周透明边，再按 94% 居中缩放；这类「物体图标」不切圆角，切了会削掉机身
        private static Bitmap PrepSpecial(Bitmap src, int size)
        {
            Bitmap trimmed = src;
            try { trimmed = TrimTransparent(src); }
            catch { trimmed = src; }

            Bitmap outp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(outp))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                int pad = (int)Math.Round(size * 0.03);
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(trimmed, new Rectangle(pad, pad, size - pad * 2, size - pad * 2),
                        0, 0, trimmed.Width, trimmed.Height, GraphicsUnit.Pixel, ia);
                }
            }
            if (trimmed != null && !object.ReferenceEquals(trimmed, src)) trimmed.Dispose();
            return outp;
        }

        // 裁掉四周透明像素，再补成正方形（保持长宽比、居中）
        private static Bitmap TrimTransparent(Bitmap src)
        {
            int w = src.Width, h = src.Height;
            BitmapData bd = src.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            int stride = bd.Stride;
            byte[] buf = new byte[stride * h];
            Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
            src.UnlockBits(bd);

            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                for (int x = 0; x < w; x++)
                {
                    if (buf[row + x * 4 + 3] > 10)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }
            if (maxX < 0 || maxY < 0) return src;

            Rectangle crop = Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);
            int side = Math.Max(crop.Width, crop.Height);
            Bitmap outp = new Bitmap(side, side, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(outp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, new Rectangle((side - crop.Width) / 2, (side - crop.Height) / 2, crop.Width, crop.Height),
                    crop.X, crop.Y, crop.Width, crop.Height, GraphicsUnit.Pixel);
            }
            return outp;
        }

        // 开始键的图标：Windows 那四个蓝方块，自己画比找位图干净
        private static Bitmap StartGlyph(int size)
        {
            Bitmap b = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float pad = size * 0.14f;
                float cell = (size - pad * 3f) / 2f;
                float rad = cell * 0.18f;
                using (SolidBrush br = new SolidBrush(Color.FromArgb(255, 0, 120, 212)))
                {
                    for (int i = 0; i < 4; i++)
                    {
                        float x = pad + (i % 2) * (cell + pad);
                        float y = pad + (i / 2) * (cell + pad);
                        using (GraphicsPath gp = RoundF(x, y, cell, cell, rad)) g.FillPath(br, gp);
                    }
                }
            }
            return b;
        }

        // 文件资源管理器：黄色文件夹（explorer.exe 抠不出图标，自己画一个）
        private static Bitmap ExplorerGlyph(int size)
        {
            Bitmap b = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float x = size * 0.045f;
                float w = size * 0.91f;
                float y = size * 0.225f;
                float h = size * 0.575f;
                // 后面的标签页
                using (GraphicsPath tab = RoundF(x, y - size * 0.11f, w * 0.46f, size * 0.22f, size * 0.055f))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(255, 214, 168, 66)))
                    g.FillPath(tb, tab);
                // 文件夹主体
                using (GraphicsPath body = RoundF(x, y, w, h, size * 0.075f))
                using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(x, y, w, h),
                    Color.FromArgb(255, 250, 200, 92), Color.FromArgb(255, 233, 168, 48), LinearGradientMode.Vertical))
                    g.FillPath(bg, body);
                // 前唇（亮一点，做出分层感）
                using (GraphicsPath lip = RoundF(x, y + h * 0.34f, w, h * 0.66f, size * 0.06f))
                using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(x, y + h * 0.34f, w, h * 0.66f),
                    Color.FromArgb(255, 255, 219, 128), Color.FromArgb(255, 244, 182, 60), LinearGradientMode.Vertical))
                    g.FillPath(lb, lip);
            }
            return b;
        }

        // 设置齿轮：8 个齿 + 圆环 + 中心孔，自己画，不依赖系统图标
// 设置齿轮：银灰圆角底 + 白色齿轮，跟开始/文件夹那几个系统项一个风格
        private static Bitmap GearGlyph(int size)
        {
            Bitmap b = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                float pad = size * 0.012f;
                RectangleF face = new RectangleF(pad, pad, size - pad * 2f, size - pad * 2f);
                float rad = size * 0.225f;

                // 底色：上浅下深的银灰，跟 macOS 设置那种金属感接近
                using (GraphicsPath bgp = RoundF(face.X, face.Y, face.Width, face.Height, rad))
                using (LinearGradientBrush bg = new LinearGradientBrush(face,
                    Color.FromArgb(255, 170, 178, 191), Color.FromArgb(255, 108, 116, 132), LinearGradientMode.Vertical))
                    g.FillPath(bg, bgp);

                // 上半部一层白色高光，做出玻璃面
                RectangleF glass = new RectangleF(face.X, face.Y, face.Width, face.Height * 0.55f);
                using (GraphicsPath gp = RoundF(glass.X, glass.Y, glass.Width, glass.Height, rad))
                using (LinearGradientBrush hl = new LinearGradientBrush(glass,
                    Color.FromArgb(72, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
                    g.FillPath(hl, gp);

                // 齿轮：根圆多边形 + 正八齿，中心开孔（Alternate 填充自动扣掉圆心）
                float cx = size / 2f, cy = size / 2f;
                float rRoot = size * 0.238f;
                float rOut = size * 0.338f;
                float rHole = size * 0.093f;
                int teeth = 8;
                double step = Math.PI * 2 / teeth;
                PointF[] pts = new PointF[teeth * 4];
                for (int i = 0; i < teeth; i++)
                {
                    double a = step * i;
                    pts[i * 4 + 0] = new PointF((float)(cx + Math.Cos(a - step * 0.50) * rRoot), (float)(cy + Math.Sin(a - step * 0.50) * rRoot));
                    pts[i * 4 + 1] = new PointF((float)(cx + Math.Cos(a - step * 0.155) * rOut), (float)(cy + Math.Sin(a - step * 0.155) * rOut));
                    pts[i * 4 + 2] = new PointF((float)(cx + Math.Cos(a + step * 0.155) * rOut), (float)(cy + Math.Sin(a + step * 0.155) * rOut));
                    pts[i * 4 + 3] = new PointF((float)(cx + Math.Cos(a + step * 0.50) * rRoot), (float)(cy + Math.Sin(a + step * 0.50) * rRoot));
                }
                using (GraphicsPath gear = new GraphicsPath())
                {
                    gear.FillMode = FillMode.Alternate;
                    gear.AddPolygon(pts);
                    gear.AddEllipse(cx - rHole, cy - rHole, rHole * 2f, rHole * 2f);
                    // 落一点柔和阴影，齿轮不至于贴死在底上
                    using (GraphicsPath sh = (GraphicsPath)gear.Clone())
                    using (Matrix m = new Matrix())
                    {
                        m.Translate(0, size * 0.012f);
                        sh.Transform(m);
                        using (SolidBrush sb = new SolidBrush(Color.FromArgb(58, 96, 106, 124)))
                            g.FillPath(sb, sh);
                    }
                    using (SolidBrush gb = new SolidBrush(Color.FromArgb(255, 252, 253, 255)))
                        g.FillPath(gb, gear);
                }

                // 外沿压一圈很淡的描边，避免在浅色壁纸上边角糊掉
                using (GraphicsPath ep = RoundF(face.X + 0.5f, face.Y + 0.5f, face.Width - 1f, face.Height - 1f, rad))
                using (Pen p = new Pen(Color.FromArgb(38, 72, 82, 100), Math.Max(1f, size * 0.008f)))
                    g.DrawPath(p, ep);
            }
            return b;
        }

        private static GraphicsPath RoundF(float x, float y, float w, float h, float r)
        {
            GraphicsPath p = new GraphicsPath();
            float d = r * 2f;
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // 分级缩小（每次减半）避免一次性大幅缩放产生锯齿，最后用逐像素解析圆角做 alpha 遮罩
        private static Bitmap Prep(Image src, int size, int radius)
        {
            Bitmap cur = new Bitmap(src);
            while (cur.Width / 2 >= size && cur.Height / 2 >= size)
            {
                int w2 = Math.Max(size, cur.Width / 2);
                int h2 = Math.Max(size, cur.Height / 2);
                Bitmap half = new Bitmap(w2, h2, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(half))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    using (ImageAttributes ia = new ImageAttributes())
                    {
                        ia.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(cur, new Rectangle(0, 0, w2, h2), 0, 0, cur.Width, cur.Height, GraphicsUnit.Pixel, ia);
                    }
                }
                cur.Dispose();
                cur = half;
            }

            Bitmap outp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(outp))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(cur, new Rectangle(0, 0, size, size), 0, 0, cur.Width, cur.Height, GraphicsUnit.Pixel, ia);
                }
            }
            cur.Dispose();

            ApplyRoundMask(outp, radius);
            return outp;
        }

        // 4×4 超采样算圆角覆盖率，边缘过渡平滑，不存在 Region 裁剪那种台阶
        private static void ApplyRoundMask(Bitmap bmp, double radius)
        {
            int w = bmp.Width, h = bmp.Height;
            Rectangle rect = new Rectangle(0, 0, w, h);
            BitmapData bd = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            try
            {
                int stride = bd.Stride;
                byte[] buf = new byte[stride * h];
                Marshal.Copy(bd.Scan0, buf, 0, buf.Length);

                const int SS = 4;
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int inside = 0;
                        for (int sy = 0; sy < SS; sy++)
                        {
                            double py = y + (sy + 0.5) / SS;
                            for (int sx = 0; sx < SS; sx++)
                            {
                                double px = x + (sx + 0.5) / SS;
                                if (InsideRound(px, py, w, h, radius)) inside++;
                            }
                        }
                        if (inside == SS * SS) continue;

                        double cov = inside / (double)(SS * SS);
                        int o = y * stride + x * 4;
                        buf[o] = (byte)(buf[o] * cov);
                        buf[o + 1] = (byte)(buf[o + 1] * cov);
                        buf[o + 2] = (byte)(buf[o + 2] * cov);
                        buf[o + 3] = (byte)(buf[o + 3] * cov);
                    }
                }

                Marshal.Copy(buf, 0, bd.Scan0, buf.Length);
            }
            finally { bmp.UnlockBits(bd); }
        }

        private static bool InsideRound(double px, double py, int w, int h, double r)
        {
            double cx = Math.Min(Math.Max(px, r), w - r);
            double cy = Math.Min(Math.Max(py, r), h - r);
            double dx = px - cx, dy = py - cy;
            return dx * dx + dy * dy <= r * r;
        }
    }

    // ─────────────────────────── 毛玻璃底 ───────────────────────────
    // 在一张卡都没显示的时候抓一次屏幕右上角那一列，重度模糊缓存起来，各卡片按自己位置裁剪
    public static class Frost
    {
        private static Bitmap screen;
        private static long at;

        public static bool Ready { get { return screen != null; } }
        public static long At { get { return at; } }

        public static void Reset()
        {
            if (screen != null) { screen.Dispose(); screen = null; }
            at = 0;
        }

        public static void Refresh(int x, int top, int w, int h)
        {
            IntPtr screenDc = IntPtr.Zero, memDc = IntPtr.Zero, hBmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                screenDc = Native.GetDC(IntPtr.Zero);
                memDc = Native.CreateCompatibleDC(screenDc);
                hBmp = Native.CreateCompatibleBitmap(screenDc, w, h);
                old = Native.SelectObject(memDc, hBmp);
                if (!Native.BitBlt(memDc, 0, 0, w, h, screenDc, x, top, Native.SRCCOPY)) return;

                using (Bitmap raw = Image.FromHbitmap(hBmp))
                {
                    int sw = Math.Max(4, w / 8), sh = Math.Max(4, h / 8);
                    using (Bitmap small = new Bitmap(sw, sh, PixelFormat.Format32bppPArgb))
                    using (Bitmap blur = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
                    {
                        using (Graphics g = Graphics.FromImage(small))
                        {
                            g.CompositingMode = CompositingMode.SourceCopy;
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(raw, new Rectangle(0, 0, sw, sh));
                        }
                        using (Graphics g = Graphics.FromImage(blur))
                        {
                            g.CompositingMode = CompositingMode.SourceCopy;
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(small, new Rectangle(0, 0, w, h));
                        }
                        Reset();
                        screen = blur.Clone(new Rectangle(0, 0, w, h), PixelFormat.Format32bppPArgb);
                        at = Clock.Ms;
                    }
                }
            }
            catch { }
            finally
            {
                if (old != IntPtr.Zero) Native.SelectObject(memDc, old);
                if (hBmp != IntPtr.Zero) Native.DeleteObject(hBmp);
                if (memDc != IntPtr.Zero) Native.DeleteDC(memDc);
                if (screenDc != IntPtr.Zero) Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        public static Bitmap Slice(int offsetY, int w, int h)
        {
            try
            {
                if (screen == null) return null;
                int y = Math.Max(0, Math.Min(screen.Height - h, offsetY));
                if (y < 0) y = 0;
                return screen.Clone(new Rectangle(0, y, Math.Min(w, screen.Width), h), PixelFormat.Format32bppPArgb);
            }
            catch { return null; }
        }
    }

    // ─────────────────────────── 卡片窗体 ───────────────────────────
    public class ToastForm : Form
    {
        private AlertItem item;
        private Bitmap canvas;
        private bool closing;
        private readonly int pad = 22;
        private int cardW, cardH;
        private float alpha;
        private long closingSince;
        private bool hover;
        private long shownAt;
        private long hoveredAt;
        private int curX, targetX, curY, targetY;
        private double animT;
        private bool animIn;
        private Timer tick;
        private IntPtr targetHwnd;
        private string exePath;
        private Image icon;
        private Bitmap frost;

        private Font fApp, fTitle, fBody, fTime, fClose;

        public ToastForm(AlertItem it, Config cfg, IntPtr hwnd, string exe, int index)
        {
            item = it;
            targetHwnd = hwnd;
            exePath = exe;
            cardW = cfg.CardWidth;
            cardH = 86;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.Black;
            Bounds = new Rectangle(0, 0, cardW + pad * 2, cardH + pad * 2);

            fApp = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
            fTitle = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
            fBody = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Regular);
            fTime = new Font("Microsoft YaHei UI", 8.6f, FontStyle.Regular);
            fClose = new Font("Segoe UI", 10.5f, FontStyle.Regular);

            try { icon = AppIcons.Get(item.AppKey, exe, 80, 18); }
            catch { }

            Native.RECT work = Screens.WorkArea(cfg.Screen);
            targetX = work.Right - cfg.Margin - cardW - pad;
            targetY = cfg.Margin + index * (cardH + cfg.Gap);
            curX = work.Right + 8;
            curY = targetY;
            alpha = 0f;
            animIn = true;
            shownAt = Clock.Ms;

            SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
            CreateHandle();
            int ex = Native.GetWindowLong(Handle, Native.GWL_EXSTYLE);
            Native.SetWindowLong(Handle, Native.GWL_EXSTYLE, ex | Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);

            tick = new Timer();
            tick.Interval = 16;
            tick.Tick += new EventHandler(Tick);
            tick.Start();

            // 整套卡片共用一张「没有卡片时」的桌面模糊底，避免后弹的卡把自己前面那张也糊进去
            if (ToastManager.OpenCount == 0 || !Frost.Ready)
                Frost.Refresh(targetX - pad, 0, Width, 3 * (cardH + cfg.Gap) + pad * 2 + 40);
            if (frost != null) frost.Dispose();
            frost = Frost.Slice(targetY - pad, Width, Height);
            Render();
            ApplyWindow();
        }

        public long ShownAt { get { return shownAt; } }
        public string AppKey { get { return item.AppKey; } }
        public bool IsClosing { get { return closing; } }

        public void MoveTo(int index, Config cfg)
        {
            targetY = cfg.Margin + index * (cardH + cfg.Gap);
        }

        private void Tick(object sender, EventArgs e)
        {
          try
          {
            long now = Clock.Ms;
            bool dirty = false;

            if (animIn)
            {
                animT += 16.0 / 260.0;
                if (animT >= 1) { animT = 1; animIn = false; }
                double k = 1 - Math.Pow(1 - animT, 3);
                curX = (int)((1 - k) * (Screens.WorkArea(ConfigForAnim.Screen).Right + 8) + k * targetX);
                alpha = (float)Math.Min(1, k * 1.15);
                dirty = true;
            }
            else if (closing)
            {
                // 兜底：关闭动画卡住超过 1.2 秒就直接关窗，绝不留下点不掉的残影
                if (now - closingSince > 1200) { tick.Stop(); Close(); return; }
                animT += 16.0 / 190.0;
                if (animT >= 1) { tick.Stop(); Close(); return; }
                double k = animT;
                curX = (int)(targetX + k * 46);
                alpha = (float)Math.Max(0, 1 - k * 1.25);
                dirty = true;
            }
            else
            {
                if (curY != targetY)
                {
                    int d = targetY - curY;
                    curY += (int)(d * 0.35);
                    if (Math.Abs(d) <= 1) curY = targetY;
                    dirty = true;
                }
                if (!hover && now - shownAt > ConfigForAnim.CardSeconds * 1000L)
                {
                    StartClose();
                    return;
                }
            }

            if (dirty) ApplyWindow();
          }
          catch (Exception ex) { Log.Write("卡片动画异常：" + ex.Message); try { CloseNow(); } catch { } }
        }

        private Config ConfigForAnim { get { return ToastManager.CurrentConfig; } }

        private void StartClose()
        {
            if (closing) return;
            closing = true;
            closingSince = Clock.Ms;
            animIn = false;
            animT = 0;
        }

        public void Dismiss()
        {
            StartClose();
        }

        // 不做动画、直接关窗；定时器先停掉，防止关到一半又被打回来
        public void CloseNow()
        {
            closing = true;
            try { if (tick != null) { tick.Stop(); tick.Dispose(); tick = null; } } catch { }
            animIn = false;
            try { if (!IsDisposed) Close(); } catch { }
        }


        private void Render()
        {
            bool light = Theme.Light;
            // 2 倍超采样绘制再降采样，圆角、描边、文字边缘都能拿到真正的抗锯齿
            const int SS = 2;
            Bitmap big = new Bitmap(Width * SS, Height * SS, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(big))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                g.ScaleTransform(SS, SS);

                Rectangle card = new Rectangle(pad, pad, cardW, cardH);
                // 阴影：很淡但铺得开的一层扩散投影（多层递减叠出来的软过渡）
                const int rings = 26;
                for (int i = rings; i >= 1; i--)
                {
                    double t = 1.0 - i / (double)rings;
                    int a = (int)(2.2 * t * t);
                    if (a <= 0) continue;
                    int grow = (int)Math.Round(i * 0.62);
                    using (GraphicsPath sp = Round(new Rectangle(card.X - grow, card.Y - grow + 6, card.Width + grow * 2, card.Height + grow * 2), 18 + grow))
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(a, 0, 0, 0)))
                        g.FillPath(sb, sp);
                }

                // 卡片底：桌面模糊 + 一层浅色蒙版，做成毛玻璃
                using (GraphicsPath cp = Round(card, 18))
                {
                    if (frost != null)
                    {
                        using (TextureBrush tb = new TextureBrush(frost, WrapMode.Clamp))
                        {
                            tb.TranslateTransform(-pad, -pad);
                            g.FillPath(tb, cp);
                        }
                    }
                    using (LinearGradientBrush lb = new LinearGradientBrush(card,
                        light ? Color.FromArgb(222, 253, 254, 255) : Color.FromArgb(200, 22, 22, 26),
                        light ? Color.FromArgb(198, 244, 247, 252) : Color.FromArgb(182, 32, 32, 38),
                        LinearGradientMode.Vertical))
                        g.FillPath(lb, cp);
                    using (Pen pen = new Pen(light ? Color.FromArgb(120, 255, 255, 255) : Color.FromArgb(38, 255, 255, 255), 1.2f))
                        g.DrawPath(pen, cp);
                }

                Color textMain = light ? Color.FromArgb(28, 28, 30) : Color.FromArgb(245, 245, 247);
                Color textSub = light ? Color.FromArgb(120, 120, 128) : Color.FromArgb(160, 160, 170);

                // 图标
                Rectangle iconR = new Rectangle(pad + 14, pad + 15, 40, 40);
                if (icon != null)
                {
                    // 图标已按 2 倍像素预缩放并做过圆角抗锯齿遮罩，这里是 1:1 贴图
                    g.DrawImage(icon, iconR);
                }
                else
                {
                    using (GraphicsPath ip = Round(iconR, 9))
                    using (SolidBrush b = new SolidBrush(ColorTranslator.FromHtml(string.IsNullOrEmpty(item.AppColor) ? "#6B7280" : item.AppColor)))
                        g.FillPath(b, ip);
                    using (Font ff = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold))
                    using (SolidBrush b = new SolidBrush(Color.White))
                    {
                        string ch = string.IsNullOrEmpty(item.AppName) ? "?" : item.AppName.Substring(0, 1);
                        StringFormat sf = new StringFormat();
                        sf.Alignment = StringAlignment.Center;
                        sf.LineAlignment = StringAlignment.Center;
                        g.DrawString(ch, ff, b, iconR, sf);
                    }
                }

                // 右上角时间 / 关闭
                string time = DateTime.Now.ToString("HH:mm");
                StringFormat right = new StringFormat();
                right.Alignment = StringAlignment.Far;
                right.LineAlignment = StringAlignment.Near;
                right.Trimming = StringTrimming.EllipsisCharacter;
                right.FormatFlags = StringFormatFlags.NoWrap;

                Rectangle timeR = new Rectangle(pad + cardW - 96, pad + 16, hover ? 56 : 86, 18);
                using (SolidBrush b = new SolidBrush(textSub))
                    g.DrawString(time, fTime, b, timeR, right);

                if (hover)
                {
                    Rectangle xR = new Rectangle(pad + cardW - 34, pad + 12, 22, 22);
                    using (SolidBrush b = new SolidBrush(light ? Color.FromArgb(16, 0, 0, 0) : Color.FromArgb(30, 255, 255, 255)))
                    using (GraphicsPath xp = Round(xR, 11))
                        g.FillPath(b, xp);
                    StringFormat cf = new StringFormat();
                    cf.Alignment = StringAlignment.Center;
                    cf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush b = new SolidBrush(textSub))
                        g.DrawString("✕", fClose, b, xR, cf);
                }

                // 文本
                int textX = pad + 66;
                int textW = cardW - 66 - 94;
                StringFormat el = new StringFormat();
                el.Trimming = StringTrimming.EllipsisCharacter;
                el.FormatFlags = StringFormatFlags.NoWrap;

                using (SolidBrush b = new SolidBrush(ColorTranslator.FromHtml(string.IsNullOrEmpty(item.AppColor) ? "#6B7280" : item.AppColor)))
                    g.DrawString(item.AppName, fApp, b, new RectangleF(textX, pad + 13, textW, 20), el);

                using (SolidBrush b = new SolidBrush(textMain))
                    g.DrawString(item.Title, fTitle, b, new RectangleF(textX, pad + 33, cardW - 66 - 30, 22), el);

                using (SolidBrush b = new SolidBrush(textSub))
                    g.DrawString(item.Body, fBody, b, new RectangleF(textX, pad + 57, cardW - 66 - 30, 20), el);
            }

            Bitmap bmp = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            using (Graphics g2 = Graphics.FromImage(bmp))
            {
                g2.CompositingMode = CompositingMode.SourceCopy;
                g2.CompositingQuality = CompositingQuality.HighQuality;
                g2.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g2.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g2.DrawImage(big, new Rectangle(0, 0, Width, Height), 0, 0, big.Width, big.Height, GraphicsUnit.Pixel, ia);
                }
            }
            big.Dispose();

            if (canvas != null) canvas.Dispose();
            canvas = bmp;
        }

        private static GraphicsPath Round(Rectangle r, int radius)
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

        private void ApplyWindow()
        {
            if (canvas == null || !IsHandleCreated) return;
            try
            {
                Native.SetWindowPos(Handle, IntPtr.Zero, curX - pad, curY - pad, 0, 0, 0x0010 | 0x0002 | 0x0001); // SWP_NOSIZE|SWP_NOZORDER|SWP_NOACTIVATE
            }
            catch { }

            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr hBmp = IntPtr.Zero;
            IntPtr old = IntPtr.Zero;
            try
            {
                hBmp = canvas.GetHbitmap(Color.FromArgb(0));
                old = Native.SelectObject(memDc, hBmp);
                Native.POINT ptDst = new Native.POINT(curX - pad, curY - pad);
                Native.SIZE size = new Native.SIZE(Width, Height);
                Native.POINT ptSrc = new Native.POINT(0, 0);
                Native.BLENDFUNCTION bf = new Native.BLENDFUNCTION();
                bf.BlendOp = Native.AC_SRC_OVER;
                bf.BlendFlags = 0;
                bf.SourceConstantAlpha = (byte)Math.Max(0, Math.Min(255, (int)(alpha * 255)));
                bf.AlphaFormat = Native.AC_SRC_ALPHA;
                Native.UpdateLayeredWindow(Handle, screenDc, ref ptDst, ref size, memDc, ref ptSrc, 0, ref bf, Native.ULW_ALPHA);
            }
            catch (Exception ex) { Log.Write("绘制失败：" + ex.Message); }
            finally
            {
                if (old != IntPtr.Zero) Native.SelectObject(memDc, old);
                if (hBmp != IntPtr.Zero) Native.DeleteObject(hBmp);
                Native.DeleteDC(memDc);
                Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hover = true;
            hoveredAt = Clock.Ms;
            Render();
            ApplyWindow();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = false;
            shownAt = Clock.Ms - Math.Min(ConfigForAnim.CardSeconds * 1000L / 2, (Clock.Ms) - hoveredAt);
            Render();
            ApplyWindow();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Point p = e.Location;
            try
            {
                Log.Write("卡片点击 " + e.Button + " @" + p.X + "," + p.Y);
                // 先在鼠标事件里把捕获交出去，否则窗口被销毁时鼠标可能一直处于「被俘获」状态，
                // 表现就是整台电脑点什么都没反应
                Capture = false;
                Native.ReleaseCapture();
            }
            catch { }

            if (p.X >= pad + cardW - 40 && p.Y <= pad + 38)
            {
                Dismiss();
                return;
            }
            if (e.Button == MouseButtons.Right)
            {
                Dismiss();
                return;
            }
            // 点击卡片：立刻隐身（投递消息藏窗），后台唤起目标程序，真正关闭排队回消息循环；
            // 鼠标事件里不做任何跨进程调用，也不在这里销毁窗口
            TryHide();
            ToastManager.Activate(item, targetHwnd, exePath);
            ToastManager.PostClose(this);
        }

        // 藏窗也走消息投递，绝不在鼠标事件当中同步改窗口状态
        private void TryHide()
        {
            try
            {
                IntPtr h = Handle;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try { Native.ShowWindowAsync(h, 0); } catch { }
                });
            }
            catch { }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            try { if (tick != null) { tick.Stop(); tick.Dispose(); } } catch { }
            try { if (canvas != null) canvas.Dispose(); } catch { }
            ToastManager.OnClosed(this);
        }
    }

    public static class Screens
    {
        public static Native.RECT WorkArea(string which)
        {
            Native.RECT r = new Native.RECT();
            if (which == "cursor")
            {
                Native.POINT p;
                if (Native.GetCursorPos(out p))
                {
                    IntPtr mon = Native.MonitorFromPoint(p, 2);
                    Native.MONITORINFO mi = new Native.MONITORINFO();
                    mi.cbSize = Marshal.SizeOf(typeof(Native.MONITORINFO));
                    if (Native.GetMonitorInfo(mon, ref mi))
                    {
                        r = mi.rcWork;
                        return r;
                    }
                }
            }
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            r.Left = wa.Left; r.Top = wa.Top; r.Right = wa.Right; r.Bottom = wa.Bottom;
            return r;
        }
    }

    // ─────────────────────────── 卡片管理 ───────────────────────────
    public static class ToastManager
    {
        private static readonly List<ToastForm> open = new List<ToastForm>();
        public static Config CurrentConfig = new Config();
        public static int ShownCount = 0;
        public static long LastShownAt = 0;
        public static Action<AlertItem> OnShownHook;
        public static int OpenCount { get { return open.Count; } }

        public static void Show(AlertItem item, IntPtr hwnd, string exe)
        {
            if (CurrentConfig.Muted) return;
            try
            {
                while (open.Count >= CurrentConfig.MaxVisible)
                {
                    open[open.Count - 1].Dismiss();
                    open.RemoveAt(open.Count - 1);
                }
                ToastForm f = new ToastForm(item, CurrentConfig, hwnd, exe, 0);
                open.Insert(0, f);
                for (int i = 1; i < open.Count; i++) open[i].MoveTo(i, CurrentConfig);
                f.Show();
                ShownCount++;
                LastShownAt = Clock.Ms;
                if (OnShownHook != null) OnShownHook(item);
            }
            catch (Exception ex) { Log.Write("弹卡失败：" + ex.Message); }
        }

        public static void OnClosed(ToastForm f)
        {
            open.Remove(f);
            for (int i = 0; i < open.Count; i++) open[i].MoveTo(i, CurrentConfig);
            if (open.Count == 0) Frost.Reset();
        }

        public static void DismissAll()
        {
            for (int i = 0; i < open.Count; i++) open[i].Dismiss();
        }

        // 立刻关闭一张卡（不走动画），排队到消息循环里执行，避免在事件处理途中销毁窗口
        public static void PostClose(ToastForm f)
        {
            Program.Post(delegate
            {
                try { f.CloseNow(); } catch { }
            });
        }

        // 立刻关掉所有卡（托盘菜单里的人工出口）
        public static void CloseAllNow()
        {
            ToastForm[] list = open.ToArray();
            foreach (ToastForm f in list) { try { f.CloseNow(); } catch { } }
            open.Clear();
            Frost.Reset();
        }

        // 唤起目标窗口。做法参考岛仔那套（它也没用 AttachThreadInput）：
//   最小化 → ShowWindowAsync(SW_RESTORE)
//   AllowSetForegroundWindow(ASFW_ANY) → SetForegroundWindow
//   还被系统前台锁挡住 → 用 SendInput 敲一下 Alt 解锁，再 SetForegroundWindow
//   仍不行 → FlashWindowEx 让任务栏按钮闪，至少提示用户
// 收进托盘的窗口依旧不硬显示（那会把 Qt 程序搞成点不动的假死状态）。
public static void Activate(AlertItem item, IntPtr hwnd, string exe)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                long t0 = Clock.Ms;
                try
                {
                    if (hwnd != IntPtr.Zero && Native.IsWindow(hwnd))
                    {
                        bool visible = Native.IsWindowVisible(hwnd);
                        bool iconic = Native.IsIconic(hwnd);

                        // 窗口还在屏幕上，只是最小化 → 还原 + 切前台，这条路一直没问题
                        if (visible)
                        {
                            if (iconic) Native.ShowWindowAsync(hwnd, 9); // SW_RESTORE
                            bool ok = ForceForeground(hwnd);
                            if (!ok) Native.FlashWindowEx(hwnd);
                            Log.Write("唤起窗口(可见/最小化) hwnd=" + hwnd.ToInt64() + " min=" + iconic
                                + " fg=" + ok + " 耗时 " + (Clock.Ms - t0) + "ms");
                            return;
                        }

                        // Electron / CEF / Tauri 系的程序（浏览器、编辑器和各类桌面客户端都是）
                        // 收在托盘时把窗口直接显示出来没有任何副作用，不像 Qt 那样会假死，
                        // 所以先走这条最快的路，别去点托盘慢慢等。
                        // Tauri 用的是 WebView2，窗口类名是 "Tauri Window"，跟 Electron 一样可以直接显示。
                        string clsName = Native.ClassName(hwnd);
                        if (clsName != null
                            && (clsName.StartsWith("Chrome_WidgetWin", StringComparison.OrdinalIgnoreCase)
                                || clsName.StartsWith("Tauri Window", StringComparison.OrdinalIgnoreCase)
                                || clsName.StartsWith("WebViewHost", StringComparison.OrdinalIgnoreCase)))
                        {
                            Native.ShowWindowAsync(hwnd, 9);   // SW_RESTORE：先还原
                            Native.ShowWindowAsync(hwnd, 5);   // SW_SHOW
                            Thread.Sleep(80);
                            if (Native.IsWindowVisible(hwnd))
                            {
                                bool okE = ForceForeground(hwnd);
                                NudgeRedraw(hwnd);
                                Log.Write("唤起窗口(Electron 直接显示) hwnd=" + hwnd.ToInt64() + " fg=" + okE
                                    + " 耗时 " + (Clock.Ms - t0) + "ms");
                                return;
                            }
                        }

                        // 窗口收在托盘里（vis=False）。绝对不用 ShowWindow 硬显示：
                        // Qt 系程序被外部显示后，窗口在、内部仍以为自己在托盘，控件不接输入 →
                        // 就是用户看到的"窗口卡死、点不动"。改成替用户点一下托盘图标，
                        // 让程序自己走它的正常唤出流程。
                        string appKey = item != null ? (item.AppKey ?? "") : "";
                        string trayName = TrayActivator.TrayName(item, exe);
                        bool shown = false;
                        string how = "";
                        // 程序可能开了好几个窗口（QQ 就有 960x640 / 800x600 / 720x640 三个），
                        // 不能只盯着卡片带的那个句柄：只要它家任何一个窗口露出来就算唤出成功
                        IntPtr visibleHwnd = IntPtr.Zero;

                        // ① 先发程序自己的全局快捷键（微信 Ctrl+Alt+W / QQ Ctrl+Alt+Z）：走程序内部代码路径，最干净
                        if (TrayActivator.HasHotkey(appKey))
                        {
                            TrayActivator.SendOpenHotkey(appKey);
                            long th = Clock.Ms;
                            while (Clock.Ms - th < 1600)
                            {
                                visibleHwnd = VisibleWindowOf(appKey, hwnd);
                                if (visibleHwnd != IntPtr.Zero) { shown = true; how = "快捷键"; break; }
                                Thread.Sleep(100);
                            }
                            if (!shown) Log.Write("快捷键没唤出，改用托盘图标：" + trayName);
                        }

                        // ② 兜底：替用户点一下托盘图标。图标是"开关"，所以只点一次，然后耐心等它画出来
                        if (!shown)
                        {
                            bool clicked = TrayActivator.ClickTrayIcon(trayName);
                            long t1 = Clock.Ms;
                            while (Clock.Ms - t1 < 6000)
                            {
                                visibleHwnd = VisibleWindowOf(appKey, hwnd);
                                if (visibleHwnd != IntPtr.Zero) { shown = true; how = "托盘图标"; break; }
                                Thread.Sleep(120);
                            }
                            Log.Write("托盘唤出 名称='" + trayName + "' 点击=" + clicked + " 窗口已显示=" + shown
                                + " 累计 " + (Clock.Ms - t0) + "ms");
                        }
                        Log.Write("唤起结果 方式=" + (how == "" ? "失败" : how) + " 显示=" + shown
                            + " 总耗时 " + (Clock.Ms - t0) + "ms");
                        if (shown)
                        {
                            Thread.Sleep(120);
                            IntPtr target = visibleHwnd != IntPtr.Zero ? visibleHwnd : hwnd;
                            if (Native.GetForegroundWindow() != target) ForceForeground(target);
                        }
                        else if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
                        {
                            // 没有自带快捷键、托盘里也唤不出来：直接再启动一次它的 exe。
                            // 微信/QQ/剪映这类单实例程序会把已有窗口顶到前面，观感就是"点开了"
                            try
                            {
                                Process.Start(exe);
                                how = "重新启动唤起";
                                shown = true;
                                Log.Write("兜底：重新启动 " + exe);
                            }
                            catch (Exception ex2) { Log.Write("兜底启动失败：" + ex2.Message); }
                        }
                        if (!shown) Native.FlashWindowEx(hwnd);
                        return;
                    }
                    // 连窗口句柄都没有（进程收得很干净）时，也别直接再启动一次：
                    // 已经登录的微信被再启动会弹出登录窗口。先发它自己的快捷键、点托盘，最后才兜底启动。
                    string ak = item != null ? (item.AppKey ?? "") : "";
                    if (TrayActivator.HasHotkey(ak))
                    {
                        TrayActivator.SendOpenHotkey(ak);
                        long th = Clock.Ms;
                        while (Clock.Ms - th < 1500)
                        {
                            IntPtr vh = VisibleWindowOf(ak, IntPtr.Zero);
                            if (vh != IntPtr.Zero)
                            {
                                if (Native.GetForegroundWindow() != vh) ForceForeground(vh);
                                Log.Write("无句柄唤起 方式=快捷键 hwnd=" + vh.ToInt64() + " 耗时 " + (Clock.Ms - t0) + "ms");
                                return;
                            }
                            Thread.Sleep(100);
                        }
                    }
                    if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
                    {
                        Process.Start(exe);
                        Log.Write("唤起：" + exe + " 耗时 " + (Clock.Ms - t0) + "ms");
                    }
                }
                catch (Exception ex) { Log.Write("唤起失败：" + ex.Message); }
            });
        }

        // 这家应用有没有任何一个窗口已经露出来了（大窗口才算，浮窗/工具窗不算）
        private static IntPtr VisibleWindowOf(string appKey, IntPtr fallback)
        {
            if (hiddenPids == null) hiddenPids = new HashSet<int>();
            HashSet<int> pids = new HashSet<int>();
            AppMeta meta = null;
            for (int i = 0; i < Apps.Known.Length; i++) if (Apps.Known[i].Key == appKey) { meta = Apps.Known[i]; break; }
            try
            {
                foreach (Process p in Process.GetProcesses())
                {
                    if (meta != null)
                    {
                        bool hit = false;
                        for (int i = 0; i < meta.Procs.Length; i++)
                            if (string.Equals(meta.Procs[i], p.ProcessName, StringComparison.OrdinalIgnoreCase)) { hit = true; break; }
                        if (!hit) continue;
                    }
                    else continue;
                    pids.Add(p.Id);
                }
            }
            catch { }
            if (pids.Count == 0)
                return (fallback != IntPtr.Zero && Native.IsWindowVisible(fallback)) ? fallback : IntPtr.Zero;

            IntPtr found = IntPtr.Zero;
            Native.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                if (!pids.Contains((int)pid)) return true;
                if (!Native.IsWindowVisible(h)) return true;
                Native.RECT rc;
                if (!Native.GetWindowRect(h, out rc)) return true;
                if (rc.Right - rc.Left < 300 || rc.Bottom - rc.Top < 200) return true;
                found = h;
                return false;
            }, IntPtr.Zero);
            return found;
        }

        private static HashSet<int> hiddenPids;

        // 把窗口拉到前台：先白名单放行，再常规 SetForegroundWindow；
        // 被系统前台锁拦住时敲一下 Alt 解锁重试；都不行返回 false 交给 FlashWindowEx 兜底。
// Chromium 系程序被外部 show 出来时，内部常还认为窗口被别的窗口挡着（occluded），
        // 渲染循环和输入处理都停在后台状态——用户看到的就是「窗口弹出来了，但画面卡着、点不动」。
        // 给它一次 1 像素的尺寸抖动，触发 resize，它就会重新算一遍可见区域、恢复重绘和接收输入。
        // 最大化的窗口跳过：SetWindowPos 会把最大化状态改掉。
        public static void NudgeRedraw(IntPtr hwnd)
        {
            try
            {
                if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd)) return;
                int st = Native.GetWindowLong(hwnd, -16);
                if ((st & 0x01000000) != 0) return;          // WS_MAXIMIZE
                Native.RECT r;
                if (!Native.GetWindowRect(hwnd, out r)) return;
                int w = r.Right - r.Left, h = r.Bottom - r.Top;
                if (w < 60 || h < 60) return;
                const uint F = 0x0004 | 0x0010;              // SWP_NOZORDER | SWP_NOACTIVATE
                Native.SetWindowPos(hwnd, IntPtr.Zero, r.Left, r.Top, w, h + 1, F);
                Thread.Sleep(40);
                Native.SetWindowPos(hwnd, IntPtr.Zero, r.Left, r.Top, w, h, F);
            }
            catch { }
        }

        private static bool ForceForeground(IntPtr hwnd)
        {
            const int ASFW_ANY = -1;
            try { Native.AllowSetForegroundWindow(ASFW_ANY); } catch { }

            if (Native.SetForegroundWindow(hwnd)) return true;

            try
            {
                Native.INPUT[] ins = new Native.INPUT[2];
                ins[0].type = 1; // INPUT_KEYBOARD
                ins[0].u.ki.wVk = 0x12; // VK_MENU (Alt)
                ins[1].type = 1;
                ins[1].u.ki.wVk = 0x12;
                ins[1].u.ki.dwFlags = 0x0002; // KEYEVENTF_KEYUP
                Native.SendInput(2, ins, Marshal.SizeOf(typeof(Native.INPUT)));
                System.Threading.Thread.Sleep(60);
            }
            catch { }

            if (Native.SetForegroundWindow(hwnd)) return true;
            if (Native.GetForegroundWindow() == hwnd) return true;
            return false;
        }
    }

    // ─────────────────── 组合键解析与发送 ───────────────────
    public static class Hotkey
    {
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

        // 把 "Ctrl+Alt+W" 解析成修饰键 + 主键
        public static bool TryParse(string s, out List<byte> mods, out byte key)
        {
            mods = new List<byte>();
            key = 0;
            if (string.IsNullOrEmpty(s)) return false;
            foreach (string raw in s.Split(new char[] { '+', '-', ' ', '＋' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string p = raw.Trim().ToUpperInvariant();
                if (p == "CTRL" || p == "CONTROL") { if (!mods.Contains(0x11)) mods.Add(0x11); }
                else if (p == "ALT") { if (!mods.Contains(0x12)) mods.Add(0x12); }
                else if (p == "SHIFT") { if (!mods.Contains(0x10)) mods.Add(0x10); }
                else if (p == "WIN" || p == "WINDOWS") { if (!mods.Contains(0x5B)) mods.Add(0x5B); }
                else
                {
                    if (key != 0) return false;
                    if (p.Length == 1 && ((p[0] >= 'A' && p[0] <= 'Z') || (p[0] >= '0' && p[0] <= '9'))) key = (byte)p[0];
                    else if (p.Length >= 2 && p[0] == 'F')
                    {
                        int n;
                        if (!int.TryParse(p.Substring(1), out n) || n < 1 || n > 12) return false;
                        key = (byte)(0x70 + n - 1);
                    }
                    else return false;
                }
            }
            return key != 0;
        }

        // 把按下的组合在界面上显示成 "Ctrl+Alt+W"；没有修饰键返回 null（不接收单键）
        public static string Describe(Keys key, Keys mods)
        {
            if (key == Keys.None) return null;
            bool ctrl = (mods & Keys.Control) == Keys.Control;
            bool alt = (mods & Keys.Alt) == Keys.Alt;
            bool shift = (mods & Keys.Shift) == Keys.Shift;
            if (!ctrl && !alt && !shift) return null;

            string main = null;
            if (key >= Keys.A && key <= Keys.Z) main = key.ToString();
            else if (key >= Keys.D0 && key <= Keys.D9) main = ((char)('0' + (key - Keys.D0))).ToString();
            else if (key >= Keys.F1 && key <= Keys.F12) main = "F" + (key - Keys.F1 + 1);
            if (main == null) return null;

            List<string> parts = new List<string>();
            if (ctrl) parts.Add("Ctrl");
            if (alt) parts.Add("Alt");
            if (shift) parts.Add("Shift");
            parts.Add(main);
            return string.Join("+", parts.ToArray());
        }

        public static bool Send(string hotkey)
        {
            List<byte> mods;
            byte key;
            if (!TryParse(hotkey, out mods, out key)) return false;
            foreach (byte m in mods) keybd_event(m, 0, 0, UIntPtr.Zero);
            Thread.Sleep(60);
            keybd_event(key, 0, 0, UIntPtr.Zero);
            Thread.Sleep(60);
            keybd_event(key, 0, 2, UIntPtr.Zero);
            foreach (byte m in mods) keybd_event(m, 0, 2, UIntPtr.Zero);
            return true;
        }
    }

    // ─────────────────── 托盘图标点击（安全的"唤起"方式） ───────────────────
    // 思路：不碰目标程序的窗口，改成替用户点一下它在任务栏/隐藏图标面板里的托盘图标，
    // 由程序自己把窗口显示出来。这样程序内部状态和真实用户操作完全一致，不会假死。
    public static class TrayActivator
    {
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern void mouse_event(uint f, uint dx, uint dy, uint data, UIntPtr extra);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

        private const string ISLAND = "TopLevelWindowForOverflowXamlIsland";
        private const string TRAY = "Shell_TrayWnd";

        // 微信这类程序自带"打开主窗口"的全局快捷键，用它的快捷键唤起，
// 等于程序自己把窗口显示出来，内部状态和用户手动按快捷键完全一致，不会假死。
        public static bool HasHotkey(string appKey)
        {
            Config c = ToastManager.CurrentConfig;
            if (c == null) return false;
            if (appKey == "wechat") return !string.IsNullOrEmpty(c.WechatHotkey);
            if (appKey == "wecom") return !string.IsNullOrEmpty(c.WecomHotkey);
            if (appKey == "feishu") return !string.IsNullOrEmpty(c.FeishuHotkey);
            if (appKey == "dingtalk") return !string.IsNullOrEmpty(c.DingtalkHotkey);
            if (appKey == "qq") return !string.IsNullOrEmpty(c.QqHotkey);
            return false;
        }

        public static void SendOpenHotkey(string appKey)
        {
            Config c = ToastManager.CurrentConfig;
            if (c == null) return;
            string hk = null;
            if (appKey == "wechat") hk = c.WechatHotkey;
            else if (appKey == "wecom") hk = c.WecomHotkey;
            else if (appKey == "feishu") hk = c.FeishuHotkey;
            else if (appKey == "dingtalk") hk = c.DingtalkHotkey;
            else if (appKey == "qq") hk = c.QqHotkey;
            if (string.IsNullOrEmpty(hk)) return;
            try
            {
                if (Hotkey.Send(hk)) Log.Write("已发送快捷键 " + hk);
                else Log.Write("快捷键格式无效：" + hk);
            }
            catch (Exception ex) { Log.Write("发送快捷键失败：" + ex.Message); }
        }

        public static string TrayName(AlertItem item, string exe)
        {
            string key = item != null ? (item.AppKey ?? "") : "";
            switch (key)
            {
                case "wechat": return "微信";
                case "wecom": return "企业微信";
                case "feishu": return "飞书";
                case "dingtalk": return "钉钉";
                case "qq": return "QQ";
            }
            string p = "";
            try { if (!string.IsNullOrEmpty(exe)) p = Path.GetFileNameWithoutExtension(exe); } catch { }
            if (p.Equals("WXWork", StringComparison.OrdinalIgnoreCase) || p.Equals("WeWork", StringComparison.OrdinalIgnoreCase)) return "企业微信";
            if (p.Equals("Feishu", StringComparison.OrdinalIgnoreCase) || p.Equals("Lark", StringComparison.OrdinalIgnoreCase)) return "飞书";
            if (p.Equals("DingTalk", StringComparison.OrdinalIgnoreCase) || p.Equals("DingDing", StringComparison.OrdinalIgnoreCase)) return "钉钉";
            if (p.Equals("Weixin", StringComparison.OrdinalIgnoreCase) || p.Equals("WeChat", StringComparison.OrdinalIgnoreCase)) return "微信";
            if (p.Equals("QQ", StringComparison.OrdinalIgnoreCase) || p.Equals("QQNT", StringComparison.OrdinalIgnoreCase)) return "QQ";
            if (item != null && !string.IsNullOrEmpty(item.AppName)) return item.AppName.Trim();
            return p;
        }

        // 在任务栏和"隐藏的图标"面板里找指定名字的图标，返回它在屏幕上的位置
        private static bool FindIcon(string name, out Rectangle rect)
        {
            rect = Rectangle.Empty;
            if (string.IsNullOrEmpty(name)) return false;
            foreach (string cls in new string[] { TRAY, ISLAND })
            {
                try
                {
                    IntPtr h = Native.FindWindow(cls, null);
                    if (h == IntPtr.Zero) continue;
                    System.Windows.Automation.AutomationElement root =
                        System.Windows.Automation.AutomationElement.FromHandle(h);
                    var bs = root.FindAll(System.Windows.Automation.TreeScope.Descendants,
                        new System.Windows.Automation.PropertyCondition(
                            System.Windows.Automation.AutomationElement.ControlTypeProperty,
                            System.Windows.Automation.ControlType.Button));
                    foreach (System.Windows.Automation.AutomationElement b in bs)
                    {
                        string bn = "";
                        try { bn = (b.Current.Name ?? "").Trim(); } catch { continue; }
                        if (bn != name && !bn.StartsWith(name + " ") && !bn.StartsWith(name + ":") && !bn.StartsWith(name + "：")) continue;
                        System.Windows.Rect r;
                        try { r = b.Current.BoundingRectangle; } catch { continue; }
                        if (r.Width < 4 || r.Height < 4) continue;
                        rect = new Rectangle((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
                        return true;
                    }
                }
                catch (Exception ex) { Log.Write("托盘查找异常(" + cls + ")：" + ex.Message); }
            }
            return false;
        }

        private static void ClickAt(Rectangle r)
        {
            int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            SetCursorPos(cx, cy);
            Thread.Sleep(50);
            mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); // 左键按下
            Thread.Sleep(40);
            mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero); // 左键抬起
        }

        // 直接让托盘按钮自己 Invoke（等价左键单击），鼠标不用飞过去、托盘也不闪，
        // 用户看到的就是「窗口自己弹出来了」
        private static bool InvokeIcon(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            foreach (string cls in new string[] { TRAY, ISLAND })
            {
                try
                {
                    IntPtr h = Native.FindWindow(cls, null);
                    if (h == IntPtr.Zero) continue;
                    System.Windows.Automation.AutomationElement root =
                        System.Windows.Automation.AutomationElement.FromHandle(h);
                    var bs = root.FindAll(System.Windows.Automation.TreeScope.Descendants,
                        new System.Windows.Automation.PropertyCondition(
                            System.Windows.Automation.AutomationElement.ControlTypeProperty,
                            System.Windows.Automation.ControlType.Button));
                    foreach (System.Windows.Automation.AutomationElement b in bs)
                    {
                        string bn = "";
                        try { bn = (b.Current.Name ?? "").Trim(); } catch { continue; }
                        if (bn != name && !bn.StartsWith(name + " ") && !bn.StartsWith(name + ":") && !bn.StartsWith(name + "：")) continue;
                        object pat = null;
                        try
                        {
                            if (b.TryGetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern, out pat))
                            {
                                ((System.Windows.Automation.InvokePattern)pat).Invoke();
                                return true;
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }
            return false;
        }

        public static bool ClickTrayIcon(string name)
        {
            Native.POINT old;
            bool haveOld = Native.GetCursorPos(out old);
            try
            {
                Rectangle r;
                // 1) 图标就在任务栏可见区 → 先试 Invoke，不行再真的点一下
                if (FindIcon(name, out r) && IsInTrayZone(r))
                {
                    if (InvokeIcon(name)) return true;
                    ClickAt(r);
                    return true;
                }

                // 2) 图标在"隐藏的图标"面板里 → 先展开面板（面板已开着就不用再点箭头）
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    Rectangle dummy;
                    if (!FindIconInIsland(name, out dummy))
                    {
                        Rectangle chev;
                        if (!FindIcon("显示隐藏的图标", out chev))
                        {
                            // 有些机器上按钮名不同，退而用位置：任务栏右侧、时钟左边的箭头
                            Rectangle tb = TrayBounds();
                            if (tb.IsEmpty) return false;
                            chev = new Rectangle(tb.Right - 300, tb.Y + 6, 32, tb.Height - 12);
                        }
                        ClickAt(chev);
                        // 等面板展开动画，直到图标真的出现在面板里（最多 1.2 秒）
                        if (!WaitIconInIsland(name, 1200))
                        {
                            Log.Write("托盘面板里没等到图标：" + name);
                            continue;
                        }
                    }

                    if (!FindIconInIsland(name, out r)) continue;
                    Thread.Sleep(320);   // 等展开动画彻底结束，否则点在动画中途会打到面板背景上
                    if (!FindIconInIsland(name, out r)) continue;
                    ClickAt(r);
                    Thread.Sleep(260);
                    // 面板一般会自动收起；没收起补一个 Esc，免得挡住屏幕
                    if (FindIconInIsland(name, out dummy))
                    {
                        keybd_event(0x1B, 0, 0, UIntPtr.Zero);
                        keybd_event(0x1B, 0, 2, UIntPtr.Zero);
                        Thread.Sleep(120);
                    }
                    return true;
                }
                return false;
            }
            catch (Exception ex) { Log.Write("托盘点击异常：" + ex.Message); return false; }
            finally { if (haveOld) { try { SetCursorPos(old.X, old.Y); } catch { } } }
        }

        // 轮询等待图标出现在"隐藏的图标"面板里
        private static bool WaitIconInIsland(string name, int timeoutMs)
        {
            int spent = 0;
            Rectangle r;
            while (spent < timeoutMs)
            {
                if (FindIconInIsland(name, out r)) return true;
                Thread.Sleep(120);
                spent += 120;
            }
            return false;
        }

        private static bool FindIconInIsland(string name, out Rectangle rect)
        {
            rect = Rectangle.Empty;
            try
            {
                IntPtr h = Native.FindWindow(ISLAND, null);
                if (h == IntPtr.Zero) return false;
                var root = System.Windows.Automation.AutomationElement.FromHandle(h);
                var bs = root.FindAll(System.Windows.Automation.TreeScope.Descendants,
                    new System.Windows.Automation.PropertyCondition(
                        System.Windows.Automation.AutomationElement.ControlTypeProperty,
                        System.Windows.Automation.ControlType.Button));
                foreach (System.Windows.Automation.AutomationElement b in bs)
                {
                    string bn = "";
                    try { bn = (b.Current.Name ?? "").Trim(); } catch { continue; }
                    if (bn != name && !bn.StartsWith(name + " ") && !bn.StartsWith(name + ":") && !bn.StartsWith(name + "：")) continue;
                    System.Windows.Rect r;
                    try { r = b.Current.BoundingRectangle; } catch { continue; }
                    if (r.Width < 4 || r.Height < 4) continue;
                    rect = new Rectangle((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static Rectangle TrayBounds()
        {
            IntPtr h = Native.FindWindow(TRAY, null);
            if (h == IntPtr.Zero) return Rectangle.Empty;
            Native.RECT rc;
            if (!Native.GetWindowRect(h, out rc)) return Rectangle.Empty;
            return Rectangle.FromLTRB(rc.Left, rc.Top, rc.Right, rc.Bottom);
        }

        // 任务栏可见图标都贴在下边缘
        private static bool IsInTrayZone(Rectangle r)
        {
            Rectangle tb = TrayBounds();
            if (tb.IsEmpty) return true;
            return r.Y >= tb.Top;
        }
    }

    // ─────────────────────────── Dock 栏 ───────────────────────────
    // 底边居中的毛玻璃长条：默认只列正在运行的那几家 IM，
    // 用户把 exe / 快捷方式拖进来就变成固定的图标（没在跑也留着，图标压暗）。
    // 点图标 = 把这个应用的窗口叫出来（复用卡片那套唤起逻辑）；没在跑就直接启动它。
    public class DockEntry
    {
        public AppMeta Meta;
        public IntPtr Hwnd;     // 这家应用任一个顶层窗口（可能是收在托盘里的隐藏窗口）
        public string Exe;
        public string Special;  // 系统项（开始/此电脑/回收站）用 "::start" 这类记号，此时 Exe 为空
        public bool Visible;    // 有没有窗口已经露出来
        public bool Running;    // 进程在不在跑
        public bool Pinned;     // 用户自己拖进来的：没在跑也留在 Dock 上
        public bool Auto;       // 自动跟来的：窗口一关就从 Dock 上消失，不进 pins
        public bool Alive;      // 进程还在跑（收在托盘、窗口全收起来也算）
    }

    public static class DockScan
    {
        // Dock 上只有用户自己拖进来的 exe，顺序就是 pins 的顺序（不再自动列正在运行的应用）
        public static List<DockEntry> Build(List<string> pins, bool autoApps)
        {
            List<DockEntry> list = new List<DockEntry>();
            List<string> seen = new List<string>();

            if (pins != null)
            {
                for (int i = 0; i < pins.Count; i++)
                {
                    string pin = pins[i];
                    if (string.IsNullOrEmpty(pin)) continue;
                    string k = pin.ToLowerInvariant();
                    if (seen.Contains(k)) continue;
                    seen.Add(k);
                    DockEntry e = new DockEntry();
                    e.Pinned = true;
                    if (IsSpecial(pin))
                    {
                        e.Special = pin;
                        e.Meta = SpecialMeta(pin);
                    }
                    else
                    {
                        e.Exe = pin;
                        e.Meta = CustomMeta(pin);
                    }
                    list.Add(e);
                }
            }

            // 进程按名字归堆，用来判断固定项是否正在运行
            Dictionary<string, List<int>> pidsByName = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (Process p in Process.GetProcesses())
                {
                    try
                    {
                        string n = p.ProcessName;
                        List<int> l;
                        if (!pidsByName.TryGetValue(n, out l)) { l = new List<int>(); pidsByName[n] = l; }
                        l.Add(p.Id);
                    }
                    catch { }
                }
            }
            catch { }

            // ① 固定项对号入座：按 exe 文件名找进程，再挑窗口
            for (int i = 0; i < list.Count; i++)
            {
                DockEntry e = list[i];
                string name = Path.GetFileNameWithoutExtension(e.Exe);
                List<int> pids;
                if (!string.IsNullOrEmpty(name) && pidsByName.TryGetValue(name, out pids))
                {
                    // 进程在跑就算「活着」：微信收在托盘时没有可见窗口，
                    // 但绝不能因此再启动一次——那样微信会弹出登录窗口
                    e.Alive = pids.Count > 0;
                    PickWindow(e, pids);
                    e.Running = e.Visible;   // 白点看的是「有没有窗口露出来」，光有后台进程不算在跑
                }
            }

            // ② 自动模式：把现在开着的应用也挂上来，排在固定项后面
            if (autoApps) AddRunningApps(list, seen, pidsByName);

            return list;
        }

        // 「打开的应用」= 有可见主窗口、又不是系统壳的进程。
        // 顺序用 autoOrder 记住「第一次出现的位置」，新开的排到最后，这样图标不会跟着焦点乱跳。
        private static List<string> autoOrder = new List<string>();
        private static Dictionary<int, string> pidExe = new Dictionary<int, string>();

        // 这些进程有窗口也不该进 Dock（桌面、输入法、开始菜单、各种壳）
        private static readonly string[] ShellProcs = new string[]
        {
            "explorer", "冒泡", "textinputhost", "searchhost", "searchapp",
            "startmenuexperiencehost", "shellexperiencehost", "applicationframehost",
            "systemsettings", "lockapp", "dwm", "winlogon", "csrss", "wininit", "services",
            "lsass", "smss", "sihost", "ctfmon", "runtimebroker", "taskhostw", "widgetservice",
            "widgets", "msedgewebview2", "conhost", "registry", "memcompression", "dllhost",
            "wmiprvse", "fontdrvhost", "securityhealthsystray", "textinputhost", "backgroundtaskhost"
        };

        private static string ProcessExe(int pid)
        {
            string exe;
            if (pidExe.TryGetValue(pid, out exe)) return exe;
            exe = "";
            try { exe = Process.GetProcessById(pid).MainModule.FileName; } catch { exe = ""; }
            if (pidExe.Count > 600) pidExe.Clear();
            pidExe[pid] = exe;
            return exe;
        }

        // 解析 .lnk 指向哪个 exe（走 WScript.Shell，省得自己写 IShellLink 的 vtable）
        private static string ResolveLnk(string lnk)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                if (t == null) return "";
                object sh = Activator.CreateInstance(t);
                object sc = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
                object tp = t.InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, sc, null);
                return tp == null ? "" : tp.ToString();
            }
            catch { return ""; }
        }

        // 任务栏上固定着的那些图标（Windows 把它们存在 Quick Launch\User Pinned\TaskBar）
        private static List<string> TaskbarPins()
        {
            List<string> r = new List<string>();
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
                if (!Directory.Exists(dir)) return r;
                string[] files = Directory.GetFiles(dir, "*.lnk");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < files.Length; i++)
                {
                    string tg = ResolveLnk(files[i]);
                    if (string.IsNullOrEmpty(tg)) continue;
                    if (tg.IndexOf(".exe", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (!tg.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!File.Exists(tg)) continue;
                    r.Add(tg);
                }
            }
            catch { }
            return r;
        }

        private static bool IsShellProcess(string exe)
        {
            string n = "";
            try { n = Path.GetFileNameWithoutExtension(exe ?? ""); } catch { }
            if (string.IsNullOrEmpty(n)) return true;
            for (int i = 0; i < ShellProcs.Length; i++)
                if (string.Equals(n, ShellProcs[i], StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // 记住每个自动项的原始 exe 路径（大小写照原样，别写成全小写）
        private static Dictionary<string, string> autoExePath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // ApplicationFrameWindow 壳下面的真身窗口：整棵子树里找 Windows.UI.Core.CoreWindow
        private static IntPtr UwpCoreWindow(IntPtr frame)
        {
            IntPtr found = IntPtr.Zero;
            try
            {
                Native.EnumChildWindows(frame, delegate(IntPtr h, IntPtr l)
                {
                    if (Native.ClassName(h) == "Windows.UI.Core.CoreWindow") { found = h; return false; }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return found;
        }

        private static void AddRunningApps(List<DockEntry> list, List<string> seen, Dictionary<string, List<int>> pidsByName)
        {
            if (autoOrder.Count > 400) autoOrder.Clear();

            List<string> foundOrder = new List<string>();
            Dictionary<string, string> exeOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, IntPtr> hwndOf = new Dictionary<string, IntPtr>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> uwpName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            // 「收起来但没退出」的窗口：最小化、收进托盘、商店应用被折叠时窗口都是隐藏的。
            // 这种情况任务栏上图标还在，Dock 也得留着（用户要求：收回窗口不去掉，关掉应用才去掉），
            // 只是不给白点、点一下负责把它重新显示出来。
            Dictionary<string, IntPtr> shadowOf = new Dictionary<string, IntPtr>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> shadowSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 任务栏上「固定住」的图标（哪怕现在没打开）也一并镜像过来，排在自己 pin 的后面
            HashSet<string> present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> tbFixed = TaskbarPins();
            for (int i = 0; i < tbFixed.Count; i++)
            {
                string tp = tbFixed[i];
                if (string.IsNullOrEmpty(tp) || IsShellProcess(tp)) continue;
                string tk = tp.ToLowerInvariant();
                if (!present.Add(tk)) continue;
                exeOf[tk] = tp;
                foundOrder.Add(tk);
            }

            try
            {
                Native.EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    bool vis = Native.IsWindowVisible(h);
                    // 别的虚拟桌面上的窗口 IsWindowVisible 也是 true，但 DWM 会把它标记成 cloaked，
                    // 这种窗口任务栏上看不见，不能算「在跑」，不然白点会乱点
                    int cloaked = 0;
                    if (Native.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                    int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
                    if ((ex & Native.WS_EX_TOOLWINDOW) != 0) return true;
                    string title = Native.Title(h);
                    if (string.IsNullOrEmpty(title)) return true;
                    string cls = Native.ClassName(h);
                    if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd"
                        || cls == "NotifyIconOverflowWindow" || cls == "Windows.UI.Core.CoreWindow") return true;
                    Native.RECT rc;
                    if (!Native.GetWindowRect(h, out rc)) return true;
                    // 托盘消息窗口不是真窗口，放过它会让模拟器每个进程都冒一个图标
                    if (cls.IndexOf("TrayIconMessageWindow", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                    if (title.IndexOf("TrayIcon", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                    // 高度门槛放到 24：模拟器把游戏缩成托盘小条时只剩 160x28，
                    // 以前 100 的门槛把它挡在外面，Dock 上就看不到正在运行的游戏
                    if (rc.Right - rc.Left < 120 || rc.Bottom - rc.Top < 24) return true;

                    uint pid;
                    Native.GetWindowThreadProcessId(h, out pid);
                    if (pid == 0) return true;
                    string exe = ProcessExe((int)pid);

                    // UWP（计算器、商店、设置这些）：ApplicationFrameWindow 只是个壳，真身是它里面的
                    // Windows.UI.Core.CoreWindow。这层 CoreWindow 不一定挂在一级子窗口上，得整棵子树找，
                    // 以前只用 FindWindowEx 找一级子窗口，计算器这类就永远找不到，Dock 上什么都不出现。
                    if (cls == "ApplicationFrameWindow")
                    {
                        IntPtr core = UwpCoreWindow(h);
                        if (core != IntPtr.Zero)
                        {
                            uint cpid;
                            Native.GetWindowThreadProcessId(core, out cpid);
                            if (cpid != 0)
                            {
                                string sexe = ProcessExe((int)cpid);
                                if (!string.IsNullOrEmpty(sexe))
                                {
                                    exe = sexe;
                                    // 名字用窗口标题（「计算器」），比 CalculatorApp 好看
                                    uwpName[exe.ToLowerInvariant()] = title;
                                }
                            }
                        }
                    }

                    if (string.IsNullOrEmpty(exe)) return true;
                    // 资源管理器是壳，但它的文件窗口在任务栏上是正常图标，放行
                    if (IsShellProcess(exe) && cls != "CabinetWClass" && cls != "ExploreWClass") return true;

string key = exe.ToLowerInvariant();
                    // 同一个进程往往挂着好几个窗口：以某个 Chromium 客户端为例，就有 1241x784 的主窗口、520x720 的侧栏、
                    // 1440x646 的界面壳。以前是谁先枚举到谁算，Dock 拿到的是空壳句柄，点一下把它 show 出来，
                    // 看到的就是一块不响应、一直卡着的白板。改成按面积取最大的那个（也就是主窗口）。
                    long area = (long)(rc.Right - rc.Left) * (rc.Bottom - rc.Top);
                    if (!vis)
                    {
                        // 收起来/最小化的窗口：记个句柄备用（点击时拿它把窗口显示出来），
                        // 不算"露着窗口"，所以不给白点
                        if (!shadowSeen.Contains(key)) { shadowSeen.Add(key); shadowOf[key] = h; }
                        else
                        {
                            Native.RECT o1;
                            long a1 = 0;
                            if (Native.GetWindowRect(shadowOf[key], out o1)) a1 = (long)(o1.Right - o1.Left) * (o1.Bottom - o1.Top);
                            if (area > a1) shadowOf[key] = h;
                        }
                        return true;
                    }
                    if (hwndOf.ContainsKey(key))
                    {
                        Native.RECT o2;
                        long a2 = 0;
                        if (Native.GetWindowRect(hwndOf[key], out o2)) a2 = (long)(o2.Right - o2.Left) * (o2.Bottom - o2.Top);
                        if (area > a2) hwndOf[key] = h;
                        return true;
                    }
                    hwndOf[key] = h;
                    if (present.Add(key)) { exeOf[key] = exe; foundOrder.Add(key); }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }

            // 第一次见到就记进 autoOrder：只有「露过窗口」的应用才配有自动图标
            for (int i = 0; i < foundOrder.Count; i++)
            {
                string fk = foundOrder[i];
                if (!autoOrder.Contains(fk)) autoOrder.Add(fk);
                string fx;
                if (exeOf.TryGetValue(fk, out fx)) autoExePath[fk] = fx;
            }

            // 同一个目录里、图标又完全一样的进程其实是同一个程序（腾讯手游助手跑游戏时，
            // 主程序 GameAssist.exe 和游戏窗口 GameAssistEmulator.exe 的图标是同一张番茄，
            // Dock 上就会冒出两个一模一样的图标）。按「目录 + 图标像素哈希」分组，一组只留一个。
            Dictionary<string, string> groupBest = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < autoOrder.Count; i++)
            {
                string gk = autoOrder[i];
                string gexe;
                if (!autoExePath.TryGetValue(gk, out gexe) || string.IsNullOrEmpty(gexe)) gexe = gk;
                string group = GroupKeyOf(gexe);
                string cur;
                if (!groupBest.TryGetValue(group, out cur)) { groupBest[group] = gk; continue; }
                // 一组里优先留「正在显示窗口」的那个；都显示就留后出现的（那是真正在跑的游戏窗口）
                if (present.Contains(gk) || !present.Contains(cur)) groupBest[group] = gk;
            }
            // 有些软件把主程序和内置浏览器/服务拆在两个目录，图标却是同一张
            // （百度网盘：BaiduNetdisk.exe 在 BaiduNetdisk\，BaiduNetdiskUnite.exe 在
            //  BaiduNetdisk\module\BrowserEngine\，图标都是那片蓝云），只按「目录 + 图标」
            // 分组分不开，Dock 上就排了两个一样的。这里再做一轮：图标完全相同 + exe 名字互为
            // 前缀（BaiduNetdisk 是 BaiduNetdiskUnite 的前缀），就当同一个程序合掉。
            try
            {
                List<string> reps = new List<string>(groupBest.Values);
                Dictionary<int, List<string>> byHash = new Dictionary<int, List<string>>();
                Dictionary<string, string> redirect = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < reps.Count; i++)
                {
                    string gk = reps[i];
                    string gexe;
                    if (!autoExePath.TryGetValue(gk, out gexe) || string.IsNullOrEmpty(gexe)) continue;
                    int hh = IconPixelHash(gexe);
                    string nm = "";
                    try { nm = Path.GetFileNameWithoutExtension(gexe) ?? ""; } catch { }
                    if (nm.Length < 4) continue;
                    List<string> bucket;
                    if (!byHash.TryGetValue(hh, out bucket)) { bucket = new List<string>(); byHash[hh] = bucket; }
                    string merged = null;
                    for (int j = 0; j < bucket.Count; j++)
                    {
                        string oexe;
                        if (!autoExePath.TryGetValue(bucket[j], out oexe) || string.IsNullOrEmpty(oexe)) continue;
                        string on = "";
                        try { on = Path.GetFileNameWithoutExtension(oexe) ?? ""; } catch { }
                        if (SameFamily(nm, on)) { merged = bucket[j]; break; }
                    }
                    if (merged == null) { bucket.Add(gk); continue; }
                    // 跟第一轮一个道理：能唤醒窗口的那个才是该留下的
                    if (present.Contains(gk) || !present.Contains(merged))
                    {
                        bucket[bucket.IndexOf(merged)] = gk;
                        redirect[merged] = gk;
                    }
                    else redirect[gk] = merged;
                }
                if (redirect.Count > 0)
                {
                    List<string> ks = new List<string>(groupBest.Keys);
                    for (int i = 0; i < ks.Count; i++)
                    {
                        string target;
                        if (redirect.TryGetValue(groupBest[ks[i]], out target)) groupBest[ks[i]] = target;
                    }
                }
            }
            catch { }

            // 要不要留在 Dock 上看的是「进程还在不在」，不看窗口：
            // 窗口收起（最小化、点叉收进托盘）都还算连着，只有 App 真退出才消失
            List<string> dead = new List<string>();
            for (int i = 0; i < autoOrder.Count; i++)
            {
                string key = autoOrder[i];
                string exe;
                if (!autoExePath.TryGetValue(key, out exe) || string.IsNullOrEmpty(exe)) exe = key;

                // 以任务栏为准：这一轮还枚举得到它的窗口就留着（最小化也算在），
                // 窗口真关掉或者收进托盘、任务栏上没这个图标了，就从 Dock 上摘掉
                bool alive = present.Contains(key) || shadowSeen.Contains(key);
                if (!alive) { dead.Add(key); continue; }
                if (seen.Contains(key)) continue;          // 已经固定在 Dock 上的不重复

                // 同组里只让被选中的那个出现，其余记下来不重复画
                if (groupBest.Count > 0)
                {
                    string best;
                    if (groupBest.TryGetValue(GroupKeyOf(exe), out best)
                        && !string.Equals(best, key, StringComparison.OrdinalIgnoreCase)) { seen.Add(key); continue; }
                }

                // 同一个应用换个目录就别再加一个：有些软件固定的启动器是
                // Application\Doubao.exe，真正跑的进程在 Application\app\Doubao.exe，
                // 只比完整路径会当成两个应用，Dock 上就冒出两个一样的图标。
                // 这里改成比 exe 文件名（Dock 上显示的名字本来也是它）。
                string fname = "";
                try { fname = Path.GetFileName(exe) ?? ""; } catch { }
                bool sameApp = false;
                if (fname.Length > 0)
                {
                    for (int j = 0; j < list.Count; j++)
                    {
                        string have = "";
                        try { have = Path.GetFileName(list[j].Exe ?? "") ?? ""; } catch { }
                        if (have.Length > 0 && string.Equals(have, fname, StringComparison.OrdinalIgnoreCase)) { sameApp = true; break; }
                    }
                }
                if (sameApp) { seen.Add(key); continue; }   // 记下来，省得每轮都重算

                DockEntry e = new DockEntry();
                e.Exe = exe;
                e.Auto = true;
                IntPtr hw;
                if (hwndOf.TryGetValue(key, out hw) && hw != IntPtr.Zero) { e.Hwnd = hw; e.Visible = true; }
                else if (shadowOf.TryGetValue(key, out hw) && hw != IntPtr.Zero) { e.Hwnd = hw; }   // 收起来了，白点不亮
                e.Running = e.Visible;   // 只在真开着窗口时点白点，后台进程不算
                e.Meta = CustomMeta(exe);
                string un;
                if (uwpName.TryGetValue(key, out un) && !string.IsNullOrEmpty(un)) e.Meta.Name = un;
                seen.Add(key);
                list.Add(e);
            }
            for (int i = 0; i < dead.Count; i++) { autoOrder.Remove(dead[i]); autoExePath.Remove(dead[i]); }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] hIcon, IntPtr[] pIconId, uint nIcons, uint flags);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);

        private static Dictionary<string, int> iconHashCache = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        // 取 exe 图标的像素指纹：同一张图（哪怕换了文件名）算出来的值一样
        private static int IconPixelHash(string exe)
        {
            int h;
            if (iconHashCache.TryGetValue(exe ?? "", out h)) return h;
            h = 0;
            try
            {
                IntPtr[] hs = new IntPtr[1];
                IntPtr[] ids = new IntPtr[1];
                uint n = PrivateExtractIcons(exe, 0, 32, 32, hs, ids, 1, 0);
                if (n > 0 && hs[0] != IntPtr.Zero)
                {
                    try
                    {
                        using (Icon ico = Icon.FromHandle(hs[0]))
                        using (Bitmap src = ico.ToBitmap())
                        using (Bitmap sm = new Bitmap(src, new Size(8, 8)))
                        {
                            unchecked
                            {
                                h = 17;
                                for (int y = 0; y < 8; y++)
                                    for (int x = 0; x < 8; x++)
                                    {
                                        Color c = sm.GetPixel(x, y);
                                        h = h * 31 + c.R; h = h * 31 + c.G; h = h * 31 + c.B; h = h * 31 + c.A;
                                    }
                            }
                        }
                    }
                    catch { h = 0; }
                    finally { try { DestroyIcon(hs[0]); } catch { } }
                }
            }
            catch { h = 0; }
            // 取不到图标就别跟别人凑一组，否则同目录的程序会全被合成一个
            if (h == 0) { try { h = exe.ToLowerInvariant().GetHashCode(); } catch { h = 1; } }
            if (iconHashCache.Count > 400) iconHashCache.Clear();
            iconHashCache[exe ?? ""] = h;
            return h;
        }

// 两个 exe 是不是同一款软件拆出来的：名字互为前缀（忽略大小写），短的那个至少 4 个字符
        // 防止 QQ 和 QQMusic 这种只是撞了名字开头、其实是两个产品的被误合
        private static bool SameFamily(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            string x = a.ToLowerInvariant(), y = b.ToLowerInvariant();
            if (x == y) return true;
            string sh = x.Length < y.Length ? x : y;
            string lo = x.Length < y.Length ? y : x;
            if (sh.Length < 4) return false;
            return lo.StartsWith(sh, StringComparison.Ordinal);
        }

        private static string GroupKeyOf(string exe)
        {
            string dir = "";
            try { dir = (Path.GetDirectoryName(exe) ?? "").ToLowerInvariant(); } catch { }
            return dir + "|" + IconPixelHash(exe).ToString();
        }

        // 系统项：Dock 上不挂 exe，直接开开始菜单 / 此电脑 / 回收站
        public const string SPEC_START = "::start";
        public const string SPEC_COMPUTER = "::computer";
        public const string SPEC_RECYCLE = "::recyclebin";
        public const string SPEC_SETTINGS = "::settings";
        public const string SPEC_EXPLORER = "::explorer";

        public static bool IsSpecial(string pin)
        {
            return !string.IsNullOrEmpty(pin) && pin.StartsWith("::", StringComparison.Ordinal);
        }

        public static AppMeta SpecialMeta(string pin)
        {
            AppMeta m = new AppMeta();
            m.Color = "#5A84F0";
            m.Procs = new string[0];
            string q = (pin ?? "").ToLowerInvariant();
            if (q == SPEC_START) { m.Key = "sp:start"; m.Name = "开始"; }
            else if (q == SPEC_COMPUTER) { m.Key = "sp:computer"; m.Name = "此电脑"; }
            else if (q == SPEC_RECYCLE)
            {
                // 回收站空/满两张图不一样，缓存键里带上状态才会跟着刷新
                m.Key = "sp:recycle:" + (RecycleEmpty() ? "empty" : "full");
                m.Name = "回收站";
            }
            else if (q == SPEC_SETTINGS) { m.Key = "sp:settings"; m.Name = "设置"; }
            else if (q == SPEC_EXPLORER) { m.Key = "sp:explorer"; m.Name = "文件资源管理器"; }
            else { m.Key = "sp:unknown"; m.Name = "系统项"; }
            return m;
        }

        public static bool RecycleEmpty()
        {
            return RecycleCount() <= 0;
        }

        // 回收站里还剩几项；查不到返回 -1
        public static long RecycleCount()
        {
            try
            {
                Native.SHQUERYRBINFO info = new Native.SHQUERYRBINFO();
                info.cbSize = Marshal.SizeOf(typeof(Native.SHQUERYRBINFO));
                int hr = Native.SHQueryRecycleBin(null, ref info);
                if (hr != 0) return -1;
                return info.i64NumItems;
            }
            catch { return -1; }
        }

        // 自定义应用的展示信息：名字取 exe 文件名，图标后面直接从 exe 里抠
        public static AppMeta CustomMeta(string exe)
        {
            AppMeta m = new AppMeta();
            m.Key = "custom";
            m.Name = Path.GetFileNameWithoutExtension(exe ?? "");
            if (string.IsNullOrEmpty(m.Name)) m.Name = "应用";
            m.Color = "#5A84F0";
            m.Procs = new string[0];

            // 拖进来的如果就是微信/QQ/企业微信/飞书/钉钉，记成它们自己的身份：
            // 点图标才会走「程序自带的打开主窗口快捷键」，窗口自己弹出来；
            // 否则只能替用户去点右下角托盘，看着就像从缩小栏里翻出来的。
            string kk = KnownKey(exe);
            if (kk != "")
            {
                m.Key = kk;
                if (kk == "wechat") { m.Name = "微信"; m.Color = "#07C160"; }
                else if (kk == "wecom") { m.Name = "企业微信"; m.Color = "#0082EF"; }
                else if (kk == "feishu") { m.Name = "飞书"; m.Color = "#3370FF"; }
                else if (kk == "dingtalk") { m.Name = "钉钉"; m.Color = "#0089FF"; }
                else if (kk == "qq") { m.Name = "QQ"; m.Color = "#12B7F5"; }
            }
            return m;
        }

        // exe 文件名 → 内置那五家的 key；认不出来返回空
        public static string KnownKey(string exe)
        {
            string p = "";
            try { p = Path.GetFileNameWithoutExtension(exe ?? ""); } catch { }
            if (string.IsNullOrEmpty(p)) return "";
            if (p.Equals("Weixin", StringComparison.OrdinalIgnoreCase) || p.Equals("WeChat", StringComparison.OrdinalIgnoreCase)) return "wechat";
            if (p.Equals("WXWork", StringComparison.OrdinalIgnoreCase) || p.Equals("WXWorkApp", StringComparison.OrdinalIgnoreCase)
                || p.Equals("WeWork", StringComparison.OrdinalIgnoreCase) || p.Equals("wxwork", StringComparison.OrdinalIgnoreCase)) return "wecom";
            if (p.Equals("Feishu", StringComparison.OrdinalIgnoreCase) || p.Equals("Lark", StringComparison.OrdinalIgnoreCase)
                || p.Equals("LarkShell", StringComparison.OrdinalIgnoreCase)) return "feishu";
            if (p.Equals("DingTalk", StringComparison.OrdinalIgnoreCase) || p.Equals("Dingtalk", StringComparison.OrdinalIgnoreCase)
                || p.Equals("DingDing", StringComparison.OrdinalIgnoreCase)) return "dingtalk";
            if (p.Equals("QQ", StringComparison.OrdinalIgnoreCase) || p.Equals("QQNT", StringComparison.OrdinalIgnoreCase)) return "qq";
            return "";
        }

        // 给一家应用挑一个窗口：优先「露出来的普通窗口」，没有再留个隐藏句柄给唤起逻辑用
        private static void PickWindow(DockEntry e, List<int> pids)
        {
            try
            {
                Native.EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    uint pid;
                    Native.GetWindowThreadProcessId(h, out pid);
                    if (!pids.Contains((int)pid)) return true;
                    string title = Native.Title(h);
                    if (string.IsNullOrEmpty(title)) return true;
                    string cls = Native.ClassName(h);
                    if (cls == "Shell_TrayWnd" || cls == "Progman" || cls == "WorkerW" || cls == "NotifyIconOverflowWindow") return true;
                    int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
                    if ((ex & Native.WS_EX_TOOLWINDOW) != 0) return true;

                    bool vis = Native.IsWindowVisible(h);
                    if (vis)
                    {
                        if (!e.Visible) { e.Hwnd = h; e.Visible = true; }
                    }
                    else if (e.Hwnd == IntPtr.Zero) e.Hwnd = h;
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
        }
    }

    public class DockForm : Form
    {
        private List<DockEntry> entries = new List<DockEntry>();
        private int size = 48;
        private int gap = 8;
        private int padBottom = 12;
        private int dotBand = 9;
        private int outer = 18;
        private int hover = -1;
        private Bitmap canvas;
        // 阴影 + 玻璃面板这些很贵的图层只在尺寸/数量/顺序/背景变了时重画，其余帧直接贴上去
        private Bitmap panelLayer;
        private string panelSig = "";
        private int plW = -1, plH = -1, plSize = -1, plVersion = -1;
        private int backdropVersion = 0;        private IntPtr bgFore;
        private int bgTick;
        private Bitmap frameBuf;
        private Bitmap backdrop;
        private Timer poll, track;
        private bool autoHide;
        private int bottomGap = 8;   // Dock 离屏幕底边留多少
        private int baseY;
        private bool appBarOn;      // 是否已经把自己登记成系统应用栏
        private int appBarBottom;   // 应用栏占据区的底边，变了才写日志
        private bool fullscreenNow; // 当前是不是有全屏窗口（全屏时 Dock 一律收起，只靠贴边唤出）
        private IntPtr fsHwnd = IntPtr.Zero;  // 认住的那个全屏窗口，防止释放应用栏的瞬间来回翻转
        private bool hideTaskbar;            // 设置里勾了「隐藏任务栏」
        private int taskbarTick;             // 守护计数：隔几拍确认任务栏还藏着
        private ContextMenuStrip menu;
        private Config cfgRef;
        private int pressIndex = -1;
        private int dragIndex = -1;
        private bool dragMoved;
        private Point pressPoint;
        private IntPtr fgAtDown = IntPtr.Zero;   // 按下 Dock 那一瞬间的前台窗口
        private IntPtr lastForeignFg = IntPtr.Zero;  // 最近一个「不是冒泡自己」的前台窗口

        public DockForm(Config cfg)
        {
            size = Math.Max(32, Math.Min(72, cfg.DockSize));
            autoHide = cfg.DockAutoHide;
            hideTaskbar = cfg.DockHideTaskbar;
            bottomGap = Math.Max(0, Math.Min(300, cfg.DockBottom));
            cfgRef = cfg;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.Black;
            Font = new Font("Microsoft YaHei UI", 9f);
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);

            menu = new ContextMenuStrip();
            menu.ShowImageMargin = false;

            // 拖 exe / 快捷方式进来 = 加进 Dock（自己挑的应用，不再限定那五家）
            AllowDrop = true;
            DragEnter += delegate(object s, DragEventArgs de)
            {
                de.Effect = HasDroppable(de.Data) ? DragDropEffects.Copy : DragDropEffects.None;
            };
            DragOver += delegate(object s, DragEventArgs de)
            {
                de.Effect = HasDroppable(de.Data) ? DragDropEffects.Copy : DragDropEffects.None;
            };
            DragDrop += delegate(object s, DragEventArgs de)
            {
                try
                {
                    if (de.Data == null || !de.Data.GetDataPresent(DataFormats.FileDrop)) return;
                    string[] files = (string[])de.Data.GetData(DataFormats.FileDrop);
                    if (files == null) return;
                    for (int i = 0; i < files.Length; i++) AddPin(files[i]);
                }
                catch (Exception ex) { Log.Write("Dock 拖放失败：" + ex.Message); }
            };

            RefreshApps();
            BuildTimers();
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { Native.DragAcceptFiles(Handle, true); } catch { }
        }

        // 构造里排过一次布局，那会儿窗口句柄还没建，登记不了应用栏，
        // 真正显示出来之后再补一次
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try { Relayout(); } catch (Exception ex) { Log.Write("Dock 首次布局失败：" + ex.Message); }
            if (hideTaskbar) SetTaskbar(false);
            else SetTaskbar(true);   // 上次可能被强杀、任务栏没来得及放回来，顺手恢复
        }

        // 资源管理器拖文件过来走的是老式 WM_DROPFILES；OLE 那条路在上面 AllowDrop 里
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0233)   // WM_DROPFILES
            {
                try
                {
                    IntPtr hDrop = m.WParam;
                    uint n = Native.DragQueryFile(hDrop, 0xFFFFFFFF, IntPtr.Zero, 0);
                    for (uint i = 0; i < n; i++)
                    {
                        uint len = Native.DragQueryFile(hDrop, i, IntPtr.Zero, 0);
                        StringBuilder sb = new StringBuilder((int)len + 2);
                        Native.DragQueryFile(hDrop, i, sb, (uint)sb.Capacity);
                        AddPin(sb.ToString());
                    }
                }
                catch (Exception ex) { Log.Write("Dock 接收拖放失败：" + ex.Message); }
                finally { try { Native.DragFinish(m.WParam); } catch { } }
                return;
            }
            base.WndProc(ref m);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        private void BuildTimers()
        {
            poll = new Timer();
            // 自动模式下要「关掉窗口就消失」，扫得勤一点
            poll.Interval = (cfgRef != null && cfgRef.DockAuto) ? 700 : 1500;
            poll.Tick += delegate { try { RefreshApps(); } catch { } };
            poll.Start();

            track = new Timer();
            track.Interval = 150;
            track.Tick += delegate { try { TrackForeground(); } catch { } try { Track(); } catch { } };
            track.Start();

            // 启动那一两帧偶尔会画在屏幕外或发不出来，补画一次兜底，
            // 不然 Dock 明明在跑却看不见
            Timer kick = new Timer();
            kick.Interval = 320;
            kick.Tick += delegate
            {
                try
                {
                    kick.Stop(); kick.Dispose();
                    Relayout();
                    Log.Write("Dock 补画完成 " + Width + "x" + Height + " 可见=" + Visible);
                }
                catch (Exception ex) { Log.Write("Dock 补画失败：" + ex.Message); }
            };
            kick.Start();
        }

        public void CloseNow()
        {
            // 先把自己藏起来：紧接着新建的那条 Dock 要抓「自己身后」的桌面，
            // 不藏的话会把旧 Dock 一起抓进去，毛玻璃底就带着上一层图标的残影。
            if (hideTaskbar) { hideTaskbar = false; SetTaskbar(true); }
            RemoveAppBar();   // 关掉前先把占的工作区还回去
            try { Visible = false; } catch { }
            try { if (poll != null) { poll.Stop(); poll.Dispose(); poll = null; } } catch { }
            try { if (track != null) { track.Stop(); track.Dispose(); track = null; } } catch { }
            try { if (!IsDisposed) Close(); } catch { }
        }

        // 重新扫一遍（固定的 + 正在跑的）；列表变了才重排布局
        public void RefreshApps()
        {
            // 正按着图标拖的时候别刷新：否则 1.5 秒一轮的轮询会把刚换好的顺序按 config 还原回去
            if (dragIndex >= 0) return;

            bool autoMode = cfgRef != null && cfgRef.DockAuto;
            if (poll != null) poll.Interval = autoMode ? 700 : 1500;
            List<DockEntry> now = DockScan.Build(cfgRef != null ? cfgRef.DockPins : null, autoMode);
            bool changed = now.Count != entries.Count;
            if (!changed)
            {
                for (int i = 0; i < now.Count; i++)
                    if (!string.Equals(now[i].Exe, entries[i].Exe, StringComparison.OrdinalIgnoreCase)) { changed = true; break; }
            }
            if (!changed)
            {
                for (int i = 0; i < now.Count; i++)
                    if (now[i].Visible != entries[i].Visible) { changed = true; break; }
            }
            // 白点（在不在跑）和回收站空满这类状态也要触发重画，否则不会自己更新
            if (!changed)
            {
                for (int i = 0; i < now.Count; i++)
                {
                    if (now[i].Running != entries[i].Running) { changed = true; break; }
                    string k1 = now[i].Meta != null ? (now[i].Meta.Key ?? "") : "";
                    string k2 = entries[i].Meta != null ? (entries[i].Meta.Key ?? "") : "";
                    if (k1 != k2) { changed = true; break; }
                }
            }
            entries = now;

            // 一个都没固定时也留一条「把应用拖到这里」的细胶囊，否则没地方往里拖
            // 尺寸对不上就重新排（空的时候 changed 恒为 false，只看 changed 会停在默认 300x300）
            int wantH = entries.Count == 0 ? 40 : (int)(size * 1.5) + dotBand + padBottom;
            int wantW = entries.Count == 0 ? 208 : Math.Max(150, outer * 2 + entries.Count * size + Math.Max(0, entries.Count - 1) * gap);
            // 什么都没变就别重画：以前每 700ms 无条件重绘整条 Dock，白烧 CPU
            bool sizeDirty = Bounds.Width != wantW || Bounds.Height != wantH;
            if (sizeDirty) Relayout();
            else if (changed) { Render(); ApplyWindow(); }
            if ((autoHide || fullscreenNow) && !Visible) return;
            if (!Visible) Visible = true;
        }

        private void Relayout()
        {
            int n = entries.Count;
            int h = n == 0 ? 40 : (int)(size * 1.5) + dotBand + padBottom;
            int w = n == 0 ? 208 : Math.Max(150, outer * 2 + n * size + Math.Max(0, n - 1) * gap);
            // 定位一律按整块屏幕算：登记应用栏之后 WorkingArea 会变小，
            // 再拿 WorkingArea 去算就会越算越高
            Rectangle sb = Screen.PrimaryScreen.Bounds;
            int availBottom;
            if (autoHide || fullscreenNow || hideTaskbar)
            {
                // 自动隐藏、全屏、或者任务栏被藏起来时不占地方：
                // 后两种情况下 Dock 要能贴着屏幕最底边，所以按屏幕底算
                // （任务栏藏了但系统还替它占着 42px，登记应用栏只会被顶到半空）
                RemoveAppBar();
                availBottom = (fullscreenNow || hideTaskbar) ? sb.Bottom : Screen.PrimaryScreen.WorkingArea.Bottom;
            }
            else availBottom = ReserveAppBar(h);
            baseY = availBottom - h - bottomGap;
            if (baseY < sb.Top) baseY = sb.Top;
            Bounds = new Rectangle(sb.Left + (sb.Width - w) / 2, baseY, w, h);
            CaptureBackdrop();
            Render();
            ApplyWindow();
        }

        // 把 Dock 占的这条登记成系统应用栏：工作区随之缩小，
        // 窗口最大化就不压在 Dock 上了
        private int ReserveAppBar(int h)
        {
            Rectangle sb = Screen.PrimaryScreen.Bounds;
            try
            {
                if (!IsHandleCreated) return sb.Bottom;
                Native.APPBARDATA abd = new Native.APPBARDATA();
                abd.cbSize = Marshal.SizeOf(typeof(Native.APPBARDATA));
                abd.hWnd = Handle;
                if (!appBarOn)
                {
                    Native.SHAppBarMessage(Native.ABM_NEW, ref abd);
                    appBarOn = true;
                }
                int want = h + Math.Max(0, bottomGap);
                abd.uEdge = Native.ABE_BOTTOM;
                abd.rc.Left = sb.Left;
                abd.rc.Right = sb.Right;
                abd.rc.Top = sb.Bottom - want;
                abd.rc.Bottom = sb.Bottom;
                Native.SHAppBarMessage(Native.ABM_QUERYPOS, ref abd);   // 让开任务栏和其它应用栏
                if (hideTaskbar && abd.rc.Bottom < sb.Bottom)
                {
                    // 任务栏被藏起来了，系统却还替它占着 42px：这时候再按它让位，
                    // Dock 会被顶到半空、下面留一截空桌面，所以直接按屏幕最底边算
                    abd.rc.Bottom = sb.Bottom;
                }
                if (abd.rc.Bottom - abd.rc.Top < want) abd.rc.Top = abd.rc.Bottom - want;
                abd.rc.Left = sb.Left;
                abd.rc.Right = sb.Right;
                Native.SHAppBarMessage(Native.ABM_SETPOS, ref abd);
                if (abd.rc.Bottom != appBarBottom)
                {
                    appBarBottom = abd.rc.Bottom;
                    Log.Write("Dock 应用栏已登记，底边=" + abd.rc.Bottom + "，桌面工作区已让它让出 " + want + "px");
                }
                return abd.rc.Bottom;
            }
            catch (Exception ex)
            {
                Log.Write("Dock 应用栏登记失败：" + ex.Message);
                return sb.Bottom;
            }
        }

        private void RemoveAppBar()
        {
            if (!appBarOn) return;
            try
            {
                Native.APPBARDATA abd = new Native.APPBARDATA();
                abd.cbSize = Marshal.SizeOf(typeof(Native.APPBARDATA));
                abd.hWnd = Handle;
                Native.SHAppBarMessage(Native.ABM_REMOVE, ref abd);
            }
            catch { }
            appBarOn = false;
            Log.Write("Dock 应用栏已释放");
        }

        // 抓一次自己身后那块桌面，模糊后当毛玻璃底
        private void CaptureBackdrop()
        {
            backdropVersion++;   // 背景换了，面板底图得重画
            try
            {
                if (backdrop != null) { backdrop.Dispose(); backdrop = null; }
                int w = Width, h = Height;
                if (w <= 0 || h <= 0) return;
                int gx = Left, gy = Top;
                // 这块区域现在被自己挡着，直接抓屏会把自己的旧影像一起抓进去，
                // 面板里就透出「之前那一版 Dock」的影子。先挪到屏幕外、等一帧合成，
                // 抓完再挪回来。
                bool moved = Visible && IsHandleCreated;
                if (moved)
                {
                    Native.SetWindowPos(Handle, IntPtr.Zero, -20000, -20000, 0, 0, 0x0015); // NOSIZE|NOZORDER|NOACTIVATE
                    Native.DwmFlush();
                    Thread.Sleep(8);
                    Native.DwmFlush();
                }
                IntPtr screenDc = Native.GetDC(IntPtr.Zero);
                IntPtr memDc = Native.CreateCompatibleDC(screenDc);
                IntPtr hBmp = Native.CreateCompatibleBitmap(screenDc, w, h);
                IntPtr old = Native.SelectObject(memDc, hBmp);
                bool grabbed = Native.BitBlt(memDc, 0, 0, w, h, screenDc, gx, gy, Native.SRCCOPY);
                if (moved) Native.SetWindowPos(Handle, IntPtr.Zero, gx, gy, 0, 0, 0x0015);
                if (!grabbed) return;
                using (Bitmap raw = Image.FromHbitmap(hBmp))
                {
                    int sw = Math.Max(4, w / 10), sh = Math.Max(4, h / 10);
                    using (Bitmap small = new Bitmap(sw, sh, PixelFormat.Format32bppPArgb))
                    using (Bitmap blur = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
                    {
                        using (Graphics g = Graphics.FromImage(small))
                        {
                            g.CompositingMode = CompositingMode.SourceCopy;
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(raw, new Rectangle(0, 0, sw, sh));
                        }
                        using (Graphics g = Graphics.FromImage(blur))
                        {
                            g.CompositingMode = CompositingMode.SourceCopy;
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(small, new Rectangle(0, 0, w, h));
                        }
                        backdrop = blur.Clone(new Rectangle(0, 0, w, h), PixelFormat.Format32bppPArgb);
                    }
                }
                if (old != IntPtr.Zero) Native.SelectObject(memDc, old);
                if (hBmp != IntPtr.Zero) Native.DeleteObject(hBmp);
                Native.DeleteDC(memDc);
                Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
            catch { }
        }

        private static GraphicsPath Round(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            int d = Math.Max(1, radius * 2);
            if (d > r.Height) d = r.Height;
            if (d > r.Width) d = r.Width;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        private double ScaleAt(int i)
        {
            if (hover < 0) return 1.0;
            int d = Math.Abs(i - hover);
            if (d == 0) return 1.42;
            if (d == 1) return 1.16;
            return 1.0;
        }


        private void Render()
        {
            if (Width <= 0 || Height <= 0) return;
            long t0 = Clock.Ms;
            const int SS = 2;
            int bw = Width * SS, bh = Height * SS;
            if (frameBuf == null || frameBuf.Width != bw || frameBuf.Height != bh)
            {
                if (frameBuf != null) frameBuf.Dispose();
                frameBuf = new Bitmap(bw, bh, PixelFormat.Format32bppPArgb);
            }

            // 先把每个图标的中心算出来，分隔线和点击命中都吃这一份
            int baseBottom = Height - padBottom - dotBand;
            if (centers.Length != entries.Count) centers = new int[entries.Count];
            for (int i = 0; i < entries.Count; i++)
                centers[i] = (Width - (entries.Count * size + Math.Max(0, entries.Count - 1) * gap)) / 2
                             + i * (size + gap) + size / 2;

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < entries.Count; i++) sb.Append(entries[i].Special ?? entries[i].Exe).Append('|');
            string sig = sb.ToString();

            bool panelDirty = panelLayer == null || plW != Width || plH != Height || plSize != size
                              || plVersion != backdropVersion || sig != panelSig;
            if (panelDirty)
            {
                if (panelLayer != null) panelLayer.Dispose();
                panelLayer = new Bitmap(bw, bh, PixelFormat.Format32bppPArgb);
                using (Graphics pg = Graphics.FromImage(panelLayer))
                {
                    pg.SmoothingMode = SmoothingMode.AntiAlias;
                    pg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    pg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    pg.Clear(Color.Transparent);
                    pg.ScaleTransform(SS, SS);
                    DrawPanel(pg);
                }
                plW = Width; plH = Height; plSize = size; plVersion = backdropVersion; panelSig = sig;
            }

            using (Graphics g = Graphics.FromImage(frameBuf))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                g.ScaleTransform(SS, SS);

                // 底图 1:1 贴上去，不缩放
                g.DrawImage(panelLayer, new Rectangle(0, 0, Width, Height));

                for (int i = 0; i < entries.Count; i++)
                {
                    DockEntry e = entries[i];
                    double s = ScaleAt(i);
                    int sz = (int)Math.Round(size * s);
                    Rectangle ir = new Rectangle(centers[i] - sz / 2, baseBottom - sz, sz, sz);

                    Image img = AppIcons.Get(e.Meta.Key, e.Exe, size * 2, (int)(size * 2 * 0.225));
                    if (img != null)
                    {
                        // 图标一律全亮，不按「在不在跑」压暗
                        g.DrawImage(img, ir);
                    }

                    // 只在「进程在跑」的图标下面点一颗白点，没跑的不点
                    if (e.Running)
                    {
                        int dy = Height - padBottom - 4;
                        using (SolidBrush sh = new SolidBrush(Color.FromArgb(60, 40, 44, 52)))
                            g.FillEllipse(sh, centers[i] - 3, dy - 1, 7, 7);
                        using (SolidBrush db = new SolidBrush(Color.FromArgb(245, 255, 255, 255)))
                            g.FillEllipse(db, centers[i] - 2.5f, dy, 5f, 5f);
                    }
                }
            }

            if (canvas == null || canvas.Width != Width || canvas.Height != Height)
            {
                if (canvas != null) canvas.Dispose();
                canvas = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
            }
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(frameBuf, new Rectangle(0, 0, Width, Height));
            }
            long cost = Clock.Ms - t0;
            if (cost > 12) Log.Write("Dock 渲染耗时 " + cost + "ms（条目 " + entries.Count + "）");
            if (Environment.GetEnvironmentVariable("BUBBLE_DUMP") == "1")
            {
                try { canvas.Save(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dock-canvas.png"), System.Drawing.Imaging.ImageFormat.Png); Log.Write("已导出 canvas " + canvas.Width + "x" + canvas.Height); }
                catch (Exception ex) { Log.Write("导出 canvas 失败：" + ex.Message); }
            }
        }

        // 软阴影 + 毛玻璃面板 + 空态提示 + 系统项与应用的竖线，只画一次进缓存
        private void DrawPanel(Graphics g)
        {
            Rectangle panel = new Rectangle(1, 1, Width - 2, Height - 2);
            int radius = (int)((size * 0.5) + dotBand / 2);

            for (int i = 12; i >= 1; i--)
            {
                int a = (int)(9.0 * (1.0 - i / 12.0));
                if (a <= 0) continue;
                using (GraphicsPath sp = Round(new Rectangle(1 - i / 2, 1 - i / 2 + 3, Width - 2 + i, Height - 2 + i), radius + i / 2))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(a, 0, 0, 0)))
                    g.FillPath(sb, sp);
            }

            using (GraphicsPath pp = Round(panel, radius))
            {
                if (backdrop != null)
                    using (TextureBrush tb = new TextureBrush(backdrop, WrapMode.Clamp))
                        g.FillPath(tb, pp);
                using (LinearGradientBrush lb = new LinearGradientBrush(panel,
                    Color.FromArgb(172, 255, 255, 255), Color.FromArgb(136, 232, 236, 244), LinearGradientMode.Vertical))
                    g.FillPath(lb, pp);
                using (Pen pen = new Pen(Color.FromArgb(150, 255, 255, 255), 1f))
                    g.DrawPath(pen, pp);
            }

            if (entries.Count == 0)
            {
                using (Font f = new Font("Microsoft YaHei UI", 8.5f))
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(150, 92, 96, 108)))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString("把应用拖到这里", f, tb, new RectangleF(0, 0, Width, Height), sf);
                }
            }

            // 系统项（开始键 / 此电脑 / 回收站）和后面的应用之间竖一条分隔线
            int baseBottom = Height - padBottom - dotBand;
            for (int i = 0; i + 1 < entries.Count; i++)
            {
                if (string.IsNullOrEmpty(entries[i].Special) == string.IsNullOrEmpty(entries[i + 1].Special)) continue;
                int lx = centers[i] + size / 2 + gap / 2;
                int lh = (int)Math.Round(size * 0.56);
                int ly = baseBottom - (size + lh) / 2;
                using (Pen shade = new Pen(Color.FromArgb(46, 40, 44, 52), 1.2f))
                using (Pen light = new Pen(Color.FromArgb(150, 255, 255, 255), 1.8f))
                {
                    g.DrawLine(light, lx, ly, lx, ly + lh);
                    g.DrawLine(shade, lx + 1.2f, ly, lx + 1.2f, ly + lh);
                }
            }
        }

        private void ApplyWindow()
        {
            if (canvas == null || !IsHandleCreated) return;
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr hBmp = IntPtr.Zero;
            IntPtr old = IntPtr.Zero;
            try
            {
                hBmp = canvas.GetHbitmap(Color.FromArgb(0));
                old = Native.SelectObject(memDc, hBmp);
                Native.POINT ptDst = new Native.POINT(Left, Top);
                Native.SIZE sz = new Native.SIZE(Width, Height);
                Native.POINT ptSrc = new Native.POINT(0, 0);
                Native.BLENDFUNCTION bf = new Native.BLENDFUNCTION();
                bf.BlendOp = Native.AC_SRC_OVER;
                bf.BlendFlags = 0;
                bf.SourceConstantAlpha = 255;
                bf.AlphaFormat = Native.AC_SRC_ALPHA;
                Native.UpdateLayeredWindow(Handle, screenDc, ref ptDst, ref sz, memDc, ref ptSrc, 0, ref bf, Native.ULW_ALPHA);
            }
            catch (Exception ex) { Log.Write("Dock 绘制失败：" + ex.Message); }
            finally
            {
                if (old != IntPtr.Zero) Native.SelectObject(memDc, old);
                if (hBmp != IntPtr.Zero) Native.DeleteObject(hBmp);
                Native.DeleteDC(memDc);
                Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        // 每次画的时候把每个图标的中心记下来，点哪儿就认哪个图标，
        // 不用再拿公式反推（hover 放大时窗口重排会让公式和画面差一格）
        private int[] centers = new int[0];

        private int HitIndex(Point p)
        {
            if (centers.Length != entries.Count || centers.Length == 0) return -1;
            int best = -1, bestD = int.MaxValue;
            for (int i = 0; i < centers.Length; i++)
            {
                int d = Math.Abs(p.X - centers[i]);
                if (d < bestD) { bestD = d; best = i; }
            }
            int lim = (size + gap) / 2 + 2;
            return bestD <= lim ? best : -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = HitIndex(e.Location);

            // 按住图标左右拖 = 直接换位置，松手就存
            if (dragIndex >= 0 && (Control.MouseButtons & MouseButtons.Left) != 0)
            {
                // 只有真的挪到另一个图标上才算拖拽：手指微抖一下不该把点击吞掉
                int to = HitIndex(e.Location);
                if (to >= 0 && to != dragIndex && Math.Abs(e.X - pressPoint.X) + Math.Abs(e.Y - pressPoint.Y) > 3)
                {
                    dragMoved = true;
                    MoveEntry(dragIndex, to);
                    dragIndex = to;
                    h = to;
                }
            }

            if (h != hover) { hover = h; Render(); ApplyWindow(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover != -1) { hover = -1; Render(); ApplyWindow(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right)
            {
                // 菜单要往上弹：Dock 贴着屏幕底边，往下弹会被屏幕切掉
                try
                {
                    BuildMenu(entries[HitIndex(e.Location) < 0 ? 0 : HitIndex(e.Location)]);
                    Activate();
                    Point sp = PointToScreen(new Point(e.X, e.Y));
                    int mh = menu.GetPreferredSize(Size.Empty).Height;
                    if (mh <= 0) mh = 80;
                    menu.Show(new Point(sp.X, sp.Y - mh - 8));
                }
                catch { }
                return;
            }
            // 趁 Dock 还没被点成前台，先记下这会儿真正的活动窗口，
            // 松手时用它判断「这家应用是不是已经在前台」，决定这次是叫出来还是收回去
            IntPtr nowFg = Native.GetForegroundWindow();
            fgAtDown = IsSelfWindow(nowFg) ? lastForeignFg : nowFg;

            int i = HitIndex(e.Location);
            if (i < 0) return;
            // 左键按下先只记着：可能是点击，也可能是按住拖动换位置，松手才算数
            pressIndex = i;
            dragIndex = i;
            dragMoved = false;
            pressPoint = e.Location;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int from = pressIndex;
            bool moved = dragMoved;
            dragIndex = -1;
            dragMoved = false;
            if (e.Button != MouseButtons.Left) return;

            if (moved)
            {
                Log.Write("Dock 拖拽排序：第 " + (from + 1) + " 项挪到第 " + (HitIndex(e.Location) + 1) + " 项");
                SavePinOrder();
                return;
            }
            if (pressIndex < 0 || pressIndex >= entries.Count) return;
            ActivateEntry(entries[pressIndex]);
        }

        // 真正点一下图标要做的事：没在跑就启动；在跑就把它窗口叫出来；已经在前台就收回去
        private void ActivateEntry(DockEntry en)
        {
            if (en == null) return;
            Log.Write("Dock 点击：" + en.Meta.Name + " 运行=" + en.Running + " 可见=" + en.Visible + " 存活=" + en.Alive);

            // 系统项（开始 / 此电脑 / 回收站）：各走各的打开方式
            if (!string.IsNullOrEmpty(en.Special))
            {
                ActivateSpecial(en);
                return;
            }

            // 点第二下收回：这家应用的窗口已经在前台，再点就是"收起来"
            IntPtr fg = AppForegroundWindow(en, fgAtDown);
            if (fg != IntPtr.Zero)
            {
                Log.Write("Dock 收回：" + en.Meta.Name);
                RetractAsync(en, fg);
                return;
            }
            // 自动跟来的应用：直接把它自己的窗口抬到前面，别绕去点右下角托盘
            IntPtr mainWin = FindAppMainWindow(en.Exe);
            if (en.Auto && mainWin != IntPtr.Zero)
            {
                try
                {
                    Native.AllowSetForegroundWindow(-1);
                    if (Native.IsIconic(mainWin)) Native.ShowWindowAsync(mainWin, 9);
                    if (!Native.IsWindowVisible(mainWin)) { Native.ShowWindowAsync(mainWin, 9); Native.ShowWindowAsync(mainWin, 5); Thread.Sleep(60); }
                    Native.SetForegroundWindow(mainWin);
                    ToastManager.NudgeRedraw(mainWin);
                    Log.Write("Dock 唤起（主窗口）：" + en.Meta.Name);
                    return;
                }
                catch (Exception ex) { Log.Write("Dock 唤起主窗口失败：" + ex.Message); }
            }
            if (en.Auto && en.Hwnd != IntPtr.Zero && Native.IsWindow(en.Hwnd))
            {
                try
                {
                    Native.AllowSetForegroundWindow(-1);   // ASFW_ANY
                    if (Native.IsIconic(en.Hwnd)) Native.ShowWindowAsync(en.Hwnd, 9);   // SW_RESTORE
                    // 窗口被藏起来的情况（商店应用、收进托盘的 Electron 程序）：SetForegroundWindow
                    // 对隐藏窗口不管用，得先把它显示出来再抬到前面，否则点了没反应
                    if (!Native.IsWindowVisible(en.Hwnd))
                    {
                        Native.ShowWindowAsync(en.Hwnd, 9);
                        Native.ShowWindowAsync(en.Hwnd, 5);
                        Thread.Sleep(60);
                    }
                    Native.SetForegroundWindow(en.Hwnd);
                    Log.Write("Dock 唤起（自动项）：" + en.Meta.Name);
                    return;
                }
                catch (Exception ex) { Log.Write("Dock 唤起自动项失败：" + ex.Message); }
            }

            // 判断「要不要启动」看的是进程在不在，不是窗口露没露：
            // 微信登录着收在托盘时没有可见窗口，按窗口判定就会再启动一次，弹出登录窗口
            if (!en.Alive && !string.IsNullOrEmpty(en.Exe) && File.Exists(en.Exe))
            {
                try { Process.Start(en.Exe); Log.Write("Dock 启动：" + en.Exe); }
                catch (Exception ex) { Log.Write("Dock 启动失败：" + ex.Message); }
                return;
            }
            AlertItem item = new AlertItem();
            item.Id = "dock" + DateTime.Now.Ticks;
            item.AppKey = en.Meta.Key;
            item.AppName = en.Meta.Name;
            item.AppColor = en.Meta.Color;
            item.Title = en.Meta.Name;
            item.Body = "";
            item.Count = 1;
            item.At = Clock.Ms;
            // 这类程序有一堆隐藏的辅助窗口（侧栏 520x720、界面壳 1440x646），
            // 万一 en.Hwnd 指的是它们，show 出来就是一块不响应的白板，所以优先用按 exe 找到的主窗口
            ToastManager.Activate(item, mainWin != IntPtr.Zero ? mainWin : en.Hwnd, en.Exe);
        }

// 找这家应用真正的主窗口：Electron 程序除了主窗口，还常备着一堆隐藏的
        // 辅助窗口（520x720 的侧栏、1440x646 的界面壳），尺寸都不小，轮到谁当 Hwnd 全看
        // 枚举顺序。点 Dock 一旦把那种没初始化完的窗口 show 出来，看到的就是一直卡住的白板。
        // 所以唤起前按 exe 名重新找一遍：有标题、尺寸像正常窗口、面积最大的那个。
        private static IntPtr FindAppMainWindow(string exe)
        {
            IntPtr best = IntPtr.Zero;
            if (string.IsNullOrEmpty(exe)) return best;
            string want = "";
            try { want = Path.GetFileNameWithoutExtension(exe) ?? ""; } catch { }
            if (want.Length == 0) return best;
            HashSet<uint> pids = new HashSet<uint>();
            try
            {
                Process[] ps = Process.GetProcessesByName(want);
                for (int i = 0; i < ps.Length; i++) { pids.Add((uint)ps[i].Id); try { ps[i].Dispose(); } catch { } }
            }
            catch { }
            if (pids.Count == 0) return best;
            long bestArea = 0;
            try
            {
                Native.EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    uint pid;
                    Native.GetWindowThreadProcessId(h, out pid);
                    if (!pids.Contains(pid)) return true;
                    int ex = Native.GetWindowLong(h, -20);
                    if ((ex & 0x00000080) != 0) return true;           // WS_EX_TOOLWINDOW：工具条，不是窗口
                    StringBuilder sbT = new StringBuilder(512);
                    Native.GetWindowText(h, sbT, sbT.Capacity);
                    string title = sbT.ToString();
                    if (string.IsNullOrEmpty(title)) return true;
                    Native.RECT r;
                    if (!Native.GetWindowRect(h, out r)) return true;
                    int w = r.Right - r.Left, hh = r.Bottom - r.Top;
                    if (w < 240 || hh < 160) return true;
                    long area = (long)w * hh;
                    if (area > bestArea) { bestArea = area; best = h; }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return best;
        }
        // 开始 / 此电脑 / 回收站：点一下开，开着再点一下收起
        private void ActivateSpecial(DockEntry en)
        {
            string q = (en.Special ?? "").ToLowerInvariant();
            Log.Write("Dock 系统项点击：" + en.Meta.Name);
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (q == DockScan.SPEC_START)
                    {
                        // 等同于按一下 Win 键：开关都由系统自己管，开着就收起，关着就弹出
                        Native.keybd_event(0x5B, 0, 0, UIntPtr.Zero);   // VK_LWIN down
                        Thread.Sleep(70);
                        Native.keybd_event(0x5B, 0, 2, UIntPtr.Zero);   // up
                        Log.Write("Dock 系统项：按了 Win 键");
                        return;
                    }

                    if (q == DockScan.SPEC_EXPLORER)
                    {
                        // 已经开着资源管理器窗口就收起来，没开就开一个
                        IntPtr ew = IntPtr.Zero;
                        Native.EnumWindows(delegate(IntPtr h, IntPtr l)
                        {
                            if (!Native.IsWindowVisible(h)) return true;
                            string c = Native.ClassName(h);
                            if (c != "CabinetWClass" && c != "ExploreWClass") return true;
                            if (Native.IsIconic(h)) return true;
                            ew = h;
                            return false;
                        }, IntPtr.Zero);
                        if (ew != IntPtr.Zero)
                        {
                            Native.ShowWindow(ew, 6);        // SW_MINIMIZE
                            Thread.Sleep(140);
                            if (!Native.IsIconic(ew)) Native.ShowWindow(ew, 6);
                            Log.Write("Dock 系统项收回：文件资源管理器");
                            return;
                        }
                        Process.Start("explorer.exe");   // 不带参数，按系统默认开（Win11 是「主页」），跟任务栏那个图标一致
                        Log.Write("Dock 系统项打开：文件资源管理器");
                        return;
                    }

                    if (q == DockScan.SPEC_SETTINGS)
                    {
                        Program.Post(delegate { Program.OpenSettings(); });
                        Log.Write("Dock 系统项：打开设置");
                        return;
                    }

                    string folder = q == DockScan.SPEC_COMPUTER
                        ? "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}"
                        : "shell:RecycleBinFolder";
                    string wantTitle = q == DockScan.SPEC_COMPUTER ? "此电脑" : "回收站";

                    // 已经开着一个、而且没收起来 → 再点就收起来
                    IntPtr win = Native.FindExplorerWindow(wantTitle);
                    if (win != IntPtr.Zero && !Native.IsIconic(win))
                    {
                        Native.ShowWindow(win, 6);        // SW_MINIMIZE
                        Thread.Sleep(140);
                        if (!Native.IsIconic(win)) Native.ShowWindow(win, 6);   // 资源管理器偶尔会自己弹回来，补一次
                        Thread.Sleep(80);
                        Log.Write("Dock 系统项收回：" + en.Meta.Name + " 最小化=" + Native.IsIconic(win));
                        return;
                    }

                    Process.Start("explorer.exe", folder);
                    Log.Write("Dock 系统项打开：" + en.Meta.Name);
                }
                catch (Exception ex) { Log.Write("Dock 系统项失败：" + ex.Message); }
            });
        }

        // 前台窗口是不是这家应用的。按进程名比：微信用到好几个进程，
        // 拿窗口 pid 去和 Dock 里记的句柄比会漏判。
        private static IntPtr AppForegroundWindow(DockEntry en, IntPtr fg)
        {
            try
            {
                if (fg == IntPtr.Zero) return IntPtr.Zero;
                // 已经最小化 / 藏起来的窗口不算「在用」，这时点图标该是叫出来
                if (!Native.IsWindowVisible(fg) || Native.IsIconic(fg)) return IntPtr.Zero;
                if (fg == en.Hwnd) return fg;
                uint pid;
                Native.GetWindowThreadProcessId(fg, out pid);
                if (pid == 0) return IntPtr.Zero;

                string want = "";
                try { want = Path.GetFileNameWithoutExtension(en.Exe ?? ""); } catch { }
                string kk = en.Meta != null ? (en.Meta.Key ?? "") : "";
                AppMeta km = string.IsNullOrEmpty(kk) ? null : Apps.ByKey(kk);

                bool hit = false;
                using (Process p = Process.GetProcessById((int)pid))
                {
                    string pn = p.ProcessName;
                    if (!string.IsNullOrEmpty(want) && string.Equals(pn, want, StringComparison.OrdinalIgnoreCase)) hit = true;
                    if (!hit && km != null && km.Procs != null)
                    {
                        for (int i = 0; i < km.Procs.Length; i++)
                            if (string.Equals(km.Procs[i], pn, StringComparison.OrdinalIgnoreCase)) { hit = true; break; }
                    }
                }
                Log.Write("Dock 前台检测 fg=" + fg.ToInt64() + " 本应用=" + hit);
                return hit ? fg : IntPtr.Zero;
            }
            catch (Exception ex) { Log.Write("Dock 前台检测失败：" + ex.Message); return IntPtr.Zero; }
        }

        // 收回：这几家的快捷键本身就是「开 / 关」开关，发一下就自己收进托盘；
        // 没快捷键或者按了没反应（有的版本快捷键只管开不管关），退回最小化。
        private void RetractAsync(DockEntry en, IntPtr fg)
        {
            string kk = en.Meta != null ? (en.Meta.Key ?? "") : "";
            bool hasHk = TrayActivator.HasHotkey(kk);
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (hasHk)
                    {
                        TrayActivator.SendOpenHotkey(kk);
                        Thread.Sleep(420);
                        if (!Native.IsWindow(fg) || !Native.IsWindowVisible(fg) || Native.IsIconic(fg))
                        {
                            Log.Write("Dock 收回方式：快捷键");
                            return;
                        }
                    }
                    if (Native.IsWindow(fg) && Native.IsWindowVisible(fg) && !Native.IsIconic(fg))
                        Native.ShowWindowAsync(fg, 6); // SW_MINIMIZE
                    Log.Write("Dock 收回方式：" + (hasHk ? "快捷键没关掉，补最小化" : "最小化"));
                }
                catch (Exception ex) { Log.Write("Dock 收回失败：" + ex.Message); }
            });
        }

        // 换位置：在列表里搬一格，立刻重画
        private void MoveEntry(int from, int to)
        {
            if (from < 0 || to < 0 || from >= entries.Count || to >= entries.Count || from == to) return;
            DockEntry en = entries[from];
            entries.RemoveAt(from);
            entries.Insert(to, en);
            Render();
            ApplyWindow();
        }

        // 把当前顺序写回 config 的 dock_pins
        private void SavePinOrder()
        {
            try
            {
                Config c = cfgRef ?? ToastManager.CurrentConfig;
                if (c == null) return;
                List<string> now = new List<string>();
                for (int i = 0; i < entries.Count; i++)
                {
                    if (entries[i].Auto) continue;   // 自动跟来的不写进 pins，关掉窗口就该消失
                    string kk = PinKey(entries[i]);
                    if (!string.IsNullOrEmpty(kk)) now.Add(kk);
                }
                if (now.Count == 0) return;
                c.DockPins.Clear();
                c.DockPins.AddRange(now);
                c.Save();
                Log.Write("Dock 顺序已保存：" + string.Join(" / ", now.ToArray()));
            }
            catch (Exception ex) { Log.Write("Dock 保存顺序失败：" + ex.Message); }
        }

        // ── 自定义应用：拖进来加、右键移除/挪位置 ─────────────────────────
        private static string ExeOfDrop(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return null;
                string p = path.Trim().Trim('"');
                if (p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    // 快捷方式：问一下 WScript.Shell 它指向哪个 exe
                    Type t = Type.GetTypeFromProgID("WScript.Shell");
                    if (t == null) return null;
                    object sh = Activator.CreateInstance(t);
                    object lnk = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, sh, new object[] { p });
                    string target = (string)t.InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, lnk, null);
                    return target;
                }
                if (p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return p;
            }
            catch { }
            return null;
        }

        private static bool HasDroppable(IDataObject data)
        {
            try
            {
                if (data == null || !data.GetDataPresent(DataFormats.FileDrop)) return false;
                string[] files = data.GetData(DataFormats.FileDrop) as string[];
                if (files == null) return false;
                for (int i = 0; i < files.Length; i++)
                    if (ExeOfDrop(files[i]) != null) return true;
            }
            catch { }
            return false;
        }

        // 拖进来的东西加进 Dock：只认 exe 和快捷方式，重复的跳过
        public void AddPin(string path)
        {
            string exe = ExeOfDrop(path);
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
            {
                Log.Write("Dock 拖入忽略：" + path);
                return;
            }
            Config c = cfgRef ?? ToastManager.CurrentConfig;
            for (int i = 0; i < c.DockPins.Count; i++)
            {
                if (string.Equals(c.DockPins[i], exe, StringComparison.OrdinalIgnoreCase))
                {
                    Log.Write("Dock 已在里面：" + exe);
                    return;
                }
            }
            c.DockPins.Add(exe);
            c.Save();
            Log.Write("Dock 新增：" + exe);
            RefreshApps();
        }

        // 钉在 Dock 上的标识：普通应用是 exe 路径，系统项是 ::xxx
        private static string PinKey(DockEntry e)
        {
            if (e == null) return "";
            return !string.IsNullOrEmpty(e.Special) ? e.Special : (e.Exe ?? "");
        }

        private void RemovePin(DockEntry e)
        {
            string key = PinKey(e);
            if (string.IsNullOrEmpty(key)) return;
            Config c = cfgRef ?? ToastManager.CurrentConfig;
            for (int i = c.DockPins.Count - 1; i >= 0; i--)
            {
                if (string.Equals(c.DockPins[i], key, StringComparison.OrdinalIgnoreCase)) c.DockPins.RemoveAt(i);
            }
            c.Save();
            Log.Write("Dock 移除：" + key);
            RefreshApps();
        }

        private void MovePin(DockEntry e, int dir)
        {
            string key = PinKey(e);
            if (string.IsNullOrEmpty(key)) return;
            Config c = cfgRef ?? ToastManager.CurrentConfig;
            int at = -1;
            for (int i = 0; i < c.DockPins.Count; i++)
                if (string.Equals(c.DockPins[i], key, StringComparison.OrdinalIgnoreCase)) { at = i; break; }
            int to = at + dir;
            if (at < 0 || to < 0 || to >= c.DockPins.Count) return;
            string tmp = c.DockPins[at];
            c.DockPins[at] = c.DockPins[to];
            c.DockPins[to] = tmp;
            c.Save();
            RefreshApps();
        }

        // 菜单跟着被点的图标走：自己的应用才有「移除 / 左右移」
        private void BuildMenu(DockEntry e)
        {
            menu.Items.Clear();
            // 回收站专属：清空里面的东西
            if (e != null && e.Special == DockScan.SPEC_RECYCLE)
            {
                bool empty = DockScan.RecycleEmpty();
                // 空着也让点，点了给出明确回话，别让一个灰项看着像坏了
                ToolStripMenuItem miEmpty = new ToolStripMenuItem(empty ? "回收站已经是空的" : "清空回收站");
                miEmpty.Click += delegate { EmptyRecycle(); };
                menu.Items.Add(miEmpty);
                menu.Items.Add(new ToolStripSeparator());
            }
            if (e != null && e.Auto && !e.Pinned)
            {
                DockEntry ae = e;
                menu.Items.Add("固定在 Dock（关掉也留着）", null, delegate
                {
                    Config cc = cfgRef ?? ToastManager.CurrentConfig;
                    if (cc == null) return;
                    for (int i = 0; i < cc.DockPins.Count; i++)
                        if (string.Equals(cc.DockPins[i], ae.Exe, StringComparison.OrdinalIgnoreCase)) return;
                    cc.DockPins.Add(ae.Exe);
                    cc.Save();
                    Log.Write("Dock 自动项已固定：" + ae.Exe);
                    RefreshApps();
                });
                menu.Items.Add(new ToolStripSeparator());
            }
            if (e != null && e.Pinned)
            {
                DockEntry pe = e;
                menu.Items.Add("从 Dock 移除本应用", null, delegate { RemovePin(pe); });
                menu.Items.Add("向左移一位", null, delegate { MovePin(pe, -1); });
                menu.Items.Add("向右移一位", null, delegate { MovePin(pe, 1); });
                menu.Items.Add(new ToolStripSeparator());
            }
            menu.Items.Add("设置…", null, delegate { Program.Post(delegate { Program.OpenSettings(); }); });
            menu.Items.Add("隐藏 Dock 栏", null, delegate
            {
                Config c = ToastManager.CurrentConfig;
                c.DockOn = false;
                c.Save();
                Log.Write("Dock 栏已关闭（托盘菜单）");
                Program.Post(delegate { DockManager.Stop(); });
            });
        }

        // 清空回收站：先问一句，确认后静默清掉，再把图标从「满」换成「空」
        private void EmptyRecycle()
        {
            try
            {
                long before = DockScan.RecycleCount();
                if (before == 0)
                {
                    Log.Write("清空回收站：本来就是空的");
                    MessageBox.Show("回收站已经是空的，里面没有东西要清。", "冒泡 · 清空回收站",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                DialogResult r = MessageBox.Show(
                    before > 0
                        ? ("清空回收站？里面 " + before + " 项会被彻底删掉，找不回来了。")
                        : "清空回收站？里面的东西会被彻底删掉，找不回来了。",
                    "冒泡 · 清空回收站",
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (r != DialogResult.OK) { Log.Write("清空回收站：已取消"); return; }

                Cursor cur = Cursor;
                Cursor = Cursors.WaitCursor;
                Application.DoEvents();
                // 1=不要确认框 2=不要进度条 4=不要声音，确认和提示都在上面自己做过了
                int hr = Native.SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4);
                Cursor = cur;

                // 返回值不一定可信：索引结构坏掉时会给 0x8000FFFF，可东西其实已经删干净了，
                // 所以最终还是按复查到的项数下结论
                long after = DockScan.RecycleCount();
                if (after == 0)
                {
                    Log.Write("清空回收站：完成 hr=0x" + hr.ToString("X8"));
                }
                else if (after < 0)
                {
                    Log.Write("清空回收站：执行完查不到状态 hr=0x" + hr.ToString("X8"));
                    MessageBox.Show("清空操作执行了，但没读到回收站状态（系统返回 0x" + hr.ToString("X8") + "）。",
                        "冒泡 · 清空回收站", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else
                {
                    Log.Write("清空回收站：还有 " + after + " 项没清掉 hr=0x" + hr.ToString("X8"));
                    MessageBox.Show(
                        "还有 " + after + " 项卡在「待删除」状态（系统返回 0x" + hr.ToString("X8") + "）。\n\n"
                        + "它们多半是别的程序删到一半、没把删除提交完留下的，资源管理器自己清也清不掉，"
                        + "重启一次就会自动消失，不占地方也不影响使用。",
                        "冒泡 · 清空回收站", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                RefreshApps();
            }
            catch (Exception ex) { Log.Write("清空回收站异常：" + ex.Message); }
        }

        // 自动隐藏：只有开着「自动隐藏」才跑；鼠标贴到底边就浮出来
        // 点 Dock 的一瞬间前台已经被 Dock 自己抢走了，只能靠上一次轮询记下的
        // 「用户在用什么」来判断这次该叫出来还是收回去
        private void TrackForeground()
        {
            try
            {
                IntPtr h = Native.GetForegroundWindow();
                if (h == IntPtr.Zero || IsSelfWindow(h)) return;
                lastForeignFg = h;
            }
            catch { }
        }

        private static bool IsSelfWindow(IntPtr h)
        {
            try
            {
                if (h == IntPtr.Zero) return false;
                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                return pid == (uint)Process.GetCurrentProcess().Id;
            }
            catch { return false; }
        }

        // 有没有占满屏幕的窗口（最大化、视频全屏、F11、游戏、PPT 放映）
        // 登记了应用栏之后，普通最大化窗口的底边会停在 Dock 上方，
        // 只有真全屏的才铺满整块屏幕，所以「有窗口铺满整屏」就是全屏的判据
        private bool IsAnyFullscreen()
        {
            Rectangle sb = Screen.PrimaryScreen.Bounds;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            bool found = false;
            IntPtr hit = IntPtr.Zero;
            try
            {
                Native.EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    try
                    {
                        if (!Native.IsWindowVisible(h)) return true;
                        if (IsSelfWindow(h)) return true;
                        int cloaked;
                        if (Native.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                        Native.RECT rc;
                        if (!Native.GetWindowRect(h, out rc)) return true;
                        StringBuilder cn = new StringBuilder(64);
                        Native.GetClassName(h, cn, cn.Capacity);
                        string cls = cn.ToString();
                        if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd") return true;

                        // 一、真全屏：直接铺满整块屏幕（视频、游戏、浏览器 F11）
                        bool coversScreen = rc.Left <= sb.Left + 8 && rc.Top <= sb.Top + 8
                            && rc.Right >= sb.Right - 8 && rc.Bottom >= sb.Bottom - 8;
                        // 二、铺满整个工作区的窗口（最大化，或者按工作区实现的全屏）。
                        //    这类窗口被我们自己的应用栏顶着，底下必然露一截，
                        //    所以一并按「占满屏幕」处理：让出应用栏、把它补到整屏、Dock 收起
                        bool coversWork = rc.Left <= wa.Left + 8 && rc.Top <= wa.Top + 8
                            && rc.Right >= wa.Right - 8 && rc.Bottom >= wa.Bottom - 8;
                        // 带标题栏的普通最大化窗口不算全屏：应用栏已经让它停在 Dock 上方，
                        // 当成全屏去拉伸会把它顶成整屏，用户点还原看着还是满屏，像缩不回窗口
                        int st0 = Native.GetWindowLong(h, -16);
                        if (coversWork && (st0 & 0x01000000) != 0 && (st0 & 0x00C00000) != 0) coversWork = false;
                        if (coversScreen || coversWork)
                        {
                            found = true;
                            hit = h;
                            return false;
                        }
                        return true;
                    }
                    catch { return true; }
                }, IntPtr.Zero);
            }
            catch { }
            if (found) { fsHwnd = hit; return true; }

            // 释放应用栏那一下工作区会变大，窗口要等系统的重排才跟上，
            // 中间这一两轮会「看起来不再全屏」，所以认住刚才那个窗口别来回翻
            if (fsHwnd != IntPtr.Zero)
            {
                if (Native.IsWindow(fsHwnd) && Native.IsWindowVisible(fsHwnd))
                {
                    Native.RECT r2;
                    if (Native.GetWindowRect(fsHwnd, out r2)
                        && (r2.Bottom - r2.Top) >= sb.Height - 4 && (r2.Right - r2.Left) >= sb.Width - 4) return true;
                }
                fsHwnd = IntPtr.Zero;
            }
            return false;
        }

        // 有的应用把「全屏」实现成按工作区最大化，应用栏一放开它自己不会变大，
        // 底下就露一截桌面。这里让它按放开应用栏之后的整块屏幕重排一次。
        // 关键：最大化窗口必须保持「最大化」状态——早前用 SetWindowPos 把它改成普通窗口，
        // 标题栏被顶到屏幕外、还原按钮失效，用户就再也缩不回小窗口了
        private void StretchToScreen(IntPtr h)
        {
            if (h == IntPtr.Zero || !Native.IsWindow(h)) return;
            try
            {
                Rectangle sb = Screen.PrimaryScreen.Bounds;
                Native.RECT rc;
                if (!Native.GetWindowRect(h, out rc)) return;
                bool already = rc.Left <= sb.Left && rc.Top <= sb.Top && rc.Right >= sb.Right && rc.Bottom >= sb.Bottom;
                if (already) return;
                int st = Native.GetWindowLong(h, -16);
                string before = (rc.Right - rc.Left) + "x" + (rc.Bottom - rc.Top);
                if ((st & 0x01000000) != 0)
                {
                    // 已最大化：再最大化一次让系统按新工作区重算
                    Native.ShowWindow(h, 3);
                    // 不再「还原再最大化」：那一步会改写窗口的还原尺寸，
                    // 用户点还原看着还是满屏，误以为缩不回窗口
                    Log.Write("最大化窗口已按整屏重排 " + sb.Width + "x" + sb.Height + "（原 " + before + "，仍是最大化状态）");
                }
                else if ((st & 0x00C00000) == 0)
                {
                    // 无边框真全屏（视频、游戏、F11）没有「还原」概念，直接铺满即可
                    Native.SetWindowPos(h, IntPtr.Zero, sb.Left, sb.Top, sb.Width, sb.Height, 0x0004 | 0x0010 | 0x0400);
                    Log.Write("全屏窗口已铺满整屏 " + sb.Width + "x" + sb.Height + "（原 " + before + "）");
                }
                else
                {
                    // 带标题栏的普通窗口：可能是用户自己拉大的，别去改它的尺寸，
                    // 一动就会把「还原」的位置也改掉，用户就缩不回去了
                    Log.Write("普通窗口铺满工作区，保持原样不动（" + before + "）");
                }
            }
            catch (Exception ex) { Log.Write("全屏重排失败：" + ex.Message); }
        }
        private void Track()
        {
            // 全屏时 Dock 一律收起来，只能把鼠标挪到屏幕底边把它唤出来，
            // 不给「全屏下永久固定显示」这种选项
            bool full = IsAnyFullscreen();
            if (full != fullscreenNow)
            {
                fullscreenNow = full;
                Log.Write("Dock 占满模式：" + (full ? "进入，自动收起，鼠标贴底边唤出" : "退出，恢复常显"));
                try { Relayout(); } catch { }
                if (full)
                {
                    try { Visible = false; } catch { }
                    StretchToScreen(fsHwnd);
                }
            }
            if (!autoHide && !fullscreenNow) { if (!Visible && entries.Count > 0) Visible = true; return; }
            Rectangle sb = Screen.PrimaryScreen.Bounds;
            Point p = Cursor.Position;
            int revealH = Math.Max(44, Height + bottomGap + 12);
            Rectangle reveal = new Rectangle(Left - 40, sb.Bottom - revealH, Width + 80, revealH);
            bool near = reveal.Contains(p);
            if (near && !Visible && entries.Count > 0) { bgFore = Native.GetForegroundWindow(); bgTick = 0; try { CaptureBackdrop(); Render(); } catch { } Visible = true; ApplyWindow(); }
            else if (!near && Visible && !Bounds.Contains(p)) Visible = false;

            // 资源管理器重启之类会把任务栏放回来，隔三秒确认一次
            if (hideTaskbar && ++taskbarTick >= 20) { taskbarTick = 0; EnsureTaskbarHidden(); }

            // Dock 那层毛玻璃是「抓一次屏、模糊后当底」做的，自己不会跟着桌面变。
            // 前台窗口一换就重抓一次，另外悬停结束时每 3 秒兜底重抓，免得一直糊着之前那张背景。
            if (Visible && hover < 0)
            {
                IntPtr fg = Native.GetForegroundWindow();
                if (fg != bgFore || ++bgTick >= 200)
                {
                    bgFore = fg;
                    bgTick = 0;
                    try { CaptureBackdrop(); Render(); ApplyWindow(); } catch { }
                }
            }
            else { bgFore = Native.GetForegroundWindow(); bgTick = 0; }
        }

        // 任务栏藏起来：Shell_TrayWnd 就是 Windows 底部那条
        private void SetTaskbar(bool show)
        {
            try
            {
                IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
                if (tray == IntPtr.Zero) { Log.Write("任务栏窗口没找到，跳过隐藏"); return; }
                Native.ShowWindowAsync(tray, show ? 5 : 0);   // SW_SHOW / SW_HIDE
                Log.Write(show ? "任务栏已恢复显示" : "任务栏已隐藏，只留 Dock");
            }
            catch (Exception ex) { Log.Write("任务栏切换失败：" + ex.Message); }
        }

        private void EnsureTaskbarHidden()
        {
            try
            {
                IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
                if (tray != IntPtr.Zero && Native.IsWindowVisible(tray))
                {
                    Native.ShowWindowAsync(tray, 0);
                    Log.Write("任务栏又被系统放出来了，重新收起");
                }
            }
            catch { }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            RemoveAppBar();
            base.OnFormClosed(e);
            try { if (canvas != null) { canvas.Dispose(); canvas = null; } } catch { }
            try { if (backdrop != null) { backdrop.Dispose(); backdrop = null; } } catch { }
        }
    }

    public static class DockManager
    {
        private static DockForm form;

        public static void Apply(Config cfg)
        {
            Stop();
            if (cfg == null || !cfg.DockOn) return;
            try
            {
                form = new DockForm(cfg);
                form.Show();
                Log.Write("Dock 栏已启动，图标 " + cfg.DockSize + "px，自动隐藏=" + cfg.DockAutoHide);
            }
            catch (Exception ex) { Log.Write("Dock 启动失败：" + ex.Message); form = null; }
        }

        public static void Stop()
        {
            try { if (form != null) { form.CloseNow(); form = null; } } catch { form = null; }
        }

        public static void Refresh()
        {
            try { if (form != null) form.RefreshApps(); } catch { }
        }
    }

    // ─────────────────────────── shell hook ───────────────────────────
    public class ShellHookWatcher : NativeWindow
    {
        // 给"窗口出现"监听复用：QQ 这种 Electron 程序在托盘里收到消息时，
        // 是弹自己的小窗口、而不是闪任务栏，收不到 HSHELL_FLASH，只能靠这个补
        public void FireFromWindow(IntPtr hwnd)
        {
            try { HandleFlash(hwnd); }
            catch (Exception ex) { Log.Write("新窗口触发异常：" + ex.Message); }
        }

        // 系统通知来的弹卡（QQ 收在托盘时只发 Windows toast，没有窗口可抓）
        public void FireApp(AppMeta meta, string title, string body, string source)
        {
            try
            {
                if (meta == null) return;
                long now = Clock.Ms;
                long last;
                long win = (meta.Key == "qq" || meta.Key == "wecom" || meta.Key == "feishu" || meta.Key == "dingtalk") ? 10000 : 5000;
                if (lastFire.TryGetValue(meta.Key, out last) && now - last < win) return;
                lastFire[meta.Key] = now;

                AlertItem item = new AlertItem();
                item.Id = "a" + now.ToString();
                item.AppKey = meta.Key;
                item.AppName = meta.Name;
                item.AppColor = meta.Color;
                string t = CleanTitle(title, meta.Name);
                if (string.IsNullOrEmpty(t)) t = string.IsNullOrEmpty(body) ? "有新消息" : body;
                if (t.Length > 40) t = t.Substring(0, 40) + "…";
                item.Title = t;
                item.Body = string.IsNullOrEmpty(body) || body == t ? "收到一条新消息，点击查看" : "收到一条新消息，点击查看";
                item.Count = 1;
                item.At = now;

                IntPtr hwnd = WindowOf(meta);
                string exe = ExeOf(meta);
                item.HwndText = hwnd.ToString();

                Log.Write(source + "命中：" + meta.Name + " title=" + item.Title + " hwnd=" + hwnd);
                AlertItem cap = item;
                string capExe = exe;
                Program.Post(delegate { Store.Add(cap); ToastManager.Show(cap, hwnd, capExe); });
            }
            catch (Exception ex) { Log.Write("通知弹卡异常：" + ex.Message); }
        }

        // 找这家应用的主窗口（哪怕收在托盘、vis=False 也算），点卡片时会用它
        public static IntPtr WindowOf(AppMeta meta)
        {
            HashSet<int> pids = new HashSet<int>();
            try
            {
                foreach (Process p in Process.GetProcesses())
                {
                    for (int i = 0; i < meta.Procs.Length; i++)
                        if (string.Equals(meta.Procs[i], p.ProcessName, StringComparison.OrdinalIgnoreCase)) { pids.Add(p.Id); break; }
                }
            }
            catch { }
            if (pids.Count == 0) return IntPtr.Zero;

            IntPtr best = IntPtr.Zero; long bestScore = 0;
            Native.EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                if (!pids.Contains((int)pid)) return true;
                Native.RECT rc;
                if (!Native.GetWindowRect(h, out rc)) return true;
                int w = rc.Right - rc.Left, hh = rc.Bottom - rc.Top;
                if (w < 300 || hh < 200) return true;   // 太小的浮窗/工具窗不要
                string title = Native.Title(h);
                // 优先带标题的窗口、尤其是标题就是应用名的（QQ/微信的主窗口），
                // 避免选中 Electron 那种没标题的父级容器窗口，点上去唤不出来
                long score = (long)w * hh;
                if (!string.IsNullOrEmpty(title)) score += 100000000L;
                if (string.Equals(title, meta.Name, StringComparison.OrdinalIgnoreCase)) score += 100000000L;
                if (score > bestScore) { bestScore = score; best = h; }
                return true;
            }, IntPtr.Zero);
            return best;
        }

        public static string ExeOf(AppMeta meta)
        {
            try
            {
                foreach (Process p in Process.GetProcesses())
                {
                    for (int i = 0; i < meta.Procs.Length; i++)
                    {
                        if (!string.Equals(meta.Procs[i], p.ProcessName, StringComparison.OrdinalIgnoreCase)) continue;
                        try { if (p.MainModule != null) return p.MainModule.FileName; } catch { }
                    }
                }
            }
            catch { }
            return "";
        }

        private int WM_SHELLHOOK;
        private const int HSHELL_FLASH = 0x8006;
        private Dictionary<string, long> lastFire = new Dictionary<string, long>();
        public int FlashCount = 0;
        public string LastEvent = "";

        public bool Hooked { get; private set; }

        public ShellHookWatcher()
        {
            CreateHandle(new CreateParams());
            WM_SHELLHOOK = Native.RegisterWindowMessage("SHELLHOOK");
            Hooked = Native.RegisterShellHookWindow(Handle);
            Log.Write("shell hook 注册：" + (Hooked ? "成功" : "失败") + " handle=" + Handle);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_SHELLHOOK && m.WParam.ToInt32() == HSHELL_FLASH)
            {
                try { HandleFlash(m.LParam); }
                catch (Exception ex) { Log.Write("处理闪动异常：" + ex.Message); }
            }
            base.WndProc(ref m);
        }

        private void HandleFlash(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            if (hwnd == Native.GetForegroundWindow()) return; // 用户就在这个窗口里，不用提醒
            uint pid;
            Native.GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0) return;
            Process proc;
            try { proc = Process.GetProcessById((int)pid); }
            catch { return; }

            string procName = proc.ProcessName;
            AppMeta meta = Apps.Find(procName);
            if (meta == null) return;   // 只认微信和 QQ，其它程序一律不管

            long now = Clock.Ms;
            long last;
            // 按应用（而不是进程名）去重：同一条消息可能既闪任务栏、又弹系统通知，只能出一张卡
            // QQ 的卡片可能由"弹卡片"和"卡片点开后唤出窗口"先后触发，窗口放宽到 10 秒
            long win = (meta.Key == "qq" || meta.Key == "wecom" || meta.Key == "feishu" || meta.Key == "dingtalk") ? 10000 : 5000;
            if (lastFire.TryGetValue(meta.Key, out last) && now - last < win) return;
            lastFire[meta.Key] = now;

            string title = CleanTitle(WindowTitle(hwnd), meta.Name);
            string exe = "";
            try { if (proc.MainModule != null) exe = proc.MainModule.FileName; } catch { }
            try { if (string.IsNullOrEmpty(exe)) exe = Process.GetProcessById((int)pid).MainModule.FileName; } catch { }

            AlertItem item = new AlertItem();
            item.Id = "a" + now.ToString();
            item.AppKey = meta.Key;
            item.AppName = meta.Name;
            item.AppColor = meta.Color;
            item.Title = string.IsNullOrEmpty(title) ? "有新消息" : title;
            item.Body = "收到一条新消息，点击查看";
            item.Count = 1;
            item.At = now;
            item.HwndText = hwnd.ToString();

            FlashCount++;
            LastEvent = DateTime.Now.ToString("HH:mm:ss") + " " + meta.Name + " " + hwnd;
            Log.Write("闪动命中：" + procName + " hwnd=" + hwnd + " title=" + item.Title);

            IntPtr h = hwnd;
            AlertItem cap = item;
            string capExe = exe;
            Program.Post(delegate
            {
                Store.Add(cap);
                ToastManager.Show(cap, h, capExe);
            });
        }

        private static string CleanTitle(string title, string appName)
        {
            if (string.IsNullOrEmpty(title)) return "";
            string t = title.Trim();
            string[] suffixes = new string[] { " - 企业微信", " - WXWork", " - 飞书", " - Feishu", " - 钉钉", " - DingTalk", " - 微信", " - WeChat", " - QQ", "企业微信", "WXWork", "飞书", "Feishu", "钉钉", "DingTalk", "微信", "WeChat" };
            for (int i = 0; i < suffixes.Length; i++)
            {
                string s = suffixes[i];
                if (t.EndsWith(s, StringComparison.OrdinalIgnoreCase))
                {
                    t = t.Substring(0, t.Length - s.Length).Trim(' ', '-', '—', '|');
                    break;
                }
            }
            if (t == appName) return "";
            if (t.Length > 30) t = t.Substring(0, 30) + "…";
            return t;
        }

        private static string WindowTitle(IntPtr hwnd)
        {
            int len = Native.GetWindowTextLength(hwnd);
            if (len <= 0) return "";
            StringBuilder sb = new StringBuilder(len + 1);
            Native.GetWindowText(hwnd, sb, sb.Capacity);
            return sb.ToString();
        }
    }

    // ─────────────────────────── 历史存储 ───────────────────────────
    public static class Store
    {
        private static readonly List<AlertItem> items = new List<AlertItem>();
        private static readonly object gate = new object();
        public static long LastAt = 0;

        public static void Load()
        {
            try
            {
                if (!File.Exists(Config.HistoryPath)) return;
                string text = File.ReadAllText(Config.HistoryPath, Encoding.UTF8);
                object[] arr = new JavaScriptSerializer().Deserialize<object[]>(text);
                if (arr == null) return;
                foreach (object o in arr)
                {
                    Dictionary<string, object> d = o as Dictionary<string, object>;
                    if (d == null) continue;
                    AlertItem a = AlertItem.FromDict(d);
                    if (string.IsNullOrEmpty(a.Id)) continue;
                    items.Add(a);
                }
                while (items.Count > 60) items.RemoveAt(0);
                if (items.Count > 0) LastAt = items[items.Count - 1].At;
            }
            catch (Exception ex) { Log.Write("历史读取失败：" + ex.Message); }
        }

        public static void Add(AlertItem a)
        {
            lock (gate)
            {
                AlertItem last = items.Count > 0 ? items[items.Count - 1] : null;
                if (last != null && last.AppKey == a.AppKey && a.At - last.At < 20000)
                {
                    last.Count++;
                    last.At = a.At;
                    LastAt = a.At;
                    Save();
                    return;
                }
                items.Add(a);
                while (items.Count > 60) items.RemoveAt(0);
                LastAt = a.At;
                Save();
            }
        }

        public static void Clear()
        {
            lock (gate) { items.Clear(); LastAt = 0; Save(); }
        }

        public static List<AlertItem> Recent(int n)
        {
            lock (gate)
            {
                List<AlertItem> outList = new List<AlertItem>();
                for (int i = items.Count - 1; i >= 0 && outList.Count < n; i--) outList.Add(items[i]);
                return outList;
            }
        }

        public static int Total { get { lock (gate) return items.Count; } }

        public static int TodayCount
        {
            get
            {
                lock (gate)
                {
                    DateTime today = DateTime.Today;
                    int n = 0;
                    for (int i = 0; i < items.Count; i++)
                        if (new DateTime(1970, 1, 1).AddMilliseconds(0).AddMilliseconds(items[i].At).ToLocalTime().Date == today) n++;
                    return n;
                }
            }
        }

        private static void Save()
        {
            try
            {
                StringBuilder sb = new StringBuilder("[");
                for (int i = 0; i < items.Count; i++)
                {
                    if (i > 0) sb.Append(",");
                    sb.Append(items[i].ToJson());
                }
                sb.Append("]");
                File.WriteAllText(Config.HistoryPath, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception ex) { Log.Write("历史写入失败：" + ex.Message); }
        }
    }

    // ─────────────────────────── HTTP ───────────────────────────
    public class HttpServer
    {
        private HttpListener listener;
        private Thread thread;
        public int Port;
        public string LastError = "";
        public bool Running;

        public void Start(int port)
        {
            Port = port;
            try
            {
                listener = new HttpListener();
                listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
                listener.Start();
                Running = true;
                thread = new Thread(Loop);
                thread.IsBackground = true;
                thread.Start();
                Log.Write("HTTP 已启动，端口 " + port);
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                Running = false;
                Log.Write("HTTP 启动失败：" + ex.Message);
            }
        }

        private void Loop()
        {
            while (Running)
            {
                HttpListenerContext ctx = null;
                try { ctx = listener.GetContext(); }
                catch { break; }
                try { Handle(ctx); }
                catch (Exception ex)
                {
                    try { Write(ctx, 500, "{\"ok\":false,\"error\":" + Js.Str(ex.Message) + "}"); } catch { }
                }
            }
        }

        private void Handle(HttpListenerContext ctx)
        {
            string path = ctx.Request.Url.AbsolutePath.TrimEnd('/');
            if (path == "") path = "/";
            string method = ctx.Request.HttpMethod;

            if (path == "/feed") Log.Write("插件读取 /feed");
            if (path == "/feed" || path == "/")
            {
                int n = 12;
                try { n = int.Parse(ctx.Request.QueryString["n"] ?? "12"); } catch { }
                if (n < 1) n = 1;
                if (n > 40) n = 40;
                Write(ctx, 200, FeedJson(n));
                return;
            }
            if (path == "/status")
            {
                Write(ctx, 200, StatusJson());
                return;
            }
            if (path == "/demo")
            {
                string demoApp = ctx.Request.QueryString["app"] ?? "wechat";
                AppMeta dm = Apps.ByKey(demoApp) ?? Apps.ByKey("wechat");
                Program.Post(delegate
                {
                    AlertItem it = new AlertItem();
                    it.Id = "demo" + DateTime.Now.Ticks;
                    it.AppKey = dm.Key; it.AppName = dm.Name; it.AppColor = dm.Color;
                    it.Title = dm.Name + "演示"; it.Body = "这是一张 macOS 风格卡片，点击可唤起应用";
                    it.Count = 1; it.At = Clock.Ms;
                    ToastManager.Show(it, IntPtr.Zero, "");
                });
                Write(ctx, 200, "{\"ok\":true}");
                return;
            }
            if (path == "/dismiss")
            {
                Program.Post(delegate { ToastManager.CloseAllNow(); });
                Write(ctx, 200, "{\"ok\":true}");
                return;
            }
            if (path == "/mute")
            {
                string v = ctx.Request.QueryString["on"];
                if (!string.IsNullOrEmpty(v))
                {
                    ToastManager.CurrentConfig.Muted = (v == "1" || v == "true");
                    ToastManager.CurrentConfig.Save();
                }
                Write(ctx, 200, "{\"ok\":true,\"muted\":" + (ToastManager.CurrentConfig.Muted ? "true" : "false") + "}");
                return;
            }
            if (path == "/clear")
            {
                Program.Post(delegate { Store.Clear(); });
                Write(ctx, 200, "{\"ok\":true}");
                return;
            }
            if (path == "/open")
            {
                string app = ctx.Request.QueryString["app"] ?? "";
                Program.Post(delegate
                {
                    string exe = ResolveExe(app);
                    ToastManager.Activate(null, IntPtr.Zero, exe);
                });
                Write(ctx, 200, "{\"ok\":true}");
                return;
            }
            if (path == "/log")
            {
                string text = "";
                try { text = File.ReadAllText(Config.LogPath, Encoding.UTF8); } catch { }
                string[] lines = text.Split('\n');
                int start = Math.Max(0, lines.Length - 120);
                StringBuilder sb = new StringBuilder();
                for (int i = start; i < lines.Length; i++) sb.AppendLine(lines[i]);
                Write(ctx, 200, sb.ToString(), "text/plain; charset=utf-8");
                return;
            }
            Write(ctx, 404, "{\"ok\":false,\"error\":\"not found\"}");
        }

        private static string ResolveExe(string app)
        {
            if (string.IsNullOrEmpty(app)) return "";
            string key = app.ToLower();
            for (int i = 0; i < Apps.Known.Length; i++)
            {
                AppMeta m = Apps.Known[i];
                if (m.Key != key) continue;
                for (int j = 0; j < m.Procs.Length; j++)
                {
                    Process[] ps = Process.GetProcessesByName(m.Procs[j]);
                    if (ps.Length > 0)
                    {
                        try { return ps[0].MainModule.FileName; } catch { }
                    }
                }
            }
            return "";
        }

        public static string FeedJson(int n)
        {
            List<AlertItem> list = Store.Recent(n);
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"version\":1,\"host\":\"running\",\"generated_at\":");
            sb.Append(Clock.Ms);
            sb.Append(",\"muted\":").Append(ToastManager.CurrentConfig.Muted ? "true" : "false");
            sb.Append(",\"total\":").Append(Store.Total);
            sb.Append(",\"today\":").Append(Store.TodayCount);
            sb.Append(",\"last_at\":").Append(Store.LastAt);
            sb.Append(",\"items\":[");
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append(list[i].ToJson());
            }
            sb.Append("]}");
            return sb.ToString();
        }

        public static string StatusJson()
        {
            return "{\"host\":\"running\",\"port\":" + Program.ConfigStatic.Port
                + ",\"hook\":" + (Program.WatcherStatic != null && Program.WatcherStatic.Hooked ? "true" : "false")
                + ",\"flash\":" + (Program.WatcherStatic != null ? Program.WatcherStatic.FlashCount : 0)
                + ",\"shown\":" + ToastManager.ShownCount
                + ",\"items\":" + Store.Total
                + ",\"today\":" + Store.TodayCount
                + ",\"muted\":" + (ToastManager.CurrentConfig.Muted ? "true" : "false")
                + ",\"last_event\":" + Js.Str(Program.WatcherStatic != null ? Program.WatcherStatic.LastEvent : "")
                + ",\"last_shown\":" + ToastManager.LastShownAt
                + ",\"config\":" + Js.Str(Config.ConfigPath) + "}";
        }

        private static void Write(HttpListenerContext ctx, int code, string body, string type)
        {
            try
            {
                byte[] buf = Encoding.UTF8.GetBytes(body);
                ctx.Response.StatusCode = code;
                ctx.Response.ContentType = type;
                ctx.Response.Headers["Cache-Control"] = "no-store";
                ctx.Response.ContentLength64 = buf.Length;
                ctx.Response.OutputStream.Write(buf, 0, buf.Length);
                ctx.Response.OutputStream.Close();
            }
            catch { }
        }

        private static void Write(HttpListenerContext ctx, int code, string body)
        {
            Write(ctx, code, body, "application/json; charset=utf-8");
        }
    }

    // ─────────────────────────── 宿主窗口 ───────────────────────────
    // ─────────────────── 窗口出现监听（补 QQ 这类不闪任务栏的程序） ───────────────────
    public static class ShowWatcher
    {
        private delegate void WinEventDelegate(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventDelegate proc, uint pid, uint tid, uint flags);

        private const uint EVENT_OBJECT_SHOW = 0x8002;

        private static WinEventDelegate del;   // 必须保持引用，否则被回收就收不到回调
        private static IntPtr hook;
        public static Action<IntPtr> OnShow;

        public static bool Start()
        {
            if (hook != IntPtr.Zero) return true;
            del = delegate(IntPtr h, uint ev, IntPtr hwnd, int obj, int child, uint th, uint tm)
            {
                if (ev != EVENT_OBJECT_SHOW) return;
                if (obj != 0 || child != 0) return;   // 只关心顶层窗口本身
                Action<IntPtr> cb = OnShow;
                if (cb == null) return;
                try { cb(hwnd); } catch { }
            };
            hook = SetWinEventHook(EVENT_OBJECT_SHOW, EVENT_OBJECT_SHOW, IntPtr.Zero, del, 0, 0, 0);
            Log.Write("窗口出现监听：" + (hook != IntPtr.Zero ? "成功" : "失败"));
            return hook != IntPtr.Zero;
        }
    }

    public class HostForm : Form
    {
        public HostForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(-60, -60, 2, 2);
            BackColor = Color.Black;
            TopMost = false;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // 保持一个「可见但不在屏幕上」的极小球窗口：shell hook 只往可见顶层窗口发消息
            Native.SetWindowPos(Handle, IntPtr.Zero, -60, -60, 2, 2, 0x0001 | 0x0002 | 0x0010);
        }
    }

    // 兜底：有些程序（QQ 这类 Electron 应用）在托盘里收到消息时不闪任务栏，
    // 而是弹一个自己的小窗口。监听「窗口出现」，把它当成一条新消息。
    // ───────── 系统通知监听：QQ 收在托盘时只发 Windows toast，没有窗口可抓 ─────────
    // 思路：常驻一个隐藏的 powershell 子进程，用 WinRT 的 UserNotificationListener
    // 轮询通知列表，把新出现的条目标成一行文本打到 stdout，这边读了就弹卡。
    public class ToastNotifWatcher
    {
        private readonly ShellHookWatcher sink;
        private Process helper;
        private readonly object gate = new object();
        private string scriptPath;

        public ToastNotifWatcher(ShellHookWatcher w) { sink = w; }

        public void Start()
        {
            try
            {
                scriptPath = Path.Combine(Config.Dir, "toastwatch.ps1");
                File.WriteAllText(scriptPath, Script, new UTF8Encoding(false));
                Launch();
                System.Threading.Timer t = new System.Threading.Timer(delegate { KeepAlive(); }, null, 20000, 20000);
                GC.KeepAlive(t);
                Log.Write("系统通知监听：已启动");
            }
            catch (Exception ex) { Log.Write("系统通知监听启动失败：" + ex.Message); }
        }

        private void KeepAlive()
        {
            try { if (helper == null || helper.HasExited) { Log.Write("系统通知监听：子进程已退出，重启"); Launch(); } }
            catch { }
        }

        // 有的机器 PATH 里没有 Windows PowerShell（只装了 PowerShell 7），
        // 直接写 "powershell.exe" 会「系统找不到指定的文件」，子进程永远起不来。
        // 先按绝对路径找，找不到再退回裸命令名。
        private static string PowerShellPath()
        {
            try
            {
                string win = Environment.GetEnvironmentVariable("SystemRoot");
                if (string.IsNullOrEmpty(win)) win = @"C:\Windows";
                string full = Path.Combine(win, @"System32\WindowsPowerShell\v1.0\powershell.exe");
                if (File.Exists(full)) return full;
                string sys = Path.Combine(win, "System32");
                string alt = Path.Combine(sys, "WindowsPowerShell\\v1.0\\powershell.exe");
                if (File.Exists(alt)) return alt;
            }
            catch { }
            return "powershell.exe";
        }

        private void Launch()
        {
            lock (gate)
            {
                try
                {
                    if (helper != null && !helper.HasExited) return;
                    ProcessStartInfo psi = new ProcessStartInfo(PowerShellPath(),
                        "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + scriptPath + "\" "
                        + Process.GetCurrentProcess().Id);
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    psi.RedirectStandardOutput = true;
                    psi.RedirectStandardError = true;
                    psi.StandardOutputEncoding = Encoding.UTF8;
                    Process p = new Process();
                    p.StartInfo = psi;
                    p.OutputDataReceived += OnLine;
                    p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                    { if (!string.IsNullOrEmpty(e.Data)) Log.Write("通知监听 stderr：" + e.Data); };
                    p.Start();
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    helper = p;
                }
                catch (Exception ex) { Log.Write("通知监听子进程启动失败：" + ex.Message); }
            }
        }

        private void OnLine(object s, DataReceivedEventArgs e)
        {
            if (string.IsNullOrEmpty(e.Data)) return;
            string line = e.Data;
            if (line == "DENIED") { Log.Write("系统通知监听：系统没给权限，读不到通知"); return; }
            if (line == "READY") { Log.Write("系统通知监听：已就绪"); return; }
            // 子进程用 base64 传内容，避免控制台代码页把中文搅成乱码
            string[] p;
            try
            {
                byte[] raw = Convert.FromBase64String(line.Substring(1));
                p = Encoding.UTF8.GetString(raw).Split('\t');
            }
            catch { return; }
            if (p.Length < 2) return;
            string appName = p[0];
            string aumid = p.Length > 1 ? p[1] : "";
            string title = p.Length > 2 ? p[2] : "";
            string body = p.Length > 3 ? p[3] : "";
            AppMeta meta = Apps.FindByToast(appName, aumid);
            if (meta == null) return;
            sink.FireApp(meta, title, body, "系统通知");
        }

        private const string Script = @"
$ErrorActionPreference = 'SilentlyContinue'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$parentPid = 0
if ($args.Count -gt 0) { $parentPid = [int]$args[0] }
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$asTaskGeneric = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]
function Await($op, $type) {
  $asTask = $asTaskGeneric.MakeGenericMethod($type)
  $task = $asTask.Invoke($null, @($op))
  $task.Wait(15000) | Out-Null
  $task.Result
}
[Windows.UI.Notifications.Management.UserNotificationListener, Windows.UI.Notifications.Management, ContentType = WindowsRuntime] | Out-Null
[Windows.UI.Notifications.NotificationKinds, Windows.UI.Notifications, ContentType = WindowsRuntime] | Out-Null
$l = [Windows.UI.Notifications.Management.UserNotificationListener]::Current
$st = Await ($l.RequestAccessAsync()) ([Windows.UI.Notifications.Management.UserNotificationListenerAccessStatus])
if ($st -ne 'Allowed') { [Console]::Out.WriteLine('DENIED'); [Console]::Out.Flush(); exit }
$known = @{}
function Poll {
  Await ($l.GetNotificationsAsync([Windows.UI.Notifications.NotificationKinds]::Toast)) ([System.Collections.Generic.IReadOnlyList[Windows.UI.Notifications.UserNotification]])
}
$list = Poll
if ($list -ne $null) { foreach ($n in $list) { $known[$n.Id] = 1 } }
[Console]::Out.WriteLine('READY')
[Console]::Out.Flush()
while ($true) {
  Start-Sleep -Milliseconds 1200
  if ($parentPid -gt 0) {
    if (-not (Get-Process -Id $parentPid -ErrorAction SilentlyContinue)) { break }
  }
  $list = Poll
  if ($list -eq $null) { continue }
  foreach ($n in $list) {
    if ($known.ContainsKey($n.Id)) { continue }
    $known[$n.Id] = 1
    $app = ''; $aumid = ''
    try { $app = $n.AppInfo.DisplayInfo.DisplayName } catch {}
    try { $aumid = $n.AppInfo.AppUserModelId } catch {}
    $t1 = ''; $t2 = ''
    try {
      $b = $n.Notification.Visual.GetBinding([Windows.UI.Notifications.KnownNotificationBindings]::ToastGeneric)
      $els = $b.GetTextElements()
      if ($els.Count -gt 0) { $t1 = $els[0].Text }
      if ($els.Count -gt 1) { $t2 = $els[1].Text }
    } catch {}
    $t1 = ($t1 -replace ""[`t`r`n]"", ' ')
    $t2 = ($t2 -replace ""[`t`r`n]"", ' ')
    [Console]::Out.WriteLine(('N' + [char]9 + [Convert]::ToBase64String([System.Text.Encoding]::UTF8.GetBytes($app + [char]9 + $aumid + [char]9 + $t1 + [char]9 + $t2))))
    [Console]::Out.Flush()
  }
  if ($known.Count -gt 300) {
    $known = @{}
    foreach ($n in $list) { $known[$n.Id] = 1 }
  }
}
";
    }

    public class WindowShowGuard
    {
        private readonly ShellHookWatcher watcher;
        private readonly Dictionary<IntPtr, long> seen = new Dictionary<IntPtr, long>();

        public WindowShowGuard(ShellHookWatcher w) { watcher = w; }

        public void Attach()
        {
            ShowWatcher.OnShow = new Action<IntPtr>(Handle);
            ShowWatcher.Start();
        }

        private void Handle(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            if (!Native.IsWindowVisible(hwnd)) return;

            uint pid;
            Native.GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0) return;

            Process proc;
            try { proc = Process.GetProcessById((int)pid); }
            catch { return; }

            AppMeta meta = Apps.Find(proc.ProcessName);
            if (meta == null) return;

            Native.RECT rc;
            if (!Native.GetWindowRect(hwnd, out rc)) return;
            int w = rc.Right - rc.Left, h = rc.Bottom - rc.Top;
            string title = Native.Title(hwnd);

            long now = Clock.Ms;
            long last;
            if (seen.TryGetValue(hwnd, out last) && now - last < 4000) return;
            seen[hwnd] = now;

            int style = Native.GetWindowLong(hwnd, -16);
            int exStyle = Native.GetWindowLong(hwnd, -20);
            string cls = Native.ClassName(hwnd);
            Log.Write("窗口出现：" + proc.ProcessName + " " + w + "x" + h + " class='" + cls + "' style=0x" + style.ToString("X")
                + " ex=0x" + exStyle.ToString("X") + " title='" + title + "'");

            // 只给"不闪任务栏"的程序补卡片：目前是 QQ
            // （企业微信走任务栏闪动 + 系统通知两条路，不猜它的小窗口，免得误报）
            if (meta.Key != "qq") return;

            // 消息弹窗特点：小、没有标题「QQ」/「企业微信」（那是主窗口）、不是整块聊天窗
            if (w < 180 || h < 70 || w > 720 || h > 420) return;
            if (string.Equals(title, meta.Name, StringComparison.OrdinalIgnoreCase)) return;

            watcher.FireFromWindow(hwnd);
        }
    }

    // ─────────────────────────── 设置窗口 ───────────────────────────
// ───────────────── 设置界面（仿岛仔：左侧导航 + 白色分组卡 + 绿色开关） ─────────────────
    public class SettingsForm : Form
    {
        private Stepper nWidth, nSeconds, nMax, nMargin;
        private ToggleSwitch cMuted, cSender, cStart, cHttp;
        private ToggleSwitch cDock, cDockHide, cDockAuto, cDockTaskbar;
        private Stepper nDockSize, nDockBottom;
        private ToggleSwitch cCursor;
        private TextBox tHotkey, tQqHotkey, tWecomHotkey, tFeishuHotkey, tDingtalkHotkey;
        private Panel[] pages;
        private NavItem[] navs;

        private static readonly Color PgBg = Color.FromArgb(244, 244, 247);
        private static readonly Color TxMain = Color.FromArgb(32, 32, 36);
        private static readonly Color TxSub = Color.FromArgb(142, 142, 150);

        public SettingsForm()
        {
            Config cfg = ToastManager.CurrentConfig;

            Text = "冒泡 · 设置";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(660, 600);
            BackColor = PgBg;
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Microsoft YaHei UI", 9f);
            DoubleBuffered = true;
            try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            BuildSidebar();

            pages = new Panel[5];
            pages[0] = BuildGeneral(cfg);
            pages[1] = BuildLook(cfg);
            pages[2] = BuildDock(cfg);
            pages[3] = BuildHotkeys(cfg);
            pages[4] = BuildAbout();
            for (int i = 0; i < pages.Length; i++)
            {
                pages[i].Bounds = new Rectangle(164, 0, 496, 549);
                pages[i].BackColor = PgBg;
                pages[i].Visible = false;
                Controls.Add(pages[i]);
            }

            Panel foot = new Panel();
            foot.Bounds = new Rectangle(164, 549, 496, 51);
            foot.BackColor = PgBg;
            Controls.Add(foot);

            Panel line = new Panel();
            line.Bounds = new Rectangle(20, 0, 456, 1);
            line.BackColor = Color.FromArgb(230, 230, 235);
            foot.Controls.Add(line);

            FlatButton ok = new FlatButton();
            ok.Text = "保存";
            ok.Accent = true;
            ok.Bounds = new Rectangle(392, 11, 84, 30);
            ok.Click += delegate { Apply(); };
            foot.Controls.Add(ok);

            FlatButton cancel = new FlatButton();
            cancel.Text = "取消";
            cancel.Bounds = new Rectangle(300, 11, 84, 30);
            cancel.DialogResult = DialogResult.Cancel;
            foot.Controls.Add(cancel);

            CancelButton = cancel;
            SelectPage(0);
        }

        // ───────────────── 左侧导航 ─────────────────
        private void BuildSidebar()
        {
            Panel side = new Panel();
            side.Bounds = new Rectangle(0, 0, 164, 600);
            side.BackColor = Color.FromArgb(237, 237, 241);
            Controls.Add(side);

            PictureBox pic = new PictureBox();
            pic.Bounds = new Rectangle(14, 12, 18, 18);
            pic.SizeMode = PictureBoxSizeMode.Zoom;
            try { pic.Image = Icon.ToBitmap(); } catch { }
            side.Controls.Add(pic);

            Label brand = new Label();
            brand.Text = "冒泡";
            brand.Font = new Font("Microsoft YaHei UI", 8.25f);
            brand.ForeColor = Color.FromArgb(118, 118, 126);
            brand.Bounds = new Rectangle(38, 13, 110, 18);
            brand.BackColor = Color.Transparent;
            side.Controls.Add(brand);

            Label g1 = new Label();
            g1.Text = "设置";
            g1.Font = new Font("Microsoft YaHei UI", 7.5f);
            g1.ForeColor = Color.FromArgb(152, 152, 160);
            g1.Bounds = new Rectangle(16, 40, 130, 16);
            g1.BackColor = Color.Transparent;
            side.Controls.Add(g1);

            string[] names = new string[] { "通用", "外观", "Dock", "唤醒", "关于" };
            string[] glyphs = new string[] { "gear", "look", "dock", "wake", "about" };
            Color[] colors = new Color[]
            {
                Color.FromArgb(124, 110, 250),
                Color.FromArgb(92, 118, 240),
                Color.FromArgb(58, 132, 240),
                Color.FromArgb(64, 140, 235),
                Color.FromArgb(150, 150, 160)
            };

            navs = new NavItem[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                NavItem it = new NavItem();
                it.Text = names[i];
                it.Glyph = glyphs[i];
                it.Accent = colors[i];
                it.Bounds = new Rectangle(8, 62 + i * 36, 148, 32);
                int idx = i;
                it.Click += delegate { SelectPage(idx); };
                side.Controls.Add(it);
                navs[i] = it;
            }

            Label ver = new Label();
            ver.Text = "v2.5.16";
            ver.Font = new Font("Microsoft YaHei UI", 7.5f);
            ver.ForeColor = Color.FromArgb(165, 165, 172);
            ver.Bounds = new Rectangle(16, 572, 100, 16);
            ver.BackColor = Color.Transparent;
            side.Controls.Add(ver);
        }

        private void SelectPage(int i)
        {
            for (int k = 0; k < pages.Length; k++)
            {
                pages[k].Visible = (k == i);
                navs[k].Selected = (k == i);
                navs[k].Invalidate();
            }
        }

        // ───────────────── 通用 ─────────────────
        private Panel BuildGeneral(Config c)
        {
            Panel p = NewPage("通用");

            Card card1 = NewCard(p, 54, 182);
            cMuted = ToggleRow(card1, "暂停提醒", "只记录、不弹卡片", 8, c.Muted);
            cSender = ToggleRow(card1, "显示发消息的人 / 群名", "关掉后卡片只显示应用名", 64, c.ShowSender);
            cStart = ToggleRow(card1, "开机自动启动", "登录后在托盘安静待着", 120, Startup.Enabled);
            Sep(card1, 62);
            Sep(card1, 118);

            p.Controls.Add(SectionLabel("高级", 20, 250));

            Card card2 = NewCard(p, 272, 76);
            cHttp = ToggleRow(card2, "本地调试端口 127.0.0.1:8757", "接口调试 / 演示卡片用", 8, c.Http);

            p.Controls.Add(SectionLabel("只监听微信、企业微信、飞书、钉钉和 QQ，其它程序不会弹卡片。", 20, 368));

            return p;
        }

        // ───────────────── 外观 ─────────────────
        private Panel BuildLook(Config c)
        {
            Panel p = NewPage("外观");

            p.Controls.Add(SectionLabel("卡片", 20, 48));
            Card card = NewCard(p, 68, 328);
            nWidth = NumRow(card, "卡片宽度", "太宽会挡住右上角的图标", 8, 300, 520, c.CardWidth, 10, "px");
            nSeconds = NumRow(card, "停留时间", "一张卡在屏幕上待多久", 72, 2, 30, c.CardSeconds, 1, "秒");
            nMax = NumRow(card, "同时显示", "短时间内来多条消息时最多叠几张", 136, 1, 6, c.MaxVisible, 1, "张");
            nMargin = NumRow(card, "屏幕边距", "卡片离屏幕边缘的距离", 200, 0, 60, c.Margin, 2, "px");

            Label st = RowTitle("显示屏幕", 18, 264 + 12);
            card.Controls.Add(st);
            Label sd = RowDesc("关 = 固定在主屏；开 = 跟着鼠标走", 18, 264 + 34);
            card.Controls.Add(sd);

            cCursor = new ToggleSwitch();
            cCursor.Checked = c.Screen == "cursor";
            cCursor.Bounds = new Rectangle(card.Width - 18 - 44, 264 + 18, 44, 24);
            card.Controls.Add(cCursor);

            Sep(card, 71);
            Sep(card, 135);
            Sep(card, 199);
            Sep(card, 263);

            p.Controls.Add(SectionLabel("改动点「保存」后立即生效。", 20, 404));
            return p;
        }

        // ───────────────── Dock ─────────────────
        private Panel BuildDock(Config c)
        {
            Panel p = NewPage("Dock");

            p.Controls.Add(SectionLabel("屏幕底边一条毛玻璃长条，把任意 exe 或快捷方式拖进来就能加。", 20, 48));

            Card card1 = NewCard(p, 78, 204);
            cDock = ToggleRow(card1, "显示 Dock 栏", "底部居中，图标点一下就唤起对应窗口", 8, c.DockOn);
            cDockHide = ToggleRow(card1, "自动隐藏", "鼠标离开就收起来，贴到屏幕底边再浮出来", 74, c.DockAutoHide);
            cDockAuto = ToggleRow(card1, "跟随任务栏", "任务栏上出现的应用（固定的、正在跑的）都排上 Dock，任务栏上没了就跟着消失", 140, c.DockAuto);
            Sep(card1, 72);
            Sep(card1, 138);

            Card card2 = NewCard(p, 296, 204);
            nDockSize = NumRow(card2, "图标大小", "32–72px，默认 48", 8, 32, 72, c.DockSize, 4, "px");
            nDockBottom = NumRow(card2, "离屏幕底边的距离", "0–300px，默认 8；想让它悬在任务栏上方就调大", 74, 0, 300, c.DockBottom, 2, "px");
            cDockTaskbar = ToggleRow(card2, "隐藏任务栏", "把 Windows 底部那条任务栏收起来，只留这条 Dock", 140, c.DockHideTaskbar);
            Sep(card2, 72);
            Sep(card2, 138);

            p.Controls.Add(SectionLabel("自己拖进来的应用按住图标左右拖就能换位置，右键可以移除；", 20, 512));
            p.Controls.Add(SectionLabel("点一下把窗口叫到前面，再点一下收回；在跑的下面有白点。", 20, 534));
            return p;
        }
        // ───────────────── 唤醒 ─────────────────
        private Panel BuildHotkeys(Config c)
        {
            Panel p = NewPage("唤醒");
            // 五家应用一屏放不下，页面允许纵向滚动（滚轮 / 右侧滚动条）


            Card card1 = NewCard(p, 46, 94);
            tHotkey = HotkeyCard(card1, "微信唤醒键",
                "必须跟微信快捷键设置中「显示/隐藏窗口」保持一致",
                "点框后按组合键；留空=不启用快捷键",
                c.WechatHotkey, "Ctrl+Alt+W", "微信");

            Card card2 = NewCard(p, 146, 94);
            tWecomHotkey = HotkeyCard(card2, "企业微信唤醒键",
                "必须跟企业微信快捷键设置中「新窗口打开当前聊天」保持一致",
                "点框后按组合键；留空=只点托盘图标",
                c.WecomHotkey, "Ctrl+O", "企业微信");

            Card card3 = NewCard(p, 246, 94);
            tFeishuHotkey = HotkeyCard(card3, "飞书唤醒键",
                "必须跟飞书快捷键设置中「显示/隐藏飞书」保持一致",
                "点框后按组合键；留空=只点托盘图标",
                c.FeishuHotkey, "Ctrl+Shift+W", "飞书");

            Card card4 = NewCard(p, 346, 94);
            tDingtalkHotkey = HotkeyCard(card4, "钉钉唤醒键",
                "必须跟钉钉快捷键设置中「激活窗口」保持一致（钉钉可能需要自行去钉钉设置中设置激活窗口快捷键）",
                "点框后按组合键；留空=只点托盘图标",
                c.DingtalkHotkey, "Ctrl+Alt+Shift+W", "钉钉");

            Card card5 = NewCard(p, 446, 94);
            tQqHotkey = HotkeyCard(card5, "QQ 唤醒键",
                "必须跟 QQ 快捷键设置中「打开最新未读消息窗口」保持一致",
                "点框后按组合键；留空=只点托盘图标",
                c.QqHotkey, "Ctrl+Alt+Z", "QQ");

            return p;
        }

        // ───────────────── 关于 ─────────────────
        private Panel BuildAbout()
        {
            Panel p = NewPage("关于");

            Card card = NewCard(p, 54, 186);
            card.Controls.Add(RowTitle("冒泡 2.5.16", 18, 16));

            Label d = RowDesc("微信、企业微信、飞书、钉钉、QQ 来消息时，右上角弹一张卡，点一下就把窗口叫出来；屏幕底部还有一条 Dock 栏，列着正在运行的这几家，点图标一样能唤起。（本APP借鉴了岛仔，纯自己做的玩的，不喜勿喷，谢谢！！！）", 18, 42);
            d.Width = 420;
            d.Height = 84;
            card.Controls.Add(d);

            FlatButton open = new FlatButton();
            open.Text = "打开数据目录";
            open.Bounds = new Rectangle(318, 136, 120, 30);
            open.Click += delegate { try { Process.Start("explorer.exe", Config.Dir); } catch { } };
            card.Controls.Add(open);

            Label tip = SectionLabel("设置保存在这个目录的 config.json 里。", 20, 256);
            p.Controls.Add(tip);
            return p;
        }

        // ───────────────── 小工具 ─────────────────
        private Panel NewPage(string title)
        {
            Panel p = new Panel();
            p.BackColor = PgBg;

            Label t = new Label();
            t.Text = title;
            t.Font = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold);
            t.ForeColor = TxMain;
            t.Bounds = new Rectangle(20, 16, 300, 26);
            p.Controls.Add(t);
            return p;
        }

        private Label SectionLabel(string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = new Font("Microsoft YaHei UI", 8.25f);
            l.ForeColor = TxSub;
            l.Bounds = new Rectangle(x, y, 430, 18);
            l.BackColor = Color.Transparent;
            return l;
        }

        private Card NewCard(Panel page, int y, int h)
        {
            Card card = new Card();
            card.Bounds = new Rectangle(20, y, 456, h);
            page.Controls.Add(card);
            return card;
        }

        private void Sep(Card card, int y)
        {
            card.Lines.Add(y);
            card.Invalidate();
        }

        private Label RowTitle(string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = new Font("Microsoft YaHei UI", 9.5f);
            l.ForeColor = TxMain;
            l.Bounds = new Rectangle(x, y, 300, 22);
            l.BackColor = Color.Transparent;
            return l;
        }

        private Label RowDesc(string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = new Font("Microsoft YaHei UI", 8.25f);
            l.ForeColor = TxSub;
            l.Bounds = new Rectangle(x, y, 300, 18);
            l.BackColor = Color.Transparent;
            return l;
        }

        private ToggleSwitch ToggleRow(Card card, string title, string desc, int y, bool val)
        {
            card.Controls.Add(RowTitle(title, 18, y + 8));
            card.Controls.Add(RowDesc(desc, 18, y + 30));

            ToggleSwitch sw = new ToggleSwitch();
            sw.Checked = val;
            sw.Bounds = new Rectangle(card.Width - 18 - 44, y + 14, 44, 24);
            card.Controls.Add(sw);
            return sw;
        }

        private Stepper NumRow(Card card, string title, string desc, int y, int min, int max, int val, int step, string unit)
        {
            card.Controls.Add(RowTitle(title, 18, y + 14));
            card.Controls.Add(RowDesc(desc, 18, y + 36));

            Stepper n = new Stepper();
            n.Minimum = min;
            n.Maximum = max;
            n.Step = step;
            n.Unit = unit;
            n.Value = Math.Min(max, Math.Max(min, val));
            n.Bounds = new Rectangle(card.Width - 18 - 96, y + 17, 96, 30);
            card.Controls.Add(n);
            return n;
        }

        private TextBox HotkeyCard(Card card, string title, string tip, string hint, string val, string def, string tag)
        {
            // 卡片矮的时候（唤醒页多个应用并排）把内部行距收紧，不然会顶出卡片
            bool small = card.Height < 120;
            bool tiny = card.Height < 100;
            int yTip = tiny ? 6 : (small ? 8 : 12);
            int yTitle = tiny ? 26 : (small ? 28 : 36);
            int yPill = tiny ? 46 : (small ? 48 : 60);
            int yHint = tiny ? 74 : (small ? 80 : 96);

            Label tp = new Label();
            tp.Font = new Font("Microsoft YaHei UI", 8.25f);
            tp.Text = tip;
            tp.ForeColor = Color.FromArgb(198, 112, 26);
            tp.BackColor = Color.Transparent;

            // 提示语太长（比如钉钉那句带括号补充的）就折成两行，代价是省掉下面那行灰色小字
            bool twoLine = System.Windows.Forms.TextRenderer.MeasureText(tip, tp.Font).Width > 420;
            bool noHint = false;
            if (twoLine)
            {
                int cut = tip.IndexOf('（');
                if (cut <= 0) cut = tip.Length / 2;
                tp.Text = tip.Substring(0, cut) + "\n" + tip.Substring(cut);
                tp.Bounds = new Rectangle(18, yTip - 2, 424, 36);
                yTitle += 14;
                yPill += 14;
                noHint = true;
            }
            else
            {
                tp.Bounds = new Rectangle(18, yTip, 424, 18);
            }
            card.Controls.Add(tp);

            card.Controls.Add(RowTitle(title, 18, yTitle));

            InputPill hp = new InputPill(val);
            hp.Bounds = new Rectangle(18, yPill, 140, small ? 30 : 32);
            card.Controls.Add(hp);

            TextBox box = hp.Box;
            box.ReadOnly = true;
            box.Cursor = Cursors.Hand;
            box.ShortcutsEnabled = false;
            box.Text = val;
            box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                if (e.KeyCode == Keys.Back || e.KeyCode == Keys.Delete) { box.Text = ""; return; }
                string t = Hotkey.Describe(e.KeyCode, Control.ModifierKeys);
                if (t != null) box.Text = t;
            };

            FlatButton test = new FlatButton();
            test.Text = "测试";
            test.Bounds = new Rectangle(166, yPill + 2, 62, 28);
            test.Click += delegate
            {
                if (string.IsNullOrEmpty(box.Text)) { MessageBox.Show("还没有设置快捷键。", "冒泡"); return; }
                if (Hotkey.Send(box.Text)) Log.Write("设置里测试" + tag + "快捷键 " + box.Text);
                else MessageBox.Show("组合键格式不对，请重新按住组合键输入。", "冒泡");
            };
            card.Controls.Add(test);

            FlatButton dft = new FlatButton();
            dft.Text = "默认";
            dft.Bounds = new Rectangle(236, yPill + 2, 62, 28);
            dft.Click += delegate { box.Text = def; };
            card.Controls.Add(dft);

            if (!noHint)
            {
                Label h = new Label();
                h.Text = hint;
                h.Font = new Font("Microsoft YaHei UI", 8.25f);
                h.ForeColor = TxSub;
                h.Bounds = new Rectangle(18, yHint, 400, 18);
                h.BackColor = Color.Transparent;
                card.Controls.Add(h);
            }

            return box;
        }

        private void Apply()
        {
            Config c = ToastManager.CurrentConfig;
            c.CardWidth = (int)nWidth.Value;
            c.CardSeconds = (int)nSeconds.Value;
            c.MaxVisible = (int)nMax.Value;
            c.Margin = (int)nMargin.Value;
            c.Screen = cCursor.Checked ? "cursor" : "primary";
            c.Muted = cMuted.Checked;
            c.ShowSender = cSender.Checked;
            c.Http = cHttp.Checked;
            c.WechatHotkey = tHotkey.Text.Trim();
            c.QqHotkey = tQqHotkey.Text.Trim();
            c.WecomHotkey = tWecomHotkey.Text.Trim();
            c.FeishuHotkey = tFeishuHotkey.Text.Trim();
            c.DingtalkHotkey = tDingtalkHotkey.Text.Trim();
            c.DockOn = cDock.Checked;
            c.DockSize = (int)nDockSize.Value;
            c.DockBottom = (int)nDockBottom.Value;
            c.DockAutoHide = cDockHide.Checked;
            c.DockAuto = cDockAuto.Checked;
            c.DockHideTaskbar = cDockTaskbar.Checked;
            c.Save();
            Startup.Set(cStart.Checked);
            Log.Write("设置已保存");
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    // ───────────────── 圆角白卡 ─────────────────
    internal class Card : Panel
    {
        public System.Collections.Generic.List<int> Lines = new System.Collections.Generic.List<int>();

        public Card()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        public static System.Drawing.Drawing2D.GraphicsPath Round(Rectangle r, int rad)
        {
            System.Drawing.Drawing2D.GraphicsPath gp = new System.Drawing.Drawing2D.GraphicsPath();
            int d = rad * 2;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            gp.AddArc(r.X, r.Y, d, d, 180, 90);
            gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            gp.CloseFigure();
            return gp;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (System.Drawing.Drawing2D.GraphicsPath gp = Round(r, 12))
            {
                using (SolidBrush b = new SolidBrush(Color.White)) e.Graphics.FillPath(b, gp);
                using (Pen pen = new Pen(Color.FromArgb(233, 233, 238))) e.Graphics.DrawPath(pen, gp);
            }
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
            using (Pen lp = new Pen(Color.FromArgb(236, 236, 242)))
                foreach (int y in Lines)
                    e.Graphics.DrawLine(lp, 18, y, Width - 18, y);
            base.OnPaint(e);
        }
    }

    // ───────────────── 左侧导航项 ─────────────────
    internal class NavItem : Panel
    {
        public bool Selected;
        public Color Accent = Color.Gray;
        public string Glyph = "·";
        private bool hover;

        public NavItem()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            if (Selected || hover)
            {
                Color bg = Selected ? Color.FromArgb(224, 224, 231) : Color.FromArgb(233, 233, 239);
                using (System.Drawing.Drawing2D.GraphicsPath gp = Card.Round(new Rectangle(0, 0, Width - 1, Height - 1), 8))
                using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, gp);
            }

            Rectangle ir = new Rectangle(6, 5, 22, 22);
            using (System.Drawing.Drawing2D.GraphicsPath gp = Card.Round(ir, 7))
            using (System.Drawing.Drawing2D.LinearGradientBrush lb = new System.Drawing.Drawing2D.LinearGradientBrush(
                new Rectangle(ir.X, ir.Y, ir.Width, ir.Height), Lighten(Accent, 0.26), Accent, 90f))
                g.FillPath(lb, gp);

            DrawIcon(g, ir);

            using (Font tf = new Font("Microsoft YaHei UI", 9f))
            using (SolidBrush tb = new SolidBrush(Selected ? TxMainOf() : Color.FromArgb(70, 70, 78)))
            {
                StringFormat sf2 = new StringFormat();
                sf2.LineAlignment = StringAlignment.Center;
                g.DrawString(Text, tf, tb, new RectangleF(38, 0, Width - 44, Height), sf2);
            }
        }

        private static Color Lighten(Color c, double t)
        {
            int r = (int)(c.R + (255 - c.R) * t);
            int gg = (int)(c.G + (255 - c.G) * t);
            int b = (int)(c.B + (255 - c.B) * t);
            return Color.FromArgb(Math.Min(255, r), Math.Min(255, gg), Math.Min(255, b));
        }

        // 24×24 网格里的白色图标，画进 ir 里
        private void DrawIcon(Graphics g, Rectangle ir)
        {
            System.Drawing.Drawing2D.GraphicsState st = g.Save();
            g.TranslateTransform(ir.X, ir.Y);
            g.ScaleTransform(ir.Width / 24f, ir.Height / 24f);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            using (Pen p = new Pen(Color.White, 2.2f))
            using (SolidBrush wb = new SolidBrush(Color.White))
            {
                p.StartCap = System.Drawing.Drawing2D.LineCap.Round;
                p.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                p.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;

                if (Glyph == "gear")
                {
                    // 齿轮：圆环 + 8 个齿
                    using (Pen p2 = new Pen(Color.White, 2.6f))
                    {
                        p2.StartCap = System.Drawing.Drawing2D.LineCap.Round;
                        p2.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                        g.DrawEllipse(p2, 12 - 4.7f, 12 - 4.7f, 9.4f, 9.4f);
                    }
                    using (Pen p3 = new Pen(Color.White, 3.2f))
                    {
                        p3.StartCap = System.Drawing.Drawing2D.LineCap.Flat;
                        p3.EndCap = System.Drawing.Drawing2D.LineCap.Flat;
                        for (int i = 0; i < 8; i++)
                        {
                            double a = i * Math.PI / 4;
                            float x1 = (float)(12 + Math.Cos(a) * 5.6);
                            float y1 = (float)(12 + Math.Sin(a) * 5.6);
                            float x2 = (float)(12 + Math.Cos(a) * 8.6);
                            float y2 = (float)(12 + Math.Sin(a) * 8.6);
                            g.DrawLine(p3, x1, y1, x2, y2);
                        }
                    }
                }
                else if (Glyph == "look")
                {
                    // 外观：圆里刷一半白（明暗对比）
                    g.DrawEllipse(p, 12 - 6.2f, 12 - 6.2f, 12.4f, 12.4f);
                    using (System.Drawing.Drawing2D.GraphicsPath half = new System.Drawing.Drawing2D.GraphicsPath())
                    {
                        half.AddArc(12 - 5.0f, 12 - 5.0f, 10f, 10f, -90, 180);
                        half.CloseFigure();
                        g.FillPath(wb, half);
                    }
                }
                else if (Glyph == "dock")
                {
                    // Dock：一条圆角长条 + 三个圆点
                    using (System.Drawing.Drawing2D.GraphicsPath bar = Card.Round(
                        Rectangle.Round(new RectangleF(3.2f, 8.6f, 17.6f, 6.6f)), 3))
                        g.FillPath(wb, bar);
                    g.FillEllipse(wb, 7.4f, 18.4f, 1.9f, 1.9f);
                    g.FillEllipse(wb, 11.1f, 18.4f, 1.9f, 1.9f);
                    g.FillEllipse(wb, 14.8f, 18.4f, 1.9f, 1.9f);
                }                else if (Glyph == "wake")
                {
                    // 唤醒：闪电
                    System.Drawing.PointF[] bolt = new System.Drawing.PointF[]
                    {
                        new System.Drawing.PointF(13.6f, 3.4f),
                        new System.Drawing.PointF(6.6f, 13.2f),
                        new System.Drawing.PointF(11.2f, 13.2f),
                        new System.Drawing.PointF(10.0f, 20.6f),
                        new System.Drawing.PointF(17.4f, 10.6f),
                        new System.Drawing.PointF(12.7f, 10.6f)
                    };
                    g.FillPolygon(wb, bolt);
                }
                else
                {
                    // 关于：圆圈 + i
                    g.DrawEllipse(p, 12 - 6.4f, 12 - 6.4f, 12.8f, 12.8f);
                    g.FillEllipse(wb, 10.7f, 6.6f, 2.6f, 2.6f);
                    using (System.Drawing.Drawing2D.GraphicsPath bar = Card.Round(Rectangle.Round(new RectangleF(10.9f, 10.4f, 2.2f, 7.0f)), 1))
                        g.FillPath(wb, bar);
                }
            }
            g.Restore(st);
        }

        private static Color TxMainOf() { return Color.FromArgb(28, 28, 32); }
    }

    // ───────────────── 绿色开关 ─────────────────
    internal class ToggleSwitch : Control
    {
        private bool _checked;

        public bool Checked
        {
            get { return _checked; }
            set { if (_checked != value) { _checked = value; Invalidate(); } }
        }

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Size = new Size(44, 24);
            Cursor = Cursors.Hand;
        }

        protected override void OnClick(EventArgs e)
        {
            _checked = !_checked;
            Invalidate();
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            int w = Width - 1, h = Height - 1;
            Color track = _checked ? Color.FromArgb(52, 199, 108) : Color.FromArgb(214, 214, 221);
            using (System.Drawing.Drawing2D.GraphicsPath gp = Card.Round(new Rectangle(0, 0, w, h), h / 2))
            using (SolidBrush b = new SolidBrush(track)) g.FillPath(b, gp);

            int kd = h - 4;
            int kx = _checked ? (w - kd - 2) : 2;
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(28, 0, 0, 0))) g.FillEllipse(sh, kx, 3, kd, kd);
            using (SolidBrush kb = new SolidBrush(Color.White)) g.FillEllipse(kb, kx, 2, kd, kd);
        }
    }
    // ───────────────── 分段选择器（主屏 / 鼠标所在屏） ─────────────────
    internal class Segmented : Control
    {
        public string[] Items = new string[0];
        private int _index;

        public int SelectedIndex
        {
            get { return _index; }
            set { _index = value; Invalidate(); }
        }

        public Segmented()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Size = new Size(146, 30);
            Cursor = Cursors.Hand;
        }

        private int HitIndex(int x)
        {
            if (Items.Length == 0) return 0;
            int w = (Width - (Items.Length - 1) * 4) / Items.Length;
            int i = x / (w + 4);
            if (i < 0) i = 0;
            if (i > Items.Length - 1) i = Items.Length - 1;
            return i;
        }

        protected override void OnClick(EventArgs e)
        {
            int i = HitIndex(PointToClient(Cursor.Position).X);
            if (i != _index) { _index = i; Invalidate(); }
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            if (Items.Length == 0) return;

            int gap = 4;
            int w = (Width - (Items.Length - 1) * gap) / Items.Length;
            for (int i = 0; i < Items.Length; i++)
            {
                Rectangle r = new Rectangle(i * (w + gap), 0, w, Height - 1);
                bool on = (i == _index);
                Color fill = on ? Color.FromArgb(62, 123, 250) : Color.FromArgb(240, 240, 245);
                Color text = on ? Color.White : Color.FromArgb(72, 72, 80);
                using (System.Drawing.Drawing2D.GraphicsPath gp = Card.Round(r, 7))
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, gp);
                TextRenderer.DrawText(g, Items[i], new Font("Microsoft YaHei UI", 8.25f), r, text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

    // ───────────────── 数字步进器（值 + 上下箭头） ─────────────────
    }
    // ───────────────── 圆角输入框 ─────────────────
    internal class InputPill : Panel
    {
        public TextBox Box;

        public InputPill(string text)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Size = new Size(420, 34);

            Box = new TextBox();
            Box.BorderStyle = BorderStyle.None;
            Box.BackColor = Color.FromArgb(244, 244, 248);
            Box.ForeColor = Color.FromArgb(40, 40, 46);
            Box.Font = new Font("Microsoft YaHei UI", 9f);
            Box.Text = text;
            Box.Bounds = new Rectangle(10, 9, 400, 20);
            Controls.Add(Box);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Box != null) Box.Width = Width - 20;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (System.Drawing.Drawing2D.GraphicsPath gp = Card.Round(new Rectangle(1, 1, Width - 3, Height - 3), 8))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(244, 244, 248))) e.Graphics.FillPath(b, gp);
                using (Pen pen = new Pen(Color.FromArgb(203, 203, 214), 1.4f)) e.Graphics.DrawPath(pen, gp);
            }
            base.OnPaint(e);
        }
    }
    // ───────────────── 数字步进器（值 + 上下箭头） ─────────────────
    internal class Stepper : Control
    {
        public int Minimum = 0;
        public int Maximum = 100;
        public int Step = 1;
        public string Unit = "";
        private int _value;
        private int hot = -1;

        public int Value
        {
            get { return _value; }
            set
            {
                int v = value;
                if (v < Minimum) v = Minimum;
                if (v > Maximum) v = Maximum;
                if (v != _value) { _value = v; Invalidate(); }
            }
        }

        public Stepper()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Size = new Size(96, 30);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = -1;
            if (e.X > Width - 30)
                h = e.Y < Height / 2 ? 0 : 1;
            if (h != hot) { hot = h; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (hot != -1) { hot = -1; Invalidate(); }
            base.OnMouseLeave(e);
        }

        protected override void OnClick(EventArgs e)
        {
            Point p = PointToClient(Cursor.Position);
            if (p.X > Width - 30)
            {
                Value = p.Y < Height / 2 ? _value + Step : _value - Step;
            }
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            using (System.Drawing.Drawing2D.GraphicsPath gp = Card.Round(new Rectangle(1, 1, Width - 3, Height - 3), 8))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(244, 244, 248))) g.FillPath(b, gp);
                using (Pen pen = new Pen(Color.FromArgb(203, 203, 214), 1.4f)) g.DrawPath(pen, gp);
            }

            string txt = _value + "  " + Unit;
            TextRenderer.DrawText(g, txt, new Font("Microsoft YaHei UI", 9f), new Rectangle(6, 0, Width - 34, Height),
                Color.FromArgb(40, 40, 46), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            // 上下箭头
            int cx = Width - 15;
            for (int i = 0; i < 2; i++)
            {
                Color c = (hot == i) ? Color.FromArgb(62, 123, 250) : Color.FromArgb(150, 150, 160);
                int cy = i == 0 ? Height / 2 - 8 : Height / 2 + 8;
                Point[] tri = i == 0
                    ? new Point[] { new Point(cx - 5, cy + 3), new Point(cx + 5, cy + 3), new Point(cx, cy - 3) }
                    : new Point[] { new Point(cx - 5, cy - 3), new Point(cx + 5, cy - 3), new Point(cx, cy + 3) };
                using (SolidBrush b = new SolidBrush(c)) g.FillPolygon(b, tri);
            }
        }
    }

    // ───────────────── 扁平按钮 ─────────────────

    // ───────────────── 扁平按钮 ─────────────────

    // ───────────────── 扁平按钮 ─────────────────
    internal class FlatButton : Button
    {
        public bool Accent;

        public FlatButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Font = new Font("Microsoft YaHei UI", 9f);
            Cursor = Cursors.Hand;
        }

        protected override void OnParentChanged(EventArgs e)
        {
            base.OnParentChanged(e);
            // 直接铺上父容器底色，不用透明背景（Button 的透明背景在重绘时会留下白色底块）
            BackColor = BgColor();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (SolidBrush b = new SolidBrush(BackColor)) e.Graphics.FillRectangle(b, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            Color fill = Accent ? Color.FromArgb(62, 123, 250) : Color.FromArgb(232, 232, 238);
            Color text = Accent ? Color.White : Color.FromArgb(58, 58, 64);
            bool hot = ClientRectangle.Contains(PointToClient(Cursor.Position));
            if (hot)
                fill = Accent ? Color.FromArgb(48, 108, 232) : Color.FromArgb(224, 224, 232);

            // 4 倍超采样画胶囊底，缩回来边缘才真正顺滑（1x 抗锯齿在 16px 小圆角上会有台阶感）
            Color bg = BgColor();
            const int SS = 6;
            int w = Width, h = Height;
            if (w > 0 && h > 0)
            {
                using (Bitmap bmp = new Bitmap(w * SS, h * SS, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    using (Graphics gb = Graphics.FromImage(bmp))
                    {
                        gb.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        gb.Clear(bg);
                        Rectangle rr = new Rectangle(0, 0, w * SS - 1, h * SS - 1);
                        int rad = (h * SS) / 2;                       // 全圆角，即胶囊形
                        if (rad > rr.Width / 2) rad = rr.Width / 2;
                        using (System.Drawing.Drawing2D.GraphicsPath gp = Card.Round(rr, rad))
                        using (SolidBrush b = new SolidBrush(fill)) gb.FillPath(b, gp);
                    }
                    // 用双线性缩小：bicubic 会在圆角处过冲出一圈白点
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    g.DrawImage(bmp, new Rectangle(0, 0, w, h));
                }
            }

            TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height), text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        protected override void OnMouseEnter(EventArgs e) { Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Invalidate(); base.OnMouseLeave(e); }

        // 取自身所在容器的实际底色，用来铺底，避免控件矩形内留下透明/浅色描边
        private Color BgColor()
        {
            Control c = Parent;
            while (c != null)
            {
                if (c is Card) return Color.White;          // 卡片里的按钮，底是白卡
                if (c.BackColor.A == 255) return c.BackColor;
                c = c.Parent;
            }
            return Color.FromArgb(244, 244, 247);
        }
    }

    // ─────────────────────────── Program ───────────────────────────
    public static class Program
    {
        public static Config ConfigStatic;
        public static ShellHookWatcher WatcherStatic;
        public static HostForm MainForm;
        public static HttpServer Server;

        private static readonly List<Action> pending = new List<Action>();

        public static void Post(Action a)
        {
            lock (pending) pending.Add(a);
            if (MainForm != null && MainForm.IsHandleCreated)
            {
                try { MainForm.BeginInvoke(new Action(Flush)); } catch { }
            }
        }

        // 界面线程心跳：卡住超过 3 秒记日志，超过 25 秒直接重启自己（宁可重启也不能让用户点不动屏幕）
        public static long UiBeat;
        private static void StartUiWatchdog()
        {
            Thread t = new Thread(delegate()
            {
                bool reported = false;
                while (true)
                {
                    Thread.Sleep(1000);
                    long idle = Clock.Ms - Interlocked.Read(ref UiBeat);
                    if (idle < 3000) { reported = false; continue; }
                    if (!reported)
                    {
                        Log.Write("界面线程已阻塞约 " + (idle / 1000) + " 秒");
                        reported = true;
                    }
                    if (idle > 25000)
                    {
                        Log.Write("界面线程阻塞过久，重启自身");
                        try { Process.Start(Application.ExecutablePath); } catch { }
                        Environment.Exit(2);
                    }
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private static void Flush()
        {
            Action[] list;
            lock (pending) { list = pending.ToArray(); pending.Clear(); }
            foreach (Action a in list)
            {
                try { a(); } catch (Exception ex) { Log.Write("任务异常：" + ex.Message); }
            }
        }

        [STAThread]
        static void Main(string[] args)
        {
            // --quiet 是开机自启用，启动后安静待在托盘里；手动双击 exe 则顺手打开设置界面
            bool quiet = false;
            foreach (string a in args)
                if (string.Equals(a, "--quiet", StringComparison.OrdinalIgnoreCase)) quiet = true;

            bool created;
            using (Mutex mutex = new Mutex(true, "Global\\InfoAlertHost", out created))
            {
                if (!created)
                {
                    // 已经在跑了：双击 exe 等于"把设置界面叫出来"
                    Log.Write("已有实例在运行 → 唤起设置界面");
                    try
                    {
                        using (EventWaitHandle ev = EventWaitHandle.OpenExisting("Global\\InfoAlertOpenSettings"))
                            ev.Set();
                    }
                    catch (Exception ex)
                    {
                        Log.Write("唤起设置失败：" + ex.Message);
                        MessageBox.Show(
                            "冒泡已经在运行了。\n\n右键任务栏托盘里的「冒泡」图标，可以打开设置、演示卡片或退出。",
                            "冒泡", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    return;
                }

                EventWaitHandle openEv = null;
                try
                {
                    openEv = new EventWaitHandle(false, EventResetMode.AutoReset, "Global\\InfoAlertOpenSettings");
                }
                catch (Exception ex) { Log.Write("创建设置事件失败：" + ex.Message); }

                try
                {
                    Native.SetProcessDPIAware();
                    bool needsElevationHint = false;
                    if (needsElevationHint) { }

                    ConfigStatic = Config.Load();
                    ToastManager.CurrentConfig = ConfigStatic;

                    // 老版本写进注册表的启动项没有 --quiet，会导致开机时弹设置界面，这里顺手纠正
                    if (Startup.Enabled) Startup.Set(true);
                    Store.Load();

                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);

                    MainForm = new HostForm();
                    IntPtr handle = MainForm.Handle; // 先建句柄再注册 hook

                    WatcherStatic = new ShellHookWatcher();
                    new WindowShowGuard(WatcherStatic).Attach();
                    if (ConfigStatic.ToastWatch) new ToastNotifWatcher(WatcherStatic).Start();

                    Server = new HttpServer();
                    if (ConfigStatic.Http) Server.Start(ConfigStatic.Port);
                    else Log.Write("本地调试端口已关闭（配置里 http=false）");

                    Timer pump = new Timer();
                    pump.Interval = 120;
                    pump.Tick += delegate { Interlocked.Exchange(ref UiBeat, Clock.Ms); Flush(); };
                    pump.Start();

                    StartUiWatchdog();

                    SetupTray();
                    DockManager.Apply(ConfigStatic);

                    // 双击 exe 启动（不带 --quiet）→ 直接把设置界面打开
                    if (!quiet)
                    {
                        Timer first = new Timer();
                        first.Interval = 450;
                        first.Tick += delegate
                        {
                            first.Stop();
                            first.Dispose();
                            OpenSettings();
                        };
                        first.Start();
                    }

                    // 程序已在运行时，用户又双击了一次 exe：后起的那个会 set 这个事件，我们负责弹设置
                    if (openEv != null)
                    {
                        Thread evThread = new Thread(delegate()
                        {
                            while (true)
                            {
                                try
                                {
                                    openEv.WaitOne();
                                    if (MainForm != null && MainForm.IsHandleCreated)
                                        MainForm.BeginInvoke((MethodInvoker)delegate { OpenSettings(); });
                                }
                                catch { }
                            }
                        });
                        evThread.IsBackground = true;
                        evThread.Start();
                    }

                    Application.ApplicationExit += delegate
                    {
                        try { TrayDispose(); } catch { }
                    };

                    Application.Run(MainForm);
                }
                catch (Exception ex)
                {
                    Log.Write("启动失败：" + ex);
                    MessageBox.Show("冒泡服务启动失败：" + ex.Message + "\n日志：" + Config.LogPath, "冒泡");
                }
            }
        }

        private static NotifyIcon tray;
        private static ContextMenuStrip menu;
        private static SettingsForm settingsForm;
        private static bool settingsOpen;

        public static void OpenSettings()
        {
            if (settingsOpen)
            {
                // 已经开着了，别叠第二层；把它拉到最前就行
                try
                {
                    if (settingsForm != null && settingsForm.Visible)
                    {
                        settingsForm.Activate();
                        settingsForm.BringToFront();
                    }
                }
                catch { }
                return;
            }
            settingsOpen = true;
            try
            {
                using (SettingsForm f = new SettingsForm())
                {
                    settingsForm = f;
                    if (f.ShowDialog() == DialogResult.OK)
                    {
                        // 宽高/边距/静音等即时生效；下一张卡片就用新尺寸
                        ToastManager.CurrentConfig = ConfigStatic;
                        Log.Write("应用新设置：宽 " + ConfigStatic.CardWidth + "，停留 " + ConfigStatic.CardSeconds + " 秒");
                        DockManager.Apply(ConfigStatic);
                    }
                }
            }
            catch (Exception ex) { Log.Write("打开设置失败：" + ex.Message); }
            finally { settingsOpen = false; settingsForm = null; }
        }

        // 托盘图标：优先用 exe 内嵌的自家图标（/win32icon 打进程序），失败则退回系统信息图标
        private static Icon LoadAppIcon()
        {
            try
            {
                Icon ico = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (ico != null) return ico;
            }
            catch { }
            try
            {
                Icon ico = Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName);
                if (ico != null) return ico;
            }
            catch { }
            return SystemIcons.Information;
        }

        private static void SetupTray()
        {
            tray = new NotifyIcon();
            tray.Icon = LoadAppIcon();
            tray.Text = "冒泡 ·  macOS 风格卡片";
            menu = new ContextMenuStrip();
            menu.Items.Add("显示演示卡片", null, delegate { Post(delegate { DemoCard(); }); });
            menu.Items.Add("关闭所有卡片", null, delegate { Post(delegate { ToastManager.CloseAllNow(); }); });
            menu.Items.Add("设置…", null, delegate { Post(delegate { OpenSettings(); }); });
            ToolStripMenuItem mute = new ToolStripMenuItem("暂停提醒");
            mute.CheckOnClick = true;
            mute.Checked = ConfigStatic.Muted;
            mute.Click += delegate
            {
                ConfigStatic.Muted = mute.Checked;
                ConfigStatic.Save();
            };
            menu.Items.Add(mute);
            ToolStripMenuItem start = new ToolStripMenuItem("开机启动");
            start.CheckOnClick = true;
            start.Checked = Startup.Enabled;
            start.Click += delegate
            {
                Startup.Set(start.Checked);
                Log.Write("开机启动：" + (start.Checked ? "开" : "关"));
            };
            menu.Items.Add(start);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("打开数据目录", null, delegate
            {
                try { Process.Start("explorer.exe", Config.Dir); } catch { }
            });
            menu.Items.Add("清空历史", null, delegate { Post(delegate { Store.Clear(); }); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("关于 冒泡 2.5.16", null, delegate
            {
                MessageBox.Show(
                    "冒泡 2.5.16\n\n右上角 macOS 风格卡片通知，屏幕底部还有一条 Dock 栏。\n支持微信、企业微信、飞书、钉钉、QQ。\n配置目录：" + Config.Dir,
                    "冒泡", MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
            menu.Items.Add("退出", null, delegate
            {
                try { tray.Visible = false; } catch { }
                Application.Exit();
            });
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { Post(delegate { DemoCard(); }); };
            tray.Visible = true;
        }

        private static void DemoCard()
        {
            AlertItem it = new AlertItem();
            it.Id = "demo" + DateTime.Now.Ticks;
            it.AppKey = "wechat"; it.AppName = "微信"; it.AppColor = "#07C160";
            it.Title = "冒泡演示"; it.Body = "这是一张 macOS 风格卡片，点击可唤起应用";
            it.Count = 1; it.At = Clock.Ms;
            ToastManager.Show(it, IntPtr.Zero, "");
        }

        private static void TrayDispose()
        {
            if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
        }

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
    }
}


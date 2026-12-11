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
                    + "  \"toast_watch\": " + (ToastWatch ? "true" : "false") + "\n"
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
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr hWnd);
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
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rc);
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);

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
                    {
                        Icon ico = Icon.ExtractAssociatedIcon(exe);
                        if (ico != null) img = ico.ToBitmap();
                    }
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
        private readonly int pad = 22;
        private int cardW, cardH;
        private float alpha;
        private bool closing;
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
        private static readonly Color DarkBg = Color.FromArgb(244, 32, 32, 36);
        private static readonly Color LightBg = Color.FromArgb(246, 250, 250, 251);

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
            try { if (tick != null) { tick.Stop(); tick.Dispose(); tick = null; } } catch { }
            closing = true;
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
                            while (Clock.Ms - th < 2500)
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
                        else Native.FlashWindowEx(hwnd);
                        return;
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

        public static bool ClickTrayIcon(string name)
        {
            Native.POINT old;
            bool haveOld = Native.GetCursorPos(out old);
            try
            {
                Rectangle r;
                // 1) 图标就在任务栏可见区 → 直接点
                if (FindIcon(name, out r) && IsInTrayZone(r)) { ClickAt(r); return true; }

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

            pages = new Panel[4];
            pages[0] = BuildGeneral(cfg);
            pages[1] = BuildLook(cfg);
            pages[2] = BuildHotkeys(cfg);
            pages[3] = BuildAbout();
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

            string[] names = new string[] { "通用", "外观", "唤醒", "关于" };
            string[] glyphs = new string[] { "gear", "look", "wake", "about" };
            Color[] colors = new Color[]
            {
                Color.FromArgb(124, 110, 250),
                Color.FromArgb(92, 118, 240),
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
            ver.Text = "v1.1.0";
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
            card.Controls.Add(RowTitle("冒泡 1.1.0", 18, 16));

            Label d = RowDesc("微信、企业微信、飞书、钉钉、QQ 来消息时，右上角弹一张卡，点一下就把窗口叫出来。（本APP借鉴了岛仔，纯自己做的玩的，不喜勿喷，谢谢！！！）", 18, 42);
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
                else if (Glyph == "wake")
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

        private static void OpenSettings()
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
            menu.Items.Add("关于 冒泡 1.1.0", null, delegate
            {
                MessageBox.Show(
                    "冒泡 1.1.0\n\n右上角 macOS 风格卡片通知，支持微信、企业微信、飞书、钉钉、QQ。\n配置目录：" + Config.Dir,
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


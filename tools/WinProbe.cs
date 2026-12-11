// 诊断用：列窗口 / 模拟点击 / 检测进程是否响应
// 用法：
//   WinProbe.exe list <pid>
//   WinProbe.exe click <x> <y>
//   WinProbe.exe resp <pid>
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

class WinProbe
{
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr p);
    delegate bool EnumProc(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int idx);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, int dx, int dy, uint d, IntPtr e);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr res);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    struct RECT { public int L, T, R, B; }

    static void Main(string[] args)
    {
        SetProcessDPIAware();
        string cmd = args[0];
        if (cmd == "list")
        {
            uint pid = uint.Parse(args[1]);
            int n = 0;
            EnumWindows(delegate(IntPtr h, IntPtr p)
            {
                uint wpid; GetWindowThreadProcessId(h, out wpid);
                if (wpid != pid) return true;
                RECT r; GetWindowRect(h, out r);
                StringBuilder c = new StringBuilder(256), t = new StringBuilder(256);
                GetClassName(h, c, 256); GetWindowText(h, t, 256);
                int ex = GetWindowLong(h, -20);
                Console.WriteLine(string.Format("hwnd=0x{0:X} vis={1} cls={2} title={3} rect={4},{5},{6},{7} ({8}x{9}) exStyle=0x{10:X}",
                    h.ToInt64(), IsWindowVisible(h), c, t, r.L, r.T, r.R, r.B, r.R - r.L, r.B - r.T, ex));
                n++;
                return true;
            }, IntPtr.Zero);
            Console.WriteLine("windows=" + n);
        }
        else if (cmd == "click")
        {
            int x = int.Parse(args[1]), y = int.Parse(args[2]);
            SetCursorPos(x, y);
            System.Threading.Thread.Sleep(120);
            mouse_event(0x0002, 0, 0, 0, IntPtr.Zero);
            System.Threading.Thread.Sleep(40);
            mouse_event(0x0004, 0, 0, 0, IntPtr.Zero);
            Console.WriteLine("clicked " + x + "," + y);
        }
        else if (cmd == "resp")
        {
            uint pid = uint.Parse(args[1]);
            Process p = Process.GetProcessById((int)pid);
            Console.WriteLine("responding=" + p.Responding + " cpu=" + p.TotalProcessorTime.TotalSeconds.ToString("F1") + "s threads=" + p.Threads.Count);
            int hung = 0;
            EnumWindows(delegate(IntPtr h, IntPtr pp)
            {
                uint wpid; GetWindowThreadProcessId(h, out wpid);
                if (wpid != pid) return true;
                IntPtr res;
                IntPtr r = SendMessageTimeout(h, 0, IntPtr.Zero, IntPtr.Zero, 0x0002, 1500, out res);
                if (r == IntPtr.Zero) { Console.WriteLine("  hung hwnd=0x" + h.ToInt64().ToString("X")); hung++; }
                return true;
            }, IntPtr.Zero);
            Console.WriteLine("hung_windows=" + hung);
        }
        else if (cmd == "winof")
        {
            // 列出某进程全部窗口（含隐藏）
            string name = args[1];
            uint[] pids = ToPids(name);
            EnumWindows(delegate(IntPtr h, IntPtr p)
            {
                uint wpid; GetWindowThreadProcessId(h, out wpid);
                bool hit = false; foreach (uint x in pids) if (x == wpid) hit = true;
                if (!hit) return true;
                RECT r; GetWindowRect(h, out r);
                StringBuilder c = new StringBuilder(256), t = new StringBuilder(256);
                GetClassName(h, c, 256); GetWindowText(h, t, 256);
                Console.WriteLine(string.Format("hwnd=0x{0:X} pid={1} vis={2} cls={3} title={4} rect={5},{6},{7},{8}",
                    h.ToInt64(), wpid, IsWindowVisible(h), c, t, r.L, r.T, r.R, r.B));
                return true;
            }, IntPtr.Zero);
        }
        else if (cmd == "fg")
        {
            IntPtr h = GetForegroundWindow();
            if (h == IntPtr.Zero) { Console.WriteLine("前台窗口 = 0（系统没有活动窗口，输入会丢）"); return; }
            uint pid; GetWindowThreadProcessId(h, out pid);
            RECT r; GetWindowRect(h, out r);
            StringBuilder c = new StringBuilder(256), t = new StringBuilder(256);
            GetClassName(h, c, 256); GetWindowText(h, t, 256);
            Console.WriteLine("前台 hwnd=0x" + h.ToInt64().ToString("X") + " pid=" + pid + " vis=" + IsWindowVisible(h)
                + " cls=" + c + " title=" + t + " rect=" + r.L + "," + r.T + "," + r.R + "," + r.B);
        }
        else if (cmd == "min" || cmd == "restore")
        {
            IntPtr h = new IntPtr(Convert.ToInt64(args[1], 16));
            ShowWindowAsync(h, cmd == "min" ? 6 : 9);
            System.Threading.Thread.Sleep(400);
            RECT r; GetWindowRect(h, out r);
            Console.WriteLine(cmd + " -> vis=" + IsWindowVisible(h) + " iconic=" + IsIconic(h) + " rect=" + r.L + "," + r.T);
        }
        else if (cmd == "hit")
        {
            POINT p; p.X = int.Parse(args[1]); p.Y = int.Parse(args[2]);
            IntPtr h = WindowFromPoint(p);
            uint pid; GetWindowThreadProcessId(h, out pid);
            StringBuilder c = new StringBuilder(256), t = new StringBuilder(256);
            GetClassName(h, c, 256); GetWindowText(h, t, 256);
            Console.WriteLine("WindowFromPoint=0x" + h.ToInt64().ToString("X") + " pid=" + pid + " cls=" + c + " exStyle=0x" + GetWindowLong(h, -20).ToString("X"));
        }
        else if (cmd == "flash")
        {
            // 伪造一次任务栏闪动：flash <本程序pid> <目标窗口hwnd(16进制)> [all]
            uint pid = uint.Parse(args[1]);
            IntPtr target = new IntPtr(Convert.ToInt64(args[2], 16));
            uint msg = RegisterWindowMessage("SHELLHOOK");
            if (args.Length > 3 && args[3] == "all")
            {
                int sent = 0;
                EnumWindows(delegate(IntPtr h, IntPtr p)
                {
                    uint wpid; GetWindowThreadProcessId(h, out wpid);
                    if (wpid != pid) return true;
                    PostMessage(h, msg, (IntPtr)0x8006, target);
                    sent++;
                    return true;
                }, IntPtr.Zero);
                Console.WriteLine("posted to " + sent + " windows, msg=" + msg);
                return;
            }
            IntPtr hookWin = FindHookWindow(pid);
            if (hookWin == IntPtr.Zero) { Console.WriteLine("没找到 hook 窗口"); return; }
            bool ok = PostMessage(hookWin, msg, (IntPtr)0x8006, target);
            Console.WriteLine("hook=" + hookWin.ToInt64().ToString("X") + " msg=" + msg + " posted=" + ok);
        }
    }

    [DllImport("user32.dll")] static extern uint RegisterWindowMessage(string n);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);

    struct POINT { public int X, Y; }
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);

    static uint[] ToPids(string name)
    {
        Process[] ps = Process.GetProcessesByName(name);
        uint[] r = new uint[ps.Length];
        for (int i = 0; i < ps.Length; i++) r[i] = (uint)ps[i].Id;
        return r;
    }

    static IntPtr FindHookWindow(uint pid)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr h, IntPtr p)
        {
            uint wpid; GetWindowThreadProcessId(h, out wpid);
            if (wpid != pid) return true;
            RECT r; GetWindowRect(h, out r);
            if (r.L == -60 && r.T == -60) { found = h; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }
}
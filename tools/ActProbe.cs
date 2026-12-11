// 测量 ShowWindow / SetForegroundWindow 在真实目标窗口上的耗时
// 用法：ActProbe.exe <进程名>   例如 ActProbe.exe Weixin
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

class ActProbe
{
    delegate bool EnumProc(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr p);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint t, out IntPtr r);

    struct RECT { public int L, T, R, B; }

    static void Main(string[] args)
    {
        string proc = args.Length > 0 ? args[0] : "Weixin";
        Process[] ps = Process.GetProcessesByName(proc);
        if (ps.Length == 0) { Console.WriteLine("没找到进程 " + proc); return; }
        foreach (Process p in ps)
        {
            uint target = (uint)p.Id;
            EnumWindows(delegate(IntPtr h, IntPtr x)
            {
                uint pid; GetWindowThreadProcessId(h, out pid);
                if (pid != target) return true;
                if (!IsWindowVisible(h)) return true;
                StringBuilder c = new StringBuilder(256), t = new StringBuilder(256);
                GetClassName(h, c, 256); GetWindowText(h, t, 256);
                RECT r; GetWindowRect(h, out r);
                IntPtr res;
                Stopwatch w = Stopwatch.StartNew();
                IntPtr ok = SendMessageTimeout(h, 0, IntPtr.Zero, IntPtr.Zero, 0x0002, 2000, out res);
                w.Stop();
                Console.WriteLine(string.Format("hwnd=0x{0:X} cls={1} title={2} {3}x{4} iconic={5} ping={6}ms",
                    h.ToInt64(), c, t, r.R - r.L, r.B - r.T, IsIconic(h), w.ElapsedMilliseconds));
                if (IsIconic(h))
                {
                    Stopwatch sw = Stopwatch.StartNew();
                    ShowWindow(h, 9);
                    sw.Stop();
                    Console.WriteLine("  ShowWindow(SW_RESTORE) 耗时 " + sw.ElapsedMilliseconds + "ms");
                    System.Threading.Thread.Sleep(200);
                }
                Stopwatch sw2 = Stopwatch.StartNew();
                bool fg = SetForegroundWindow(h);
                sw2.Stop();
                Console.WriteLine("  SetForegroundWindow=" + fg + " 耗时 " + sw2.ElapsedMilliseconds + "ms");
                return true;
            }, IntPtr.Zero);
        }
    }
}
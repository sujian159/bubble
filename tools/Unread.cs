using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;
using System.Windows.Automation;

class Unread
{
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
    public struct RECT { public int L, T, R, B; }

    static void Main(string[] args)
    {
        string target = args.Length > 0 ? args[0] : "QQ";
        IntPtr best = IntPtr.Zero; int bestArea = 0;
        EnumWindows((h, l) =>
        {
            uint p; GetWindowThreadProcessId(h, out p);
            string pn = ""; try { pn = Process.GetProcessById((int)p).ProcessName; } catch { }
            if (!pn.Equals(target, StringComparison.OrdinalIgnoreCase)) return true;
            var c = new StringBuilder(256); GetClassName(h, c, 256);
            if (c.ToString() != "Chrome_WidgetWin_1") return true;
            RECT r; GetWindowRect(h, out r);
            int a = (r.R - r.L) * (r.B - r.T);
            if (a > bestArea) { bestArea = a; best = h; }
            Console.WriteLine("候选 " + h.ToString("X") + " vis=" + IsWindowVisible(h) + " " + (r.R - r.L) + "x" + (r.B - r.T));
            return true;
        }, IntPtr.Zero);
        if (best == IntPtr.Zero) { Console.WriteLine("没找到 QQ 主窗口"); return; }
        Console.WriteLine("用 " + best.ToString("X") + " vis=" + IsWindowVisible(best));
        try
        {
            var root = AutomationElement.FromHandle(best);
            var all = root.FindAll(TreeScope.Descendants, Condition.TrueCondition);
            foreach (AutomationElement e in all)
            {
                string nm = ""; try { nm = e.Current.Name; } catch { continue; }
                if (nm.IndexOf("未读", StringComparison.Ordinal) >= 0 || nm.IndexOf("消息", StringComparison.Ordinal) >= 0)
                    Console.WriteLine("HIT '" + nm + "'");
            }
            Console.WriteLine("扫描完成 " + all.Count);
        }
        catch (Exception ex) { Console.WriteLine("uia失败 " + ex.Message); }
    }
}

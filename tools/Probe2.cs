using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;
using System.IO;
using System.Windows.Automation;

class Probe2
{
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
    public struct RECT { public int L, T, R, B; }

    static StreamWriter log;
    static HashSet<string> known = new HashSet<string>();

    static void Snap()
    {
        var now = new HashSet<string>();
        EnumWindows((h, l) =>
        {
            if (!IsWindowVisible(h)) return true;
            uint p; GetWindowThreadProcessId(h, out p);
            var c = new StringBuilder(256); GetClassName(h, c, 256);
            var t = new StringBuilder(256); GetWindowText(h, t, 256);
            RECT r; GetWindowRect(h, out r);
            string pn = "?"; try { pn = Process.GetProcessById((int)p).ProcessName; } catch { }
            string key = h.ToString("X");
            now.Add(key);
            if (known.Contains(key)) return true;
            string line = DateTime.Now.ToString("HH:mm:ss.fff") + " NEW " + h.ToString("X") + " " + pn
                + " cls=" + c + " rect=" + r.L + "," + r.T + "," + (r.R - r.L) + "x" + (r.B - r.T) + " title='" + t + "'";
            Console.WriteLine(line); log.WriteLine(line); log.Flush();
            try
            {
                var root = AutomationElement.FromHandle(h);
                var all = root.FindAll(TreeScope.Descendants, Condition.TrueCondition);
                int n = 0;
                foreach (AutomationElement e in all)
                {
                    string nm = "";
                    try { nm = e.Current.Name; } catch { }
                    if (string.IsNullOrEmpty(nm)) continue;
                    Console.WriteLine("      '" + nm + "'"); log.WriteLine("      '" + nm + "'");
                    if (++n > 15) break;
                }
                log.Flush();
            }
            catch { }
            return true;
        }, IntPtr.Zero);
        foreach (var k in new List<string>(known)) if (!now.Contains(k)) known.Remove(k);
        foreach (var k in now) known.Add(k);
    }

    static void Main(string[] args)
    {
        int secs = args.Length > 0 ? int.Parse(args[0]) : 60;
        string outPath = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "probe2.txt");
        log = new StreamWriter(outPath, false, Encoding.UTF8);
        Snap(); // 基线
        long end = Environment.TickCount + secs * 1000;
        while (Environment.TickCount < end) { Thread.Sleep(120); Snap(); }
        log.WriteLine("== end ==");
        log.Close();
    }
}

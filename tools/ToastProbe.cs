using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;
using System.Windows.Automation;

class ToastProbe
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
        int secs = args.Length > 0 ? int.Parse(args[0]) : 6;
        var seen = new HashSet<string>();
        long end = Environment.TickCount + secs * 1000;
        while (Environment.TickCount < end)
        {
            EnumWindows((h, l) =>
            {
                var c = new StringBuilder(256); GetClassName(h, c, 256);
                var t = new StringBuilder(256); GetWindowText(h, t, 256);
                if (!IsWindowVisible(h)) return true;
                uint p; GetWindowThreadProcessId(h, out p);
                string pn = "?"; try { pn = Process.GetProcessById((int)p).ProcessName; } catch { }
                bool interesting = pn == "ShellExperienceHost" || pn == "ShellHost" || pn == "StartMenuExperienceHost"
                    || c.ToString().IndexOf("Xaml", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!interesting) return true;
                RECT r; GetWindowRect(h, out r);
                string key = h.ToString("X") + c + t;
                if (!seen.Add(key)) return true;
                Console.WriteLine("WIN " + h.ToString("X") + " " + pn + " cls=" + c + " rect=" + r.L + "," + r.T + "," + (r.R - r.L) + "x" + (r.B - r.T) + " title='" + t + "'");
                try
                {
                    var root = AutomationElement.FromHandle(h);
                    var all = root.FindAll(TreeScope.Descendants, Condition.TrueCondition);
                    int n = 0;
                    foreach (AutomationElement e in all)
                    {
                        string nm = "", aid = "";
                        try { nm = e.Current.Name; } catch { }
                        try { aid = e.Current.AutomationId; } catch { }
                        if (string.IsNullOrEmpty(nm) && string.IsNullOrEmpty(aid)) continue;
                        Console.WriteLine("    [" + e.Current.ControlType.ProgrammaticName.Replace("ControlType.", "") + "] name='" + nm + "' id='" + aid + "'");
                        if (++n > 24) break;
                    }
                }
                catch (Exception ex) { Console.WriteLine("    uia失败 " + ex.GetType().Name); }
                return true;
            }, IntPtr.Zero);
            Thread.Sleep(120);
        }
    }
}

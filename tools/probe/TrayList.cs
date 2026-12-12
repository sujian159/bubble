using System;
using System.Runtime.InteropServices;
using System.Windows.Automation;
class List
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    static void Main()
    {
        foreach (var cls in new string[] { "Shell_TrayWnd", "NotifyIconOverflowWindow" })
        {
            IntPtr h = FindWindow(cls, null);
            Console.WriteLine("== " + cls + " 0x" + h.ToInt64().ToString("X"));
            if (h == IntPtr.Zero) continue;
            var all = AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants, Condition.TrueCondition);
            foreach (AutomationElement el in all)
            {
                string n = ""; string c = "";
                try { n = el.Current.Name; c = el.Current.ControlType.ProgrammaticName; } catch { continue; }
                if (c.IndexOf("Button", StringComparison.OrdinalIgnoreCase) < 0) continue;
                System.Windows.Rect r;
                try { r = el.Current.BoundingRectangle; } catch { continue; }
                Console.WriteLine("  [" + n + "] @" + (int)r.X + "," + (int)r.Y + " " + (int)r.Width + "x" + (int)r.Height);
            }
        }
    }
}

using System;
using System.Windows.Automation;
class Dump
{
    static void Main(string[] a)
    {
        var kids = AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition);
        Console.WriteLine("顶层窗口数=" + kids.Count);
        foreach (AutomationElement w in kids)
        {
            string n="", c="", cls="";
            try { n = w.Current.Name; c = w.Current.ClassName; cls = w.Current.ClassName; } catch { continue; }
            bool hit = false;
            try
            {
                var bs = w.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
                foreach (AutomationElement b in bs)
                {
                    string bn = ""; try { bn = b.Current.Name; } catch { continue; }
                    if (bn != null && bn.Trim() == a[0])
                    {
                        System.Windows.Rect r = b.Current.BoundingRectangle;
                        Console.WriteLine("WINDOW[" + n + "] cls=" + c + " -> 按钮[" + bn + "] @" + (int)r.X + "," + (int)r.Y + " " + (int)r.Width + "x" + (int)r.Height);
                        hit = true;
                    }
                }
            }
            catch { }
            if (hit) return;
        }
        Console.WriteLine("未在顶层窗口中找到按钮 " + a[0]);
    }
}

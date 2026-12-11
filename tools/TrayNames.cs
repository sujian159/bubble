using System;
using System.Runtime.InteropServices;
using System.Windows.Automation;
class L2
{
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string c, string t);
    static void Main()
    {
        IntPtr h = FindWindow("TopLevelWindowForOverflowXamlIsland", null);
        if (h == IntPtr.Zero) { Console.WriteLine("面板没开"); return; }
        var bs = AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants,
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
        foreach (AutomationElement b in bs) { try { Console.WriteLine("[" + b.Current.Name.Trim() + "]"); } catch {} }
    }
}

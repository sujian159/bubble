// 测试：找到托盘里指定名称的图标，按其位置真实点击（等价于用户点托盘图标）
// 用法：TrayClick.exe <名称关键词>
using System;
using System.Runtime.InteropServices;
using System.Windows.Automation;

class TrayClick
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

    static void Main(string[] args)
    {
        string want = args.Length > 0 ? args[0] : "微信";
        IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
        Console.WriteLine("Shell_TrayWnd=0x" + taskbar.ToInt64().ToString("X"));
        if (taskbar == IntPtr.Zero) return;

        AutomationElement root = AutomationElement.FromHandle(taskbar);
        var all = root.FindAll(TreeScope.Descendants, Condition.TrueCondition);
        Console.WriteLine("taskbar elements=" + all.Count);
        foreach (AutomationElement el in all)
        {
            string name = "";
            try { name = el.Current.Name ?? ""; } catch { continue; }
            if (name.IndexOf(want, StringComparison.OrdinalIgnoreCase) < 0) continue;
            System.Windows.Rect r;
            try { r = el.Current.BoundingRectangle; } catch { continue; }
            Console.WriteLine("命中: name='" + name + "' type=" + el.Current.ControlType.ProgrammaticName + " class=" + el.Current.ClassName + " rect=" + r);
            if (r.Width < 4 || r.Height < 4) { Console.WriteLine("  区域无效，跳过"); continue; }
            int cx = (int)(r.X + r.Width / 2), cy = (int)(r.Y + r.Height / 2);
            SetCursorPos(cx, cy);
            System.Threading.Thread.Sleep(60);
            mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); // 左键按下
            System.Threading.Thread.Sleep(40);
            mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero); // 左键抬起
            Console.WriteLine("已点击 " + cx + "," + cy);
            return;
        }
        Console.WriteLine("没找到托盘图标：" + want);
    }
}
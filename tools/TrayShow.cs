// 通过 UI Automation 模拟"用户点托盘图标"来唤出已在托盘里的程序（不会硬显示窗口，不会把程序搞死）
// 用法：TrayShow.exe <程序名>   例如 TrayShow.exe 微信
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Automation;

class TrayShow
{
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    static void Click(int x, int y)
    {
        SetCursorPos(x, y);
        System.Threading.Thread.Sleep(50);
        mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
        System.Threading.Thread.Sleep(40);
        mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
    }

    // 在所有顶层窗口里找名字完全等于 name 的按钮，返回矩形
    static System.Windows.Rect? FindButton(string name, out string where)
    {
        where = null;
        var wins = AutomationElement.RootElement.FindAll(TreeScope.Children, Condition.TrueCondition);
        foreach (AutomationElement w in wins)
        {
            string cls = ""; try { cls = w.Current.ClassName ?? ""; } catch { continue; }
            if (cls == "Shell_TrayWnd" || cls == "TopLevelWindowForOverflowXamlIsland")
            {
                AutomationElementCollection bs;
                try { bs = w.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)); }
                catch { continue; }
                foreach (AutomationElement b in bs)
                {
                    string bn = ""; try { bn = (b.Current.Name ?? "").Trim(); } catch { continue; }
                    if (bn != name) continue;
                    System.Windows.Rect r; try { r = b.Current.BoundingRectangle; } catch { continue; }
                    if (r.Width < 4 || r.Height < 4) continue;
                    where = cls;
                    return r;
                }
            }
        }
        return null;
    }

    static void Main(string[] args)
    {
        if (args.Length < 1) { Console.WriteLine("用法: TrayShow.exe <程序名>"); return; }
        string name = args[0];

        // 1) 图标就在任务栏上：直接点
        string where;
        var r = FindButton(name, out where);
        if (r.HasValue && where == "Shell_TrayWnd")
        {
            Click((int)(r.Value.X + r.Value.Width / 2), (int)(r.Value.Y + r.Value.Height / 2));
            Console.WriteLine("点击任务栏图标 OK");
            return;
        }

        // 2) 图标在"隐藏的图标"面板里：先展开面板，再点图标
        var chev = FindButton("显示隐藏的图标", out where);
        if (!chev.HasValue) { Console.WriteLine("找不到『显示隐藏的图标』按钮"); return; }
        Click((int)(chev.Value.X + chev.Value.Width / 2), (int)(chev.Value.Y + chev.Value.Height / 2));
        Console.WriteLine("已展开隐藏图标面板");
        System.Threading.Thread.Sleep(500);

        r = null;
        for (int i = 0; i < 6 && !r.HasValue; i++)
        {
            r = FindButton(name, out where);
            if (!r.HasValue) System.Threading.Thread.Sleep(150);
        }
        if (!r.HasValue) { Console.WriteLine("面板里没有 " + name); keybd_event(0x1B, 0, 0, UIntPtr.Zero); return; }

        Click((int)(r.Value.X + r.Value.Width / 2), (int)(r.Value.Y + r.Value.Height / 2));
        Console.WriteLine("点击托盘图标 OK");
        System.Threading.Thread.Sleep(250);
        keybd_event(0x1B, 0, 0, UIntPtr.Zero);   // 万一面板没自动收起，Esc 关掉
        keybd_event(0x1B, 0, 2, UIntPtr.Zero);
    }
}
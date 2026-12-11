using System;
using System.Text;
using System.Threading;
using System.Windows.Automation;

class NotifWatch
{
    static void Main(string[] args)
    {
        int secs = args.Length > 0 ? int.Parse(args[0]) : 30;
        var handler = new AutomationEventHandler((s, e) =>
        {
            try
            {
                var el = (AutomationElement)s;
                string nm = "", cls = "", aid = "";
                try { nm = el.Current.Name; } catch { }
                try { cls = el.Current.ClassName; } catch { }
                try { aid = el.Current.AutomationId; } catch { }
                Console.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + " EVENT " + e.GetType().Name
                    + " name='" + nm + "' cls='" + cls + "' id='" + aid + "'");
            }
            catch (Exception ex) { Console.WriteLine("读失败 " + ex.Message); }
        });
        Automation.AddAutomationEventHandler(
            AutomationElementIdentifiers.NotificationEvent, AutomationElement.RootElement,
            TreeScope.Subtree, handler);
        Console.WriteLine("注册完成，监听 " + secs + " 秒");
        Thread.Sleep(secs * 1000);
        Automation.RemoveAutomationEventHandler(
            AutomationElementIdentifiers.NotificationEvent, AutomationElement.RootElement, handler);
    }
}

using System;
using System.Threading.Tasks;
using Windows.UI.Notifications.Management;
using Windows.UI.Notifications;

class T
{
    static void Main()
    {
        try
        {
            var l = UserNotificationListener.Current;
            var t = System.WindowsRuntimeSystemExtensions.AsTask(l.RequestAccessAsync());
            if (!t.Wait(20000)) { Console.WriteLine("授权超时"); return; }
            Console.WriteLine("access=" + t.Result);

            var t2 = System.WindowsRuntimeSystemExtensions.AsTask(l.GetNotificationsAsync(NotificationKinds.Toast));
            if (!t2.Wait(20000)) { Console.WriteLine("取通知超时"); return; }
            Console.WriteLine("条数=" + t2.Result.Count);
            foreach (var n in t2.Result)
            {
                string app = "?";
                try { app = n.AppInfo.DisplayInfo.DisplayName; } catch { }
                string title = "", body = "";
                try
                {
                    var b = n.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric);
                    var texts = b.GetTextElements();
                    if (texts.Count > 0) title = texts[0].Text;
                    if (texts.Count > 1) body = texts[1].Text;
                }
                catch { }
                Console.WriteLine("APP='" + app + "' aumid='" + n.AppInfo.AppUserModelId + "' title='" + title + "' body='" + body + "' 时间=" + n.CreationTime.ToString("HH:mm:ss"));
            }
        }
        catch (Exception ex) { Console.WriteLine("异常 " + ex); }
    }
}

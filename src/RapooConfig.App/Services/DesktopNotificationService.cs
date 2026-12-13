using System.Diagnostics;

namespace RapooConfig.App.Services;

/// <summary>
/// Sends desktop notifications via freedesktop.org Notifications (supported natively on KDE Plasma and GNOME).
/// </summary>
public static class DesktopNotificationService
{
    public static Task SendAsync(string title, string body, bool critical = false, uint replaceId = 1)
    {
        if (!OperatingSystem.IsLinux())
            return Task.CompletedTask;

        return Task.Run(() =>
        {
            if (TrySendViaGdbus(title, body, critical, replaceId))
                return;

            TrySendViaNotifySend(title, body, critical);
        });
    }

    private static bool TrySendViaGdbus(string title, string body, bool critical, uint replaceId)
    {
        try
        {
            byte urgency = critical ? (byte)2 : (byte)1;
            int timeoutMs = critical ? 8000 : 5000;
            var psi = new ProcessStartInfo("gdbus")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("call");
            psi.ArgumentList.Add("--session");
            psi.ArgumentList.Add("--dest");
            psi.ArgumentList.Add("org.freedesktop.Notifications");
            psi.ArgumentList.Add("--object-path");
            psi.ArgumentList.Add("/org/freedesktop/Notifications");
            psi.ArgumentList.Add("--method");
            psi.ArgumentList.Add("org.freedesktop.Notifications.Notify");
            psi.ArgumentList.Add("Rapoo Legacy Configurator");
            psi.ArgumentList.Add(replaceId.ToString());
            psi.ArgumentList.Add("rapoo-legacy-config");
            psi.ArgumentList.Add(title);
            psi.ArgumentList.Add(body);
            psi.ArgumentList.Add("[]");
            psi.ArgumentList.Add($"{{\"urgency\": <byte {urgency}>, \"desktop-entry\": <'rapoo-legacy-config'>}}");
            psi.ArgumentList.Add(timeoutMs.ToString());

            using var proc = Process.Start(psi);
            if (proc is null) return false;
            proc.WaitForExit(3000);
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static void TrySendViaNotifySend(string title, string body, bool critical)
    {
        try
        {
            var psi = new ProcessStartInfo("notify-send")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("--app-name=Rapoo Legacy Configurator");
            psi.ArgumentList.Add("--icon=rapoo-legacy-config");
            psi.ArgumentList.Add($"--urgency={(critical ? "critical" : "normal")}");
            psi.ArgumentList.Add(title);
            psi.ArgumentList.Add(body);

            using var proc = Process.Start(psi);
            proc?.WaitForExit(3000);
        }
        catch
        {
            // Notification daemon or CLI tools are optional
        }
    }
}

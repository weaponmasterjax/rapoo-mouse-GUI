namespace RapooConfig.App.Services;

/// <summary>
/// Manages XDG autostart (~/.config/autostart/rapoo-legacy-config.desktop) for KDE and GNOME tray startup.
/// </summary>
public static class LinuxAutostartService
{
    private const string DesktopFileName = "rapoo-legacy-config.desktop";

    public static string GetAutostartPath()
    {
        string configHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        return Path.Combine(configHome, "autostart", DesktopFileName);
    }

    public static bool IsEnabled()
    {
        if (!OperatingSystem.IsLinux())
            return false;
        return File.Exists(GetAutostartPath());
    }

    public static void SetEnabled(bool enabled)
    {
        if (!OperatingSystem.IsLinux())
            return;

        string path = GetAutostartPath();
        if (!enabled)
        {
            if (File.Exists(path))
                File.Delete(path);
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string execPath = File.Exists("/usr/bin/rapoo-legacy-config")
            ? "/usr/bin/rapoo-legacy-config"
            : (Environment.ProcessPath ?? "rapoo-legacy-config");

        string content = $"""
            [Desktop Entry]
            Type=Application
            Name=Rapoo Legacy Configurator
            Name[zh_CN]=Rapoo Legacy 配置中心
            Comment=Monitor Rapoo peripheral battery in system tray and UPower
            Comment[zh_CN]=在系统托盘及桌面电源面板中监控雷柏外设电量
            Exec={execPath} --minimized
            Icon=rapoo-legacy-config
            Terminal=false
            Categories=Settings;HardwareSettings;
            X-GNOME-Autostart-enabled=true
            """;
        File.WriteAllText(path, content + Environment.NewLine);
    }
}

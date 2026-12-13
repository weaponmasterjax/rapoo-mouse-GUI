using Avalonia;
using RapooConfig.Protocol.Hid;
using RapooConfig.Protocol.Models;
using RapooConfig.Protocol.Protocol;

namespace RapooConfig.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--probe", StringComparer.OrdinalIgnoreCase))
        {
            return RunReadOnlyProbeAsync().GetAwaiter().GetResult();
        }

        App.StartMinimized = args.Any(a =>
            string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase));

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    private static async Task<int> RunReadOnlyProbeAsync()
    {
        var transport = HidTransportFactory.CreateDefault();
        var devices = transport.EnumerateDevices();
        if (devices.Count == 0)
        {
            Console.WriteLine("No Rapoo VID 0x24AE HID devices detected.");
            return 1;
        }

        foreach (var dev in devices)
        {
            Console.WriteLine($"Detected: {dev.DevicePath} | {dev.Vid:X4}:{dev.Pid:X4} | {dev.ProductName} | rw={dev.CanOpenReadWrite}");
            if (!dev.CanOpenReadWrite)
            {
                Console.WriteLine($"  Access error: {dev.AccessError}");
                continue;
            }

            using var conn = transport.OpenDevice(dev);
            using var client = new RapooDeviceClient(conn);
            var tel = await client.ReadTelemetryAsync();
            var cfg = await client.ReadConfigurationAsync();

            Console.WriteLine($"  Model         : {client.Profile.ModelName}");
            Console.WriteLine($"  Kind / Proto  : {client.Profile.DeviceKind} / {client.Profile.Protocol}");
            Console.WriteLine($"  Connection    : {client.Profile.ConnectionMode}");
            Console.WriteLine($"  Capabilities  : Sensor={client.Profile.HasSensorTuning}, RGB={client.Profile.HasRgb}, OLED={client.Profile.HasOled}, PowerSaving={client.Profile.HasPowerSaving}");
            Console.WriteLine($"  Mouse FW      : v{tel.MouseFirmwareVersion}");
            if (tel.DongleFirmwareVersion >= 0)
                Console.WriteLine($"  Dongle FW     : v{tel.DongleFirmwareVersion}");
            if (client.Profile.IsWireless || tel.IsCharging)
            {
                string batStr = tel.BatteryPercent >= 0
                    ? (tel.IsCharging ? $"{tel.BatteryPercent}% (Charging)" : $"{tel.BatteryPercent}%")
                    : "Unavailable / Sleeping";
                Console.WriteLine($"  Battery       : {batStr}");
            }

            if (client.Profile.DeviceKind == DeviceKind.Mouse)
            {
                Console.WriteLine($"  Polling Rate  : {cfg.PollingRateHz} Hz (8K Mode={cfg.Support8K})");
                Console.WriteLine($"  LOD           : {(10 + cfg.LodLevel) / 10.0:F1} mm (level {cfg.LodLevel})");
                Console.WriteLine($"  Motion Sync   : {cfg.MotionSync}");
                Console.WriteLine($"  Angle Snap    : {cfg.AngleSnapping}");
                Console.WriteLine($"  Ripple Ctrl   : {cfg.RippleControl}");
                Console.WriteLine($"  Sensor Angle  : {cfg.SensorAngle}°");
                Console.WriteLine($"  Glass Mode    : {cfg.GlassMode}");
                Console.WriteLine($"  Debounce      : Down={cfg.KeyDownDebounceMs}ms, Up={cfg.KeyUpDebounceMs}ms");
                Console.WriteLine($"  Sleep Timeout : {cfg.SleepTimeMinutes} min");
                Console.WriteLine($"  Active DPI    : Stage {cfg.ActiveDpiIndex + 1} ({cfg.DpiStages[cfg.ActiveDpiIndex].X} DPI), IndependentXY={cfg.IndependentDpiXY}");
                foreach (var s in cfg.DpiStages)
                    Console.WriteLine($"    Stage {s.Index + 1}: X={s.X}, Y={s.Y}, Enabled={s.Enabled}");
                Console.WriteLine("  Buttons:");
                foreach (var kb in cfg.KeyBindings)
                    Console.WriteLine($"    {kb.ButtonId,-12}: {KeyCodecs.FormatBindingSummary(kb)}");
            }
            else if (cfg.Keyboard is { } kbd)
            {
                Console.WriteLine($"  Keyboard Keys : {kbd.Keys.Count}");
                Console.WriteLine($"  Win Lock      : {kbd.WinKeyLocked}");
            }

            if (cfg.Lighting is { } lt)
                Console.WriteLine($"  RGB Lighting  : Mode={lt.Mode}, Speed={lt.Speed}, Brightness={lt.Brightness}, Zones={lt.ZoneColors.Count}");
            if (cfg.Oled is { } ol)
                Console.WriteLine($"  OLED Screen   : {ol.Width}x{ol.Height}, Mode={ol.Mode}");
            if (cfg.PowerSaving is { } ps)
                Console.WriteLine($"  Power Saving  : Threshold={ps.LowBatteryThresholdPercent}%, Mode={ps.Mode}");
        }

        return 0;
    }
}

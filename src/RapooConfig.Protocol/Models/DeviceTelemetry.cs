namespace RapooConfig.Protocol.Models;

public sealed record DeviceTelemetry(
    int BatteryPercent,
    int MouseFirmwareVersion,
    int DongleFirmwareVersion,
    DateTimeOffset Timestamp,
    bool IsCharging = false);

public sealed class LocalProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Default";
    public string DeviceModel { get; set; } = "VT9PRO HSDM";
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public MouseConfiguration Configuration { get; set; } = new();
}

public sealed class AppPreferences
{
    public string Language { get; set; } = "zh-CN";
    public string Theme { get; set; } = "System";
    public int BatteryPollSeconds { get; set; } = 30;
    public bool MinimizeToTrayOnMinimize { get; set; } = true;
    public bool MinimizeToTrayOnClose { get; set; } = true;
    public bool ShowTrayBatteryBadge { get; set; } = true;
    public bool LowBatteryNotification { get; set; } = true;
    public bool ExposeBatteryToUPower { get; set; } = true;
}

public sealed record PairingProgress(
    string Stage,
    double Fraction,
    bool IsCompleted,
    bool IsSuccess,
    string Message);

namespace RapooConfig.Protocol.Models;

public sealed class PowerSavingConfiguration
{
    /// <summary>
    /// Low battery warning / power-saving trigger threshold in percent (5..100).
    /// </summary>
    public byte LowBatteryThresholdPercent { get; set; } = 20;

    /// <summary>
    /// Power-saving level / mode (0..3).
    /// </summary>
    public byte Mode { get; set; } = 1;

    public PowerSavingConfiguration Clone() => new()
    {
        LowBatteryThresholdPercent = LowBatteryThresholdPercent,
        Mode = Mode
    };
}

namespace RapooConfig.Protocol.Models;

public enum ConnectionMode
{
    Wired,
    Wireless
}

public sealed record DeviceProfileDescriptor(
    ushort Vid,
    ushort Pid,
    string ModelName,
    ConnectionMode ConnectionMode,
    byte TargetByte,
    int PollingRateOffset,
    int[] SupportedPollingRates,
    bool HasFineLod,
    bool Supports8K,
    bool IsHsdm,
    bool IsClassic4K = false,
    bool SupportsGlassMode = true)
{
    public bool IsWireless => ConnectionMode == ConnectionMode.Wireless;
    public int MaxPollingRateHz => SupportedPollingRates.Length > 0 ? SupportedPollingRates[^1] : 1000;
}

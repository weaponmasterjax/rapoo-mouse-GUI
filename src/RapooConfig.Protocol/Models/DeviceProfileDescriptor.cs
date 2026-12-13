namespace RapooConfig.Protocol.Models;

public enum ConnectionMode
{
    Wired,
    Wireless
}

public enum DeviceKind
{
    Mouse,
    Keyboard
}

public enum ProtocolFamily
{
    NordicBaHsdm,
    NordicBaClassic,
    WeiSheng,
    Vt900s,
    V700Keyboard,
    V500ProKeyboard
}

public enum DpiEncoding
{
    RawUint16XY,
    Div50Uint16,
    WeiShengByteCode,
    Vt900sTable
}

public sealed record DeviceProfileDescriptor
{
    public ushort Vid { get; init; } = 0x24AE;
    public ushort Pid { get; init; }
    public ushort ProductId => Pid;
    public string ModelName { get; init; } = string.Empty;
    public string ClassName { get; init; } = string.Empty;
    public DeviceKind DeviceKind { get; init; } = DeviceKind.Mouse;
    public ProtocolFamily Protocol { get; init; } = ProtocolFamily.NordicBaHsdm;
    public ConnectionMode ConnectionMode { get; init; } = ConnectionMode.Wired;

    public bool IsWireless => ConnectionMode == ConnectionMode.Wireless;
    public bool Is4K { get; init; }
    public bool IsHsdm { get; init; }
    public bool IsBCut { get; init; }
    public bool IsClassic4K => Is4K && Protocol == ProtocolFamily.NordicBaClassic;

    public byte TargetByte { get; init; } = 0xFF;
    public int PollingRateOffset { get; init; }
    public byte HidReportId { get; init; } = 0xBA;
    public ushort HidUsagePage { get; init; }
    public ushort HidUsage { get; init; }

    public DpiEncoding DpiEncoding { get; init; } = DpiEncoding.RawUint16XY;
    public int DpiMin { get; init; } = 50;
    public int DpiMax { get; init; } = 26000;
    public int DpiStep { get; init; } = 50;
    public int? DpiSecondaryMin { get; init; }
    public int? DpiSecondaryStep { get; init; }
    public IReadOnlyList<int>? OptionalDpiValues { get; init; }

    public int[] SupportedPollingRates { get; init; } = [125, 250, 500, 1000];
    public int MaxPollingRateHz => SupportedPollingRates.Length > 0 ? SupportedPollingRates[^1] : 1000;
    public bool Supports8K => SupportedPollingRates.Contains(8000);

    public IReadOnlyList<MouseButtonId> SupportedButtons { get; init; } = [];
    public int KeySlotCount { get; init; } = 15;
    public bool RequiresPreWriteProfileSelect { get; init; }

    public bool HasFineLod { get; init; } = true;
    public bool SupportsGlassMode { get; init; } = true;
    public bool HasSensorTuning { get; init; } = true;
    public bool HasPowerSaving { get; init; }

    public bool HasRgb { get; init; }
    public int RgbZoneCount { get; init; }
    public IReadOnlyList<string> RgbModeNames { get; init; } = [];

    public bool HasOled { get; init; }
    public int OledWidth { get; init; }
    public int OledHeight { get; init; }
    public IReadOnlyList<OledModeOption> OledModes { get; init; } = [];

    public int KeyboardKeyCount { get; init; }

    public override string ToString() => $"{ModelName} (0x{Pid:X4})";
}

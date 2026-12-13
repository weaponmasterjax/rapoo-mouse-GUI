using System.Buffers.Binary;
using RapooConfig.Protocol.Hid;
using RapooConfig.Protocol.Models;

namespace RapooConfig.Protocol.Protocol;

/// <summary>
/// Driver for Rapoo V700 series keyboards (0x405A V700DIY, 0x405B V700-8A, 0x4063 V700-RGB).
/// 64-byte Report ID 0x04 packets: [0x04, cmd, len, addr16 LE, 0x00, flag, payload...].
/// </summary>
public sealed class V700KeyboardDriver : IRapooDeviceDriver
{
    public const int ReportSize = 64;
    public const byte ReportId = 0x04;
    public const byte CmdRead = 0xA4;
    public const byte CmdWrite = 0xA5;

    public const ushort AddrLightMode = 0xA081;
    public const ushort AddrLightSpeed = 0xA082;
    public const ushort AddrLightBrightness = 0xA083;
    public const ushort AddrLightColor = 0xA086;
    public const ushort AddrWinLock = 0xA088;
    public const ushort AddrKeyMapBase = 0xA100;

    private readonly IHidDeviceConnection _conn;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public DeviceProfileDescriptor Profile { get; }

    public V700KeyboardDriver(IHidDeviceConnection connection, DeviceProfileDescriptor profile)
    {
        _conn = connection;
        Profile = profile;
    }

    public static byte[] BuildCommand(byte cmd, byte length, ushort address, byte flag = 0x00, ReadOnlySpan<byte> payload = default)
    {
        var pkt = new byte[ReportSize];
        pkt[0] = ReportId;
        pkt[1] = cmd;
        pkt[2] = length;
        BinaryPrimitives.WriteUInt16LittleEndian(pkt.AsSpan(3, 2), address);
        pkt[5] = 0x00;
        pkt[6] = flag;
        if (!payload.IsEmpty)
            payload[..Math.Min(payload.Length, ReportSize - 7)].CopyTo(pkt.AsSpan(7));
        return pkt;
    }

    public static byte[] BuildWriteModePacket(int mode) =>
        BuildCommand(CmdWrite, 1, AddrLightMode, 0x00, [(byte)(mode + 1)]);

    public static byte[] BuildWriteSpeedPacket(int speed) =>
        BuildCommand(CmdWrite, 1, AddrLightSpeed, 0x00, [(byte)Math.Clamp(speed, 0, 4)]);

    public static byte[] BuildWriteBrightnessPacket(int brightness) =>
        BuildCommand(CmdWrite, 1, AddrLightBrightness, 0x00, [(byte)Math.Clamp(brightness, 0, 10)]);

    public static byte[] BuildWriteRgbPacket(RgbColor color) =>
        BuildCommand(CmdWrite, 3, AddrLightColor, 0x00, [color.R, color.G, color.B]);

    public static byte[] BuildWriteKeyPacket(int keyIndex, KeyBinding binding)
    {
        byte[] encoded = KeyCodecs.Encode(binding);
        ushort addr = (ushort)(AddrKeyMapBase + keyIndex * 4);
        return BuildCommand(CmdWrite, 4, addr, 0x00, encoded);
    }

    public Task<DeviceTelemetry> ReadTelemetryAsync(CancellationToken ct = default) =>
        Task.FromResult(new DeviceTelemetry(Profile.IsWireless ? 100 : 100, 100, -1, DateTimeOffset.Now));

    public Task<MouseConfiguration> ReadConfigurationAsync(CancellationToken ct = default)
    {
        var cfg = new MouseConfiguration
        {
            KeyBindings = [],
            Lighting = new LightingConfiguration
            {
                Mode = 0,
                Speed = 2,
                Brightness = 8,
                ZoneColors = [new RgbColor(0, 170, 255)]
            },
            Keyboard = new KeyboardConfiguration
            {
                Backlight = new LightingConfiguration
                {
                    Mode = 0,
                    Speed = 2,
                    Brightness = 8,
                    ZoneColors = [new RgbColor(0, 170, 255)]
                },
                Keys = CreateDefaultKeys(Profile.KeyboardKeyCount > 0 ? Profile.KeyboardKeyCount : 104)
            }
        };
        return Task.FromResult(cfg);
    }

    public static List<KeyboardKeyBinding> CreateDefaultKeys(int keyCount)
    {
        int count = Math.Clamp(keyCount, 1, 104);
        var list = new List<KeyboardKeyBinding>(count);
        for (int i = 0; i < count; i++)
        {
            var entry = i < HidKeyTable.AllKeys.Count ? HidKeyTable.AllKeys[i] : HidKeyTable.AllKeys[0];
            list.Add(new KeyboardKeyBinding
            {
                KeyIndex = i,
                Label = i < StandardKeyLabels.Length ? StandardKeyLabels[i] : $"Key {i + 1}",
                Binding = new KeyBinding
                {
                    ButtonId = MouseButtonId.Left,
                    Function = KeyFunctionType.KeyboardKey,
                    HidKeyCode = entry.UsageCode
                }
            });
        }
        return list;
    }

    private static readonly string[] StandardKeyLabels =
    [
        "Esc", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12", "PrtSc", "ScrLk", "Pause",
        "` ~", "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "-", "=", "Backspace", "Ins", "Home", "PgUp",
        "Tab", "Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P", "[", "]", "\\", "Del", "End", "PgDn",
        "Caps", "A", "S", "D", "F", "G", "H", "J", "K", "L", ";", "'", "Enter",
        "LShift", "Z", "X", "C", "V", "B", "N", "M", ",", ".", "/", "RShift", "Up",
        "LCtrl", "Win", "LAlt", "Space", "RAlt", "Fn", "Menu", "RCtrl", "Left", "Down", "Right",
        "NumLk", "Num /", "Num *", "Num -", "Num 7", "Num 8", "Num 9", "Num +", "Num 4", "Num 5", "Num 6", "Num 1", "Num 2", "Num 3", "Num 0", "Num .", "Num Enter"
    ];

    public Task<bool> WriteDpiAsync(IReadOnlyList<DpiStage> stages, int activeIndex, bool independentXY, CancellationToken ct = default) =>
        Task.FromResult(false);

    public Task<bool> SetActiveDpiIndexAsync(int index, CancellationToken ct = default) => Task.FromResult(false);
    public Task<bool> WritePollingRateAsync(int hz, bool? support8K = null, CancellationToken ct = default) => Task.FromResult(false);
    public Task<bool> WriteLodAndMotionSyncAsync(int lodLevel, bool motionSync, CancellationToken ct = default) => Task.FromResult(false);
    public Task<bool> WriteSystemParamsAsync(MouseConfiguration cfg, CancellationToken ct = default) => Task.FromResult(true);
    public Task<bool> WriteKeyBindingAsync(KeyBinding binding, bool isLeftFlag = false, CancellationToken ct = default) => Task.FromResult(false);
    public Task<bool> WriteMacroAsync(MacroDefinition macro, int slot, CancellationToken ct = default) => Task.FromResult(true);

    public async Task<bool> WriteLightingAsync(LightingConfiguration lighting, CancellationToken ct = default)
    {
        if (!await SendCommandAsync(BuildWriteModePacket(lighting.Mode), ct).ConfigureAwait(false))
            return false;
        if (!await SendCommandAsync(BuildWriteSpeedPacket(lighting.Speed), ct).ConfigureAwait(false))
            return false;
        if (!await SendCommandAsync(BuildWriteBrightnessPacket(lighting.Brightness), ct).ConfigureAwait(false))
            return false;
        var c = lighting.ZoneColors.Count > 0 ? lighting.ZoneColors[0] : new RgbColor(0, 170, 255);
        return await SendCommandAsync(BuildWriteRgbPacket(c), ct).ConfigureAwait(false);
    }

    public Task<bool> WriteOledAsync(OledConfiguration oled, CancellationToken ct = default) => Task.FromResult(false);
    public Task<bool> WritePowerSavingAsync(PowerSavingConfiguration powerSaving, CancellationToken ct = default) => Task.FromResult(false);

    public Task<bool> WriteKeyboardKeyAsync(KeyboardKeyBinding binding, CancellationToken ct = default) =>
        SendCommandAsync(BuildWriteKeyPacket(binding.KeyIndex, binding.Binding), ct);

    public async Task<bool> ApplyFullConfigurationAsync(MouseConfiguration cfg, CancellationToken ct = default)
    {
        var lighting = cfg.Keyboard?.Backlight ?? cfg.Lighting;
        if (lighting is not null && !await WriteLightingAsync(lighting, ct).ConfigureAwait(false))
            return false;

        if (cfg.Keyboard is { } kbd)
        {
            var winLockPkt = BuildCommand(CmdWrite, 1, AddrWinLock, 0x00, [kbd.WinKeyLocked ? (byte)1 : (byte)0]);
            if (!await SendCommandAsync(winLockPkt, ct).ConfigureAwait(false))
                return false;
        }
        return true;
    }

    public Task<bool> RestoreFactoryDefaultsAsync(CancellationToken ct = default) =>
        WriteLightingAsync(new LightingConfiguration { Mode = 0, Speed = 2, Brightness = 8 }, ct);

    public Task<bool> RunPairingAsync(IProgress<PairingProgress>? progress = null, CancellationToken ct = default) =>
        Task.FromResult(false);

    public async Task<byte[]?> ReadFlashAsync(uint address, int length, CancellationToken ct = default)
    {
        var pkt = BuildCommand(CmdRead, (byte)Math.Clamp(length, 1, 56), (ushort)address);
        return await SendAndReceiveRawAsync(pkt, ct).ConfigureAwait(false);
    }

    public Task<bool> WriteFlashAsync(uint address, byte[] data, CancellationToken ct = default) =>
        SendCommandAsync(BuildCommand(CmdWrite, (byte)data.Length, (ushort)address, 0x00, data), ct);

    private async Task<bool> SendCommandAsync(byte[] packet, CancellationToken ct) =>
        await SendAndReceiveRawAsync(packet, ct).ConfigureAwait(false) is not null;

    private async Task<byte[]?> SendAndReceiveRawAsync(byte[] packet, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await Task.Run(async () =>
            {
                var rx = new byte[ReportSize];
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    ct.ThrowIfCancellationRequested();
                    _conn.SetFeatureReport(packet);
                    await Task.Delay(100, ct).ConfigureAwait(false);
                    Array.Clear(rx);
                    rx[0] = ReportId;
                    int read = _conn.GetFeatureReport(rx);
                    if (read > 0 && rx[0] == 1)
                        return rx;
                    await Task.Delay(50, ct).ConfigureAwait(false);
                }
                return null;
            }, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    public ValueTask DisposeAsync()
    {
        _gate.Dispose();
        return ValueTask.CompletedTask;
    }
}

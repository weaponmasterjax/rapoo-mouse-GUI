using System.Buffers.Binary;
using RapooConfig.Protocol.Hid;
using RapooConfig.Protocol.Models;

namespace RapooConfig.Protocol.Protocol;

/// <summary>
/// Driver for Rapoo V500PRO Wired (0x407A) and V500PRO Wireless (0x407B) mechanical keyboards.
/// 64-byte Report ID 0x04 packets (sub_11958B0): [0x04, 0x00, 0x00, cmd, offset16 LE, len, 0x00, payload...].
/// Transaction framing (sub_119A400): Unlock (0xB1) -> Write 24B chunks (0xB6) -> Commit (0xB2).
/// </summary>
public sealed class V500ProKeyboardDriver : IRapooDeviceDriver
{
    public const int ReportSize = 64;
    public const byte ReportId = 0x04;
    public const byte CmdUnlock = 0xB1;
    public const byte CmdCommit = 0xB2;
    public const byte CmdWriteChunk = 0xB6;

    private readonly IHidDeviceConnection _conn;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly byte[] _lightConfigBlock = new byte[30];

    public DeviceProfileDescriptor Profile { get; }

    public V500ProKeyboardDriver(IHidDeviceConnection connection, DeviceProfileDescriptor profile)
    {
        _conn = connection;
        Profile = profile;
        _lightConfigBlock[1] = 1;
        _lightConfigBlock[2] = 2;
        _lightConfigBlock[3] = 8;
    }

    public static byte[] BuildCommand(byte cmd, ushort offset, byte length, ReadOnlySpan<byte> payload = default)
    {
        var pkt = new byte[ReportSize];
        pkt[0] = ReportId;
        pkt[1] = 0x00;
        pkt[2] = 0x00;
        pkt[3] = cmd;
        BinaryPrimitives.WriteUInt16LittleEndian(pkt.AsSpan(4, 2), offset);
        pkt[6] = length;
        pkt[7] = 0x00;
        if (!payload.IsEmpty)
            payload[..Math.Min(payload.Length, ReportSize - 8)].CopyTo(pkt.AsSpan(8));
        return pkt;
    }

    public static byte[] BuildUnlockPacket() => BuildCommand(CmdUnlock, 0, 0);
    public static byte[] BuildCommitPacket() => BuildCommand(CmdCommit, 0, 0);
    public static byte[] BuildWriteChunkPacket(ushort offset, ReadOnlySpan<byte> payload) =>
        BuildCommand(CmdWriteChunk, offset, (byte)Math.Min(24, payload.Length), payload);

    public Task<DeviceTelemetry> ReadTelemetryAsync(CancellationToken ct = default) =>
        Task.FromResult(new DeviceTelemetry(100, 100, -1, DateTimeOffset.Now));

    public Task<MouseConfiguration> ReadConfigurationAsync(CancellationToken ct = default)
    {
        var backlight = new LightingConfiguration
        {
            Mode = Math.Clamp(_lightConfigBlock[1] - 1, 0, Math.Max(0, Profile.RgbModeNames.Count - 1)),
            Speed = _lightConfigBlock[2],
            Brightness = Math.Clamp((int)_lightConfigBlock[3], 1, 10),
            ZoneColors = [new RgbColor(_lightConfigBlock[4], _lightConfigBlock[5], _lightConfigBlock[6])]
        };

        var cfg = new MouseConfiguration
        {
            KeyBindings = [],
            Lighting = backlight.Clone(),
            Keyboard = new KeyboardConfiguration
            {
                Backlight = backlight,
                Keys = V700KeyboardDriver.CreateDefaultKeys(Profile.KeyboardKeyCount > 0 ? Profile.KeyboardKeyCount : 104)
            }
        };
        return Task.FromResult(cfg);
    }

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
        _lightConfigBlock[1] = (byte)(Math.Clamp(lighting.Mode, 0, Math.Max(0, Profile.RgbModeNames.Count - 1)) + 1);
        _lightConfigBlock[2] = (byte)Math.Clamp(lighting.Speed, 0, 4);
        _lightConfigBlock[3] = (byte)Math.Clamp(lighting.Brightness, 1, 10);
        if (lighting.ZoneColors.Count > 0)
        {
            _lightConfigBlock[4] = lighting.ZoneColors[0].R;
            _lightConfigBlock[5] = lighting.ZoneColors[0].G;
            _lightConfigBlock[6] = lighting.ZoneColors[0].B;
        }

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await Task.Run(async () =>
            {
                var ack = new byte[ReportSize];
                _conn.SetFeatureReport(BuildUnlockPacket());
                await Task.Delay(40, ct).ConfigureAwait(false);

                for (int off = 0; off < _lightConfigBlock.Length; off += 24)
                {
                    int len = Math.Min(24, _lightConfigBlock.Length - off);
                    var chunkPkt = BuildWriteChunkPacket((ushort)off, _lightConfigBlock.AsSpan(off, len));
                    _conn.SetFeatureReport(chunkPkt);
                    await Task.Delay(40, ct).ConfigureAwait(false);
                    Array.Clear(ack);
                    ack[0] = ReportId;
                    _conn.GetFeatureReport(ack);
                }

                _conn.SetFeatureReport(BuildCommitPacket());
                await Task.Delay(40, ct).ConfigureAwait(false);
                return true;
            }, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<bool> WriteOledAsync(OledConfiguration oled, CancellationToken ct = default) => Task.FromResult(false);
    public Task<bool> WritePowerSavingAsync(PowerSavingConfiguration powerSaving, CancellationToken ct = default) => Task.FromResult(false);

    public async Task<bool> WriteKeyboardKeyAsync(KeyboardKeyBinding binding, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await Task.Run(async () =>
            {
                _conn.SetFeatureReport(BuildUnlockPacket());
                await Task.Delay(40, ct).ConfigureAwait(false);
                byte[] encoded = KeyCodecs.Encode(binding.Binding);
                _conn.SetFeatureReport(BuildWriteChunkPacket((ushort)(0x0100 + binding.KeyIndex * 4), encoded));
                await Task.Delay(40, ct).ConfigureAwait(false);
                _conn.SetFeatureReport(BuildCommitPacket());
                return true;
            }, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<bool> ApplyFullConfigurationAsync(MouseConfiguration cfg, CancellationToken ct = default)
    {
        var lighting = cfg.Keyboard?.Backlight ?? cfg.Lighting;
        return lighting is not null ? WriteLightingAsync(lighting, ct) : Task.FromResult(true);
    }

    public Task<bool> RestoreFactoryDefaultsAsync(CancellationToken ct = default) =>
        WriteLightingAsync(new LightingConfiguration { Mode = 0, Speed = 2, Brightness = 8 }, ct);

    public Task<bool> RunPairingAsync(IProgress<PairingProgress>? progress = null, CancellationToken ct = default) =>
        Task.FromResult(false);

    public Task<byte[]?> ReadFlashAsync(uint address, int length, CancellationToken ct = default) =>
        Task.FromResult<byte[]?>((byte[])_lightConfigBlock.Clone());

    public Task<bool> WriteFlashAsync(uint address, byte[] data, CancellationToken ct = default) =>
        Task.FromResult(false);

    public void Dispose() => _gate.Dispose();

    public ValueTask DisposeAsync()
    {
        _gate.Dispose();
        return ValueTask.CompletedTask;
    }
}

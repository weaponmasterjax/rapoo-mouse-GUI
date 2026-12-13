using System.Buffers.Binary;
using RapooConfig.Protocol.Hid;
using RapooConfig.Protocol.Models;

namespace RapooConfig.Protocol.Protocol;

/// <summary>
/// Driver for FDeviceVT900S (0x4122, OLED 128x32 + Dual-zone RGB + Weighted Checksum Profile).
/// </summary>
public sealed class Vt900sDriver : IRapooDeviceDriver
{
    public const int ProfileLength = 476; // 0x1DC
    public const int ProfileReportLength = 512; // 0x200

    private readonly IHidDeviceConnection _conn;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private byte[] _profileBuf = new byte[488];

    public DeviceProfileDescriptor Profile { get; }

    public Vt900sDriver(IHidDeviceConnection connection, DeviceProfileDescriptor profile)
    {
        _conn = connection;
        Profile = profile;
        _profileBuf[0] = 1;
    }

    /// <summary>
    /// Weighted checksum from sub_111AA30 / sub_111AAB0: sum(odd) + 3 * sum(even) over [start..end).
    /// </summary>
    public static ushort ComputeWeightedChecksum(ReadOnlySpan<byte> data, int startIndex, int endExclusive)
    {
        int sumOdd = 0;
        int sumEven = 0;
        for (int i = startIndex; i < endExclusive; i++)
        {
            if (i % 2 != 0)
                sumOdd += data[i];
            else
                sumEven += data[i];
        }
        return unchecked((ushort)(sumOdd + 3 * sumEven));
    }

    public static byte[] BuildReadCommand() => [0x05, 0x83, 0x00];

    public static byte[] BuildProfileWriteReport(ReadOnlySpan<byte> profile476)
    {
        var report = new byte[ProfileReportLength];
        report[0] = 0x03;
        report[1] = 0x00;
        report[2] = 0x00;
        report[3] = 0x02;
        report[4] = 0x00;
        int copyLen = Math.Min(profile476.Length, ProfileReportLength - 7);
        profile476[..copyLen].CopyTo(report.AsSpan(7));

        ushort crc = ComputeWeightedChecksum(report.AsSpan(7), 242, 476);
        report[7 + 479] = (byte)(crc & 0xFF);
        report[7 + 480] = (byte)((crc >> 8) & 0xFF);
        return report;
    }

    public static byte EncodeLightModeByte(int uiMode) => uiMode switch
    {
        0 => 128,
        1 => 131,
        2 => 130,
        3 => 129,
        4 => 132,
        5 => 133,
        _ => 128
    };

    public static int DecodeLightModeByte(byte wire) => wire switch
    {
        128 => 0,
        131 => 1,
        130 => 2,
        129 => 3,
        132 => 4,
        133 => 5,
        _ => 0
    };

    public Task<DeviceTelemetry> ReadTelemetryAsync(CancellationToken ct = default) =>
        Task.FromResult(new DeviceTelemetry(100, 100, -1, DateTimeOffset.Now));

    public async Task<MouseConfiguration> ReadConfigurationAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await Task.Run(async () =>
            {
                _conn.SendOutputReport(BuildReadCommand());
                await Task.Delay(50, ct).ConfigureAwait(false);
                var rx = new byte[1032];
                rx[0] = 0x06;
                int len = _conn.GetFeatureReport(rx);
                if (len >= ProfileLength + 8)
                    rx.AsSpan(8, ProfileLength).CopyTo(_profileBuf);
            }, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        var cfg = new MouseConfiguration
        {
            ActiveDpiIndex = Math.Clamp((int)_profileBuf[248], 0, MouseConfiguration.MaxDpiStages - 1),
            Lighting = new LightingConfiguration
            {
                Mode = DecodeLightModeByte(_profileBuf[256]),
                Speed = 2,
                Brightness = 8,
                ZoneColors =
                [
                    new RgbColor(_profileBuf[260], _profileBuf[261], _profileBuf[262]),
                    new RgbColor(_profileBuf[263], _profileBuf[264], _profileBuf[265])
                ]
            },
            Oled = new OledConfiguration(Profile.OledWidth, Profile.OledHeight, _profileBuf[247])
        };

        for (int i = 0; i < MouseConfiguration.MaxDpiStages; i++)
        {
            ushort lo = _profileBuf[300 + i];
            ushort hi = _profileBuf[308 + i];
            int dpi = Math.Clamp((lo | (hi << 8)) * 50, Profile.DpiMin, Profile.DpiMax);
            cfg.DpiStages[i].X = dpi;
            cfg.DpiStages[i].Y = dpi;
            cfg.DpiStages[i].Enabled = i < Math.Max(1, (int)_profileBuf[248] + 1);
        }

        return cfg;
    }

    public Task<bool> WriteDpiAsync(IReadOnlyList<DpiStage> stages, int activeIndex, bool independentXY, CancellationToken ct = default)
    {
        var enabled = stages.Where(s => s.Enabled).ToList();
        var disabled = stages.Where(s => !s.Enabled).ToList();
        if (enabled.Count == 0)
            throw new InvalidOperationException("At least one DPI stage must remain enabled.");

        var ordered = enabled.Concat(disabled).Take(MouseConfiguration.MaxDpiStages).ToList();
        for (int i = 0; i < MouseConfiguration.MaxDpiStages; i++)
        {
            ushort code = (ushort)(Math.Clamp(ordered[i].X, Profile.DpiMin, Profile.DpiMax) / 50);
            byte lo = (byte)(code & 0xFF);
            byte hi = (byte)((code >> 8) & 0xFF);
            _profileBuf[300 + i] = lo;
            _profileBuf[316 + i] = lo;
            _profileBuf[308 + i] = hi;
            _profileBuf[324 + i] = hi;
        }
        _profileBuf[248] = (byte)Math.Clamp(activeIndex, 0, enabled.Count - 1);
        return CommitProfileAsync(ct);
    }

    public Task<bool> SetActiveDpiIndexAsync(int index, CancellationToken ct = default)
    {
        _profileBuf[248] = (byte)Math.Clamp(index, 0, MouseConfiguration.MaxDpiStages - 1);
        return CommitProfileAsync(ct);
    }

    public Task<bool> WritePollingRateAsync(int hz, bool? support8K = null, CancellationToken ct = default)
    {
        _profileBuf[249] = WeiShengCodecs.EncodePollingCode(hz);
        return CommitProfileAsync(ct);
    }

    public Task<bool> WriteLodAndMotionSyncAsync(int lodLevel, bool motionSync, CancellationToken ct = default) =>
        Task.FromResult(true);

    public Task<bool> WriteSystemParamsAsync(MouseConfiguration cfg, CancellationToken ct = default) =>
        Task.FromResult(true);

    public Task<bool> WriteKeyBindingAsync(KeyBinding binding, bool isLeftFlag = false, CancellationToken ct = default) =>
        CommitProfileAsync(ct);

    public Task<bool> WriteMacroAsync(MacroDefinition macro, int slot, CancellationToken ct = default) =>
        Task.FromResult(true);

    public Task<bool> WriteLightingAsync(LightingConfiguration lighting, CancellationToken ct = default)
    {
        byte modeByte = EncodeLightModeByte(lighting.Mode);
        _profileBuf[256] = modeByte;
        _profileBuf[259] = modeByte;
        if (lighting.ZoneColors.Count > 0)
        {
            _profileBuf[260] = lighting.ZoneColors[0].R;
            _profileBuf[261] = lighting.ZoneColors[0].G;
            _profileBuf[262] = lighting.ZoneColors[0].B;
        }
        if (lighting.ZoneColors.Count > 1)
        {
            _profileBuf[263] = lighting.ZoneColors[1].R;
            _profileBuf[264] = lighting.ZoneColors[1].G;
            _profileBuf[265] = lighting.ZoneColors[1].B;
        }
        return CommitProfileAsync(ct);
    }

    public async Task<bool> WriteOledAsync(OledConfiguration oled, CancellationToken ct = default)
    {
        _profileBuf[247] = oled.Mode;
        if (!await CommitProfileAsync(ct).ConfigureAwait(false))
            return false;

        if (oled.Pixels.Length < OledCodec.Vt900sWidth * OledCodec.Vt900sHeight)
            return true;

        byte[] packed = OledCodec.Encode128x32(oled.Pixels);
        byte[] report = OledCodec.BuildVt900sImageReport(packed);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await Task.Run(() =>
            {
                _conn.SendOutputReport(report);
            }, ct).ConfigureAwait(false);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task<bool> WritePowerSavingAsync(PowerSavingConfiguration powerSaving, CancellationToken ct = default) =>
        Task.FromResult(false);

    public Task<bool> WriteKeyboardKeyAsync(KeyboardKeyBinding binding, CancellationToken ct = default) =>
        Task.FromResult(false);

    public async Task<bool> ApplyFullConfigurationAsync(MouseConfiguration cfg, CancellationToken ct = default)
    {
        if (cfg.Lighting is not null)
            await WriteLightingAsync(cfg.Lighting, ct).ConfigureAwait(false);
        if (!await WriteDpiAsync(cfg.DpiStages, cfg.ActiveDpiIndex, cfg.IndependentDpiXY, ct).ConfigureAwait(false))
            return false;
        if (cfg.Oled is not null)
            return await WriteOledAsync(cfg.Oled, ct).ConfigureAwait(false);
        return true;
    }

    public Task<bool> RestoreFactoryDefaultsAsync(CancellationToken ct = default) =>
        CommitProfileAsync(ct);

    public Task<bool> RunPairingAsync(IProgress<PairingProgress>? progress = null, CancellationToken ct = default) =>
        Task.FromResult(false);

    public Task<byte[]?> ReadFlashAsync(uint address, int length, CancellationToken ct = default) =>
        Task.FromResult<byte[]?>(_profileBuf.Take(Math.Min(length, _profileBuf.Length)).ToArray());

    public Task<bool> WriteFlashAsync(uint address, byte[] data, CancellationToken ct = default) =>
        Task.FromResult(false);

    private async Task<bool> CommitProfileAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await Task.Run(() =>
            {
                var report = BuildProfileWriteReport(_profileBuf);
                _conn.SendOutputReport(report);
                return true;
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

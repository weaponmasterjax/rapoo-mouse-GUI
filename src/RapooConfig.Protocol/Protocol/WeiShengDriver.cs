using RapooConfig.Protocol.Hid;
using RapooConfig.Protocol.Models;

namespace RapooConfig.Protocol.Protocol;

/// <summary>
/// Driver for WeiSheng & VT30 wired mice (8 PIDs: 0x4167, 0x4177, 0x417A, 0x417B, 0x4181, 0x4184, 0x4185, 0x4186).
/// Uses 2x64-byte profile page transactions via Report ID 0x04 (sub_1145770 / sub_1135BF0).
/// </summary>
public sealed class WeiShengDriver : IRapooDeviceDriver
{
    public const int PageSize = 64;
    private readonly IHidDeviceConnection _conn;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private byte[] _page0 = CreateDefaultPage0();
    private byte[] _page1 = new byte[PageSize];

    public DeviceProfileDescriptor Profile { get; }

    public WeiShengDriver(IHidDeviceConnection connection, DeviceProfileDescriptor profile)
    {
        _conn = connection;
        Profile = profile;
        _page1[0] = 0x04;
    }

    public static byte[] BuildReadRequest() => [0x04, 0xA0, 0x01, 0x01, .. new byte[PageSize - 4]];

    private static byte[] CreateDefaultPage0()
    {
        var p = new byte[PageSize];
        p[0] = 0x04;
        p[3] = 0x02;
        p[7] = 2; // Active DPI stage
        p[8] = 0x7F;
        int[] dpis = [400, 800, 1200, 1600, 2400, 3200, 6200];
        for (int i = 0; i < 7; i++)
            p[10 + i * 3] = WeiShengCodecs.EncodeDpiCode(dpis[i], null);
        p[33] = 3; // 1000 Hz
        p[37] = 0;
        p[41] = 127;
        p[42] = 0;
        p[43] = 170;
        p[44] = 255;
        return p;
    }

    public static (byte[] Page0, byte[] Page1) BuildWritePackets(byte[] page0, byte[] page1)
    {
        var p0 = new byte[PageSize];
        var p1 = new byte[PageSize];
        page0.AsSpan(0, Math.Min(PageSize, page0.Length)).CopyTo(p0);
        page1.AsSpan(0, Math.Min(PageSize, page1.Length)).CopyTo(p1);
        p0[0] = 0x04;
        p0[3] = 0x02;
        p1[0] = 0x04;
        p1[3] = 0x02;
        return (p0, p1);
    }

    public Task<DeviceTelemetry> ReadTelemetryAsync(CancellationToken ct = default) =>
        Task.FromResult(new DeviceTelemetry(100, 100, -1, DateTimeOffset.Now));

    public async Task<MouseConfiguration> ReadConfigurationAsync(CancellationToken ct = default)
    {
        var pages = await ReadPagesAsync(ct).ConfigureAwait(false);
        if (pages is not null)
        {
            _page0 = pages.Value.Page0;
            _page1 = pages.Value.Page1;
        }

        var cfg = new MouseConfiguration
        {
            ActiveDpiIndex = Math.Clamp((int)_page0[7], 0, MouseConfiguration.MaxDpiStages - 1),
            PollingRateHz = WeiShengCodecs.DecodePollingHz(_page0[33]),
            Lighting = new LightingConfiguration
            {
                Mode = Math.Clamp((int)_page0[37], 0, Math.Max(0, Profile.RgbModeNames.Count - 1)),
                Brightness = _page0[41] > 0 ? 10 : 5,
                Speed = 2,
                ZoneColors = [new RgbColor(_page0[42], _page0[43], _page0[44])]
            }
        };

        byte mask = _page0[8] == 0 ? (byte)0x7F : _page0[8];
        for (int i = 0; i < MouseConfiguration.MaxDpiStages; i++)
        {
            int dpi = Math.Clamp(WeiShengCodecs.DecodeDpiCode(_page0[10 + i * 3], Profile.OptionalDpiValues), Profile.DpiMin, Profile.DpiMax);
            cfg.DpiStages[i].X = dpi;
            cfg.DpiStages[i].Y = dpi;
            cfg.DpiStages[i].Enabled = ((mask >> (6 - i)) & 1) != 0;
        }

        cfg.KeyBindings.Clear();
        foreach (var (offset, btnId) in WeiShengCodecs.GetSlots(Profile.Pid))
        {
            cfg.KeyBindings.Add(WeiShengCodecs.Decode(btnId, _page1.AsSpan(offset, 5)));
        }
        cfg.KeyBindings = cfg.KeyBindings.OrderBy(k => (int)k.ButtonId).ToList();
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
            _page0[10 + i * 3] = WeiShengCodecs.EncodeDpiCode(ordered[i].X, Profile.OptionalDpiValues);

        _page0[7] = (byte)Math.Clamp(activeIndex, 0, enabled.Count - 1);
        _page0[8] = (byte)(0x7F >> disabled.Count);
        return CommitPagesAsync(ct);
    }

    public Task<bool> SetActiveDpiIndexAsync(int index, CancellationToken ct = default)
    {
        _page0[7] = (byte)Math.Clamp(index, 0, MouseConfiguration.MaxDpiStages - 1);
        return CommitPagesAsync(ct);
    }

    public Task<bool> WritePollingRateAsync(int hz, bool? support8K = null, CancellationToken ct = default)
    {
        _page0[33] = WeiShengCodecs.EncodePollingCode(hz);
        return CommitPagesAsync(ct);
    }

    public Task<bool> WriteLodAndMotionSyncAsync(int lodLevel, bool motionSync, CancellationToken ct = default) =>
        Task.FromResult(true);

    public Task<bool> WriteSystemParamsAsync(MouseConfiguration cfg, CancellationToken ct = default) =>
        Task.FromResult(true);

    public Task<bool> WriteKeyBindingAsync(KeyBinding binding, bool isLeftFlag = false, CancellationToken ct = default)
    {
        var slots = WeiShengCodecs.GetSlots(Profile.Pid);
        foreach (var (offset, btnId) in slots)
        {
            if (btnId == binding.ButtonId)
            {
                WeiShengCodecs.Encode(binding).AsSpan(0, 5).CopyTo(_page1.AsSpan(offset, 5));
                return CommitPagesAsync(ct);
            }
        }
        return Task.FromResult(false);
    }

    public Task<bool> WriteMacroAsync(MacroDefinition macro, int slot, CancellationToken ct = default) =>
        Task.FromResult(true);

    public Task<bool> WriteLightingAsync(LightingConfiguration lighting, CancellationToken ct = default)
    {
        int mode = Math.Clamp(lighting.Mode, 0, 5);
        _page0[37] = (byte)mode;
        _page0[41] = mode is 0 or 1 or 4 ? (byte)127 : (byte)0;
        var color = lighting.ZoneColors.Count > 0 ? lighting.ZoneColors[0] : new RgbColor(0, 170, 255);
        _page0[42] = color.R;
        _page0[43] = color.G;
        _page0[44] = color.B;
        return CommitPagesAsync(ct);
    }

    public Task<bool> WriteOledAsync(OledConfiguration oled, CancellationToken ct = default) => Task.FromResult(false);
    public Task<bool> WritePowerSavingAsync(PowerSavingConfiguration powerSaving, CancellationToken ct = default) => Task.FromResult(false);
    public Task<bool> WriteKeyboardKeyAsync(KeyboardKeyBinding binding, CancellationToken ct = default) => Task.FromResult(false);

    public Task<bool> ApplyFullConfigurationAsync(MouseConfiguration cfg, CancellationToken ct = default)
    {
        if (!KeyCodecs.HasAtLeastOneLeftClick(cfg.KeyBindings))
            throw new InvalidOperationException("At least one button must remain assigned to Left Click.");

        var enabled = cfg.DpiStages.Where(s => s.Enabled).ToList();
        var disabled = cfg.DpiStages.Where(s => !s.Enabled).ToList();
        if (enabled.Count == 0) enabled.Add(cfg.DpiStages[0]);

        var ordered = enabled.Concat(disabled).Take(MouseConfiguration.MaxDpiStages).ToList();
        for (int i = 0; i < MouseConfiguration.MaxDpiStages; i++)
            _page0[10 + i * 3] = WeiShengCodecs.EncodeDpiCode(ordered[i].X, Profile.OptionalDpiValues);

        _page0[7] = (byte)Math.Clamp(cfg.ActiveDpiIndex, 0, enabled.Count - 1);
        _page0[8] = (byte)(0x7F >> disabled.Count);
        _page0[33] = WeiShengCodecs.EncodePollingCode(cfg.PollingRateHz);

        if (cfg.Lighting is { } lt)
        {
            int mode = Math.Clamp(lt.Mode, 0, 5);
            _page0[37] = (byte)mode;
            _page0[41] = mode is 0 or 1 or 4 ? (byte)127 : (byte)0;
            var c = lt.ZoneColors.Count > 0 ? lt.ZoneColors[0] : new RgbColor(0, 170, 255);
            _page0[42] = c.R;
            _page0[43] = c.G;
            _page0[44] = c.B;
        }

        foreach (var kb in cfg.KeyBindings)
        {
            foreach (var (offset, btnId) in WeiShengCodecs.GetSlots(Profile.Pid))
            {
                if (btnId == kb.ButtonId)
                {
                    WeiShengCodecs.Encode(kb).AsSpan(0, 5).CopyTo(_page1.AsSpan(offset, 5));
                    break;
                }
            }
        }

        return CommitPagesAsync(ct);
    }

    public Task<bool> RestoreFactoryDefaultsAsync(CancellationToken ct = default)
    {
        _page0 = CreateDefaultPage0();
        _page1 = new byte[PageSize];
        _page1[0] = 0x04;
        var defaults = MouseConfiguration.CreateDefaultKeyBindings();
        foreach (var kb in defaults)
        {
            foreach (var (offset, btnId) in WeiShengCodecs.GetSlots(Profile.Pid))
            {
                if (btnId == kb.ButtonId)
                    WeiShengCodecs.Encode(kb).AsSpan(0, 5).CopyTo(_page1.AsSpan(offset, 5));
            }
        }
        return CommitPagesAsync(ct);
    }

    public Task<bool> RunPairingAsync(IProgress<PairingProgress>? progress = null, CancellationToken ct = default) =>
        Task.FromResult(false);

    public async Task<byte[]?> ReadFlashAsync(uint address, int length, CancellationToken ct = default)
    {
        var pages = await ReadPagesAsync(ct).ConfigureAwait(false);
        if (pages is null) return null;
        return pages.Value.Page0.Concat(pages.Value.Page1).Take(length).ToArray();
    }

    public Task<bool> WriteFlashAsync(uint address, byte[] data, CancellationToken ct = default) =>
        Task.FromResult(false);

    private async Task<(byte[] Page0, byte[] Page1)?> ReadPagesAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await Task.Run(async () =>
            {
                _conn.WriteReport(BuildReadRequest());
                await Task.Delay(100, ct).ConfigureAwait(false);
                var p0 = new byte[PageSize];
                if (_conn.ReadReport(p0, 500) <= 0)
                    return ((byte[], byte[])?)null;

                await Task.Delay(100, ct).ConfigureAwait(false);
                var p1 = new byte[PageSize];
                if (_conn.ReadReport(p1, 500) <= 0)
                    return ((byte[], byte[])?)null;

                return (p0, p1);
            }, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<bool> CommitPagesAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await Task.Run(async () =>
            {
                var (p0, p1) = BuildWritePackets(_page0, _page1);
                var ack = new byte[PageSize];
                _conn.WriteReport(p0);
                await Task.Delay(100, ct).ConfigureAwait(false);
                _conn.ReadReport(ack, 500);

                _conn.WriteReport(p1);
                await Task.Delay(100, ct).ConfigureAwait(false);
                _conn.ReadReport(ack, 500);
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

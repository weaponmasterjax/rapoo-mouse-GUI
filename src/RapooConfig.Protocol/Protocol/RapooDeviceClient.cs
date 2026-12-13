using System.Buffers.Binary;
using System.Security.Cryptography;
using RapooConfig.Protocol.Hid;
using RapooConfig.Protocol.Models;

namespace RapooConfig.Protocol.Protocol;

public sealed class RapooDeviceClient : IAsyncDisposable, IDisposable
{
    private readonly IHidDeviceConnection _conn;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public DeviceProfileDescriptor Profile { get; }
    public HidDeviceDescriptor Descriptor => _conn.Descriptor;

    public RapooDeviceClient(IHidDeviceConnection connection, DeviceProfileDescriptor? profile = null)
    {
        _conn = connection;
        Profile = profile ?? DeviceCatalog.Resolve(connection.Descriptor.Vid, connection.Descriptor.Pid, connection.Descriptor.ProductName);
    }

    public async Task<DeviceTelemetry> ReadTelemetryAsync(CancellationToken ct = default)
    {
        int fwRaw = -1;
        int battery = -1;
        int dongleFw = -1;

        var fwResp = await SendAndReceiveAsync(RapooPackets.BuildGetMouseFw(Profile.TargetByte), ct);
        if (fwResp is not null)
            fwRaw = RapooPackets.DecodeMouseFirmwareVersion(fwResp[1]);

        if (Profile.IsWireless)
        {
            var batResp = await SendAndReceiveAsync(RapooPackets.BuildGetBattery(Profile.TargetByte), ct);
            if (batResp is not null)
                battery = Math.Clamp((int)batResp[1], 0, 100);

            var dgResp = await SendAndReceiveAsync(RapooPackets.BuildGetDongleFw(), ct);
            if (dgResp is not null)
                dongleFw = RapooPackets.DecodeDongleFirmwareVersion(dgResp[1]);
        }
        else
        {
            battery = 100;
        }

        return new DeviceTelemetry(battery, fwRaw, dongleFw, DateTimeOffset.Now);
    }

    public async Task<MouseConfiguration> ReadConfigurationAsync(CancellationToken ct = default)
    {
        var cfg = new MouseConfiguration();

        // 1. Read 0x0880 (24 bytes): polling rate [0..3], LOD+Motion [4..7], DPI X [8..23]
        var block880 = await ReadFlashAsync(RapooPackets.AddrPollingRate, 24, ct);
        if (block880 is not null)
        {
            int pollOff = Profile.PollingRateOffset;
            if (!Profile.IsWireless && !Profile.IsHsdm && pollOff == 2)
            {
                // Classic VT9PRO wired uses +2 when FW >= 213
                pollOff = 2;
            }
            cfg.PollingRateHz = RapooPackets.DecodePollingRateHz(block880[pollOff], Profile.IsHsdm || Profile.IsClassic4K);
            cfg.Support8K = Profile.IsHsdm && block880[1] == 1;

            int rawLod = block880[4];
            cfg.LodLevel = Math.Clamp(rawLod - 1, 0, 10);
            cfg.MotionSync = block880[5] != 0;

            int enabledCount = Math.Clamp(block880[22] + 1, 1, MouseConfiguration.MaxDpiStages);
            for (int i = 0; i < MouseConfiguration.MaxDpiStages; i++)
            {
                int val = BinaryPrimitives.ReadUInt16LittleEndian(block880.AsSpan(8 + i * 2, 2));
                cfg.DpiStages[i].X = Math.Clamp(val == 0 ? 1600 : val, MouseConfiguration.MinDpi, MouseConfiguration.MaxDpi);
                cfg.DpiStages[i].Y = cfg.DpiStages[i].X;
                cfg.DpiStages[i].Enabled = i < enabledCount;
            }
        }

        // 2. Read 0x0898 (4 bytes): active DPI index
        var block898 = await ReadFlashAsync(RapooPackets.AddrActiveDpi, 4, ct);
        if (block898 is not null)
        {
            cfg.ActiveDpiIndex = Math.Clamp((int)block898[0], 0, MouseConfiguration.MaxDpiStages - 1);
        }

        // 3. Read 0x08C0 (24 bytes): sys params [0..3], sensor angle+glass [4..7], DPI Y [8..23]
        var block8C0 = await ReadFlashAsync(RapooPackets.AddrSysParams, 24, ct);
        if (block8C0 is not null)
        {
            cfg.KeyDownDebounceMs = RapooPackets.SnapDebounceMs(block8C0[0]);
            cfg.KeyUpDebounceMs = RapooPackets.SnapDebounceMs(block8C0[1]);
            cfg.SleepTimeMinutes = Math.Clamp((int)block8C0[2], 1, 60);

            byte flags = block8C0[3];
            cfg.AngleSnapping = (flags & 0x01) == 0;
            cfg.RippleControl = (flags & 0x02) == 0;

            sbyte angle = unchecked((sbyte)block8C0[4]);
            cfg.SensorAngle = angle is >= -30 and <= 30 ? angle : 0;
            cfg.GlassMode = block8C0[5] == 1;

            bool anyDiff = false;
            for (int i = 0; i < MouseConfiguration.MaxDpiStages; i++)
            {
                int yVal = BinaryPrimitives.ReadUInt16LittleEndian(block8C0.AsSpan(8 + i * 2, 2));
                if (yVal >= MouseConfiguration.MinDpi && yVal <= MouseConfiguration.MaxDpi)
                {
                    cfg.DpiStages[i].Y = yVal;
                    if (yVal != cfg.DpiStages[i].X)
                        anyDiff = true;
                }
            }
            cfg.IndependentDpiXY = anyDiff;
        }

        // 4. Read 0x0600 (60 bytes in 3 chunks: 24 + 24 + 12)
        var keyFlash = new byte[60];
        var k0 = await ReadFlashAsync(RapooPackets.AddrKeyMapBase, 24, ct);
        var k1 = await ReadFlashAsync(RapooPackets.AddrKeyMapBase + 24, 24, ct);
        var k2 = await ReadFlashAsync(RapooPackets.AddrKeyMapBase + 48, 12, ct);
        if (k0 is not null && k1 is not null && k2 is not null)
        {
            k0.AsSpan(0, 24).CopyTo(keyFlash.AsSpan(0, 24));
            k1.AsSpan(0, 24).CopyTo(keyFlash.AsSpan(24, 24));
            k2.AsSpan(0, 12).CopyTo(keyFlash.AsSpan(48, 12));

            cfg.KeyBindings.Clear();
            foreach (var slot in KeyCodecs.FlashSlots)
            {
                if (slot.ButtonId is { } btnId)
                {
                    cfg.KeyBindings.Add(KeyCodecs.Decode(btnId, keyFlash.AsSpan(slot.SlotIndex * 4, 4)));
                }
            }
            cfg.KeyBindings = cfg.KeyBindings.OrderBy(k => (int)k.ButtonId).ToList();
        }

        return cfg;
    }

    public async Task<bool> WriteDpiAsync(IReadOnlyList<DpiStage> stages, int activeIndex, bool independentXY, CancellationToken ct = default)
    {
        var enabled = stages.Where(s => s.Enabled).ToList();
        var disabled = stages.Where(s => !s.Enabled).ToList();
        if (enabled.Count == 0)
            throw new InvalidOperationException("At least one DPI stage must remain enabled.");

        var ordered = enabled.Concat(disabled).Take(MouseConfiguration.MaxDpiStages).ToList();
        byte maxEnabledIdx = (byte)(enabled.Count - 1);
        int clampedActive = Math.Clamp(activeIndex, 0, maxEnabledIdx);

        var xBuf = new byte[16];
        var yBuf = new byte[16];
        for (int i = 0; i < MouseConfiguration.MaxDpiStages; i++)
        {
            ushort xVal = (ushort)Math.Clamp(ordered[i].X, MouseConfiguration.MinDpi, MouseConfiguration.MaxDpi);
            ushort yVal = (ushort)Math.Clamp(independentXY ? ordered[i].Y : xVal, MouseConfiguration.MinDpi, MouseConfiguration.MaxDpi);
            BinaryPrimitives.WriteUInt16LittleEndian(xBuf.AsSpan(i * 2, 2), xVal);
            BinaryPrimitives.WriteUInt16LittleEndian(yBuf.AsSpan(i * 2, 2), yVal);
        }
        xBuf[14] = maxEnabledIdx;
        yBuf[14] = maxEnabledIdx;

        if (!await WriteFlashAsync(RapooPackets.AddrDpiX, xBuf, ct))
            return false;
        if (!await WriteFlashAsync(RapooPackets.AddrDpiY, yBuf, ct))
            return false;

        return await SetActiveDpiIndexAsync(clampedActive, ct);
    }

    public async Task<bool> SetActiveDpiIndexAsync(int index, CancellationToken ct = default)
    {
        var cur = await ReadFlashAsync(RapooPackets.AddrActiveDpi, 4, ct) ?? new byte[4];
        cur[0] = (byte)Math.Clamp(index, 0, MouseConfiguration.MaxDpiStages - 1);
        return await WriteFlashAsync(RapooPackets.AddrActiveDpi, cur[..4], ct);
    }

    public async Task<bool> WritePollingRateAsync(int hz, bool? support8K = null, CancellationToken ct = default)
    {
        var cur = await ReadFlashAsync(RapooPackets.AddrPollingRate, 4, ct) ?? new byte[4];
        byte encoded = RapooPackets.EncodePollingRateByte(hz, Profile.IsHsdm);
        cur[Profile.PollingRateOffset] = encoded;
        if (support8K.HasValue && Profile.IsHsdm)
        {
            cur[1] = support8K.Value ? (byte)1 : (byte)0;
        }
        return await WriteFlashAsync(RapooPackets.AddrPollingRate, cur[..4], ct);
    }

    public async Task<bool> WriteLodAndMotionSyncAsync(int lodLevel, bool motionSync, CancellationToken ct = default)
    {
        var cur = await ReadFlashAsync(RapooPackets.AddrLodAndMotion, 4, ct) ?? new byte[4];
        cur[0] = (byte)(Math.Clamp(lodLevel, 0, 10) + 1);
        cur[1] = motionSync ? (byte)1 : (byte)0;
        return await WriteFlashAsync(RapooPackets.AddrLodAndMotion, cur[..4], ct);
    }

    public async Task<bool> WriteSystemParamsAsync(MouseConfiguration cfg, CancellationToken ct = default)
    {
        var sys = new byte[4];
        sys[0] = (byte)RapooPackets.SnapDebounceMs(cfg.KeyDownDebounceMs);
        sys[1] = (byte)RapooPackets.SnapDebounceMs(cfg.KeyUpDebounceMs);
        sys[2] = (byte)Math.Clamp(cfg.SleepTimeMinutes, 1, 60);

        byte flags = 0;
        if (!cfg.AngleSnapping) flags |= 0x01;
        if (!cfg.RippleControl) flags |= 0x02;
        sys[3] = flags;

        if (!await WriteFlashAsync(RapooPackets.AddrSysParams, sys, ct))
            return false;

        var curAngle = await ReadFlashAsync(RapooPackets.AddrSensorAngle, 4, ct) ?? new byte[4];
        curAngle[0] = unchecked((byte)(sbyte)Math.Clamp(cfg.SensorAngle, -30, 30));
        curAngle[1] = cfg.GlassMode ? (byte)1 : (byte)0;
        return await WriteFlashAsync(RapooPackets.AddrSensorAngle, curAngle[..4], ct);
    }

    public async Task<bool> WriteKeyBindingAsync(KeyBinding binding, bool isLeftFlag = false, CancellationToken ct = default)
    {
        int slotIdx = KeyCodecs.GetSlotIndex(binding.ButtonId);
        uint addr = RapooPackets.AddrKeyMapBase + (uint)(slotIdx * 4);
        byte[] data = KeyCodecs.Encode(binding, isLeftFlag);
        return await WriteFlashAsync(addr, data, ct);
    }

    public async Task<bool> WriteMacroAsync(MacroDefinition macro, int slot, CancellationToken ct = default)
    {
        byte[] compiled = MacroCodec.Compile(macro);
        uint addr = RapooPackets.MacroSlotBaseAddress(slot);
        const int chunkSize = 24;

        for (int off = 0; off < compiled.Length; off += chunkSize)
        {
            int len = Math.Min(chunkSize, compiled.Length - off);
            // Device expects 24-byte write chunks for macro memory
            var chunk = new byte[chunkSize];
            compiled.AsSpan(off, len).CopyTo(chunk);
            if (!await WriteFlashAsync(addr + (uint)off, chunk, ct))
                return false;
            await Task.Delay(10, ct);
        }
        return true;
    }

    public async Task<bool> ApplyFullConfigurationAsync(MouseConfiguration cfg, CancellationToken ct = default)
    {
        if (!KeyCodecs.HasAtLeastOneLeftClick(cfg.KeyBindings))
            throw new InvalidOperationException("At least one button must remain assigned to Left Click.");

        if (!await WriteDpiAsync(cfg.DpiStages, cfg.ActiveDpiIndex, cfg.IndependentDpiXY, ct))
            return false;
        if (!await WritePollingRateAsync(cfg.PollingRateHz, cfg.Support8K, ct))
            return false;
        if (!await WriteLodAndMotionSyncAsync(cfg.LodLevel, cfg.MotionSync, ct))
            return false;
        if (!await WriteSystemParamsAsync(cfg, ct))
            return false;

        foreach (var kb in cfg.KeyBindings)
        {
            if (!await WriteKeyBindingAsync(kb, ct: ct))
                return false;
        }
        return true;
    }

    public Task<bool> RestoreFactoryDefaultsAsync(CancellationToken ct = default)
    {
        var defaults = new MouseConfiguration
        {
            PollingRateHz = Profile.IsHsdm || Profile.IsClassic4K ? 1000 : 1000,
            Support8K = false,
            LodLevel = 1,
            MotionSync = true,
            AngleSnapping = false,
            RippleControl = false,
            SensorAngle = 0,
            GlassMode = false,
            KeyDownDebounceMs = 4,
            KeyUpDebounceMs = 4,
            SleepTimeMinutes = 10,
            ActiveDpiIndex = 3,
            IndependentDpiXY = false
        };
        return ApplyFullConfigurationAsync(defaults, ct);
    }

    public async Task<bool> RunPairingAsync(IProgress<PairingProgress>? progress = null, CancellationToken ct = default)
    {
        progress?.Report(new PairingProgress("Init", 0.1, false, false, "Entering pairing mode..."));
        var initResp = await SendAndReceiveAsync(RapooPackets.BuildPairingInit(), ct);
        if (initResp is null)
        {
            progress?.Report(new PairingProgress("Failed", 1.0, true, false, "Receiver did not acknowledge pairing init."));
            return false;
        }

        uint rfId = BinaryPrimitives.ReadUInt32LittleEndian(RandomNumberGenerator.GetBytes(4));
        progress?.Report(new PairingProgress("Broadcasting", 0.25, false, false, "Turn mouse OFF and back ON, or hold Left + Middle + Right for 3s..."));
        var startResp = await SendAndReceiveAsync(RapooPackets.BuildPairingStart(Profile.IsClassic4K, rfId), ct);
        if (startResp is null)
        {
            progress?.Report(new PairingProgress("Failed", 1.0, true, false, "Failed to start pairing broadcast."));
            return false;
        }

        await Task.Delay(100, ct);
        const int maxPolls = 150;
        for (int i = 0; i < maxPolls; i++)
        {
            ct.ThrowIfCancellationRequested();
            double frac = 0.25 + 0.75 * ((double)i / maxPolls);
            progress?.Report(new PairingProgress("Waiting", frac, false, false, $"Waiting for mouse handshake ({(maxPolls - i) / 10}s)..."));

            var pollResp = await SendAndReceiveAsync(RapooPackets.BuildPairingPoll(), ct);
            if (pollResp is not null && pollResp[1] == 0x00)
            {
                progress?.Report(new PairingProgress("Paired", 1.0, true, true, "Mouse paired successfully!"));
                return true;
            }
            await Task.Delay(100, ct);
        }

        progress?.Report(new PairingProgress("Timeout", 1.0, true, false, "Pairing timed out after 15 seconds."));
        return false;
    }

    public async Task<byte[]?> ReadFlashAsync(uint address, int length, CancellationToken ct = default)
    {
        var resp = await SendAndReceiveAsync(RapooPackets.BuildReadFlash(Profile.TargetByte, address, (byte)length), ct);
        if (resp is null)
            return null;
        return resp.AsSpan(4, length).ToArray();
    }

    public async Task<bool> WriteFlashAsync(uint address, byte[] data, CancellationToken ct = default)
    {
        var pkt = RapooPackets.BuildWriteFlash(Profile.TargetByte, address, data);
        var resp = await SendAndReceiveAsync(pkt, ct);
        return resp is not null;
    }

    private async Task<byte[]?> SendAndReceiveAsync(byte[] txPacket, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await Task.Run(async () =>
            {
                var rx = new byte[RapooPackets.ReportSize];
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    ct.ThrowIfCancellationRequested();
                    _conn.SendOutputReport(txPacket);
                    await Task.Delay(40, ct).ConfigureAwait(false);

                    for (int poll = 0; poll < 5; poll++)
                    {
                        Array.Clear(rx);
                        rx[0] = RapooPackets.ReportId;
                        _conn.GetInputReport(rx);
                        if (rx[0] == RapooPackets.RespReady)
                        {
                            await Task.Delay(25, ct).ConfigureAwait(false);
                            return rx;
                        }
                        await Task.Delay(45, ct).ConfigureAwait(false);
                    }

                    await Task.Delay(60, ct).ConfigureAwait(false);
                }
                return null;
            }, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _gate.Dispose();
        _conn.Dispose();
    }

    public ValueTask DisposeAsync()
    {
        _gate.Dispose();
        return _conn.DisposeAsync();
    }
}

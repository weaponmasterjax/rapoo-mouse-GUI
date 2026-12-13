using System.Buffers.Binary;
using System.Security.Cryptography;
using RapooConfig.Protocol.Hid;
using RapooConfig.Protocol.Models;

namespace RapooConfig.Protocol.Protocol;

/// <summary>
/// Unified driver for Nordic / Realtek 0xBA protocol devices (66 HSDM/4K/8K PIDs + 51 Classic V+/1K/4K PIDs).
/// </summary>
public sealed class NordicBaDriver : IRapooDeviceDriver
{
    private readonly IHidDeviceConnection _conn;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public DeviceProfileDescriptor Profile { get; }

    public NordicBaDriver(IHidDeviceConnection connection, DeviceProfileDescriptor profile)
    {
        _conn = connection;
        Profile = profile;
    }

    public async Task<DeviceTelemetry> ReadTelemetryAsync(CancellationToken ct = default)
    {
        int fwRaw = -1;
        int battery = -1;
        bool isCharging = false;
        int dongleFw = -1;

        var fwResp = await SendAndReceiveAsync(RapooPackets.BuildGetMouseFw(Profile.TargetByte), ct).ConfigureAwait(false);
        if (fwResp is not null)
            fwRaw = RapooPackets.DecodeMouseFirmwareVersion(fwResp[1]);

        var batResp = await SendAndReceiveAsync(RapooPackets.BuildGetBattery(Profile.TargetByte), ct).ConfigureAwait(false);
        if (batResp is not null && RapooPackets.TryDecodeBatteryResponse(batResp, out int decodedBat, out bool decodedCharging))
        {
            battery = decodedBat;
            isCharging = decodedCharging;
        }
        else if (!Profile.IsWireless)
        {
            battery = 100;
        }

        if (Profile.IsWireless)
        {
            var dgResp = await SendAndReceiveAsync(RapooPackets.BuildGetDongleFw(), ct).ConfigureAwait(false);
            if (dgResp is not null)
                dongleFw = RapooPackets.DecodeDongleFirmwareVersion(dgResp[1]);
        }

        return new DeviceTelemetry(battery, fwRaw, dongleFw, DateTimeOffset.Now, isCharging);
    }

    public async Task<DeviceTelemetry> ReadBatteryTelemetryAsync(CancellationToken ct = default)
    {
        int battery = -1;
        bool isCharging = false;

        var batResp = await SendAndReceiveAsync(RapooPackets.BuildGetBattery(Profile.TargetByte), ct).ConfigureAwait(false);
        if (batResp is not null && RapooPackets.TryDecodeBatteryResponse(batResp, out int decodedBat, out bool decodedCharging))
        {
            battery = decodedBat;
            isCharging = decodedCharging;
        }
        else if (!Profile.IsWireless)
        {
            battery = 100;
        }

        return new DeviceTelemetry(battery, -1, -1, DateTimeOffset.Now, isCharging);
    }

    public async Task<MouseConfiguration> ReadConfigurationAsync(CancellationToken ct = default)
    {
        var cfg = new MouseConfiguration();

        // 1. Read 0x0880 (24 bytes): polling rate [0..3], LOD+Motion [4..7], DPI X [8..23]
        var block880 = await ReadFlashAsync(RapooPackets.AddrPollingRate, 24, ct).ConfigureAwait(false);
        if (block880 is not null)
        {
            int pollOff = Math.Clamp(Profile.PollingRateOffset, 0, 3);
            cfg.PollingRateHz = RapooPackets.DecodePollingRateHz(block880[pollOff], Profile.IsHsdm || Profile.IsClassic4K);
            cfg.Support8K = Profile.IsHsdm && block880[1] == 1;

            int rawLod = block880[4];
            cfg.LodLevel = Profile.HasFineLod
                ? Math.Clamp(rawLod - 1, 0, 10)
                : Math.Clamp(rawLod - 1, 0, 1);
            cfg.MotionSync = block880[5] != 0;

            int enabledCount = Math.Clamp(block880[22] + 1, 1, MouseConfiguration.MaxDpiStages);
            for (int i = 0; i < MouseConfiguration.MaxDpiStages; i++)
            {
                ushort rawDpi = BinaryPrimitives.ReadUInt16LittleEndian(block880.AsSpan(8 + i * 2, 2));
                int val = Profile.DpiEncoding == DpiEncoding.Div50Uint16 ? rawDpi * 50 : rawDpi;
                int clamped = val == 0
                    ? Math.Clamp(1600, Profile.DpiMin, Profile.DpiMax)
                    : Math.Clamp(val, Profile.DpiMin, Profile.DpiMax);
                cfg.DpiStages[i].X = clamped;
                cfg.DpiStages[i].Y = clamped;
                cfg.DpiStages[i].Enabled = i < enabledCount;
            }
        }

        // 2. Read 0x0898 (8 bytes): [0]=activeDpi, [1]=lightMode, [2]=lightSpeedCode, [3]=brightness-1; [4..5]=powerSaving
        var block898 = await ReadFlashAsync(RapooPackets.AddrActiveDpi, Profile.HasPowerSaving ? 8 : 4, ct).ConfigureAwait(false);
        if (block898 is not null)
        {
            cfg.ActiveDpiIndex = Math.Clamp((int)block898[0], 0, MouseConfiguration.MaxDpiStages - 1);
            if (Profile.HasRgb)
            {
                var light = new LightingConfiguration
                {
                    Mode = Math.Clamp((int)block898[1], 0, Math.Max(0, Profile.RgbModeNames.Count - 1)),
                    Speed = RapooPackets.WireCodeToUiSpeed(block898[2]),
                    Brightness = Math.Clamp(block898[3] + 1, 1, 10)
                };
                await ReadRgbZoneColorsAsync(light, ct).ConfigureAwait(false);
                cfg.Lighting = light;
            }
            if (Profile.HasPowerSaving && block898.Length >= 6)
            {
                cfg.PowerSaving = new PowerSavingConfiguration
                {
                    LowBatteryThresholdPercent = (byte)Math.Clamp((int)block898[4], 5, 100),
                    Mode = (byte)Math.Clamp((int)block898[5], 0, 3)
                };
            }
        }

        // 3. Read OLED mode (0x08A0) if supported
        if (Profile.HasOled)
        {
            var oled = new OledConfiguration(Profile.OledWidth, Profile.OledHeight, 0);
            var block8A0 = await ReadFlashAsync(RapooPackets.AddrOledMode, 4, ct).ConfigureAwait(false);
            if (block8A0 is not null)
                oled.Mode = block8A0[0];
            cfg.Oled = oled;
        }

        // 4. Read 0x08C0 (24 bytes): sys params [0..3], sensor angle+glass [4..7], DPI Y [8..23]
        var block8C0 = await ReadFlashAsync(RapooPackets.AddrSysParams, 24, ct).ConfigureAwait(false);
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
                ushort rawY = BinaryPrimitives.ReadUInt16LittleEndian(block8C0.AsSpan(8 + i * 2, 2));
                int yVal = Profile.DpiEncoding == DpiEncoding.Div50Uint16 ? rawY * 50 : rawY;
                if (yVal >= Profile.DpiMin && yVal <= Profile.DpiMax)
                {
                    cfg.DpiStages[i].Y = yVal;
                    if (yVal != cfg.DpiStages[i].X)
                        anyDiff = true;
                }
            }
            cfg.IndependentDpiXY = anyDiff;
        }

        // 5. Read 0x0600 (60 bytes in 3 chunks: 24 + 24 + 12)
        var keyFlash = new byte[60];
        var k0 = await ReadFlashAsync(RapooPackets.AddrKeyMapBase, 24, ct).ConfigureAwait(false);
        var k1 = await ReadFlashAsync(RapooPackets.AddrKeyMapBase + 24, 24, ct).ConfigureAwait(false);
        var k2 = await ReadFlashAsync(RapooPackets.AddrKeyMapBase + 48, 12, ct).ConfigureAwait(false);
        if (k0 is not null && k1 is not null && k2 is not null)
        {
            k0.AsSpan(0, 24).CopyTo(keyFlash.AsSpan(0, 24));
            k1.AsSpan(0, 24).CopyTo(keyFlash.AsSpan(24, 24));
            k2.AsSpan(0, 12).CopyTo(keyFlash.AsSpan(48, 12));

            var allowedButtons = Profile.SupportedButtons.Count > 0
                ? Profile.SupportedButtons.ToHashSet()
                : null;

            cfg.KeyBindings.Clear();
            foreach (var slot in KeyCodecs.GetSlotsForProfile(Profile))
            {
                if (slot.ButtonId is { } btnId && (allowedButtons is null || allowedButtons.Contains(btnId)))
                {
                    cfg.KeyBindings.Add(KeyCodecs.Decode(btnId, keyFlash.AsSpan(slot.SlotIndex * 4, 4)));
                }
            }
            cfg.KeyBindings = cfg.KeyBindings.OrderBy(k => (int)k.ButtonId).ToList();
        }

        return cfg;
    }

    private async Task ReadRgbZoneColorsAsync(LightingConfiguration light, CancellationToken ct)
    {
        light.ZoneColors.Clear();
        uint[] addrs = [RapooPackets.AddrLightColor0, RapooPackets.AddrLightColor1, RapooPackets.AddrLightColor2];
        int zones = Math.Clamp(Profile.RgbZoneCount, 1, 3);
        for (int i = 0; i < zones; i++)
        {
            var data = await ReadFlashAsync(addrs[i], 4, ct).ConfigureAwait(false);
            if (data is not null)
                light.ZoneColors.Add(new RgbColor(data[0], data[1], data[2]));
            else
                light.ZoneColors.Add(new RgbColor(0, 170, 255));
        }
    }

    public async Task<bool> WriteDpiAsync(IReadOnlyList<DpiStage> stages, int activeIndex, bool independentXY, CancellationToken ct = default)
    {
        var enabled = stages.Where(s => s.Enabled).ToList();
        var disabled = stages.Where(s => !s.Enabled).ToList();
        if (enabled.Count == 0)
            throw new InvalidOperationException("At least one DPI stage must remain enabled.");

        if (!await EnsurePreWriteSelectedAsync(ct).ConfigureAwait(false))
            return false;

        var ordered = enabled.Concat(disabled).Take(MouseConfiguration.MaxDpiStages).ToList();
        byte maxEnabledIdx = (byte)(enabled.Count - 1);
        int clampedActive = Math.Clamp(activeIndex, 0, maxEnabledIdx);

        var xBuf = new byte[16];
        var yBuf = new byte[16];
        for (int i = 0; i < MouseConfiguration.MaxDpiStages; i++)
        {
            int rawX = Math.Clamp(ordered[i].X, Profile.DpiMin, Profile.DpiMax);
            int rawY = Math.Clamp(independentXY ? ordered[i].Y : rawX, Profile.DpiMin, Profile.DpiMax);
            ushort xEncoded = Profile.DpiEncoding == DpiEncoding.Div50Uint16 ? (ushort)(rawX / 50) : (ushort)rawX;
            ushort yEncoded = Profile.DpiEncoding == DpiEncoding.Div50Uint16 ? (ushort)(rawY / 50) : (ushort)rawY;
            BinaryPrimitives.WriteUInt16LittleEndian(xBuf.AsSpan(i * 2, 2), xEncoded);
            BinaryPrimitives.WriteUInt16LittleEndian(yBuf.AsSpan(i * 2, 2), yEncoded);
        }
        xBuf[14] = maxEnabledIdx;
        yBuf[14] = maxEnabledIdx;

        if (!await WriteFlashAsync(RapooPackets.AddrDpiX, xBuf, ct).ConfigureAwait(false))
            return false;
        if (Profile.DpiEncoding == DpiEncoding.RawUint16XY)
        {
            if (!await WriteFlashAsync(RapooPackets.AddrDpiY, yBuf, ct).ConfigureAwait(false))
                return false;
        }

        return await SetActiveDpiIndexAsync(clampedActive, ct).ConfigureAwait(false);
    }

    public async Task<bool> SetActiveDpiIndexAsync(int index, CancellationToken ct = default)
    {
        if (!await EnsurePreWriteSelectedAsync(ct).ConfigureAwait(false))
            return false;
        var cur = await ReadFlashAsync(RapooPackets.AddrActiveDpi, 4, ct).ConfigureAwait(false) ?? new byte[4];
        cur[0] = (byte)Math.Clamp(index, 0, MouseConfiguration.MaxDpiStages - 1);
        return await WriteFlashAsync(RapooPackets.AddrActiveDpi, cur[..4], ct).ConfigureAwait(false);
    }

    public async Task<bool> WritePollingRateAsync(int hz, bool? support8K = null, CancellationToken ct = default)
    {
        if (!await EnsurePreWriteSelectedAsync(ct).ConfigureAwait(false))
            return false;
        var cur = await ReadFlashAsync(RapooPackets.AddrPollingRate, 4, ct).ConfigureAwait(false) ?? new byte[4];
        byte encoded = RapooPackets.EncodePollingRateByte(hz, Profile.IsHsdm);
        cur[Math.Clamp(Profile.PollingRateOffset, 0, 3)] = encoded;
        if (support8K.HasValue && Profile.IsHsdm)
            cur[1] = support8K.Value ? (byte)1 : (byte)0;
        return await WriteFlashAsync(RapooPackets.AddrPollingRate, cur[..4], ct).ConfigureAwait(false);
    }

    public async Task<bool> WriteLodAndMotionSyncAsync(int lodLevel, bool motionSync, CancellationToken ct = default)
    {
        if (!await EnsurePreWriteSelectedAsync(ct).ConfigureAwait(false))
            return false;
        var cur = await ReadFlashAsync(RapooPackets.AddrLodAndMotion, 4, ct).ConfigureAwait(false) ?? new byte[4];
        cur[0] = (byte)(Math.Clamp(lodLevel, 0, Profile.HasFineLod ? 10 : 1) + 1);
        cur[1] = motionSync ? (byte)1 : (byte)0;
        return await WriteFlashAsync(RapooPackets.AddrLodAndMotion, cur[..4], ct).ConfigureAwait(false);
    }

    public async Task<bool> WriteSystemParamsAsync(MouseConfiguration cfg, CancellationToken ct = default)
    {
        if (!await EnsurePreWriteSelectedAsync(ct).ConfigureAwait(false))
            return false;
        var sys = new byte[4];
        sys[0] = (byte)RapooPackets.SnapDebounceMs(cfg.KeyDownDebounceMs);
        sys[1] = (byte)RapooPackets.SnapDebounceMs(cfg.KeyUpDebounceMs);
        sys[2] = (byte)Math.Clamp(cfg.SleepTimeMinutes, 1, 60);

        byte flags = 0;
        if (!cfg.AngleSnapping) flags |= 0x01;
        if (!cfg.RippleControl) flags |= 0x02;
        sys[3] = flags;

        if (!await WriteFlashAsync(RapooPackets.AddrSysParams, sys, ct).ConfigureAwait(false))
            return false;

        var curAngle = await ReadFlashAsync(RapooPackets.AddrSensorAngle, 4, ct).ConfigureAwait(false) ?? new byte[4];
        curAngle[0] = unchecked((byte)(sbyte)Math.Clamp(cfg.SensorAngle, -30, 30));
        curAngle[1] = cfg.GlassMode ? (byte)1 : (byte)0;
        return await WriteFlashAsync(RapooPackets.AddrSensorAngle, curAngle[..4], ct).ConfigureAwait(false);
    }

    public async Task<bool> WriteKeyBindingAsync(KeyBinding binding, bool isLeftFlag = false, CancellationToken ct = default)
    {
        if (!await EnsurePreWriteSelectedAsync(ct).ConfigureAwait(false))
            return false;
        int slotIdx = KeyCodecs.GetSlotIndex(binding.ButtonId, Profile);
        uint addr = RapooPackets.AddrKeyMapBase + (uint)(slotIdx * 4);
        byte[] data = KeyCodecs.Encode(binding, isLeftFlag);
        return await WriteFlashAsync(addr, data, ct).ConfigureAwait(false);
    }

    public async Task<bool> WriteMacroAsync(MacroDefinition macro, int slot, CancellationToken ct = default)
    {
        if (!await EnsurePreWriteSelectedAsync(ct).ConfigureAwait(false))
            return false;
        byte[] compiled = MacroCodec.Compile(macro);
        uint addr = RapooPackets.MacroSlotBaseAddress(slot);
        const int chunkSize = 24;

        for (int off = 0; off < compiled.Length; off += chunkSize)
        {
            int len = Math.Min(chunkSize, compiled.Length - off);
            var chunk = new byte[chunkSize];
            compiled.AsSpan(off, len).CopyTo(chunk);
            if (!await WriteFlashAsync(addr + (uint)off, chunk, ct).ConfigureAwait(false))
                return false;
            await Task.Delay(10, ct).ConfigureAwait(false);
        }
        return true;
    }

    public async Task<bool> WriteLightingAsync(LightingConfiguration lighting, CancellationToken ct = default)
    {
        if (!Profile.HasRgb)
            return true;
        if (!await EnsurePreWriteSelectedAsync(ct).ConfigureAwait(false))
            return false;

        var cur = await ReadFlashAsync(RapooPackets.AddrLightConfig, 4, ct).ConfigureAwait(false) ?? new byte[4];
        cur[1] = (byte)Math.Clamp(lighting.Mode, 0, Math.Max(0, Profile.RgbModeNames.Count - 1));
        cur[2] = RapooPackets.UiSpeedToWireCode(lighting.Speed);
        cur[3] = (byte)(Math.Clamp(lighting.Brightness, 1, 10) - 1);

        if (!await WriteFlashAsync(RapooPackets.AddrLightConfig, cur[..4], ct).ConfigureAwait(false))
            return false;

        uint[] zoneAddrs = [RapooPackets.AddrLightColor0, RapooPackets.AddrLightColor1, RapooPackets.AddrLightColor2];
        int zones = Math.Clamp(Profile.RgbZoneCount, 1, 3);
        for (int i = 0; i < zones && i < lighting.ZoneColors.Count; i++)
        {
            var c = lighting.ZoneColors[i];
            if (!await WriteFlashAsync(zoneAddrs[i], [c.R, c.G, c.B, 0xFF], ct).ConfigureAwait(false))
                return false;
        }
        return true;
    }

    public async Task<bool> WriteOledAsync(OledConfiguration oled, CancellationToken ct = default)
    {
        if (!Profile.HasOled)
            return true;
        if (!await EnsurePreWriteSelectedAsync(ct).ConfigureAwait(false))
            return false;

        if (oled.Pixels.Length >= OledCodec.NordicWidth * OledCodec.NordicHeight)
        {
            byte[] packed = OledCodec.Encode64x48(oled.Pixels);
            foreach (var (addr, chunk) in OledCodec.ChunkForNordicFlash(packed))
            {
                if (!await WriteFlashAsync(addr, chunk, ct).ConfigureAwait(false))
                    return false;
                await Task.Delay(10, ct).ConfigureAwait(false);
            }
        }

        byte[] modeData = [oled.Mode, 0x00, 0x00, 0x00];
        return await WriteFlashAsync(RapooPackets.AddrOledMode, modeData, ct).ConfigureAwait(false);
    }

    public async Task<bool> WritePowerSavingAsync(PowerSavingConfiguration powerSaving, CancellationToken ct = default)
    {
        if (!Profile.HasPowerSaving)
            return true;
        if (!await EnsurePreWriteSelectedAsync(ct).ConfigureAwait(false))
            return false;

        byte[] data =
        [
            (byte)Math.Clamp((int)powerSaving.LowBatteryThresholdPercent, 5, 100),
            (byte)Math.Clamp((int)powerSaving.Mode, 0, 3),
            0x00,
            0x00
        ];
        return await WriteFlashAsync(RapooPackets.AddrPowerSaving, data, ct).ConfigureAwait(false);
    }

    public Task<bool> WriteKeyboardKeyAsync(KeyboardKeyBinding binding, CancellationToken ct = default) =>
        Task.FromResult(false);

    public async Task<bool> ApplyFullConfigurationAsync(MouseConfiguration cfg, CancellationToken ct = default)
    {
        if (!KeyCodecs.HasAtLeastOneLeftClick(cfg.KeyBindings))
            throw new InvalidOperationException("At least one button must remain assigned to Left Click.");

        if (!await WriteDpiAsync(cfg.DpiStages, cfg.ActiveDpiIndex, cfg.IndependentDpiXY, ct).ConfigureAwait(false))
            return false;
        if (!await WritePollingRateAsync(cfg.PollingRateHz, cfg.Support8K, ct).ConfigureAwait(false))
            return false;
        if (!await WriteLodAndMotionSyncAsync(cfg.LodLevel, cfg.MotionSync, ct).ConfigureAwait(false))
            return false;
        if (!await WriteSystemParamsAsync(cfg, ct).ConfigureAwait(false))
            return false;

        foreach (var kb in cfg.KeyBindings)
        {
            if (!await WriteKeyBindingAsync(kb, ct: ct).ConfigureAwait(false))
                return false;
        }

        if (Profile.HasRgb && cfg.Lighting is not null)
        {
            if (!await WriteLightingAsync(cfg.Lighting, ct).ConfigureAwait(false))
                return false;
        }
        if (Profile.HasPowerSaving && cfg.PowerSaving is not null)
        {
            if (!await WritePowerSavingAsync(cfg.PowerSaving, ct).ConfigureAwait(false))
                return false;
        }
        if (Profile.HasOled && cfg.Oled is not null)
        {
            if (!await WriteOledAsync(cfg.Oled, ct).ConfigureAwait(false))
                return false;
        }
        return true;
    }

    public Task<bool> RestoreFactoryDefaultsAsync(CancellationToken ct = default)
    {
        var defaults = new MouseConfiguration
        {
            PollingRateHz = 1000,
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
        if (Profile.HasRgb)
            defaults.Lighting = new LightingConfiguration();
        if (Profile.HasPowerSaving)
            defaults.PowerSaving = new PowerSavingConfiguration();
        return ApplyFullConfigurationAsync(defaults, ct);
    }

    public async Task<bool> RunPairingAsync(IProgress<PairingProgress>? progress = null, CancellationToken ct = default)
    {
        progress?.Report(new PairingProgress("Init", 0.1, false, false, "Entering pairing mode..."));
        var initResp = await SendAndReceiveAsync(RapooPackets.BuildPairingInit(), ct).ConfigureAwait(false);
        if (initResp is null)
        {
            progress?.Report(new PairingProgress("Failed", 1.0, true, false, "Receiver did not acknowledge pairing init."));
            return false;
        }

        uint rfId = BinaryPrimitives.ReadUInt32LittleEndian(RandomNumberGenerator.GetBytes(4));
        progress?.Report(new PairingProgress("Broadcasting", 0.25, false, false, "Turn mouse OFF and back ON, or hold Left + Middle + Right for 3s..."));
        var startResp = await SendAndReceiveAsync(RapooPackets.BuildPairingStart(Profile.IsClassic4K, rfId), ct).ConfigureAwait(false);
        if (startResp is null)
        {
            progress?.Report(new PairingProgress("Failed", 1.0, true, false, "Failed to start pairing broadcast."));
            return false;
        }

        await Task.Delay(100, ct).ConfigureAwait(false);
        const int maxPolls = 150;
        for (int i = 0; i < maxPolls; i++)
        {
            ct.ThrowIfCancellationRequested();
            double frac = 0.25 + 0.75 * ((double)i / maxPolls);
            progress?.Report(new PairingProgress("Waiting", frac, false, false, $"Waiting for mouse handshake ({(maxPolls - i) / 10}s)..."));

            var pollResp = await SendAndReceiveAsync(RapooPackets.BuildPairingPoll(), ct).ConfigureAwait(false);
            if (pollResp is not null && pollResp[1] == 0x00)
            {
                progress?.Report(new PairingProgress("Paired", 1.0, true, true, "Mouse paired successfully!"));
                return true;
            }
            await Task.Delay(100, ct).ConfigureAwait(false);
        }

        progress?.Report(new PairingProgress("Timeout", 1.0, true, false, "Pairing timed out after 15 seconds."));
        return false;
    }

    public async Task<byte[]?> ReadFlashAsync(uint address, int length, CancellationToken ct = default)
    {
        var resp = await SendAndReceiveAsync(RapooPackets.BuildReadFlash(Profile.TargetByte, address, (byte)length), ct).ConfigureAwait(false);
        if (resp is null)
            return null;
        return resp.AsSpan(4, length).ToArray();
    }

    public async Task<bool> WriteFlashAsync(uint address, byte[] data, CancellationToken ct = default)
    {
        var pkt = RapooPackets.BuildWriteFlash(Profile.TargetByte, address, data);
        var resp = await SendAndReceiveAsync(pkt, ct).ConfigureAwait(false);
        return resp is not null;
    }

    private async Task<bool> EnsurePreWriteSelectedAsync(CancellationToken ct)
    {
        if (!Profile.RequiresPreWriteProfileSelect)
            return true;
        var resp = await SendAndReceiveAsync(RapooPackets.BuildPreWriteSelect(Profile.TargetByte), ct).ConfigureAwait(false);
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

    public void Dispose() => _gate.Dispose();

    public ValueTask DisposeAsync()
    {
        _gate.Dispose();
        return ValueTask.CompletedTask;
    }
}

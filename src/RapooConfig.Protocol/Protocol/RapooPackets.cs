using System.Buffers.Binary;

namespace RapooConfig.Protocol.Protocol;

public static class RapooPackets
{
    public const int ReportSize = 32;
    public const byte ReportId = 0xBA;

    public const byte TargetWired = 0xFF;
    public const byte TargetWireless = 0xA5;
    public const byte TargetDongleFw = 0xB0;

    public const byte CmdPreWriteSelect = 0xA1;
    public const byte CmdGetProfileStatus = 0xA2;
    public const byte CmdGetMouseFw = 0xA3;
    public const byte CmdReadFlash = 0xA4;
    public const byte CmdWriteFlash = 0xA5;
    public const byte CmdGetBattery = 0xAA;

    public const byte RespReady = 0x01;
    public const byte RespBusy = 0x02;

    // Flash Addresses
    public const uint AddrKeyMapBase = 0x0600;     // up to 60 bytes (15 * 4)
    public const uint AddrPollingRate = 0x0880;    // 4 bytes
    public const uint AddrLodAndMotion = 0x0884;   // 4 bytes
    public const uint AddrDpiX = 0x0888;           // 16 bytes
    public const uint AddrActiveDpi = 0x0898;      // 4 bytes ([0]=activeDpi, [1]=lightMode, [2]=lightSpeedCode, [3]=brightness-1)
    public const uint AddrLightConfig = 0x0898;    // alias of 0x0898 (4 bytes)
    public const uint AddrPowerSaving = 0x089C;    // 4 bytes ([0]=lowBatteryThreshold, [1]=mode)
    public const uint AddrOledMode = 0x08A0;       // 4 bytes ([0]=oledMode)
    public const uint AddrLightColor0 = 0x08B8;    // 4 bytes ([R, G, B, 0xFF])
    public const uint AddrLightColor1 = 0x08B9;    // 4 bytes ([R, G, B, 0xFF])
    public const uint AddrSysParams = 0x08C0;      // 4 bytes (down, up, sleep, flags)
    public const uint AddrSensorAngle = 0x08C4;    // 4 bytes (angle, glass)
    public const uint AddrDpiY = 0x08C8;           // 16 bytes
    public const uint AddrLightColor2 = 0x08CA;    // 4 bytes ([R, G, B, 0xFF])
    public const uint AddrOledBitmap = 0x022000;   // 384 bytes (139264, 16 * 24-byte chunks)

    public static readonly int[] DebounceOptionsMs = [1, 2, 4, 8, 16, 24, 32];
    private static readonly byte[] LightSpeedWireCodes = [10, 8, 6, 4, 2];

    public static byte UiSpeedToWireCode(int uiSpeed) =>
        LightSpeedWireCodes[Math.Clamp(uiSpeed, 0, LightSpeedWireCodes.Length - 1)];

    public static int WireCodeToUiSpeed(byte wireCode)
    {
        for (int i = 0; i < LightSpeedWireCodes.Length; i++)
        {
            if (LightSpeedWireCodes[i] == wireCode)
                return i;
        }
        int best = 2;
        int bestDiff = int.MaxValue;
        for (int i = 0; i < LightSpeedWireCodes.Length; i++)
        {
            int diff = Math.Abs(LightSpeedWireCodes[i] - wireCode);
            if (diff < bestDiff)
            {
                bestDiff = diff;
                best = i;
            }
        }
        return best;
    }

    public static byte[] BuildCommand(byte target, byte cmd, byte length = 0, uint address = 0, ReadOnlySpan<byte> payload = default)
    {
        var pkt = new byte[ReportSize];
        pkt[0] = ReportId;
        pkt[1] = target;
        pkt[2] = cmd;
        pkt[3] = length;
        BinaryPrimitives.WriteUInt32LittleEndian(pkt.AsSpan(4, 4), address);
        if (!payload.IsEmpty)
        {
            payload[..Math.Min(payload.Length, ReportSize - 8)].CopyTo(pkt.AsSpan(8));
        }
        return pkt;
    }

    public static byte[] BuildPreWriteSelect(byte target, byte profileIndex = 0) =>
        BuildCommand(target, CmdPreWriteSelect, profileIndex);

    public static byte[] BuildGetBattery(byte target) => BuildCommand(target, CmdGetBattery);

    public static byte[] BuildGetMouseFw(byte target) => BuildCommand(target, CmdGetMouseFw);

    public static byte[] BuildGetDongleFw()
    {
        var pkt = new byte[ReportSize];
        pkt[0] = ReportId;
        pkt[1] = TargetDongleFw;
        return pkt;
    }

    public static byte[] BuildReadFlash(byte target, uint address, byte length) =>
        BuildCommand(target, CmdReadFlash, length, address);

    public static byte[] BuildWriteFlash(byte target, uint address, ReadOnlySpan<byte> data) =>
        BuildCommand(target, CmdWriteFlash, (byte)data.Length, address, data);

    public static byte[] BuildPairingInit()
    {
        var pkt = new byte[ReportSize];
        pkt[0] = ReportId;
        pkt[1] = 0xA0;
        pkt[2] = 0x81;
        return pkt;
    }

    public static byte[] BuildPairingStart(bool is4K, uint rfId)
    {
        var pkt = new byte[ReportSize];
        pkt[0] = ReportId;
        pkt[1] = 0xA1;
        pkt[2] = 0x8F;
        pkt[3] = is4K ? (byte)0x80 : (byte)0x00;
        BinaryPrimitives.WriteUInt32LittleEndian(pkt.AsSpan(4, 4), rfId);
        return pkt;
    }

    public static byte[] BuildPairingPoll()
    {
        var pkt = new byte[ReportSize];
        pkt[0] = ReportId;
        pkt[1] = 0xA7;
        return pkt;
    }

    public static int DecodeMouseFirmwareVersion(byte raw)
    {
        int v = raw;
        if (v is >= 125 and < 200)
            v += 97;
        return v;
    }

    public static int DecodeDongleFirmwareVersion(byte raw)
    {
        int v = raw;
        if (v is >= 112 and < 200)
            v += 101;
        return v;
    }

    public static int DecodePollingRateHz(byte rawByte, bool is4KOrHsdm8K = true) => rawByte switch
    {
        0x08 => 125,
        0x04 => 250,
        0x02 => 500,
        0x01 => 1000,
        0x88 => 1000,
        0x84 => 2000,
        0x82 => 4000,
        0x81 => is4KOrHsdm8K ? 8000 : 1000,
        _ => 1000
    };

    public static byte EncodePollingRateByte(int hz, bool isHsdm) => hz switch
    {
        125 => 0x08,
        250 => 0x04,
        500 => 0x02,
        1000 => isHsdm ? (byte)0x01 : (byte)0x01,
        2000 => 0x84,
        4000 => 0x82,
        8000 => 0x81,
        _ => 0x01
    };

    public static int SnapDebounceMs(int value)
    {
        if (DebounceOptionsMs.Contains(value))
            return value;
        return DebounceOptionsMs.MinBy(opt => Math.Abs(opt - value));
    }

    /// <summary>
    /// Decodes a 0xAA battery response per FDevice::getBatteryValue (sub_1177060):
    /// rx[0] == 0x01 (ready), rx[1] == 1 (discharging) | 2 (charging) | 0 (offline/invalid), rx[2] == percent (0..100).
    /// </summary>
    public static bool TryDecodeBatteryResponse(ReadOnlySpan<byte> rx, out int batteryPercent, out bool isCharging)
    {
        if (rx.Length >= 3 && rx[0] == RespReady && rx[1] != 0)
        {
            isCharging = rx[1] == 2;
            batteryPercent = Math.Clamp((int)rx[2], 0, 100);
            return true;
        }

        batteryPercent = -1;
        isCharging = false;
        return false;
    }

    public static uint MacroSlotBaseAddress(int slot)
    {
        if (slot is < 0 or >= 11)
            throw new ArgumentOutOfRangeException(nameof(slot), "Macro slot must be between 0 and 10.");
        return (uint)((slot + 1) * 0x1000);
    }
}

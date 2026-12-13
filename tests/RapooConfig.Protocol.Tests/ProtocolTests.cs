using Xunit;
using RapooConfig.Protocol.Hid;
using RapooConfig.Protocol.Models;
using RapooConfig.Protocol.Protocol;

namespace RapooConfig.Protocol.Tests;

public sealed class ProtocolTests
{
    [Fact]
    public void FirmwareAndBatteryDecoding_MatchesObservedLiveDevice()
    {
        Assert.Equal(222, RapooPackets.DecodeMouseFirmwareVersion(0x7D));
        Assert.Equal(213, RapooPackets.DecodeDongleFirmwareVersion(0x70));
        Assert.Equal(50, RapooPackets.DecodeMouseFirmwareVersion(50));

        // 0xAA battery response: [0x01, status(0=offline,1=discharging,2=charging), percent]
        Assert.True(RapooPackets.TryDecodeBatteryResponse([0x01, 0x01, 0x4B], out int pct, out bool charging));
        Assert.Equal(75, pct);
        Assert.False(charging);

        Assert.True(RapooPackets.TryDecodeBatteryResponse([0x01, 0x02, 0x64], out pct, out charging));
        Assert.Equal(100, pct);
        Assert.True(charging);

        Assert.True(RapooPackets.TryDecodeBatteryResponse([0x01, 0x02, 0xFF], out pct, out charging));
        Assert.Equal(100, pct);
        Assert.True(charging);

        Assert.False(RapooPackets.TryDecodeBatteryResponse([0x01, 0x00, 0x4B], out pct, out charging));
        Assert.Equal(-1, pct);
        Assert.False(charging);
    }

    [Fact]
    public void PollingRateCodec_RoundTripsAllRates()
    {
        int[] rates = [125, 250, 500, 1000, 2000, 4000, 8000];
        foreach (int hz in rates)
        {
            byte b = RapooPackets.EncodePollingRateByte(hz, isHsdm: true);
            int decoded = RapooPackets.DecodePollingRateHz(b, is4KOrHsdm8K: true);
            Assert.Equal(hz, decoded);
        }
    }

    [Fact]
    public void KeyCodec_EncodesAndDecodesAllFunctionTypes()
    {
        var cases = new[]
        {
            new KeyBinding { ButtonId = MouseButtonId.Left, Function = KeyFunctionType.LeftClick },
            new KeyBinding { ButtonId = MouseButtonId.Right, Function = KeyFunctionType.RightClick },
            new KeyBinding { ButtonId = MouseButtonId.Middle, Function = KeyFunctionType.MiddleClick },
            new KeyBinding { ButtonId = MouseButtonId.Forward, Function = KeyFunctionType.Sniper },
            new KeyBinding { ButtonId = MouseButtonId.Back, Function = KeyFunctionType.Fire },
            new KeyBinding { ButtonId = MouseButtonId.DpiPlus, Function = KeyFunctionType.DpiPlus },
            new KeyBinding { ButtonId = MouseButtonId.DpiMinus, Function = KeyFunctionType.DpiMinus },
            new KeyBinding { ButtonId = MouseButtonId.Diy, Function = KeyFunctionType.ReceiverPollingSwitch },
            new KeyBinding { ButtonId = MouseButtonId.Diy, Function = KeyFunctionType.DpiCycle },
            new KeyBinding { ButtonId = MouseButtonId.Diy, Function = KeyFunctionType.MacroSwitch },
            new KeyBinding { ButtonId = MouseButtonId.Diy, Function = KeyFunctionType.Macro, MacroSlot = 4 },
            new KeyBinding { ButtonId = MouseButtonId.Diy, Function = KeyFunctionType.KeyboardKey, Modifiers = KeyModifiers.LeftCtrl | KeyModifiers.LeftShift, HidKeyCode = 0x1E },
            new KeyBinding { ButtonId = MouseButtonId.Diy, Function = KeyFunctionType.MediaPlayPause },
            new KeyBinding { ButtonId = MouseButtonId.Diy, Function = KeyFunctionType.MediaVolumeUp },
            new KeyBinding { ButtonId = MouseButtonId.Diy, Function = KeyFunctionType.MediaCalculator },
            new KeyBinding { ButtonId = MouseButtonId.ScrollUp, Function = KeyFunctionType.ScrollUp },
            new KeyBinding { ButtonId = MouseButtonId.ScrollDown, Function = KeyFunctionType.ScrollDown },
        };

        foreach (var expected in cases)
        {
            byte[] encoded = KeyCodecs.Encode(expected);
            Assert.Equal(4, encoded.Length);
            var decoded = KeyCodecs.Decode(expected.ButtonId, encoded);
            Assert.Equal(expected.Function, decoded.Function);
            Assert.Equal(expected.Modifiers, decoded.Modifiers);
            Assert.Equal(expected.HidKeyCode, decoded.HidKeyCode);
            Assert.Equal(expected.MacroSlot, decoded.MacroSlot);
        }
    }

    [Fact]
    public void MacroCodec_CompilesKeyMouseDelayAndMove()
    {
        var macro = new MacroDefinition
        {
            Name = "TestBurst",
            RepeatMode = MacroRepeatMode.RepeatCount,
            RepeatCount = 3,
            Events =
            [
                new MacroEvent { Kind = MacroEventKind.KeyDown, Code = 0x04 }, // A down
                new MacroEvent { Kind = MacroEventKind.Delay, DelayMs = 25 },
                new MacroEvent { Kind = MacroEventKind.KeyUp, Code = 0x04 },   // A up
                new MacroEvent { Kind = MacroEventKind.Delay, DelayMs = 10 },
                new MacroEvent { Kind = MacroEventKind.MouseDown, Code = (ushort)MacroMouseButton.Left },
                new MacroEvent { Kind = MacroEventKind.MouseUp, Code = (ushort)MacroMouseButton.Left },
                new MacroEvent { Kind = MacroEventKind.MouseMove, DeltaX = 120, DeltaY = -45 },
            ]
        };

        byte[] bin = MacroCodec.Compile(macro);
        Assert.InRange(bin.Length, 10, MacroDefinition.MaxBinaryBytes);
        Assert.Equal((ushort)bin.Length, BitConverter.ToUInt16(bin, 0));
        Assert.Equal((ushort)3, BitConverter.ToUInt16(bin, 2));
    }

    [Fact]
    public async Task Client_ParsesLiveCapturedFlashSnapshotAccurately()
    {
        var fake = new FakeHidConnection();
        using var client = new RapooDeviceClient(fake, DeviceCatalog.KnownDevices[0x1205]);

        var telemetry = await client.ReadTelemetryAsync();
        Assert.Equal(75, telemetry.BatteryPercent);
        Assert.False(telemetry.IsCharging);
        Assert.Equal(222, telemetry.MouseFirmwareVersion);
        Assert.Equal(213, telemetry.DongleFirmwareVersion);

        var cfg = await client.ReadConfigurationAsync();
        Assert.Equal(4000, cfg.PollingRateHz);
        Assert.False(cfg.Support8K);
        Assert.Equal(1, cfg.LodLevel); // 0x02 - 1
        Assert.True(cfg.MotionSync);
        Assert.Equal(2, cfg.ActiveDpiIndex);
        Assert.Equal(400, cfg.DpiStages[0].X);
        Assert.Equal(800, cfg.DpiStages[1].X);
        Assert.Equal(1200, cfg.DpiStages[2].X);
        Assert.Equal(1600, cfg.DpiStages[3].X);
        Assert.Equal(3200, cfg.DpiStages[4].X);
        Assert.Equal(6400, cfg.DpiStages[5].X);
        Assert.Equal(26000, cfg.DpiStages[6].X);
        Assert.All(cfg.DpiStages, s => Assert.True(s.Enabled));

        Assert.Equal(2, cfg.KeyDownDebounceMs);
        Assert.Equal(2, cfg.KeyUpDebounceMs);
        Assert.Equal(10, cfg.SleepTimeMinutes);
        Assert.False(cfg.AngleSnapping); // 0x03 bit0 == 1 => OFF
        Assert.False(cfg.RippleControl); // 0x03 bit1 == 1 => OFF
        Assert.Equal(0, cfg.SensorAngle);
        Assert.False(cfg.GlassMode);

        // Canonical UI ordering: Left, Right, Middle, DpiPlus, DpiMinus, Forward, Back, ScrollUp, ScrollDown, Diy
        Assert.Equal([MouseButtonId.Left, MouseButtonId.Right, MouseButtonId.Middle],
            cfg.KeyBindings.Take(3).Select(k => k.ButtonId).ToArray());

        // Live snapshot had Forward (key=7) => Sniper (09 00 01 00), Back (key=8) => Fire (03 00 01 01), DIY (key=13) => Receiver Switch (0A 00 00 00)
        Assert.Equal(KeyFunctionType.LeftClick, cfg.KeyBindings.First(k => k.ButtonId == MouseButtonId.Left).Function);
        Assert.Equal(KeyFunctionType.Sniper, cfg.KeyBindings.First(k => k.ButtonId == MouseButtonId.Forward).Function);
        Assert.Equal(KeyFunctionType.Fire, cfg.KeyBindings.First(k => k.ButtonId == MouseButtonId.Back).Function);
        Assert.Equal(KeyFunctionType.ReceiverPollingSwitch, cfg.KeyBindings.First(k => k.ButtonId == MouseButtonId.Diy).Function);
    }

    [Fact]
    public void LinuxReportDescriptorMatcher_DetectsReportIdBa()
    {
        byte[] valid = [0x06, 0x00, 0xFF, 0x09, 0x0E, 0xA1, 0x01, 0x85, 0xBA, 0x75, 0x08, 0x95, 0x1F];
        byte[] mouseOnly = [0x05, 0x01, 0x09, 0x02, 0xA1, 0x01, 0x81, 0x02, 0xC0];
        Assert.True(LinuxHidrawTransport.ContainsReportIdBa(valid));
        Assert.False(LinuxHidrawTransport.ContainsReportIdBa(mouseOnly));
    }

    private sealed class FakeHidConnection : IHidDeviceConnection
    {
        private byte[] _lastTx = new byte[32];

        // Exact captured flash bytes from 24AE:1205
        private readonly Dictionary<uint, byte[]> _flash = new()
        {
            [0x0880] = [0x82, 0x00, 0x81, 0xFF, 0x02, 0x01, 0x00, 0x00, 0x90, 0x01, 0x20, 0x03, 0xB0, 0x04, 0x40, 0x06, 0x80, 0x0C, 0x00, 0x19, 0x90, 0x65, 0x06, 0x00],
            [0x0898] = [0x02, 0x00, 0x00, 0x00],
            [0x08C0] = [0x02, 0x02, 0x0A, 0x03, 0x00, 0x00, 0x01, 0x00, 0x90, 0x01, 0x20, 0x03, 0xB0, 0x04, 0x40, 0x06, 0x80, 0x0C, 0x00, 0x19, 0x90, 0x65, 0x06, 0x00],
            [0x0600] = [0x03, 0x00, 0x01, 0x00, 0x03, 0x00, 0x04, 0x00, 0x03, 0x00, 0x02, 0x00, 0x08, 0x00, 0x05, 0x00, 0x08, 0x00, 0x06, 0x00, 0x09, 0x00, 0x01, 0x00],
            [0x0618] = [0x03, 0x00, 0x01, 0x01, 0x07, 0x00, 0x08, 0x00, 0x07, 0x00, 0x08, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF],
            [0x0630] = [0xFF, 0xFF, 0xFF, 0xFF, 0x0A, 0x00, 0x00, 0x00, 0x03, 0x00, 0x01, 0x01],
        };

        public HidDeviceDescriptor Descriptor { get; } = new("/dev/hidraw3", 0x24AE, 0x1205, "Rapoo Gaming Device", "20231211", "input1", true, true);
        public bool IsOpen => true;

        public void SendOutputReport(ReadOnlySpan<byte> report) => _lastTx = report.ToArray();

        public int GetInputReport(Span<byte> buffer)
        {
            buffer.Clear();
            buffer[0] = RapooPackets.RespReady;
            byte target = _lastTx[1];
            byte cmd = _lastTx[2];
            byte len = _lastTx[3];
            uint addr = BitConverter.ToUInt32(_lastTx, 4);

            if (target == RapooPackets.TargetDongleFw)
            {
                buffer[1] = 0x70;
            }
            else if (cmd == RapooPackets.CmdGetMouseFw)
            {
                buffer[1] = 0x7D;
            }
            else if (cmd == RapooPackets.CmdGetProfileStatus)
            {
                buffer[1] = 0x51;
            }
            else if (cmd == RapooPackets.CmdGetBattery)
            {
                buffer[1] = 0x01; // not charging
                buffer[2] = 0x4B; // 75%
            }
            else if (cmd == RapooPackets.CmdReadFlash && _flash.TryGetValue(addr, out var data))
            {
                data.AsSpan(0, Math.Min(len, data.Length)).CopyTo(buffer[4..]);
            }

            return buffer.Length;
        }

        public void WriteReport(ReadOnlySpan<byte> report) => _lastTx = report.ToArray();
        public int ReadReport(Span<byte> buffer, int timeoutMs = 1000) => 0;
        public void SetFeatureReport(ReadOnlySpan<byte> report) => _lastTx = report.ToArray();
        public int GetFeatureReport(Span<byte> buffer) => 0;

        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

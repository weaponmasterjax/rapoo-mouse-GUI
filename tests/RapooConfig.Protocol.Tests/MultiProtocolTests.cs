using System.Buffers.Binary;
using Xunit;
using RapooConfig.Protocol.Hid;
using RapooConfig.Protocol.Models;
using RapooConfig.Protocol.Protocol;

namespace RapooConfig.Protocol.Tests;

public sealed class MultiProtocolTests
{
    [Fact]
    public async Task NordicClassic_WritesDiv50DpiPreSelectLightAndPowerSaving()
    {
        var mock = new RecordingHidConnection(0x4192);
        var profile = DeviceCatalog.KnownDevices[0x4192]; // VT950PRO (Wired, Classic Nordic, RGB + OLED)
        using var driver = new NordicBaDriver(mock, profile);

        var stages = MouseConfiguration.CreateDefaultDpiStages();
        stages[0].X = 400;
        stages[6].X = 16000;
        Assert.True(await driver.WriteDpiAsync(stages, 2, false));

        // Expect 0xA1 pre-write select packet followed by 0xA5 write to 0x0888 with DPI / 50
        Assert.Contains(mock.OutputReports, p => p[0] == 0xBA && p[1] == 0xFF && p[2] == 0xA1 && p[3] == 0x00);
        var dpiWrite = mock.OutputReports.First(p => p[0] == 0xBA && p[2] == 0xA5 && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(4, 4)) == RapooPackets.AddrDpiX);
        Assert.Equal(8, BinaryPrimitives.ReadUInt16LittleEndian(dpiWrite.AsSpan(8, 2)));    // 400 / 50
        Assert.Equal(320, BinaryPrimitives.ReadUInt16LittleEndian(dpiWrite.AsSpan(20, 2))); // 16000 / 50

        // Speed code inversion: 0..4 <-> 10,8,6,4,2
        Assert.Equal(10, RapooPackets.UiSpeedToWireCode(0));
        Assert.Equal(2, RapooPackets.UiSpeedToWireCode(4));
        Assert.Equal(0, RapooPackets.WireCodeToUiSpeed(10));
        Assert.Equal(4, RapooPackets.WireCodeToUiSpeed(2));

        // RGB write: 0x0898 mode/speed/brightness + 0x08B8 RGB color
        mock.OutputReports.Clear();
        Assert.True(await driver.WriteLightingAsync(new LightingConfiguration
        {
            Mode = 3,
            Speed = 1,
            Brightness = 7,
            ZoneColors = [new RgbColor(12, 34, 56)]
        }));

        var lightCfg = mock.OutputReports.First(p => p[2] == 0xA5 && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(4, 4)) == RapooPackets.AddrLightConfig);
        Assert.Equal(3, lightCfg[9]);  // mode
        Assert.Equal(8, lightCfg[10]); // speed 1 -> 8
        Assert.Equal(6, lightCfg[11]); // brightness 7 -> 6

        var color0 = mock.OutputReports.First(p => p[2] == 0xA5 && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(4, 4)) == RapooPackets.AddrLightColor0);
        Assert.Equal([12, 34, 56, 0xFF], color0[8..12]);

        // PowerSaving packet at 0x089C
        mock.OutputReports.Clear();
        var psProfile = DeviceCatalog.KnownDevices[0x1607]; // VT950PRO 4K (HasPowerSaving = true)
        using var psDriver = new NordicBaDriver(mock, psProfile);
        Assert.True(await psDriver.WritePowerSavingAsync(new PowerSavingConfiguration { LowBatteryThresholdPercent = 25, Mode = 2 }));
        var psPkt = mock.OutputReports.First(p => p[2] == 0xA5 && BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(4, 4)) == RapooPackets.AddrPowerSaving);
        Assert.Equal(25, psPkt[8]);
        Assert.Equal(2, psPkt[9]);
    }

    [Fact]
    public void OledCodec_RoundTrips64x48And128x32AndRendersText()
    {
        var textPixels = OledCodec.RenderText("RAPOO", 64, 48, 1);
        Assert.Equal(64 * 48, textPixels.Length);
        Assert.Contains((byte)1, textPixels);

        byte[] packed384 = OledCodec.Encode64x48(textPixels);
        Assert.Equal(384, packed384.Length);
        byte[] decoded = OledCodec.Decode64x48(packed384);
        Assert.Equal(textPixels, decoded);

        var chunks = OledCodec.ChunkForNordicFlash(packed384);
        Assert.Equal(16, chunks.Count);
        Assert.Equal(0x022000u, chunks[0].Address);
        Assert.Equal(24, chunks[0].Data.Length);
        Assert.Equal(0x022000u + 15 * 24, chunks[15].Address);

        var vt900sPixels = OledCodec.RenderText("VT900S", 128, 32, 1);
        byte[] packed512 = OledCodec.Encode128x32(vt900sPixels);
        Assert.Equal(512, packed512.Length);
        Assert.Equal(vt900sPixels, OledCodec.Decode128x32(packed512));

        byte[] report = OledCodec.BuildVt900sImageReport(packed512);
        Assert.Equal(0x407, report.Length);
        Assert.Equal([0x05, 0x80, 0x00, 0x04, 0x00, 0x00, 0x00], report[..7]);
    }

    [Fact]
    public async Task WeiSheng_Encodes2x64BytePagesDpiRgbAndButtons()
    {
        var readReq = WeiShengDriver.BuildReadRequest();
        Assert.Equal(64, readReq.Length);
        Assert.Equal([0x04, 0xA0, 0x01, 0x01], readReq[..4]);

        Assert.Equal(0, WeiShengCodecs.EncodeDpiCode(200, null));
        Assert.Equal(6, WeiShengCodecs.EncodeDpiCode(800, null));
        Assert.Equal(60, WeiShengCodecs.EncodeDpiCode(6200, null));
        Assert.Equal(6200, WeiShengCodecs.DecodeDpiCode(60, null));

        var vt30Low = DeviceCatalog.KnownDevices[0x417A];
        byte code = WeiShengCodecs.EncodeDpiCode(12400, vt30Low.OptionalDpiValues);
        Assert.Equal(91, code);
        Assert.Equal(12400, WeiShengCodecs.DecodeDpiCode(code, vt30Low.OptionalDpiValues));

        // 5-byte button codecs (sub_1139E40)
        byte[] kbdRec = WeiShengCodecs.Encode(new KeyBinding
        {
            ButtonId = MouseButtonId.ForwardAlt,
            Function = KeyFunctionType.KeyboardKey,
            Modifiers = KeyModifiers.LeftCtrl,
            HidKeyCode = 0x06
        });
        Assert.Equal([0xFC, 0x01, 0x06, 0x00, 0x00], kbdRec);
        var decodedBtn = WeiShengCodecs.Decode(MouseButtonId.ForwardAlt, kbdRec);
        Assert.Equal(KeyFunctionType.KeyboardKey, decodedBtn.Function);
        Assert.Equal(KeyModifiers.LeftCtrl, decodedBtn.Modifiers);
        Assert.Equal(0x06, decodedBtn.HidKeyCode);

        var mock = new RecordingHidConnection(0x4186);
        using var driver = new WeiShengDriver(mock, DeviceCatalog.KnownDevices[0x4186]);
        Assert.True(await driver.WriteLightingAsync(new LightingConfiguration
        {
            Mode = 2,
            ZoneColors = [new RgbColor(11, 22, 33)]
        }));

        Assert.Equal(2, mock.WrittenReports.Count);
        Assert.Equal(0x04, mock.WrittenReports[0][0]);
        Assert.Equal(0x02, mock.WrittenReports[0][3]);
        Assert.Equal(2, mock.WrittenReports[0][37]);
        Assert.Equal(0, mock.WrittenReports[0][41]); // Mode 2 sets flag=0
        Assert.Equal([11, 22, 33], mock.WrittenReports[0][42..45]);
    }

    [Fact]
    public void Vt900s_ComputesExactWeightedChecksumAndProfileHeader()
    {
        byte[] sample = new byte[476];
        sample[242] = 10; // even -> 3 * 10 = 30
        sample[243] = 5;  // odd  -> 1 * 5 = 5
        ushort crc = Vt900sDriver.ComputeWeightedChecksum(sample, 242, 476);
        Assert.Equal(35, crc);

        byte[] report = Vt900sDriver.BuildProfileWriteReport(sample);
        Assert.Equal(512, report.Length);
        Assert.Equal([0x03, 0x00, 0x00, 0x02, 0x00], report[..5]);
        Assert.Equal(crc, BinaryPrimitives.ReadUInt16LittleEndian(report.AsSpan(7 + 479, 2)));
    }

    [Fact]
    public async Task V700AndV500Pro_BuildExact64ByteKeyboardPackets()
    {
        // V700: [0x04, 0xA5, 0x01, 0x81, 0xA0, 0x00, 0x00, mode+1]
        var modePkt = V700KeyboardDriver.BuildWriteModePacket(0);
        Assert.Equal(64, modePkt.Length);
        Assert.Equal([0x04, 0xA5, 0x01, 0x81, 0xA0, 0x00, 0x00, 0x01], modePkt[..8]);

        var rgbPkt = V700KeyboardDriver.BuildWriteRgbPacket(new RgbColor(200, 100, 50));
        Assert.Equal([0x04, 0xA5, 0x03, 0x86, 0xA0, 0x00, 0x00, 200, 100, 50], rgbPkt[..10]);

        // V500PRO: Unlock (0xB1) -> Write chunks (0xB6) -> Commit (0xB2)
        var mock = new RecordingHidConnection(0x407B);
        using var v500 = new V500ProKeyboardDriver(mock, DeviceCatalog.KnownDevices[0x407B]);
        Assert.True(await v500.WriteLightingAsync(new LightingConfiguration
        {
            Mode = 4,
            Speed = 3,
            Brightness = 9,
            ZoneColors = [new RgbColor(255, 80, 10)]
        }));

        Assert.Equal(4, mock.FeatureReports.Count);
        Assert.Equal(0xB1, mock.FeatureReports[0][3]); // Unlock
        Assert.Equal(0xB6, mock.FeatureReports[1][3]); // Write chunk 0
        Assert.Equal(24, mock.FeatureReports[1][6]);   // len 24
        Assert.Equal(5, mock.FeatureReports[1][9]);    // block[1] = mode + 1 = 5
        Assert.Equal(0xB6, mock.FeatureReports[2][3]); // Write chunk 1
        Assert.Equal(6, mock.FeatureReports[2][6]);    // len 6
        Assert.Equal(0xB2, mock.FeatureReports[3][3]); // Commit
    }

    private sealed class RecordingHidConnection : IHidDeviceConnection
    {
        private byte[] _lastTx = new byte[64];
        public List<byte[]> OutputReports { get; } = [];
        public List<byte[]> WrittenReports { get; } = [];
        public List<byte[]> FeatureReports { get; } = [];

        public HidDeviceDescriptor Descriptor { get; }
        public bool IsOpen => true;

        public RecordingHidConnection(ushort pid)
        {
            Descriptor = new HidDeviceDescriptor("/dev/hidraw99", 0x24AE, pid, "Mock", "", "0", true, true);
        }

        public void SendOutputReport(ReadOnlySpan<byte> report)
        {
            var copy = report.ToArray();
            _lastTx = copy;
            OutputReports.Add(copy);
        }

        public int GetInputReport(Span<byte> buffer)
        {
            buffer.Clear();
            buffer[0] = RapooPackets.RespReady;
            return buffer.Length;
        }

        public void WriteReport(ReadOnlySpan<byte> report) => WrittenReports.Add(report.ToArray());

        public int ReadReport(Span<byte> buffer, int timeoutMs = 1000)
        {
            buffer.Clear();
            buffer[0] = 0x04;
            return buffer.Length;
        }

        public void SetFeatureReport(ReadOnlySpan<byte> report) => FeatureReports.Add(report.ToArray());

        public int GetFeatureReport(Span<byte> buffer)
        {
            buffer.Clear();
            buffer[0] = 0x01;
            return buffer.Length;
        }

        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

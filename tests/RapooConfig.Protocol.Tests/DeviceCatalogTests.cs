using Xunit;
using RapooConfig.Protocol.Models;
using RapooConfig.Protocol.Protocol;

namespace RapooConfig.Protocol.Tests;

public sealed class DeviceCatalogTests
{
    [Fact]
    public void Catalog_ContainsAll131LegacyPidsWithoutDuplicates()
    {
        var all = DeviceCatalog.GetAll();
        Assert.Equal(131, DeviceCatalog.KnownDevices.Count);
        Assert.Equal(131, all.Count);
        Assert.Equal(131, all.Select(d => d.Pid).Distinct().Count());
    }

    [Fact]
    public void Catalog_CoversAllSixProtocolFamilies()
    {
        var families = DeviceCatalog.GetAll().Select(d => d.Protocol).Distinct().ToHashSet();
        foreach (ProtocolFamily pf in Enum.GetValues<ProtocolFamily>())
        {
            Assert.Contains(pf, families);
        }
    }

    [Fact]
    public void Catalog_VerifiedRepresentativeModelsHaveExpectedCapabilities()
    {
        var vt9ProHsdm = DeviceCatalog.FindByPid(0x1205);
        Assert.NotNull(vt9ProHsdm);
        Assert.Equal(ProtocolFamily.NordicBaHsdm, vt9ProHsdm.Protocol);
        Assert.True(vt9ProHsdm.IsWireless);
        Assert.Equal(8000, vt9ProHsdm.MaxPollingRateHz);

        var vt9ProClassic = DeviceCatalog.FindByPid(0x418A);
        Assert.NotNull(vt9ProClassic);
        Assert.Equal(ProtocolFamily.NordicBaClassic, vt9ProClassic.Protocol);
        Assert.Equal(DpiEncoding.Div50Uint16, vt9ProClassic.DpiEncoding);
        Assert.True(vt9ProClassic.RequiresPreWriteProfileSelect);

        var vt9Pro4kWired = DeviceCatalog.FindByPid(0x4411);
        Assert.NotNull(vt9Pro4kWired);
        Assert.Equal(ProtocolFamily.NordicBaHsdm, vt9Pro4kWired.Protocol);
        Assert.False(vt9Pro4kWired.IsWireless);

        var vt3ProMax = DeviceCatalog.FindByPid(0x1244);
        Assert.NotNull(vt3ProMax);
        Assert.Equal(10, vt3ProMax.DpiMin);
        Assert.Equal(45000, vt3ProMax.DpiMax);
        Assert.Equal(10, vt3ProMax.DpiStep);
        Assert.Equal(10050, vt3ProMax.DpiSecondaryMin);

        var vt950Pro = DeviceCatalog.FindByPid(0x4192);
        Assert.NotNull(vt950Pro);
        Assert.True(vt950Pro.HasRgb);
        Assert.True(vt950Pro.HasOled);
        Assert.Equal(64, vt950Pro.OledWidth);
        Assert.Equal(48, vt950Pro.OledHeight);

        var v28s = DeviceCatalog.FindByPid(0x4186);
        Assert.NotNull(v28s);
        Assert.Equal(ProtocolFamily.WeiSheng, v28s.Protocol);
        Assert.True(v28s.HasRgb);
        Assert.Equal(6200, v28s.DpiMax);

        var vt900s = DeviceCatalog.FindByPid(0x4122);
        Assert.NotNull(vt900s);
        Assert.Equal(ProtocolFamily.Vt900s, vt900s.Protocol);
        Assert.True(vt900s.HasOled);
        Assert.Equal(128, vt900s.OledWidth);
        Assert.Equal(32, vt900s.OledHeight);

        var v700Diy = DeviceCatalog.FindByPid(0x405A);
        Assert.NotNull(v700Diy);
        Assert.Equal(DeviceKind.Keyboard, v700Diy.DeviceKind);
        Assert.Equal(ProtocolFamily.V700Keyboard, v700Diy.Protocol);
        Assert.Equal(104, v700Diy.KeyboardKeyCount);

        var v500ProW = DeviceCatalog.FindByPid(0x407B);
        Assert.NotNull(v500ProW);
        Assert.Equal(DeviceKind.Keyboard, v500ProW.DeviceKind);
        Assert.Equal(ProtocolFamily.V500ProKeyboard, v500ProW.Protocol);
        Assert.True(v500ProW.IsWireless);
    }
}

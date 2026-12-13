using RapooConfig.Protocol.Hid;
using RapooConfig.Protocol.Models;

namespace RapooConfig.Protocol.Protocol;

/// <summary>
/// Unified public facade delegating to the hardware protocol driver matching the connected VID/PID.
/// </summary>
public sealed class RapooDeviceClient : IRapooDeviceDriver
{
    private readonly IHidDeviceConnection _conn;
    private readonly IRapooDeviceDriver _driver;

    public DeviceProfileDescriptor Profile { get; }
    public HidDeviceDescriptor Descriptor => _conn.Descriptor;

    public RapooDeviceClient(IHidDeviceConnection connection, DeviceProfileDescriptor? profile = null)
    {
        _conn = connection;
        Profile = profile ?? DeviceCatalog.Resolve(connection.Descriptor.Vid, connection.Descriptor.Pid, connection.Descriptor.ProductName);
        _driver = CreateDriver(connection, Profile);
    }

    public static IRapooDeviceDriver CreateDriver(IHidDeviceConnection connection, DeviceProfileDescriptor profile) =>
        profile.Protocol switch
        {
            ProtocolFamily.NordicBaHsdm or ProtocolFamily.NordicBaClassic => new NordicBaDriver(connection, profile),
            ProtocolFamily.WeiSheng => new WeiShengDriver(connection, profile),
            ProtocolFamily.Vt900s => new Vt900sDriver(connection, profile),
            ProtocolFamily.V700Keyboard => new V700KeyboardDriver(connection, profile),
            ProtocolFamily.V500ProKeyboard => new V500ProKeyboardDriver(connection, profile),
            _ => new NordicBaDriver(connection, profile)
        };

    public Task<DeviceTelemetry> ReadTelemetryAsync(CancellationToken ct = default) => _driver.ReadTelemetryAsync(ct);
    public Task<DeviceTelemetry> ReadBatteryTelemetryAsync(CancellationToken ct = default) => _driver.ReadBatteryTelemetryAsync(ct);
    public Task<MouseConfiguration> ReadConfigurationAsync(CancellationToken ct = default) => _driver.ReadConfigurationAsync(ct);
    public Task<bool> WriteDpiAsync(IReadOnlyList<DpiStage> stages, int activeIndex, bool independentXY, CancellationToken ct = default) =>
        _driver.WriteDpiAsync(stages, activeIndex, independentXY, ct);
    public Task<bool> SetActiveDpiIndexAsync(int index, CancellationToken ct = default) => _driver.SetActiveDpiIndexAsync(index, ct);
    public Task<bool> WritePollingRateAsync(int hz, bool? support8K = null, CancellationToken ct = default) =>
        _driver.WritePollingRateAsync(hz, support8K, ct);
    public Task<bool> WriteLodAndMotionSyncAsync(int lodLevel, bool motionSync, CancellationToken ct = default) =>
        _driver.WriteLodAndMotionSyncAsync(lodLevel, motionSync, ct);
    public Task<bool> WriteSystemParamsAsync(MouseConfiguration cfg, CancellationToken ct = default) =>
        _driver.WriteSystemParamsAsync(cfg, ct);
    public Task<bool> WriteKeyBindingAsync(KeyBinding binding, bool isLeftFlag = false, CancellationToken ct = default) =>
        _driver.WriteKeyBindingAsync(binding, isLeftFlag, ct);
    public Task<bool> WriteMacroAsync(MacroDefinition macro, int slot, CancellationToken ct = default) =>
        _driver.WriteMacroAsync(macro, slot, ct);
    public Task<bool> WriteLightingAsync(LightingConfiguration lighting, CancellationToken ct = default) =>
        _driver.WriteLightingAsync(lighting, ct);
    public Task<bool> WriteOledAsync(OledConfiguration oled, CancellationToken ct = default) =>
        _driver.WriteOledAsync(oled, ct);
    public Task<bool> WritePowerSavingAsync(PowerSavingConfiguration powerSaving, CancellationToken ct = default) =>
        _driver.WritePowerSavingAsync(powerSaving, ct);
    public Task<bool> WriteKeyboardKeyAsync(KeyboardKeyBinding binding, CancellationToken ct = default) =>
        _driver.WriteKeyboardKeyAsync(binding, ct);
    public Task<bool> ApplyFullConfigurationAsync(MouseConfiguration cfg, CancellationToken ct = default) =>
        _driver.ApplyFullConfigurationAsync(cfg, ct);
    public Task<bool> RestoreFactoryDefaultsAsync(CancellationToken ct = default) => _driver.RestoreFactoryDefaultsAsync(ct);
    public Task<bool> RunPairingAsync(IProgress<PairingProgress>? progress = null, CancellationToken ct = default) =>
        _driver.RunPairingAsync(progress, ct);
    public Task<byte[]?> ReadFlashAsync(uint address, int length, CancellationToken ct = default) =>
        _driver.ReadFlashAsync(address, length, ct);
    public Task<bool> WriteFlashAsync(uint address, byte[] data, CancellationToken ct = default) =>
        _driver.WriteFlashAsync(address, data, ct);

    public void Dispose()
    {
        _driver.Dispose();
        _conn.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        await _driver.DisposeAsync().ConfigureAwait(false);
        await _conn.DisposeAsync().ConfigureAwait(false);
    }
}

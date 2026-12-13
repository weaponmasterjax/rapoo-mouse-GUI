using RapooConfig.Protocol.Models;

namespace RapooConfig.Protocol.Protocol;

public interface IRapooDeviceDriver : IAsyncDisposable, IDisposable
{
    DeviceProfileDescriptor Profile { get; }
    Task<DeviceTelemetry> ReadTelemetryAsync(CancellationToken ct = default);
    Task<DeviceTelemetry> ReadBatteryTelemetryAsync(CancellationToken ct = default) => ReadTelemetryAsync(ct);
    Task<MouseConfiguration> ReadConfigurationAsync(CancellationToken ct = default);
    Task<bool> WriteDpiAsync(IReadOnlyList<DpiStage> stages, int activeIndex, bool independentXY, CancellationToken ct = default);
    Task<bool> SetActiveDpiIndexAsync(int index, CancellationToken ct = default);
    Task<bool> WritePollingRateAsync(int hz, bool? support8K = null, CancellationToken ct = default);
    Task<bool> WriteLodAndMotionSyncAsync(int lodLevel, bool motionSync, CancellationToken ct = default);
    Task<bool> WriteSystemParamsAsync(MouseConfiguration cfg, CancellationToken ct = default);
    Task<bool> WriteKeyBindingAsync(KeyBinding binding, bool isLeftFlag = false, CancellationToken ct = default);
    Task<bool> WriteMacroAsync(MacroDefinition macro, int slot, CancellationToken ct = default);
    Task<bool> WriteLightingAsync(LightingConfiguration lighting, CancellationToken ct = default);
    Task<bool> WriteOledAsync(OledConfiguration oled, CancellationToken ct = default);
    Task<bool> WritePowerSavingAsync(PowerSavingConfiguration powerSaving, CancellationToken ct = default);
    Task<bool> WriteKeyboardKeyAsync(KeyboardKeyBinding binding, CancellationToken ct = default);
    Task<bool> ApplyFullConfigurationAsync(MouseConfiguration cfg, CancellationToken ct = default);
    Task<bool> RestoreFactoryDefaultsAsync(CancellationToken ct = default);
    Task<bool> RunPairingAsync(IProgress<PairingProgress>? progress = null, CancellationToken ct = default);
    Task<byte[]?> ReadFlashAsync(uint address, int length, CancellationToken ct = default);
    Task<bool> WriteFlashAsync(uint address, byte[] data, CancellationToken ct = default);
}

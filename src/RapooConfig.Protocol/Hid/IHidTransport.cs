namespace RapooConfig.Protocol.Hid;

public sealed record HidDeviceDescriptor(
    string DevicePath,
    ushort Vid,
    ushort Pid,
    string ProductName,
    string SerialNumber,
    string InterfaceNumber,
    bool HasVendorBaReport,
    bool CanOpenReadWrite,
    string? AccessError = null);

public interface IHidDeviceConnection : IAsyncDisposable, IDisposable
{
    HidDeviceDescriptor Descriptor { get; }
    bool IsOpen { get; }
    void SendOutputReport(ReadOnlySpan<byte> report);
    int GetInputReport(Span<byte> buffer);
}

public interface IHidTransport
{
    IReadOnlyList<HidDeviceDescriptor> EnumerateDevices();
    IHidDeviceConnection OpenDevice(HidDeviceDescriptor descriptor);
}

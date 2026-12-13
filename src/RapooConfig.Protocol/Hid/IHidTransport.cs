using RapooConfig.Protocol.Models;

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
    string? AccessError = null,
    ushort UsagePage = 0,
    ushort Usage = 0,
    byte? MatchedReportId = null,
    ProtocolFamily? MatchedProtocol = null,
    string? SecondaryDevicePath = null);

public interface IHidDeviceConnection : IAsyncDisposable, IDisposable
{
    HidDeviceDescriptor Descriptor { get; }
    bool IsOpen { get; }
    void SendOutputReport(ReadOnlySpan<byte> report);
    int GetInputReport(Span<byte> buffer);
    void WriteReport(ReadOnlySpan<byte> report);
    int ReadReport(Span<byte> buffer, int timeoutMs = 1000);
    void SetFeatureReport(ReadOnlySpan<byte> report);
    int GetFeatureReport(Span<byte> buffer);
}

public interface IHidTransport
{
    IReadOnlyList<HidDeviceDescriptor> EnumerateDevices();
    IHidDeviceConnection OpenDevice(HidDeviceDescriptor descriptor);
}

namespace RapooConfig.Protocol.Hid;

public static class HidTransportFactory
{
    public static IHidTransport CreateDefault()
    {
        if (OperatingSystem.IsLinux())
            return new LinuxHidrawTransport();
        if (OperatingSystem.IsWindows())
            return new WindowsHidTransport();

        throw new PlatformNotSupportedException("Unsupported operating system. Supported: Linux (hidraw) and Windows (HID).");
    }
}

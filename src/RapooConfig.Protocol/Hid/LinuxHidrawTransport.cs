using System.Globalization;
using System.Runtime.InteropServices;

namespace RapooConfig.Protocol.Hid;

public sealed class LinuxHidrawTransport : IHidTransport
{
    private const ushort RapooVid = 0x24AE;
    private const int O_RDWR = 2;
    private const int O_CLOEXEC = 0x80000;

    // _IOWR('H', 0x0A, 32) = (3 << 30) | (32 << 16) | (0x48 << 8) | 0x0A
    private static ulong HidiocGInput(int len) => (3UL << 30) | ((ulong)len << 16) | ((ulong)'H' << 8) | 0x0A;

    // _IOWR('H', 0x0B, 32) = (3 << 30) | (32 << 16) | (0x48 << 8) | 0x0B
    private static ulong HidiocSOutput(int len) => (3UL << 30) | ((ulong)len << 16) | ((ulong)'H' << 8) | 0x0B;

    [DllImport("libc", EntryPoint = "open", SetLastError = true)]
    private static extern int SysOpen([MarshalAs(UnmanagedType.LPUTF8Str)] string pathname, int flags);

    [DllImport("libc", EntryPoint = "close", SetLastError = true)]
    private static extern int SysClose(int fd);

    [DllImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    private static extern unsafe int SysIoctl(int fd, ulong request, byte* data);

    public IReadOnlyList<HidDeviceDescriptor> EnumerateDevices()
    {
        var list = new List<HidDeviceDescriptor>();
        const string sysRoot = "/sys/class/hidraw";
        if (!Directory.Exists(sysRoot))
            return list;

        foreach (var dir in Directory.GetFileSystemEntries(sysRoot, "hidraw*").OrderBy(d => d, StringComparer.Ordinal))
        {
            var nodeName = Path.GetFileName(dir);
            var devPath = $"/dev/{nodeName}";
            var ueventPath = Path.Combine(dir, "device", "uevent");
            if (!File.Exists(ueventPath))
                continue;

            ushort vid = 0;
            ushort pid = 0;
            string productName = string.Empty;
            string serial = string.Empty;
            string iface = string.Empty;

            foreach (var line in File.ReadAllLines(ueventPath))
            {
                if (line.StartsWith("HID_ID=", StringComparison.Ordinal))
                {
                    // Format: HID_ID=0003:000024AE:00001205
                    var parts = line["HID_ID=".Length..].Split(':');
                    if (parts.Length >= 3)
                    {
                        if (uint.TryParse(parts[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v))
                            vid = (ushort)v;
                        if (uint.TryParse(parts[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint p))
                            pid = (ushort)p;
                    }
                }
                else if (line.StartsWith("HID_NAME=", StringComparison.Ordinal))
                {
                    productName = line["HID_NAME=".Length..].Trim();
                }
                else if (line.StartsWith("HID_UNIQ=", StringComparison.Ordinal))
                {
                    serial = line["HID_UNIQ=".Length..].Trim();
                }
                else if (line.StartsWith("HID_PHYS=", StringComparison.Ordinal))
                {
                    var phys = line["HID_PHYS=".Length..].Trim();
                    var slashIdx = phys.LastIndexOf('/');
                    iface = slashIdx >= 0 ? phys[(slashIdx + 1)..] : phys;
                }
            }

            if (vid != RapooVid)
                continue;

            var rdescPath = Path.Combine(dir, "device", "report_descriptor");
            var hasBa = false;
            if (File.Exists(rdescPath))
            {
                try
                {
                    var rdesc = ReadSysfsBytes(rdescPath);
                    hasBa = ContainsReportIdBa(rdesc);
                }
                catch
                {
                    hasBa = false;
                }
            }

            if (!hasBa)
                continue;

            bool canOpen = false;
            string? accessErr = null;
            int testFd = SysOpen(devPath, O_RDWR | O_CLOEXEC);
            if (testFd >= 0)
            {
                canOpen = true;
                SysClose(testFd);
            }
            else
            {
                int errno = Marshal.GetLastWin32Error();
                accessErr = errno == 13
                    ? $"Permission denied opening {devPath}. Install udev/99-rapoo-mouse.rules."
                    : $"Failed to open {devPath} (errno={errno}).";
            }

            list.Add(new HidDeviceDescriptor(
                devPath,
                vid,
                pid,
                string.IsNullOrWhiteSpace(productName) ? $"Rapoo Device (0x{pid:X4})" : productName,
                serial,
                iface,
                hasBa,
                canOpen,
                accessErr));
        }

        return list;
    }

    public IHidDeviceConnection OpenDevice(HidDeviceDescriptor descriptor)
    {
        int fd = SysOpen(descriptor.DevicePath, O_RDWR | O_CLOEXEC);
        if (fd < 0)
        {
            int errno = Marshal.GetLastWin32Error();
            throw new IOException(
                errno == 13
                    ? $"Permission denied opening {descriptor.DevicePath}. Install udev/99-rapoo-mouse.rules and replug the mouse/receiver."
                    : $"Unable to open {descriptor.DevicePath} (errno={errno}).");
        }

        return new LinuxHidrawConnection(descriptor, fd);
    }

    public static byte[] ReadSysfsBytes(string path)
    {
        // sysfs binary attributes (e.g. report_descriptor) report st_size=4096 in stat()
        // while returning fewer bytes on read(), causing File.ReadAllBytes to throw EndOfStreamException.
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var ms = new MemoryStream();
        fs.CopyTo(ms);
        return ms.ToArray();
    }

    public static bool ContainsReportIdBa(ReadOnlySpan<byte> descriptor)
    {
        // Search for HID Report ID item 0x85 0xBA paired with Report Size 8 (0x75 0x08) / Count 31 (0x95 0x1F)
        // or general 0x85 0xBA item inside a Vendor Usage Page collection.
        for (int i = 0; i < descriptor.Length - 1; i++)
        {
            if (descriptor[i] == 0x85 && descriptor[i + 1] == 0xBA)
                return true;
        }
        return false;
    }

    private sealed class LinuxHidrawConnection : IHidDeviceConnection
    {
        private int _fd;
        private readonly object _ioLock = new();

        public HidDeviceDescriptor Descriptor { get; }
        public bool IsOpen => _fd >= 0;

        public LinuxHidrawConnection(HidDeviceDescriptor descriptor, int fd)
        {
            Descriptor = descriptor;
            _fd = fd;
        }

        public unsafe void SendOutputReport(ReadOnlySpan<byte> report)
        {
            lock (_ioLock)
            {
                if (_fd < 0)
                    throw new ObjectDisposedException(nameof(LinuxHidrawConnection));

                byte[] buf = report.ToArray();
                fixed (byte* ptr = buf)
                {
                    int rc = SysIoctl(_fd, HidiocSOutput(buf.Length), ptr);
                    if (rc < 0)
                    {
                        int errno = Marshal.GetLastWin32Error();
                        throw new IOException($"HIDIOCSOUTPUT failed on {Descriptor.DevicePath} (errno={errno}).");
                    }
                }
            }
        }

        public unsafe int GetInputReport(Span<byte> buffer)
        {
            lock (_ioLock)
            {
                if (_fd < 0)
                    throw new ObjectDisposedException(nameof(LinuxHidrawConnection));

                byte[] buf = new byte[buffer.Length];
                buf[0] = buffer[0]; // Report ID (0xBA)
                fixed (byte* ptr = buf)
                {
                    int rc = SysIoctl(_fd, HidiocGInput(buf.Length), ptr);
                    if (rc < 0)
                    {
                        int errno = Marshal.GetLastWin32Error();
                        throw new IOException($"HIDIOCGINPUT failed on {Descriptor.DevicePath} (errno={errno}).");
                    }
                }

                buf.CopyTo(buffer);
                return buf.Length;
            }
        }

        public void Dispose()
        {
            lock (_ioLock)
            {
                if (_fd >= 0)
                {
                    SysClose(_fd);
                    _fd = -1;
                }
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

using System.Globalization;
using System.Runtime.InteropServices;
using RapooConfig.Protocol.Models;
using RapooConfig.Protocol.Protocol;

namespace RapooConfig.Protocol.Hid;

public sealed class LinuxHidrawTransport : IHidTransport
{
    private const ushort RapooVid = 0x24AE;
    private const int O_RDWR = 2;
    private const int O_CLOEXEC = 0x80000;
    private const short POLLIN = 0x0001;

    // _IOWR('H', 0x06, len) = HIDIOCSFEATURE
    private static ulong HidiocSFeature(int len) => (3UL << 30) | ((ulong)len << 16) | ((ulong)'H' << 8) | 0x06;

    // _IOWR('H', 0x07, len) = HIDIOCGFEATURE
    private static ulong HidiocGFeature(int len) => (3UL << 30) | ((ulong)len << 16) | ((ulong)'H' << 8) | 0x07;

    // _IOWR('H', 0x0A, 32) = (3 << 30) | (32 << 16) | (0x48 << 8) | 0x0A
    private static ulong HidiocGInput(int len) => (3UL << 30) | ((ulong)len << 16) | ((ulong)'H' << 8) | 0x0A;

    // _IOWR('H', 0x0B, 32) = (3 << 30) | (32 << 16) | (0x48 << 8) | 0x0B
    private static ulong HidiocSOutput(int len) => (3UL << 30) | ((ulong)len << 16) | ((ulong)'H' << 8) | 0x0B;

    [StructLayout(LayoutKind.Sequential)]
    private struct PollFd
    {
        public int Fd;
        public short Events;
        public short Revents;
    }

    [DllImport("libc", EntryPoint = "open", SetLastError = true)]
    private static extern int SysOpen([MarshalAs(UnmanagedType.LPUTF8Str)] string pathname, int flags);

    [DllImport("libc", EntryPoint = "close", SetLastError = true)]
    private static extern int SysClose(int fd);

    [DllImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    private static extern unsafe int SysIoctl(int fd, ulong request, byte* data);

    [DllImport("libc", EntryPoint = "write", SetLastError = true)]
    private static extern unsafe nint SysWrite(int fd, byte* buf, nuint count);

    [DllImport("libc", EntryPoint = "read", SetLastError = true)]
    private static extern unsafe nint SysRead(int fd, byte* buf, nuint count);

    [DllImport("libc", EntryPoint = "poll", SetLastError = true)]
    private static extern unsafe int SysPoll(PollFd* fds, nuint nfds, int timeoutMs);

    public readonly record struct ParsedReportDescriptor(
        ushort UsagePage,
        ushort Usage,
        IReadOnlySet<byte> ReportIds);

    public IReadOnlyList<HidDeviceDescriptor> EnumerateDevices()
    {
        var list = new List<HidDeviceDescriptor>();
        const string sysRoot = "/sys/class/hidraw";
        if (!Directory.Exists(sysRoot))
            return list;

        var candidates = new List<(HidDeviceDescriptor Desc, bool HasRdesc)>();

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

            var catalog = DeviceCatalog.FindByPid(pid);
            var rdescPath = Path.Combine(dir, "device", "report_descriptor");
            ParsedReportDescriptor parsed = new(0, 0, new HashSet<byte>());
            bool hasRdesc = false;

            if (File.Exists(rdescPath))
            {
                try
                {
                    var rdesc = ReadSysfsBytes(rdescPath);
                    parsed = ParseReportDescriptor(rdesc);
                    hasRdesc = true;
                }
                catch
                {
                    hasRdesc = false;
                }
            }

            bool hasBa = parsed.ReportIds.Contains(0xBA);
            byte? matchedReportId = hasBa ? (byte)0xBA : null;
            bool matched = false;

            if (catalog is null)
            {
                matched = hasBa;
            }
            else
            {
                switch (catalog.Protocol)
                {
                    case ProtocolFamily.NordicBaHsdm:
                    case ProtocolFamily.NordicBaClassic:
                        matched = hasBa;
                        break;

                    case ProtocolFamily.WeiSheng:
                        if (parsed.ReportIds.Contains(0x04))
                        {
                            matched = true;
                            matchedReportId = 0x04;
                        }
                        else if (parsed.UsagePage >= 0xFF00)
                        {
                            matched = true;
                            matchedReportId = catalog.HidReportId;
                        }
                        break;

                    case ProtocolFamily.Vt900s:
                        if (parsed.ReportIds.Contains(0x05) || parsed.ReportIds.Contains(0x06))
                        {
                            matched = true;
                            matchedReportId = parsed.ReportIds.Contains(0x05) ? (byte)0x05 : (byte)0x06;
                        }
                        else if (parsed.UsagePage >= 0xFF00)
                        {
                            matched = true;
                            matchedReportId = 0x05;
                        }
                        break;

                    case ProtocolFamily.V700Keyboard:
                    case ProtocolFamily.V500ProKeyboard:
                        if (parsed.ReportIds.Contains(0x04) || parsed.UsagePage == 0xFF1C || parsed.UsagePage >= 0xFF00)
                        {
                            matched = true;
                            matchedReportId = parsed.ReportIds.Contains(0x04) ? (byte)0x04 : catalog.HidReportId;
                        }
                        break;
                }
            }

            if (!matched)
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

            var desc = new HidDeviceDescriptor(
                devPath,
                vid,
                pid,
                catalog?.ModelName ?? (string.IsNullOrWhiteSpace(productName) ? $"Rapoo Device (0x{pid:X4})" : productName),
                serial,
                iface,
                hasBa,
                canOpen,
                accessErr,
                parsed.UsagePage,
                parsed.Usage,
                matchedReportId,
                catalog?.Protocol ?? ProtocolFamily.NordicBaHsdm);

            candidates.Add((desc, hasRdesc));
        }

        // Collapse dual-interface VT900S nodes onto primary (Cmd + Data) where both Report ID 0x05 and 0x06 appear separately
        foreach (var grp in candidates.GroupBy(c => new { c.Desc.Pid, c.Desc.SerialNumber }))
        {
            var items = grp.Select(g => g.Desc).ToList();
            if (items.Count > 1 && items.Any(d => d.MatchedProtocol == ProtocolFamily.Vt900s))
            {
                var primary = items.FirstOrDefault(d => d.MatchedReportId == 0x05) ?? items[0];
                var secondary = items.FirstOrDefault(d => d.DevicePath != primary.DevicePath);
                list.Add(secondary is not null ? primary with { SecondaryDevicePath = secondary.DevicePath } : primary);
            }
            else
            {
                list.AddRange(items);
            }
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
                    ? $"Permission denied opening {descriptor.DevicePath}. Install udev/99-rapoo-mouse.rules and replug the device."
                    : $"Unable to open {descriptor.DevicePath} (errno={errno}).");
        }

        return new LinuxHidrawConnection(descriptor, fd);
    }

    public static byte[] ReadSysfsBytes(string path)
    {
        // sysfs binary attributes report st_size=4096 while returning actual bytes on read()
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var ms = new MemoryStream();
        fs.CopyTo(ms);
        return ms.ToArray();
    }

    public static bool ContainsReportIdBa(ReadOnlySpan<byte> descriptor) =>
        ParseReportDescriptor(descriptor).ReportIds.Contains(0xBA);

    public static ParsedReportDescriptor ParseReportDescriptor(ReadOnlySpan<byte> descriptor)
    {
        ushort topUsagePage = 0;
        ushort topUsage = 0;
        bool topCaptured = false;
        var reportIds = new HashSet<byte>();

        int i = 0;
        while (i < descriptor.Length)
        {
            byte prefix = descriptor[i++];
            if (prefix == 0xFE)
            {
                if (i + 1 >= descriptor.Length) break;
                int longSize = descriptor[i];
                i += 2 + longSize;
                continue;
            }

            int sizeCode = prefix & 0x03;
            int size = sizeCode == 3 ? 4 : sizeCode;
            int type = (prefix >> 2) & 0x03;
            int tag = (prefix >> 4) & 0x0F;

            if (i + size > descriptor.Length)
                break;

            uint val = 0;
            for (int b = 0; b < size; b++)
                val |= (uint)descriptor[i + b] << (8 * b);

            if (type == 1 && tag == 0x00 && !topCaptured) // Global: Usage Page
                topUsagePage = (ushort)val;
            else if (type == 2 && tag == 0x00 && !topCaptured) // Local: Usage
                topUsage = (ushort)val;
            else if (type == 0 && tag == 0x0A) // Main: Collection
                topCaptured = true;
            else if (type == 1 && tag == 0x08 && size >= 1) // Global: Report ID
                reportIds.Add((byte)val);

            i += size;
        }

        return new ParsedReportDescriptor(topUsagePage, topUsage, reportIds);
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
                ThrowIfClosed();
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
                ThrowIfClosed();
                byte[] buf = new byte[buffer.Length];
                buf[0] = buffer[0];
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

        public unsafe void WriteReport(ReadOnlySpan<byte> report)
        {
            lock (_ioLock)
            {
                ThrowIfClosed();
                byte[] buf = report.ToArray();
                fixed (byte* ptr = buf)
                {
                    nint written = SysWrite(_fd, ptr, (nuint)buf.Length);
                    if (written < 0)
                    {
                        int errno = Marshal.GetLastWin32Error();
                        throw new IOException($"write() failed on {Descriptor.DevicePath} (errno={errno}).");
                    }
                }
            }
        }

        public unsafe int ReadReport(Span<byte> buffer, int timeoutMs = 1000)
        {
            lock (_ioLock)
            {
                ThrowIfClosed();
                var pfd = new PollFd { Fd = _fd, Events = POLLIN, Revents = 0 };
                int prc = SysPoll(&pfd, 1, timeoutMs);
                if (prc <= 0)
                    return 0;

                byte[] buf = new byte[buffer.Length];
                fixed (byte* ptr = buf)
                {
                    nint read = SysRead(_fd, ptr, (nuint)buf.Length);
                    if (read < 0)
                    {
                        int errno = Marshal.GetLastWin32Error();
                        throw new IOException($"read() failed on {Descriptor.DevicePath} (errno={errno}).");
                    }
                    int count = (int)Math.Min(read, buf.Length);
                    buf.AsSpan(0, count).CopyTo(buffer);
                    return count;
                }
            }
        }

        public unsafe void SetFeatureReport(ReadOnlySpan<byte> report)
        {
            lock (_ioLock)
            {
                ThrowIfClosed();
                byte[] buf = report.ToArray();
                fixed (byte* ptr = buf)
                {
                    int rc = SysIoctl(_fd, HidiocSFeature(buf.Length), ptr);
                    if (rc < 0)
                    {
                        int errno = Marshal.GetLastWin32Error();
                        throw new IOException($"HIDIOCSFEATURE failed on {Descriptor.DevicePath} (errno={errno}).");
                    }
                }
            }
        }

        public unsafe int GetFeatureReport(Span<byte> buffer)
        {
            lock (_ioLock)
            {
                ThrowIfClosed();
                byte[] buf = new byte[buffer.Length];
                buf[0] = buffer[0];
                fixed (byte* ptr = buf)
                {
                    int rc = SysIoctl(_fd, HidiocGFeature(buf.Length), ptr);
                    if (rc < 0)
                    {
                        int errno = Marshal.GetLastWin32Error();
                        throw new IOException($"HIDIOCGFEATURE failed on {Descriptor.DevicePath} (errno={errno}).");
                    }
                    int count = Math.Min(rc, buffer.Length);
                    buf.AsSpan(0, count).CopyTo(buffer);
                    return count;
                }
            }
        }

        private void ThrowIfClosed()
        {
            if (_fd < 0)
                throw new ObjectDisposedException(nameof(LinuxHidrawConnection));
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

using System.Runtime.InteropServices;
using System.Text;
using RapooConfig.Protocol.Models;
using RapooConfig.Protocol.Protocol;

namespace RapooConfig.Protocol.Hid;

public sealed class WindowsHidTransport : IHidTransport
{
    private const ushort RapooVid = 0x24AE;
    private const ushort VendorUsagePage = 0xFF00;
    private const ushort VendorUsage = 0x000E;

    private const uint DIGCF_PRESENT = 0x00000002;
    private const uint DIGCF_DEVICEINTERFACE = 0x00000010;
    private const uint GENERIC_READ = 0x80000000;
    private const uint GENERIC_WRITE = 0x40000000;
    private const uint FILE_SHARE_READ = 0x00000001;
    private const uint FILE_SHARE_WRITE = 0x00000002;
    private const uint OPEN_EXISTING = 3;
    private static readonly IntPtr INVALID_HANDLE_VALUE = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_DEVICE_INTERFACE_DATA
    {
        public uint cbSize;
        public Guid InterfaceClassGuid;
        public uint Flags;
        public UIntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HIDD_ATTRIBUTES
    {
        public uint Size;
        public ushort VendorID;
        public ushort ProductID;
        public ushort VersionNumber;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HIDP_CAPS
    {
        public ushort Usage;
        public ushort UsagePage;
        public ushort InputReportByteLength;
        public ushort OutputReportByteLength;
        public ushort FeatureReportByteLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
        public ushort[] Reserved;
        public ushort NumberLinkCollectionNodes;
        public ushort NumberInputButtonCaps;
        public ushort NumberInputValueCaps;
        public ushort NumberInputDataIndices;
        public ushort NumberOutputButtonCaps;
        public ushort NumberOutputValueCaps;
        public ushort NumberOutputDataIndices;
        public ushort NumberFeatureButtonCaps;
        public ushort NumberFeatureValueCaps;
        public ushort NumberFeatureDataIndices;
    }

    [DllImport("hid.dll", SetLastError = true)]
    private static extern void HidD_GetHidGuid(out Guid hidGuid);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetAttributes(IntPtr hidDeviceObject, ref HIDD_ATTRIBUTES attributes);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetPreparsedData(IntPtr hidDeviceObject, out IntPtr preparsedData);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern int HidP_GetCaps(IntPtr preparsedData, out HIDP_CAPS capabilities);

    [DllImport("hid.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool HidD_GetProductString(IntPtr hidDeviceObject, StringBuilder buffer, uint bufferLength);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_SetOutputReport(IntPtr hidDeviceObject, byte[] reportBuffer, uint reportBufferLength);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetInputReport(IntPtr hidDeviceObject, byte[] reportBuffer, uint reportBufferLength);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_SetFeature(IntPtr hidDeviceObject, byte[] reportBuffer, uint reportBufferLength);

    [DllImport("hid.dll", SetLastError = true)]
    private static extern bool HidD_GetFeature(IntPtr hidDeviceObject, byte[] reportBuffer, uint reportBufferLength);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, string? enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, uint memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr deviceInterfaceDetailData, uint deviceInterfaceDetailDataSize, out uint requiredSize, IntPtr deviceInfoData);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFile(string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteFile(IntPtr file, byte[] buffer, uint numberOfBytesToWrite, out uint numberOfBytesWritten, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadFile(IntPtr file, byte[] buffer, uint numberOfBytesToRead, out uint numberOfBytesRead, IntPtr overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    public IReadOnlyList<HidDeviceDescriptor> EnumerateDevices()
    {
        var results = new List<HidDeviceDescriptor>();
        if (!OperatingSystem.IsWindows())
            return results;

        HidD_GetHidGuid(out var hidGuid);
        IntPtr infoSet = SetupDiGetClassDevs(ref hidGuid, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (infoSet == INVALID_HANDLE_VALUE)
            return results;

        try
        {
            var ifaceData = new SP_DEVICE_INTERFACE_DATA
            {
                cbSize = (uint)Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>()
            };

            uint index = 0;
            while (SetupDiEnumDeviceInterfaces(infoSet, IntPtr.Zero, ref hidGuid, index++, ref ifaceData))
            {
                SetupDiGetDeviceInterfaceDetail(infoSet, ref ifaceData, IntPtr.Zero, 0, out uint reqSize, IntPtr.Zero);
                if (reqSize == 0)
                    continue;

                IntPtr detailBuf = Marshal.AllocHGlobal((int)reqSize);
                try
                {
                    Marshal.WriteInt32(detailBuf, IntPtr.Size == 8 ? 8 : 6);
                    if (!SetupDiGetDeviceInterfaceDetail(infoSet, ref ifaceData, detailBuf, reqSize, out _, IntPtr.Zero))
                        continue;

                    string? path = Marshal.PtrToStringUni(detailBuf + 4);
                    if (string.IsNullOrEmpty(path))
                        continue;

                    IntPtr h = CreateFile(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                    if (h == INVALID_HANDLE_VALUE)
                        continue;

                    try
                    {
                        var attrs = new HIDD_ATTRIBUTES { Size = (uint)Marshal.SizeOf<HIDD_ATTRIBUTES>() };
                        if (!HidD_GetAttributes(h, ref attrs) || attrs.VendorID != RapooVid)
                            continue;

                        if (!HidD_GetPreparsedData(h, out IntPtr preparsed))
                            continue;

                        try
                        {
                            if (HidP_GetCaps(preparsed, out var caps) < 0)
                                continue;

                            var catalog = DeviceCatalog.FindByPid(attrs.ProductID);
                            bool matched = catalog is null
                                ? (caps.UsagePage == VendorUsagePage && caps.Usage == VendorUsage)
                                : IsWindowsCapsMatch(catalog, caps);

                            if (!matched)
                                continue;

                            var sb = new StringBuilder(256);
                            string product = HidD_GetProductString(h, sb, 256) ? sb.ToString() : string.Empty;
                            string modelName = catalog?.ModelName
                                ?? (string.IsNullOrWhiteSpace(product) ? $"Rapoo Device (0x{attrs.ProductID:X4})" : product);

                            results.Add(new HidDeviceDescriptor(
                                path,
                                attrs.VendorID,
                                attrs.ProductID,
                                modelName,
                                string.Empty,
                                caps.UsagePage.ToString("X4"),
                                catalog is null || catalog.HidReportId == 0xBA,
                                true,
                                null,
                                caps.UsagePage,
                                caps.Usage,
                                catalog?.HidReportId ?? (byte)0xBA,
                                catalog?.Protocol ?? ProtocolFamily.NordicBaHsdm));
                        }
                        finally
                        {
                            HidD_FreePreparsedData(preparsed);
                        }
                    }
                    finally
                    {
                        CloseHandle(h);
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(detailBuf);
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(infoSet);
        }

        return results;
    }

    private static bool IsWindowsCapsMatch(DeviceProfileDescriptor catalog, HIDP_CAPS caps)
    {
        return catalog.Protocol switch
        {
            ProtocolFamily.NordicBaHsdm or ProtocolFamily.NordicBaClassic =>
                caps.UsagePage == VendorUsagePage && caps.Usage == VendorUsage,
            ProtocolFamily.V700Keyboard or ProtocolFamily.V500ProKeyboard =>
                (caps.UsagePage == 0xFF1C && caps.Usage == 0x0092) || caps.UsagePage >= 0xFF00,
            ProtocolFamily.WeiSheng or ProtocolFamily.Vt900s =>
                caps.UsagePage >= 0xFF00 && (caps.OutputReportByteLength >= 32 || caps.FeatureReportByteLength >= 32),
            _ => caps.UsagePage >= 0xFF00
        };
    }

    public IHidDeviceConnection OpenDevice(HidDeviceDescriptor descriptor)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("WindowsHidTransport requires Windows.");

        IntPtr h = CreateFile(
            descriptor.DevicePath,
            GENERIC_READ | GENERIC_WRITE,
            FILE_SHARE_READ | FILE_SHARE_WRITE,
            IntPtr.Zero,
            OPEN_EXISTING,
            0,
            IntPtr.Zero);

        if (h == INVALID_HANDLE_VALUE)
        {
            int err = Marshal.GetLastWin32Error();
            throw new IOException($"CreateFile failed for {descriptor.DevicePath} (Win32={err}).");
        }

        return new WindowsHidConnection(descriptor, h);
    }

    private sealed class WindowsHidConnection : IHidDeviceConnection
    {
        private IntPtr _handle;
        private readonly object _ioLock = new();

        public HidDeviceDescriptor Descriptor { get; }
        public bool IsOpen => _handle != IntPtr.Zero && _handle != INVALID_HANDLE_VALUE;

        public WindowsHidConnection(HidDeviceDescriptor descriptor, IntPtr handle)
        {
            Descriptor = descriptor;
            _handle = handle;
        }

        public void SendOutputReport(ReadOnlySpan<byte> report)
        {
            lock (_ioLock)
            {
                if (!IsOpen)
                    throw new ObjectDisposedException(nameof(WindowsHidConnection));

                byte[] buf = report.ToArray();
                if (!HidD_SetOutputReport(_handle, buf, (uint)buf.Length))
                {
                    if (!WriteFile(_handle, buf, (uint)buf.Length, out _, IntPtr.Zero))
                    {
                        int err = Marshal.GetLastWin32Error();
                        throw new IOException($"HidD_SetOutputReport/WriteFile failed (Win32={err}).");
                    }
                }
            }
        }

        public int GetInputReport(Span<byte> buffer)
        {
            lock (_ioLock)
            {
                if (!IsOpen)
                    throw new ObjectDisposedException(nameof(WindowsHidConnection));

                byte[] buf = new byte[buffer.Length];
                buf[0] = buffer[0];
                if (!HidD_GetInputReport(_handle, buf, (uint)buf.Length))
                {
                    int err = Marshal.GetLastWin32Error();
                    throw new IOException($"HidD_GetInputReport failed (Win32={err}).");
                }
                buf.CopyTo(buffer);
                return buf.Length;
            }
        }

        public void WriteReport(ReadOnlySpan<byte> report)
        {
            lock (_ioLock)
            {
                if (!IsOpen)
                    throw new ObjectDisposedException(nameof(WindowsHidConnection));

                byte[] buf = report.ToArray();
                if (!WriteFile(_handle, buf, (uint)buf.Length, out _, IntPtr.Zero))
                {
                    int err = Marshal.GetLastWin32Error();
                    throw new IOException($"WriteFile failed (Win32={err}).");
                }
            }
        }

        public int ReadReport(Span<byte> buffer, int timeoutMs = 1000)
        {
            lock (_ioLock)
            {
                if (!IsOpen)
                    throw new ObjectDisposedException(nameof(WindowsHidConnection));

                byte[] buf = new byte[buffer.Length];
                if (!ReadFile(_handle, buf, (uint)buf.Length, out uint bytesRead, IntPtr.Zero))
                    return 0;

                int count = (int)Math.Min(bytesRead, (uint)buffer.Length);
                buf.AsSpan(0, count).CopyTo(buffer);
                return count;
            }
        }

        public void SetFeatureReport(ReadOnlySpan<byte> report)
        {
            lock (_ioLock)
            {
                if (!IsOpen)
                    throw new ObjectDisposedException(nameof(WindowsHidConnection));

                byte[] buf = report.ToArray();
                if (!HidD_SetFeature(_handle, buf, (uint)buf.Length))
                {
                    int err = Marshal.GetLastWin32Error();
                    throw new IOException($"HidD_SetFeature failed (Win32={err}).");
                }
            }
        }

        public int GetFeatureReport(Span<byte> buffer)
        {
            lock (_ioLock)
            {
                if (!IsOpen)
                    throw new ObjectDisposedException(nameof(WindowsHidConnection));

                byte[] buf = new byte[buffer.Length];
                buf[0] = buffer[0];
                if (!HidD_GetFeature(_handle, buf, (uint)buf.Length))
                {
                    int err = Marshal.GetLastWin32Error();
                    throw new IOException($"HidD_GetFeature failed (Win32={err}).");
                }
                buf.CopyTo(buffer);
                return buf.Length;
            }
        }

        public void Dispose()
        {
            lock (_ioLock)
            {
                if (IsOpen)
                {
                    CloseHandle(_handle);
                    _handle = IntPtr.Zero;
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
